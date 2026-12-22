// The room with its games, consoles and the television.
//
//   Cast      how far things are from the light, smoothed, for soft shadows
//   Near      depth and direction of every surface at half the size, for the dark in corners and under things
//   Solid     everything, lit by a soft light from above, the room around it, a lamp, and the picture of the game itself
//   Final     puts the picture of the game on the glass at the full size of the screen, and turns light into colours
//
// Where the glass of the picture tube is seen, Solid leaves a mark in alpha. The picture is laid there by Final, pixel by pixel, so that at
// the end of the way to the screen it is exactly the picture that the game draws by itself.

cbuffer Frame : register(b0)
{
    float4x4 View;            // of the camera, without its lens
    float4x4 ViewProj;
    float4x4 LightProj;
    float4 Eye;               // w: seconds
    float4 RayX, RayY, RayZ;  // the way a pixel looks: RayZ + x RayX + y RayY, for x and y from -1 to 1
    float4 Sun, SunColour;    // where the light comes from; w: how much of the room's own light there is
    float4 Lamp, LampColour;
    float4 ScreenAt, ScreenX, ScreenY, ScreenZ; // the middle of the picture, half its width, half its height, and where it looks. ScreenZ.w: how far the glass bulges
    float4 Picture;           // how bright the picture is, its squeeze in width and height, light added to it
    float4 Glass;             // half the size of the glass, in units of half the picture; z: how dark the room is made; w: snow
    float4 Size;              // of the target: width, height, and one divided by them
    float4 Output;            // 1 for PQ, nits of white, exposure, the number of the picture
    float4 Way;               // for steps over the whole picture
};

struct Object { float4 X, Y, Z; float4 Tint; float4 Slots; float4 More; float4 Front; float4 Extra; }; // Slots: cover, spine, how far each has come in. More: led, screen, bulb, -. Front: small cover, how far it has come in, from one strip of light to the next, how much of it
StructuredBuffer<Object> Objects : register(t0);
cbuffer Draw : register(b1) { uint First; uint3 _; };
cbuffer Finishes : register(b2) { float4 Finish[256]; }; // colour and roughness; metal, kind, grain, coat

Texture2D<float4> Shadow : register(t1);
Texture2D<float4> Corners : register(t2);
Texture2D<float4> Game : register(t3);
Texture2DArray<float4> Covers : register(t4);
Texture2DArray<float4> Spines : register(t5);
Texture2D<float4> Writing : register(t6);
Texture2DArray<float4> Fronts : register(t10);
Texture2D<float4> A : register(t7);
Texture2D<float4> B : register(t8);
SamplerState Smooth : register(s0);
SamplerState Fine : register(s1); // anisotropic, repeats nothing
SamplerState Border : register(s2);

struct In { float3 At : POSITION; float3 Normal : NORMAL; float2 Uv : TEXCOORD0; float Matter : TEXCOORD1; uint Id : SV_InstanceID; };
struct V
{
    float4 Pos : SV_Position;
    float3 At : TEXCOORD0; float3 Normal : TEXCOORD1; float2 Uv : TEXCOORD2; float3 Own : TEXCOORD3;
    nointerpolation uint Matter : TEXCOORD4; nointerpolation uint Id : TEXCOORD5;
};
struct W { float4 Pos : SV_Position; float2 Uv : TEXCOORD0; };

uint KindOf(uint m) { return (uint)(Finish[m * 2 + 1].y + 0.5); }

V Place(In i)
{
    V v;
    Object o = Objects[First + i.Id];
    v.Matter = (uint)(i.Matter + 0.5);
    float3 at = i.At;
    if (KindOf(v.Matter) == 7 && o.More.y > 0.5)
    {
        // The glass is flat when nobody is far away any more.
        float2 c = i.Uv;
        at.z += ScreenZ.w * (1 - dot(c * c, 1));
        i.Normal = normalize(float3(2 * ScreenZ.w * c / float2(length(ScreenX.xyz), length(ScreenY.xyz)), 1));
    }
    float4 p = float4(at, 1);
    v.At = float3(dot(o.X, p), dot(o.Y, p), dot(o.Z, p));
    v.Normal = float3(dot(o.X.xyz, i.Normal), dot(o.Y.xyz, i.Normal), dot(o.Z.xyz, i.Normal));
    v.Uv = i.Uv;
    v.Own = i.At;
    v.Id = First + i.Id;
    v.Pos = mul(float4(v.At, 1), ViewProj);
    return v;
}

