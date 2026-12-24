// Inside of a console, as small as an electron: a town of chips, and light that runs through its streets.
#include "skin.hlsli"

/// A pulse goes along a line now and then. u: where on it, n: which line.
float Pulse(float u, float n, float t) { float r = Any(n, 3); return Pow(frac(-u * 0.32 + t * (0.45 + 0.7 * r) + r * 9), 18) * step(0.35, Any(n, floor(-u * 0.32 + t * (0.45 + 0.7 * r) + r * 9))); }

/// The lines on the board: x says how much copper is there, y how much light runs in it, z which colour it has, w how much is metal of a hole.
float4 Copper(float2 p, float t)
{
    // Bundles that run straight, and bend by half a right angle in between.
    float4 r = 0;
    [unroll] for (int k = 0; k < 2; k++)
    {
        float2 q = k ? float2(p.y + 40, p.x) : p;
        float lane = 1.32, big = floor(q.y / lane), side = Any(big, k * 5 + 1);
        float bend = lerp(0.18, 0.5, side), at = 2.7 * (side + 1), u = q.x / at + side * 7, f = frac(u);
        float shift = bend * (floor(u) + saturate((f - 0.5) * at / bend * 1.0)); // One step at 45 degrees in each piece of the way.
        float y = q.y - lane * big; float v = y - fmod(shift * (side > 0.5 ? 1 : 0.6), lane); v += v < 0 ? lane : 0;
        float n = floor(v / 0.066), d = abs(frac(v / 0.066) - 0.5) * 0.066, id = big * 31 + n + k * 77;
        if (n > 13 || n < 1 || Any(id, 2) < 0.28) continue;
        float px = max(fwidth(p.x), fwidth(p.y)), w = 0.0115;
        float line_ = smoothstep(w + px, w - px, d) * saturate(1.6 - px * 40);
        if (k == 1 && r.x > 0.1) continue;
        r.x = max(r.x, line_);
        r.y += (line_ + 0.35 * exp(-d * 70)) * Pulse(q.x, id, t);
        r.z = side > 0.6 ? 1 : side > 0.3 ? 0.5 : 0;
    }
    float2 g = floor(p / 0.33), c = (g + 0.5) * 0.33; float e = length(p - c), wx = max(fwidth(p.x), 1e-4);
    if (Any(g.x, g.y + 3) > 0.80) { r.w = smoothstep(0.034 + wx, 0.034 - wx, e) * smoothstep(0.016 - wx, 0.016 + wx, e); r.x = max(r.x, smoothstep(0.045 + wx, 0.045 - wx, e)); r.y *= step(0.045, e); }
    return r;
}
float3 Current(float k) { return k > 0.75 ? float3(0.15, 1.3, 2.2) : k > 0.25 ? float3(0.35, 2.2, 0.55) : float3(2.3, 0.95, 0.12); }

