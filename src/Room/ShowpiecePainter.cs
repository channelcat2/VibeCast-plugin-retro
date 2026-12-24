using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace VibeCast.Retro.Room;

/// <summary>
/// Draws a <see cref="Showpiece"/> into a square picture of its own, clear around it and with colours already multiplied by how solid they are. The
/// middle of the console is in the middle of that, with room for it to tumble. In the light that the characters are in. By the thread that owns the context.
/// </summary>
internal sealed unsafe class ShowpiecePainter : IDisposable
{
    /// <summary>How much wider the picture is than the console.</summary>
    public const float Room = 1.9f;

    private const string Code = """
        cbuffer C : register(b0) { row_major float4x4 view; row_major float4x4 turned; float4 eye; float4 how; } // how: how bright, seconds, the colour of its screen
        Texture2D<float4> writing : register(t0);
        SamplerState soft : register(s0);
        struct In { float3 at : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float3 colour : COLOR; float4 look : TEXCOORD1; };
        struct Spot { float4 pos : SV_Position; float3 at : TEXCOORD0; float3 normal : NORMAL; float2 uv : TEXCOORD1; float3 colour : COLOR; float4 look : TEXCOORD2; };
        Spot VS(In i)
        {
            Spot s;
            float4 at = mul(float4(i.at, 1), turned);
            s.pos = mul(at, view); s.at = at.xyz; s.normal = mul(float4(i.normal, 0), turned).xyz;
            s.uv = i.uv; s.colour = i.colour; s.look = i.look;
            return s;
        }
        float4 PS(Spot s) : SV_Target
        {
            float3 n = normalize(s.normal), v = normalize(eye.xyz - s.at), c = s.colour;
            float a = 1, gloss = s.look.x, glow = s.look.y;
            if (s.look.w > 2.5) { c = lerp(float3(1, 0.05, 0.26), float3(1, 0.54, 0.03), s.uv.y); glow = 1; }
            else if (s.look.w > 1.5)
            {
                // Something is on it, and a band of light runs down.
                float2 q = s.uv;
                float run = frac(q.y * 0.5 - how.y * 0.35);
                c = lerp(float3(0.05, 0.25, 0.75), float3(0.35, 0.9, 1), 0.5 + 0.5 * sin(q.x * 2.1 + how.y * 0.9 + 1.7 * sin(q.y * 2.3 - how.y * 0.6))) * (0.75 + 0.5 * smoothstep(0.8, 1, run));
                glow = 0.9;
            }
            else if (s.look.w > 0.5) { float4 w = writing.Sample(soft, s.uv); a = w.a; c = a > 0.004 ? pow(saturate(w.rgb / a), 2.2) : 0; if (a < 0.01) discard; }
            float3 key = normalize(float3(-0.45, 0.80, 0.62));
            float lit = saturate((dot(n, key) + 0.35) / 1.35);
            float3 light = 1.05 * lit * lit * float3(1, 0.965, 0.92) + lerp(float3(0.20, 0.17, 0.20), float3(0.40, 0.45, 0.56), n.y * 0.5 + 0.5);
            float graze = 1 - saturate(dot(n, v));
            float3 o = c * how.x * light * lerp(1, 0.6, s.look.z);
            // Dark plastic can still be told from the dark behind it by its rim.
            o += (0.05 + 0.10 * gloss) * pow(graze, 3) * float3(0.8, 0.9, 1.1);
            float3 h = normalize(key + v), g = normalize(normalize(float3(0.6, 0.35, 0.7)) + v);
            float3 shine = lerp(1, c * 1.6, s.look.z);
            o += gloss * shine * (0.40 * pow(saturate(dot(n, h)), 20 + 90 * gloss) + 0.10 * pow(saturate(dot(n, g)), 30));
            o = lerp(o, c * 1.3, saturate(glow));
            o = o * (1 + o * 0.10) / (1 + o * 0.32);
            return float4(pow(saturate(o * 1.12), 1 / 2.2), 1) * a;
        }
        """;
    private static readonly Lazy<(byte[] Vertex, byte[] Pixel)> Compiled = new(() => (Hint.Compile(Code, "VS", "vs_4_0"), Hint.Compile(Code, "PS", "ps_4_0")));
    /// <summary>Everything that takes a while is done before a picture needs it. False when there is nothing to draw.</summary>
    public static Task<bool> Ready(string console) => Task.Run(() => Showpiece.Of(console).Result is not null && Compiled.Value.Pixel.Length > 0 && Far.CordPainter.Warm());