W Whole(uint id : SV_VertexID)
{
    W v;
    v.Uv = float2((id << 1) & 2, id & 2);
    v.Pos = float4(v.Uv * float2(2, -2) + float2(-1, 1), 0, 1);
    return v;
}

// ---- Shadows ----

V CastPlace(In i) { V v = Place(i); v.Pos = mul(float4(v.At, 1), LightProj); return v; }
static const float2 Exp = float2(22, 6);
float4 Moments(float z) { z = z * 2 - 1; float2 e = float2(exp(Exp.x * z), -exp(-Exp.y * z)); return float4(e.x, e.x * e.x, e.y, e.y * e.y); }
float4 Cast(V v) : SV_Target { return Moments(1 - saturate(v.Pos.z)); } // Depth is 1 next to the light.
float4 CastBlur(W v) : SV_Target
{
    static const float w[5] = { 0.2270270, 0.1945946, 0.1216216, 0.0540540, 0.0162162 };
    float4 sum = A.SampleLevel(Smooth, v.Uv, 0) * w[0];
    [unroll] for (int i = 1; i < 5; i++) sum += (A.SampleLevel(Smooth, v.Uv + Way.xy * i * 1.35, 0) + A.SampleLevel(Smooth, v.Uv - Way.xy * i * 1.35, 0)) * w[i];
    return sum;
}
float Chance(float2 m, float z, float least)
{
    float s = max(m.y - m.x * m.x, least), d = z - m.x;
    float p = s / (s + d * d);
    return z <= m.x ? 1 : saturate((p - 0.22) / 0.78);
}
float Lit(float3 at, float3 n)
{
    float4 p = mul(float4(at + n * 0.004, 1), LightProj);
    float2 uv = p.xy * float2(0.5, -0.5) + 0.5;
    float2 edge = saturate((0.5 - abs(uv - 0.5)) * 24);
    if (min(edge.x, edge.y) <= 0) return 1;
    float z = (1 - saturate(p.z)) * 2 - 1;
    // The farther away what stands in the light is, the softer its shadow.
    float before = log(max(Shadow.SampleLevel(Smooth, uv, 4).x, 1e-12)) / Exp.x;
    float lod = clamp(log2(1 + max(0, z - before) * 130), 0, 6);
    float s = exp2(lod) / 1536 * 0.75;
    float4 m = (Shadow.SampleLevel(Smooth, uv + float2(s, s * 0.5), lod) + Shadow.SampleLevel(Smooth, uv + float2(-s, -s * 0.5), lod) + Shadow.SampleLevel(Smooth, uv + float2(-s * 0.5, s), lod) + Shadow.SampleLevel(Smooth, uv + float2(s * 0.5, -s), lod)) * 0.25;
    float2 e = float2(exp(Exp.x * z), -exp(-Exp.y * z));
    float2 least = 0.00002 * Exp * e; least *= least;
    float lit = min(Chance(m.xy, e.x, least.x), Chance(m.zw, e.y, least.y));
    return lerp(1, lit, min(edge.x, edge.y));
}

// ---- Depth and corners ----

float4 Near(V v) : SV_Target { return float4(normalize(mul(float4(normalize(v.Normal), 0), View).xyz), -mul(float4(v.At, 1), View).z); }

float Ign(float2 p) { return frac(52.9829189 * frac(dot(p, float2(0.06711056, 0.00583715)))); }

