// A land of blocks on a sunny day, as large as life. Its day goes by in a few minutes.
#include "skin.hlsli"

static const float3 Sheet[16] = { float3(0.02, 0.02, 0.04), float3(0.95, 0.95, 0.90), float3(0.90, 0.10, 0.10), float3(1.0, 0.45, 0.05), float3(1.0, 0.80, 0.10), float3(0.15, 0.65, 0.15), float3(0.05, 0.35, 0.18), float3(0.10, 0.40, 0.95),
    float3(0.40, 0.75, 1.0), float3(0.50, 0.15, 0.75), float3(1.0, 0.45, 0.70), float3(0.55, 0.28, 0.10), float3(0.30, 0.14, 0.06), float3(0.95, 0.68, 0.45), float3(0.45, 0.48, 0.55), float3(0.20, 0.22, 0.28) };

/// Paint as it was in those days: full of colour.
float3 Rich(float3 c) { float g = dot(c, float3(0.3, 0.6, 0.1)); return Pow(saturate(lerp(g, c.r, 1.05)), 1.5) * float3(1, 0, 0) * 0.72 + Pow(saturate(lerp(g, c.g, 1.05)), 1.5) * float3(0, 1, 0) * 0.72 + Pow(saturate(lerp(g, c.b, 1.05)), 1.5) * float3(0, 0, 1) * 0.72; }

/// 0 is noon, 1 is evening.
float Evening(float t) { return smoothstep(0.35, 0.75, 0.5 - 0.5 * cos(t * 6.2832 / 150)); }

float3 Land(float3 d, float t)
{
    float late = Evening(t);
    // Everything lies on a grid of points, and each range of hills moves at a speed of its own.
    float a = atan2(d.x, -d.z), res = 118;
    float2 p = floor(float2(a, d.y) * res); float h = p.y;
    float2 dither = float2(fmod(abs(p.x), 2), fmod(abs(p.y), 2)); float di = (dither.x + dither.y * 2 - 1.5) / 4; if (dither.x == dither.y) di = -di;
    float g = floor((h / 46 + di * 0.16) * 6) / 6;
    float3 c = lerp(lerp(float3(0.26, 0.58, 0.90), float3(0.018, 0.13, 0.62), saturate(g)), lerp(float3(1.05, 0.30, 0.13), float3(0.12, 0.035, 0.30), saturate(g * 1.15)), late);
    // The sun is a square one.
    float2 s = p - float2(-12, floor(lerp(27, 13, late))); float m = max(abs(s.x), abs(s.y)), r = abs(s.x) + abs(s.y);
    c = m <= 8 && r <= 13 ? lerp(float3(1.7, 1.45, 0.65), float3(1.8, 0.75, 0.30), late) : c;
    float ray = floor(t * 2) % 2; if (m > 10 + ray && m < 14 + ray && (abs(s.x) <= 1 || abs(s.y) <= 1 || abs(abs(s.x) - abs(s.y)) <= 1)) c = lerp(float3(1.5, 1.3, 0.55), float3(1.6, 0.65, 0.25), late);
    if (late > 0.5 && h > 45 && Hash(float3(p, 3)) > 0.994) c = 1.3 * step(0.3, frac(t * 0.7 + Hash(float3(p, 5))));
    [unroll] for (int k = 0; k < 3; k++)
    {
        // Clouds: blocks with round shoulders.
        float w = 74, x = p.x + floor(t * (1.2 + 0.9 * k)) + k * 31, i = floor(x / w); float2 q = float2(x - i * w - 14 - 30 * Any(i, k), h - 21 - 8 * k - floor(6 * Any(i, k + 5)));
        float wide = 9 + floor(9 * Any(i, k + 9)); float top = q.y < 0 ? -1 : 4 + floor(5 * Pow(saturate(1 - abs(q.x / wide)), 0.5) + 1.8 * sin(q.x * 0.6 + i));
        if (abs(q.x) < wide && q.y >= 0 && q.y < top) c = lerp(q.y < 2 ? float3(0.72, 0.86, 0.98) : float3(1.15, 1.18, 1.2), q.y < 2 ? float3(0.70, 0.30, 0.42) : float3(1.35, 0.72, 0.55), late);
    }
    [unroll] for (int j = 0; j < 3; j++)
    {
        float x = p.x + j * 57;
        float top = floor(j == 0 ? 9 + 5 * sin(x * 0.045) + 3 * sin(x * 0.11 + 2) : j == 1 ? 4 + 3 * sin(x * 0.062 + 1) + 2 * sin(x * 0.17) : 0 + 2 * sin(x * 0.09));
        float3 l = j == 0 ? float3(0.10, 0.36, 0.50) : j == 1 ? float3(0.055, 0.36, 0.17) : float3(0.040, 0.27, 0.045);
        // A castle on the far ones, and trees on the others.
        float i = floor(x / 97), u = x - i * 97;
        if (j == 0) { float2 q = float2(u - 48, h - floor(9 + 5 * sin((i * 97 + 48) * 0.045) + 3 * sin((i * 97 + 48) * 0.11 + 2))); float2 e = float2(abs(q.x), q.y); bool in_ = e.x < 9 && e.y < 8 + 2 * fmod(e.x, 2) || abs(e.x - 9) < 3 && e.y < 14 + 2 * fmod(e.x, 2) || e.x < 3 && e.y < 20 + 2 * fmod(e.x, 2); if (in_) { c = lerp(float3(0.48, 0.55, 0.70), float3(0.42, 0.19, 0.30), late); if ((e.x == 9 && e.y > 8 && e.y < 11) || (e.x < 1 && e.y > 12 && e.y < 15) || (e.x < 2 && e.y < 5)) c = lerp(float3(0.20, 0.28, 0.45), float3(1.8, 1.1, 0.3), late); } if (e.x < 1 && e.y >= 22 && e.y < 28 || q.x > 0 && q.x < 6 - fmod(e.y, 2) + floor(frac(t * 1.5) * 2) && e.y > 24 && e.y < 28) c = float3(0.95, 0.15, 0.15); }
        else
        {
            float n = 17 + 8 * j, ti = floor(x / n), at = (ti + 0.3 + 0.4 * Any(ti, j)) * n, base = floor(j == 1 ? 4 + 3 * sin(at * 0.062 + 1) + 2 * sin(at * 0.17) : 0 + 2 * sin(at * 0.09)); float2 q = float2(x - floor(at), h - base);
            float big = 2 + 2 * j; if (Any(ti, j + 3) > 0.35) { if (abs(q.x) < 1.5 && q.y < 4 && q.y > -3) c = lerp(float3(0.45, 0.24, 0.10), float3(0.25, 0.10, 0.14), late); float2 e = q - float2(0, 4 + big); if (abs(e.x) + abs(e.y) * 0.8 < big + 1 && max(abs(e.x), abs(e.y)) < big) c = lerp((e.x + e.y > big * 0.45 || Hash(float3(q, ti)) > 0.88 ? l * 1.45 : l * 0.75), float3(0.32, 0.14, 0.26), late * 0.75); }
        }
        if (h < top) { float v = h > top - 2 ? 1.35 : (fmod(abs(floor(x / 4)) + abs(floor(h / 4)), 5) == 0 ? 0.86 : 1.0); c = lerp(l * v, l * v * float3(1.15, 0.42, 0.55) + float3(0.16, 0.03, 0.10), late); }
    }
    return c;
}

