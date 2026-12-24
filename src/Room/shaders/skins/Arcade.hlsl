// Half past eleven in an arcade: rows of machines that play by themselves, a carpet under black light, neon, and a ball of mirrors.
#include "skin.hlsli"

float3 Cabinet(float n) { return Hue(0.83 + 0.137 * n) * float3(1.0, 0.75, 1.1) + 0.08; }

// ---- What is played on the machines. All of it is made up here, on a grid of 104 by 80 points. ----

float3 Shooter(float2 p, float t)
{
    float3 c = step(0.988, Hash(float3(p.x, floor(p.y + t * 14), 1))) * float3(0.5, 0.6, 0.9);
    float2 q = p - float2(10 + floor(9 * (0.5 + 0.5 * sin(t * 0.7))), 10 + floor(3 * sin(t * 0.33)));
    float2 cell = floor(q / float2(13, 11)), in_ = q - cell * float2(13, 11);
    if (cell.x >= 0 && cell.x < 6 && cell.y >= 0 && cell.y < 4)
    {
        float gone = step(frac(t * 0.043 + Any(cell.x, cell.y) * 0.9), 0.35);
        float2 e = in_; if (frac(t * 1.6) > 0.5 && e.y > 5) e.x = 7 - e.x + (e.x > 3 ? 1 : -1);
        c += Creature(floor(e), cell.y + 3) * (1 - gone) * Hue(0.33 + cell.y * 0.19) * 1.3;
    }
    float ship = floor(52 + 34 * sin(t * 0.9) * cos(t * 0.37));
    float2 s = p - float2(ship, 70);
    c += (abs(s.x) <= 5 && s.y >= 2 && s.y <= 5 || abs(s.x) <= 1 && s.y >= -1 && s.y < 2) ? float3(0.3, 1.2, 0.9) : 0;
    float shot = frac(t * 1.3), from = floor(52 + 34 * sin((t - shot / 1.3) * 0.9) * cos((t - shot / 1.3) * 0.37));
    c += (p.x == from && abs(p.y - 68 + shot * 74) < 3) ? float3(1.6, 1.4, 0.5) : 0;
    return c;
}
float3 Snake(float2 p, float t)
{
    float2 g = floor(p / 4);
    float3 c = float3(0.02, 0.10, 0.05) + 0.03 * fmod(abs(g.x + g.y), 2);
    float n = floor(t * 7);
    [loop] for (int i = 0; i < 18; i++)
    {
        float k = n - i;
        float2 at = floor(float2(13 + 10.5 * sin(k * 0.083), 10 + 7.4 * sin(k * 0.121 + 1)));
        if (all(at == g)) { c = lerp(float3(0.25, 1.3, 0.3), float3(0.05, 0.45, 0.4), i / 18.0); break; }
    }
    float m = floor(t / 3);
    if (all(g == floor(float2(3 + 20 * Any(m, 1), 2 + 15 * Any(m, 2))))) c = float3(1.6, 0.2, 0.25) * (0.7 + 0.3 * sin(t * 9));
    return p.x < 2 || p.y < 2 || p.x > 101 || p.y > 77 ? float3(0.2, 0.9, 1.0) : c;
}
float3 Racer(float2 p, float t)
{
    float hor = 34, bend = sin(t * 0.31) * 1.1;
    float3 c = 0;
    [branch] if (p.y < hor)
    {
        c = lerp(float3(0.25, 0.05, 0.45), float3(1.4, 0.45, 0.25), p.y / hor);
        float r = length(p - float2(52 - bend * 20, 26));
        if (r < 13) c = float3(1.6, 1.0, 0.3);
        float hill = 24 + floor(6 * Noise(float3(p.x * 0.09 + bend * 1.8 + 9, 2, 1)) * 2);
        if (p.y > hill) c = float3(0.16, 0.04, 0.26);
    }
    else
    {
    float d = (p.y - hor + 0.5) / 46, z = 1 / d;
    float mid = 52 + bend * z * z * 0.9 - bend * 0.9, half_ = 44 * d + 1, x = (p.x - mid) / half_;
    float band = step(0.5, frac(z * 0.9 + t * 3.2));
    c = band ? float3(0.05, 0.40, 0.16) : float3(0.04, 0.30, 0.12);
    if (abs(x) < 1.12) c = band ? float3(1.2, 1.2, 1.2) : float3(1.2, 0.12, 0.15);
    if (abs(x) < 1) c = 0.13;
    if (abs(x) < 0.03 && band) c = 0.9;
    float2 s = p - float2(52 + floor(10 * sin(t * 0.8)), 66);
    if (abs(s.x) < 9 && s.y > 0 && s.y < 7) c = s.y > 3 && abs(s.x) > 6 ? 0.03 : s.y > 2.5 && s.y < 5 && abs(s.x) > 3 && abs(s.x) < 6 ? float3(1.6, 0.5, 0.1) : float3(1.2, 0.08, 0.18);
    if (abs(s.x) < 6 && s.y > -4 && s.y <= 0) c = s.y > -3 && abs(s.x) < 5 ? float3(0.15, 0.45, 0.65) : float3(1.0, 0.06, 0.15);
    }
    return c;
}
float Fold(float x, float n) { x = fmod(abs(x), 2 * n); return x < n ? x : 2 * n - x; }
float3 Bricks(float2 p, float t)
{
    float3 c = float3(0.02, 0.02, 0.07);
    float2 b = float2(floor(p.x / 8), floor((p.y - 8) / 4)), in_ = float2(fmod(p.x, 8), fmod(p.y - 8, 4));
    if (b.y >= 0 && b.y < 7 && in_.x < 7 && in_.y < 3 && Any(b.x, b.y) > frac(t * 0.031)) c = Hue(b.y / 7.5) * 1.1 + 0.05;
    float2 ball = float2(2 + Fold(t * 47, 98), 38 + Fold(t * 39, 32));
    if (all(abs(p - floor(ball)) <= 1)) c = 1.5;
    if (abs(p.x - floor(clamp(ball.x + 5 * sin(t * 2.1), 9, 95))) < 9 && p.y > 71 && p.y < 75) c = float3(0.3, 0.8, 1.6);
    return c;
}
float3 Rocks(float2 uv, float t)
{
    // Lines drawn by the ray itself, without points.
    float2 p = uv * float2(104, 80);
    float3 c = 0;
    [loop] for (int i = 0; i < 6; i++)
    {
        float2 at = frac(float2(Any(i, 1), Any(i, 2)) + t * 0.045 * (float2(Any(i, 3), Any(i, 4)) - 0.5) * 2) * float2(124, 100) - 10;
        float2 q = p - at; float a = atan2(q.y, q.x) + t * (Any(i, 5) - 0.5), n = floor(a / 0.698), f = frac(a / 0.698), size = 4 + 7 * Any(i, 6);
        float r = size * lerp(0.75 + 0.5 * Any(n + 9 * (n < 0), i), 0.75 + 0.5 * Any((n + 1 >= 5 ? -4 : n + 1) + 9 * (n + 1 < 0 || n + 1 >= 5), i), f);
        c += float3(0.4, 1.3, 0.8) * exp(-abs(length(q) - r) * 1.8);
    }
    float2 q = mul(Turn(t * 0.8 + sin(t)), p - float2(52, 40));
    float d = max(abs(q.x) * 0.9 + q.y * 0.45, -q.y) - 3;
    c += float3(0.8, 1.2, 1.6) * exp(-abs(d) * 1.8);
    float s = frac(t * 1.1) * 46;
    c += float3(1.6, 1.5, 1.0) * exp(-length(q - float2(0, -s)) * 1.2);
    return c;
}
float3 Gems(float2 p, float t)
{
    float2 g = floor((p - float2(24, 0)) / 7), in_ = fmod(p - float2(24, 0), 7);
    float turn = floor(t / 5.5), u = frac(t / 5.5), high = 3 + floor(4 * Any(g.x, turn)), col = floor(8 * Any(turn, floor(u * 4)));
    float3 c = float3(0.015, 0.015, 0.035);
    float y = 10 - g.y;
    bool here = y < high && !(u > 0.86 && y < 2 && frac(t * 7) > 0.5);
    float kind = Any(g.x * 3 + y, turn);
    if (g.x == col && abs(g.y - floor(frac(u * 4) * (10 - high))) < 0.5) { here = true; kind = Any(turn, floor(u * 4) + 20); }
    if (here) { float2 q = abs(in_ - 3); c = q.x + q.y < 4 ? Hue(floor(kind * 5) / 5 + 0.07) * (in_.y < 3 ? 1.5 : 0.7) : c; }
    if (g.x < 0 || g.x > 7) c = Creature(floor(fmod(p, float2(12, 14)) - 2), 7 + floor(p.y / 14)) * float3(0.20, 0.10, 0.35) + float3(0.05, 0.02, 0.10);
    return c;
}
float3 Played(float2 uv, uint g, float t)
{
    float2 p = floor(uv * float2(104, 80));
    float3 c = 0;
    [branch] if (g == 0) c = Shooter(p, t);
    else if (g == 1) c = Racer(p, t);
    else if (g == 2) c = Snake(p, t);
    else if (g == 3) c = Rocks(uv, t);
    else if (g == 4) c = Bricks(p, t);
    else c = Gems(p, t);
    // Nobody has paid.
    if (frac(t / 9 + g * 0.17) < 0.42 && frac(t * 1.1) < 0.62)
    {
        float2 q = (p - float2(18, 36)) / float2(7, 9);
        float w = Word(uint2(W4(8, 13, 18, 4), W4(17, 19, 31, 2)), q) + Word(uint2(W4(14, 8, 13, 31), W4(31, 31, 31, 31)), q - float2(8, 0));
        if (q.x > -0.5 && q.x < 12.3 && q.y > -0.3 && q.y < 1.3) c = w > 0 ? float3(1.6, 1.3, 0.3) : c * 0.12;
    }
    float s = step(p.y, 6) * step(3, p.y);
    return c;
}

