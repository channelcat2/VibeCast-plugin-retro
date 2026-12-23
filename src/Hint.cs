using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace VibeCast.Retro;

/// <summary>A few words over the picture of a game, drawn by the game's own thread. BGRA, with its colours already multiplied by how solid they are.</summary>
internal sealed record Words(byte[] Pixels, int Width, int Height);

/// <summary>Draws <see cref="Words"/> near the bottom of the screen, or pieces of them anywhere.</summary>
internal sealed unsafe class Hint : IDisposable
{
    private const string Code = """
        cbuffer C : register(b0) { float4 at; float4 how; } // at: corner and size in pixels. how: strength, HDR or not, white in nits.
        Texture2D<float4> words : register(t0);
        float4 VS(uint i : SV_VertexID) : SV_Position { return float4((i & 1) * 4.0 - 1, 1 - (i >> 1) * 4.0, 0, 1); }
        float4 PS(float4 p : SV_Position) : SV_Target
        {
            float2 q = floor(p.xy) - at.xy;
            if (any(q < 0) || any(q >= at.zw)) discard;
            float4 c = words.Load(int3(q, 0));
            if (how.y > 0 && c.a > 0)
            {
                float3 l = pow(saturate(c.rgb / c.a), 2.2);
                l = mul(float3x3(0.6274, 0.3293, 0.0433, 0.0691, 0.9195, 0.0114, 0.0164, 0.0880, 0.8956), l) * how.z / 10000;
                float3 m = pow(l, 0.1593017578);
                c.rgb = pow((0.8359375 + 18.8515625 * m) / (1 + 18.6875 * m), 78.84375) * c.a;
            }
            return c * how.x;
        }
        """;
    private readonly ID3D11VertexShader _vertex;
    private readonly ID3D11PixelShader _pixel;
    private readonly ID3D11Buffer _values;
    private readonly ID3D11BlendState _over;
    private readonly ID3D11ShaderResourceView _view;
    private readonly int _width, _height;
    public Words Of { get; }

    public Hint(ID3D11Device device, Words words)
    {
        (Of, _width, _height) = (words, words.Width, words.Height);
        _vertex = device.CreateVertexShader(Made.Value.Vertex);
        _pixel = device.CreatePixelShader(Made.Value.Pixel);
        _values = device.CreateBuffer(new BufferDescription(32, BindFlags.ConstantBuffer));
        _over = device.CreateBlendState(new BlendDescription(Blend.One, Blend.InverseSourceAlpha));
        fixed (byte* p = words.Pixels)
        {
            using var picture = device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)_width, (uint)_height, 1, 1, BindFlags.ShaderResource, ResourceUsage.Immutable), [new SubresourceData((nint)p, (uint)_width * 4)]);
            _view = device.CreateShaderResourceView(picture);
        }
    }

    public void Draw(ID3D11DeviceContext context, ID3D11RenderTargetView target, int width, int height, float strength, bool hdr, float white)
    {
        Begin(context, target);
        Put(context, (width - _width) / 2, height - _height - height / 18, new(0, 0, _width, _height), strength, hdr, white);
        End(context);
    }

    /// <summary>Puts a piece there. Between <see cref="Begin"/> and <see cref="End"/>, as many as there are.</summary>
    public void Put(ID3D11DeviceContext context, int x, int y, Far.Piece from, float strength, bool hdr, float white)
    {
        if (from.W <= 0 || from.H <= 0) return;
        var v = stackalloc float[8] { x - from.X, y - from.Y, _width, _height, strength, hdr ? 1 : 0, white, 0 };
        context.UpdateSubresource(_values, 0, null, (nint)v, 0, 0);
        context.RSSetViewport(x, y, from.W, from.H); // Nothing outside of it is even looked at.
        context.Draw(3, 0);
    }

    /// <summary>Puts a piece of another picture there, which is as these words are: with its colours already multiplied. Also between those two.</summary>
    public void Put(ID3D11DeviceContext context, nint picture, int width, int height, int x, int y, Far.Piece from, bool hdr, float white)
    {
        void Take(nint view) => ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)(*(nint**)context.NativePointer)[8])(context.NativePointer, 0, 1, &view);
        Take(picture);
        var v = stackalloc float[8] { x - from.X, y - from.Y, width, height, 1, hdr ? 1 : 0, white, 0 };
        context.UpdateSubresource(_values, 0, null, (nint)v, 0, 0);
        context.RSSetViewport(x, y, from.W, from.H);
        context.Draw(3, 0);
        context.PSSetShaderResource(0, _view);
    }

    public void Begin(ID3D11DeviceContext context, ID3D11RenderTargetView target)
    {
        context.OMSetRenderTargets(target);
        context.RSSetState(null);
        context.IASetInputLayout(null);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        context.VSSetShader(_vertex);
        context.PSSetShader(_pixel);
        context.PSSetConstantBuffer(0, _values);
        context.PSSetShaderResource(0, _view);
        context.OMSetBlendState(_over);
    }

    public void End(ID3D11DeviceContext context)
    {
        context.OMSetBlendState(null);
        context.PSSetShaderResource(0, null!);
    }

    public void Dispose() { _vertex.Dispose(); _pixel.Dispose(); _values.Dispose(); _over.Dispose(); _view.Dispose(); }

    private static readonly Lazy<(byte[] Vertex, byte[] Pixel)> Made = new(() => (Compile(Code, "VS", "vs_4_0"), Compile(Code, "PS", "ps_4_0")));
    internal static byte[] Compile(string source, string entry, string kind)
    {
        var code = System.Text.Encoding.ASCII.GetBytes(source);
        if (D3DCompile(code, code.Length, null, 0, 0, entry, kind, 1 << 15, 0, out var made, out _) < 0) throw new InvalidOperationException("The words over the game can't be drawn.");
        // A blob: its third and fourth functions are where it is and how long, its second lets go of it.
        var f = *(nint**)made;
        var data = ((delegate* unmanaged[Stdcall]<nint, nint>)f[3])(made);
        var all = new byte[(int)((delegate* unmanaged[Stdcall]<nint, nint>)f[4])(made)];
        Marshal.Copy(data, all, 0, all.Length);
        Marshal.Release(made);
        return all;
    }

    [DllImport("d3dcompiler_47", CharSet = CharSet.Ansi)] private static extern int D3DCompile(byte[] source, nint size, string? name, nint defines, nint include, string entry, string target, uint flags, uint effects, out nint code, out nint errors);
}
