// A road into a sunset that never ends: a grid of light, mountains of wire, and palms along the way.
#include "skin.hlsli"

static const float3 SunAt = normalize(float3(-0.150, 0.150, -1));

float Ridge(float a, float k) { return Noise(float3(a * 5, k, 3)) * 0.6 + Noise(float3(a * 11, k, 9)) * 0.28 + Noise(float3(a * 27, k, 5)) * 0.12; }

float3 Heaven(float3 d, float t)
{
    float h = d.y;
    float3 c = lerp(float3(1.9, 0.42, 0.22), float3(0.95, 0.07, 0.48), smoothstep(0.0, 0.11, h));
    c = lerp(c, float3(0.20, 0.020, 0.34), smoothstep(0.07, 0.26, h));
    c = lerp(c, float3(0.012, 0.008, 0.060), smoothstep(0.20, 0.62, h));
    c += Stars(d, 0.17, t) * smoothstep(0.12, 0.34, h) * 1.6;
    // Something falls now and then.
    float n = floor(t / 5.5), u = frac(t / 5.5) * 4;
    float2 q = float2(atan2(d.x, -d.z), h), from = float2(Any(n, 1) * 1.5 - 0.6, 0.34 + 0.18 * Any(n, 2));
    q = mul(Turn(0.5 + 0.4 * Any(n, 3)), q - from); q.x += u * 0.9 - 0.4;
    if (u < 1) c += float3(1.2, 1.1, 1.5) * smoothstep(0.26, 0.0, q.x) * step(0, q.x) * Bell(q.y / 0.0014) * sin(u * 3.14) * 2;

    c *= 0.62;

    // The sun, cut into stripes from below. They sink through it.
    float r = 0.150;
    float3 x = normalize(cross(float3(0, 1, 0), SunAt)), y = cross(SunAt, x);
    float2 s = float2(dot(d, x), dot(d, y)) / max(dot(d, SunAt), 0.01) / r;
    float disc = length(s), px = fwidth(disc);
    float glow = exp(-max(disc - 1, 0) * 2.1);
    c += float3(1.0, 0.13, 0.30) * glow * 0.55;
    if (dot(d, SunAt) > 0)
    {
        float v = s.y * 5.6 + t * 0.22, cut = lerp(0.50, 0.0, saturate((s.y + 1) / 1.45));
        float bar = cut <= 0.001 ? 1 : smoothstep(cut - fwidth(v), cut + fwidth(v), abs(frac(v) - 0.5) * 1.0 + 0.0);
        float in_ = smoothstep(1 + px, 1 - px, disc);
        float3 fire = lerp(float3(2.4, 0.16, 0.42), float3(3.0, 1.45, 0.16), smoothstep(-0.9, 0.7, s.y));
        c = lerp(c, fire, in_ * bar);
    }

    // Two ranges of mountains, the near one with its edges in light.
    float a = atan2(d.x, -d.z) + 0.15, valley = smoothstep(0.03, 0.42, abs(a));
    float far = 0.018 + (0.035 + 0.11 * Ridge(a, 1)) * (0.25 + 0.75 * valley);
    c = lerp(c, float3(0.13, 0.008, 0.15) + float3(0.35, 0.02, 0.12) * saturate(1 - h * 12), smoothstep(far + 0.0008, far - 0.0008, h));
    float near = 0.006 + 0.155 * Ridge(a + 7, 5) * smoothstep(0.10, 0.62, abs(a));
    float in2 = smoothstep(near + 0.0008, near - 0.0008, h);
    if (in2 > 0)
    {
        float up = saturate(h / max(near, 1e-3));
        float3 rock = float3(0.030, 0.006, 0.070);
        float w = Strokes(a * 24 + up * 0.8, 0.028) + Strokes(a * 24 - up * 0.8, 0.028) + Strokes(up * 4.5, 0.045);
        rock += float3(0.10, 0.75, 1.25) * w * (0.18 + 0.85 * up);
        c = lerp(c, rock, in2);
    }
    c += float3(0.35, 1.1, 1.5) * Bell((h - near) / 0.0022) * smoothstep(0.10, 0.3, abs(a)) * 0.9;
    return c;
}