/// Shapes that glow under black light, thrown over a carpet.
float3 Carpet(float2 p, out float all)
{
    float3 c = 0; all = 0;
    [unroll] for (int k = 0; k < 3; k++)
    {
        float2 q = p * (k == 0 ? 3.1 : k == 1 ? 4.7 : 9.0) + k * 7.3, g = floor(q);
        float kind = Any(g.x + k * 31, g.y);
        float2 f = mul(Turn(kind * 40), frac(q) - 0.5 - 0.16 * (float2(Any(g.x, g.y + 5), Any(g.x + 9, g.y)) - 0.5));
        float d;
        if (k == 2) d = length(f) - 0.09;
        else if (kind < 0.25) d = abs(length(f) - 0.20) - 0.035;
        else if (kind < 0.5) { f.y += 0.075 * sin(f.x * 26); d = max(abs(f.y) - 0.028, abs(f.x) - 0.33); }
        else if (kind < 0.72) d = abs(max(abs(f.x) * 0.866 + f.y * 0.5, -f.y) - 0.12) - 0.028;
        else if (kind < 0.86) { d = length(f) - 0.12; d = min(d, abs(length(f * float2(0.52, 1.9)) - 0.125) - 0.016); }
        else { float a = atan2(f.x, f.y); d = length(f) * (1.0 + 0.45 * cos(a * 5)) - 0.15; }
        float w = max(fwidth(q.x), fwidth(q.y)), in_ = smoothstep(w, -w, d) * (k == 2 ? step(0.5, kind) : 1);
        c = lerp(c, Hue(floor(kind * 23) / 6.0 + k * 0.21) * float3(1.0, 0.8, 1.0) + float3(0.10, 0, 0.12), in_);
        all = max(all, in_);
    }
    return c;
}