float4 Dark(W v) : SV_Target
{
    float4 c = A.Load(int3(v.Pos.xy, 0));
    if (c.w <= 0 || c.w > 40) return float4(1, c.w, 0, 0);
    float2 lens = Way.xy; // the size of the view at a distance of 1
    float2 uv = v.Uv;
    float3 p = float3((uv * float2(2, -2) + float2(-1, 1)) * lens * c.w, -c.w), n = c.xyz;
    float turn = Ign(v.Pos.xy) * 6.2831853, sum = 0;
    static const int Count = 14;
    float reach = 0.16;
    float2 far = reach / (c.w * lens) * 0.5;
    [loop] for (int i = 0; i < Count; i++)
    {
        float a = (i + 0.5) / Count, r = a * a * 0.9 + 0.03;
        float s, k; sincos(turn + i * 2.3999632, s, k);
        float2 at = uv + float2(k, s) * r * far;
        if (any(at < 0) || any(at > 1)) continue;
        float d = A.SampleLevel(Border, at, 0).w;
        if (d <= 0) continue;
        float3 q = float3((at * float2(2, -2) + float2(-1, 1)) * lens * d, -d) - p;
        float dd = dot(q, q);
        sum += max(0, dot(q, n) - 0.0008 - 0.0012 * c.w) / sqrt(dd + 0.00001) * saturate(1.3 - dd / (reach * reach));
    }
    float o = saturate(1 - sum / Count * 1.35);
    return float4(max(o, 0.06), c.w, 0, 0);
}
float4 DarkBlur(W v) : SV_Target
{
    float2 c = B.Load(int3(v.Pos.xy, 0)).xy;
    float sum = c.x, all = 1;
    [unroll] for (int i = -4; i <= 4; i++)
    {
        if (i == 0) continue;
        float2 s = B.SampleLevel(Smooth, v.Uv + Way.xy * i, 0).xy;
        float w = exp(-i * i * 0.09) * saturate(1 - abs(s.y - c.y) * 60 / c.y);
        sum += s.x * w; all += w;
    }
    return float4(sum / all, c.y, 0, 0);
}

// ---- Patterns ----

float Hash(float3 p) { p = frac(p * float3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yzx + 33.33); return frac((p.x + p.y) * p.z); }
float Noise(float3 p)
{
    float3 i = floor(p), f = p - i; f = f * f * (3 - 2 * f);
    return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + 1), f.x), f.y), f.z);
}
float Clouds(float3 p) { return Noise(p) * 0.5 + Noise(p * 2.03 + 7) * 0.25 + Noise(p * 4.1 + 13) * 0.125 + Noise(p * 8.2 + 29) * 0.0625; }

/// A pattern that is finer than a pixel fades to its mean instead of shimmering.
float Seen(float3 at, float size) { float px = length(fwidth(at)); return saturate(1.5 - px / size * 1.5); }

#define LED 20 // Matter.Led
struct Surface { float3 Colour, Normal; float Rough, Metal, Coat; };

void Bumps(inout Surface s, float3 p, float size, float amount)
{
    float seen = Seen(p, size) * amount;
    if (seen <= 0.001) return;
    float3 q = p / size, e = float3(0.35, 0, 0);
    float h = Noise(q);
    float3 g = float3(Noise(q + e.xyy) - h, Noise(q + e.yxy) - h, Noise(q + e.yyx) - h);
    s.Normal = normalize(s.Normal - (g - s.Normal * dot(g, s.Normal)) * seen);
}

float3 Timber(float3 p, float3 dark, float3 light, float along)
{
    // Rings of a tree that was cut along its length.
    float3 q = float3(p.x * (along > 0.5 ? 0.45 : 9), p.y * (along > 0.5 ? 9 : 0.45), p.z * 9);
    float ring = Clouds(q * 0.8) * 4.5 + (along > 0.5 ? q.y : q.x) * 1.0 + q.z * 1.3;
    float r = abs(frac(ring) - 0.5) * 2;
    r = smoothstep(0.05, 0.95, r);
    float pores = Noise(float3(p.x * (along > 0.5 ? 9 : 900), p.y * (along > 0.5 ? 900 : 9), p.z * 900));
    float seen = Seen(p, 0.0016);
    return lerp(dark, light, saturate(0.35 + r * 0.38 + (Clouds(q * 5) - 0.45) * 0.7)) * lerp(0.94, 0.82 + 0.24 * pores, seen);
}

// ---- Light ----

/// What the room itself looks like from its middle, for surfaces of this roughness: light from above, a window, warm walls and a dark floor.
float3 Around(float3 d, float rough)
{
    float soft = rough * rough;
    float up = smoothstep(-0.25 - soft, 0.7 + soft, d.y);
    float3 c = lerp(float3(0.050, 0.036, 0.026), float3(0.20, 0.175, 0.15), up);
    // The window, behind whoever looks and to the left.
    float3 w = normalize(float3(-0.62, 0.42, 0.66)), wx = normalize(cross(float3(0, 1, 0), w)), wy = cross(w, wx);
    float f = dot(d, w);
    if (f > 0)
    {
        float2 q = float2(dot(d, wx), dot(d, wy)) / f;
        float e = 0.012 + soft * 0.9;
        float2 half_ = float2(0.34, 0.46);
        float2 in_ = smoothstep(half_ + e, half_ - e, abs(q));
        float bars = lerp(smoothstep(0.0, 0.03, abs(q.x)) * smoothstep(0.0, 0.03, abs(q.y - 0.08)), 0.93, saturate(rough * 5));
        c += float3(0.95, 1.25, 1.75) * 1.15 * in_.x * in_.y * bars / (1 + soft * 9) * f;
    }
    // A long soft lamp at the ceiling.
    float3 l = normalize(float3(0.25, 0.92, 0.30));
    c += float3(2.4, 1.9, 1.35) * pow(saturate(dot(d, l)), lerp(90, 2.5, saturate(soft * 1.6 + 0.02))) * lerp(1, 0.13, saturate(soft * 1.8));
    return c * Sun.w;
}

