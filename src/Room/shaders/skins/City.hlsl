// High over a city at night, in the rain. The window is a real one: what is behind it is worked out along each ray, bent by the drops on the glass.
#include "skin.hlsli"

static const float3 Haze = float3(0.042, 0.013, 0.078);

float3 Shown(float2 q, float k, float t)
{
    // What the large boards show, on points of light. All of it is made up.
    float2 p = floor(q * float2(36, 54)); float3 c = 0;
    float kind = floor(k * 4);
    if (kind == 0) { float r = length((p - float2(18, 27)) / float2(1, 1)); c = Hue(r * 0.035 - t * 0.12) * (0.5 + 0.5 * sin(r * 0.7 - t * 3)); }
    else if (kind == 1)
    {
        // A face that winks.
        float2 f = p - float2(18, 24); float r = length(f);
        c = float3(0.9, 0.08, 0.42) * (0.55 + 0.45 * sin(p.y * 0.5 - t * 2));
        if (r < 14) c = float3(1.3, 1.0, 0.15);
        float shut = step(0.82, frac(t * 0.21));
        if (abs(abs(f.x) - 5) < 1.6 && f.y > -6 && f.y < (f.x > 0 && shut > 0 ? -4.5 : -0.5)) c = 0.02;
        if (r < 10 && r > 7.4 && f.y > 2) c = 0.02;
    }
    else if (kind == 2)
    {
        c = lerp(float3(0.02, 0.10, 0.35), float3(0.05, 0.7, 0.9), frac(p.y / 54 + t * 0.10));
        float2 e = floor((p - float2(6, 12 + floor(2 * sin(t * 2)))) / 3); float a = Creature(e, 3 + floor(t / 6)); c = lerp(c, float3(1.6, 1.4, 1.2), a);
    }
    else
    {
        c = float3(0.05, 0.01, 0.10);
        float h = 8 + 34 * Noise(float3(floor(p.x / 3) * 1.7, t * 1.3, 2)); if (54 - p.y < h && fmod(p.x, 3) < 2) c = Hue(0.85 + p.y * 0.006) * 1.2;
    }
    float w = Word(k > 0.5 ? uint2(W4(13, 4, 14, 13), W4(31, 31, 31, 31)) : uint2(W4(17, 0, 12, 4), W4(13, 31, 31, 31)), (p - float2(4, 44)) / float2(6.4, 7)); // NEON, RAMEN
    return lerp(c, float3(1.7, 1.7, 1.5), w);
}