    [StructLayout(LayoutKind.Sequential)]
    private struct Values { public Matrix4x4 View, Turned; public Vector4 Eye, How; }
    private sealed record Made(ID3D11Buffer Points, ID3D11Buffer Order, ID3D11ShaderResourceView Writing) : IDisposable { public void Dispose() { Points.Dispose(); Order.Dispose(); Writing.Dispose(); } }

    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly ID3D11VertexShader _vertex;
    private readonly ID3D11PixelShader _pixel;
    private readonly ID3D11InputLayout _layout;
    private readonly ID3D11Buffer _values;
    private readonly ID3D11SamplerState _soft;
    private readonly ID3D11BlendState _over;
    private readonly ID3D11RasterizerState _raster;
    private readonly Dictionary<string, Made> _made = [];
    private ID3D11Texture2D? _colour, _depth, _flat;
    private ID3D11RenderTargetView? _target;
    private ID3D11DepthStencilView? _depths;
    private ID3D11ShaderResourceView? _view;
    private readonly uint _samples;

    /// <summary>The last picture, and how wide and high it is.</summary>
    public nint Picture => _view?.NativePointer ?? 0;
    internal ID3D11Texture2D? Flat => _flat;
    public int Side { get; private set; }

    public ShowpiecePainter(ID3D11Device device, ID3D11DeviceContext context)
    {
        (_device, _context) = (device, context);
        var (vertex, pixel) = Compiled.Value;
        (_vertex, _pixel) = (device.CreateVertexShader(vertex), device.CreatePixelShader(pixel));
        _layout = device.CreateInputLayout([
            new InputElementDescription("POSITION", 0, Format.R32G32B32_Float, 0, 0), new InputElementDescription("NORMAL", 0, Format.R32G32B32_Float, 12, 0), new InputElementDescription("TEXCOORD", 0, Format.R32G32_Float, 24, 0),
            new InputElementDescription("COLOR", 0, Format.R32G32B32_Float, 32, 0), new InputElementDescription("TEXCOORD", 1, Format.R32G32B32A32_Float, 44, 0)], vertex);
        _values = device.CreateBuffer(new BufferDescription((uint)sizeof(Values), BindFlags.ConstantBuffer));
        _soft = device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp, TextureAddressMode.Clamp, TextureAddressMode.Clamp));
        _over = device.CreateBlendState(new BlendDescription(Blend.One, Blend.InverseSourceAlpha));
        _raster = device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid) { MultisampleEnable = true });
        _samples = device.CheckMultisampleQualityLevels(Format.B8G8R8A8_UNorm, 4) > 0 ? 4u : 1u;
    }

    private Made Bring(Showpiece p)
    {
        if (_made.TryGetValue(p.Id, out var made)) return made;
        if (_made.Count > 2) { foreach (var m in _made.Values) m.Dispose(); _made.Clear(); }
        fixed (Corner* a = p.Corners) fixed (int* b = p.Order) fixed (byte* c = p.Ink)
        {
            using var sheet = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, Showpiece.InkSize, Showpiece.InkSize, 1, 0, BindFlags.ShaderResource | BindFlags.RenderTarget, miscFlags: ResourceOptionFlags.GenerateMips));
            _context.UpdateSubresource(sheet, 0, null, (nint)c, Showpiece.InkSize * 4, 0);
            var writing = _device.CreateShaderResourceView(sheet);
            _context.GenerateMips(writing);
            return _made[p.Id] = new(_device.CreateBuffer(new BufferDescription((uint)(p.Corners.Length * Corner.Size), BindFlags.VertexBuffer, ResourceUsage.Immutable), new SubresourceData((nint)a)),
                _device.CreateBuffer(new BufferDescription((uint)p.Order.Length * 4, BindFlags.IndexBuffer, ResourceUsage.Immutable), new SubresourceData((nint)b)), writing);
        }
    }

    private void Fit(int side)
    {
        if (Side == side && _flat is not null) return;
        Let();
        Side = side;
        _colour = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)side, (uint)side, 1, 1, BindFlags.RenderTarget, ResourceUsage.Default, CpuAccessFlags.None, _samples));
        _depth = _device.CreateTexture2D(new Texture2DDescription(Format.D32_Float, (uint)side, (uint)side, 1, 1, BindFlags.DepthStencil, ResourceUsage.Default, CpuAccessFlags.None, _samples));
        _flat = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)side, (uint)side, 1, 1, BindFlags.ShaderResource));
        (_target, _depths, _view) = (_device.CreateRenderTargetView(_colour), _device.CreateDepthStencilView(_depth), _device.CreateShaderResourceView(_flat));
    }

    private static (Matrix4x4 Turned, Matrix4x4 View, float Far) Seen(Showpiece piece, Far.GearPose pose)
    {
        // It is squeezed from its foot, and turns around its middle.
        var wide = 1 / MathF.Sqrt(pose.Tall);
        const float rad = MathF.PI / 180, angle = 0.34f;
        var far = Room / 2 / MathF.Tan(angle / 2);
        return (Matrix4x4.CreateScale(wide, pose.Tall, wide) * Matrix4x4.CreateTranslation(0, -piece.Middle, 0) * Matrix4x4.CreateRotationY(piece.View.Yaw * rad + pose.Yaw) * Matrix4x4.CreateRotationX(piece.View.Pitch * rad) * Matrix4x4.CreateRotationZ(pose.Roll),
            Matrix4x4.CreateLookAt(new(0, 0, far), Vector3.Zero, Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(angle, 1, far - 2, far + 2), far);
    }

    /// <summary>The corner of the picture of a console on the screen.</summary>
    private static (int X, int Y) Lies(Showpiece piece, Far.GearPose pose, int side, int height, float below)
    {
        // Its middle is as high over its foot as it looks from where it is seen.
        var middle = piece.Foot * pose.Size * (pose.Lands ? pose.Tall : 1);
        return ((int)MathF.Round(pose.X - side / 2f), (int)MathF.Round(height - pose.Up + below - middle - side / 2f));
    }

    private static int SideOf(Far.GearPose pose) => Math.Max(8, (int)MathF.Round(pose.Size * Room));

    /// <summary>Where the cable of a controller is plugged into it on the screen. Null for one without cables, or that is not made yet.</summary>
    public static Far.Tip? Port(Far.GearPose pose, int height, float below)
    {
        if (Showpiece.Of(pose.Console) is not { IsCompletedSuccessfully: true, Result: { Port: { } port } piece }) return null;
        var (turned, view, _) = Seen(piece, pose);
        var side = SideOf(pose);
        var (x, y) = Lies(piece, pose, side, height, below);
        Vector2 On(Vector3 at) { var p = Vector4.Transform(new Vector4(at, 1), turned * view); return new(x + (p.X / p.W + 1) / 2 * side, y + (1 - p.Y / p.W) / 2 * side); }
        var from = On(port);
        return new(from, Vector2.Normalize(On(port + new Vector3(0, 0, 0.1f)) - from));
    }

    /// <summary>Draws it, and leaves nothing set. False when it is not made yet, which comes by itself, or has no model.</summary>
    public bool Draw(Far.GearPose pose, double now)
    {
        if (Showpiece.Of(pose.Console) is not { IsCompletedSuccessfully: true, Result: { } piece }) return false;
        Fit(SideOf(pose));
        var c = _context;
        c.ClearState();
        var made = Bring(piece);
        var (turned, view, far) = Seen(piece, pose);
        var values = new Values
        {
            Turned = turned, View = view,
            Eye = new(0, 0, far, 0), How = new(piece.View.Bright, (float)(now % 1000), 0, 0),
        };
        c.UpdateSubresource(_values, 0, null, (nint)(&values), 0, 0);
        c.ClearRenderTargetView(_target!, default);
        c.ClearDepthStencilView(_depths!, DepthStencilClearFlags.Depth, 1, 0);
        c.OMSetRenderTargets(_target!, _depths);
        c.RSSetViewport(0, 0, Side, Side);
        c.RSSetState(_raster);
        c.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        c.IASetInputLayout(_layout);
        c.IASetVertexBuffer(0, made.Points, Corner.Size);
        c.IASetIndexBuffer(made.Order, Format.R32_UInt, 0);
        c.VSSetShader(_vertex);
        c.PSSetShader(_pixel);
        c.VSSetConstantBuffer(0, _values);
        c.PSSetConstantBuffer(0, _values);
        c.PSSetSampler(0, _soft);
        c.PSSetShaderResource(0, made.Writing);
        var solid = piece.Order.Length - piece.Writing;
        c.DrawIndexed((uint)solid, 0, 0);
        c.OMSetBlendState(_over);
        if (piece.Writing > 0) c.DrawIndexed((uint)piece.Writing, (uint)solid, 0);
        c.ResolveSubresource(_flat!, 0, _colour!, 0, Format.B8G8R8A8_UNorm);
        c.ClearState();
        return true;
    }

    /// <summary>Puts the last picture where the console is. Between <see cref="Hint.Begin"/> and <see cref="Hint.End"/>.</summary>
    /// <param name="height">Of the screen.</param>
    /// <param name="below">So many pixels lower.</param>
    public void Put(Hint with, Far.GearPose pose, int height, float below, bool hdr, float white)
    {
        if (Showpiece.Of(pose.Console) is not { IsCompletedSuccessfully: true, Result: { } piece }) return;
        var (x, y) = Lies(piece, pose, Side, height, below);
        with.Put(_context, Picture, Side, Side, x, y, new(0, 0, Side, Math.Min(Side, height - y)), hdr, white);
    }

    private void Let() { _view?.Dispose(); _target?.Dispose(); _depths?.Dispose(); _flat?.Dispose(); _colour?.Dispose(); _depth?.Dispose(); (_view, _target, _depths, _flat, _colour, _depth) = (null, null, null, null, null, null); }

    public void Dispose()
    {
        Let();
        foreach (var m in _made.Values) m.Dispose();
        _made.Clear();
        foreach (IDisposable d in new IDisposable[] { _vertex, _pixel, _layout, _values, _soft, _over, _raster }) d.Dispose();
    }
}
