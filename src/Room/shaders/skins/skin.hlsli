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
