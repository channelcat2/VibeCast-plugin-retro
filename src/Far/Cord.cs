using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;

namespace VibeCast.Retro.Far;

/// <summary>An end of the cable on the screen, and which way the cable goes from there, 1 long. More than 0 is down.</summary>
internal readonly record struct Tip(Vector2 At, Vector2 Way);

/// <summary>
/// The cable from the console of a shared game to the controller in the hands of whoever runs the game. It comes out of the console once that stands,
/// follows the hands, and goes back in before the console is thrown to somebody else. For the thread that draws.
/// </summary>
internal sealed class Cord
{
    public const int Most = 32;
    private const float Out = 2.4f, In = 6, Lift = 5;
    private double _last;
    private float _held;
    private Tip? _pad;

    /// <summary>In whose controller it is, or was until just now.</summary>
    public string Owner { get; private set; } = "";
    /// <summary>How much of it is out of the console, from 0 to 1.</summary>
    public float Reach { get; private set; }

    /// <summary>Goes on to this moment.</summary>
    /// <param name="stands">The console stands where it belongs, so the cable may come out.</param>
    /// <param name="lands">It is on the ground, and not in the air.</param>
    /// <param name="pad">Where it goes into the controller of <see cref="Owner"/>. Null while they have none in their hands.</param>
    public void Step(double now, string owner, bool stands, bool lands, Tip? pad)
    {
        var dt = (float)Math.Clamp(now - _last, 0, 0.1);
        _last = now;
        if (!lands) Reach = 0;
        if (Owner != owner)
        {
            // First out of the old one.
            Reach = Math.Max(0, Reach - In * dt);
            if (Reach > 0) { Follow(pad, dt); return; }
            (Owner, _pad, _held) = (owner, null, 0);
            return;
        }
        Follow(pad, dt);
        Reach = Math.Clamp(Reach + (stands && _pad is not null ? Out : -In) * dt, 0, 1);
    }

    private void Follow(Tip? pad, float dt)
    {
        // It is in the controller from the start, and only put down when that is.
        if (pad is not null && _pad is null) _held = 1;
        _held = Math.Clamp(_held + (pad is null ? -Lift : Lift) * dt, 0, 1);
        _pad = pad ?? _pad;
    }

    /// <summary>Its line from the console, as points with half its thickness there, or nothing while it is all in the console.</summary>
    /// <param name="unit">How many pixels one is on a screen 1080 high.</param>
    /// <param name="floor">The height of the ground, in pixels from the upper edge.</param>
    public Vector3[] Line(Tip port, float floor, float unit)
    {
        if (_pad is not { } pad || Reach <= 0) return [];
        // While the hands are at something else, its end lies on the ground before them.
        var held = Gear.Soft(_held);
        var rest = new Vector2(pad.At.X + (port.At.X - pad.At.X) * 0.2f, floor - 2 * unit);
        pad = new(Vector2.Lerp(rest, pad.At, held), Vector2.Normalize(Vector2.Lerp(new(Math.Sign(port.At.X - pad.At.X), 0.01f), pad.Way, held)));
        return Between(port, pad, floor, unit, Gear.Soft(Reach));
    }

    private static Vector2 Soft(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t) =>
        0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * (t * t) + (3 * b - a - 3 * c + d) * (t * t * t));

    /// <summary>From the one end to the other: it hangs down from both, and lies on the ground between them.</summary>
    internal static Vector3[] Between(Tip port, Tip pad, float floor, float unit, float reach)
    {
        const float thick = 1.35f;
        var low = floor - (thick + 0.4f) * unit;
        Vector2 Above(Vector2 p) => p with { Y = Math.Min(p.Y, low) };
        var (a, b) = (port.At, pad.At);
        var aside = b.X - a.X;
        ReadOnlySpan<Vector2> way =
        [
            a, Above(a + port.Way * 7 * unit), Above(new(a.X + port.Way.X * 9 * unit + aside * 0.14f, low - 1 * unit)), Above(new(a.X + aside * 0.45f, low)),
            Above(new(b.X - aside * 0.16f, low - 2 * unit)), Above(b + pad.Way * 12 * unit), b,
        ];
        // A soft line through all of them, of points as far from each other as the next.
        const int fine = 12;
        var all = new Vector2[(way.Length - 1) * fine + 1];
        for (var i = 0; i < all.Length; i++)
        {
            var k = Math.Min(i / fine, way.Length - 2);
            var t = (i - k * fine) / (float)fine;
            all[i] = Above(Soft(way[Math.Max(k - 1, 0)], way[k], way[k + 1], way[Math.Min(k + 2, way.Length - 1)], t));
        }
        var length = 0f;
        for (var i = 1; i < all.Length; i++) length += Vector2.Distance(all[i - 1], all[i]);
        var (line, whole) = (new Vector3[Most], length * Math.Clamp(reach, 0.001f, 1));
        var (at, gone) = (1, 0f);
        for (var i = 0; i < Most; i++)
        {
            var want = whole * i / (Most - 1);
            float piece;
            while (gone + (piece = Vector2.Distance(all[at - 1], all[at])) < want && at < all.Length - 1) { gone += piece; at++; }
            var p = Vector2.Lerp(all[at - 1], all[at], piece < 1e-4f ? 0 : Math.Clamp((want - gone) / piece, 0, 1));
            // Thicker where it is plugged in, at both ends.
            var end = Math.Min(want, whole - want) / unit;
            line[i] = new(p, unit * (thick + 1.3f * Math.Clamp((5.5f - end) / 1.5f, 0, 1)));
        }
        return line;
    }
}

