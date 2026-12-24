// A graveyard behind an old house, at midnight, in the fog.
#include "skin.hlsli"

/// The house stands on a flat top.
float Hill(float a) { return lerp(0.055 + 0.030 * sin(a * 2.3 + 0.5) + 0.012 * Noise(float3(a * 14, 1, 1)), 0.092, smoothstep(0.46, 0.17, abs(a + 0.30))); }

float3 Heaven(float3 d, float t, out float flash)
{
    float h = d.y, a = atan2(d.x, -d.z);
    float n = floor(t / 13); float u = frac(t / 13) * 13; flash = (u < 0.10 || u > 0.18 && u < 0.45) && Any(n, 3) > 0.25 ? exp(-frac(u * 3.7) * 2.5) : 0;
    float3 c = lerp(float3(0.050, 0.092, 0.072), float3(0.010, 0.010, 0.034), smoothstep(0.0, 0.55, h));
    float3 m = normalize(float3(-0.02, 0.30, -1)), x = normalize(cross(float3(0, 1, 0), m)), y = cross(m, x);
    float2 q = float2(dot(d, x), dot(d, y)) / 0.150; float r = length(q), px = fwidth(r);
    c += float3(0.62, 0.70, 0.38) * exp(-max(r - 1, 0) * 2.3) * 0.22;
    float pits = Clouds(float3(q * 1.5, 2)) + 0.35 * smoothstep(0.62, 0.45, Noise(float3(q * 2.7, 6)));
    c = lerp(c, float3(1.55, 1.50, 0.95) * (0.55 + 0.75 * pits) * (1 - 0.22 * r * r), smoothstep(1 + px, 1 - px, r) * step(0, dot(d, m)));
    float2 s = float2(a * 2.4, h * 5.5); float k = smoothstep(0.42, 0.75, Clouds(float3(s.x + t * 0.035, s.y, t * 0.02)));
    c = lerp(c, float3(0.026, 0.032, 0.052) + float3(0.55, 0.60, 0.35) * exp(-r * 1.1) * 0.24 + flash * float3(0.5, 0.5, 0.8), k * 0.72);
    c += flash * float3(0.16, 0.16, 0.30);
    // The bolt itself.
    if (flash > 0) { float at = Any(n, 1) * 1.5 - 0.6 + 0.09 * (Noise(float3(h * 14, n, 1)) - 0.5) + 0.04 * (Noise(float3(h * 50, n, 4)) - 0.5); c += float3(1.6, 1.6, 2.6) * flash * exp(-abs(a - at) * 330) * step(Hill(a), h) * 1.6; }
    // The house on its hill.
    float hill = Hill(a);
    float2 w = float2((a + 0.30) * 0.86, h - Hill(-0.30) + 0.008); float2 e = float2(abs(w.x), w.y);
    float body = max(e.x - 0.085, w.y - 0.085), roof = max(e.x * 0.85 + w.y - 0.170, 0.083 - w.y);
    float2 l = w - float2(-0.098, 0); float left = max(abs(l.x) - 0.028, l.y - 0.150), cap = max(abs(l.x) * 2.7 + l.y - 0.250, 0.148 - l.y);
    float2 g = w - float2(0.105, 0); float right = max(abs(g.x) - 0.022, g.y - 0.115), hat = max(abs(g.x) * 2.7 + g.y - 0.190, 0.113 - g.y);
    float chim = max(abs(w.x - 0.045) - 0.009, w.y - 0.165);
    float house = min(min(min(body, roof), min(left, cap)), min(min(right, hat), chim));
    float dark = min(house, h - hill); c = lerp(c, float3(0.006, 0.008, 0.012) + float3(0.02, 0.03, 0.02) * smoothstep(0.1, 0, h), smoothstep(0.0012, -0.0012, dark));
    float2 rows[7] = { float2(-0.050, 0.052), float2(0.0, 0.052), float2(0.050, 0.052), float2(-0.098, 0.115), float2(-0.098, 0.060), float2(0.105, 0.078), float2(0.0, 0.112) };
    [unroll] for (int i = 0; i < 7; i++) { float2 f = abs(w - rows[i]) - float2(0.0065, 0.0105); float in_ = smoothstep(0.0008, -0.0008, max(f.x, f.y)) * smoothstep(0.0004, 0.0012, abs(w.x - rows[i].x)); float on = step(0.30, Noise(float3(i * 3, t * 0.35, 2))); c += float3(2.1, 1.05, 0.16) * in_ * on * (0.8 + 0.2 * sin(t * 7 + i)); c += float3(0.35, 0.16, 0.02) * on * exp(-length(w - rows[i]) * 60) * 0.35; }
    return c;
}

