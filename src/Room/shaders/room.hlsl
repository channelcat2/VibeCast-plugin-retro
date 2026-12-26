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
    float4 Glass;             // x: how much darker everything is but what is held in the hand; y: how far the signal is from being caught; z: how dark the room is made; w: snow
    float4 Size;              // of the target: width, height, and one divided by them
    float4 Output;            // 1 for PQ, nits of white, exposure, the number of the picture
    float4 Way;               // for steps over the whole picture
};

struct Object { float4 X, Y, Z; float4 Tint; float4 Slots; float4 More; float4 Front; float4 Extra; float4 Held; float4 Leaf; }; // Slots: cover, spine, how far each has come in. More: led, screen, bulb, -. Front: small cover, how far it has come in, from one strip of light to the next, how much of it
StructuredBuffer<Object> Objects : register(t0);
cbuffer Draw : register(b1) { uint First; uint3 _; };
cbuffer Finishes : register(b2) { float4 Finish[512]; }; // colour and roughness; metal, kind, grain, coat

cbuffer Rooms : register(b4)
{
    float4 VolMin, VolInv;             // the grid of light that was worked out beforehand; w: 1 when it is there
    float4 BoxMin, BoxMax, BoxAt;      // the walls, and from where the room was looked at for its reflections. BoxAt.w: 1 when that is there. BoxMax.w: from the last one to the next
    float4 WinAt, WinX, WinY, WinZ;    // the window the sun comes through. w: how much of the sun has to; slats; how soft
    float4 Cone;                       // how wide the light leaves the shade upwards and downwards, and how much goes through the cloth
    float4 WallA, WallA2, WallB, WallB2; // colours. w: kind, height of the lower part
    float4 FloorA, FloorA2, FloorB, FloorB2;
    float4 RugA, RugA2, RugB, RugB2;
    float4 Track;                      // the lamps along the ceiling
    float4 Mix;                        // from the one room to the other; y, z: how much the stars shine; w: ceiling
    float4 Wave, WaveColour;           // one look of the room comes in the place of another, inside of a ball of light: its middle and how large it is, or -1
    float4 Moving, MovingColour;       // one light that goes around. w: 1 when there is one
    float4 Strip;                      // the light under the boards
    float4 Air, Fog, Shelf;                   // what falls over the sun: which, how much; z: how thick the air is. How the shelf is bent, and before which x
};
Texture3D<float4> GridR : register(t11);
Texture3D<float4> GridG : register(t12);
Texture3D<float4> GridB : register(t13);
TextureCube<float4> MirrorA : register(t14);
TextureCube<float4> MirrorB : register(t15);

Texture2D<float4> Shadow : register(t1);
Texture2D<float4> Corners : register(t2);
Texture2D<float4> Game : register(t3);
Texture2DArray<float4> Covers : register(t4);
Texture2DArray<float4> Spines : register(t5);
Texture2D<float4> Writing : register(t6);
Texture2DArray<float4> Fronts : register(t10);
Texture2DArray<float4> Sides : register(t17); // of the box in the hand: front, back, both narrow sides, its top above its bottom, and the label of its cartridge or the print of its disc
Texture2DArray<float4> Pages : register(t18); // of its manual
Texture2DArray<float4> Leaves : register(t19); // all pages of it in small
Texture2D<float4> A : register(t7);
Texture2D<float4> B : register(t8);
SamplerState Smooth : register(s0);
SamplerState Fine : register(s1); // anisotropic, repeats nothing
SamplerState Border : register(s2);
SamplerState Repeat : register(s3);
Texture3D<float> Grains : register(t16); // chance, 64 places each way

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
    else if (KindOf(v.Matter) == 16)
    {
        // A leaf, bent evenly from the back of the manual to its edge.
        float a = o.Leaf.z, k = abs(o.Leaf.w) < 0.001 ? 0.001 : o.Leaf.w, e = a + k * i.At.x;
        at = float3((sin(e) - sin(a)) / k, i.At.y, (cos(a) - cos(e)) / k);
        i.Normal = float3(-sin(e), 0, cos(e)) * i.Normal.z;
    }
    else if (KindOf(v.Matter) >= 17 && o.Leaf.w > 0.5)
    {
        // It moves by itself: how far, how fast, when.
        float t = Eye.w * o.Leaf.y + o.Leaf.z, much = o.Leaf.x;
        if (o.Leaf.w < 1.5) { float h = i.At.y; at.x += much * h * h * (sin(t + h * 2.1) + 0.4 * sin(t * 2.3 + h * 5)); at.z += much * h * h * 0.6 * sin(t * 0.8 + h * 1.7 + 1); }
        else if (o.Leaf.w < 2.5) { float x = 0.5 - i.At.x; at.z += much * x * x * sin(t - i.At.x * 5); }
        else if (o.Leaf.w < 3.5) { float beat = sin(t), low = saturate(-i.At.y * 4); at.xz *= 1 + much * beat * (0.4 + low) + 0.10 * much * low * sin(t * 0.7 + i.At.y * 30); at.y += i.At.y * much * 0.4 * -beat; at.x += low * much * 0.10 * sin(t * 0.8 + i.At.y * 14); }
        else if (o.Leaf.w > 4.5) { float a = abs(i.At.x), beat = sin(t - a * 1.3); at.y += much * pow(a, 1.25) * (beat + 0.25); at.x *= 1 - 0.18 * much * a * abs(beat); }
        else { float h = -i.At.y; at.z += much * h * (sin(t + h * 3 + i.At.x * 2) + 0.35 * sin(t * 1.9 + h * 7)); at.x += much * 0.3 * h * sin(t * 0.7 + 2); }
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
float Ign(float2 p) { return frac(52.9829189 * frac(dot(p, float2(0.06711056, 0.00583715)))); }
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
    float w = 11.0 / 1536;
    float near = Shadow.SampleLevel(Smooth, uv, 3).x * 2 + Shadow.SampleLevel(Smooth, uv + float2(w, w * 0.4), 3).x + Shadow.SampleLevel(Smooth, uv + float2(-w, -w * 0.4), 3).x + Shadow.SampleLevel(Smooth, uv + float2(-w * 0.4, w), 3).x + Shadow.SampleLevel(Smooth, uv + float2(w * 0.4, -w), 3).x;
    float before = log(max(near / 6, 1e-12)) / Exp.x;
    float lod = clamp(log2(1 + max(0, z - before) * 90), 0, 3.6);
    float s = exp2(lod) / 1536 * 0.75;
    float4 m = (Shadow.SampleLevel(Smooth, uv + float2(s, s * 0.5), lod) + Shadow.SampleLevel(Smooth, uv + float2(-s, -s * 0.5), lod) + Shadow.SampleLevel(Smooth, uv + float2(-s * 0.5, s), lod) + Shadow.SampleLevel(Smooth, uv + float2(s * 0.5, -s), lod)) * 0.25;
    float2 e = float2(exp(Exp.x * z), -exp(-Exp.y * z));
    float2 least = 0.00002 * Exp * e; least *= least;
    float lit = min(Chance(m.xy, e.x, least.x), Chance(m.zw, e.y, least.y));
    return lerp(1, lit, min(edge.x, edge.y));
}

// ---- Depth and corners ----

/// How far the wave has gone over a place. Everything that is far away is not much farther than the walls.
float Reached(float3 at) { float d = length(at - Wave.xyz); d += 0.10 * sin(at.y * 9 + d * 4) + 0.06 * sin(at.x * 13 - at.y * 7); return Wave.w - d / (1 + max(d, 0) / 9); }
/// While one room is changed for another: what is not there yet, or not any more, is left out. The answer is the light at the edge of the wave.
float3 Come(Object o, float3 at, float2 pixel)
{
    float3 c = 0;
    [branch] if (o.Extra.y >= 1.5 || Wave.w >= 0)
    {
        float past = Reached(at);
        if (o.Extra.y >= 1.5 && (o.Extra.y < 3 ? past < 0 : past >= 0)) discard;
        c = WaveColour.rgb * (2.4 * exp(-abs(past) * 26) + 0.30 * exp(-abs(past) * 5)) * (past > 0 ? 1 : 0.6);
    }
    else if (o.Extra.y < 0.999 && Ign(pixel) >= o.Extra.y) discard;
    return c;
}

float4 Near(V v) : SV_Target { if (Objects[v.Id].Extra.y >= 1.5) Come(Objects[v.Id], v.At, 0); return float4(normalize(mul(float4(normalize(v.Normal), 0), View).xyz), -mul(float4(v.At, 1), View).z); }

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
    return Grains.SampleLevel(Repeat, (i + f + 0.5) / 64, 0);
}
float Clouds(float3 p) { return Noise(p) * 0.5 + Noise(p * 2.03 + 7) * 0.25 + Noise(p * 4.1 + 13) * 0.125 + Noise(p * 8.2 + 29) * 0.0625; }

/// A pattern that is finer than a pixel fades to its mean instead of shimmering.
float Seen(float3 at, float size) { float px = length(fwidth(at)); return saturate(1.5 - px / size * 1.5); }

#define LED 20 // Matter.Led
#define BACK 9 // Matter.BoxBack
#define SIDE 8 // Matter.BoxSide
#define EDGE 103 // Matter.BoxEdge
#define FRONTPAGE 104 // Matter.PageFront
#define LED2 102 // Matter.LedGreen
#define CARTSILVER 146 // Matter.CartSilver
#define CARTWHITE 147 // Matter.CartWhite
struct Surface { float3 Colour, Normal; float Rough, Metal, Coat; };
// The clear layer on top of a thing: how rough it is, how it is bent, and how near to the eyes it is held. What it mirrors is kept apart, for
// that is as bright as it is, however bright the print below is allowed to be.
static float CoatRough = 0.12, CoatHeld = 0;
static float3 CoatWay = 0, Gloss = 0;

void Bumps(inout Surface s, float3 p, float size, float amount)
{
    float seen = Seen(p, size) * amount;
    if (seen <= 0.001) return;
    float3 q = p / size, e = float3(0.35, 0, 0);
    float h = Noise(q);
    float3 g = float3(Noise(q + e.xyy) - h, Noise(q + e.yxy) - h, Noise(q + e.yyx) - h);
    s.Normal = normalize(s.Normal - (g - s.Normal * dot(g, s.Normal)) * seen);
}

