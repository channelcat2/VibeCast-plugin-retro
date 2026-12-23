using System.Numerics;

namespace VibeCast.Retro.Room;

internal static partial class Skins
{
    /// <summary>The radius of the round library.</summary>
    private const float Library = 1.60f;
    /// <summary>The hall before the last door. Nobody has to fight today.</summary>
    private static Skin Keep() => One("Dragon's keep", "A castle hall by torchlight, with banners in the draught, the moon over the mountains, and a dragon that circles outside.", new()
    {
        Id = "keep", Systems = [], Wall = None, Floor = new(0, 0x3A3632, 0x3A3632), Rug = None, Own = "Keep",
        Sun = Vector3.Normalize(new(-0.46f, 0.66f, 0.58f)), SunColour = V(1.75f, 1.12f, 0.62f), Lamp = V(0.72f, 0.33f, 0.09f), Ceiling = default, Track = V(1.40f, 0.92f, 0.52f), Strip = V(1.15f, 0.62f, 0.22f), Exposure = 1.10f,
        Comes = V(1.9f, 0.65f, 0.12f), Back = 0.24f, Whole = (V(1.30f, 1.60f, 3.70f), V(0.36f, 0.72f, 0.0f)),
        Small = [(V(0.40f, 1.6f, -1.3f), V(0.9f, 0.32f, 0.07f)), (V(-2.3f, 1.6f, -1.3f), V(0.9f, 0.32f, 0.07f))],
        Far = d => d.Y < 0 ? V(0.08f, 0.05f, 0.03f) : d.Z < 0 ? V(0.07f, 0.09f, 0.15f) + V(0.18f, 0.07f, 0.02f) : V(0.10f, 0.055f, 0.025f),
        Lives = t => new() { Sun = Flicker(t, 1, 0.16f), Lamp = Flicker(t, 5, 0.30f), Track = Flicker(t, 9, 0.12f), Strip = Flicker(t, 12, 0.18f) },
        Floats = f =>
        {
            // Sparks from the torches.
            for (var i = 0; i < 70; i++)
            {
                var (k, u) = (i % 5 - 2, Floating.Part(Floating.Chance(i, 1) + f.Time * (0.22f + 0.25f * Floating.Chance(i, 2))));
                var x = 0.40f + 2.766f * k - f.Slid + 2.766f * MathF.Round(f.Slid / 2.766f);
                f.Add(new(x + 0.05f * (Floating.Chance(i, 3) - 0.5f) + 0.16f * u * MathF.Sin(f.Time * 1.7f + i * 2), 1.66f + 0.95f * u, -1.36f + 0.25f * u * Floating.Chance(i, 4)), 0.0035f + 0.003f * Floating.Chance(i, 5), new(2.2f, 0.75f, 0.12f), (1 - u) * MathF.Min(1, u * 8));
            }
            for (var i = 0; i < 60; i++)
                f.Add(new(-2.2f + 6 * Floating.Part(Floating.Chance(i, 11) + 0.005f * f.Time - f.Slid / 6), 0.1f + 2.0f * Floating.Part(Floating.Chance(i, 12) + 0.004f * f.Time), -1.2f + 2.3f * Floating.Chance(i, 13)), 0.002f + 0.002f * Floating.Chance(i, 14), new(1.1f, 0.65f, 0.3f), 0.35f * (0.5f + 0.5f * MathF.Sin(f.Time * 0.8f + i * 1.9f)));
        },
        Finishes = new()
        {
            [Matter.Gold] = new(0xE0AC48, 0.28f, 0.45f, 0),
            [Matter.Wood] = new(0x6A4528, 0.55f, Kind: 2), [Matter.DarkWood] = new(0x482D1A, 0.60f, Kind: 2), [Matter.LampFoot] = new(0x4A4642, 0.45f, 0.85f, 0), [Matter.Sign] = new(0xC99A48, 0.35f, 1), [Matter.Strip] = new(0xFFB760, 0.9f, Kind: 8),
            [Matter.TvShell] = new(0x7A5A20, 0.42f, 0.4f, 0), [Matter.TvFront] = new(0xCC983A, 0.30f, 0.4f, 0), [Matter.TvTrim] = new(0x3A2A12, 0.4f, 0.9f, 0), [Matter.ClothB] = new(0x700E1A, 0.88f, 0, 0), [Matter.Cream] = new(0xB9A78C, 0.9f, 0, 0),
        },
        Rack = new() { Curl = 1 / Library },
        Build = ink =>
        {
            const float wall = -1.62f, every = 2.766f, first = 0.40f;
            var f = new Fittings { Shell = Dome().Put(Ground()), Table = KeepTable(), Tv = KeepTv(ink), Bay = (r, p) => Rack.Along(KeepBay(r, p), 1 / Library), BayEnd = KeepEnd };
            f.Props.Add(new(Arch(every, 0.36f, 1.55f, 3.3f, 0.34f), At(first, 0, wall), NoShadow: true) { Every = every });
            f.Props.Add(new(KeepSeat(), At(-0.42f, 0, 1.50f), NoShadow: true));
            // A low wall in the arches, so that nobody falls out.
            f.Props.Add(new(Box(Matter.OwnC, every / 2, 0.20f, -0.10f, every, 0.40f, 0.20f, 0.01f).Put(Box(Matter.OwnC, every / 2, 0.42f, -0.10f, every, 0.05f, 0.27f, 0.008f)), At(first, 0, wall), NoShadow: true) { Every = every });
            var torch = new Mesh().Put(new Mesh().Turned(Matter.OwnF, true, true, 20, (0.012f, -0.30f), (0.016f, -0.05f), (0.034f, 0), (0.048f, 0.055f), (0.040f, 0.055f), (0.020f, 0.02f)), Upright);
            torch.Put(new Mesh().Cord([new(0, -0.12f, 0), new(0, -0.17f, -0.05f), new(0, -0.15f, -0.13f)], 0.008f, Matter.OwnF, 8));
            f.Props.Add(new(torch, Matrix4x4.CreateRotationX(0.12f) * At(first, 1.52f, wall + 0.24f), NoShadow: true) { Every = every });
            var flame = new Mesh().Quad(new(0, 0.5f, 0), X, Y, Matter.OwnSeen, 0, 0, 1, 1);
            f.Props.Add(new(flame, Matrix4x4.CreateScale(0.30f, 0.46f, 1) * At(first, 1.53f, wall + 0.25f), NoShadow: true) { Every = every, Tint = new(0.1f, 1, 0) });
            // Banners between them, from beams.
            for (var i = 0; i < 4; i++)
                f.Props.Add(new(Banner(), At(first + every * (i + 0.5f) + (i % 2 == 0 ? -0.86f : 0.86f), 2.34f, wall + 0.16f), NoShadow: true) { Every = every * 4, Tint = new(i % 2, 0.1f + i * 0.23f, 0), Sway = new(0.055f, 0.9f + i * 0.13f, i * 2, 4) });
            var beams = new[] { Quad(-0.40f, 0.35f, 1.3f), Quad(0.40f, 0.30f, 1.1f) };
            for (var i = 0; i < 2; i++) f.Props.Add(new(beams[i], At(first + every / 2 + (i - 0.5f) * 0.9f, 1.25f, wall + 0.10f), NoShadow: true) { Every = every });
            // The dragon goes around in a wide circle.
            var dragon = Dragon();
            f.Props.Add(new(dragon, Matrix4x4.Identity, NoShadow: true)
            {
                Every = 46, Sway = new(0.42f, 3.1f, 0, 5),
                Moves = t =>
                {
                    var a = t * 0.20f;
                    var at = new Vector3(2 + 11 * MathF.Cos(a), 4.9f + 0.9f * MathF.Sin(a * 2.3f) + 0.22f * MathF.Sin(t * 3.1f + 2.4f), -24 + 7.5f * MathF.Sin(a));
                    var way = Vector3.Normalize(new(-11 * MathF.Sin(a), 0.9f * 2.3f * MathF.Cos(a * 2.3f), 7.5f * MathF.Cos(a)));
                    var right = Vector3.Normalize(Vector3.Cross(way, Y));
                    var up = Vector3.Normalize(Vector3.Cross(right, way) + right * 0.35f);
                    right = Vector3.Normalize(Vector3.Cross(way, up));
                    const float s = 2.1f;
                    return new(right.X * s, right.Y * s, right.Z * s, 0, up.X * s, up.Y * s, up.Z * s, 0, -way.X * s, -way.Y * s, -way.Z * s, 0, at.X, at.Y, at.Z, 1);
                },
            });
            // Three candles in the place of the lamp.
            var stand = new Mesh().Put(new Mesh().Turned(Matter.LampFoot, true, true, 36, (0.065f, 0), (0.065f, 0.008f), (0.030f, 0.020f), (0.010f, 0.040f), (0.009f, 0.17f), (0.016f, 0.185f), (0.008f, 0.20f), (0.008f, 0.25f)), Upright);
            foreach (var (cx, y) in new[] { (-0.085f, 0.215f), (0f, 0.265f), (0.085f, 0.215f) })
            {
                if (cx != 0) stand.Put(new Mesh().Cord(Mesh.Curve(8, new(0, 0.165f, 0), new(cx * 0.55f, 0.145f, 0), new(cx, 0.165f, 0), new(cx, y, 0)), 0.006f, Matter.LampFoot, 8));
                stand.Put(new Mesh().Turned(Matter.LampFoot, true, true, 24, (0.010f, y - 0.012f), (0.026f, y), (0.026f, y + 0.004f), (0.012f, y + 0.005f)), Upright);
                var wax = new Mesh();
                const float tall = 0.085f;
                wax.Put(new Mesh().Turned(Matter.OwnG, true, false, 20, (0.0125f, y), (0.0125f, y + tall - 0.003f), (0.009f, y + tall)), Upright);
                for (var i = 0; i < wax.Vertices.Count; i++) wax.Vertices[i] = wax.Vertices[i] with { Uv = new(0, (y + tall - wax.Vertices[i].At.Y) / tall) };
                stand.Put(wax, cx, 0, 0);
                f.Props.Add(new(flame, Matrix4x4.CreateScale(0.062f, 0.062f, 1) * At(-0.80f + cx, Top + y + tall - 0.003f, -0.47f), NoShadow: true) { Tint = new(0.3f + cx * 3, 0, 0) });
            }
            f.Lamp = stand;
            return f;
        },
    });