float4 Haunted(V v) : SV_Target
{
    Object o = Objects[v.Id];
    float3 edge = Come(o, v.At, v.Pos.xy);
    uint part = v.Matter - OWN;
    float t = Eye.w, x = v.At.x + o.Extra.x;
    float3 d = normalize(v.At - Eye.xyz), n = normalize(v.Normal), c = 0;
    float u = frac(t / 13) * 13, flash = (u < 0.10 || u > 0.18 && u < 0.45) && Any(floor(t / 13), 3) > 0.25 ? exp(-frac(u * 3.7) * 2.5) : 0;
    float3 moon = normalize(float3(-0.02, 0.30, -1));
    if (part == 0) { float f; c = Heaven(d, t, f); return Behind(o, float4(c + edge, 0)); }
    if (part == 1)
    {
        // Wet earth and dead grass.
        float2 p = float2(x, v.At.z); float k = Clouds(float3(p * 1.4, 1)), g = Noise(float3(p * 34, 1)) * Seen(v.At, 0.05);
        Surface s = Plain(v, lerp(float3(0.040, 0.050, 0.026), float3(0.060, 0.044, 0.032), smoothstep(0.40, 0.60, k)) * (0.6 + 0.9 * g), 0.8);
        Bumps(s, float3(p.x, 0, p.y), 0.02, 0.5);
        c = Shade(v.At, s, n, Corner(v), 0, 0) + float3(0.30, 0.34, 0.20) * Pow(saturate(dot(reflect(d, s.Normal), moon)), 9) * 0.22;
    }
    else if (part == 2)
    {
        // Stones, with moss, and letters that nobody can read any more.
        float k = Clouds(v.Own * 9 + o.More.z);
        Surface s = Plain(v, lerp(float3(0.20, 0.21, 0.22) * (0.5 + 0.9 * k), float3(0.045, 0.085, 0.030), saturate(k * 2.6 - 1.05 + 0.4 * n.y)), 0.85);
        if (n.z > 0.7) { float2 q = float2(v.Own.x * 26, v.Own.y * 20), g = floor(q); if (abs(v.Own.x) < 0.12 && v.Own.y > 0.26 && v.Own.y < 0.48) { float m = Letter((uint)(Any(g.x + o.More.z * 7, g.y) * 25.9), float2(frac(q.x) * 1.4, 1.2 - frac(q.y) * 1.4)); s.Colour *= 1 - 0.40 * m * step(0.25, Any(g.x, g.y + 5)) * Seen(v.At, 0.03); } }
        Bumps(s, v.Own, 0.012, 1.0);
        c = Shade(v.At, s, n, Corner(v), 0, 0) + float3(0.36, 0.42, 0.24) * Pow(1 - abs(dot(n, d)), 3) * saturate(dot(n, moon) + 0.6) * 0.5;
    }
    else if (part == 3)
    {
        Surface s = Plain(v, float3(0.030, 0.027, 0.026), 0.8); Bumps(s, v.Own * float3(1, 0.3, 1), 0.014, 1.3);
        c = Shade(v.At, s, n, 1, 0, 0) + float3(0.30, 0.36, 0.20) * Pow(1 - abs(dot(n, d)), 2.5) * 0.35;
    }
    else if (part == 4)
    {
        // A pumpkin. The holes of its face are where its skin is missing, and a candle burns behind them.
        float3 q = v.Own / max(length(v.Own), 1e-3); float a = atan2(q.x, q.z), h = q.y * 1.0;
        float rib = abs(frac(atan2(q.x, q.z) / 6.2832 * 11) - 0.5);
        Surface s = Plain(v, float3(0.80, 0.235, 0.020) * (0.45 + 1.1 * rib), 0.42); s.Coat = 0.25;
        c = Shade(v.At, s, n, Corner(v), 0, 0);
        float2 p = float2(a, h); float2 e = float2(abs(p.x) - 0.36, p.y - 0.18);
        float eye = max(-e.y - 0.12, abs(e.x + 0.25 * e.y * 0.5) * 1.25 + e.y * 0.75 - 0.11), nose = max(-p.y - 0.06, abs(p.x) * 1.7 + p.y - 0.045);
        float teeth = 0.045 * step(0.5, frac(p.x * 2.6 + 0.25)), curve = p.y + 0.30 - 0.42 * p.x * p.x; float mouth = max(abs(curve) - 0.105 + teeth, abs(p.x) - 0.62);
        float hole = min(min(eye, nose), mouth); float fl = 0.80 + 0.30 * Noise(float3(t * 6, o.More.z * 5, 1)) + 0.12 * sin(t * 17) * Noise(float3(t * 2, 1, o.More.z));
        float w = fwidth(hole) + 0.004; float in_ = q.z > 0 ? smoothstep(w, -w, hole) : 0;
        c = lerp(c, float3(3.2, 1.45, 0.20) * fl * (0.75 + 0.6 * saturate(-p.y + 0.3)), in_); c += float3(1.5, 0.42, 0.03) * fl * exp(-max(hole, 0) * 14) * 0.28 * (q.z > 0 ? 1 : 0);
        if (q.y > 0.90) c = lerp(c, float3(0.05, 0.07, 0.02), 0.6);
    }
    else if (part == 5) c = float3(0.006, 0.006, 0.010) + float3(0.02, 0.024, 0.014) * Pow(1 - abs(dot(n, d)), 3); // Bats are dark, whatever the air is like.
    else if (part == 6)
    {
        Surface s = Plain(v, float3(0.028, 0.030, 0.034), 0.5); s.Metal = 0.7;
        c = Shade(v.At, s, n, 1, 0, 0) + float3(0.24, 0.28, 0.16) * Pow(1 - abs(dot(n, d)), 3) * 0.6;
    }
    else if (part == 7)
    {
        // The stones behind the games are paler and smoother than the wall, and something green glows at their feet.
        float k = Noise(v.Own * 22 + o.More.z) * 0.6 + Noise(v.Own * 60) * 0.4;
        Surface s = Plain(v, lerp(float3(0.42, 0.45, 0.43) * (0.70 + 0.5 * k), float3(0.10, 0.17, 0.07), saturate(k * 2.2 - 1.15 + 0.5 * n.y)), 0.85);
        c = Shade(v.At, s, n, Corner(v), 0, 0);
        c += s.Colour * float3(0.30, 0.95, 0.50) * exp(-max(v.Own.y, 0) * 11) * (0.75 + 0.25 * sin(t * 0.9 + o.More.z * 5)) * step(0.5, n.z);
    }
    else if (part == 9)
    {
        // Ghosts. Light goes through them, and they are never quite there.
        float nv = abs(dot(n, -d)), rim = Pow(1 - nv, 1.7), low = smoothstep(-0.50, 0.05, v.Own.y);
        float3 q = v.Own; float2 e = float2(abs(q.x) - 0.062, q.y - 0.165); float face = q.z > 0 ? smoothstep(0.004, -0.004, length(e * float2(1, 0.62)) - 0.024) + smoothstep(0.004, -0.004, length((q.xy - float2(0, 0.075 + 0.006 * sin(t * 2 + o.More.z))) * float2(1, 0.65)) - 0.026) : 0;
        float there = 0.62 + 0.38 * sin(t * 0.5 + o.Leaf.z * 1.7);
        float smoke = 0.7 + 0.6 * Noise(float3(q.x * 7, q.y * 6 + t * 0.5, q.z * 7));
        c = lerp(float3(0.35, 0.75, 0.62), float3(0.55, 0.62, 0.95), o.Tint.x) * (0.13 + 0.95 * rim) * smoke * low * there;
        c *= 1 - 0.92 * saturate(face);
        return float4(c + edge * 0.5, saturate(0.12 * low * there + saturate(face) * 0.55 * there));
    }
    else
    {
        // Fog, in sheets that slide past each other.
        float2 q = float2(x * 0.55 + t * (0.05 + 0.02 * o.Tint.x), v.At.y * 1.4 - t * 0.008);
        float k = Clouds(float3(q, o.Tint.x * 9 + t * 0.03)); k = smoothstep(0.30, 0.78, k) * smoothstep(0, 0.10, v.Uv.y) * Pow(saturate(1 - v.Uv.y), 1.5);
        float a = k * 0.55; return float4(float3(0.070, 0.112, 0.088) * a * (1 + 2.5 * flash), a);
    }
    c += flash * float3(0.10, 0.10, 0.17) * saturate(n.y + 0.4);
    return Behind(o, float4((part == 5 ? c : Aired(v.At, c)) + edge, 0));
}