float3 Fresnel(float3 f0, float rough, float nv) { return f0 + (max(1 - rough, f0) - f0) * pow(1 - nv, 5); }
float2 Brdf(float rough, float nv)
{
    float4 r = rough * float4(-1, -0.0275, -0.572, 0.022) + float4(1, 0.0425, 1.04, -0.04);
    float a = min(r.x * r.x, exp2(-9.28 * nv)) * r.x + r.y;
    return float2(-1.04, 1.04) * a + r.zw;
}
float3 Shine(float3 n, float3 v, float3 l, float3 f0, float rough)
{
    float3 h = normalize(v + l);
    float nl = saturate(dot(n, l)), nv = saturate(dot(n, v)) + 1e-4, nh = saturate(dot(n, h)), a = rough * rough, a2 = a * a;
    float d = nh * nh * (a2 - 1) + 1;
    float vis = 0.5 / (nl * sqrt(nv * nv * (1 - a2) + a2) + nv * sqrt(nl * nl * (1 - a2) + a2) + 1e-5);
    return (f0 + (1 - f0) * pow(1 - saturate(dot(v, h)), 5)) * (a2 / (3.14159 * d * d + 1e-7) * vis * nl);
}

/// The picture at a place on the glass, as it is with the tube warming up or going out.
float3 Shown(float2 uv, float lod)
{
    float2 q = (uv - 0.5) / max(Picture.yz, 0.002) + 0.5;
    float2 e = 0.004 + 0.002 * exp2(lod);
    float2 in_ = smoothstep(-e, e, q) * smoothstep(-e, e, 1 - q);
    return (Game.SampleLevel(Smooth, q, lod).rgb * Picture.x + Picture.w * float3(0.75, 0.85, 1)) * in_.x * in_.y;
}

/// Light of the picture on a surface, and its reflection there.
void Glow(float3 at, float3 n, float3 v, float3 albedo, float3 f0, float rough, float ao, inout float3 sum)
{
    if (Picture.x + Picture.w <= 0.0005) return;
    float3 z = ScreenZ.xyz;
    float2 half_ = float2(length(ScreenX.xyz), length(ScreenY.xyz));
    if (dot(at - ScreenAt.xyz, z) < -0.004) return;
    float area = half_.x * half_.y; // a quarter of the whole
    float3 e = 0;
    [unroll] for (int i = 0; i < 4; i++)
    {
        float2 c = float2(i & 1 ? 0.5 : -0.5, i & 2 ? 0.5 : -0.5);
        float3 l = ScreenAt.xyz + ScreenX.xyz * c.x + ScreenY.xyz * c.y - at;
        float dd = dot(l, l); l /= sqrt(dd);
        e += Shown(float2(0.5 + c.x * 0.5, 0.5 - c.y * 0.5), 9) * saturate(dot(n, l)) * saturate(dot(-l, z)) * area / (3.14159 * dd + area);
    }
    sum += e * albedo * ao * 2.6;
    float3 r = reflect(-v, n);
    float down = -dot(r, z);
    if (down > 0.001)
    {
        float t = dot(at - ScreenAt.xyz, z) / down;
        float3 hit = at + r * t - ScreenAt.xyz;
        float2 c = float2(dot(hit, ScreenX.xyz), dot(hit, ScreenY.xyz)) / (half_ * half_);
        float spread = max(rough * rough * t * 1.3, 0.0008) / half_.y;
        float2 in_ = smoothstep(1 + spread, 1 - spread, abs(c)) ;
        float3 p = Shown(float2(0.5 + c.x * 0.5, 0.5 - c.y * 0.5), clamp(log2(spread * 700), 0, 9));
        float2 b = Brdf(rough, saturate(dot(n, v)));
        sum += p * in_.x * in_.y / (1 + spread * spread * 1.5) * (f0 * b.x + b.y) * lerp(1, ao, 0.5) * 1.6;
    }
}