float4 Arcade(V v) : SV_Target
{
    Object o = Objects[v.Id];
    float3 edge = Come(o, v.At, v.Pos.xy);
    uint part = v.Matter - OWN;
    float t = Eye.w;
    float3 d = normalize(v.At - Eye.xyz), n = normalize(v.Normal), c = 0;
    float x = v.At.x + o.Extra.x, far = length(v.At - Eye.xyz);
    // The light of the screens falls on what is before them.
    float cell = floor(x / 0.98 + 0.5);
    float flick = 0.85 + 0.15 * Noise(float3(cell * 7, t * 5, 1));
    if (part == 0)
    {
        if (n.y < -0.5)
        {
            // The ceiling: black, with small lamps that take turns.
            float2 q = float2(x, v.At.z) / 0.55, g = floor(q); float r = length(frac(q) - 0.5);
            float on = 0.5 + 0.5 * sin(t * 2.2 - g.x * 0.8 + g.y * 1.7);
            c = float3(0.012, 0.008, 0.022) + Hue(g.x * 0.09 + t * 0.03) * (smoothstep(0.075, 0.055, r) * 2.4 + 0.12 * exp(-r * 9)) * on * on;
        }
        else
        {
            // Stripes of colour run along the wall and turn upwards here and there.
            float bend = 0.55 * abs(frac(x / 3.92) * 2 - 1), h = v.At.y - 1.72 - bend * 0.9 + 0.25;
            float band = h / 0.075, k = floor(band);
            c = float3(0.030, 0.014, 0.055) * (0.8 + 0.4 * Clouds(v.At * 3));
            if (k >= 0 && k < 5) { float f = abs(frac(band) - 0.5); c += lerp(lerp(float3(1.5, 0.10, 0.55), float3(1.6, 0.55, 0.10), saturate(k / 2)), float3(0.10, 0.75, 1.2), saturate((k - 2) / 2)) * smoothstep(0.42, 0.36, f) * (0.10 + 0.42 * Pow(0.5 + 0.5 * sin(x * 1.6 - t * 2.4 + k * 0.5), 6)); }
            c += Cabinet(cell) * exp(-abs(v.At.y - 1.85) * 2.4) * 0.05;
            c *= 1 + 0.6 * exp(-abs(v.At.y - 2.35) * 3);
        }
    }
    else if (part == 1)
    {
        float all;
        float3 shapes = Carpet(float2(x, v.At.z), all);
        Surface s = Plain(v, lerp(float3(0.010, 0.008, 0.040), shapes * 0.35, all), 0.9);
        float seen = Seen(v.At, 0.02);
        s.Colour *= 0.75 + 0.5 * lerp(0.5, Noise(float3(x * 160, 1, v.At.z * 160)), seen);
        c = Shade(v.At, s, n, Corner(v), 0, 0) + shapes * all * 0.60 * Corner(v);
        float back = max(v.At.z + 1.75, 0);
        c += Cabinet(cell) * flick * 0.16 * exp(-back * 1.5) * (0.5 + 0.5 * cos((x / 0.98 - cell) * 6.28)) * step(-1.9, v.At.z);
    }
    else if (part == 2 && v.Uv.x > 50)
    {
        // The back of the shelves: light behind dark glass, brighter in the middle of each line, with small shapes as on the carpet.
        float pitch = max(o.Front.z, 0.1), up = frac((v.At.y - ShelfLow) / pitch), side = abs(v.Uv.x - 100.5) * 2;
        float3 of = lerp(float3(0.10, 0.20, 0.52), float3(0.40, 0.085, 0.50), saturate(v.Uv.y * -1 + 1));
        float2 q = float2(v.Uv.x * 9, v.At.y * 10), g = floor(q); q = frac(q) - 0.5; float k = Any(g.x, g.y);
        float shape_ = k < 0.33 ? Stroke(length(q) - 0.18, 0.02) : k < 0.66 ? Stroke(max(abs(q.x), abs(q.y)) - 0.15, 0.02) : Stroke(max(abs(q.x) * 0.866 + q.y * 0.5, -q.y) - 0.13, 0.02);
        c = of * (0.62 + 0.55 * smoothstep(0.1, 0.95, up)) * (1.05 - 0.35 * side * side) * lerp(0.35, 1, Corner(v)) + Hue(k * 7) * shape_ * 0.10;
    }
    else if (part == 2)
    {
        // The body: black, with stripes at its sides, and edges in a bright colour.
        float id = o.Tint.x * 8;
        float3 own = Cabinet(id * 1.7);
        Surface s = Plain(v, float3(0.020, 0.018, 0.028), 0.34);
        s.Coat = 0.4;
        if (abs(n.x) > 0.7) { float w = v.Own.y * 1.0 + v.Own.z * 0.9 + 0.08 * sin(v.Own.z * 9); float b = frac(w * 1.6 + 0.1); s.Colour = b < 0.42 ? own * 0.55 : b < 0.52 ? float3(0.8, 0.75, 0.6) * 0.7 : s.Colour; }
        else if (v.Own.y < 0.8 && n.z > 0.5)
        {
            // Two slots for coins, with a light behind them.
            float2 q = float2(abs(v.Own.x) - 0.075, v.Own.y - 0.52);
            if (all(abs(q) < float2(0.045, 0.075))) { s.Colour = 0.05; s.Metal = 0.7; if (all(abs(q - float2(0, 0.015)) < float2(0.016, 0.026))) c += float3(1.7, 0.18, 0.08) * (0.6 + 0.4 * sin(t * 2 + id)); }
        }
        c += Shade(v.At, s, n, Corner(v), 0, 0);
        if (n.z > 0.2) c += own * 0.05 * flick * exp(-max(1.0 - v.Own.y, 0) * 3.2);
    }
    else if (part == 3)
    {
        float id = o.Tint.x * 8;
        float2 q = v.Uv - 0.5;
        float3 own = Cabinet(id * 1.7), two = Cabinet(id * 1.7 + 2.3);
        float ray = 0.5 + 0.5 * cos(atan2(q.y, q.x * 3) * 14 + t * 0.7);
        c = lerp(own, two, saturate(v.Uv.y + 0.25 * (ray - 0.5))) * (1.15 + 0.35 * ray) * (1 - 0.5 * dot(q, q));
        c *= 1 - 0.55 * step(0.985, Hash(float3(floor(t * 11), id, 4)));
    }
    else if (part == 4)
    {
        uint g = (uint)(o.Tint.x * 8 + 0.5) % 6;
        float2 dx = ddx(v.Uv), dy = ddy(v.Uv);
        float2 e = v.Uv - 0.5; float2 uv = e * (1 + 0.12 * dot(e, e)) + 0.5;
        float when = t + o.More.z * 13.7 + g * 5;
        c = (Played(uv + dx * 0.375 + dy * 0.125, g, when) + Played(uv - dx * 0.125 + dy * 0.375, g, when) + Played(uv - dx * 0.375 - dy * 0.125, g, when) + Played(uv + dx * 0.125 - dy * 0.375, g, when)) * 0.25;
        float line_ = 0.5 + 0.5 * cos(uv.y * 80 * 6.2832);
        c *= lerp(1, 0.62 + 0.62 * line_, saturate(1.6 - fwidth(uv.y) * 80 * 2)) * 1.5;
        c += float3(0.02, 0.025, 0.04) + Around(v.At, reflect(d, n), 0.1) * 0.05;
        float2 in_ = smoothstep(0.5, 0.485, abs(uv - 0.5)); c *= in_.x * in_.y;
    }
    else if (part == 5)
    {
        // Balls and buttons, lit from inside.
        c = Hue(o.Tint.x * 5 + v.Uv.x * 3) * 0.10 + Shade(v.At, Plain(v, Hue(floor(v.Own.x * 19) * 0.31 + o.Tint.x) * 0.7, 0.2), n, 1, 0, 0) + Hue(floor(v.Own.x * 19) * 0.31 + o.Tint.x) * (0.25 + 0.25 * sin(t * 4 + v.Own.x * 60));
    }
    else if (part == 8)
    {
        // The ball of mirrors.
        float2 g = float2(floor(v.Uv.x * 44), floor(v.Uv.y * 22));
        float2 f = abs(frac(v.Uv * float2(44, 22)) - 0.5);
        float3 m = normalize(n + 0.25 * (float3(Any(g.x, g.y), Any(g.y, g.x + 3), Any(g.x + 7, g.y)) - 0.5));
        c = Around(v.At, reflect(d, m), 0.05) * 1.4 + 0.02;
        c += Hue(Any(g.x, g.y + 1)) * Pow(saturate(dot(reflect(d, m), normalize(float3(0.4, 0.5, 0.75)))), 30) * 9 + Pow(0.5 + 0.5 * sin(t * 1.9 + Any(g.x, g.y) * 60), 24) * 3;
        c *= max(f.x, f.y) > 0.45 ? 0.15 : 1;
    }
    else if (part == 9)
    {
        // A ball of glass with lightning in it, that looks for the way out.
        float nv = saturate(dot(n, -d));
        float3 p = v.Own / 0.105;
        float3 q = p - normalize(mul(float3(d), float3x3(1, 0, 0, 0, 1, 0, 0, 0, 1))) * -nv; // the middle of the ray through the ball
        float r = length(q), glow = 0;
        [loop] for (int i = 0; i < 7; i++)
        {
            float s = i * 2.4 + 0.35 * t * ((uint)i % 2 ? 1 : -1), up = sin(i * 1.9 + t * 0.43);
            float3 w = normalize(float3(cos(s), up * 1.1, sin(s)));
            float along = dot(q, w), wob = 0.13 * (Noise(float3(along * 4, i * 5, t * 2.6)) - 0.5) + 0.07 * (Noise(float3(along * 11, i * 3, t * 5)) - 0.5);
            float3 side = normalize(cross(w, float3(0.3, 1, 0.2)));
            float e = length(q - w * along - side * wob * 2);
            glow += along > 0 ? (0.013 / (e + 0.012) * 0.7 + 0.02 / (e * e * 30 + 0.12)) * saturate(1.2 - along) : 0;
        }
        c = lerp(float3(0.55, 0.12, 1.5), float3(1.6, 0.6, 1.4), saturate(glow * 0.6)) * glow * 0.75 + float3(1.4, 0.7, 1.8) * exp(-r * 9) + float3(0.35, 0.08, 0.75) * Pow(1 - nv, 2.5) * 0.7;
        float3 shine = Around(v.At, reflect(d, n), 0.05) * (0.04 + 0.6 * Pow(1 - nv, 5));
        return float4(c + shine + edge, 0.10 + 0.25 * Pow(1 - nv, 3));
    }
    else
    {
        // Tubes: their colour is the thing's own.
        float shaky = o.Tint.x > 0.94 && Hash(float3(floor(t * 13), 5, floor(o.More.z))) > 0.86 && frac(t / 6 + o.More.z * 0.3) > 0.55 ? 0.25 : 1;
        float3 gas = part == 6 ? float3(3.6, 0.22, 1.5) : float3(0.25, 2.2, 3.4);
        c = gas * shaky * (0.75 + 0.5 * saturate(dot(n, -d)));
    }
    return Behind(o, float4(c + edge, 0));
}
