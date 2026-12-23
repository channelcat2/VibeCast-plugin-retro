using System.Numerics;

namespace VibeCast.Retro.Room;

internal static partial class Skins
{
    /// <summary>The level under water that everybody was afraid of. Here nobody runs out of air.</summary>
    private static Skin Sea() => One("Under the sea", "Light that falls through the waves, kelp, schools of fish, jellyfish, a sunken town, and a whale once in a while.", new()
    {
        Id = "sea", Systems = [], Wall = None, Floor = new(0, 0x8C7B52, 0x8C7B52), Rug = None, Own = "Sea",
        Sun = Vector3.Normalize(new(-0.30f, 0.88f, 0.36f)), SunColour = V(1.5f, 2.35f, 2.15f), Lamp = V(0.62f, 0.40f, 0.12f), Ceiling = default, Track = V(0.90f, 1.35f, 1.35f), Strip = V(0.42f, 1.10f, 0.98f), Exposure = 1.05f, Gobo = (1, 0.80f),
        Fog = V(0.006f, 0.118f, 0.195f), Thick = 0.115f, Comes = V(0.35f, 1.5f, 1.5f), Back = 0.24f, Whole = (V(1.30f, 1.60f, 3.70f), V(0.36f, 0.72f, 0.0f)),
        Far = d => d.Y < 0 ? V(0.05f, 0.12f, 0.13f) : Vector3.Lerp(V(0.02f, 0.16f, 0.24f), V(0.20f, 0.85f, 0.90f), Ease.Clamp(d.Y * 1.3f)),
        Lives = t => new() { Lamp = 0.9f + 0.1f * MathF.Sin(t * 1.3f), Moving = new(-0.80f, 0.86f, -0.30f), MovingColour = V(0.30f, 0.19f, 0.05f) * Chest(t) },
        Floats = f =>
        {
            // Bubbles in rows, that wobble as they rise, and what floats in every sea.
            for (var i = 0; i < 90; i++)
            {
                var (k, u) = (i % 6, Floating.Part(Floating.Chance(i, 1) + f.Time * (0.10f + 0.05f * Floating.Chance(i, 2))));
                var x = -2.4f + 9 * Floating.Part(Floating.Chance(k, 3) - f.Slid / 9) + 0.05f * MathF.Sin(f.Time * 3 + i) * (0.3f + u) + 0.10f * (Floating.Chance(i, 5) - 0.5f);
                f.Add(new(x, 0.02f + 3.2f * u, -1.2f - 2.0f * Floating.Chance(k, 4)), (0.007f + 0.016f * Floating.Chance(i, 6)) * (0.6f + 0.6f * u), new(0.65f, 1.2f, 1.2f), 0.9f * MathF.Min(1, u * 12) * MathF.Min(1, (1 - u) * 5), Floating.Ring);
            }
            var open = Chest(f.Time);
            for (var i = 0; i < 14; i++)
            {
                var u = Floating.Part(Floating.Chance(i, 11) + f.Time * 0.24f);
                f.Add(new(-0.80f + 0.12f * (Floating.Chance(i, 12) - 0.5f) + 0.02f * MathF.Sin(f.Time * 4 + i) - 0, Top + 0.12f + 1.1f * u, -0.42f), 0.004f + 0.008f * Floating.Chance(i, 13), new(0.8f, 1.2f, 1.0f), open * MathF.Sin(MathF.PI * u), Floating.Ring);
            }
            for (var i = 0; i < 130; i++)
                f.Add(new(-2.5f + 7 * Floating.Part(Floating.Chance(i, 21) + 0.006f * f.Time - f.Slid / 7), 0.1f + 2.2f * Floating.Chance(i, 22) + 0.06f * MathF.Sin(f.Time * 0.4f + i), -2.6f + 4 * Floating.Chance(i, 23)), 0.0022f + 0.0025f * Floating.Chance(i, 24), new(0.5f, 0.9f, 0.85f), 0.30f + 0.25f * MathF.Sin(f.Time * 0.7f + i * 2));
        },
        Finishes = new()
        {
            [Matter.Gold] = new(0xD8A84C, 0.30f, 0.45f, 0), [Matter.White] = new(0x85877A, 0.60f, 0, 0),
            [Matter.Wood] = new(0x6D6A50, 0.70f, Kind: 2), [Matter.DarkWood] = new(0x3E4638, 0.75f, Kind: 2), [Matter.LampFoot] = new(0xC79A48, 0.35f, 1, 0), [Matter.Sign] = new(0xC79A48, 0.35f, 1), [Matter.Strip] = new(0x9BFFEA, 0.9f, Kind: 8),
            [Matter.TvShell] = new(0xA06C2C, 0.40f, 0.4f, 0), [Matter.TvFront] = new(0xC8963E, 0.32f, 0.4f, 0), [Matter.TvTrim] = new(0x4A3A22, 0.45f, 0.9f, 0), [Matter.Pink] = Shiny(0xF2B8BE, 0.22f, 0.7f), [Matter.Cream] = Shiny(0xEADBC4, 0.42f, 0.3f), [Matter.Cloth] = new(0x2F8A8C, 0.85f, 0, 0), [Matter.ClothB] = new(0xE58A5C, 0.85f, 0, 0),
        },
        Rack = new() { Hangs = 2.6f, Sways = (i, t) => new(0.006f * MathF.Sin(t * 0.43f + i * 2.1f), 0, 0.010f * MathF.Sin(t * 0.31f + i * 1.3f), 0, 1.3f * MathF.Sin(t * 0.37f + i * 1.9f), 0.55f * MathF.Sin(t * 0.52f + i * 2.7f)) },
        Build = ink =>
        {
            var f = new Fittings { Shell = Dome().Put(Ground()), Table = SeaTable(), Tv = SeaTv(ink), Bay = SeaBay, BayEnd = (_, _) => new() };
            f.Props.Add(new(SeaSeat(), At(-0.42f, 0, 1.50f), NoShadow: true));
            var chance = new Random(5);
            float Any(float a, float b) => a + (b - a) * (float)chance.NextDouble();
            void Many(Mesh m, float x, float y, float z, float every, Vector3 tint, float yaw = 0, float size = 1, Vector4 sway = default) => f.Props.Add(new(m, At(x, y, z, yaw, size), NoShadow: true) { Every = every, Tint = tint, Sway = sway });
            // Kelp in groups, near and far.
            var kelp = new[] { Kelp(1), Kelp(2), Kelp(3) };
            for (var i = 0; i < 26; i++)
            {
                var z = i < 8 ? Any(-2.4f, -1.5f) : Any(-7.5f, -2.8f);
                Many(kelp[i % 3], Any(-3, 9), 0, z, 12, default, Any(0, 360), Any(0.75f, 1.25f), new(0.055f, Any(0.55f, 0.8f), i * 1.3f, 1));
            }
            var corals = new[] { Coral(1), Coral(2), Coral(4) };
            Vector3[] colours = [V(0.95f, 0.18f, 0.22f), V(0.95f, 0.42f, 0.10f), V(0.62f, 0.16f, 0.72f), V(0.95f, 0.30f, 0.52f), V(0.80f, 0.65f, 0.16f)];
            for (var i = 0; i < 16; i++) Many(corals[i % 3], -2.6f + i * 0.75f + Any(-0.2f, 0.2f), 0, Any(-2.5f, -1.15f), 12, colours[i % 5], Any(0, 360), Any(0.55f, 1.15f));
            var rocks = new[] { Rock(1), Rock(2) };
            for (var i = 0; i < 12; i++) Many(rocks[i % 2], Any(-3, 9), -0.05f, Any(-6, -1.6f), 12, V(0.13f, 0.16f, 0.15f), Any(0, 360), Any(0.35f, 1.3f));
            // What is left of a town.
            var column = Column(2.7f);
            var stump = Column(1.1f);
            foreach (var (x, z, whole) in new[] { (-1.75f, -3.6f, true), (0.15f, -3.9f, true), (2.2f, -3.7f, false), (4.4f, -3.4f, true), (6.6f, -4.1f, false), (8.6f, -3.6f, true) }) Many(whole ? column : stump, x, -0.05f, z, 12, default);
            f.Props.Add(new(Box(Matter.OwnF, 0, 0, 0, 2.5f, 0.24f, 0.55f, 0.02f), Matrix4x4.CreateRotationZ(-0.03f) * At(-0.80f, 2.78f, -3.75f, -9), NoShadow: true) { Every = 12 });
            f.Props.Add(new(column, Matrix4x4.CreateRotationZ(1.45f) * At(3.6f, 0.18f, -2.9f, 25), NoShadow: true) { Every = 12 });
            // Fish. Those of one school swim close to each other, and all of them go up and down a little.
            var fish = Fish();
            foreach (var (count, tint, size, speed, y, z, every, spread) in new[] { (14, V(1.0f, 0.24f, 0.03f), 0.15f, 0.26f, 1.05f, -1.7f, 9f, 0.75f), (22, V(0.05f, 0.22f, 0.85f), 0.12f, -0.34f, 1.75f, -2.6f, 11f, 0.9f), (18, V(0.85f, 0.70f, 0.10f), 0.10f, 0.42f, 0.55f, -2.2f, 13f, 0.7f), (12, V(0.70f, 0.72f, 0.78f), 0.26f, -0.22f, 2.1f, -5.0f, 17f, 1.8f) })
                for (var i = 0; i < count; i++)
                {
                    var (dx, dy, dz, at, own) = (Any(-1, 1) * spread, Any(-0.42f, 0.42f) * spread, Any(-0.4f, 0.4f) * spread, Any(0, 6.28f), Any(0.8f, 1.2f));
                    var from = size * 40;
                    f.Props.Add(new(fish, Matrix4x4.Identity, NoShadow: true)
                    {
                        Every = every, Tint = tint, Sway = new(0.22f, Any(7, 10), at, 2),
                        Moves = t => Matrix4x4.CreateScale(size * own) * Matrix4x4.CreateRotationZ(0.16f * MathF.Cos(t * 0.6f + at)) * Matrix4x4.CreateRotationY((speed < 0 ? MathF.PI : 0) + 0.15f * MathF.Sin(t * 0.5f + at))
                            * Matrix4x4.CreateTranslation(from + dx + speed * t + 0.10f * MathF.Sin(t * 0.7f + at * 3), y + dy + 0.10f * MathF.Sin(t * 0.6f + at) * MathF.Sign(speed), z + dz),
                    });
                }
            var jelly = Jelly();
            foreach (var (x, y, z, size, tint) in new[] { (-1.35f, 1.62f, -1.9f, 1.0f, V(1.0f, 0.35f, 0.85f)), (0.72f, 1.78f, -2.4f, 0.8f, V(0.45f, 0.65f, 1.3f)), (3.1f, 1.25f, -1.9f, 0.9f, V(1.1f, 0.55f, 0.35f)), (5.2f, 0.85f, -2.2f, 1.1f, V(0.95f, 0.35f, 1.0f)), (7.1f, 1.5f, -3.0f, 1.3f, V(0.40f, 0.85f, 1.1f)) })
                f.Props.Add(new(jelly, At(x, y, z, 0, size), NoShadow: true) { Every = 9.4f, Tint = tint, Sway = new(0.13f, 1.7f + x * 0.03f, x * 2, 3), Moves = t => Matrix4x4.CreateRotationZ(0.12f * MathF.Sin(t * 0.3f + x)) * Matrix4x4.CreateTranslation(0.25f * MathF.Sin(t * 0.11f + x), 0.22f * MathF.Sin(t * 0.23f + x * 2) + 0.03f * MathF.Sin(t * 1.7f + x * 2), 0) });
            var shaft = new Mesh().Quad(new(0, 1.9f, 0), X * 0.9f, new(-1.1f, 4.4f, 0), Matter.OwnSeenB, 0, 0, 1, 1);
            for (var i = 0; i < 5; i++) Many(shaft, i * 1.6f - 1.2f, 0, -1.6f - 0.55f * (i % 3), 8, default, 0, 1 + 0.4f * (i % 2));
            // A chest that opens by itself, in the place of the lamp.
            const float w = 0.20f, h = 0.085f, deep = 0.13f;
            f.Lamp = Box(Matter.DarkWood, 0, h / 2, 0, w, h, deep, 0.004f).Put(Mound(w - 0.024f, deep - 0.024f), 0, h - 0.004f, 0);
            foreach (var s in new[] { -0.075f, 0.075f }) f.Lamp.Put(Box(Matter.LampFoot, s, h / 2, 0, 0.016f, h + 0.004f, deep + 0.005f, 0.001f));
            f.Lamp.Put(Box(Matter.LampFoot, 0, h - 0.020f, deep / 2 + 0.003f, 0.030f, 0.034f, 0.008f, 0.002f));
            var lid = new Mesh();
            var line = Enumerable.Range(0, 13).Select(i => { var (s, c) = MathF.SinCos(MathF.PI * i / 12); return new Vector2(c * deep / 2, s * 0.055f); }).ToArray();
            lid.Put(Slab(Matter.DarkWood, w, line), Matrix4x4.CreateRotationY(-90 * Deg));
            foreach (var s in new[] { -0.075f, 0.075f }) lid.Put(Slab(Matter.LampFoot, 0.016f, [.. line.Select(p => p * 1.03f)]), Matrix4x4.CreateRotationY(-90 * Deg) * Matrix4x4.CreateTranslation(s, 0, 0));
            f.Props.Add(new(lid, At(-0.80f, Top + h, -0.47f - deep / 2)) { Moves = t => Matrix4x4.CreateTranslation(0, 0, deep / 2) * Matrix4x4.CreateRotationX(-(0.35f + 0.95f * Chest(t))) });
            return f;
        },
    });