    private static float Flicker(float t, float k, float much) => 1 + much * (0.5f * MathF.Sin(t * 11.3f + k) * MathF.Sin(t * 4.1f + k * 2) + 0.3f * MathF.Sin(t * 23.7f + k * 3) * MathF.Sin(t * 1.9f) + 0.2f * MathF.Sin(t * 2.3f + k));

    private static Mesh Quad(float lean, float wide, float high) => new Mesh().Quad(new(0, 0, 0.3f), X * wide, new(lean, high * 1.9f, -0.9f), Matter.OwnSeenB, 0, 0, 1, 1);

    /// <summary>One pillar, half at each side of x = 0, and the arch that goes from it to the next one.</summary>
    private static Mesh Arch(float every, float pillar, float spring, float high, float deep)
    {
        var m = new Mesh();
        m.Put(Box(Matter.OwnC, 0, spring / 2, 0, pillar, spring, deep)).Put(Box(Matter.OwnC, 0, 0.09f, 0, pillar + 0.12f, 0.18f, deep + 0.12f, 0.015f)).Put(Box(Matter.OwnC, 0, spring - 0.03f, 0, pillar + 0.10f, 0.10f, deep + 0.10f, 0.012f));
        // A pointed arch: two pieces of a circle that meet.
        var half = (every - pillar) / 2;
        var r = half * 1.35f;
        const int n = 14;
        var last = MathF.Acos((r - half) / r);
        foreach (var s in new[] { -1, 1 })
        {
            Vector2 P(int i) { var a = last * i / n; return new(every / 2 + s * (r * MathF.Cos(a) - (r - half)), spring + r * MathF.Sin(a)); }
            for (var i = 0; i < n; i++)
            {
                var (a, b) = (P(i), P(i + 1));
                var (left, right) = s > 0 ? (b, a) : (a, b);
                foreach (var z in new[] { deep / 2, -deep / 2 })
                {
                    var k = m.Vertices.Count;
                    foreach (var p in new[] { left, right, new Vector2(right.X, high), new Vector2(left.X, high) }) m.Vertices.Add(new(new(p.X, p.Y, z), Z * MathF.Sign(z), p, (int)Matter.OwnC));
                    m.Indices.AddRange(z > 0 ? [k, k + 1, k + 2, k, k + 2, k + 3] : [k, k + 2, k + 1, k, k + 3, k + 2]);
                }
                // Its inner side, with a rim of longer stones.
                var way = right - left;
                m.Quad(new((a.X + b.X) / 2, (a.Y + b.Y) / 2, 0), new(way.X, way.Y, 0), Z * deep, Matter.OwnC);
                m.Quad(new((a.X + b.X) / 2, (a.Y + b.Y) / 2, 0), new(-way.X, -way.Y, 0), Z * deep, Matter.OwnC);
            }
        }
        // The wall over the pillar.
        foreach (var z in new[] { deep / 2, -deep / 2 }) m.Quad(new(0, (spring + high) / 2, z), X * pillar * MathF.Sign(z), Y * (high - spring), Matter.OwnC);
        return m;
    }