/// fine: how much the direction turns from one pixel to the next.
float3 Town(float3 at, float3 d, float t, float fine)
{
    float h = d.y;
    float3 c = lerp(Haze * 1.25, float3(0.030, 0.012, 0.060), smoothstep(-0.05, 0.55, h)) + 0.05 * Clouds(float3(d.xy * 4 + t * 0.01, 1)) * float3(0.8, 0.3, 0.9);
    float flash = step(0.90, frac(t / 17)) * Hash(float3(floor(t * 13), 1, 1)) * step(0.35, Hash(float3(floor(t * 13), 7, 1)));
    c += flash * float3(0.55, 0.55, 0.90) * (0.3 + 0.7 * Clouds(d * 5 + 3));
    // The moon that a company put there.
    [loop] for (int k = 0; k < 5; k++)
    {
        float z = k == 0 ? -10 : k == 1 ? -17 : k == 2 ? -28 : k == 3 ? -46 : -75;
        float s = (z - at.z) / min(d.z, -1e-3);
        float2 p = at.xy + d.xy * s;
        float fog = 1 - exp(z * (0.0125 - 0.0008 * k));
        // Cars that fly, in rows before the houses.
        [branch] if (k < 4)
        {
            float2 q = p; q.y += 0.12 * sin(q.x * 0.3);
            float row = floor(q.y / (1.1 + k * 0.6)), y = frac(q.y / (1.1 + k * 0.6)) - 0.5;
            float way = Any(row, k) > 0.5 ? 1 : -1, x = q.x * way / (3.2 + 2 * k) - t * (0.35 + 0.35 * Any(row, k + 9)) + Any(row, 3) * 9;
            float car = floor(x), u = frac(x) - 0.5; 
            if (Any(car, row + k * 17) > 0.52 && row < 3 && row > -6)
            {
                float2 e = float2(u * (3.2 + 2 * k), y * (1.1 + k * 0.6)) / (0.55 + 0.35 * k);
                float body = max(abs(e.x) - 0.40, abs(e.y + 0.03 * e.x) - 0.075);
                float3 lamp = float3(2.4, 2.2, 1.9) * exp(-length((e - float2(0.44, -0.01)) * float2(1, 1.6)) * 16) * 1.9 + float3(2.8, 0.16, 0.12) * exp(-length((e + float2(0.44, 0)) * float2(1, 1.6)) * 16) * 1.7;
                lamp += float3(1.0, 0.9, 0.7) * 0.35 * saturate(1 - (e.x - 0.42) * 0.9) * step(0.42, e.x) * exp(-abs(e.y) * 18 / max(0.3 + e.x, 0.05));
                lamp += float3(0.1, 0.9, 1.3) * exp(-abs(e.y + 0.10) * 40) * step(abs(e.x), 0.33) * 0.7;
                c = lerp(c, float3(0.03, 0.03, 0.05), step(body, 0) * (1 - fog)) + lamp * (1 - fog * 0.7);
            }
        }
        float wide = k == 0 ? 3.4 : k == 1 ? 3.0 : k == 2 ? 4.2 : k == 3 ? 5.2 : 7;
        float col = floor(p.x / wide + k * 0.37), u = frac(p.x / wide + k * 0.37), r = Any(col, k * 7 + 1);
        float gap = k == 0 ? 0.24 : 0.05, top = (k == 0 ? -1.9 : k == 1 ? 0.2 : k == 2 ? 3 : k == 3 ? 7 : 12) + (k == 0 ? 2.6 : 3 + k * 3.4) * r - 1.4;
        float in_ = min(u - gap, 1 - gap - u) * wide;
        // Steps at the top of some of them.
        if (r > 0.5) top -= step(in_, wide * 0.16) * (0.6 + 0.5 * k);
        if (in_ > 0 && p.y < top)
        {
            float3 b = float3(0.006, 0.006, 0.014) * (1 + r) * (0.55 + 0.75 * smoothstep(0, wide * 0.5, in_));
            float2 cell = float2(0.15 + 0.07 * k, 0.21 + 0.09 * k), g = floor(p / cell), f = frac(p / cell);
            float seen = saturate(1.7 - 2.2 * fine * s / min(cell.x, cell.y));
            float lit = step(0.58 + 0.34 * Any(col, k + 40), Any(g.x + col * 13, g.y + k * 5)); lit *= step(0.04, abs(frac(t * 0.013 + Any(g.y, g.x)) - 0.5));
            float pane = step(0.18, f.x) * step(f.x, 0.84) * step(0.24, f.y) * step(f.y, 0.80);
            float3 warm = lerp(lerp(float3(1.3, 0.72, 0.28), float3(0.35, 0.85, 1.25), step(0.62, r)), float3(1.2, 0.22, 0.85), step(0.93, Any(g.y, g.x + 3)) * 0.8);
            b += warm * lerp(0.09, lit * pane * (0.10 + 1.1 * Pow(Any(g.x, g.y + 9), 3)), seen) * 1.05;
            // Edges of light, signs, and large boards.
            float line_ = r > 0.62 ? exp(-abs(in_ - 0.04) * (22 - 3 * k)) : 0; b += (Hue(r * 7.3) + 0.06) * line_ * 1.7;
            b += Hue(r * 5 + 0.1) * exp(-abs(p.y - top + 0.06) * 14) * 0.8;
            float2 q = float2((u - 0.5) * wide / 1.5 + 0.5, (top - 0.5 - p.y) / 2.25);
            [branch] if (k == 1 && r > 0.34 && all(q > 0) && all(q < 1)) { b = Shown(q, frac(r * 9.7), t + r * 30) * 1.05; float2 e = min(q, 1 - q); b *= smoothstep(0, 0.02, min(e.x, e.y)); }
            else if (k == 0 && r > 0.4)
            {
                // Letters down the front.
                float2 l = float2((u - 0.62) * wide / 0.42, (top - 0.35 - p.y) / 0.62); float n = floor(l.y);
                if (l.x > -0.15 && l.x < 1.15 && l.y > -0.15 && l.y < 5.1) { float a = n >= 0 && n < 5 ? Letter((uint)(Any(n, col) * 25.99), float2(l.x, frac(l.y) * 1.28)) : 0; float on = step(0.06, Hash(float3(n, floor(t * 8), col))); b = b * 0.3 + Hue(r * 3.7 + 0.2) * (a * 1.9 * on + 0.10); }
            }
            c = lerp(b, Haze * (0.75 + 0.25 * k) + flash * 0.12, fog) + float3(0.42, 0.08, 0.20) * exp(min(-p.y - 6, 0) * (0.42 - 0.07 * k)) * 0.35; // The streets shine up from below.
            break;
        }
        // A red light on the highest ones.
        c += float3(3, 0.15, 0.1) * exp(-length(float2((u - 0.5) * wide, p.y - top - 0.3)) * 7 / (1 + 0.5 * k)) * step(0.75, r) * smoothstep(0.55, 1, sin(t * 2.1 + r * 40)) * (1 - fog * 0.6);
        c = lerp(c, Haze * 0.75, 0.045);
    }
    return c;
}