/// The strips of light under the boards of the shelves. Each is as long as the shelf, so only the distance from its line counts.
static const float ShelfLow = 0.10, ShelfHigh = 1.36, Board = 0.016, StripZ = -0.553;
void Strips(float3 at, float3 n, float3 v, float3 albedo, float3 f0, float rough, float ao, float pitch, float lit, inout float3 sum)
{
    if (pitch <= 0 || lit <= 0) return;
    float y = ShelfLow + (floor((at.y - ShelfLow) / pitch) + 1) * pitch - Board - 0.004;
    if (y > ShelfHigh || at.y < ShelfLow - Board) return;
    float3 l = float3(0, y - at.y, StripZ - at.z);
    float r = length(l); l /= max(r, 1e-4);
    float down = saturate(l.y * 0.92 + 0.30); // It shines down, and a little into the shelf.
    float3 light = float3(1.0, 0.80, 0.56) * lit * 0.62 * down / (r + 0.13);
    sum += light * albedo * saturate(dot(n, l) * 0.85 + 0.15) * lerp(ao, 1, 0.25);
    sum += light * Shine(n, v, l, f0, max(rough, 0.42)) * 0.25 * ao;
}

float3 Shade(float3 at, Surface s, float3 geo, float ao, float4 shelf)
{
    float3 v = normalize(Eye.xyz - at), n = s.Normal;
    float nv = saturate(dot(n, v));
    float3 f0 = lerp(0.04, s.Colour, s.Metal), albedo = s.Colour * (1 - s.Metal);
    // Where the surface turns quickly, a pixel sees many directions: a highlight there would sparkle.
    float3 dx = ddx(geo), dy = ddy(geo);
    float rough = sqrt(saturate(s.Rough * s.Rough + min(0.35, 0.6 * (dot(dx, dx) + dot(dy, dy)))));
    float lit = Lit(at, geo) * saturate(dot(geo, Sun.xyz) * 6 + 0.1);
    float3 sum = SunColour.rgb * lit * (albedo * saturate(dot(n, Sun.xyz)) + Shine(n, v, Sun.xyz, f0, max(rough, 0.16)) * 0.55);
    float3 r = reflect(-v, n);
    float2 b = Brdf(rough, nv);
    float so = saturate(pow(abs(nv + ao), exp2(-16 * rough - 1)) - 1 + ao);
    sum += Around(n, 1) * 2.3 * albedo * lerp(ao, 1, saturate(albedo * 0.7) * (1 - ao)); // Bright things light their own corners.
    sum += Around(r, rough) * (f0 * b.x + b.y) * so;
    if (s.Coat > 0) sum += Around(r, 0.12) * s.Coat * (0.04 + 0.96 * pow(1 - nv, 5)) * so;
    float3 l = Lamp.xyz - at; float dd = dot(l, l); l /= sqrt(dd);
    float fall = 1 / (dd + 0.02);
    sum += LampColour.rgb * fall * ao * (albedo * saturate(dot(n, l) * 0.8 + 0.2) + Shine(n, v, l, f0, max(rough, 0.35)));
    Strips(at, n, v, albedo, f0, rough, ao, shelf.z, shelf.w, sum);
    Glow(at, n, v, albedo, f0, rough, ao, sum);
    return min(sum, 24);
}

float Rim(float2 uv, float2 size, float width) { float2 d = min(uv, 1 - uv) * size; return min(d.x, d.y) / width; }

/// The cover as far as it is there: first a plain colour, then the small one, then the large one.
float3 CoverOf(Object o, float2 uv, float3 plain)
{
    if (o.Front.x >= 0 && o.Slots.z < 1) plain = lerp(plain, Fronts.Sample(Fine, float3(uv, o.Front.x)).rgb, o.Front.y);
    if (o.Slots.x >= 0) plain = lerp(plain, Covers.Sample(Fine, float3(uv, o.Slots.x)).rgb, o.Slots.z);
    return plain;
}

