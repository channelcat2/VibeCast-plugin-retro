// The faces of the characters, as they are in avatar.hlsl of VibeCast.Sdk, from "ellipse" to "drawFace". Never changed here: a test compares both.
float ellipse(float2 p, float2 r) { float k = length(p / r); return (k - 1) * min(r.x, r.y); }
float edge(float d, float w) { return saturate(0.5 - d / w); }
float segment(float2 p, float2 a, float2 b) { float2 e = b - a, q = p - a; return length(q - e * saturate(dot(q, e) / dot(e, e))); }
float heart(float2 p)
{
    p.x = abs(p.x); p.y += 0.55; // About 1 high.
    p *= 0.95;
    if (p.y + p.x > 1) return length(p - float2(0.25, 0.75)) - 0.35355;
    float a = 0.5 * max(p.x + p.y, 0);
    float2 q = p - float2(0, 1), r = p - a;
    return sqrt(min(dot(q, q), dot(r, r))) * sign(p.x - p.y);
}
float star(float2 p)
{
    const float2 k1 = float2(0.809016994, -0.587785252), k2 = float2(-k1.x, k1.y);
    p.x = abs(p.x);
    p -= 2 * max(dot(k1, p), 0) * k1;
    p -= 2 * max(dot(k2, p), 0) * k2;
    p.x = abs(p.x);
    p.y -= 1;
    float2 ba = 0.5 * float2(-k1.y, k1.x) - float2(0, 1);
    float h = clamp(dot(p, ba) / dot(ba, ba), 0, 1);
    return length(p - ba * h) * sign(p.y * ba.x - p.x * ba.y);
}

struct Paint { float3 colour; float gloss, glow; };
void lay(inout Paint p, float3 colour, float gloss, float glow, float there) { p.colour = lerp(p.colour, colour, there); p.gloss = lerp(p.gloss, gloss, there); p.glow = lerp(p.glow, glow, there); }

