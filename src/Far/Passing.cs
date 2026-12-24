using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using VibeCast.Core;
using VibeCast.Retro.Room;
using Vortice.Direct3D11;

namespace VibeCast.Retro.Far;

/// <summary>A game on its way to somebody else's PC.</summary>
/// <param name="From">The person who runs it.</param>
/// <param name="To">The one who runs it next.</param>
/// <param name="Now">Everything is ready there, so it is seen how it goes over. Before that, the game just goes on.</param>
internal sealed record Pass(string From, string To, bool Now);

/// <summary>
/// How that looks: the picture of the game goes back a little and floats, while light flows below it from the character of the one to that of the
/// other. The one throws the console to the other. Then it comes forward again. The game goes on in it all the time, but for the moment that it stands still.
/// </summary>
internal sealed class Passing(Avatar from, Avatar to, Color one, Color two, Words title, string console = "", (bool Right, bool Above) giver = default, (bool Right, bool Above)? taker = null)
{
    /// <summary>In seconds. The game is only handed over once its picture has gone back.</summary>
    public const double Away = 0.45, Back = 0.6, Least = 1.1;
    /// <summary>So long the console falls into the arms of the other once the game is there. Only then the picture comes forward.</summary>
    public const double Catch = 0.34;
    private const double Stands = 0.14;
    private const double Most = 12;
    public Avatar From => from;
    public Avatar To => to;
    public Color One => one;
    public Color Two => two;
    public Words Title => title;
    /// <summary>What the game is played on.</summary>
    public string Console => console;
    /// <summary>Where both are, as in the game: at the left or the right, and one above the other when they sit at the same side.</summary>
    public (bool Right, bool Above) Giver => giver;
    public (bool Right, bool Above) Taker { get; } = taker ?? (!giver.Right, false);
    public double Since { get; } = Entrance.Now;
    private double _landed = double.PositiveInfinity;

    /// <summary>The game is there.</summary>
    public void Land() => Interlocked.CompareExchange(ref _landed, Math.Max(Entrance.Now, Since + Least), double.PositiveInfinity);
    private double Landed => Math.Min(Volatile.Read(ref _landed), Since + Most);
    /// <summary>When the game was there. In the future while it is not.</summary>
    public double Landing => Landed;
    private double Comes => Landed + Catch + Stands;
    public bool Over(double now) => now >= Comes + Back;

    /// <summary>How far the picture is back, from 0 to 1.</summary>
    public float Out(double now)
    {
        static double Soft(double t) { t = Math.Clamp(t, 0, 1); return t * t * t * (t * (6 * t - 15) + 10); }
        return (float)(Soft((now - Since) / Away) * (1 - Soft((now - Comes) / Back)));
    }
    /// <summary>How much of the way the light has gone. It arrives when the game does.</summary>
    public float Way(double now)
    {
        var t = now - Since - 0.2;
        var flows = 0.86 * (1 - Math.Exp(-Math.Max(0, t) * 2.4));
        return (float)(now < Landed ? flows : flows + (1 - flows) * Math.Clamp((now - Landed) / 0.25, 0, 1));
    }
}

/// <summary>Follows on the page what is told of it, and gives it to whatever draws the game.</summary>
internal sealed class PassingOver(Retro retro)
{
    private Passing? _now;
    /// <summary>It is seen just now.</summary>
    public bool Going => _now is { } p && !p.Over(Entrance.Now);

    /// <summary>What is drawn from now on. The same as before, or null, when nothing has changed.</summary>
    /// <param name="seat">Where somebody sits in the game, for they stay there.</param>
    public Passing? See(Visual at, Pass? pass, GameSystem console, Func<string, (bool Right, int Up)?> seat)
    {
        if (_now is { } old && old.Over(Entrance.Now)) _now = null;
        if (pass is not { Now: true }) { _now?.Land(); return _now; }
        if (_now is not null || Stage.Faceless) return _now;
        var people = retro.Host.Server.People;
        var (from, to) = (people.FirstOrDefault(p => p.Id == pass.From), people.FirstOrDefault(p => p.Id == pass.To));
        var (one, two) = (seat(pass.From), seat(pass.To));
        var (right, other) = (one?.Right ?? two?.Right == false, two?.Right ?? one?.Right != true);
        var same = right == other;
        var above = same && one?.Up > two?.Up;
        Avatar Of(Person? p, bool plays) => new(Avatar.IdOf(p?.Avatar, p?.Face ?? ""), p?.Colour ?? 0) { Act = plays ? AvatarAct.Play : AvatarAct.Idle, Pad = PadSketch.InHand(console), Screen = new Vector2((plays ? other : right) ? -0.5f : 0.6f, 0.2f) };
        var (giver, taker) = (Of(from, false), Of(to, true));
        giver.Feel("\U0001F44B");
        return _now = new(giver, taker, Faces.Tone(from?.Colour ?? 0), Faces.Tone(to?.Colour ?? 0), PlayScreen.Drawn(at, $"{to?.Name ?? "Someone"} takes over", null), console.Id, (right, above), (other, same && !above));
    }
}