    /// <summary>How far the chest is open: it takes a breath now and then.</summary>
    private static float Chest(float t) { var u = Floating.Part(t / 9); return Ease.Soft(u, 0.05f, 0.18f) - Ease.Soft(u, 0.62f, 0.72f); }

    private static Mesh Mound(float w, float d)
    {
        var m = new Mesh();
        const int n = 12;
        for (var j = 0; j <= n; j++) for (var i = 0; i <= n; i++)
        {
            var (x, z) = (2f * i / n - 1, 2f * j / n - 1);
            var y = 0.030f * (1 - x * x) * (1 - z * z) + 0.003f * MathF.Sin(i * 7.1f + j * 3.3f);
            m.Vertices.Add(new(new(x * w / 2, y, z * d / 2), Vector3.Normalize(new(x * 0.5f, 1, z * 0.7f)), new(i, j), (int)Matter.OwnG));
        }
        for (var j = 0; j < n; j++) for (var i = 0; i < n; i++) { var a = j * (n + 1) + i; m.Indices.AddRange([a, a + n + 1, a + 1, a + 1, a + n + 1, a + n + 2]); }
        return m;
    }

    private static Mesh Kelp(int seed)
    {
        var m = new Mesh();
        var chance = new Random(seed);
        float Any(float a, float b) => a + (b - a) * (float)chance.NextDouble();
        for (var s = 0; s < 5; s++)
        {
            var (x, z, high) = (Any(-0.18f, 0.18f), Any(-0.15f, 0.15f), Any(1.3f, 2.9f));
            var stem = Enumerable.Range(0, 22).Select(i => { var u = i / 21f; return new Vector3(x + 0.05f * MathF.Sin(u * 9 + s), u * high, z + 0.04f * MathF.Cos(u * 7 + s)); }).ToList();
            m.Put(Blade(stem, _ => 0.006f, X, Matter.OwnC));
            for (var i = 2; i < 22; i++)
            {
                var turn = i * 2.2f + s;
                var way = new Vector3(MathF.Cos(turn), 0.55f, MathF.Sin(turn) * 0.6f);
                var length = 0.24f * MathF.Sin(MathF.PI * (0.18f + 0.75f * i / 21f)) + 0.06f;
                m.Put(Blade([.. Enumerable.Range(0, 6).Select(k => { var u = k / 5f; return stem[i] + way * length * u + Y * (0.02f * MathF.Sin(u * 8) - 0.05f * u * u); })], u => 0.022f * MathF.Sin(MathF.PI * MathF.Min(1, 0.12f + 0.9f * u)) + 0.001f, Vector3.Cross(way, Y), Matter.OwnC));
            }
        }
        return m;
    }