float4 Solid(V v) : SV_Target
{
    Object o = Objects[v.Id];
    float4 f0 = Finish[v.Matter * 2], f1 = Finish[v.Matter * 2 + 1];
    uint kind = (uint)(f1.y + 0.5);
    Surface s;
    s.Colour = f0.rgb; s.Rough = f0.w; s.Metal = f1.x; s.Coat = f1.w;
    s.Normal = normalize(v.Normal);
    float3 geo = s.Normal;
    float ao = Corners.SampleLevel(Smooth, v.Pos.xy * Size.zw, 0).x;

    if (kind == 1) Bumps(s, v.Own, 0.00045, f1.z * 0.8);
    else if (kind == 2)
    {
        s.Colour = Timber(v.At + float3(0, 0, v.At.y * 0.3), s.Colour * 0.55, s.Colour * 1.25, 1 - o.More.w); // More.w: its grain runs upwards.
        s.Rough += (Clouds(v.At * 22) - 0.45) * 0.12;
    }
    else if (kind == 3) { Bumps(s, v.At, 0.004, 0.35); Bumps(s, v.At, 0.03, 0.10); s.Colour *= 0.94 + 0.12 * Clouds(v.At * 1.7); }
    else if (kind == 4)
    {
        float seen = Seen(v.At, 0.004);
        float t = Noise(v.At * float3(420, 420, 420));
        float border = smoothstep(0.02, 0.0, abs(Rim(v.Uv, float2(2.6, 1.6), 1) - 0.12));
        s.Colour = lerp(s.Colour, float3(0.55, 0.42, 0.25), border * 0.8) * lerp(0.75, 0.45 + 0.7 * t, seen);
        Bumps(s, v.At, 0.003, 0.9);
    }
    else if (kind == 12)
    {
        float row = floor(v.At.z / 0.14), start = Hash(float3(row, 3, 7)) * 1.8;
        float board = floor((v.At.x + start) / 1.8);
        s.Colour = Timber(v.At + float3(board * 3.7, 0, row * 0.31), s.Colour * 0.6, s.Colour * 1.2, 1) * (0.8 + 0.4 * Hash(float3(row, board, 1)));
        float2 g = float2(abs(frac(v.At.z / 0.14) - 0.5) * 0.14, abs(frac((v.At.x + start) / 1.8) - 0.5) * 1.8);
        float gap = max(smoothstep(0.0672, 0.0692, g.x), smoothstep(0.8975, 0.8992, g.y));
        s.Colour *= 1 - 0.75 * gap * Seen(v.At, 0.02);
    }
    else if (kind == 5)
    {
        float3 plain = o.Tint.rgb * (0.75 + 0.35 * v.Uv.y);
        s.Colour = CoverOf(o, v.Uv, plain);
        s.Coat = 0.35;
    }
    else if (kind == 6)
    {
        float3 plain = o.Tint.rgb;
        s.Colour = o.Slots.y >= 0 ? lerp(plain, Spines.Sample(Fine, float3(v.Uv, o.Slots.y)).rgb, o.Slots.w) : plain;
        s.Coat = 0.35;
    }
    else if (kind == 11) { s.Colour = o.Tint.rgb * (0.8 + 0.1 * Noise(v.Own * 300)); s.Coat = 0.25; }
    else if (kind == 10)
    {
        // A sticker with the middle of the cover.
        s.Colour = CoverOf(o, v.Uv, o.Tint.rgb);
        s.Coat = 0.3;
    }
    else if (kind == 9) { float4 w = Writing.Sample(Fine, v.Uv); if (w.a < 0.004) discard; s.Colour = w.rgb / max(w.a, 0.01); return float4(Shade(v.At, s, geo, ao, o.Front), w.a); }
    else if (kind == 8)
    {
        float light = v.Matter == LED ? o.More.x : o.More.z;
        float3 look = normalize(Eye.xyz - v.At);
        if (v.Matter == LED) return float4(s.Colour * (0.04 + light * 5) + Around(reflect(-look, geo), 0.3) * 0.05, 0);
        float up = saturate(v.Uv.y);
        return float4(s.Colour * light * (0.55 + 0.75 * exp(-8 * (up - 0.5) * (up - 0.5))) * (0.75 + 0.25 * abs(dot(look, geo))), 0);
    }
    else if (kind == 7)
    {
        // Dark glass. What it mirrors lies over the picture, which comes later.
        float3 look = normalize(Eye.xyz - v.At);
        float nv = saturate(dot(geo, look));
        float3 base = s.Colour * (0.4 + 0.6 * ao) * (Around(geo, 1) * 1.2 + SunColour.rgb * saturate(dot(geo, Sun.xyz)) * 0.35 * Lit(v.At, geo));
        float3 mirror = Around(reflect(-look, geo), 0.05) * (0.04 + 0.96 * pow(1 - nv, 5)) * lerp(0.55, 1, ao);
        return float4((base + mirror) * (1 - Glass.z), o.More.y > 0.5 ? 1 : 0);
    }
    return float4(Shade(v.At, s, geo, ao, o.Front), 0);
}