/// <summary>Draws a <see cref="Passing"/>.</summary>
internal sealed unsafe class PassingPainter : IDisposable
{
    private const string Code = """
        cbuffer C : register(b0) { float4 card; float4 how; float4 size; float4 one; float4 two; float4 ends; }
        // card: corner and size. how: how far back, HDR or not, nits of 1, seconds. size: of the screen, how much of the way, how round. ends: where the light begins and ends.
        Texture2D<float4> game : register(t0);
        SamplerState soft : register(s0);
        float4 VS(uint i : SV_VertexID) : SV_Position { return float4((i & 1) * 4.0 - 1, 1 - (i >> 1) * 4.0, 0, 1); }

        float Noise(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }
        float Box(float2 p, float2 half_, float r) { float2 q = abs(p) - half_ + r; return length(max(q, 0)) + min(max(q.x, q.y), 0) - r; }
        float3 Out(float3 l)
        {
            l = max(l, 0);
            if (how.y < 0.5) return pow(saturate(l), 1 / 2.2);
            l = mul(float3x3(0.6274, 0.3293, 0.0433, 0.0691, 0.9195, 0.0114, 0.0164, 0.0880, 0.8956), l) * how.z / 10000;
            float3 m = pow(saturate(l), 0.1593017578);
            return pow((0.8359375 + 18.8515625 * m) / (1 + 18.6875 * m), 78.84375);
        }
        float2 Curve(float t)
        {
            float2 mid = float2((ends.x + ends.z) / 2, max(ends.y, ends.w) + size.y * 0.115);
            if (abs(ends.x - ends.z) < 1) mid = float2(ends.x + (ends.x < size.x / 2 ? 0.55 : -0.55) * size.y, (ends.y + ends.w) / 2);
            return lerp(lerp(ends.xy, mid, t), lerp(mid, ends.zw, t), t); }

        float4 PS(float4 at : SV_Position) : SV_Target
        {
            float2 p = at.xy, uv = p / size.xy;
            float back = how.x, time = how.w, high = size.y;
            // Behind it, the light of the game itself on a dark wall.
            float3 wall = 0;
            for (int i = 0; i < 8; i++) { float a = i * 0.785 + 0.4; wall += game.SampleLevel(soft, 0.5 + (uv - 0.5) * 0.7 + float2(cos(a), sin(a)) * 0.09, 6).rgb; }
            float2 v = uv - 0.5;
            wall = wall / 8 * 0.16 * (1 - dot(v, v) * 1.3) + float3(0.0035, 0.0045, 0.009);
            float side = smoothstep(0.1, 0.9, abs(ends.x - ends.z) < 1 ? (ends.y < ends.w ? uv.y : 1 - uv.y) : ends.x < ends.z ? uv.x : 1 - uv.x);
            float3 tone = lerp(one.rgb, two.rgb, side);
            float3 c = wall * back;

            float2 half_ = card.zw / 2, mid = card.xy + half_;
            float d = Box(p - mid, half_, size.w);
            // A shadow, and a glow in the colours of both.
            c *= 1 - 0.55 * back * exp(-max(Box(p - mid - float2(0, high * 0.012), half_, size.w), 0) / (high * 0.022));
            float sweep = exp(-pow((uv.x - lerp(ends.x, ends.z, size.z) / size.x) * 3.2, 2));
            c += tone * back * exp(-max(d, 0) / (high * 0.03)) * (0.10 + 0.32 * sweep);

            // The way of the light: near enough to a curve that short pieces of it do.
            float near = 1e9, along = 0;
            float2 last = Curve(0);
            for (int k = 1; k <= 28; k++)
            {
                float2 next = Curve(k / 28.0), way = next - last;
                float t = saturate(dot(p - last, way) / dot(way, way)), far = length(p - last - way * t);
                if (far < near) { near = far; along = (k - 1 + t) / 28.0; }
                last = next;
            }
            float px = high / 1080;
            float there = smoothstep(size.z + 0.015, size.z - 0.03, along);
            float3 lit = lerp(one.rgb, two.rgb, smoothstep(0.15, 0.85, along));
            float runs = pow(0.5 + 0.5 * sin(along * 46 - time * 15), 3);
            c += back * lit * exp(-near / (2.0 * px)) * 0.10;
            c += back * there * lit * (exp(-near / (2.6 * px)) * (0.9 + 1.3 * runs) + exp(-near / (16 * px)) * (0.16 + 0.22 * runs));
            float head = length(p - Curve(size.z));
            c += back * (1 - smoothstep(0.97, 1, size.z)) * (lit + 0.5) * (exp(-head / (7 * px)) * 1.6 + exp(-head / (34 * px)) * 0.28);
            // Sparks that rise from it.
            for (int s = 0; s < 14; s++)
            {
                float n = s * 7.13, life = frac(time * (0.5 + 0.3 * Noise(n)) + Noise(n + 1)), where_ = Noise(float2(n, floor(time * (0.5 + 0.3 * Noise(n)) + Noise(n + 1))));
                if (where_ > size.z) continue;
                float2 q = Curve(where_) + float2((Noise(n + 2) - 0.5) * 60, -life * 90) * px;
                c += back * lerp(one.rgb, two.rgb, where_) * exp(-length(p - q) / (2.2 * px)) * 1.4 * (1 - life) * smoothstep(0, 0.1, life);
            }

            if (d < 1)
            {
                float2 t = (p - card.xy) / card.zw;
                float3 g = game.Sample(soft, t).rgb;
                g += tone * back * 0.55 * exp(d / (2.2 * px)) * (0.35 + sweep) * step(d, 0.5);
                c = lerp(c, g, saturate(0.5 - d));
            }
            c = Out(c);
            return float4(c + (Noise(p + frac(time)) - 0.5) / 512, 1);
        }
        """;