/// Wood that was cut along its length: rings that run together to long bows, fine fibres and pores.
float3 Timber(float3 p, float3 dark, float3 light, float along)
{
    float3 q = along > 0.5 ? p.yxz : p.xyz; // across, along, deep
    float bend = Clouds(float3(q.x * 2.3, q.y * 0.55, q.z * 2.3)) - 0.47;
    float wave = Clouds(float3(q.x * 9, q.y * 1.3, q.z * 9 + 5)) - 0.47;
    float ring = (q.x + bend * 0.20 + wave * 0.014) * 78 + q.z * 47;
    float f = frac(ring), year = Hash(float3(floor(ring), 1, 5));
    // Each year grows light first and ends in a dark line.
    float late = smoothstep(0.25, 0.93, f) * smoothstep(1.0, 0.95, f);
    float seen = Seen(p, 0.007), fine = Seen(p, 0.0012);
    float fibre = Noise(float3(q.x * 1150, q.y * 14, q.z * 1150)), streak = Noise(float3(q.x * 210, q.y * 3.1, q.z * 210));
    float t = 0.62 - late * (0.16 + 0.26 * year) * seen + (streak - 0.5) * 0.34 * Seen(p, 0.004) + (fibre - 0.5) * 0.22 * fine + wave * 0.35;
    float pore = smoothstep(0.80, 0.93, Noise(float3(q.x * 760, q.y * 34, q.z * 760))) * fine * (0.35 + 0.65 * late);
    return lerp(dark, light, saturate(t)) * (1 - 0.45 * pore);
}

// ---- Light ----

/// What the room itself looks like from its middle, for surfaces of this roughness: light from above, a window, warm walls and a dark floor.
float3 AroundPlain(float3 d, float rough)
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

/// The light that comes to a place from all sides, on a surface that looks this way: the sun and the lamps after they went around the room.
float3 Bounced(float3 at, float3 n)
{
    float3 c = 0;
    [branch] if (VolInv.w < 0.5) c = AroundPlain(n, 1) * 2.3;
    else
    {
        float3 uv = (at + n * 0.09 - VolMin.xyz) * VolInv.xyz;
        float4 q = float4(n, 1);
        c = max(0, float3(dot(GridR.SampleLevel(Smooth, uv, 0), q), dot(GridG.SampleLevel(Smooth, uv, 0), q), dot(GridB.SampleLevel(Smooth, uv, 0), q)));
    }
    return c;
}

/// What is mirrored at a place: the room as it was looked at from its middle, put right for where the place is.
float3 Around(float3 at, float3 d, float rough)
{
    float3 m = 0;
    [branch] if (BoxAt.w < 0.5) m = AroundPlain(d, rough);
    else
    {
        float3 e = float3(abs(d.x) < 1e-5 ? 1e-5 : d.x, abs(d.y) < 1e-5 ? 1e-5 : d.y, abs(d.z) < 1e-5 ? 1e-5 : d.z);
        float3 far = max((BoxMax.xyz - at) / e, (BoxMin.xyz - at) / e);
        float t = max(0.05, min(far.x, min(far.y, far.z)));
        float3 c = lerp(at + d * t - BoxAt.xyz, d, rough * rough * 0.6);
        float lod = max(sqrt(saturate(rough)) * 1.15 * 7 - 1.0, 0);
        m = MirrorB.SampleLevel(Smooth, c, lod).rgb;
        if (BoxMax.w < 1) m = lerp(MirrorA.SampleLevel(Smooth, c, lod).rgb, m, BoxMax.w);
    }
    return m;
}

/// How much of the sun comes through the window to this place, with the stripes of its blinds.
float Window(float3 at)
{
    if (WinAt.w <= 0) return 1;
    float3 l = WinAt.xyz - at;
    float t = dot(l, WinZ.xyz) / dot(Sun.xyz, WinZ.xyz);
    if (t <= 0) return 1 - WinAt.w;
    float3 q = Sun.xyz * t - l;
    float2 half_ = float2(length(WinX.xyz), length(WinY.xyz)), c = float2(dot(q, WinX.xyz) / half_.x, dot(q, WinY.xyz) / half_.y);
    float soft = 0.004 + t * WinY.w;
    float2 in_ = smoothstep(half_ + soft, half_ - soft, abs(c));
    // The bars between the panes.
    float2 bar = float2(half_.x > 0.9 ? abs(abs(c.x) - half_.x * 0.0) : abs(c.x), abs(c.y));
    in_.x *= smoothstep(0.022 - soft, 0.022 + soft, bar.x);
    if (WinX.w <= 0) in_.y *= smoothstep(0.018 - soft, 0.018 + soft, bar.y);
    else
    {
        float s = abs(frac(c.y / WinX.w) - 0.5) * WinX.w, open = WinX.w * 0.26;
        in_.y *= lerp(smoothstep(open + soft, open - soft, s), 0.52, saturate(soft / WinX.w * 1.6 - 0.35));
    }
    return lerp(1, in_.x * in_.y, WinAt.w);
}

/// What water does to the light that falls through it: bright lines that run into each other.
float Waves(float2 p, float t)
{
    float2 q = p + 0.22 * float2(Noise(float3(p * 2.1, t * 0.35)), Noise(float3(p * 2.1 + 31, t * 0.35)));
    float a = 1 - abs(Noise(float3(q * 4.3, t * 0.55)) - Noise(float3(q * 4.3 + 17, t * 0.5 + 9))) * 3.4;
    float b = 1 - abs(Noise(float3(q * 7.7 + 5, t * 0.7)) - Noise(float3(q * 7.7 + 41, t * 0.6 + 3))) * 3.4;
    return pow(saturate(a), 5) * 1.5 + pow(saturate(b), 5) * 0.7;
}
/// The spots of a ball of mirrors that turns under the ceiling.
static const float3 BallAt = float3(0.62, 2.02, -1.15);
float Spots(float3 at, float t)
{
    float3 d = normalize(at - BallAt);
    float2 q = float2(atan2(d.x, d.z) + t * 0.16, d.y) * float2(3.4, 5.2);
    q.x += 0.5 * (floor(q.y) % 2);
    float2 f = frac(q) - 0.5;
    f.x *= sqrt(max(1 - d.y * d.y, 0.05));
    return smoothstep(0.15, 0.09, length(f)) * (0.45 + 0.55 * Hash(float3(floor(q), 3)));
}
float Gobo(float3 at)
{
    float much = 0;
    [branch] if (Air.x < 1.5) much = 0.35 + 1.25 * Waves(at.xz - Sun.xz / max(Sun.y, 0.2) * at.y, Eye.w);
    else much = Spots(at, Eye.w) * 3;
    return lerp(1, much, Air.y);
}