/// What a side of a block shows, on 16 by 16 points.
float3 Tile(float2 f, float kind, float k, float t, bool top)
{
    float2 p = floor(f * 16); float r = Hash(float3(p, k)); float3 c;
    if (kind < 0.5)
    {
        // Earth with grass.
        c = float3(0.52, 0.29, 0.12) * (r > 0.85 ? 1.35 : r < 0.18 ? 0.70 : 1); float grass = 12.5 - 2 * floor(2 * Hash(float3(p.x, 3, k)));
        if (top || p.y > grass) c = float3(0.24, 0.70, 0.16) * (r > 0.75 ? 1.35 : r < 0.25 ? 0.80 : 1); else if (p.y > grass - 1.5) c = float3(0.10, 0.36, 0.08);
    }
    else if (kind < 1.5)
    {
        // Bricks.
        float2 q = p; q.x += 4 * fmod(floor(q.y / 4), 2); bool gap = fmod(q.y, 4) == 0 || fmod(q.x, 8) == 0;
        c = gap ? float3(0.22, 0.07, 0.04) : fmod(q.y, 4) == 3 || fmod(q.x, 8) == 1 ? float3(1.0, 0.48, 0.24) : float3(0.78, 0.25, 0.10) * (r > 0.8 ? 0.85 : 1);
    }
    else if (kind < 2.5)
    {
        // A block of gold with a star that shines when something is in it.
        float2 e = abs(p - 7.5); bool rim = max(e.x, e.y) > 7; bool nail = e.x == 5.5 && e.y == 5.5;
        c = float3(1.0, 0.70, 0.10) * (0.9 + 0.25 * sin(t * 3)); if (rim) c = p.x < 1 || p.y > 14 ? float3(1.4, 1.1, 0.5) : float3(0.55, 0.28, 0.02); if (nail) c = float3(0.45, 0.22, 0.02);
        float2 q = p - 7.5; float a = atan2(q.x, q.y); if (length(q) * (1 - 0.42 * cos(a * 5)) < 3.7) c = float3(1.5, 1.45, 1.2);
    }
    else
    {
        // Stone.
        float2 e = min(p, 15 - p); c = float3(0.42, 0.46, 0.56) * (r > 0.85 ? 1.2 : r < 0.15 ? 0.8 : 1); if (min(e.x, e.y) < 1) c *= p.x < 1 || p.y > 14 ? 1.45 : 0.5;
    }
    return c;
}

