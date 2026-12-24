// The hall of a castle at night: fire, banners, and a dragon that goes around outside.
#include "skin.hlsli"

float3 Night(float3 d, float t)
{
    float h = d.y;
    float3 c = lerp(float3(0.040, 0.085, 0.18), float3(0.005, 0.009, 0.034), smoothstep(-0.02, 0.60, h));
    c += Stars(d, 0.16, t) * smoothstep(0.02, 0.25, h) * 1.1;
    float3 m = normalize(float3(0.30, 0.27, -1)); float3 x = normalize(cross(float3(0, 1, 0), m)), y = cross(m, x);
    float2 q = float2(dot(d, x), dot(d, y)) / 0.080; float r = length(q), px = fwidth(r);
    c += float3(0.42, 0.55, 0.80) * exp(-max(r - 1, 0) * 1.3) * 0.34;
    float face = 0.72 + 0.5 * Clouds(float3(q * 1.6, 4)) - 0.35 * smoothstep(0.5, 0.75, Noise(float3(q * 2.3, 9)));
    c = lerp(c, float3(1.55, 1.50, 1.32) * face, smoothstep(1 + px, 1 - px, r) * step(0, dot(d, m)));
    // Clouds go past, lit by the moon.
    float2 s = d.xz / max(h + 0.10, 0.03);
    float k = Clouds(float3(s * 0.9 + float2(t * 0.022, 0), t * 0.012)); k = smoothstep(0.44, 0.72, k) * smoothstep(0.0, 0.14, h);
    c = lerp(c, float3(0.035, 0.060, 0.125) + float3(0.55, 0.65, 0.85) * exp(-r * 0.60) * 0.55, k * 0.75);
    // Mountains with snow, and a tower with lights far off.
    float a = atan2(d.x, -d.z);
    [unroll] for (int i = 0; i < 3; i++)
    {
        float f = 3.2 + 2.6 * i, top = 0.030 + (0.25 - 0.075 * i) * Pow(Noise(float3(a * f + i * 5, i, 2)), 1.5) + 0.030 * Noise(float3(a * f * 5, i, 4)) + 0.010 * Noise(float3(a * f * 15, i, 6)) - 0.02 * i;
        float in_ = smoothstep(top + 0.002, top - 0.002, h);
        float snow = smoothstep(0.45, 0.62, Noise(float3(a * f * 14 + h * 40, h * 55, i)) * 0.7 + 0.3 * Noise(float3(a * f * 45, h * 160, i))) * smoothstep(top - 0.09, top, h);
        c = lerp(c, lerp(float3(0.030, 0.060, 0.120), float3(0.008, 0.017, 0.035), i / 2.0) + snow * float3(0.15, 0.20, 0.30) * (1 - i * 0.4), in_);
    }
    float2 w = float2(a + 0.42, h - 0.10); float tower = max(abs(w.x) - (w.y > 0.045 ? 0.024 : 0.018), w.y - 0.075 + 0.012 * step(0.5, frac(w.x * 120)));
    c = lerp(c, float3(0.007, 0.013, 0.028), smoothstep(0.001, -0.001, tower) * step(-0.2, w.y));
    c += float3(2.2, 0.95, 0.22) * smoothstep(0.004, 0.003, max(abs(abs(w.x) - 0.006) * 1.6, abs(w.y - 0.030) * 0.7)) * (0.8 + 0.2 * sin(t * 6));
    return c;
}

/// Blocks of stone with mortar between them. u goes along, v up.
Surface Stones(V v, float2 p, float2 size, float3 colour)
{
    p /= size; float row = floor(p.y); p.x += 0.5 * (row % 2) + 0.23 * Any(row, 1); float2 g = float2(floor(p.x), row), f = frac(p);
    float2 e = min(f, 1 - f) * size; float gap = min(e.x, e.y) + 0.006 * (Noise(v.Own * 40) - 0.5), k = Any(g.x, g.y);
    Surface s = Plain(v, colour * (0.55 + 0.7 * k) * (0.6 + 0.8 * Clouds(v.Own * 6 + k * 30)), 0.82);
    float in_ = smoothstep(0.004, 0.014, gap);
    s.Colour *= 0.28 + 0.72 * in_;
    float3 to = (e.x < e.y ? float3(sign(f.x - 0.5), 0, 0) : float3(0, sign(f.y - 0.5), 0)) * smoothstep(0.024, 0.008, gap) * in_;
    if (abs(v.Normal.y) > 0.7) to = to.xzy * float3(1, 1, -1); else if (abs(v.Normal.x) > 0.7) to = to.zyx;
    s.Normal = normalize(s.Normal + to * 0.6);
    Bumps(s, v.Own, 0.018, 1.0); Bumps(s, v.Own, 0.005, 0.6);
    return s;
}