// One eye. q is seen from its middle, and "outer" is 1 or -1 towards the ear.
void drawEye(inout Paint p, float2 q, float2 r, float shape, float open, float outer, float w, float there)
{
    float3 ink = inkEyes.rgb;
    float kind = inkEyes.w;
    r *= gaze.z;
    float lift = 0.06 * gaze.z;
    if (shape < 0.5)
    {
        float o = max(open, 0.06);
        float2 look = gaze.xy * r * float2(0.22, 0.20);
        if (kind == 2) // A large white eye with a dark middle, such as that of an owl.
        {
            float d = ellipse(q, float2(r.x, r.y * o));
            lay(p, float3(0.08, 0.05, 0.05), 0.4, 0, edge(d - 0.018, w) * there);
            lay(p, irisMouth.rgb, 0.16, 0, edge(d, w) * there);
            float pupil = max(d, ellipse(q - look * 1.4, r * 0.56));
            lay(p, float3(0.012, 0.010, 0.014), 0.16, 0, edge(pupil, w) * there);
            lay(p, 1, 0.16, 0.6, edge(max(d, ellipse(q - look * 1.2 - r * float2(-0.20, 0.26), r * 0.20)), w) * there);
            lay(p, 1, 0.16, 0.4, edge(max(d, ellipse(q - look * 1.2 - r * float2(0.20, -0.20), r * 0.09)), w) * there);
        }
        else if (kind == 3) // Two lights on a screen.
        {
            q -= look * 1.6;
            float2 b = abs(q) - float2(r.x, r.y * o) + 0.05;
            float d = length(max(b, 0)) + min(max(b.x, b.y), 0) - 0.05;
            lay(p, ink, 0, 1.5, edge(d, w) * there);
            p.glow += 0.35 * saturate(1 - d / 0.12) * there; p.colour += ink * 0.25 * saturate(1 - d / 0.14) * there;
        }
        else if (kind == 4) // The long ones of somebody from far away.
        {
            float s = 0.42 * outer, c = 0.907;
            float2 t = float2(q.x * c + q.y * s, -q.x * s + q.y * c);
            float d = ellipse(t, float2(r.x * 0.86, r.y * o));
            lay(p, float3(0.010, 0.012, 0.020), 0.16, 0, edge(d, w) * there);
            lay(p, float3(0.05, 0.16, 0.16), 0.16, 0, edge(max(d, -ellipse(t - float2(0, r.y * 0.25), float2(r.x * 0.9, r.y))), 0.06) * there);
            lay(p, 1, 0.16, 0.7, edge(max(d, ellipse(q - look - r * float2(-0.22, 0.34), r * float2(0.24, 0.20))), w) * there);
            lay(p, 1, 0.16, 0.4, edge(max(d, ellipse(q - look - r * float2(0.22, -0.30), r * 0.10)), w) * there);
        }
        else
        {
            q -= look * 0.8;
            float d = ellipse(q, float2(r.x, r.y * o));
            if (kind == 1) lay(p, float3(0.96, 0.95, 0.94), 0.16, 0, edge(d - 0.030, w) * there * saturate(open * 3 - 0.4));
            lay(p, ink, 0.16, 0, edge(d, w) * there);
            // Lighter below, where the light falls through, and two bright spots that make it alive.
            lay(p, ink * 3.2 + float3(0.05, 0.02, 0.01), 0.16, 0, 0.75 * edge(max(d + 0.012, -ellipse(q - float2(0, r.y * 0.30), r * float2(1.05, 0.95))), 0.05) * there);
            float up = saturate(open * 2.5 - 1);
            lay(p, 1, 0.16, 0.7, edge(max(d, ellipse(q - r * float2(-0.26, 0.36) + gaze.xy * r * 0.1, r * float2(0.34, 0.30))), w) * there * up);
            lay(p, 1, 0.16, 0.45, edge(max(d, ellipse(q - r * float2(0.30, -0.36), r * 0.15)), w) * there * up);
        }
        return;
    }
    float2 e = max(r, 0.095);
    if (kind == 2 || kind == 4) e = 0.13;
    float3 line_ = ink;
    float own = kind == 3 ? 1.5 : 0;
    float grow = 0.55 + 0.45 * open;
    q /= grow;
    if (shape < 1.5) { float d = abs(length(q - float2(0, -e.y * 0.55)) - e.x * 1.15) - 0.026; lay(p, line_, 0.3, own, edge(max(d, -(q.y + e.y * 0.30)), w) * there); }
    else if (shape < 2.5)
    {
        float s = e.y * 1.55;
        float d = heart(q / s) * s;
        lay(p, float3(0.86, 0.035, 0.10), 0.16, 0.25, edge(d, w) * there);
        lay(p, 1, 0.16, 0.5, edge(ellipse(q - s * float2(-0.24, 0.20), s * float2(0.13, 0.10)), w) * there);
    }
    else if (shape < 3.5)
    {
        float s = e.y * 1.45;
        float d = star(q / s) * s - 0.012;
        lay(p, float3(1.0, 0.42, 0.02), 0.16, 0.55, edge(d, w) * there);
        lay(p, float3(1.0, 0.85, 0.35), 0.16, 0.7, edge(d + s * 0.24, 0.04) * there);
    }
    else if (shape < 4.5) { float d = abs(length(q - float2(0, e.y * 0.55)) - e.x * 1.15) - 0.022; lay(p, line_, 0.3, own, edge(max(d, q.y + e.y * 0.25), w) * there); }
    else { float x = q.x * outer; float d = min(segment(float2(x, q.y), float2(-e.x * 0.75, 0), float2(e.x * 0.8, e.y * 0.55)), segment(float2(x, q.y), float2(-e.x * 0.75, 0), float2(e.x * 0.8, -e.y * 0.55))) - 0.025; lay(p, line_, 0.3, own, edge(d, w) * there); }
}

