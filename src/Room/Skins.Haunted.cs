using System.Numerics;

namespace VibeCast.Retro.Room;

internal static partial class Skins
{
    /// <summary>Where every game of fear begins.</summary>
    private static Skin Haunted() => One("Haunted night", "A graveyard in the fog under a full moon, with ghosts, bats, pumpkins, and an old house where somebody is still awake.", new()
    {
        Id = "haunted", Systems = [], Wall = None, Floor = new(0, 0x23261A, 0x23261A), Rug = None, Own = "Haunted",
        Sun = Vector3.Normalize(new(-0.40f, 0.72f, 0.50f)), SunColour = V(1.05f, 1.25f, 1.15f), Lamp = V(0.95f, 0.36f, 0.05f), Ceiling = default, Track = V(1.05f, 1.18f, 1.05f), Strip = V(1.05f, 0.48f, 0.10f), Exposure = 1.12f,
        Fog = V(0.034f, 0.062f, 0.050f), Thick = 0.080f, Comes = V(0.7f, 1.7f, 0.5f), Back = 0.24f, Whole = (V(1.30f, 1.60f, 3.70f), V(0.36f, 0.72f, 0.0f)),
        Small = [(V(-1.35f, 0.25f, -1.1f), V(0.7f, 0.22f, 0.03f))],
        Far = d => d.Y < 0 ? V(0.045f, 0.055f, 0.035f) : Vector3.Lerp(V(0.13f, 0.18f, 0.13f), V(0.05f, 0.05f, 0.10f), Ease.Clamp(d.Y * 2)) + V(0.5f, 0.55f, 0.34f) * MathF.Pow(Math.Max(0, Vector3.Dot(d, Vector3.Normalize(new(-0.02f, 0.3f, -1)))), 12),
        Lives = t =>
        {
            var u = Floating.Part(t / 13) * 13;
            var flash = u < 0.10f || u > 0.18f && u < 0.45f ? MathF.Exp(-Floating.Part(u * 3.7f) * 2.5f) : 0;
            return new() { Sun = 1 + 1.3f * flash, Lamp = Flicker(t, 3, 0.35f), Strip = Flicker(t, 7, 0.25f) };
        },
        Floats = f =>
        {
            // Small green lights that lead people the wrong way.
            for (var i = 0; i < 26; i++)
            {
                var a = f.Time * (0.12f + 0.10f * Floating.Chance(i, 1)) + i * 2;
                f.Add(new(-2.6f + 8 * Floating.Part(Floating.Chance(i, 2) - f.Slid / 8) + 0.5f * MathF.Sin(a), 0.25f + 1.2f * Floating.Chance(i, 3) + 0.18f * MathF.Sin(a * 1.7f), -3.2f + 2.4f * Floating.Chance(i, 4) + 0.3f * MathF.Cos(a * 1.3f)), 0.014f, new(0.45f, 1.3f, 0.35f), MathF.Pow(0.5f + 0.5f * MathF.Sin(f.Time * 1.1f + i * 2.6f), 3));
            }
            // Leaves that the wind takes along.
            for (var i = 0; i < 22; i++)
            {
                var u = Floating.Part(Floating.Chance(i, 11) + f.Time * (0.06f + 0.04f * Floating.Chance(i, 12)));
                f.Add(new(-4 + 11 * u, 0.15f + 2.0f * Floating.Chance(i, 13) - 0.6f * u + 0.10f * MathF.Sin(f.Time * 2.1f + i), -2.2f + 2.6f * Floating.Chance(i, 14)), 0.009f, new(0.42f, 0.17f, 0.04f), 0.9f * MathF.Sin(MathF.PI * u), Floating.Square, f.Time * 2.3f + i, 0.55f);
            }
        },
        Finishes = new()
        {
            [Matter.Wood] = new(0x57483C, 0.65f, Kind: 2), [Matter.DarkWood] = new(0x3A2F28, 0.70f, Kind: 2), [Matter.LampFoot] = new(0x57504A, 0.5f, 0.8f, 0), [Matter.Sign] = new(0x9A8458, 0.45f, 1), [Matter.Strip] = new(0xFFA040, 0.9f, Kind: 8),
            [Matter.TvShell] = new(0x4A4C48, 0.85f, 0, 0), [Matter.TvFront] = new(0x6A6D66, 0.80f, 0, 0), [Matter.TvTrim] = new(0x23241F, 0.7f, 0, 0), [Matter.Cloth] = new(0x4A1F3A, 0.85f, 0, 0), [Matter.ClothB] = new(0x6E5A2C, 0.9f, 0, 0),
        },
        Rack = new()
        {
            Hangs = 0,
            // None of them stands straight, and all of them creak.
            Sways = (i, t) => new(0, 0, 0, 0, 2.4f * MathF.Sin(i * 2.4f + 1), 1.5f * MathF.Sin(i * 1.9f + 0.6f) + 0.22f * MathF.Sin(t * 0.7f + i)),
            Hovers = (i, t) => new(0, 0.006f + 0.004f * MathF.Sin(t * 1.3f + i * 1.9f), 0, 0, 0, 1.4f * MathF.Sin(t * 0.8f + i * 2.7f)),
        },
        Build = ink =>
        {
            const float every = 13f;
            var f = new Fittings { Shell = Dome().Put(Ground()), Table = HauntedTable(), Tv = HauntedTv(ink), Bay = HauntedBay, BayEnd = (_, _) => new() };
            f.Props.Add(new(HauntedSeat(), At(-0.42f, 0, 1.50f), NoShadow: true));
            var chance = new Random(9);
            float Any(float a, float b) => a + (b - a) * (float)chance.NextDouble();
            void Many(Mesh m, float x, float y, float z, float yaw = 0, float size = 1, float lean = 0, Vector3 tint = default) => f.Props.Add(new(m, Matrix4x4.CreateRotationZ(lean) * At(x, y, z, yaw, size), NoShadow: true) { Every = every, Tint = tint });
            Mesh[] stones = [Grave(0), Grave(1), Grave(2)];
            for (var i = 0; i < 24; i++) Many(stones[i % 3], -3.2f + i * 0.54f + Any(-0.15f, 0.15f), -0.03f, i % 3 == 0 ? Any(-2.0f, -1.5f) : Any(-5.6f, -2.4f), Any(-14, 14), Any(0.85f, 1.2f), Any(-0.09f, 0.09f));
            Mesh[] trees = [Dead(1), Dead(2), Dead(5)];
            foreach (var (x, z, s, k) in new[] { (-2.6f, -3.0f, 1.0f, 0), (1.35f, -4.6f, 1.15f, 1), (4.6f, -3.3f, 0.95f, 2), (7.2f, -5.2f, 1.2f, 0), (9.2f, -3.4f, 1.0f, 1) }) Many(trees[k], x, -0.05f, z, Any(0, 360), s);
            // A fence with points.
            var fence = new Mesh();
            for (var i = 0; i < 9; i++) { var x = i * 0.29f; fence.Cord([new(x, 0, 0), new(x, i == 0 ? 1.12f : 0.92f, 0)], i == 0 ? 0.026f : 0.010f, Matter.OwnG, 7).Put(new Mesh().Turned(Matter.OwnG, true, true, 8, (0.022f, 0), (0.026f, 0.02f), (0.001f, 0.10f)), Upright * Matrix4x4.CreateTranslation(x, i == 0 ? 1.12f : 0.92f, 0)); }
            foreach (var y in new[] { 0.18f, 0.78f }) fence.Cord([new(0, y, 0), new(2.6f, y, 0)], 0.010f, Matter.OwnG, 6);
            f.Props.Add(new(fence, At(0, 0, -6.3f), NoShadow: true) { Every = 2.6f });
            var pumpkin = Pumpkin(Matter.OwnE);
            foreach (var (x, z, s, yaw) in new[] { (-1.55f, -1.15f, 1.25f, 14f), (-1.20f, -1.35f, 0.8f, -8f), (1.15f, -1.7f, 1.1f, -6f), (3.0f, -1.5f, 1.3f, 10f), (3.4f, -1.75f, 0.75f, -12f), (6.1f, -1.6f, 1.15f, 5f), (8.7f, -1.45f, 1.2f, -8f) }) Many(pumpkin, x, 0.115f * s, z, yaw, s);
            var sheet = new Mesh().Quad(new(0, 0.55f, 0), X * 200, Y * 1.1f, Matter.OwnSeenB, 0, 0, 1, 1);
            foreach (var (z, k) in new[] { (-6.0f, 0.1f), (-3.9f, 0.4f), (-2.3f, 0.7f), (-1.35f, 0.95f) }) f.Props.Add(new(sheet, Matrix4x4.CreateScale(1, z < -3 ? 1.7f : 1.0f, 1) * At(0, -0.03f, z), NoShadow: true) { Every = 1000, Tint = new(k, 0, 0) });
            // Ghosts float among the stones, bats fly before the moon.
            var ghost = Ghost();
            foreach (var (x, y, z, s, k) in new[] { (-1.9f, 1.15f, -2.6f, 1.0f, 0f), (0.95f, 1.55f, -3.4f, 0.9f, 1f), (3.3f, 0.95f, -2.3f, 0.95f, 0f), (5.6f, 1.25f, -3.0f, 1.1f, 1f), (8.0f, 0.90f, -2.2f, 0.85f, 0f) })
                f.Props.Add(new(ghost, At(x, y, z, 0, s), NoShadow: true) { Every = 10.4f, Tint = new(k, 0, 0), Sway = new(0.16f, 1.5f, x * 2, 4), Moves = t => Matrix4x4.CreateRotationZ(0.13f * MathF.Sin(t * 0.7f + x)) * Matrix4x4.CreateRotationY(0.5f * MathF.Sin(t * 0.31f + x)) * Matrix4x4.CreateTranslation(0.55f * MathF.Sin(t * 0.27f + x), 0.16f * MathF.Sin(t * 0.9f + x * 2), 0.25f * MathF.Cos(t * 0.21f + x)) });
            var bat = Bat();
            for (var i = 0; i < 11; i++)
            {
                var (k, from, y, z, speed) = (i, Any(0, 16), Any(1.9f, 3.4f), Any(-7.5f, -4f), Any(0.8f, 1.5f) * (i % 3 == 0 ? -1 : 1));
                f.Props.Add(new(bat, Matrix4x4.Identity, NoShadow: true) { Every = 16, Sway = new(1.5f, Any(13, 18), i, 5), Moves = t => Matrix4x4.CreateScale(0.9f) * Matrix4x4.CreateRotationY(speed > 0 ? -MathF.PI / 2 : MathF.PI / 2) * Matrix4x4.CreateRotationX(0.3f * MathF.Sin(t * 1.1f + k)) * Matrix4x4.CreateTranslation(from + speed * t + 0.3f * MathF.Sin(t * 0.9f + k), y + 0.35f * MathF.Sin(t * 1.3f + k * 2) + 0.12f * MathF.Sin(t * 3.7f + k), z) });
            }
            f.Lamp = new Mesh().Put(new Mesh().Turned(Matter.LampFoot, true, true, 30, (0.10f, 0), (0.105f, 0.008f), (0.09f, 0.012f)), Upright);
            f.Props.Add(new(pumpkin, At(-0.80f, Top + 0.125f, -0.47f, 8, 0.98f)));
            return f;
        },
    });