// ---- What is seen through ----

struct Mote { float4 At; float4 Colour; }; // where and how large, colour and strength
StructuredBuffer<Mote> Motes : register(t9);
struct M { float4 Pos : SV_Position; float2 C : TEXCOORD0; nointerpolation float4 Colour : TEXCOORD1; };
M MotePlace(uint id : SV_VertexID)
{
    Mote m = Motes[id / 6];
    static const float2 c[6] = { float2(-1, -1), float2(1, -1), float2(1, 1), float2(-1, -1), float2(1, 1), float2(-1, 1) };
    M v;
    v.C = c[id % 6];
    v.Pos = mul(float4(m.At.xyz + normalize(RayX.xyz) * v.C.x * m.At.w + normalize(RayY.xyz) * v.C.y * m.At.w, 1), ViewProj);
    v.Colour = m.Colour;
    return v;
}
float4 MoteLight(M v) : SV_Target { float d = dot(v.C, v.C); float a = saturate(1 - d); return float4(v.Colour.rgb * a * a * v.Colour.a, 0); }

// ---- Over the whole picture ----

float3 Tone(float3 x)
{
    x *= Output.z;
    // Soft in the lights, a little firm in the darks.
    x = max(0, x);
    return saturate((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14));
}

/// Where a pixel of the screen looks on the glass: x and y from -1 to 1 over the picture.
float2 OnGlass(float2 pixel)
{
    float2 c = pixel * Size.zw * float2(2, -2) + float2(-1, 1);
    float3 d = RayZ.xyz + RayX.xyz * c.x + RayY.xyz * c.y, o = Eye.xyz - ScreenAt.xyz;
    float2 half2 = float2(dot(ScreenX.xyz, ScreenX.xyz), dot(ScreenY.xyz, ScreenY.xyz));
    float2 p = float2(dot(o, ScreenX.xyz), dot(o, ScreenY.xyz)) / half2, q = float2(dot(d, ScreenX.xyz), dot(d, ScreenY.xyz)) / half2;
    float oz = dot(o, ScreenZ.xyz), dz = dot(d, ScreenZ.xyz);
    if (dz > -1e-5) return 9;
    float t = -oz / dz;
    [unroll] for (int i = 0; i < 4; i++)
    {
        float2 at = p + q * t;
        float f = oz + dz * t - ScreenZ.w * (1 - dot(at, at));
        t -= f / (dz + 2 * ScreenZ.w * dot(at, q));
    }
    return p + q * t;
}

float3 OnTube(float2 pixel)
{
    float2 c = OnGlass(pixel), uv = float2(0.5 + c.x * 0.5, 0.5 - c.y * 0.5);
    float2 q = (uv - 0.5) / max(Picture.yz, 0.002) + 0.5;
    float2 dx = ddx(q), dy = ddy(q);
    float2 e = max(abs(dx) + abs(dy), 1e-6) * 0.5;
    float2 in_ = saturate((q + e) / (2 * e)) * saturate((1 - q + e) / (2 * e));
    // The stripes and lines of a tube make waves when they are drawn a little smaller. So they melt together until every point has its own pixel.
    float2 size; Game.GetDimensions(size.x, size.y);
    float2 fx = dx * size, fy = dy * size;
    float foot = sqrt(max(dot(fx, fx), dot(fy, fy)));
    float melt = smoothstep(1.002, 1.22, foot);
    float2 wide = melt * float2(max(1.5, foot * 0.6), foot * 0.55) / size;
    float3 sum = 0;
    float all = 0;
    [branch] if (melt <= 0) { sum = Game.SampleGrad(Fine, saturate(q), dx, dy).rgb; all = 1; }
    else [loop] for (int j = -1; j <= 1; j++)
        [loop] for (int i = -4; i <= 4; i++)
        {
            float2 at = float2(i * 0.6, j);
            float weight = exp(-0.5 * dot(at, at));
            sum += Game.SampleGrad(Fine, saturate(q + at * wide), dx, dy).rgb * weight;
            all += weight;
        }
    float3 p = sum / all * Picture.x + Picture.w * float3(0.75, 0.85, 1);
    if (Glass.w > 0)
    {
        float2 cell = floor(uv * float2(320, 240));
        float n = Hash(float3(cell, floor(Eye.w * 60) % 977));
        p += Glass.w * (0.25 + 0.75 * n * n) * float3(0.8, 0.9, 1.1) * lerp(1, 0.6 + 0.4 * sin(uv.y * 9 + Eye.w * 5), 0.5);
    }
    return p * in_.x * in_.y;
}