    private static Mesh Coral(int seed)
    {
        var m = new Mesh();
        var chance = new Random(seed);
        float Any(float a, float b) => a + (b - a) * (float)chance.NextDouble();
        void Grow(Vector3 from, Vector3 way, float length, float thick, int more)
        {
            var to = from + way * length;
            m.Cord([from, from + way * length * 0.5f + new Vector3(Any(-0.01f, 0.01f), 0, Any(-0.01f, 0.01f)), to], thick, Matter.OwnD, 7);
            m.Put(Ball(Matter.OwnD, thick * 1.12f, 8), to.X, to.Y, to.Z);
            if (more == 0) return;
            for (var i = 0; i < (more > 2 ? 3 : 2); i++) Grow(to, Vector3.Normalize(way + new Vector3(Any(-0.8f, 0.8f), Any(0.0f, 0.5f), Any(-0.6f, 0.6f))), length * 0.78f, thick * 0.76f, more - 1);
        }
        for (var i = 0; i < 3; i++) Grow(new(Any(-0.03f, 0.03f), -0.02f, Any(-0.03f, 0.03f)), Vector3.Normalize(new(Any(-0.7f, 0.7f), 1, Any(-0.5f, 0.5f))), 0.13f, 0.020f, 3);
        return m;
    }

    private static Mesh Rock(int seed, Matter of = Matter.OwnD)
    {
        var m = Ball(of, 0.5f, 28, 0.62f);
        var (a, b) = (seed * 1.7f, seed * 2.9f);
        return m.Bend(p => p * (1 + 0.22f * MathF.Sin(p.X * 7 + a) * MathF.Cos(p.Z * 6 + b) + 0.13f * MathF.Sin(p.Y * 13 + p.X * 9 + b) + 0.06f * MathF.Sin(p.Z * 21 + p.Y * 17 + a)));
    }