    private static Mesh Grave(int kind)
    {
        const float w = 0.19f;
        if (kind == 2)
        {
            var cross = Box(Matter.OwnC, 0, 0.40f, 0, 0.10f, 0.80f, 0.08f, 0.012f).Put(Box(Matter.OwnC, 0, 0.56f, 0, 0.40f, 0.10f, 0.08f, 0.012f)).Put(Box(Matter.OwnC, 0, 0.05f, 0, 0.32f, 0.12f, 0.22f, 0.015f));
            return cross.Put(new Mesh().Cord([.. Enumerable.Range(0, 25).Select(i => { var (s, c) = MathF.SinCos(MathF.Tau * i / 24); return new Vector3(c * 0.13f, 0.56f + s * 0.13f, 0); })], 0.018f, Matter.OwnC, 8));
        }
        var line = new List<Vector2> { new(-w, 0), new(w, 0) };
        if (kind == 0) line.AddRange(Enumerable.Range(0, 13).Select(i => { var (s, c) = MathF.SinCos(MathF.PI * i / 12); return new Vector2(c * w, 0.42f + s * w); }));
        else line.AddRange([new(w, 0.50f), new(w * 0.72f, 0.50f), new(w * 0.60f, 0.60f), new(0, 0.68f), new(-w * 0.60f, 0.60f), new(-w * 0.72f, 0.50f), new(-w, 0.50f)]);
        return Slab(Matter.OwnC, 0.085f, [.. line]).Put(Box(Matter.OwnC, 0, 0.04f, 0, 0.48f, 0.10f, 0.20f, 0.015f));
    }