/// The lamp's cloth shade lets the light out above and below, and a little through it.
float Shaded(float3 l)
{
    float side = length(l.xz), up = -l.y; // l goes to the lamp
    float wide = up > 0 ? Cone.x : Cone.y;
    float edge = side / max(abs(up), 1e-3) / wide;
    return lerp(Cone.z, 1, smoothstep(1.12, 0.82, edge));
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
/// How deep in the shelf this is, as if it was straight, and which way its front looks there.
float Depth(float3 at, out float3 out_)
{
    out_ = float3(0, 0, 1);
    if (abs(Shelf.x) < 1e-4) return at.z;
    float r = 1 / Shelf.x, s = sign(r);
    float2 d = float2(Shelf.y, -0.555 + r) - at.xz;
    float far = max(length(d), 1e-4);
    out_ = float3(s * d.x / far, 0, s * d.y / far);
    return -0.555 + r - s * far;
}
void Strips(float3 at, float3 n, float3 v, float3 albedo, float3 f0, float rough, float ao, float pitch, float lit, inout float3 sum)
{
    if (pitch <= 0 || lit <= 0) return;
    float y = ShelfLow + (floor((at.y + 0.004 - ShelfLow) / pitch) + 1) * pitch - Board - 0.004; // The top of a board belongs to what is above it.
    if (y > ShelfHigh || at.y < ShelfLow - Board) return;
    float3 front;
    float deep = Depth(at, front);
    float3 l = float3(0, y - at.y, 0) + front * (StripZ - deep);
    float r = length(l); l /= max(r, 1e-4);
    float down = saturate(l.y * 0.92 + 0.30); // It shines down, and a little into the shelf.
    float3 light = Strip.rgb * lit * 0.62 * down / (r + 0.13);
    sum += light * albedo * saturate(dot(n, l) * 0.85 + 0.15) * lerp(ao, 1, 0.25);
    sum += light * Shine(n, v, l, f0, max(rough, 0.42)) * 0.25 * ao;
}

/// The light on a clear layer, which goes to Gloss. The answer is how much of the light does not get through it.
float Coated(float3 at, float coat, float3 geo, float3 v, float ao, float lit, float seen, float3 l, float fall)
{
    float3 dx = ddx(geo), dy = ddy(geo);
    float3 cn = normalize(geo + CoatWay), cr = reflect(-v, cn);
    float cv = saturate(dot(cn, v)), much = coat * (0.04 + 0.96 * pow(1 - cv, 5)), wide = sqrt(saturate(CoatRough * CoatRough + min(0.35, 0.6 * (dot(dx, dx) + dot(dy, dy)))));
    Gloss = Around(at, cr, wide) * seen * much;
    Gloss += coat * (SunColour.rgb * lit * Shine(cn, v, Sun.xyz, 0.04, max(wide, 0.10)) * 0.55);
    [branch] if (CoatHeld > 0)
    {
        Gloss += coat * LampColour.rgb * fall * ao * Shine(cn, v, l, 0.04, max(wide, 0.16)) * 0.8;
        // Two soft windows behind whoever holds it: they run over the box while it is turned.
        float3 q = at - Eye.xyz, back = -normalize(RayZ.xyz), x = normalize(RayX.xyz), y = normalize(RayY.xyz);
        float3 d = float3(dot(cr, x), dot(cr, y), dot(cr, back)), p = float3(dot(q, x), dot(q, y), dot(q, back));
        if (d.z > 0.02)
        {
            float2 hit = p.xy + d.xy * (0.25 - p.z) / d.z;
            float soft = 0.05 + wide * 0.9;
            float2 a = smoothstep(soft, -soft, abs(hit - float2(-0.44, 0.50)) - float2(0.34, 0.22)), b = smoothstep(soft, -soft, abs(hit - float2(0.85, 0.05)) - float2(0.09, 0.60)), c = smoothstep(soft * 2, -soft * 2, abs(hit - float2(0.25, -0.75)) - float2(0.60, 0.22));
            Gloss += CoatHeld * much / Output.z * (float3(9.0, 8.7, 8.2) * a.x * a.y + float3(3.4, 3.8, 4.4) * b.x * b.y + float3(3.6, 3.3, 3.0) * c.x * c.y);
        }
    }
    Gloss = min(Gloss, 24);
    return much;
}

float3 Shade(float3 at, Surface s, float3 geo, float ao, float4 shelf, float picked)
{
    float3 v = normalize(Eye.xyz - at), n = s.Normal;
    float nv = saturate(dot(n, v));
    float3 f0 = lerp(0.04, s.Colour, s.Metal), albedo = s.Colour * (1 - s.Metal);
    // Where the surface turns quickly, a pixel sees many directions: a highlight there would sparkle.
    float3 dx = ddx(geo), dy = ddy(geo);
    float rough = sqrt(saturate(s.Rough * s.Rough + min(0.35, 0.6 * (dot(dx, dx) + dot(dy, dy)))));
    float lit = Lit(at, geo) * saturate(dot(geo, Sun.xyz) * 6 + 0.1) * Window(at);
    [branch] if (Air.x > 0.5) lit *= Gobo(at);
    float3 sum = SunColour.rgb * lit * (albedo * saturate(dot(n, Sun.xyz)) + Shine(n, v, Sun.xyz, f0, max(rough, 0.16)) * 0.55);
    float3 r = reflect(-v, n);
    float2 b = Brdf(rough, nv);
    float so = saturate(pow(abs(nv + ao), exp2(-16 * rough - 1)) - 1 + ao);
    float3 bounced = Bounced(at, n);
    sum += bounced * albedo * lerp(ao, 1, saturate(albedo * 0.7) * (1 - ao)); // Bright things light their own corners.
    // A mirror image from the middle of the room is too bright for dark corners: there the light that really gets to them says how much.
    float3 lum = float3(0.3, 0.6, 0.1);
    float dim = BoxAt.w > 0.5 ? lerp(1, saturate(0.15 + dot(bounced, lum) * 7), saturate(rough * 1.6)) : 1;
    sum += Around(at, r, rough) * dim * (f0 * b.x + b.y) * so;
    float3 l = Lamp.xyz - at; float dd = dot(l, l); l /= sqrt(dd);
    float fall = Shaded(l * sqrt(dd)) / (dd + 0.02);
    Gloss = 0;
    if (s.Coat > 0) sum *= 1 - Coated(at, s.Coat, geo, v, ao, lit, dim * so, l, fall);
    sum += LampColour.rgb * fall * ao * (albedo * saturate(dot(n, l) * 0.8 + 0.2) + Shine(n, v, l, f0, max(rough, 0.35)));
    // The lamps along the ceiling, and what the boards and the table keep of their light.
    float3 t = float3(0, 2.36 - at.y, 0.95 - at.z); float td = length(t); t /= td;
    float over = 1;
    if (shelf.z > 0 && shelf.w > 0)
    {
        float up = ShelfLow + (floor((at.y + 0.004 - ShelfLow) / shelf.z) + 1) * shelf.z - Board - at.y;
        float3 front;
        over = smoothstep(-0.03, 0.03, Depth(at, front) + t.z / t.y * up - (StripZ + 0.012));
    }
    else if (at.y < 0.50 && at.x > -1.10 && at.x < 0.80) over = smoothstep(-0.04, 0.04, at.z + t.z / max(t.y, 0.05) * (0.52 - at.y) - 0.13) * 0.85 + 0.15;
    sum += Track.rgb * over * ao / (0.35 + td) * (albedo * saturate(dot(n, t) * 0.9 + 0.1 + abs(n.x) * 0.32) + Shine(n, v, t, f0, max(rough, 0.30)) * 0.6);

    [branch] if (MovingColour.w > 0.5)
    {
        float3 m = Moving.xyz - at; float md = dot(m, m); m /= sqrt(md);
        sum += MovingColour.rgb / (md + 0.05) * ao * (albedo * saturate(dot(n, m) * 0.8 + 0.2) + Shine(n, v, m, f0, max(rough, 0.25)));
    }
    Strips(at, n, v, albedo, f0, rough, ao, shelf.z, shelf.w, sum);
    Glow(at, n, v, albedo, f0, rough, ao, sum);
    // Whoever holds a box turns it to the light: as much is added as it takes to see its cover as it was printed, in the darkest room too.
    float has = dot(sum, lum) / max(dot(s.Colour, lum), 0.02);
    sum += picked * albedo * max(0, 1.18 / Output.z - has) * (0.55 + 0.45 * nv) * lerp(ao, 1, 0.5) * float3(1.03, 1.0, 0.95);
    // More than 1 is a button that is about to be pressed. A black one has to be seen as well.
    sum += saturate(picked - 1) * (albedo * 0.9 + 0.07) / Output.z * (0.6 + 0.4 * nv) * float3(1.0, 0.86, 0.60);
    if (CoatHeld <= 0) sum += Gloss;
    return min(sum, 24);
}

// ---- The walls and floors of each time ----

float Tri(float2 p, float r) { p.y += r * 0.3; return max(abs(p.x) * 0.866 + p.y * 0.5, -p.y) - r * 0.5; }
float Soft(float d) { float w = max(fwidth(d), 1e-5); return saturate(0.5 - d / w); }

/// The wall at u (along) and v (height). Paint, panels with wallpaper over them, a border with shapes, stars that shine at night, or stripes.
void Wall(float3 at, float2 p, float4 a, float4 b, float shine, inout Surface s, inout float3 glow)
{
    int kind = (int)(a.w + 0.5);
    s.Colour = a.rgb;
    float cloud = Clouds(at * 1.7);
    [branch] if (kind == 1)
    {
        if (p.y < b.w)
        {
            // Panels of wood, each with its own grain.
            float wide = 0.122, n = floor(p.x / wide), f = (frac(p.x / wide) - 0.5) * wide;
            s.Colour = Timber(float3(p.x + n * 3.1, p.y, n * 0.77), b.rgb * 0.50, b.rgb * 1.25, 0) * (0.86 + 0.28 * Hash(float3(n, 2, 3)));
            float groove = smoothstep(0.0565, 0.0595, abs(f));
            s.Colour *= 1 - 0.82 * groove * Seen(at, 0.012);
            s.Normal = normalize(s.Normal + cross(float3(0, 1, 0), s.Normal) * -sign(f) * groove * 0.5);
            s.Rough = 0.42 + (cloud - 0.45) * 0.15; s.Coat = 0.10;
        }
        else
        {
            // Rings within rings, as they were printed then.
            float2 q = p / 0.165; q.x += 0.5 * (floor(q.y) % 2);
            float d = length(frac(q) - 0.5);
            float w = max(length(fwidth(q)), 1e-4), seen = saturate(1.4 - w * 3);
            float ring = smoothstep(0.40 + w, 0.40 - w, d) * smoothstep(0.29 - w, 0.29 + w, d), dot_ = smoothstep(0.15 + w, 0.15 - w, d);
            s.Colour = lerp(s.Colour, s.Colour * float3(1.35, 1.18, 0.80), ring * seen);
            s.Colour = lerp(s.Colour, s.Colour * float3(0.72, 0.42, 0.24), dot_ * 0.9 * seen);
            s.Colour *= 0.95 + 0.10 * Noise(float3(p * 700, 1)) * Seen(at, 0.003);
            s.Rough = 0.78;
        }
    }
    else
    {
        // Paint from a roller.
        Bumps(s, at, 0.0042, 0.22); Bumps(s, at, 0.021, 0.07);
        s.Colour *= 0.95 + 0.10 * cloud;
        s.Rough = 0.62;
        [branch] if (kind == 2)
        {
            float y = p.y - b.w; // a paper border with bright shapes
            if (abs(y) < 0.095)
            {
                float cell = 0.19, n = floor(p.x / cell);
                float2 q = float2((frac(p.x / cell) - 0.5) * cell, y);
                float k = Hash(float3(n, 7, 1));
                q = q + float2(0, (Hash(float3(n, 3, 1)) - 0.5) * 0.05);
                s.Colour = float3(0.86, 0.84, 0.78);
                float dots = length((frac(p / 0.023) - 0.5) * 0.023) - 0.0026;
                s.Colour = lerp(s.Colour, float3(0.05, 0.05, 0.08), Soft(dots) * Seen(at, 0.01) * step(0.5, Hash(float3(floor(p.x / (cell * 2)), 9, 2))));
                float d = k < 0.34 ? Tri(q, 0.056) : k < 0.67 ? abs(length(q) - 0.036) - 0.011 : max(abs(q.y - 0.020 * sin(q.x * 95)) - 0.0085, abs(q.x) - 0.070);
                s.Colour = lerp(s.Colour, k < 0.2 ? float3(0.90, 0.09, 0.30) : k < 0.45 ? float3(0.02, 0.42, 0.50) : k < 0.75 ? float3(0.96, 0.55, 0.03) : float3(0.30, 0.10, 0.52), Soft(d));
                s.Colour = lerp(s.Colour, float3(0.90, 0.09, 0.30), Soft(0.086 - abs(y)));
                s.Rough = 0.5;
            }
        }
        else if (kind == 3)
        {
            // Plastic stars that shine in the dark.
            float2 q = p / 0.34, n = floor(q);
            float2 r = float2(Hash(float3(n, 1)), Hash(float3(n, 2)));
            if ((n.y + 0.2) * 0.34 > b.w && r.x + r.y > 0.62)
            {
                q = (frac(q) - 0.25 - r * 0.5) * 0.34;
                float a_ = atan2(q.y, q.x) + r.x * 6, size = 0.012 + 0.016 * Hash(float3(n, 4));
                float d = length(q) - size * (0.74 + 0.26 * cos(a_ * 5));
                float in_ = Soft(d);
                s.Colour = lerp(s.Colour, float3(0.62, 0.72, 0.42), in_);
                glow += float3(0.34, 0.75, 0.30) * in_ * shine * 0.42;
            }
        }
        else if (kind == 4)
        {
            // Two stripes at the height of the eyes, the thin one below.
            float d = min(abs(p.y - b.w) - 0.070, abs(p.y - b.w + 0.115) - 0.014);
            s.Colour = lerp(s.Colour, b.rgb * (0.95 + 0.10 * cloud), Soft(d));
        }
    }
}

void Ground(float3 at, float slide, float4 a, float4 b, inout Surface s)
{
    int kind = (int)(a.w + 0.5);
    float3 p = at + float3(slide, 0, 0);
    [branch] if (kind == 1 || kind == 2)
    {
        // A carpet: long threads that lie in all directions, or short loops with specks of other colours.
        float size = kind == 1 ? 0.0105 : 0.0042;
        float2 lie = float2(Noise(p * 7) - 0.5, Noise(p * 7 + 31) - 0.5);
        float3 q = float3(p.xz + lie * (kind == 1 ? 0.05 : 0.006), 0) / size;
        float h = Noise(q) * 0.6 + Noise(q * 2.3 + 4) * 0.4, seen = Seen(p, size * 1.5);
        float worn = Clouds(p * 2.2);
        s.Colour = a.rgb * (0.80 + 0.45 * worn);
        if (kind == 2) { float k = Hash(float3(floor(q.xy * 0.45), 3)); s.Colour = lerp(s.Colour, b.rgb, step(0.86, k) * lerp(0.14, 1, seen) * 0.8); }
        else s.Colour = lerp(s.Colour, b.rgb, saturate((Noise(p * 45) - 0.45) * 1.6) * 0.6);
        s.Colour *= lerp(0.78, 0.35 + 0.90 * h, seen);
        s.Rough = 0.95;
        Bumps(s, p + float3(lie.x, 0, lie.y) * 0.05, size, 0.9);
        Bumps(s, p, 0.05, 0.25);
    }
    else
    {
        float wide = kind == 3 ? 0.19 : 0.095, far = 1.5;
        float row = floor(p.z / wide), start = Hash(float3(row, 3, 7)) * far, board = floor((p.x + start) / far);
        s.Colour = Timber(p + float3(board * 3.7, 0, row * 0.31), a.rgb * 0.50, a.rgb * 1.2, 1) * (0.80 + 0.40 * Hash(float3(row, board, 1)));
        float2 g = float2(0.5 - abs(frac(p.z / wide) - 0.5), 0.5 - abs(frac((p.x + start) / far) - 0.5)) * float2(wide, far);
        float gap = max(smoothstep(0.0022, 0.0008, g.x), smoothstep(0.0020, 0.0008, g.y));
        s.Colour *= 1 - 0.8 * gap * Seen(p, 0.02);
        s.Rough = 0.34 + 0.14 * Clouds(p * 5) + (kind == 3 ? 0.05 : 0);
        s.Coat = 0.15;
    }
}

void Cloth(float2 uv, float2 size, float3 at, float4 a, float4 b, inout Surface s)
{
    int kind = (int)(a.w + 0.5);
    float2 p = (uv - 0.5) * size;
    float d;
    if (kind == 1) { float r = length(p / float2(1, 0.75)); d = abs(frac(r / 0.19) - 0.5) - 0.24; }          // rings
    else if (kind == 2) d = abs(frac((p.y + 0.07 * abs(frac(p.x / 0.28) - 0.5) * 4) / 0.21) - 0.5) - 0.17;      // zigzag
    else if (kind == 3) { float2 c = floor(p / 0.17); d = frac((c.x + c.y) * 0.5) - 0.25; }                       // squares
    else d = 0.085 - min(size.x * 0.5 - abs(p.x), size.y * 0.5 - abs(p.y)); d = kind == 0 ? abs(d) - 0.018 : d;  // a line around it
    s.Colour = lerp(a.rgb, b.rgb, kind == 3 ? step(0, d) : Soft(d));
    float seen = Seen(at, 0.006), knot = Noise(float3(at.xz * 260, 0));
    s.Colour *= lerp(0.78, 0.45 + 0.70 * knot, seen);
    s.Rough = 0.95;
    Bumps(s, at, 0.0045, 0.8);
}

float Rim(float2 uv, float2 size, float width) { float2 d = min(uv, 1 - uv) * size; return min(d.x, d.y) / width; }

/// The cover as far as it is there: first a plain colour, then the small one, then the large one.
float3 CoverOf(Object o, float2 uv, float3 plain)
{
    if (o.Front.x >= 0 && o.Slots.z < 1) plain = lerp(plain, Fronts.Sample(Fine, float3(uv, o.Front.x)).rgb, o.Front.y);
    if (o.Slots.x >= 0) plain = lerp(plain, Covers.Sample(Fine, float3(uv, o.Slots.x)).rgb, o.Slots.z);
    return plain;
}

/// The label of a cartridge or the print of a disc. A new one is laid over the one before it from side to side, and light runs along with it.
float3 LabelOf(Object o, float2 uv, float3 plain)
{
    if (o.Front.x < 0) return plain;
    float3 now = Fronts.Sample(Fine, float3(uv, o.Front.x)).rgb;
    if (o.Front.y >= 1) return now;
    float3 was = o.Extra.w >= 0 ? Fronts.Sample(Fine, float3(uv, o.Extra.w)).rgb : plain;
    float past = lerp(-0.2, 1.3, o.Front.y) - (uv.x * 0.8 + uv.y * 0.2);
    return lerp(was, now, smoothstep(-0.10, 0.10, past)) + 0.45 * exp(-past * past * 160);
}

/// What lies over the print of a box: film, laminated card or hard plastic. None of them is quite flat.
void Film(Object o, float3 own, bool card, inout Surface s)
{
    float far = length(fwidth(own));
    [branch] if (o.Held.w <= 0) { s.Coat = card ? 0.75 : s.Coat; CoatRough = card ? 0.17 : o.Leaf.x > 2.5 ? 0.045 : 0.08; return; } // On the shelf nobody sees more of it.
    float3 g = float3(Noise(own * 55 + 3), Noise(own * 48 + 17), Noise(own * 60 + 31)) - 0.5;
    if (card)
    {
        // Boards bow a little, and the lacquer on them has the skin of an orange.
        s.Coat = 0.75; CoatRough = 0.17;
        float seen = saturate(1.5 - far / 0.0011 * 1.5);
        CoatWay = g * 0.030 + (float3(Noise(own * 900), Noise(own * 900 + 40), Noise(own * 900 + 80)) - 0.5) * 0.010 * seen;
    }
    else if (o.Leaf.x > 2.5) { CoatRough = 0.045; CoatWay = g * 0.006; }
    else
    {
        // Thin film, welded at its edges: it hangs in long shallow waves, and hands have left fine marks on it.
        float3 w = float3(Noise(own * float3(150, 38, 90) + 5), Noise(own * float3(60, 130, 90) + 25), 0.5) - 0.5;
        CoatRough = 0.06 + 0.07 * saturate(Noise(own * 70 + 9) * 1.6 - 0.7);
        CoatWay = g * 0.060 + w * 0.060;
    }
    CoatHeld = o.Held.w > 0 && o.Held.w < 2.5 ? 1 - o.Front.w : 0;
}

/// Where cardboard is folded, its print is rubbed off first, and most at the corners.
void Worn(Object o, float3 own, float3 geo, inout Surface s)
{
    float3 d = o.Leaf.yzw * 0.5 - abs(own);
    // The two nearest edges of this side: the third is the side itself.
    float a = min(max(d.x, d.y), min(max(d.y, d.z), max(d.x, d.z))), b = max(d.x, max(d.y, d.z));
    float corner = exp(-(b - a) * 140) ;
    float n = Noise(own * 260 + o.Tint.xyz * 90) * 0.6 + Noise(own * 1100 + o.Tint.yzx * 50) * 0.4;
    [branch] if (a > 0.0014) return;
    float px = length(fwidth(own));
    float worn = smoothstep(0.0006 + 0.0007 * corner, 0.0001, a) * smoothstep(0.70 - 0.34 * corner, 0.92 - 0.34 * corner, n) * saturate(1.6 - px / 0.0011);
    s.Colour = lerp(s.Colour, float3(0.70, 0.68, 0.63), worn * 0.6);
    s.Coat *= 1 - worn; s.Rough = lerp(s.Rough, 0.8, worn);
}

/// The room steps back behind what is held in front of the eyes. That has -1 where the glass has 1, so that no game is seen on it.
float4 Behind(Object o, float4 c) { return o.Held.w > 0 ? float4(c.rgb, -1) : float4(c.rgb * (1 - Glass.x), c.a); }

/// The same for what is laid over something: there alpha says how much of it is seen.
float4 Over(Object o, float4 c) { return o.Held.w > 0 ? c : float4(c.rgb * (1 - Glass.x), c.a); }

/// What the air does to what is farther away.
float3 Aired(float3 at, float3 c) { return Air.z > 0 ? lerp(Fog.rgb, c, exp(-length(at - Eye.xyz) * Air.z)) : c; }

/// The colour of the plastic of a cartridge: that of the game, or what its material says.
float3 Dyed(Object o, float3 c)
{
    float dye = abs(o.Tint.w);
    if (dye < 0.5) return c;
    uint d = (uint)(dye - 0.5);
    float3 s = float3(d >> 16 & 255, d >> 8 & 255, d & 255) / 255;
    return s <= 0.04045 ? s / 12.92 : pow((s + 0.055) / 1.055, 2.4);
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
    CoatRough = 0.12; CoatHeld = 0; CoatWay = 0; Gloss = 0;
    float ao = Corners.SampleLevel(Smooth, v.Pos.xy * Size.zw, 0).x;

    float3 glow = 0;
    float there = o.Extra.y;
    if (kind == 9 && there < 1) o.Extra.y = 1; // Writing comes in by itself.
    glow = Come(o, v.At, v.Pos.xy);
    o.Extra.y = there;

    if (kind == 1)
    {
        Bumps(s, v.Own, 0.00045, f1.z * 0.8);
        // The bare plastic of a case in the hand has a dull shine, broken by its grain.
        if (o.Held.w > 0 && o.Held.w < 2.5) { s.Coat = max(s.Coat, 0.8); CoatRough = 0.32; CoatHeld = 1 - o.Front.w; CoatWay = (s.Normal - geo) * 0.22; }
        // That of a cartridge is a little duller still.
        else if (o.Held.w > 3.5 && s.Metal < 0.5) { s.Coat = max(s.Coat, 0.6); CoatRough = 0.36; CoatHeld = 1 - o.Front.w; CoatWay = (s.Normal - geo) * 0.30; }
    }
    else if (kind == 2)
    {
        s.Colour = Timber(v.At + float3(o.Extra.x, 0, v.At.y * 0.3), s.Colour * 0.50, s.Colour * 1.30, abs(geo.x) > 0.7 ? 0 : 1 - o.More.w); // More.w: its grain runs upwards.
        s.Rough += (Clouds(v.At * 22) - 0.45) * 0.12;
    }
    else if (kind == 14)
    {
        float2 p = float2(abs(geo.x) > 0.5 ? v.At.z : v.At.x + o.Extra.x, v.At.y);
        Surface t = s;
        if (Mix.x < 1) Wall(v.At, p, WallA, WallA2, Mix.y, s, glow);
        if (Mix.x > 0) { float3 g = 0; Wall(v.At, p, WallB, WallB2, Mix.z, t, g); if (Mix.x >= 1) { s = t; glow += g; } else { s.Colour = lerp(s.Colour, t.Colour, Mix.x); s.Normal = normalize(lerp(s.Normal, t.Normal, Mix.x)); s.Rough = lerp(s.Rough, t.Rough, Mix.x); glow = lerp(glow, g, Mix.x); } }
    }
    else if (kind == 12)
    {
        Surface t = s;
        if (Mix.x < 1) Ground(v.At, o.Extra.x, FloorA, FloorA2, s);
        if (Mix.x > 0) { Ground(v.At, o.Extra.x, FloorB, FloorB2, t); if (Mix.x >= 1) s = t; else { s.Colour = lerp(s.Colour, t.Colour, Mix.x); s.Normal = normalize(lerp(s.Normal, t.Normal, Mix.x)); s.Rough = lerp(s.Rough, t.Rough, Mix.x); } }
    }
    else if (kind == 4)
    {
        Surface t = s;
        if (Mix.x < 1) Cloth(v.Uv, float2(2.3, 1.5), v.At, RugA, RugA2, s);
        if (Mix.x > 0) { Cloth(v.Uv, float2(2.3, 1.5), v.At, RugB, RugB2, t); s.Colour = lerp(s.Colour, t.Colour, Mix.x); if (Mix.x >= 1) s = t; }
    }
    else if (kind == 3) { Bumps(s, v.At, 0.004, 0.30); s.Colour *= 0.94 + 0.12 * Clouds(v.At * 1.7); }
    else if (kind == 15)
    {
        // Woven cloth, for curtains, bags and loudspeakers.
        float2 q = v.Own.xy * 900 + v.Own.z * 700;
        float seen = Seen(v.Own, 0.004);
        s.Colour *= lerp(0.86, 0.62 + 0.5 * Noise(float3(q, 1)), seen) * (0.88 + 0.24 * Clouds(v.Own * 9));
        s.Rough = 0.92; Bumps(s, v.Own, 0.0016, 0.6); Bumps(s, v.Own, 0.05, 0.25);
    }
    else if (kind == 13)
    {
        // It shines by itself. The lamp with the wax: lumps that rise and sink.
        float3 c = s.Colour * f1.z;
        if (f1.x > 0.5)
        {
            float3 q = v.Own * float3(26, 13, 26); q.y -= Eye.w * 0.16;
            float n = Noise(q) * 0.75 + Noise(q * 1.9 + 9) * 0.25;
            float wax = smoothstep(0.50, 0.56, n + 0.20 * smoothstep(0.35, 0.0, v.Uv.y) + 0.10 * smoothstep(0.8, 1.0, v.Uv.y));
            float nv = saturate(dot(geo, normalize(Eye.xyz - v.At)));
            c = lerp(float3(0.42, 0.05, 0.55), float3(2.6, 0.42, 0.20), wax) * (0.45 + 0.75 * nv) * (1.35 - 0.7 * v.Uv.y) * f1.z;
        }
        float3 look = normalize(Eye.xyz - v.At);
        return Behind(o, float4(c + Around(v.At, reflect(-look, geo), 0.15) * 0.05, 0));
    }
    else if (kind == 5)
    {
        float3 plain = o.Tint.rgb * (0.75 + 0.35 * v.Uv.y);
        s.Colour = CoverOf(o, v.Uv, plain);
        if (o.Held.x > 0) s.Colour = lerp(s.Colour, Sides.Sample(Fine, float3(v.Uv, 0)).rgb, o.Held.x);
        s.Coat = 1;
        [branch] if (o.Leaf.x > 3.5) s.Coat = 0; // A booklet of its own behind the lid.
        else Film(o, v.Own, o.Leaf.x < 1.5, s);
        if (o.Leaf.x < 1.5) Worn(o, v.Own, geo, s);
    }
    else if (kind == 6)
    {
        float3 plain = o.Tint.rgb;
        s.Colour = o.Slots.y >= 0 ? lerp(plain, Spines.Sample(Fine, float3(v.Uv, o.Slots.y)).rgb, o.Slots.w) : plain;
        if (o.Held.z > 0) s.Colour = lerp(s.Colour, Sides.Sample(Fine, float3(lerp(0.002, 0.498, v.Uv.x), v.Uv.y, 2)).rgb, o.Held.z);
        s.Coat = 1;
        Film(o, v.Own, o.Leaf.x < 1.5, s);
        if (o.Leaf.x < 1.5) Worn(o, v.Own, geo, s);
    }
    else if (kind == 11)
    {
        s.Colour = o.Tint.rgb * (0.8 + 0.1 * Noise(v.Own * 300)); s.Coat = 1;
        bool two = o.Leaf.x < 1.5 || o.Leaf.x > 2.5;
        if (v.Matter == EDGE && two && o.Slots.y >= 0) s.Colour = lerp(s.Colour, Spines.Sample(Fine, float3(v.Uv, o.Slots.y)).rgb, o.Slots.w);
        // Its top and its bottom go on with the colours that the cover has at that edge, until they are painted.
        float low = v.Own.y > 0 ? 0 : 1;
        if (v.Matter == SIDE && o.Front.x >= 0) s.Colour = lerp(s.Colour, Fronts.SampleLevel(Smooth, float3(v.Uv.x, lerp(0.03, 0.97, low), o.Front.x), 4.5).rgb * 0.9, o.Front.y);
        // The third picture has both narrow sides next to each other, and the fourth the top above the bottom.
        float2 in_ = v.Matter == BACK ? float2(1, o.Held.y) : v.Matter == EDGE && two ? float2(2, o.Held.z) : v.Matter == SIDE && o.Held.w > 0 && o.Held.w < 1.5 ? float2(3, saturate(frac(o.Held.w) * 2.05)) : 0;
        if (in_.y > 0) s.Colour = lerp(s.Colour, Sides.Sample(Fine, float3(v.Matter == SIDE ? float2(v.Uv.x, lerp(0.002, 0.498, v.Uv.y) + low * 0.5) : v.Matter == EDGE ? float2(lerp(0.502, 0.998, v.Uv.x), v.Uv.y) : v.Uv, in_.x)).rgb, in_.y);
        Film(o, v.Own, o.Leaf.x < 1.5, s);
        if (o.Leaf.x < 1.5) Worn(o, v.Own, geo, s);
    }
    else if (kind == 19 || kind == 21)
    {
        // The bar beside the hinge of a jewel case has fine ribs across it.
        if (kind == 19) { float w = v.Own.y / 0.0016, seen = Seen(float3(v.Own.y, 0, 0), 0.0016); s.Normal = normalize(s.Normal + float3(0, sin(w * 6.2832) * 0.55 * seen, 0)); s.Colour *= 1 + 0.5 * seen * cos(w * 6.2832); }
        Film(o, v.Own, false, s);
        s.Coat = f1.w;
        if (kind == 19 && o.Leaf.x > 3.5) s.Coat = 0.1;
    }
    else if (kind == 20)
    {
        // Clear plastic: what it mirrors, a breath of its own colour, and edges in which light is caught.
        Film(o, v.Own, false, s);
        s.Coat = 0.7; CoatRough = 0.045;
        float3 look = normalize(Eye.xyz - v.At);
        float nv = saturate(dot(geo, look));
        // Only that, for there is the whole print below it to be lit as well.
        ao = lerp(1, ao, 0.4);
        float3 l = Lamp.xyz - v.At; float dd = dot(l, l); l /= sqrt(dd);
        float3 bounced = Bounced(v.At, geo), body = s.Colour * bounced * ao;
        Coated(v.At, s.Coat, geo, look, ao, Lit(v.At, geo) * saturate(dot(geo, Sun.xyz) * 6 + 0.1) * Window(v.At), ao * (BoxAt.w > 0.5 ? saturate(0.9 + dot(bounced, 1)) : 1), l, Shaded(l * sqrt(dd)) / (dd + 0.02));
        float a = lerp(0.42, 0.035, smoothstep(0.55, 0.98, abs(o.Leaf.x > 3.5 ? dot(geo, normalize(float3(o.X.z, o.Y.z, o.Z.z))) : 1)));
        a = saturate(a + 0.5 * pow(1 - nv, 5));
        return Over(o, float4((min(body, 1.1 / Output.z) * a + Gloss) / a, a));
    }
    else if (kind == 26)
    {
        // The clear, tinted plastic of a cartridge: the board behind it is seen through its colour, less so where one looks along it.
        s.Colour = Dyed(o, s.Colour);
        s.Coat = 0.7; CoatRough = 0.07; CoatHeld = 1;
        float3 look = normalize(Eye.xyz - v.At);
        float nv = saturate(dot(geo, look)), flat_ = abs(dot(geo, normalize(float3(o.X.z, o.Y.z, o.Z.z))));
        ao = lerp(1, ao, 0.4);
        float3 body = Shade(v.At, s, geo, ao, o.Front, o.Extra.z);
        float a = saturate(lerp(0.88, 0.58, smoothstep(0.50, 0.97, flat_)) + 0.45 * pow(1 - nv, 3));
        return Over(o, float4(min(body, 1.1 / Output.z) + Gloss / max(a, 0.3), a * min(o.Extra.y, 1)));
    }
    else if (kind == 25)
    {
        // The plastic of a cartridge, as its mold left it: a fine grain and a coarser one, and not quite the same colour everywhere.
        bool silver = v.Matter == CARTSILVER;
        bool white = v.Matter == CARTWHITE;
        if (!silver && !white) s.Colour = Dyed(o, s.Colour);
        // Gold and silver plastic has flecks of metal in it, which are only seen from near by.
        if (silver || o.Tint.w < -0.5 && !white)
        {
            // Two sizes of grains, each with its own place, brightness and share of the light.
            float grains = 0;
            for (int g = 0; g < 2; g++)
            {
                float size = g ? 0.00034 : 0.00020;
                float3 q = v.Own / size + g * 17.3, cell = floor(q);
                float3 off = float3(Hash(cell), Hash(cell + 31.7), Hash(cell + 57.1)) * 0.5 + 0.25;
                float bright = smoothstep(0.45, 1, Hash(cell + 91.3));
                grains += bright * bright * smoothstep(0.42, 0.12, length(frac(q) - off)) * Seen(v.Own, size * 1.6);
            }
            s.Metal = 0.25; s.Rough = 0.42;
            s.Colour = s.Colour * (1 + 0.9 * grains) + 0.10 * grains;
        }
        float fine = Noise(v.Own * 160);
        s.Colour *= 0.965 + 0.07 * fine;
        Bumps(s, v.Own, 0.00026, f1.z * 0.55);
        Bumps(s, v.Own + 7.3, 0.00085, f1.z * 0.14);
        // How much of the light a hollow keeps away is written in its corners.
        if (v.Uv.y < -0.5) { float open_ = saturate(2 + v.Uv.y); ao *= open_; s.Colour *= lerp(1, open_, 0.65); s.Coat *= open_; }
        s.Rough = saturate(s.Rough + (fine - 0.5) * 0.10);
        if (o.Held.w > 3.5) { s.Coat = max(s.Coat, 0.6); CoatRough = lerp(0.20, 0.38, saturate(f1.z)); CoatHeld = 1 - o.Front.w; CoatWay = (s.Normal - geo) * 0.30; }
    }
    else if (kind == 24)
    {
        // A board: copper below green lacquer, in lines that run down to the contacts and turn aside here and there.
        float2 p = v.Own.xy / 0.00127;
        float row = floor(p.y / 7), aside = (Hash(float3(floor(p.x / 4), row, 5)) - 0.5) * 6 * smoothstep(0.35, 0.65, frac(p.y / 7));
        float at = abs(frac(p.x + aside) - 0.5), px = fwidth(p.x) + 0.02;
        float copper = smoothstep(0.17 + px, 0.17 - px, at) * step(0.25, Hash(float3(floor(p.x + aside), row, 2))) * saturate(1.4 - px * 1.6);
        float2 c = frac(p / 5) - 0.5;
        float via = smoothstep(0.065, 0.045, length(c)) * step(0.80, Hash(float3(floor(p / 5), 9)));
        s.Colour *= 1 + 0.45 * copper;
        s.Colour = lerp(s.Colour, float3(0.62, 0.60, 0.55), via * saturate(1.4 - px * 1.6));
        if (o.Held.w > 3.5) { s.Coat = 0.5; CoatRough = 0.16; CoatHeld = 1 - o.Front.w; }
    }
    else if (kind == 16)
    {
        // Paper, with a page printed on it as far as that is there. Where the leaves meet it gets darker.
        bool front = v.Matter == FRONTPAGE;
        float place = front ? o.Leaf.x : o.Leaf.y, in_ = front ? o.Held.x : o.Held.y;
        // The large picture lies over the small one, and that over the picture of the game while it is a manual that nobody has seen.
        float little = front ? o.Slots.x : o.Slots.y, there = front ? o.Slots.z : o.Slots.w;
        if (front && o.Front.x >= 0 && o.More.z > 0 && max(there, in_) < 1)
        {
            float2 c = v.Uv - 0.5;
            float shape = o.More.z / (o.More.x > 0 ? o.More.x : 1); // The middle of it, as large as it fits.
            c *= shape < 1 ? float2(shape, 1) : float2(1, 1 / shape);
            s.Colour = lerp(s.Colour, Fronts.Sample(Fine, float3(c + 0.5, o.Front.x)).rgb, o.Front.y);
            if (o.Extra.x > 0) s.Colour = lerp(s.Colour, Sides.Sample(Fine, float3(c + 0.5, 0)).rgb, o.Extra.x);
        }
        if (little >= 0 && in_ < 1) s.Colour = lerp(s.Colour, Leaves.Sample(Fine, float3(v.Uv, little)).rgb, there);
        if (place >= 0) s.Colour = lerp(s.Colour, Pages.Sample(Fine, float3(v.Uv, place)).rgb, in_);
        s.Colour *= 1 - 0.38 * o.Held.z * exp(-(front ? v.Uv.x : 1 - v.Uv.x) * 22);
        s.Coat = 0.06;
        ao = lerp(1, ao, 0.35);
    }
    else if (kind == 10)
    {
        // The sticker of a cartridge, or the print of a disc.
        s.Colour = LabelOf(o, v.Uv, o.Tint.rgb);
        s.Coat = 0.3;
        [branch] if (o.Held.w > 3.5)
        {
            // Before the eyes: the sharp one, on glossy paper that does not lie quite flat, or in the lacquer of a disc.
            if (o.Held.x > 0) s.Colour = lerp(s.Colour, Sides.Sample(Fine, float3(v.Uv, 4)).rgb, o.Held.x);
            bool disc = o.Held.y > 0.5;
            s.Coat = 0.8; CoatRough = disc ? 0.06 : 0.13; CoatHeld = 1 - o.Front.w;
            CoatWay = (float3(Noise(v.Own * 90 + 3), Noise(v.Own * 80 + 17), 0.5) - 0.5) * (disc ? 0.004 : 0.022);
        }
    }
    else if (kind == 23)
    {
        // The side of a disc that is read. Its fine grooves break the light into colours, which run around it as it is turned.
        float2 out_ = v.Uv - 0.5; float r = length(out_) * 2;
        float3 q = v.At - Eye.xyz, look = -normalize(q), x = normalize(cross(geo, abs(geo.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0))), y = cross(x, geo);
        // Its own directions, whatever way it is held: how the place on it changes along the picture.
        float3 dx = ddx(v.At), dy = ddy(v.At); float2 ux = ddx(v.Uv), uy = ddy(v.Uv);
        float det = ux.x * uy.y - ux.y * uy.x;
        float3 u = (dx * uy.y - dy * ux.y) / (abs(det) < 1e-12 ? 1e-12 : det), w = (dy * ux.x - dx * uy.x) / (abs(det) < 1e-12 ? 1e-12 : det);
        float3 radial = normalize(u * out_.x + w * out_.y + 1e-7);
        float3 lamp = normalize(Lamp.xyz - v.At), sky = normalize(float3(-0.35, 0.75, 0.55));
        float3 bow = 0;
        [unroll] for (int i = 0; i < 2; i++)
        {
            float3 l = i == 0 ? sky : lamp;
            float along = abs(dot(l + look, radial)), across = dot(l + look, cross(geo, radial));
            float k = along * 1.9 + r * 0.25;
            float3 c = saturate(1.35 - abs(frac(k + float3(0, 0.33, 0.67)) * 2 - 1) * 2.1);
            bow += c * c * exp(-across * across * 14) * saturate(along * 6) * (i == 0 ? 1.0 : 0.7);
        }
        // Dark rings: where the data ends, and the clear one in the middle.
        float band = 1 - 0.16 * smoothstep(0.012, 0.0, abs(r - 0.42)) - 0.10 * smoothstep(0.010, 0.0, abs(r - 0.93));
        s.Colour *= band;
        s.Coat = 0.8; CoatRough = 0.05; CoatHeld = o.Held.w > 3.5 ? 1 - o.Front.w : 0;
        glow += bow * lerp(0.35, 1, saturate(dot(s.Colour, 1))) * 0.30 / Output.z * (o.Held.w > 0 ? 1 : 1 - Glass.x);
    }
    else if (kind == 22)
    {
        // The same as a sign of plastic with lamps behind it.
        float3 sign = LabelOf(o, v.Uv, o.Tint.rgb), look = normalize(Eye.xyz - v.At);
        float lamps = 0.80 + 0.30 * exp(-pow((v.Uv.y - 0.5) * 3.2, 2)) - 0.10 * abs(v.Uv.x - 0.5);
        s.Colour = sign * 0.5;
        return Behind(o, float4(Shade(v.At, s, geo, ao, o.Front, o.Extra.z) + sign * lamps * o.More.x * 1.7 + Around(v.At, reflect(-look, geo), 0.12) * 0.03, 0));
    }
    else if (kind == 9) { float4 w = Writing.Sample(Fine, v.Uv); if (w.a < 0.004) discard; s.Colour = w.rgb / max(w.a, 0.01); return Over(o, float4(Shade(v.At, s, geo, ao, o.Front, o.Extra.z), w.a * min(o.Extra.y, 1))); }
    else if (kind == 8)
    {
        float light = (v.Matter == LED || v.Matter == LED2) ? o.More.x : o.More.z;
        float3 look = normalize(Eye.xyz - v.At);
        if (v.Matter == LED || v.Matter == LED2) return Behind(o, float4(s.Colour * (0.04 + light * 5) + Around(v.At, reflect(-look, geo), 0.3) * 0.05, 0));
        float up = saturate(v.Uv.y);
        return Behind(o, float4(s.Colour * light * (0.55 + 0.75 * exp(-8 * (up - 0.5) * (up - 0.5))) * (0.75 + 0.25 * abs(dot(look, geo))), 0));
    }
    else if (kind == 7)
    {
        // Dark glass. What it mirrors lies over the picture, which comes later.
        float3 look = normalize(Eye.xyz - v.At);
        float nv = saturate(dot(geo, look));
        float3 base = s.Colour * (0.4 + 0.6 * ao) * (Bounced(v.At, geo) * 0.6 + Window(v.At) * SunColour.rgb * saturate(dot(geo, Sun.xyz)) * 0.35 * Lit(v.At, geo));
        float3 mirror = Around(v.At, reflect(-look, geo), 0.02) * (0.04 + 0.96 * pow(1 - nv, 5)) * lerp(0.55, 1, ao);
        return Behind(o, float4((base + mirror) * (1 - Glass.z), o.More.y > 0.5 ? 1 : 0));
    }
    // The covers on the shelf get some of that light as well.
    float3 seen = Shade(v.At, s, geo, ao, o.Front, kind == 5 ? max(o.Extra.z, 0.65 * o.Front.w) : o.Extra.z);
    if (o.Held.w > 0)
    {
        // Held near the lamp it would be glaring, and in a warm room paper would be pink: nobody can read that.
        float3 lum = float3(0.3, 0.6, 0.1);
        float has = dot(seen, lum) / max(dot(s.Colour, lum), 0.02);
        seen *= min(1, 1.25 / Output.z / max(has, 0.001));
        if (CoatHeld > 0) seen += Gloss;
        if (kind == 16) seen = lerp(seen, s.Colour * (0.94 / Output.z) * (0.45 + 0.55 * abs(dot(s.Normal, normalize(Eye.xyz - v.At)))) * float3(1.02, 1.0, 0.96), 0.80);
    }
    return Behind(o, float4((o.Held.w > 0 ? seen : Aired(v.At, seen)) + glow, 0));
}

// ---- What is seen through ----

struct Mote { float4 At; float4 Colour; float4 Look; }; // where and how large, colour and strength; which shape, how far it is turned, how long it is
StructuredBuffer<Mote> Motes : register(t9);
struct M { float4 Pos : SV_Position; float2 C : TEXCOORD0; nointerpolation float4 Colour : TEXCOORD1; nointerpolation float Shape : TEXCOORD2; };
M MotePlace(uint id : SV_VertexID)
{
    Mote m = Motes[id / 6];
    static const float2 c[6] = { float2(-1, -1), float2(1, -1), float2(1, 1), float2(-1, -1), float2(1, 1), float2(-1, 1) };
    M v;
    v.C = c[id % 6];
    float s, k; sincos(m.Look.y, s, k);
    float2 e = v.C * m.At.w * float2(m.Look.z, 1); e = float2(e.x * k - e.y * s, e.x * s + e.y * k);
    v.Pos = mul(float4(m.At.xyz + normalize(RayX.xyz) * e.x + normalize(RayY.xyz) * e.y, 1), ViewProj);
    v.Shape = m.Look.x;
    v.Colour = m.Colour;
    return v;
}
float4 MoteLight(M v) : SV_Target
{
    float d = dot(v.C, v.C), a = saturate(1 - d); a *= a;
    if (v.Shape > 3.5) { float r = sqrt(d), t = atan2(v.C.y, v.C.x); a = smoothstep(0.24, 0.05, abs(sin(t * 3)) * r) * saturate(1 - r) * 1.4 + 0.5 * a * a; }  // a flake of snow
    else if (v.Shape > 2.5) a = saturate(1 - abs(v.C.y)) * saturate(1 - v.C.x * v.C.x) * saturate(v.C.x * 0.5 + 0.5); // brightest at its front
    else if (v.Shape > 1.5) a = max(abs(v.C.x), abs(v.C.y)) < 0.8 ? 1 : 0;
    else if (v.Shape > 0.5)
    {
        // A bubble: its edge, and the sky in it.
        float r = sqrt(d);
        a = smoothstep(1, 0.9, r) * (0.06 + 0.8 * pow(r, 7)) + 0.9 * smoothstep(0.22, 0.05, length(v.C - float2(-0.36, 0.42))) + 0.25 * smoothstep(0.2, 0.0, length(v.C - float2(0.40, -0.40)));
    }
    return float4(v.Colour.rgb * a * v.Colour.a, 0);
}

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
    float gap = 1;
    [branch] if (Glass.y > 0)
    {
        // Another signal: its lines are not yet where they belong, and the picture rolls until it is caught.
        float t = Glass.y, l = floor(uv.y * 240), now = floor(Eye.w * 60) % 977;
        q.x += t * (0.035 * sin(uv.y * 5 + Eye.w * 31) + 0.05 * t * (Hash(float3(l, now, 3)) - 0.5) + 0.22 * t * exp(-uv.y * 9));
        q.y = frac(q.y + t * t * 1.35);
        gap = smoothstep(0, 0.035, q.y) * smoothstep(1, 0.965, q.y);
        gap = lerp(1, gap, saturate(t * 12));
    }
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
    float3 p = sum / all * gap * Picture.x + Picture.w * float3(0.75, 0.85, 1);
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
        if (all(abs(g) < 1.1)) c.rgb += saturate(c.a) * (1 - Glass.x) * Shown(float2(0.5 + g.x * 0.5, 0.5 - g.y * 0.5), 4) * 0.55;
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

/// The picture on the glass out of focus. Its smaller sizes alone would show their corners, so several places of them are put together.
float3 Softly(float2 pixel, float much)
{
    float2 c = OnGlass(pixel), uv = float2(0.5 + c.x * 0.5, 0.5 - c.y * 0.5), size;
    Game.GetDimensions(size.x, size.y);
    float wide = 0.0105 * much; // of the height of the picture
    float lod = max(0, log2(wide * size.y * 0.75));
    float3 sum = 0;
    float all = 0;
    [unroll] for (int y = -2; y <= 2; y++) [unroll] for (int x = -2; x <= 2; x++)
    {
        float weight = exp(-0.4 * (x * x + y * y));
        sum += Game.SampleLevel(Smooth, uv + float2(x * size.y / size.x, y) * wide * 0.7, lod).rgb * weight;
        all += weight;
    }
    return sum / all * Picture.x;
}

float4 Final(W v) : SV_Target
{
    float4 c = A.SampleLevel(Smooth, v.Uv, 0);
    float2 g = v.Uv * 2 - 1;
    float dark = Glass.z * (1 - saturate(-c.a));
    float3 room = Tone(c.rgb) * (1 - 0.30 * dot(g, g) * 0.5) * (1 - dark);
    float3 light = room + B.SampleLevel(Smooth, v.Uv, 0).rgb * 0.16 * (1 - dark);
    if (Picture.x + Picture.w + Glass.w > 0) 
    {
        float3 tube = OnTube(v.Pos.xy);
        [branch] if (Way.x > 0.01) tube = lerp(tube, Softly(v.Pos.xy, Way.x), saturate(Way.x * 4));
        light += tube * max(saturate(c.a), dark) * (1 - Glass.x);
    } // The frame around the glass gives way at the very end.
    float n = Hash(float3(v.Pos.xy, Output.w % 64)) - Hash(float3(v.Pos.xy + 71.7, Output.w % 64 + 3));
    return float4(Out(light) + n / (Output.x > 0.5 ? 1023 : 255), 1);
}

// ---- What the television shows while a game is on its way ----

cbuffer Tape : register(b5)
{
    float4 Now;                              // seconds, how much of the game is here, 1 when that is known and not all, how far it flies away at the end
    float4 Box;                              // its shape, how far the box and the words have come in
    float4 Sky, SkyLow, SunLow, SunHigh, Line;
};
static const float Horizon = 236, Focal = 560;

/// The floating box, seen along a ray: its colour, and how much of it covers what is behind.
float4 BoxAlong(float3 o, float3 d, float turn, float seconds)
{
    float s, c; sincos(turn, s, c);
    o.z -= 3.2; // where it is
    o = float3(c * o.x - s * o.z, o.y, s * o.x + c * o.z);
    d = float3(c * d.x - s * d.z, d.y, s * d.x + c * d.z);
    float3 half_ = float3(Box.xy * 0.58 * (0.75 + 0.25 * Box.z), 0.075);
    float3 k = 1 / (abs(d) < 1e-5 ? 1e-5 : d), a = (-half_ - o) * k, b = (half_ - o) * k, lo = min(a, b), hi = max(a, b);
    float t = max(lo.x, max(lo.y, lo.z)), far = min(hi.x, min(hi.y, hi.z));
    if (t > far || t < 0) return 0;
    float3 p = o + d * t;
    float2 uv = float2(p.x / half_.x * 0.5 + 0.5, 0.5 - p.y / half_.y * 0.5);
    bool front = lo.z >= t - 1e-4;
    float3 cover = A.SampleLevel(Smooth, front ? uv : float2(p.x > 0 ? 0.97 : 0.03, uv.y), front ? 0 : 3).rgb;
    if (!front) cover *= lo.y >= t - 1e-4 ? 0.75 : 0.42;
    // It is built from blocks, from below. What is not here yet is a shape of light.
    float2 cells = max(4, round(Box.xy * 22)), cell = floor(uv * cells);
    float at = 1 - (cell.y + Hash(float3(cell, 5)) * 1.8) / (cells.y + 0.8), here = Now.y * 1.02 - at;
    float2 in_ = abs(frac(uv * cells) - 0.5), rim = min(uv, 1 - uv) * Box.xy * 200;
    float grid = smoothstep(0.40, 0.50, max(in_.x, in_.y)), edge = smoothstep(2.4, 0.9, min(rim.x, rim.y));
    float scan = 0.5 + 0.5 * sin(uv.y * 60 - seconds * 5);
    float3 ghost = Line.rgb * (0.10 + 0.30 * grid + 0.75 * edge + 0.06 * scan) + dot(cover, float3(0.3, 0.6, 0.1)) * Line.rgb * 0.30;
    if (Now.y >= 1) here = 1;
    if (here < 0) return float4(ghost, 0.62 * Box.z);
    cover += (Line.rgb * 0.7 + 0.5) * exp(-here * 26) * saturate(Now.z + (Now.y < 1));
    // Light passes over it now and then.
    float gleam = frac(seconds * 0.28) * 3.4 - 0.7 - (uv.x + uv.y * 0.35);
    cover += 0.30 * exp(-gleam * gleam * 90) * (Now.y >= 1);
    return float4(cover, Box.z);
}

float4 TapePicture(W v) : SV_Target
{
    float seconds = Now.x, fly = Now.w, in_ = smoothstep(0, 0.5, seconds);
    float2 mid = float2(320, Horizon - 40), p = mid + (v.Uv * float2(640, 480) - mid) / (1 + fly * fly * 5);
    float3 c;
    float haze = exp(-dot((p - float2(320, Horizon)) / float2(330, 120), (p - float2(320, Horizon)) / float2(330, 120)));
    if (p.y < Horizon)
    {
        float up = 1 - p.y / Horizon;
        c = lerp(SkyLow.rgb, Sky.rgb, smoothstep(0, 0.85, up));
        // Stars.
        float2 q = floor(p / 4); float r = Hash(float3(q, 1));
        c += step(0.9925, r) * (0.35 + 0.35 * sin(seconds * 2.1 + r * 9000)) * smoothstep(0.05, 0.5, up);
        c += SunLow.rgb * haze * 0.45;
        // The sun, in stripes that sink.
        float2 s = p - float2(320, Horizon - 46); float l = length(s);
        float disc = saturate(118.5 - l), deep = saturate((s.y + 118) / 170);
        float low = saturate((p.y - (Horizon - 105)) / 105), stripe = frac(low * 7 - seconds * 0.32);
        disc *= low > 0 ? smoothstep(0, 0.10, abs(stripe - 0.5) - 0.5 * (0.10 + 0.50 * low) + 0.02) : 1;
        c = lerp(c, lerp(SunHigh.rgb, SunLow.rgb, deep), disc * in_);
    }
    else
    {
        // A floor of light that runs towards it.
        float z = 44 / (p.y - Horizon + 1.2), x = (p.x - 320) * z / 44;
        c = lerp(Sky.rgb * 0.7, SkyLow.rgb * 0.55, smoothstep(3, 0, p.y - Horizon - 20)) * 0.9 + SunLow.rgb * haze * 0.20;
        float2 g = float2(x * 1.6, z * 3.4 + seconds * 1.7), w = float2(1.6 * z / 44, 3.4 * z * z / 44) * 0.9;
        float2 f = abs(frac(g) - 0.5), l = smoothstep(0.5 - 0.022 - w, 0.5 - 0.012, f) * saturate(1.4 - w * 2.2);
        c += Line.rgb * max(l.x, l.y) * lerp(0.25, 0.95, smoothstep(0, 180, p.y - Horizon));
        c += SunHigh.rgb * exp(-(p.y - Horizon) * 0.45) * 0.8;
    }
    // The box, and its image in the floor.
    if (Box.z > 0)
    {
        float y = 0.235 + 0.03 * sin(seconds * 1.7), turn = sin(seconds * 0.9) * 0.42 + (1 - Box.z) * (1 - Box.z) * 3;
        float3 d = float3((p.x - 320) / Focal, (Horizon - p.y) / Focal, 1);
        if (p.y > Horizon) { float4 m = BoxAlong(float3(0, -1.10 - y, 0), d * float3(1, -1, 1), turn, seconds); c = lerp(c, m.rgb, m.a * 0.20 * smoothstep(140, 10, p.y - Horizon)); }
        float4 b = BoxAlong(float3(0, -y, 0), d, turn, seconds);
        c = lerp(c, b.rgb, b.a);
    }
    // Blocks that are still coming fall into it.
    if (Now.z > 0)
        [loop] for (int i = 0; i < 26; i++)
        {
            float n = i * 7.31, t = seconds * (0.55 + 0.5 * Hash(float3(i, 1, 1))) + n, k = floor(t), f = frac(t);
            float2 to = float2(320 + (Hash(float3(i, k, 2)) - 0.5) * Box.x * 190, Horizon - 41 - (Now.y - 0.5) * Box.y * 203), at = float2(to.x + (1 - f) * (1 - f) * (Hash(float3(i, k, 3)) - 0.5) * 260, lerp(-14, to.y, f * f));
            float2 e = abs(p - at); float size = 2.5 + 2.5 * Hash(float3(i, k, 4));
            float on = step(max(e.x, e.y), size), trail = step(e.x, size) * step(p.y, at.y) * saturate(1 - (at.y - p.y) / (50 * f + 1));
            c += (lerp(Line.rgb, 1, 0.55) * on + Line.rgb * trail * 0.35) * Now.z;
        }
    c *= 1 - 0.45 * smoothstep(306 - 12, 306 + 20, p.y) * smoothstep(470, 420, p.y);
    // How much is here, in blocks. When nobody knows, a light runs along.
    float2 bar = (p - float2(320 - 210, 306 + 54)) / float2(15, 15);
    if (bar.x >= 0 && bar.x < 28 && bar.y >= 0 && bar.y < 1)
    {
        float2 e = abs(frac(bar) - 0.5); float n = floor(bar.x), block = step(max(e.x, e.y), 0.37);
        float on = saturate(Now.y * 28 - n), run = saturate(1 - abs(n - (frac(seconds * 0.55) * 38 - 5)) / 4);
        c = lerp(c, lerp(lerp(c, 1, 0.16), lerp(SunLow.rgb, SunHigh.rgb, n / 28), lerp(run, on, Now.z)), block * in_);
    }
    float2 at = p - float2(0, 306);
    if (at.y >= 0 && at.y < 156) { float4 w = B.SampleLevel(Smooth, at / float2(640, 156), 0); c = c * (1 - w.a * Box.w) + w.rgb * Box.w; }
    c = lerp(c, SunHigh.rgb * 0.62 + 0.12, smoothstep(0.35, 1, fly) * 0.95) * smoothstep(0, 0.3, seconds);
    c = saturate(c);
    return float4(Sky.w < 0.5 ? pow(c, 2.2) : c, 1);
}

// ---- Words and signs over it ----

// From -1 to 1: middle and half size. x: how much is seen, y: its kind, z and w: how much it fades out at the left and right of the screen. The part of the picture. The colour. x: how round.
cbuffer Panel : register(b3) { float4 Where; float4 Look; float4 From; float4 Tint; float4 Round; };
W PanelPlace(uint id : SV_VertexID)
{
    static const float2 c[6] = { float2(-1, -1), float2(1, 1), float2(1, -1), float2(-1, -1), float2(-1, 1), float2(1, 1) };
    W v;
    float2 q = c[id];
    v.Uv = lerp(From.xy, From.zw, q * float2(0.5, -0.5) + 0.5);
    v.Pos = float4(Where.xy + q * Where.zw, 0, 1);
    return v;
}
float4 PanelShow(W v) : SV_Target
{
    int kind = (int)(Look.y + 0.5);
    float2 across = v.Pos.x * Size.z * float2(1, -1) + float2(0, 1), clear = lerp(1, smoothstep(0.004, 0.075, across), Look.zw);
    float seen = Look.x * clear.x * clear.y;
    if (kind == 1) { float a = smoothstep(0, 1, v.Uv.y) * Look.x; return float4(Out(float3(0.0025, 0.003, 0.004)) * a, a); }
    if (kind == 2)
    {
        // The room out of focus. Its few points are spread, so that none of them is seen.
        float w, h; A.GetDimensions(w, h);
        float2 at = v.Pos.xy * Size.zw; float3 c = 0; float n = 0;
        [unroll] for (int y = -2; y <= 2; y++) [unroll] for (int x = -2; x <= 2; x++) { float k = (3 - abs(x)) * (3 - abs(y)); c += min(A.SampleLevel(Smooth, at + float2(x, y) * 0.8 / float2(w, h), 0).rgb, 4) * k; n += k; }
        c = Tone(c / n);
        float grey = dot(c, float3(0.21, 0.72, 0.07));
        c = lerp(grey, c, 1.15) * 0.125 / (1 + 1.6 * grey) + float3(0.0030, 0.0034, 0.0046);
        float a = (1 - smoothstep(0.56, 1, v.Uv.y)) * Look.x, dirt = (Hash(float3(v.Pos.xy, 5)) - 0.5) / (Output.x > 0.5 ? 1023 : 255);
        return float4((Out(max(c, 0)) + dirt) * a, a);
    }
    if (kind == 3)
    {
        float unit = Size.y / 1080, lit = Tint.a;
        float2 size = Where.zw * Size.xy * 0.5 / unit, half_ = size - 34, p = (v.Uv * 2 - 1) * size;
        float2 q = abs(p) - half_ + Round.x; float d = length(max(q, 0)) + min(max(q.x, q.y), 0) - Round.x;
        float edge = 0.6 / unit, in_ = saturate(0.5 - d / (2 * edge)), up = saturate(0.5 - 0.5 * p.y / half_.y);
        float3 light = Tint.rgb;
        // Inside: a dark pane that the light comes through from above, brightest behind the picture.
        float2 far = (p - float2(0, -half_.y * 0.30)) / float2(max(half_.x, 60) * 1.05, half_.y * 0.95);
        float3 on = light * (0.050 + 0.13 * up * up + 0.22 * exp(-dot(far, far) * 2.2)), off = float3(0.055, 0.058, 0.066) * (0.6 + 0.8 * up);
        float4 c = float4(lerp(off, on, lit), lerp(0.42, 0.88, lit)) * in_; c.rgb *= c.a;
        // Its rim, brighter above, and a glow around it.
        float rim = saturate(1 - (abs(d + 1.3) - 0.9) / (2 * edge)) * lerp(0.30, 1, lit);
        c = lerp(c, float4(lerp(0.32, lerp(light, 1, 0.22 * up) * (0.62 + 0.38 * up), lit), 1), rim);
        float glow = exp(-max(d, 0) / 9.0) * saturate(1 - d / 33) * lit * (1 - in_) * 0.42;
        c += float4(light * glow, glow * 0.55) * (1 - c.a);
        float3 s = c.rgb / max(c.a, 1e-4);
        return float4(Out(s) * c.a, c.a) * seen;
    }
    float4 c = A.SampleLevel(Smooth, v.Uv, 0); // premultiplied
    c.rgb = min(c.rgb * Tint.rgb, c.a);
    if (Output.x > 0.5) { float3 s = c.rgb / max(c.a, 1e-4); c.rgb = Out(pow(saturate(s), 2.2)) * c.a; }
    return c * seen;
}
