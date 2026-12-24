// What the looks of the game room have in common. Each has a file of its own beside this one, which draws the parts that only it has: a sky or a
// world behind everything, the ground, and things that no other room has. All else in it is drawn by room.hlsl, in the light of that room.
#include "../room.hlsl"

#define OWN 106 // Matter.Own

/// A line of this half width around 0, as sharp as the pixels allow. When it is finer than those it gets fainter, not broken.
float Stroke(float d, float wide) { float px = max(fwidth(d), 1e-5), w = max(wide, px * 0.7); return smoothstep(w + px * 0.7, w - px * 0.7, abs(d)) * saturate(wide / w * 1.2); }
/// The same for lines that come again after each whole number.
float Strokes(float x, float wide) { float px = max(fwidth(x), 1e-5), w = min(max(wide, px * 0.7), 0.5); return lerp(smoothstep(w + px * 0.7, w - px * 0.7, abs(frac(x - 0.5) - 0.5)), wide * 2, saturate(px * 1.6 - 0.4)); }
float2x2 Turn(float a) { float s, c; sincos(a, s, c); return float2x2(c, -s, s, c); }
float3 Hue(float h) { return saturate(abs(frac(h + float3(0, 2.0 / 3, 1.0 / 3)) * 6 - 3) - 1); }
float Pow(float x, float e) { return pow(max(x, 0), e); }
float Bell(float x) { return exp(-x * x); }
float Any(float a, float b) { return Hash(float3(a, b, 7.31)); }

/// Stars in all directions, some of which twinkle.
float3 Stars(float3 d, float many, float t)
{
    float3 sum = 0;
    [unroll] for (int k = 0; k < 2; k++)
    {
        float3 p = d * (k ? 95 : 48), c = floor(p);
        float r = Hash(c + k * 19);
        if (r > many) continue;
        float3 at = c + 0.25 + 0.5 * float3(Hash(c + 3), Hash(c + 5), Hash(c + 9));
        float e = length(p - at), px = length(fwidth(p)) * 0.5, size = 0.10;
        float shine = exp(-e * e / (size * size + px * px)) * size * size / (size * size + px * px) * 4;
        sum += shine * (0.35 + 0.65 * Hash(c + 13)) * (0.75 + 0.25 * sin(t * (1 + 4 * Hash(c + 17)) + r * 900)) * lerp(float3(1, 0.80, 0.62), float3(0.70, 0.84, 1.15), Hash(c + 23)) * (k ? 0.7 : 1.2);
    }
    return sum;
}

/// A surface of a plain colour, for Shade.
Surface Plain(V v, float3 colour, float rough) { Surface s; s.Colour = colour; s.Rough = rough; s.Metal = 0; s.Coat = 0; s.Normal = normalize(v.Normal); return s; }
float Corner(V v) { return Corners.SampleLevel(Smooth, v.Pos.xy * Size.zw, 0).x; }

/// Light on a wall behind the games. It fills most of the picture, so it has simple light of its own: what is there all around, and the sun with its shadows.
float3 Walled(V v, float3 colour, float3 normal, float3 around)
{
    float3 n = normalize(v.Normal);
    float lit = Lit(v.At, n) * saturate(dot(n, Sun.xyz) * 6 + 0.1) * saturate(dot(normal, Sun.xyz));
    [branch] if (Air.x > 0.5) lit *= Gobo(v.At);
    return colour * (around * lerp(0.35, 1, Corner(v)) + SunColour.rgb * saturate(lit));
}

/// Letters of 3 by 5 points: A to Z are 0 to 25, then the digits. p goes over the letter from 0 to 1, from its upper left corner.
static const uint Letters[36] = { 11245, 27566, 14627, 27502, 31143, 31140, 14699, 23533, 29847, 4714, 23469, 18727, 24557, 27501, 11114, 27556, 11097, 27565, 14478, 29842, 23407, 23402, 23549, 23213, 23186, 29351, 31599, 11415, 25255, 25230, 23497, 31118, 14831, 29330, 31727, 31694 };
float Letter(uint c, float2 p)
{
    if (c > 35 || p.x < 0 || p.y < 0 || p.x >= 1 || p.y >= 1) return 0;
    return (Letters[c] >> (14 - (uint)(p.x * 3) - 3 * (uint)(p.y * 5))) & 1;
}
/// A word: up to eight letters, five bits each and 31 for a gap. p.x goes from 0 to the number of letters.
float Word(uint2 w, float2 p)
{
    if (p.x < 0 || p.x >= 8) return 0;
    uint k = (uint)p.x, c = k < 4 ? (w.x >> (15 - 5 * k)) & 31 : (w.y >> (15 - 5 * (k - 4))) & 31;
    return Letter(c == 31 ? 99 : c, float2((p.x - k) * 1.32, p.y));
}
#define W4(a, b, c, d) ((a) << 15 | (b) << 10 | (c) << 5 | (d))

/// A little creature of 8 by 8 points that nobody drew: every number has its own.
float Creature(float2 c, float seed)
{
    if (c.x < 0 || c.y < 0 || c.x > 7 || c.y > 7) return 0;
    float x = c.x < 4 ? c.x : 7 - c.x;
    float eye = c.y == 3 && x == 2 ? 0 : 1;
    return step(0.42 + 0.12 * abs(c.y - 3.5) / 3.5 - 0.35 * (x > 1.5 && c.y > 0.5 && c.y < 6.5), Hash(float3(x, c.y, seed))) * eye;
}