    private static Mesh Column(float high)
    {
        // Twenty flutes.
        Vector2[] Round(float r) => [.. Enumerable.Range(0, 80).Select(i => { var a = MathF.Tau * i / 80; var k = r * (1 - 0.055f * MathF.Pow(MathF.Abs(MathF.Sin(a * 10)), 0.6f)); return new Vector2(MathF.Cos(a) * k, MathF.Sin(a) * k); })];
        var m = new Mesh().Put(new Mesh().Skin([(Round(0.155f), 0.12f), (Round(0.150f), high * 0.5f), (Round(0.130f), high - 0.16f)], Matter.OwnF, true, true), Upright);
        m.Put(Box(Matter.OwnF, 0, 0.05f, 0, 0.42f, 0.10f, 0.42f, 0.012f)).Put(new Mesh().Turned(Matter.OwnF, true, true, 40, (0.19f, 0.10f), (0.20f, 0.12f), (0.19f, 0.15f), (0.16f, 0.16f)), Upright);
        if (high > 2) m.Put(new Mesh().Turned(Matter.OwnF, true, true, 40, (0.135f, high - 0.17f), (0.20f, high - 0.07f), (0.20f, high - 0.05f)), Upright).Put(Box(Matter.OwnF, 0, high - 0.02f, 0, 0.42f, 0.07f, 0.42f, 0.010f));
        return m;
    }