    private static Mesh Banner()
    {
        var m = new Mesh();
        const int n = 20, k = 6;
        for (var j = 0; j <= n; j++) for (var i = 0; i <= k; i++)
        {
            var (u, w) = (2f * i / k - 1, (float)j / n);
            var y = -1.05f * w * (1 - 0.12f * MathF.Abs(u)) - (w > 0.99f ? 0 : 0);
            m.Vertices.Add(new(new(u * 0.27f, y, 0.008f * MathF.Cos(u * 9)), Vector3.Normalize(new(0.25f * MathF.Sin(u * 9), 0, 1)), new(u, w), (int)Matter.OwnD));
        }
        for (var j = 0; j < n; j++) for (var i = 0; i < k; i++) { var a = j * (k + 1) + i; m.Indices.AddRange([a, a + k + 1, a + 1, a + 1, a + k + 1, a + k + 2]); }
        Both(m);
        return m.Cord([new(-0.32f, 0.005f, 0), new(0.32f, 0.005f, 0)], 0.012f, Matter.OwnF, 8);
    }

    /// <summary>It flies towards -z, and its wings are along x.</summary>
    private static Mesh Dragon()
    {
        var m = new Mesh();
        var spine = Mesh.Curve(7, new(0, 0.12f, -1.02f), new(0, 0.16f, -0.80f), new(0, 0.05f, -0.50f), new(0, 0, -0.20f), new(0, 0, 0.15f), new(0, -0.04f, 0.60f), new(0, 0.02f, 1.05f), new(0, 0.10f, 1.45f));
        for (var i = 0; i < spine.Count - 1; i++)
        {
            var u = (float)i / (spine.Count - 1);
            var r = u < 0.12f ? 0.055f : u < 0.42f ? Ease.Mix(0.055f, 0.125f, Ease.Soft((u - 0.12f) / 0.30f)) : Ease.Mix(0.125f, 0.010f, MathF.Pow((u - 0.42f) / 0.58f, 0.8f));
            m.Cord([spine[i], spine[i + 1] + (spine[i + 1] - spine[i]) * 0.3f], r, Matter.OwnE, 10);
            if (i % 2 == 0 && u > 0.08f) m.Put(Slab(Matter.OwnE, 0.012f, new(-0.05f, r * 0.8f), new(0.03f, r * 0.8f), new(0.05f, r + 0.075f * (1 - u * 0.6f))), Matrix4x4.CreateRotationY(-90 * Deg) * Matrix4x4.CreateTranslation(spine[i]));
        }
        // Head, horns and eyes.
        m.Put(Ball(Matter.OwnE, 0.075f, 14), Matrix4x4.CreateScale(0.9f, 0.8f, 1.5f) * Matrix4x4.CreateTranslation(0, 0.13f, -1.07f)).Put(Ball(Matter.OwnE, 0.045f, 12), Matrix4x4.CreateScale(0.9f, 0.7f, 1.9f) * Matrix4x4.CreateTranslation(0, 0.105f, -1.19f));
        foreach (var s in new[] { -1, 1 })
        {
            m.Cord([new(s * 0.035f, 0.17f, -1.03f), new(s * 0.06f, 0.24f, -0.94f), new(s * 0.055f, 0.27f, -0.84f)], 0.013f, Matter.OwnE, 6);
            var eye = Ball(Matter.OwnE, 0.014f, 8);
            for (var i = 0; i < eye.Vertices.Count; i++) eye.Vertices[i] = eye.Vertices[i] with { Uv = new(9, 9) };
            m.Put(eye, s * 0.055f, 0.155f, -1.12f);
            // A wing: skin between long fingers.
            Vector3[] tips = [new(s * 1.62f, 0.02f, 0.05f), new(s * 1.30f, 0, 0.52f), new(s * 0.85f, 0, 0.66f), new(s * 0.42f, 0, 0.55f), new(s * 0.08f, 0, 0.40f)];
            Vector3 root = new(s * 0.08f, 0.05f, -0.28f), wrist = new(s * 0.78f, 0.09f, -0.42f);
            var skin = new Mesh();
            for (var i = 0; i < tips.Length - 1; i++)
            {
                var (from, a, b) = (i < 3 ? wrist : root, tips[i], tips[i + 1]);
                const int n = 8;
                for (var q = 0; q < n; q++)
                {
                    Vector3 E(float w) { var p = Vector3.Lerp(a, b, w); return Vector3.Lerp(p, from, 0.20f * MathF.Sin(MathF.PI * w)); }
                    var k = skin.Vertices.Count;
                    foreach (var p in new[] { from, E(q / (float)n), E((q + 1) / (float)n) }) skin.Vertices.Add(new(p, Y, default, (int)Matter.OwnE));
                    skin.Indices.AddRange(s > 0 ? [k, k + 2, k + 1] : [k, k + 1, k + 2]);
                }
            }
            { var k = skin.Vertices.Count; foreach (var p in new[] { root, wrist, tips[3] }) skin.Vertices.Add(new(p, Y, default, (int)Matter.OwnE)); skin.Indices.AddRange(s > 0 ? [k, k + 2, k + 1] : [k, k + 1, k + 2]); }
            m.Put(Both(skin));
            m.Cord([root, Vector3.Lerp(root, wrist, 0.5f) + Y * 0.04f, wrist], 0.030f, Matter.OwnE, 7);
            foreach (var tip in tips.Take(3)) m.Cord([wrist, Vector3.Lerp(wrist, tip, 0.5f) + Y * 0.015f, tip], 0.013f, Matter.OwnE, 6);
        }
        return m;
    }
}