    private readonly ID3D11VertexShader _vertex;
    private readonly ID3D11PixelShader _pixel;
    private readonly ID3D11Buffer _values;
    private readonly ID3D11SamplerState _soft;
    private readonly AvatarPainter _people;
    private readonly Hint _title;
    private readonly ShowpiecePainter? _gear;
    private GearPose? _thrown;
    private bool _caught;
    private readonly nint _device, _context;
    public Passing Of { get; }

    public PassingPainter(ID3D11Device device, ID3D11DeviceContext context, Passing of)
    {
        Of = of;
        (_device, _context) = (device.NativePointer, context.NativePointer);
        _vertex = device.CreateVertexShader(Hint.Compile(Code, "VS", "vs_4_0"));
        _pixel = device.CreatePixelShader(Hint.Compile(Code, "PS", "ps_5_0"));
        _values = device.CreateBuffer(new BufferDescription(96, BindFlags.ConstantBuffer));
        _soft = device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp, TextureAddressMode.Clamp, TextureAddressMode.Clamp));
        _people = new(_device, _context);
        _title = new(device, of.Title);
        if (Kit.All.ContainsKey(of.Console)) _gear = new(device, context);
    }

    /// <summary>Both characters, before anything else, for that leaves nothing as it was.</summary>
    public void Prepare(int width, int high, float left)
    {
        var (w, h) = (Wide(high), Tall(high));
        var now = Entrance.Now;
        if (_gear is not null)
        {
            // It stands beside them, at the side where the other one is.
            var (size, room) = (h * 0.60f, Room(width, high, left));
            Spot At((bool Right, bool Above) who) => new(who.Right ? width - room - w * 0.80f : room + w * 0.80f, high * 0.035f + (who.Above ? Higher(high) : 0), size);
            var pose = Gear.Over(Of, At(Of.Giver), At(Of.Taker), high * (Of.Giver.Right == Of.Taker.Right ? 0.14f : 0.42f), now);
            _thrown = _gear.Draw(pose, now) ? pose : null;
            // Both follow it with their eyes.
            if (_thrown is not null)
                foreach (var (who, seat) in new[] { (Of.From, Of.Giver), (Of.To, Of.Taker) })
                {
                    var (aside, up) = ((pose.X - (seat.Right ? width - room : room)) / (width * 0.4f), (pose.Up - (seat.Above ? Higher(high) : 0) - h * 0.5f) / (high * 0.35f));
                    lock (who) who.Screen = new(Math.Clamp(aside, -1, 1), Math.Clamp(up, -0.6f, 1));
                }
            if (!_caught && now >= Of.Landing + Passing.Catch) { _caught = true; lock (Of.To) Of.To.Feel("\U0001F389"); }
        }
        _people.Draw([new(Of.From, 0, 0, w, h, AvatarFrame.Bust, Of.Giver.Right ? -0.42f : 0.42f, 0.5f), new(Of.To, w, 0, w, h, AvatarFrame.Bust, Of.Taker.Right ? -0.42f : 0.42f, 0.5f)], w * 2, h, now);
    }
    /// <summary>The middle of a character, from the edge: beside the picture where there is room, else over its corners.</summary>
    private static float Room(int width, int height, float left) => Math.Max(Wide(height) * 0.62f, Math.Min(left / 2, width * 0.2f));
    private static int Tall(int high) => (int)(high * 0.30);
    /// <summary>From one to another above them.</summary>
    private static int Higher(int high) => (int)(high * 0.34);
    private static int Wide(int high) => (int)(high * 0.29);

    /// <param name="game">The picture as light, as large as it is when it is not back.</param>
    public void Draw(ID3D11DeviceContext context, ID3D11RenderTargetView target, int width, int height, (ID3D11ShaderResourceView View, float X, float Y, float W, float H) game, bool hdr, float white)
    {
        var now = Entrance.Now;
        var back = Of.Out(now);
        // It floats a little.
        var small = 1 - 0.27f * back;
        var (w, h) = (game.W * small, game.H * small);
        var (x, y) = (game.X + (game.W - w) / 2, game.Y + (game.H - h) / 2 + height * back * (0.004f * MathF.Sin((float)(now - Of.Since) * 2.2f) - 0.012f));
        var (cw, ch) = (Wide(height), Tall(height));
        var room = Room(width, height, x);
        var low = height - ch - (int)(height * 0.035);
        var hands = low + ch * 0.80f;
        static Vector4 Light(Color c) => new(MathF.Pow(c.R / 255f, 2.2f), MathF.Pow(c.G / 255f, 2.2f), MathF.Pow(c.B / 255f, 2.2f), 1);
        var v = stackalloc Vector4[6];
        v[0] = new(x, y, w, h);
        v[1] = new(back, hdr ? 1 : 0, 80, (float)(now - Of.Since));
        v[2] = new(width, height, Of.Way(now), height * 0.022f * back);
        (v[3], v[4]) = (Light(Of.One), Light(Of.Two));
        float Middle((bool Right, bool Above) who) => who.Right ? width - room : room;
        float Hands((bool Right, bool Above) who) => hands - (who.Above ? Higher(height) : 0);
        v[5] = new(Middle(Of.Giver), Hands(Of.Giver), Middle(Of.Taker), Hands(Of.Taker));
        context.ClearState();
        context.UpdateSubresource(_values, 0, null, (nint)v, 0, 0);
        context.OMSetRenderTargets(target);
        context.RSSetViewport(0, 0, width, height);
        context.IASetPrimitiveTopology(Vortice.Direct3D.PrimitiveTopology.TriangleList);
        context.VSSetShader(_vertex);
        context.PSSetShader(_pixel);
        context.PSSetConstantBuffer(0, _values);
        context.PSSetSampler(0, _soft);
        context.PSSetShaderResource(0, game.View);
        context.Draw(3, 0);

        _title.Begin(context, target);
        float Below(double after)
        {
            var up = Math.Clamp((now - Of.Since - after) / 0.5, 0, 1);
            up = 1 + 2.2 * Math.Pow(up - 1, 3) + 1.2 * Math.Pow(up - 1, 2);
            return (float)((1 - Math.Min(up, back * 1.15)) * (ch + height * 0.04));
        }
        // The one who gets it comes a little later.
        // Whoever is above somebody comes from the edge beside them.
        int Aside((bool Right, bool Above) who, double after) => who.Above ? (int)(Below(after) * 1.6f) * (who.Right ? 1 : -1) : 0;
        void Put(int which, (bool Right, bool Above) who, double after)
        {
            var below = who.Above ? -Higher(height) : (int)Below(after);
            var top = low + below;
            _title.Put(context, _people.Picture, cw * 2, ch, (int)(Middle(who) - cw / 2f) + Aside(who, after), top, new(which * cw, 0, cw, Math.Min(ch, height - top)), hdr, white);
        }
        Put(0, Of.Giver, 0.05);
        Put(1, Of.Taker, 0.15);
        // It comes and goes with whoever has it.
        if (_thrown is { } gear)
        {
            var (owner, after) = now < Of.Landing ? (Of.Giver, 0.05) : (Of.Taker, 0);
            if (gear.Lands) gear = gear with { X = gear.X + Aside(owner, after) };
            _gear!.Put(_title, gear, height, gear.Lands && !owner.Above ? Below(after) : 0, hdr, white);
        }
        _title.Put(context, (width - Of.Title.Width) / 2, (int)(height * 0.028f - (1 - back) * height * 0.09f), new(0, 0, Of.Title.Width, Of.Title.Height), back, hdr, white);
        _title.End(context);
    }

    public void Dispose() { _people.Dispose(); _gear?.Dispose(); _title.Dispose(); _vertex.Dispose(); _pixel.Dispose(); _values.Dispose(); _soft.Dispose(); }
}