    private static Mesh Dead(int seed)
    {
        var m = new Mesh();
        var chance = new Random(seed);
        float Any(float a, float b) => a + (b - a) * (float)chance.NextDouble();
        void Grow(Vector3 from, Vector3 way, float length, float thick, int more)
        {
            var bend = new Vector3(Any(-0.35f, 0.35f), Any(-0.1f, 0.25f), Any(-0.35f, 0.35f));
            var mid = from + way * length * 0.5f + bend * length * 0.16f;
            var to = from + Vector3.Normalize(way + bend) * length;
            var line = Mesh.Curve(3, from, mid, to);
            for (var i = 0; i < line.Count - 1; i++) m.Cord([line[i], line[i + 1] + (line[i + 1] - line[i]) * 0.15f], Ease.Mix(thick, thick * 0.66f, (float)i / line.Count), Matter.OwnD, more > 3 ? 10 : 5);
            if (more == 0) return;
            for (var i = 0; i < (more > 3 ? 4 : more > 1 ? 3 : 2); i++) Grow(Vector3.Lerp(mid, to, i == 0 ? 1 : Any(0.2f, 1)), Vector3.Normalize(way * 0.75f + new Vector3(Any(-1, 1), Any(-0.25f, 0.75f), Any(-1, 1))), length * Any(0.58f, 0.78f), thick * 0.60f, more - 1);
        }
        Grow(default, Vector3.Normalize(new(Any(-0.2f, 0.2f), 1, 0)), 1.05f, 0.105f, 5);
        for (var i = 0; i < 5; i++) { var a = i * 1.26f; m.Cord([new(0, 0.18f, 0), new(MathF.Cos(a) * 0.14f, 0.07f, MathF.Sin(a) * 0.14f), new(MathF.Cos(a) * 0.32f, -0.03f, MathF.Sin(a) * 0.32f)], 0.045f, Matter.OwnD, 7); }
        return m;
    }