float4 Pixels(V v) : SV_Target
{
    Object o = Objects[v.Id];
    float3 edge = Come(o, v.At, v.Pos.xy);
    uint part = v.Matter - OWN;
    float t = Eye.w, x = v.At.x + o.Extra.x, late = Evening(t);
    float3 d = normalize(v.At - Eye.xyz), n = normalize(v.Normal), c = 0;
    if (part == 0) { c = Land(d, t); return Behind(o, float4(c + edge, 0)); }
    if (part == 1)
    {
        float2 p = float2(x, v.At.z) / 0.40, f = frac(p), g = floor(p); float k = Any(g.x, g.y);
        float seen = saturate(1.6 - 16 * 0.7 * max(fwidth(p.x), fwidth(p.y)));
        float3 l = Tile(f, 0, k * 9, t, true) * (fmod(abs(g.x + g.y), 2) < 1 ? 1.0 : 0.86);
        float2 q = floor(f * 16); if (k > 0.86) { float2 e = q - float2(7, 7); float r = abs(e.x) + abs(e.y); if (r == 0) l = float3(1.0, 0.85, 0.2); else if (r < 3) l = k > 0.93 ? float3(1.0, 0.35, 0.45) : float3(1, 1, 1); }
        l = lerp(float3(0.24, 0.68, 0.16) * (fmod(abs(g.x + g.y), 2) < 1 ? 1.0 : 0.86), l, seen);
        Surface s = Plain(v, Rich(l), 0.95);
        c = Shade(v.At, s, n, Corner(v), 0, 0);
        float far = length(v.At - Eye.xyz); c = lerp(c, lerp(float3(0.045, 0.28, 0.050), float3(0.20, 0.070, 0.075), late), smoothstep(6, 20, far));
    }
    else if (part == 2)
    {
        // Blocks. The kind is the colour's first number, and a side goes from 0 to 1 for each block.
        float2 f = abs(n.y) > 0.7 ? v.Own.xz : abs(n.x) > 0.7 ? v.Own.zy : v.Own.xy; float2 b = f / 0.40;
        float3 l = Tile(frac(b), o.Tint.x * 8, floor(b.x) + floor(b.y) * 7 + o.More.z * 3, t, n.y > 0.7);
        Surface s = Plain(v, Rich(l), 0.85);
        c = Shade(v.At, s, n, Corner(v), 0, 0) + (o.Tint.x * 8 > 1.5 && o.Tint.x * 8 < 2.5 ? l * 0.22 : 0);
    }
    else if (part == 3)
    {
        // Figures out of small cubes: each has a colour of the sheet.
        float3 l = Sheet[(uint)(v.Uv.x + 0.5) & 15];
        Surface s = Plain(v, Rich(l), 0.7);
        c = Shade(v.At, s, n, 1, 0, 0) + Rich(l) * 0.10;
    }
    else if (part == 4)
    {
        // Coins and stones that turn.
        float3 l = Sheet[(uint)(v.Uv.x + 0.5) & 15];
        Surface s = Plain(v, l, 0.22); s.Metal = 0.6;
        c = Shade(v.At, s, n, 1, 0, 0) + l * (0.35 + 0.9 * Pow(saturate(dot(reflect(d, n), normalize(float3(-0.4, 0.6, 0.7)))), 8));
    }
    else if (part == 5)
    {
        // The wall behind the games: earth under the grass, and below it the blue stones of a cave. Far away its points melt into one colour.
        const float block = 0.0922;
        float2 p = float2(x, v.At.y) / block, g = floor(p), f = frac(p); float2 q = floor(f * 16);
        float r = Hash(float3(q, g.x * 3 + g.y * 17)), k = Any(g.x, g.y), down = 14 - g.y, edge_ = 1 + step(0.72, Any(g.x, 3));
        float2 e = min(q, 15 - q);
        float3 stone = lerp(float3(0.10, 0.24, 0.46), float3(0.14, 0.32, 0.56), k) * (r > 0.86 ? 1.16 : r < 0.14 ? 0.84 : 1), flat_ = lerp(float3(0.10, 0.24, 0.46), float3(0.14, 0.32, 0.56), k);
        if (min(e.x, e.y) < 1) stone *= q.x < 1 || q.y > 14 ? 1.34 : 0.58;
        float3 earth = float3(0.46, 0.26, 0.12) * (r > 0.85 ? 1.30 : r < 0.18 ? 0.72 : 1);
        bool above = down < edge_ || down < edge_ + 1 && q.y > 12 - 2 * floor(3 * Hash(float3(q.x, g.x, 4)));
        // Here and there something glitters in it.
        float2 m = abs(q - 7.5); bool gem = !above && k > 0.93 && m.x + m.y < 5 && fmod(q.x + q.y, 5) > 0;
        float seen = saturate(1.6 - 16 * 0.7 * max(fwidth(p.x), fwidth(p.y)));
        float3 l = lerp(above ? float3(0.46, 0.26, 0.12) : flat_ * 0.96, gem ? float3(0.35, 0.95, 0.90) : above ? earth : stone, seen);
        c = Walled(v, Rich(l), n, lerp(float3(2.1, 2.2, 2.4), float3(1.35, 1.0, 1.2), late)) * lerp(0.78, 1, saturate(v.At.y / 0.5));
        c += gem ? float3(0.10, 0.60, 0.55) * Pow(0.5 + 0.5 * sin(t * 1.4 + k * 300 + q.x * 0.4), 6) * seen : 0;
    }
    return Behind(o, float4(c + edge, 0));
}