float4 Drive(V v) : SV_Target
{
    Object o = Objects[v.Id];
    float3 edge = Come(o, v.At, v.Pos.xy);
    uint part = v.Matter - OWN;
    float t = Eye.w;
    float3 d = normalize(v.At - Eye.xyz), c = 0;
    if (part == 0)
    {
        if (d.y > 0) c = Heaven(float3(d.x, max(d.y, 0.0005), d.z), t);
        else
        {
            // Past the end of the ground it goes on to the horizon, too far away for its lines to be seen.
            float far = min(8 / max(-d.y, 1e-3), 900);
            c = lerp(float3(0.34, 0.12, 0.32), float3(0.95, 0.10, 0.22), 1 - exp(-max(far - 12, 0) * 0.020));
        }
    }
    else if (part == 1)
    {
        // The ground with its grid.
        float2 p = float2(v.At.x + o.Extra.x, v.At.z);
        float2 q = p / 2.4;
        float far = length(v.At.xz - Eye.xz);
        Surface s = Plain(v, float3(0.030, 0.012, 0.060), 0.22 + 0.12 * Noise(float3(p * 3, 1)));
        s.Coat = 0.5;
        c = Shade(v.At, s, s.Normal, Corner(v), 0, 0);
        float x = Strokes(q.x, 0.010), z = Strokes(q.y, 0.010);
        float soft = Bell((abs(frac(q.x - 0.5) - 0.5)) / 0.10) + Bell((abs(frac(q.y - 0.5) - 0.5)) / 0.10);
        float3 pink = float3(1.7, 0.10, 1.05), blue = float3(0.10, 0.95, 1.6);
        float3 line_ = lerp(pink, blue, 0.5 + 0.5 * sin(far * 0.55 - t * 0.7));
        c += line_ * (max(x, z) * 1.9 + soft * 0.13 * exp(-far * 0.12));
        // Lights that race along some of the lines.
        float n = floor(q.x + 0.5), run = frac(v.At.z / 17 + t * (0.35 + 0.25 * Any(n, 4)) * (Any(n, 5) > 0.4 ? -1 : 1) + Any(n, 6));
        c += lerp(blue, float3(2.0, 1.3, 0.4), Any(n, 8)) * step(0.62, Any(n, 7)) * x * pow(run, 14) * 9;
        // The sun lies on it as a long stripe, broken by the ground.
        float3 r = reflect(d, float3(0, 1, 0));
        float side = (r.x - SunAt.x / -SunAt.z * -r.z) / 0.16;
        c += float3(1.9, 0.42, 0.30) * Bell(side) * (0.10 + 0.55 * smoothstep(1, 22, far)) * (0.7 + 0.3 * Noise(float3(p.x * 0.7, p.y * 6, 2)));
        c = lerp(c, float3(0.95, 0.10, 0.22), 1 - exp(-max(far - 12, 0) * 0.020));
    }
    else if (part == 2)
    {
        // Palms, dark against the sky, with the light of the sun and the ground on their edges.
        float3 n = normalize(v.Normal);
        float rim = Pow(1 - abs(dot(n, d)), 2.5);
        float far = length(v.At.xz - Eye.xz);
        c = float3(0.020, 0.010, 0.045) + rim * lerp(float3(0.95, 0.10, 0.60), float3(0.12, 0.65, 1.1), saturate(0.5 + 0.5 * n.x)) * 0.55 + saturate(-n.y) * float3(0.5, 0.04, 0.35) * 0.35;
        c = lerp(c, float3(0.55, 0.030, 0.20), 1 - exp(-max(far - 6, 0) * 0.022));
    }
    else if (part == 6)
    {
        // The deck: dark and polished, with thin lines of light let into it. The sun lies on it.
        float2 p = float2(v.At.x + o.Extra.x, v.At.z);
        float far = length(v.At.xz - Eye.xz);
        Surface s = Plain(v, float3(0.030, 0.016, 0.060), 0.10 + 0.06 * Noise(float3(p * 2.2, 4)));
        s.Coat = 0.7;
        c = Shade(v.At, s, s.Normal, Corner(v), 0, 0);
        if (v.Normal.y > 0.5)
        {
            float3 r = reflect(d, float3(0, 1, 0));
            c += Heaven(normalize(float3(r.x, max(r.y, 0.001), r.z)), t) * (0.05 + 0.45 * Pow(1 - saturate(-d.y), 4));
            float seam = max(Strokes(p.x / 1.844, 0.0022), Strokes((p.y + 1.95) / 1.39, 0.0028));
            c += lerp(float3(1.5, 0.12, 0.95), float3(0.10, 0.85, 1.4), 0.5 + 0.5 * sin(p.x * 0.8 + t * 0.6)) * seam * (0.35 + 0.65 * pow(0.5 + 0.5 * sin(p.x * 1.7 + p.y * 2.2 - t * 1.8), 4)) * exp(-far * 0.10);
        }
    }
    else if (part == 7)
    {
        // The wall behind the games: dark plum that gets lighter upwards, with a fine grid let into it.
        float up = saturate((v.At.y - 0.07) / 1.3);
        float3 of = lerp(float3(0.050, 0.014, 0.110), float3(0.170, 0.026, 0.170), up), n = normalize(v.Normal);
        float ao = Corner(v), high = v.At.y - 0.72;
        // It fills most of the picture, so it has a light of its own: the evening, its shadows, and a shine of the sky that goes along with whoever looks.
        float lit = Lit(v.At, n) * saturate(dot(n, Sun.xyz) * 6 + 0.1) * saturate(dot(n, Sun.xyz));
        float sheen = Bell((d.x / max(-d.z, 0.2) + 0.45 * high - 0.12) / 0.20);
        c = of * (0.80 * ao + SunColour.rgb * lit) + float3(0.10, 0.020, 0.085) * sheen * ao * (0.35 + 0.65 * up);
        float net = max(Strokes(v.Uv.x * 16, 0.012), Strokes(v.At.y * 17.35, 0.012));
        c += lerp(float3(0.05, 0.45, 0.80), float3(0.95, 0.08, 0.60), up) * net * 0.16;
    }
    else if (part == 8)
    {
        // The windows of light that the games stand before: an evening sky, neither as dark nor as bright as any box.
        float up = 1 - v.Uv.y, side = abs(v.Uv.x - 0.5) * 2;
        c = lerp(float3(0.62, 0.13, 0.26), float3(0.17, 0.055, 0.40), smoothstep(0, 0.95, up)) * (0.86 - 0.34 * side * side) * lerp(0.55, 1, Corner(v));
        c += float3(0.20, 0.06, 0.16) * smoothstep(0.75, 1, up);
    }
    else
    {
        // Tubes full of gas. One of them has trouble now and then.
        float shaky = part == 4 ? 1 - 0.75 * step(0.93, Hash(float3(floor(t * 14), 3, 1))) * step(0.5, frac(t / 7)) : 1;
        float3 gas = part == 3 ? float3(3.6, 0.28, 1.7) : part == 4 ? float3(0.35, 2.5, 3.3) : float3(3.6, 1.7, 0.30);
        c = gas * shaky * (0.75 + 0.5 * saturate(dot(normalize(v.Normal), -d))) * (0.92 + 0.08 * sin(t * 11));
    }
    return Behind(o, float4(c + edge, 0));
}