float4 Machine(V v) : SV_Target
{
    Object o = Objects[v.Id];
    float3 edge = Come(o, v.At, v.Pos.xy);
    uint part = v.Matter - OWN;
    float t = Eye.w, x = v.At.x + o.Extra.x;
    float3 d = normalize(v.At - Eye.xyz), n = normalize(v.Normal), c = 0;
    if (part == 0)
    {
        // Far away the rest of the board stands up as a skyline, and numbers fall from above.
        float a = atan2(d.x, -d.z), h = d.y;
        c = lerp(float3(0.004, 0.075, 0.070), float3(0.002, 0.008, 0.018), smoothstep(-0.02, 0.45, h));
        [unroll] for (int k = 2; k >= 0; k--)
        {
            float s = 14 + 9 * k, i = floor(a * s + k * 0.3), u = frac(a * s + k * 0.3), r = Any(i, k + 2), top = (0.05 + 0.055 * k) * (0.5 + 1.3 * r * r) + 0.045 * k;
            if (h < top && u > 0.07 && u < 0.93)
            {
                float2 g = float2(floor(u * 9), floor(h * 210)); float seen = saturate(1.4 - fwidth(h) * 260);
                c = float3(0.004, 0.030, 0.032) * (3 - k) * 0.55 + float3(0.05, 0.55, 0.42) * 0.05;
                c += lerp(float3(0.10, 1.1, 0.7), float3(1.3, 0.55, 0.1), step(0.7, r)) * step(0.86, Hash(float3(g, i + floor(t * 1.5 + r * 9)))) * seen * (0.55 - 0.14 * k);
                c += float3(0.05, 0.8, 0.65) * exp(-abs(h - top) * 500) * 0.4;
            }
        }
        if (h > 0.10)
        {
            float2 q = float2(a * 26, h * 34); float col = floor(q.x), run = t * (1.6 + 3 * Any(col, 5)) + Any(col, 6) * 90, row = floor(q.y), tail = frac((q.y + run) / 22);
            float2 f = float2(frac(q.x) * 1.5 - 0.2, 1.15 - frac(q.y) * 1.3);
            float l = Letter((uint)(26 + 1.99 * Hash(float3(col, row, floor(t * 2 + Any(col, row) * 5)))), f) * saturate(1.7 - fwidth(q.x) * 4);
            c += lerp(float3(0.03, 0.65, 0.42), float3(0.9, 1.8, 1.4), step(tail, 0.05)) * l * Pow(1 - tail, 3) * step(0.45, Any(col, 9)) * 0.55 * smoothstep(0.10, 0.30, h);
        }
    }
    else if (part == 1)
    {
        float2 p = float2(x, v.At.z);
        float4 l = Copper(p, t);
        float weave = 0.5 + 0.25 * (sin(p.x * 420) * sin(p.y * 420)) * Seen(v.At, 0.012);
        Surface s = Plain(v, float3(0.006, 0.085, 0.050) * (0.7 + 0.5 * weave) * (0.85 + 0.3 * Clouds(float3(p, 1))), 0.26);
        s.Coat = 0.6;
        s.Colour = lerp(s.Colour, float3(0.030, 0.24, 0.13), l.x); s.Normal = normalize(n + 0);
        s.Colour = lerp(s.Colour, float3(0.92, 0.72, 0.34), l.w); s.Metal = l.w; s.Rough = lerp(s.Rough, 0.22, l.w);
        c = Shade(v.At, s, n, Corner(v), 0, 0);
        float far = length(v.At - Eye.xyz);
        c += Current(l.z) * l.y * 1.9;
        // White writing next to the parts.
        float2 g = floor(p / float2(1.32, 0.94)), q = p - g * float2(1.32, 0.94); float r = Any(g.x + 4, g.y);
        if (r > 0.45) { float2 w = (q - float2(0.42, 0.30)) / float2(0.062, -0.085) + float2(0, 1); uint a = r > 0.8 ? 2 : r > 0.6 ? 17 : 20; float m = Word(uint2(W4(a, 26 + (uint)(r * 97) % 10, 26 + (uint)(r * 977) % 10, 31), W4(31, 31, 31, 31)), w); c = lerp(c, c * 0.3 + 0.32 * Corner(v), m * saturate(1.7 - fwidth(p.x) * 50)); }
        c = lerp(c, float3(0.004, 0.075, 0.070), 1 - exp(-max(far - 4, 0) * 0.045));
    }
    else if (part == 2)
    {
        // Chips: black, with a light in their middle that shows how hard they think.
        Surface s = Plain(v, float3(0.020, 0.021, 0.024) * (0.8 + 0.4 * Noise(v.Own * 260) * Seen(v.At, 0.01)), 0.52);
        c = Shade(v.At, s, n, Corner(v), 0, 0);
        float k = o.Tint.x;
        if (n.y > 0.7 || n.z > 0.7)
        {
            float2 q = n.y > 0.7 ? v.Own.xz : v.Own.xy - float2(0, 0.5);
            float2 e = abs(q); float r = max(e.x, e.y);
            float ring = Stroke(r - 0.32, 0.008) + 0.6 * Stroke(r - 0.27, 0.004);
            float a = atan2(q.y, q.x) / 6.2832, run = Pow(frac(a - t * 0.35 + k), 5);
            c += Current(k) * ring * (0.18 + 1.7 * run);
            float2 g = floor((q + 0.22) / 0.055); if (all(e < 0.215)) { float on = step(0.52, Hash(float3(g, floor(t * 3 + Any(g.x, g.y) * 7)))); float2 f = abs(frac((q + 0.22) / 0.055) - 0.5); c += Current(k) * on * step(max(f.x, f.y), 0.33) * 0.75; }
        }
    }
    else if (part == 3)
    {
        Surface s = Plain(v, float3(0.80, 0.80, 0.82), 0.24); s.Metal = 1;
        c = Shade(v.At, s, n, Corner(v), 0, 0);
    }
    else if (part == 4)
    {
        // Lamps on the board blink, each in its own time.
        float on = step(0.45, Hash(float3(o.More.z, floor(t * (2 + 5 * o.Tint.y)), o.Tint.y * 50)));
        c = Current(o.Tint.x) * (on * 1.9 + 0.08) * (0.7 + 0.3 * saturate(dot(n, -d)));
    }
    else if (part == 5)
    {
        // Cans of the condensers: a sleeve with a stripe, and a lid of bare metal.
        float a = v.Uv.x;
        Surface s = Plain(v, o.Tint.rgb * 0.5, 0.30); s.Coat = 0.5;
        if (n.y > 0.7) { s.Colour = 0.78; s.Metal = 1; s.Rough = 0.28; float2 q = abs(v.Own.xz); s.Colour *= min(q.x, q.y) < 0.010 ? 0.35 : 1; }
        else if (n.x > 0.35 && n.z > 0.2) s.Colour = 0.62;
        c = Shade(v.At, s, n, Corner(v), 0, 0);
    }
    else if (part == 6)
    {
        // The large fan at the back.
        Surface s = Plain(v, float3(0.030, 0.045, 0.050), 0.35); s.Coat = 0.4;
        c = Shade(v.At, s, n, 1, 0, 0) + float3(0.02, 0.45, 0.40) * Pow(1 - abs(dot(n, d)), 2) * 0.5;
        c += Hue(0.42 + 0.12 * sin(t * 0.5 + v.At.y)) * saturate(length(v.Own.xy) * 1.1 - 0.35) * 0.16;
    }
    else if (part == 7) c = Hue(0.47 + 0.16 * sin(atan2(v.Own.y, v.Own.x) + t * 0.8)) * 2.1; // A ring of light around it.
    else if (part == 8)
    {
        if (o.Tint.y > 0.5)
        {
            // A window of light behind each game.
            float2 q = v.Uv; float up = 1 - q.y, side = abs(q.x - 0.5) * 2;
            c = lerp(float3(0.030, 0.190, 0.175), float3(0.100, 0.520, 0.400), smoothstep(0, 1, up)) * (1.05 - 0.45 * side * side) * lerp(0.55, 1, Corner(v));
            c += float3(0.02, 0.16, 0.13) * Strokes(v.At.y * 60 - t * 0.12, 0.05) * Seen(v.At, 0.01);
        }
        else
        {
            // The board that stands behind them: dark, so that its lines are seen but do not get in the way.
            float2 p = float2(x, v.At.y + 20.13);
            float4 l = Copper(p, t);
            float3 of = float3(0.012, 0.075, 0.052) * (0.9 + 0.25 * sin(p.x * 420) * sin(p.y * 420) * Seen(v.At, 0.012));
            of = lerp(of, float3(0.026, 0.165, 0.105), l.x); of = lerp(of, float3(0.62, 0.46, 0.18), l.w * 0.8);
            c = Walled(v, of, n, float3(0.85, 1.0, 1.0)) + Current(l.z) * l.y * 0.55;
        }
    }
    else
    {
        // Light that shoots up out of a chip.
        float s = Pow(saturate(sin(v.Uv.x * 3.14159)), 3), y = v.Uv.y;
        float g = step(0.4, frac(y * 14 - t * 2.2)) * 0.5 + 0.5;
        return float4(Current(o.Tint.x) * s * (1 - y) * (1 - y) * g * 0.34 * (0.7 + 0.3 * sin(t * 3 + o.More.z)) + edge * 0.2 * s, 0);
    }
    return Behind(o, float4(c + edge, 0));
}
