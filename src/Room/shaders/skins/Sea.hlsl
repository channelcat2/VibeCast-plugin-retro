// The bottom of a warm sea: light that falls through waves, kelp, fish, and things that sank long ago.
#include "skin.hlsli"

static const float3 Deep = float3(0.004, 0.050, 0.105);

float3 Water(float3 d, float t)
{
    float h = d.y;
    float3 c = lerp(float3(0.010, 0.150, 0.235), float3(0.030, 0.48, 0.58), smoothstep(0.02, 0.75, h));
    c = lerp(Deep * 1.25, c, smoothstep(-0.10, 0.26, h));
    // The waves, seen from below.
    if (h > 0.10)
    {
        float2 p = d.xz / h * 2.6;
        float w = Waves(p * 0.35, t * 1.2);
        c += float3(0.35, 1.0, 0.95) * w * smoothstep(0.10, 0.55, h) * 0.75;
    }
    float3 s = normalize(float3(-0.28, 0.80, -0.62));
    float up = saturate(dot(d, s));
    c += float3(0.55, 1.15, 1.0) * Pow(up, 9) * 0.55 + float3(1.0, 1.2, 1.0) * Pow(up, 60) * 1.0;
    // Rays come from there.
    float3 x = normalize(cross(s, float3(0, 0, 1))), y = cross(s, x);
    float a = atan2(dot(d, y), dot(d, x));
    float ray = Noise(float3(a * 5, t * 0.16, 1)) * Noise(float3(a * 11, t * 0.23, 5)) * 2.2;
    c += float3(0.10, 0.42, 0.42) * smoothstep(0.35, 1.1, ray) * smoothstep(-0.15, 0.35, h) * (1 - Pow(up, 4)) * 0.85;
    // Rocks far away, two rows of them.
    float turn = atan2(d.x, -d.z);
    [unroll] for (int k = 0; k < 2; k++)
    {
        float top = -0.01 + (k ? 0.16 : 0.24) * Pow(Noise(float3(turn * (k ? 7 : 4.2) + k * 9, 3, k)), 2.2) + 0.012 * Noise(float3(turn * 40, 1, k));
        c = lerp(c, lerp(float3(0.008, 0.135, 0.20), float3(0.004, 0.080, 0.135), k), smoothstep(top + 0.004, top - 0.004, h) * 0.85);
    }
    return c;
}

/// How far something is from a whale that swims to the right, one metre being its length.
float Whale(float2 p, float t)
{
    p.y -= 0.035 * sin(t * 0.8 - p.x * 2.4);
    float body = length((p - float2(0.12, 0)) * float2(1, lerp(3.4, 2.7, saturate(p.x + 0.4)))) - 0.37;
    float tail = max(abs(p.y - 0.02 - 0.06 * sin(t * 0.8 + 1)) - 0.05 * saturate((p.x + 0.62) * 2.2 + 0.2), max(-p.x - 0.56, p.x + 0.1));
    float2 f = p - float2(-0.57, 0.02 + 0.06 * sin(t * 0.8 + 1)); f.y = abs(f.y);
    float fluke = max(abs(f.x + f.y * 0.55) - 0.045 + f.y * 0.22, f.y - 0.16);
    float2 g = mul(Turn(0.9), p - float2(0.18, -0.11));
    float fin = length(g * float2(1, 3.4)) - 0.13;
    return min(min(body, tail), min(fluke, fin));
}