    private static Mesh Pumpkin(Matter of)
    {
        var m = Ball(of, 0.145f, 66, 0.80f).Bend(p => { var a = MathF.Atan2(p.X, p.Z); var r = 1 - 0.060f * MathF.Pow(MathF.Abs(MathF.Cos(a * 5.5f)), 6); var top = Ease.Clamp((MathF.Abs(p.Y) / 0.116f - 0.75f) * 4); return new(p.X * r, p.Y * (1 - 0.20f * top), p.Z * r); });
        return m.Put(new Mesh().Cord([new(0, 0.085f, 0), new(0.006f, 0.125f, 0), new(0.030f, 0.150f, 0.006f)], 0.013f, Matter.OwnD, 8));
    }

    private static Mesh Ghost()
    {
        var m = new Mesh();
        const int n = 40, k = 24;
        // A cloth over nothing: round above, with folds that get deeper below.
        for (var j = 0; j <= k; j++) for (var i = 0; i <= n; i++)
        {
            var (u, a) = ((float)j / k, MathF.Tau * i / n);
            var r = u < 0.25f ? 0.15f * MathF.Sin(MathF.PI / 2 * u / 0.25f) : 0.15f + 0.09f * (u - 0.25f) / 0.75f;
            var y = u < 0.25f ? 0.12f + 0.16f * MathF.Cos(MathF.PI / 2 * u / 0.25f) : 0.12f - 0.66f * (u - 0.25f) / 0.75f;
            var fold = 1 + 0.17f * Ease.Clamp((u - 0.3f) / 0.7f) * MathF.Sin(a * 7);
            var (s, c) = MathF.SinCos(a);
            m.Vertices.Add(new(new(c * r * fold, y - (u > 0.9f ? 0.04f * MathF.Sin(a * 7 + 1) : 0), s * r * fold), Vector3.Normalize(new(c - 0.6f * Ease.Clamp(u * 2 - 0.6f) * MathF.Cos(a * 7) * -s, u < 0.25f ? 1.2f * (0.25f - u) * 4 : 0.05f, s - 0.6f * Ease.Clamp(u * 2 - 0.6f) * MathF.Cos(a * 7) * c)), new(a, u), (int)Matter.OwnSeen));
        }
        for (var j = 0; j < k; j++) for (var i = 0; i < n; i++) { var a = j * (n + 1) + i; m.Indices.AddRange([a, a + 1, a + n + 1, a + 1, a + n + 2, a + n + 1]); }
        return m;
    }

    private static Mesh Bat()
    {
        var m = new Mesh().Put(Ball(Matter.OwnF, 0.035f, 10), Matrix4x4.CreateScale(0.8f, 0.8f, 1.5f));
        m.Put(Ball(Matter.OwnF, 0.024f, 10), 0, 0.012f, -0.055f);
        var skin = new Mesh();
        foreach (var s in new[] { -1, 1 })
        {
            m.Cord([new(s * 0.012f, 0.028f, -0.055f), new(s * 0.018f, 0.055f, -0.050f)], 0.006f, Matter.OwnF, 5);
            Vector3[] p = [new(s * 0.01f, 0, -0.03f), new(s * 0.10f, 0, -0.075f), new(s * 0.24f, 0, -0.02f), new(s * 0.205f, 0, 0.055f), new(s * 0.165f, 0, 0.020f), new(s * 0.12f, 0, 0.070f), new(s * 0.08f, 0, 0.030f), new(s * 0.03f, 0, 0.055f)];
            for (var i = 1; i < p.Length - 1; i++) { var k = skin.Vertices.Count; foreach (var q in new[] { p[1], p[i == 1 ? 2 : i], p[i + 1] }) skin.Vertices.Add(new(q, Y, default, (int)Matter.OwnF)); skin.Indices.AddRange(s > 0 ? [k, k + 2, k + 1] : [k, k + 1, k + 2]); }
            { var k = skin.Vertices.Count; foreach (var q in new[] { p[0], p[1], p[7] }) skin.Vertices.Add(new(q, Y, default, (int)Matter.OwnF)); skin.Indices.AddRange(s > 0 ? [k, k + 2, k + 1] : [k, k + 1, k + 2]); }
        }
        return m.Put(Both(skin));
    }
}