float4 Down(W v) : SV_Target
{
    float2 e = Way.xy;
    float4 c = 0;
    [unroll] for (int i = 0; i < 4; i++) c += A.SampleLevel(Smooth, v.Uv + e * float2(i & 1 ? 1 : -1, i & 2 ? 1 : -1), 0);
    c *= 0.25;
    if (Way.z > 0.5)
    {
        // The first step: the picture on the glass shines too.
        float2 g = OnGlass(v.Pos.xy * Way.w);
        c.rgb = max(0, c.rgb * Output.z - 0.9);
        if (all(abs(g) < 1.1)) c.rgb += c.a * Shown(float2(0.5 + g.x * 0.5, 0.5 - g.y * 0.5), 4) * 0.55;
        c.rgb = min(c.rgb, 6);
    }
    return c;
}
float4 Up(W v) : SV_Target
{
    float2 e = Way.xy;
    float3 c = 0;
    [unroll] for (int y = -1; y <= 1; y++) [unroll] for (int x = -1; x <= 1; x++) c += A.SampleLevel(Smooth, v.Uv + e * float2(x, y), 0).rgb * (2 - abs(x)) * (2 - abs(y));
    return float4(c / 16, 1);
}

static const float PqM1 = 0.1593017578125, PqM2 = 78.84375, PqC1 = 0.8359375, PqC2 = 18.8515625, PqC3 = 18.6875;
float3 ToPq(float3 nits) { float3 y = pow(saturate(nits / 10000), PqM1); return pow((PqC1 + PqC2 * y) / (1 + PqC3 * y), PqM2); }
static const float3x3 To2020 = { 0.6274, 0.3293, 0.0433, 0.0691, 0.9195, 0.0114, 0.0164, 0.0880, 0.8956 };
float3 Out(float3 light) { return Output.x > 0.5 ? ToPq(mul(To2020, max(light, 0)) * Output.y) : pow(saturate(light), 1 / 2.2); }

float4 Final(W v) : SV_Target
{
    float4 c = A.SampleLevel(Smooth, v.Uv, 0);
    float2 g = v.Uv * 2 - 1;
    float3 room = Tone(c.rgb) * (1 - 0.30 * dot(g, g) * 0.5) * (1 - Glass.z);
    float3 light = room + B.SampleLevel(Smooth, v.Uv, 0).rgb * 0.16 * (1 - Glass.z);
    if (Picture.x + Picture.w + Glass.w > 0) light += OnTube(v.Pos.xy) * max(c.a, Glass.z); // The frame around the glass gives way at the very end.
    float n = Hash(float3(v.Pos.xy, Output.w % 64)) - Hash(float3(v.Pos.xy + 71.7, Output.w % 64 + 3));
    return float4(Out(light) + n / (Output.x > 0.5 ? 1023 : 255), 1);
}

// ---- Words and signs over it ----

cbuffer Panel : register(b3) { float4 Where; float4 Look; }; // from -1 to 1: middle and half size; x: how much is seen, y: 1 for a dark veil from below
W PanelPlace(uint id : SV_VertexID)
{
    static const float2 c[6] = { float2(-1, -1), float2(1, 1), float2(1, -1), float2(-1, -1), float2(-1, 1), float2(1, 1) };
    W v;
    float2 q = c[id];
    v.Uv = q * float2(0.5, -0.5) + 0.5;
    v.Pos = float4(Where.xy + q * Where.zw, 0, 1);
    return v;
}
float4 PanelShow(W v) : SV_Target
{
    if (Look.y > 0.5) { float a = smoothstep(0, 1, v.Uv.y) * Look.x; return float4(Out(float3(0.0025, 0.003, 0.004)) * a, a); }
    float4 c = A.SampleLevel(Smooth, v.Uv, 0); // premultiplied
    if (Output.x > 0.5) { float3 s = c.rgb / max(c.a, 1e-4); c.rgb = Out(pow(saturate(s), 2.2)) * c.a; }
    return c * Look.x;
}