float4 Sea(V v) : SV_Target
{
    Object o = Objects[v.Id];
    float3 edge = Come(o, v.At, v.Pos.xy);
    uint part = v.Matter - OWN;
    float t = Eye.w;
    float3 d = normalize(v.At - Eye.xyz), n = normalize(v.Normal), c = 0;
    float x = v.At.x + o.Extra.x;
    if (part == 0)
    {
        c = Water(d, t);
        // A whale, once in a while.
        float u = frac(t / 70 + 0.22) * 70;
        float2 w = float2((d.x / max(-d.z, 0.05)) * 26 + 34 - u * 1.5, (d.y / max(-d.z, 0.05)) * 26 - 7.2 - 1.2 * sin(u * 0.13)) / 11;
        if (d.z < 0 && abs(w.x) < 1 && abs(w.y) < 0.6) { float e = Whale(w, t); c = lerp(c, float3(0.010, 0.115, 0.185) + float3(0.02, 0.11, 0.12) * saturate(w.y * 5 + 0.5), smoothstep(0.012, -0.012, e) * 0.80); }
        return Behind(o, float4(c + edge, 0));
    }
    if (part == 1)
    {
        float2 p = float2(x, v.At.z);
        float q = p.y * 22 + 5 * Noise(float3(p * 1.2, 1)) + 1.5 * Noise(float3(p * 4, 4));
        float seen = Seen(v.At, 0.10);
        Surface s = Plain(v, lerp(float3(0.42, 0.36, 0.23), float3(0.60, 0.52, 0.34), 0.5 + 0.5 * sin(q) * seen) * (0.85 + 0.3 * Clouds(float3(p * 0.9, 0))), 0.9);
        s.Normal = normalize(n + float3(0.08 * cos(q * 0.5), 0, 0.42 * cos(q)) * seen);
        Bumps(s, float3(p.x, 0, p.y), 0.012, 0.5);
        c = Shade(v.At, s, n, Corner(v), 0, 0);
    }
    else if (part == 2)
    {
        // Kelp: light shines through it.
        float along = v.Uv.y;
        Surface s = Plain(v, lerp(float3(0.045, 0.110, 0.030), float3(0.20, 0.27, 0.050), along) * (0.8 + 0.4 * Noise(float3(v.Uv.x * 3, along * 30, 1))), 0.5);
        c = Shade(v.At, s, n, 1, 0, 0) + s.Colour * float3(0.30, 0.65, 0.40) * (0.4 + 0.6 * saturate(d.y + 0.5)) * (0.6 + 0.8 * Waves(v.At.xz + v.At.y * 0.3, t));
    }
    else if (part == 3)
    {
        // Rock and coral, by the colour of the thing.
        float k = Clouds(v.Own * 14);
        Surface s = Plain(v, o.Tint.rgb * (0.55 + 0.9 * k), 0.8);
        Bumps(s, v.Own, 0.010, 1.2);
        c = Shade(v.At, s, n, Corner(v), 0, 0) + o.Tint.rgb * 0.10 * saturate(1 - abs(dot(n, -d)));
    }
    else if (part == 4)
    {
        // A fish. Its nose is at 0.5, its tail at -0.5.
        float2 p = v.Own.xy;
        float3 one = o.Tint.rgb, two = one.r > one.b ? float3(1.0, 0.95, 0.85) : float3(1.0, 0.82, 0.12);
        float band = one.r > one.b ? smoothstep(0.06, 0.045, abs(abs(p.x - 0.06) - 0.17) + 0.02 * sin(p.y * 30)) : smoothstep(0.03, 0.05, p.y + 0.10 * p.x) * 0.9;
        float3 k = lerp(one, two, band * step(-0.30, p.x));
        k *= lerp(0.65, 1.1, smoothstep(-0.2, 0.2, p.y * -1 + 0.1));
        float eye = length(p - float2(0.355, 0.035)); k = lerp(k, eye < 0.022 ? 0.01 : 0.95, step(eye, 0.040));
        Surface s = Plain(v, k, 0.35); s.Coat = 0.4;
        float2 g = p * 46; g.x += 0.5 * (floor(g.y) % 2);
        s.Colour *= 0.88 + 0.24 * smoothstep(0.5, 0.2, length(frac(g) - 0.5)) * Seen(v.At, 0.01);
        c = Shade(v.At, s, n, 1, 0, 0) + k * 0.10;
        c += float3(0.7, 1.0, 1.0) * Pow(saturate(n.y), 3) * Waves(v.At.xz * 2, t) * 0.30;
    }
    else if (part == 5)
    {
        // Columns and stones of a town that sank: marble with moss where it is not steep.
        float k = Clouds(v.At * 5 + float3(o.Extra.x * 5, 0, 0));
        float moss = saturate(n.y * 1.4 + k * 1.6 - 0.75);
        Surface s = Plain(v, lerp(float3(0.34, 0.38, 0.35) * (0.6 + 0.8 * k), float3(0.050, 0.120, 0.045), moss), 0.75);
        Bumps(s, v.Own, 0.016, 0.8);
        c = Shade(v.At, s, n, Corner(v), 0, 0);
    }
    else if (part == 6)
    {
        // Gold and stones in the chest.
        Surface s = Plain(v, float3(1.0, 0.68, 0.20), 0.25); s.Metal = 1;
        float2 g = floor(v.Own.xz * 90); s.Normal = normalize(n + 0.9 * (float3(Any(g.x, g.y), Any(g.y, g.x), Any(g.x + 5, g.y)) - 0.5));
        float k = Any(g.x + 1, g.y + 2);
        if (k > 0.86) { s.Colour = Hue(k * 37); s.Metal = 0; }
        c = Shade(v.At, s, n, 1, 0, 0) + s.Colour * 0.65 + 2.2 * Pow(0.5 + 0.5 * sin(t * 1.7 + k * 90), 40);
    }
    else if (part == 7)
    {
        // The side of a ship that sank: planks with tar between them, moss from below, and barnacles.
        float2 p = float2(x, v.At.y);
        float row = floor(p.y / 0.092), f = frac(p.y / 0.092), end = frac(p.x / 1.7 + Any(row, 2)), k = Any(row, floor(p.x / 1.7 + Any(row, 2)));
        float grain = Noise(float3(p.x * 6, p.y * 130, row));
        float moss = saturate(Noise(float3(p * 5.5, 3)) * 1.6 - 0.45 - p.y * 0.42);
        float3 of = lerp(float3(0.300, 0.165, 0.075), float3(0.420, 0.255, 0.125), k) * (0.62 + 0.62 * grain);
        of = lerp(of, float3(0.050, 0.150, 0.070), moss * 0.75);
        float px = max(fwidth(p.y) / 0.092, 1e-4), gap = smoothstep(0.045 + px, 0.045 - px, min(f, 1 - f)), cut = smoothstep(0.0022 + px * 0.05, 0.0022 - px * 0.05, min(end, 1 - end));
        of *= 1 - 0.80 * max(gap, cut);
        // Nails beside the ends of each plank.
        float2 q = float2((min(end, 1 - end) * 1.7 - 0.022), (abs(f - 0.5) - 0.27) * 0.092);
        of = lerp(of, float3(0.10, 0.075, 0.05) * 0.5, smoothstep(0.0065, 0.0045, length(q)));
        float3 b = float3(0, (f - 0.5) * 0.30, 1);
        c = Walled(v, of, normalize(b), float3(0.95, 1.25, 1.15));
        c += of * float3(0.5, 1.0, 0.9) * Waves(float2(p.x, p.y * 0.8) * 1.2, t) * 0.55;
    }
    else if (part == 8)
    {
        // Light from inside of the ship behind each game: pale water that moves a little.
        float r = length(v.Own.xy), up = v.Own.y * 0.5 + 0.5;
        c = lerp(float3(0.050, 0.300, 0.330), float3(0.36, 0.92, 0.80), up) * (1.02 - 0.55 * r * r) * lerp(0.6, 1, Corner(v));
        c *= 0.86 + 0.30 * Waves(float2(x, v.At.y) * 2.2, t * 0.8);
    }
    else if (part == 9)
    {
        // A jellyfish glows from inside.
        float nv = abs(dot(n, -d));
        float rim = Pow(1 - nv, 1.8), beat = 0.7 + 0.3 * sin(t * o.Leaf.y + o.Leaf.z);
        float rib = Pow(0.5 + 0.5 * cos(atan2(v.Own.z, v.Own.x) * 16), 4) * step(v.Own.y, 0.09);
        c = o.Tint.rgb * (0.16 + 1.1 * rim + 0.35 * rib) * beat + float3(0.5, 0.9, 1.0) * rim * 0.18;
        float air = exp(-length(v.At - Eye.xyz) * Air.z);
        return float4((c * air + edge) * 0.9, 0.18 * air + 0.25 * rim * air);
    }
    else
    {
        // Shafts of light that stand in the water.
        float2 q = v.Uv;
        float s = Pow(saturate(sin(q.x * 3.14159)), 1.5) * smoothstep(0, 0.45, q.y) * smoothstep(1.0, 0.8, q.y);
        float w = 0.35 + 0.65 * Noise(float3(q.x * 5 + o.More.z * 7, t * 0.22, o.More.z)), z = 0.55 + 0.45 * sin(t * 0.19 + o.More.z * 2.1);
        return float4(float3(0.18, 0.62, 0.60) * s * w * z * 0.16 * (1 - saturate(o.Extra.y >= 1.5 && Wave.w >= 0 ? 0.5 : 0)), 0);
    }
    return Behind(o, float4(Aired(v.At, c) + edge, 0));
}