/// Drops on a pane: how much they bend the ray (xy), and how much is seen through them (z).
float3 Drops(float2 p, float t)
{
    float3 r = 0;
    // Small ones that stay a while.
    float2 q = p * 15, g = floor(q); float2 m = float2(Any(g.x, g.y), Any(g.y, g.x + 11)); float2 e = frac(q) - 0.25 - 0.5 * m;
    float life = frac(t * 0.05 + Any(g.x + 5, g.y)), size = 0.15 * Any(g.x, g.y + 31) * smoothstep(0, 0.06, life) * smoothstep(1, 0.7, life);
    float in_ = smoothstep(size, size * 0.55, length(e)); r += float3(e / max(size, 0.01) * in_, in_ * step(0.01, size));
    // Large ones that run down, and wipe a track behind them.
    [unroll] for (int k = 0; k < 2; k++)
    {
        float2 grid = k ? float2(9, 1.6) : float2(5.5, 1.1); float2 w = p * grid; float col = floor(w.x);
        w.y += t * (k ? 0.16 : 0.11) * 1 + Any(col, k) * 7; float2 c = float2(col, floor(w.y)), f = frac(w) - 0.5;
        float s = Any(c.x + k * 9, c.y); if (s < 0.45) continue;
        float y = t * 0.6 + s * 6.28; float slip = -0.38 * sin(y + sin(y + sin(y) * 0.5)) * 0.9;
        float x = (s - 0.72) * 0.9 + 0.10 * sin(w.y * 9 + s * 40) * (0.5 - abs(f.y));
        float2 a = (f - float2(x, slip)) / grid * grid.x; float drop = smoothstep(0.13, 0.06, length(a * float2(1, 0.8)));
        float over = smoothstep(slip, slip + 0.06, f.y) * smoothstep(0.5, slip, f.y);
        float track = smoothstep(0.07, 0.03, abs(f.x - x)) * over;
        float2 bead = float2(f.x - x, (frac(f.y * grid.x / grid.y * 2.4) - 0.5) / 2.4); float small = smoothstep(0.045, 0.02, length(bead)) * over;
        r += float3(a / 0.13 * drop + bead / 0.045 * small, max(drop, max(small, track * 0.55)));
    }
    return float3(r.xy, saturate(r.z));
}

