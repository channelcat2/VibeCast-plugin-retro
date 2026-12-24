// The deck of a station that goes around a planet with rings.
#include "skin.hlsli"

static const float3 Sol = normalize(float3(0.78, 0.40, 0.62));
static const float3 World = float3(-6.5, 11.0, -46);
static const float Large = 9.6;
static const float3 Axis = normalize(float3(-0.34, 1, 0.42));

float Rings(float r) { float a = 0.55 + 0.45 * Noise(float3(r * 5.3, 1, 1)); a *= 0.5 + 0.7 * Noise(float3(r * 17, 5, 1)); return a * smoothstep(1.28, 1.34, r) * smoothstep(2.25, 2.12, r) * (1 - 0.9 * smoothstep(0.035, 0.015, abs(r - 1.80))); }

float3 Space(float3 d, float t)
{
    float3 c = float3(0.004, 0.005, 0.014);
    // Clouds of gas.
    float3 q = d * 2.1 + float3(1.7, 0, 0);
    float a = Clouds(q + 0.8 * Clouds(q * 1.7)), b = Clouds(q * 1.9 + 5);
    c += float3(0.42, 0.06, 0.34) * Pow(saturate(a * 1.75 - 0.62), 2) * 1.5 + float3(0.03, 0.20, 0.42) * Pow(saturate(b * 1.8 - 0.62), 2) * 1.4;
    c *= 0.45 + 0.9 * saturate(1 - 1.5 * saturate(Noise(d * 7 + 3) - 0.35));
    c += Stars(d, 0.15, t) * 1.1;
    // The sun, with its rays.
    float s = saturate(dot(d, Sol));
    c += float3(1.0, 0.82, 0.62) * (Pow(s, 3000) * 60 + Pow(s, 220) * 1.6 + Pow(s, 14) * 0.13);

    // The planet: bands of cloud that flow past each other, and a storm.
    float3 y = Axis, x = normalize(cross(y, float3(0, 0, 1))), z = cross(x, y);
    float along = dot(World, d), miss = dot(World, World) - along * along;
    float ring = 0, before = 0;
    float down = dot(World, y) / (abs(dot(d, y)) < 1e-4 ? 1e-4 : dot(d, y));
    float3 on = d * down - World; float r = length(on) / Large;
    float3 dust = lerp(float3(0.95, 0.72, 0.50), float3(0.62, 0.52, 0.60), saturate((r - 1.3) * 1.2)) * 0.85;
    if (down > 0)
    {
        ring = Rings(r);
        // The planet throws its shadow over them.
        float k = dot(on, Sol); float3 off = on - Sol * k;
        if (k < 0) ring *= smoothstep(0.96, 1.03, length(off) / Large) * 0.96 + 0.04;
    }
    float edge = sqrt(max(miss, 0)) / Large, px = max(fwidth(edge), 1e-4);
    float disc = along > 0 ? smoothstep(1 + px, 1 - px, edge) : 0;
    float hit = along - sqrt(max(Large * Large - miss, 0));
    if (down > hit) c += dust * ring * 0.0; // Behind it: drawn below, where the planet is not.
    float3 back = lerp(c, dust * (0.6 + 0.5 * ring), saturate(ring) * 0.9);
    float3 n = normalize(d * hit - World);
    if (disc > 0)
    {
        float lat = dot(n, y), lon = atan2(dot(n, z), dot(n, x));
        float band = lat * 7.5 + 0.35 * Noise(float3(lat * 9, 3, 1));
        float flow = lon * 5 + t * 0.035 * sin(floor(band) * 2.4 + 1);
        float swirl = Clouds(float3(cos(lon) * 3, lat * 11, sin(lon) * 3) + 0.55 * Noise(float3(cos(flow) * 4, lat * 22, sin(flow) * 4)));
        float v = band + swirl * 1.5;
        float3 p = lerp(float3(0.86, 0.52, 0.27), float3(0.95, 0.80, 0.60), 0.5 + 0.5 * sin(v * 2.1));
        p = lerp(p, float3(0.55, 0.22, 0.14), 0.7 * smoothstep(0.55, 0.95, 0.5 + 0.5 * sin(v * 1.27 + 2)));
        float2 e = float2((lon + 0.9 - 0.02 * t % 6.2832) , (lat + 0.30) * 2.2); e.x -= 6.2832 * floor(e.x / 6.2832 + 0.5);
        float spot = length(e); p = lerp(p, float3(0.80, 0.20, 0.10) * (0.7 + 0.6 * Noise(float3(spot * 24 - t * 0.15, atan2(e.y, e.x) * 1.5, 2))), smoothstep(0.30, 0.20, spot));
        float day = dot(n, Sol), light = smoothstep(-0.10, 0.55, day);
        // The rings lie as thin shadows on it.
        float h = dot(n, y) / -dot(Sol, y); if (h > 0) light *= 1 - 0.7 * Rings(length(n + Sol * h));
        float3 g = p * (light * 1.25 + 0.012);
        float rim = Pow(1 - saturate(-dot(n, d)), 3.5);
        g += float3(1.0, 0.62, 0.38) * rim * light * 0.9;
        back = lerp(back, g, disc);
    }
    else back += float3(1.0, 0.55, 0.32) * exp(-(edge - 1) * 26) * 0.35 * saturate(dot(normalize(d * along - World), Sol) + 0.5) * step(0, along);
    c = back;
    if (down > 0 && down < hit && disc > 0) c = lerp(c, dust * (0.6 + 0.5 * ring), saturate(ring) * 0.92 * disc);
    // A small grey moon goes around it.
    float w = t * 0.021 + 0.5;
    float3 m = normalize(World + (x * cos(w) + z * sin(w) + y * 0.16 * sin(w)) * 27); float l = dot(d, m);
    float2 f = float2(dot(d, normalize(cross(m, y))), dot(d, normalize(cross(cross(m, y), m)))) / 0.028;
    float rr = dot(f, f);
    if (l > 0 && rr < 1) { float3 k = normalize(cross(m, y)) * f.x + normalize(cross(cross(m, y), m)) * f.y - m * sqrt(1 - rr); c = float3(0.60, 0.58, 0.60) * (0.45 + 0.8 * Clouds(k * 3.5 + 5)) * smoothstep(-0.05, 0.4, dot(k, Sol)) + 0.004; }
    return c;
}