    private static Mesh Fish()
    {
        var m = new Mesh();
        // High and narrow, from the mouth to the root of the tail.
        const int n = 16, k = 18;
        for (var j = 0; j <= n; j++)
        {
            var u = (float)j / n;
            var (x, h) = (0.5f - 0.80f * u, 0.235f * MathF.Pow(MathF.Sin(MathF.PI * MathF.Min(1, 0.03f + 0.91f * MathF.Pow(u, 0.72f))), 0.85f) + 0.012f);
            for (var i = 0; i <= k; i++)
            {
                var (s, c) = MathF.SinCos(MathF.Tau * i / k);
                m.Vertices.Add(new(new(x, s * h, c * h * 0.42f), Vector3.Normalize(new(0.35f * (0.4f - u), s, c * 1.8f)), new(u, (float)i / k), (int)Matter.OwnE));
            }
        }
        for (var j = 0; j < n; j++) for (var i = 0; i < k; i++) { var a = j * (k + 1) + i; m.Indices.AddRange([a, a + k + 2, a + k + 1, a, a + 1, a + k + 2]); }
        void Fin(params Vector2[] line)
        {
            var f = new Mesh();
            f.Fill(line, 0, true, Matter.OwnE);
            m.Put(Both(f));
        }
        Fin(new(-0.28f, 0), new(-0.50f, -0.20f), new(-0.44f, 0), new(-0.50f, 0.20f));
        Fin(new(-0.16f, 0.13f), new(0.20f, 0.20f), new(0.02f, 0.33f), new(-0.17f, 0.27f));
        Fin(new(0.10f, -0.19f), new(-0.12f, -0.15f), new(-0.17f, -0.28f), new(-0.02f, -0.27f));
        return m;
    }