float4 Keep(V v) : SV_Target
{
    Object o = Objects[v.Id];
    float3 edge = Come(o, v.At, v.Pos.xy);
    uint part = v.Matter - OWN;
    float t = Eye.w, x = v.At.x + o.Extra.x;
    float3 d = normalize(v.At - Eye.xyz), n = normalize(v.Normal), c = 0;
    // The torches hang at every pillar.
    float3 fire = 0; float pitch = 2.766, near = (floor((x - 0.40) / pitch + 0.5)) * pitch + 0.40;
    float3 to = float3(near - x, 1.60 - v.At.y, -1.36 - v.At.z); float dd = dot(to, to); float flick = 0.80 + 0.35 * Noise(float3(near * 3, t * 7, 1)) + 0.15 * sin(t * 13 + near * 5) * Noise(float3(near, t * 3, 5));
    fire = float3(1.5, 0.52, 0.11) * flick / (dd + 0.10);
    float wrap = saturate(dot(n, to / sqrt(dd)) * 0.75 + 0.25);
    if (part == 0) c = Night(d, t);
    else if (part == 1 && v.At.z < -1.75)
    {
        // Outside it goes down to a valley with a lake, far below.
        float2 p = float2(x, v.At.z) * 5; float far = length(v.At.xz - Eye.xz);
        float k = Clouds(float3(p * 0.10, 1)); float lake = smoothstep(0.47, 0.44, k);
        c = lerp(float3(0.006, 0.013, 0.018) * (0.5 + 1.6 * Noise(float3(p * 1.4, 2))), float3(0.020, 0.040, 0.085) + float3(0.55, 0.60, 0.70) * Bell((d.x / -d.z - 0.30) / 0.10) * (0.25 + 0.75 * Noise(float3(p.x * 0.8, p.y * 6, t * 0.6))) * 0.7, lake);
        c = lerp(c, float3(0.040, 0.075, 0.145), 1 - exp(-max(far - 3, 0) * 0.055));
    }
    else if (part == 1)
    {
        Surface s = Stones(v, float2(x, v.At.z), float2(0.62, 0.46), float3(0.22, 0.20, 0.185));
        s.Rough = 0.55;
        // A long carpet lies there.
        float r = abs(v.At.z - 0.95);
        if (r < 0.62) { float b = smoothstep(0.012, 0.0, abs(r - 0.52)) + smoothstep(0.006, 0, abs(r - 0.56)); float2 q = float2(frac(x / 0.42) - 0.5, (v.At.z - 0.95) / 0.42); b += Stroke(abs(q.x) + abs(q.y) - 0.40, 0.02); s = Plain(v, lerp(float3(0.30, 0.018, 0.022), float3(0.62, 0.36, 0.08), saturate(b)) * (0.8 + 0.4 * Noise(float3(x * 200, 0, v.At.z * 200)) * Seen(v.At, 0.01)), 0.95); }
        c = Shade(v.At, s, n, Corner(v), 0, 0) + s.Colour * fire * saturate(dot(s.Normal, to / sqrt(dd)) * 0.8 + 0.2) * Corner(v);
        c += fire * 0.05 * Pow(saturate(dot(reflect(d, s.Normal), to / sqrt(dd))), 12);
    }
    else if (part == 2)
    {
        float2 p = abs(n.x) > 0.7 ? float2(v.At.z, v.At.y) : abs(n.y) > 0.7 ? float2(x, v.At.z) : float2(x, v.At.y);
        Surface s = Stones(v, p, float2(0.46, 0.235), float3(0.25, 0.235, 0.225));
        c = Shade(v.At, s, n, Corner(v), 0, 0) + s.Colour * fire * saturate(dot(s.Normal, to / sqrt(dd)) * 0.75 + 0.25);
        // Moss and wet stone further down.
        c *= lerp(float3(0.75, 0.9, 0.7), 1, smoothstep(0, 0.6, v.At.y));
    }
    else if (part == 3)
    {
        // A banner: its cloth, a border and a beast on it.
        float2 p = float2(v.Own.x / 0.27, -v.Own.y / 1.05);
        float3 cloth = lerp(float3(0.36, 0.016, 0.030), float3(0.030, 0.065, 0.30), step(0.5, o.Tint.x));
        float gold = smoothstep(0.015, 0.0, abs(abs(p.x) - 0.84) - 0.025) + smoothstep(0.01, 0.0, abs(p.y - 0.05) - 0.012);
        float2 g = floor((p * float2(0.27, 1.05) - float2(-0.16, 0.24)) / 0.04); gold += Creature(g, o.Tint.y * 50);
        float2 q = float2(p.x, p.y - 0.76) * float2(0.27, 1.05); gold += Stroke(abs(q.x) + abs(q.y) - 0.07, 0.006) + step(abs(q.x) + abs(q.y), 0.035);
        Surface s = Plain(v, lerp(cloth, float3(0.72, 0.43, 0.10), saturate(gold)) * (0.85 + 0.3 * Noise(v.Own * float3(90, 90, 1))), 0.9);
        c = Shade(v.At, s, n, 1, 0, 0) + s.Colour * fire * (0.35 + 0.65 * abs(dot(n, to / sqrt(dd))));
    }
    else if (part == 4)
    {
        // The dragon: dark against the sky, with the moon on its back and fire in its eyes.
        Surface s = Plain(v, float3(0.050, 0.060, 0.085), 0.6);
        float rim = Pow(1 - abs(dot(n, d)), 2);
        c = float3(0.012, 0.018, 0.034) + float3(0.20, 0.28, 0.42) * (rim * 0.55 + 0.30 * saturate(n.y));
        if (v.Uv.x > 5) c = float3(5, 1.6, 0.2);
    }
    else if (part == 5)
    {
        Surface s = Plain(v, float3(0.045, 0.043, 0.045), 0.42); s.Metal = 0.8;
        c = Shade(v.At, s, n, Corner(v), 0, 0) + 0.08 * fire * wrap;
    }
    else if (part == 6)
    {
        // Wax that lets the light of its flame through.
        Surface s = Plain(v, float3(0.80, 0.68, 0.48), 0.5);
        c = Shade(v.At, s, n, 1, 0, 0) + float3(1.6, 0.62, 0.16) * exp(-max(v.Uv.y, 0) * 4.5) * 0.9;
    }
    else if (part == 7)
    {
        // The back of each niche: red velvet with a pattern of gold, in the light of its candles.
        float2 p = float2(x, v.At.y) / 0.034; p.x += 0.5 * (floor(p.y) % 2); float2 q = frac(p) - 0.5;
        float weave = 0.86 + 0.28 * Noise(float3(x * 260, v.At.y * 90, 1)), lily = smoothstep(0.17, 0.13, abs(q.x) + abs(q.y)) * Seen(v.At, 0.012);
        float3 of = lerp(float3(0.40, 0.050, 0.060) * weave, float3(0.62, 0.36, 0.10), lily * 0.55);
        float up = v.Uv.y > 1 ? 0 : saturate(v.Uv.y);
        c = of * (float3(1.25, 0.86, 0.55) * (0.62 + 0.80 * up) * lerp(0.45, 1, Corner(v)) * (0.94 + 0.06 * sin(t * 7 + x * 3)) + fire * 0.25);
    }
    else if (part == 9)
    {
        // Fire. It always turns to whoever looks, see Skins.Keep.cs.
        float2 p = float2(v.Uv.x * 2 - 1, v.Uv.y); float k = o.More.z * 3.7 + v.Uv.x * 0 + o.Tint.x * 40, big = o.Tint.y;
        float up = p.y, w = lerp(0.10, 0.42, big);
        float2 q = float2(p.x * 1.5, up * (big > 0.5 ? 1.9 : 1.1) - t * lerp(1.3, 2.1, big));
        p.x += up * w * 1.6 * (Noise(float3(q.x * 0.8, q.y * 1.5, k)) - 0.5) * 2;
        float shape = (0.60 * Pow(saturate(up * 5.5), 0.5) * Pow(saturate(1 - up), 0.85)) * (0.75 + 0.6 * big * Noise(float3(q * 2.1, k + 3)));
        float e = saturate(1 - abs(p.x) / max(shape, 0.01)); float hot = e * (1 - 0.55 * up);
        float tongue = saturate(hot * 1.7 - big * 0.75 * Pow(up, 1.2) * Noise(float3(q * float2(2.6, 2.2), k + 7)) * 1.4);
        c = lerp(float3(1.7, 0.22, 0.02), float3(3.0, 1.35, 0.25), smoothstep(0.05, 0.5, tongue)); c = lerp(c, float3(3.6, 2.9, 1.5), smoothstep(0.45, 1.0, tongue));
        float blue = exp(-up * 12) * (1 - big); c = lerp(c, float3(0.2, 0.5, 2.2), blue * 0.6);
        float a = smoothstep(0.0, 0.22, tongue) * smoothstep(0, 0.04, up);
        float halo = exp(-dot(p * float2(1, 1.3) - float2(0, 0.45), p * float2(1, 1.3) - float2(0, 0.45)) * 5) * smoothstep(1, 0.6, abs(v.Uv.x * 2 - 1)) * smoothstep(0, 0.2, up) * smoothstep(1, 0.7, up);
        c = c * a * 1.35 + float3(1.0, 0.36, 0.08) * halo * 0.14;
        return float4(c * (0.85 + 0.15 * flick), a * 0.35);
    }
    else
    {
        // The light of the moon falls through the arches.
        float s = Pow(saturate(sin(v.Uv.x * 3.14159)), 1.2) * smoothstep(0, 0.3, v.Uv.y) * smoothstep(1, 0.75, v.Uv.y);
        return float4(float3(0.16, 0.24, 0.42) * s * (0.4 + 0.8 * Noise(float3(v.At * 2.2 + float3(t * 0.10, -t * 0.03, 0)))) * 0.16, 0);
    }
    return Behind(o, float4(c + edge, 0));
}