/// <summary>Draws a <see cref="Cord"/> right onto the screen.</summary>
internal sealed unsafe class CordPainter : IDisposable
{
    private const string Code = """
        cbuffer C : register(b0) { float4 how; float4 way[32]; } // how: HDR or not, white in nits, how solid. way: a point and half the thickness there.
        float4 VS(uint i : SV_VertexID) : SV_Position { return float4((i & 1) * 4.0 - 1, 1 - (i >> 1) * 4.0, 0, 1); }
        float4 PS(float4 at : SV_Position) : SV_Target
        {
            float2 p = at.xy, off = 0;
            float near = 1e9, thick = 1;
            for (int i = 0; i < 31; i++)
            {
                float2 a = way[i].xy, b = way[i + 1].xy - a;
                float t = saturate(dot(p - a, b) / max(dot(b, b), 1e-6));
                float2 o = p - a - b * t;
                float r = lerp(way[i].z, way[i + 1].z, t), d = length(o) - r;
                if (d < near) { near = d; off = o; thick = r; }
            }
            // Its dark edge sets it apart from whatever is behind it.
            float solid = saturate(0.5 - near), rim = saturate(1.6 - near) * 0.45;
            float a = max(solid, rim) * how.z;
            if (a <= 0) discard;
            float2 n = off / max(thick, 0.01);
            float up = sqrt(saturate(1 - dot(n, n))), lit = saturate(dot(float3(n, up), normalize(float3(-0.4, -0.75, 0.6))));
            float3 c = lerp(0.012, float3(0.085, 0.090, 0.105) + float3(0.24, 0.25, 0.27) * lit * lit + 0.30 * pow(lit, 14), solid / max(max(solid, rim), 0.001));
            if (how.x > 0)
            {
                c = mul(float3x3(0.6274, 0.3293, 0.0433, 0.0691, 0.9195, 0.0114, 0.0164, 0.0880, 0.8956), c) * how.y / 10000;
                float3 m = pow(c, 0.1593017578);
                c = pow((0.8359375 + 18.8515625 * m) / (1 + 18.6875 * m), 78.84375);
            }
            else c = pow(c, 1 / 2.2);
            return float4(c, 1) * a;
        }
        """;
    private static readonly Lazy<(byte[] Vertex, byte[] Pixel)> Compiled = new(() => (Hint.Compile(Code, "VS", "vs_4_0"), Hint.Compile(Code, "PS", "ps_4_0")));
    /// <summary>Done before a picture needs it, for it takes a while.</summary>
    public static bool Warm() => Compiled.Value.Pixel.Length > 0;

    private const int Size = 16 * (Cord.Most + 1);
    private readonly ID3D11VertexShader _vertex;
    private readonly ID3D11PixelShader _pixel;
    private readonly ID3D11Buffer _values;
    private readonly ID3D11BlendState _over;

    public CordPainter(ID3D11Device device)
    {
        var (vertex, pixel) = Compiled.Value;
        (_vertex, _pixel) = (device.CreateVertexShader(vertex), device.CreatePixelShader(pixel));
        _values = device.CreateBuffer(new BufferDescription(Size, BindFlags.ConstantBuffer));
        _over = device.CreateBlendState(new BlendDescription(Blend.One, Blend.InverseSourceAlpha));
    }

    public void Draw(ID3D11DeviceContext context, ID3D11RenderTargetView target, Vector3[] line, float solid, bool hdr, float white)
    {
        if (line.Length != Cord.Most || solid <= 0) return;
        var v = stackalloc Vector4[Cord.Most + 1];
        v[0] = new(hdr ? 1 : 0, white, Math.Min(solid, 1), 0);
        var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        for (var i = 0; i < line.Length; i++)
        {
            v[i + 1] = new(line[i], 0);
            var (p, r) = (new Vector2(line[i].X, line[i].Y), new Vector2(line[i].Z + 2));
            (low, high) = (Vector2.Min(low, p - r), Vector2.Max(high, p + r));
        }
        var (x, y) = (MathF.Floor(low.X), MathF.Floor(low.Y));
        context.UpdateSubresource(_values, 0, null, (nint)v, 0, 0);
        context.OMSetRenderTargets(target);
        context.OMSetBlendState(_over);
        context.RSSetState(null);
        context.RSSetViewport(x, y, MathF.Ceiling(high.X) - x, MathF.Ceiling(high.Y) - y); // Nothing outside of it is even looked at.
        context.IASetInputLayout(null);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        context.VSSetShader(_vertex);
        context.PSSetShader(_pixel);
        context.PSSetConstantBuffer(0, _values);
        context.Draw(3, 0);
        context.OMSetBlendState(null);
    }

    public void Dispose() { _vertex.Dispose(); _pixel.Dispose(); _values.Dispose(); _over.Dispose(); }
}