float4 City(V v) : SV_Target
{
    Object o = Objects[v.Id];
    float3 edge = Come(o, v.At, v.Pos.xy);
    uint part = v.Matter - OWN;
    float t = Eye.w, x = v.At.x + o.Extra.x, fine = length(fwidth(normalize(v.At - Eye.xyz)));
    float3 d = normalize(v.At - Eye.xyz), n = normalize(v.Normal), c = 0;
    if (part == 0)
    {
        float3 at = float3(x, v.At.yz);
        float px = fwidth(x);
        float3 w = Drops(at.xy, t) * saturate(1.6 - px * 90);
        float3 e = normalize(d + float3(w.xy * float2(-0.30, -0.30), 0) * w.z);
        // The glass is a little fogged where no drop went: there, light spreads.
        c = Town(at, e, t, fine);
        // Rain outside, in three curtains.
        [unroll] for (int k = 0; k < 3; k++)
        {
            float far = 0.8 + 1.7 * k; float2 p = at.xy + d.xy / max(-d.z, 0.1) * far; p.x += p.y * 0.10;
            float2 q = p * float2(26 - 5 * k, 1.1), g = float2(floor(q.x), 0); q.y += t * (6.5 - k) + Any(g.x, k) * 20; g.y = floor(q.y);
            float s = step(0.80, Any(g.x + k * 50, g.y)); float2 f = frac(q) - 0.5;
            c += float3(0.42, 0.40, 0.62) * s * smoothstep(0.16, 0.02, abs(f.x)) * smoothstep(0.42, -0.4, abs(f.y) * 2 - 0.4) * 0.16;
        }
        c += Around(v.At, reflect(d, n), 0.05) * (0.03 + 0.5 * Pow(1 - abs(dot(n, d)), 5)) + float3(0.012, 0.006, 0.018);
        c += w.z * float3(0.05, 0.03, 0.07) * saturate(w.y + 0.3);
    }
    else if (part == 1)
    {
        // A dark polished floor, in large tiles.
        float2 p = float2(x, v.At.z) / 0.92; float2 f = abs(frac(p) - 0.5);
        float gap = smoothstep(0.4965, 0.4935, max(f.x, f.y)), k = Any(floor(p.x), floor(p.y));
        Surface s = Plain(v, float3(0.030, 0.026, 0.042) * (0.7 + 0.6 * Clouds(float3(p * 2.2, k * 9))), 0.10 + 0.09 * Clouds(float3(p * 1.3, 2)) + 0.4 * (1 - gap));
        s.Coat = 0.9; s.Colour *= 0.3 + 0.7 * gap;
        c = Shade(v.At, s, n, Corner(v), 0, 0);
        // The lights of the city lie on it as long stripes.
        float3 r = reflect(d, n); r.z = min(r.z, -0.05);
        float sway = 0.02 * (Noise(float3(p * 7, 1)) - 0.5);
        if (d.z < 0) { float3 hit = float3(x, v.At.y, v.At.z); float to = (-1.32 - v.At.z) / r.z; if (to > 0 && v.At.y + r.y * to < 2.55) c += Town(hit + r * to, normalize(r + float3(sway, sway * 2, 0)), t, fine) * (0.05 + 0.75 * Pow(1 - saturate(-dot(d, n)), 4)) * gap; }
    }
    else if (part == 2)
    {
        Surface s = Plain(v, float3(0.028, 0.027, 0.034), 0.35); s.Metal = 0.4; s.Coat = 0.3;
        c = Shade(v.At, s, n, Corner(v), 0, 0);
    }
    else if (part == 6)
    {
        // The back of the machine that sells games: panels full of light, a little brighter at the top of each line.
        float pitch = max(o.Front.z, 0.1), up = frac((v.At.y - ShelfLow) / pitch), side = abs(v.Uv.x - 0.5) * 2;
        c = lerp(float3(0.13, 0.26, 0.50), float3(0.46, 0.14, 0.50), v.Uv.y) * (0.60 + 0.65 * smoothstep(0.1, 1, up)) * (1.05 - 0.30 * side * side) * lerp(0.35, 1, Corner(v));
        c *= 1 - 0.30 * Strokes(v.Uv.x * 4, 0.006);
    }
    else if (part == 5)
    {
        // Leaves of light on a small tree.
        float beat = 0.75 + 0.25 * sin(t * 1.1 + v.Own.x * 30 + v.Own.y * 20);
        c = lerp(float3(2.2, 0.35, 1.1), float3(2.4, 0.95, 1.5), v.Uv.y) * beat * (0.55 + 0.45 * abs(dot(n, d)));
    }
    else
    {
        float shaky = o.Tint.x > 0.9 && Hash(float3(floor(t * 15), 5, 2)) > 0.8 && frac(t / 5) > 0.7 ? 0.2 : 1;
        c = (part == 3 ? float3(3.6, 0.22, 1.3) : float3(0.20, 2.2, 3.0)) * shaky * (0.75 + 0.5 * saturate(dot(n, -d)));
    }
    return Behind(o, float4(c + edge, 0));
}