float4 Orbit(V v) : SV_Target
{
    Object o = Objects[v.Id];
    float3 edge = Come(o, v.At, v.Pos.xy);
    uint part = v.Matter - OWN;
    float t = Eye.w, x = v.At.x + o.Extra.x;
    float3 d = normalize(v.At - Eye.xyz), n = normalize(v.Normal), c = 0;
    if (part == 0) c = Space(d, t);
    else if (part == 1)
    {
        // Plates of metal with rivets, and lights in the gaps that run to the edge.
        float2 p = float2(x, v.At.z) / 0.61, g = floor(p), f = frac(p) - 0.5;
        float gap = 0.5 - max(abs(f.x), abs(f.y)), k = Any(g.x, g.y);
        Surface s = Plain(v, float3(0.115, 0.125, 0.150) * (0.75 + 0.5 * k), 0.30 + 0.16 * Clouds(float3(p * 3, k)));
        s.Metal = 0.85;
        if (k > 0.72)
        {
            // Some of them are grids.
            float2 q = abs(frac(p * 12) - 0.5); float seen = Seen(v.At, 0.05);
            float hole = smoothstep(0.30, 0.26, max(q.x, q.y)) * step(0.05, gap);
            s.Colour *= 1 - 0.85 * hole * seen; c += float3(0.05, 0.35, 0.60) * hole * 0.16;
        }
        else { float2 q = abs(abs(f) - 0.43); float r = length(q); s.Normal = normalize(n + float3((abs(f) - 0.43) * sign(f), 0).xzy * 30 * smoothstep(0.022, 0.012, r) * Seen(v.At, 0.02)); }
        s.Colour *= smoothstep(0.004, 0.016, gap) * 0.9 + 0.1;
        c += Shade(v.At, s, n, Corner(v), 0, 0);
        float line_ = Stroke(abs(f.x) - 0.5, 0.010) * step(0.5, frac(floor(p.x + 0.5) / 3 + 0.1) * 1.0 > 0.6 ? 1 : 0);
        c += float3(0.15, 1.1, 1.7) * line_ * (0.5 + 2.6 * Pow(frac(-v.At.z * 0.22 - t * 0.35 + floor(p.x + 0.5) * 0.37), 9));
        // A warning at the edge.
        float rim = v.At.z + 2.30;
        if (rim < 0.12) { float b = step(0.5, frac((x + v.At.z) * 7)); c = lerp(c * 0.25, c * 0.4 + float3(0.85, 0.50, 0.04) * (0.20 + 0.25 * Corner(v)), b); }
    }
    else if (part == 2)
    {
        // The frame of the station.
        Surface s = Plain(v, float3(0.62, 0.64, 0.68) * (0.85 + 0.2 * Clouds(v.Own * 9)), 0.36); s.Metal = 0.25; s.Coat = 0.25;
        float2 q = float2(v.Own.y / 0.31, 0); float cut = abs(frac(q.x) - 0.5);
        s.Colour *= 1 - 0.6 * smoothstep(0.485, 0.495, cut) * step(abs(n.y), 0.7);
        c = Shade(v.At, s, n, Corner(v), 0, 0);
    }
    else if (part == 3) c = float3(0.35, 1.9, 2.9) * (0.7 + 0.3 * sin(t * 1.4 + v.At.y * 2));
    else if (part == 4) { float on = step(0.72, frac(t * 0.8 + o.More.z * 0.37)); c = lerp(float3(0.10, 0.01, 0.01), float3(4.5, 0.40, 0.18), on); }
    else if (part == 5)
    {
        float k = Clouds(v.Own * 5), e = 0.02;
        Surface s = Plain(v, float3(0.24, 0.20, 0.17) * (0.5 + k), 0.9);
        float3 q = v.Own * 5; float h = Noise(q * 1.7);
        s.Normal = normalize(n + 1.4 * (float3(Noise(q * 1.7 + float3(0.3, 0, 0)), Noise(q * 1.7 + float3(0, 0.3, 0)), Noise(q * 1.7 + float3(0, 0, 0.3))) - h));
        c = s.Colour * (float3(1.9, 1.6, 1.3) * saturate(dot(s.Normal, Sol)) + float3(0.020, 0.024, 0.045) + float3(0.30, 0.17, 0.10) * saturate(-dot(s.Normal, normalize(-World))) * 0.35);
    }
    else if (part == 6)
    {
        // A small ship, and the fire of its engines.
        float fire = step(0.44, v.Own.x * -1) * step(0.6, -n.x);
        Surface s = Plain(v, lerp(float3(0.62, 0.64, 0.70), o.Tint.rgb, step(0.08, abs(v.Own.z)) * step(abs(v.Own.x + 0.15), 0.12)), 0.4);
        c = s.Colour * (float3(1.7, 1.5, 1.3) * saturate(dot(n, Sol)) + 0.05) + fire * float3(0.6, 2.4, 5.0);
        if (v.Own.y > 0.045 && v.Own.x > 0.02 && abs(v.Own.z) < 0.05) c = float3(0.02, 0.10, 0.16) + 1.2 * Pow(saturate(dot(reflect(d, n), Sol)), 12);
    }
    else if (part == 7)
    {
        // The back of each pod: a lit panel with a grid of cells.
        float2 q = v.Uv; float up = 1 - q.y, side = abs(q.x - 0.5) * 2;
        c = lerp(float3(0.035, 0.150, 0.270), float3(0.130, 0.480, 0.680), smoothstep(0, 1, up)) * (1.02 - 0.35 * side * side) * lerp(0.45, 1, Corner(v));
        c += float3(0.05, 0.20, 0.28) * max(Strokes(v.Own.x / 0.022, 0.03), Strokes(v.Own.y / 0.022, 0.03)) * Seen(v.At, 0.02) * 0.6;
    }
    else if (part == 9)
    {
        // A picture of the planet in light, that stands over a lens.
        float nv = abs(dot(n, -d));
        float2 q = v.Uv * float2(18, 9);
        float net = max(Strokes(q.x + t * 0.35, 0.03), Strokes(q.y, 0.03));
        float land = smoothstep(0.50, 0.54, Clouds(v.Own * 22 + 3));
        float line_ = 0.65 + 0.35 * sin(v.At.y * 900 - t * 9), slip = step(0.985, Hash(float3(floor(t * 9), floor(v.At.y * 90), 1)));
        c = float3(0.12, 1.0, 1.7) * (0.10 + net * 0.75 + land * 0.40 + 1.2 * Pow(1 - nv, 3)) * line_ + slip * float3(0.5, 1.4, 1.6);
        c *= 0.9 + 0.1 * sin(t * 23);
        return float4((c + edge) * 0.75, 0);
    }
    else
    {
        // The light from the lens, and the field at the edge of the deck.
        if (o.Tint.x > 0.7) c = float3(0.10, 0.75, 1.3) * (1 - v.Uv.y) * 0.30 * (0.8 + 0.2 * sin(t * 17));
        else
        {
            float2 q = float2(x, v.At.y) * 5.2; q.x += 0.5 * (floor(q.y / 0.866) % 2); float2 f = float2(frac(q.x) - 0.5, frac(q.y / 0.866) - 0.5);
            float hex = smoothstep(0.40, 0.48, max(abs(f.x), abs(f.x) * 0.5 + abs(f.y) * 0.866));
            float w = Pow(saturate(1 - abs(frac(t * 0.11) * 16 - 4 - x - v.At.y * 0.5)), 2);
            c = float3(0.12, 0.65, 1.2) * (hex * (0.004 + 0.26 * w) + 0.05 * w + 0.10 * exp(-v.At.y * 9));
        }
        return float4(c + edge * 0.3, 0);
    }
    return Behind(o, float4(c + edge, 0));
}