void drawFace(inout Paint p, float3 at, float3 facing)
{
    float there = smoothstep(0.02, 0.25, facing.z) * step(0, at.z);
    float2 q = at.xy;
    float w = max(length(fwidth(q)) * 1.1, 0.004); // Asked for before anything is left out, or the graphics card can't tell.
    if (there <= 0) return;
    float side = q.x >= 0 ? 1 : -1;
    float2 m = float2(abs(q.x), q.y);

    float lights = irisMouth.w == 3 ? 1 : 0;
    float3 blush = lights ? inkEyes.rgb : float3(0.95, 0.20, 0.26);
    p.colour = lerp(p.colour, blush, brows.w * 0.55 * there * smoothstep(1, 0.1, length((m - faceMouth.zw) / float2(0.135, 0.085))));

    float2 middle = faceEyes.xy;
    bool a = side > 0;
    drawEye(p, float2(q.x - side * middle.x, q.y - middle.y), faceEyes.zw, a ? eyes.x : eyes.z, a ? eyes.y : eyes.w, side, w, there);

    // Brows, only while it feels something strongly.
    if (brows.z > 0.02)
    {
        float2 b = m - float2(middle.x, middle.y + faceEyes.w * gaze.z + 0.075 + brows.x * 0.07);
        b.y -= b.x * brows.y * 0.55;
        b.y += b.x * b.x * 2.2;
        float d = length(float2(max(abs(b.x) - 0.075, 0), b.y)) - 0.020;
        lay(p, lights ? inkEyes.rgb : inkEyes.rgb * 0.9, 0.2, lights * 1.5, edge(d, w) * there * saturate(brows.z * 1.4));
    }

    // Tears run down from the eyes.
    if (gaze.w > 0.02)
    {
        float2 t = m - float2(middle.x + faceEyes.z * 0.55, middle.y - faceEyes.w * 0.75);
        float run = frac(eye.w * 0.9 + (side > 0 ? 0.35 : 0));
        float2 drop = t - float2(0.05 * run, -0.42 * run);
        float d = ellipse(drop, float2(0.042, 0.060) * (1 - 0.3 * run));
        float pool = ellipse(t - float2(-0.02, 0.0), float2(0.085, 0.034));
        lay(p, float3(0.35, 0.72, 1.0), 1, 0.3, edge(min(d + step(0.92, run), pool), w) * there * gaze.w * 0.9);
        lay(p, 1, 1, 0.6, edge(ellipse(drop - float2(-0.012, 0.012), 0.012), w) * there * gaze.w);
    }

    float manner = irisMouth.w;
    if (manner == 2) return; // A beak is not drawn.
    float2 c = q - float2(0, faceMouth.x);
    float3 ink = lights ? inkEyes.rgb : inkEyes.rgb * 0.8;
    float half_ = faceMouth.y * mouth.z, open = mouth.y;
    float x = c.x / max(half_, 0.01);
    float inside = sqrt(saturate(1 - x * x));
    if (open > 0.06)
    {
        // A round mouth is open upwards too.
        float high = faceMouth.y * 1.25 * open + 0.02;
        float curve = mouth.x * faceMouth.y * 0.40 * (x * x - 0.5);
        float upper = curve + lerp(0.10, 0.85, mouth.w) * high * inside * (mouth.w > 0.5 ? 1 : 0.6);
        float lower = curve - high * inside * lerp(1.15, 0.85, mouth.w);
        float d = max(max(c.y - upper, lower - c.y) * 0.8, (abs(x) - 1) * half_);
        lay(p, ink, 0.2, lights * 1.5, edge(d - 0.020, w) * there);
        lay(p, lights ? inkEyes.rgb * 0.15 : float3(0.23, 0.012, 0.03), 0.3, 0, edge(d, w) * there);
        float tongue = max(d, ellipse(c - float2(0, lower + high * 0.10), float2(half_ * 0.62, high * 0.62)));
        if (!lights) lay(p, float3(0.92, 0.17, 0.22), 0.5, 0, edge(tongue, w) * there);
    }
    float shut = saturate(1 - open * 6);
    if (shut > 0)
    {
        float d;
        if (manner == 1)
        {
            // Two small bows that meet under the nose.
            float h = half_ * 0.5, s = max(0.25, mouth.x);
            float2 k = float2(abs(c.x) - h, c.y);
            d = mouth.x > 0 ? max(abs(length(k * float2(1, 1 / (0.6 + 0.5 * s))) - h) - 0.017, k.y) : abs(c.y - mouth.x * h * (x * x - 0.6)) - 0.017 + max(0, abs(x) - 1);
            d = min(d, max(segment(c, float2(0, 0), float2(0, 0.07)) - 0.013, 0));
        }
        else
        {
            float bow = mouth.x * half_ * 0.55;
            float t = clamp(c.x, -half_, half_);
            float y = bow * ((t * t) / (half_ * half_) - 0.6);
            d = length(float2(c.x - t, (c.y - y) * 0.9)) - 0.018;
        }
        lay(p, ink, 0.2, lights * 1.5, edge(d, w) * there * shut);
    }
}