    private static Mesh Jelly()
    {
        var m = new Mesh();
        const int n = 32;
        (float R, float Y)[] line = [(0.002f, 0.115f), (0.05f, 0.108f), (0.095f, 0.080f), (0.122f, 0.040f), (0.130f, 0.0f), (0.122f, -0.018f), (0.105f, -0.010f), (0.08f, 0.03f), (0.03f, 0.055f)];
        for (var j = 0; j < line.Length; j++) for (var i = 0; i <= n; i++)
        {
            var (s, c) = MathF.SinCos(MathF.Tau * i / n);
            var (a, b) = (line[Math.Max(0, j - 1)], line[Math.Min(line.Length - 1, j + 1)]);
            var out_ = Vector2.Normalize(new(a.Y - b.Y, b.R - a.R));
            m.Vertices.Add(new(new(c * line[j].R, line[j].Y, s * line[j].R), new(c * out_.X, out_.Y, s * out_.X), new((float)i / n, (float)j / line.Length), (int)Matter.OwnSeen));
        }
        for (var j = 0; j < line.Length - 1; j++) for (var i = 0; i < n; i++) { var a = j * (n + 1) + i; m.Indices.AddRange([a, a + 1, a + n + 1, a + 1, a + n + 2, a + n + 1]); }
        for (var i = 0; i < 18; i++)
        {
            var (s, c) = MathF.SinCos(MathF.Tau * i / 18);
            var (r, down) = (i % 3 == 0 ? 0.035f : 0.118f, i % 3 == 0 ? 0.34f : 0.55f + 0.12f * MathF.Sin(i * 5));
            m.Cord([.. Enumerable.Range(0, 12).Select(k => { var u = k / 11f; return new Vector3(c * r * (1 - 0.4f * u) + 0.012f * MathF.Sin(u * 12 + i), -down * u, s * r * (1 - 0.4f * u) + 0.012f * MathF.Cos(u * 10 + i)); })], i % 3 == 0 ? 0.0065f : 0.0022f, Matter.OwnSeen, 5);
        }
        return m;
    }
}
