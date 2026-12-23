// The characters that walk around in the room: made by VibeCast.Sdk (see AvatarFigure there), lit by the light of the room.
#include "room.hlsl"

cbuffer Figure : register(b6)
{
    float4 PutX, PutY, PutZ;    // From the world of the character to the room.
    float4 Turned;              // x: how large it is here; y: how much of it is there; z: how much light it gets at least.
    float4 eyes, gaze, brows, mouth;
    float4 faceEyes, faceMouth;
    float4 inkEyes, irisMouth;
    float4 bones[48 * 3];
};
cbuffer Piece : register(b7)
{
    float4 Coats[5];            // In linear light.
    float4 Skin;                // Gloss, whether the face is on it, and how much light of its own it has.
};
static const float4 eye = float4(0, 0, 0, Eye.w); // For what runs down a face.
#include "face.hlsli"

struct FigureIn { float3 At : POSITION; float3 Normal : NORMAL; uint4 Bones : BONES; float4 Paint : PAINT; };
struct F
{
    float4 Pos : SV_Position;
    float3 At : TEXCOORD0; float3 Normal : TEXCOORD1; float2 Uv : TEXCOORD2; float3 Own : TEXCOORD3;
    nointerpolation uint Matter : TEXCOORD4; nointerpolation uint Id : TEXCOORD5; // Up to here as V, for Cast.
    float4 Paint : TEXCOORD6; float3 Facing : TEXCOORD7; float Open : TEXCOORD8;
};

float3 Followed(float4 p, uint b) { return float3(dot(p, bones[b * 3]), dot(p, bones[b * 3 + 1]), dot(p, bones[b * 3 + 2])); }

F FigurePlace(FigureIn i)
{
    F f;
    float w = i.Bones.z / 255.0;
    float4 at = float4(lerp(Followed(float4(i.At, 1), i.Bones.x), Followed(float4(i.At, 1), i.Bones.y), w), 1);
    float3 n = lerp(Followed(float4(i.Normal, 0), i.Bones.x), Followed(float4(i.Normal, 0), i.Bones.y), w);
    f.At = float3(dot(PutX, at), dot(PutY, at), dot(PutZ, at));
    f.Normal = float3(dot(PutX.xyz, n), dot(PutY.xyz, n), dot(PutZ.xyz, n));
    f.Pos = mul(float4(f.At, 1), ViewProj);
    f.Uv = 0; f.Own = i.At; f.Matter = 0; f.Id = 0;
    f.Paint = i.Paint; f.Facing = i.Normal; f.Open = i.Bones.w / 255.0;
    return f;
}
F FigureCast(FigureIn i) { F f = FigurePlace(i); f.Pos = mul(float4(f.At, 1), LightProj); return f; }

/// It comes and goes in fine grains, like the looks of the room.
void Grainy(float2 pixel) { if (Turned.y < 1) clip(Turned.y - Ign(pixel) * 0.998 - 0.001); }

float4 FigureNear(F v) : SV_Target
{
    Grainy(v.Pos.xy);
    return float4(normalize(mul(float4(normalize(v.Normal), 0), View).xyz), -mul(float4(v.At, 1), View).z);
}

float4 FigureShow(F v) : SV_Target
{
    Grainy(v.Pos.xy);
    float3 n = normalize(v.Normal), look = normalize(Eye.xyz - v.At), geo = n;
    Paint p;
    p.colour = Coats[0].rgb; p.gloss = Skin.x; p.glow = Skin.z;
    float4 soft = max(fwidth(v.Paint) * 1.1, 0.004);
    [unroll] for (int i = 0; i < 4; i++) p.colour = lerp(p.colour, Coats[i + 1].rgb, edge(v.Paint[i], soft[i]));
    float plush = 1 - saturate(p.gloss * 1.6);
    float fine = saturate(1.6 - length(fwidth(v.Own)) * 60);
    float nap = (Noise(v.Own * 62) + Noise(v.Own * 121) - 1) * fine * plush;
    p.colour *= 1 + nap * 0.16;
    if (Skin.y > 0.5) drawFace(p, v.Own, normalize(v.Facing));
    plush *= 1 - saturate(p.gloss * 1.6);

    Surface s;
    s.Colour = p.colour; s.Metal = 0; s.Coat = 0;
    s.Rough = lerp(0.95, 0.22, saturate(p.gloss));
    s.Normal = normalize(n + nap * 0.10);
    float ao = Corners.SampleLevel(Smooth, v.Pos.xy * Size.zw, 0).x * lerp(0.35, 1, v.Open * v.Open);
    float3 c = Shade(v.At, s, geo, ao, 0, Turned.z);
    // Fine hairs catch the light at the rim.
    float graze = 1 - saturate(dot(s.Normal, look));
    c += (p.colour * 0.6 + 0.04) * plush * pow(graze, 3) * (Bounced(v.At, s.Normal) * 1.2 + Turned.z * 0.35 / Output.z) * (0.55 + 0.6 * saturate(n.y)) * lerp(0.4, 1, ao);
    c = lerp(c, p.colour * 1.15 / Output.z, saturate(p.glow)) + p.colour * max(0, p.glow - 1) * 0.6 / Output.z;
    // White plush close to a lamp keeps its folds.
    float most = max(c.r, max(c.g, c.b)) * Output.z;
    if (most > 0.9) c *= (0.9 + 0.5 * (1 - exp(-(most - 0.9) / 0.5))) / most;
    return float4(Aired(v.At, c) * (1 - Glass.x), 0);
}
