using System.Numerics;

namespace VibeCast.Retro.Room;

// The furniture of Under the sea, Dragon's keep, Pixel land and Haunted night.
internal static partial class Skins
{
    // ---- Under the sea: a slab on old columns, a helmet, an open shell, and boards that hang on ropes ----

    /// <summary>One half of a scallop, open to +z. It stands on its hinge, and is this wide and high.</summary>
    private static Mesh Scallop(Matter outside, Matter inside, float wide, float high, float deep)
    {
        var m = new Mesh();
        const int n = 72, k = 16;
        foreach (var back in new[] { true, false })
        {
            var half = new Mesh();
            Vector3 P(float a, float u)
            {
                // Ribs run from the hinge to the edge, and get deeper on their way.
                var t = -1.32f + 2.64f * a;
                var rib = MathF.Abs(MathF.Sin(a * MathF.PI * 11));
                var r = u * (0.90f + 0.10f * rib * u) * (1 - 0.10f * t * t / 1.75f);
                var bowl = deep * MathF.Pow(MathF.Max(0, 1 - u * u), 0.5f) * MathF.Min(1, u * 4 + 0.15f);
                return new(MathF.Sin(t) * r * wide / 2, MathF.Cos(t) * r * high, -bowl - 0.022f * rib * u * (back ? 1 : 0.8f) - (back ? 0.022f : 0));
            }
            for (var j = 0; j <= k; j++) for (var i = 0; i <= n; i++)
            {
                var (a, u) = ((float)i / n, 0.04f + 0.96f * j / k);
                var at = P(a, u);
                var normal = Vector3.Cross(P(a + 0.004f, u) - P(a - 0.004f, u), P(a, u + 0.01f) - P(a, u - 0.01f));
                normal = normal.LengthSquared() < 1e-14f ? Z : Vector3.Normalize(normal);
                half.Vertices.Add(new(at, back ? -normal : normal, new(a, u), (int)(back ? outside : inside)));
            }
            for (var j = 0; j < k; j++) for (var i = 0; i < n; i++) { var q = j * (n + 1) + i; half.Indices.AddRange(back ? [q, q + n + 1, q + 1, q + 1, q + n + 1, q + n + 2] : [q, q + 1, q + n + 1, q + 1, q + n + 2, q + n + 1]); }
            m.Put(half);
        }
        return m;
    }
    private static Mesh SeaTable()
    {
        const float mid = -0.15f;
        var m = new Mesh();
        // A slab that broke off somewhere: its edge is not straight.
        var chance = new Random(12);
        var line = Loop(4, [.. Enumerable.Range(0, 16).Select(i => { var (s, c) = MathF.SinCos(MathF.Tau * i / 16); var p = new Vector2(MathF.Sign(c) * MathF.Pow(MathF.Abs(c), 0.35f) * 0.92f, MathF.Sign(s) * MathF.Pow(MathF.Abs(s), 0.35f) * 0.45f); return p * (1 - 0.035f * (float)chance.NextDouble()); })]);
        m.Put(new Mesh().Plate(line, 0.070f, 0.016f, Matter.White, 3), Upright * Matrix4x4.CreateTranslation(mid, Top - 0.035f, -0.325f));
        // It lies on two stumps of columns, one of them not quite whole.
        foreach (var (x, r) in new[] { (mid - 0.58f, 0.17f), (mid + 0.58f, 0.17f) })
        {
            m.Put(Box(Matter.OwnF, x, 0.03f, -0.33f, 0.46f, 0.07f, 0.46f, 0.010f)).Put(Box(Matter.OwnF, x, Top - 0.095f, -0.33f, 0.44f, 0.05f, 0.44f, 0.010f));
            m.Put(Pole(Matter.OwnF, x, -0.33f, 40, (r + 0.03f, 0.065f), (r + 0.035f, 0.085f), (r, 0.11f), (r - 0.012f, 0.25f), (r - 0.010f, 0.36f), (r + 0.03f, 0.395f), (r + 0.03f, 0.405f)));
            for (var i = 0; i < 16; i++) { var (s, c) = MathF.SinCos(MathF.Tau * i / 16); m.Put(new Mesh().Cord([new(c * r, 0.115f, s * r), new(c * (r - 0.006f), 0.365f, s * (r - 0.006f))], 0.011f, Matter.OwnF, 6), x, 0, -0.33f); }
        }
        // Shells and a starfish found their way there.
        m.Put(Scallop(Matter.Cream, Matter.Pink, 0.13f, 0.12f, 0.030f), Matrix4x4.CreateRotationX(-64 * Deg) * Matrix4x4.CreateRotationY(0.5f) * Matrix4x4.CreateTranslation(mid - 0.70f, Top + 0.006f, 0.02f));
        m.Put(Scallop(Matter.Orange, Matter.Cream, 0.085f, 0.08f, 0.020f), Matrix4x4.CreateRotationX(-70 * Deg) * Matrix4x4.CreateRotationY(-0.7f) * Matrix4x4.CreateTranslation(mid + 0.80f, Top + 0.005f, -0.06f));
        var star = new List<Vector2>();
        for (var i = 0; i < 10; i++) { var (s, c) = MathF.SinCos(MathF.Tau * i / 10 + 0.4f); star.Add(new Vector2(c, s) * (i % 2 == 0 ? 0.062f : 0.026f)); }
        return m.Put(new Mesh().Plate(Loop(4, [.. star]), 0.016f, 0.007f, Matter.Orange, 3), Upright * Matrix4x4.CreateTranslation(mid + 0.62f, Top + 0.008f, 0.03f));
    }
    private static Mesh SeaTv(Ink ink)
    {
        // The helmet of a diver: round, of brass, with bolts, and a bar over the top.
        var face = Face(p => { var a = MathF.Atan2(p.Y / 0.82f, p.X); return new(MathF.Cos(a) * 0.440f, MathF.Max(-0.3125f, -0.005f + MathF.Sin(a) * 0.400f)); });
        var m = Tv(ink, face, 0.46f, 0.45f, 0.030f, words: 0x2A2010);
        var rim = Mesh.Inset(face, 0.034f);
        for (var i = 0; i < rim.Length; i += 2) if (rim[i].Y > -0.24f) m.Put(Ball(Matter.Gold, 0.0085f, 10, 0.7f), rim[i].X, rim[i].Y, 0.022f);
        foreach (var s in new[] { -1, 1 })
        {
            // A small window at each side, and the pipe for air.
            m.Put(new Mesh().Put(new Mesh().Turned(Matter.Gold, true, true, 36, (0.090f, 0), (0.090f, 0.030f), (0.070f, 0.036f), (0.066f, 0.020f)), Matrix4x4.CreateRotationY(s * 90 * Deg) * Matrix4x4.CreateTranslation(s * 0.400f, 0.04f, -0.12f)));
            m.Put(Ball(Matter.DmgGlass, 0.062f, 20), s * 0.400f, 0.04f, -0.12f);
        }
        m.Cord(Mesh.Curve(10, new(0.10f, 0.32f, -0.26f), new(0.18f, 0.44f, -0.30f), new(0.36f, 0.42f, -0.36f), new(0.48f, 0.20f, -0.38f), new(0.52f, -0.30f, -0.36f)), 0.020f, Matter.Rubber, 12);
        for (var i = 0; i < 3; i++) m.Put(Ring(Matter.Gold, new(0, 0.385f + i * 0.010f, -0.16f), 0.055f - i * 0.012f, 0.008f, around: 24));
        return m.Put(Box(Matter.Gold, 0, -0.3185f, -0.10f, 0.46f, 0.012f, 0.24f, 0.004f));
    }
    private static Mesh SeaSeat()
    {
        // A giant shell stands open, its lower half is full of something soft.
        var m = new Mesh();
        m.Put(Scallop(Matter.Cream, Matter.Pink, 1.36f, 0.86f, 0.24f), Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateRotationX(-14 * Deg) * Matrix4x4.CreateTranslation(0, 0.09f, 0.26f));
        m.Put(Scallop(Matter.Cream, Matter.Pink, 1.36f, 0.80f, 0.20f), Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateRotationX(-98 * Deg) * Matrix4x4.CreateTranslation(0, 0.31f, 0.36f));
        m.Put(Cushion(Matter.Cloth, 0, 0.36f, -0.02f, 0.98f, 0.15f, 0.60f)).Put(Ball(Matter.White, 0.075f, 28), 0.44f, 0.47f, 0.10f);
        return m.Put(Cushion(Matter.ClothB, -0.22f, 0.50f, 0.14f, 0.34f, 0.26f, 0.12f, 14));
    }
    private static Mesh SeaBay(int rows, float pitch)
    {
        const float w = Plan.BayStep, mid = w / 2, z = (ShelfLip + ShelfBack) / 2;
        var top = TopOf(rows, pitch);
        var m = new Mesh();
        // Boards of a ship on two ropes, with knots under each. The ropes go up to where nobody sees.
        foreach (var x in new[] { 0.055f, w - 0.055f }) foreach (var s in new[] { -0.085f, 0.105f })
        {
            var way = new List<Vector3>();
            for (var i = 0; i <= 60; i++) way.Add(new(x + 0.0022f * MathF.Sin(i * 1.3f), 0.05f + i * 0.055f, z + s + 0.0022f * MathF.Cos(i * 1.3f)));
            m.Cord(way, 0.0075f, Matter.Cardboard, 8);
            for (var i = 0; i <= rows; i++) m.Put(Ball(Matter.Cardboard, 0.017f, 12, 0.8f), x, Plan.ShelfLow + i * pitch - Plan.Board - 0.010f, z + s);
        }
        m.Put(Boards(rows, pitch, (i, y) =>
        {
            var b = new Mesh();
            for (var k = 0; k < 3; k++) b.Put(Box(k == 1 ? Matter.DarkWood : Matter.Wood, mid + 0.006f * ((i * 3 + k * 5) % 5 - 2), y - Plan.Board / 2, ShelfLip - 0.036f - k * 0.078f, w - 0.030f - 0.014f * ((i + k * 2) % 3), Plan.Board, 0.072f, 0.005f));
            return b;
        }));
        // Behind them a net, with floats of glass.
        for (var i = -6; i < 14; i++) foreach (var s in new[] { -1, 1 })
        {
            var (a, b) = (new Vector2(i * 0.115f, 0.04f), new Vector2(i * 0.115f + s * 0.80f, top));
            float Cut(float x) => (x - a.X) / (b.X - a.X);
            var (from, to) = (MathF.Max(0, MathF.Min(Cut(0.02f), Cut(w - 0.02f))), MathF.Min(1, MathF.Max(Cut(0.02f), Cut(w - 0.02f))));
            if (from < to) m.Cord([new(Vector2.Lerp(a, b, from), ShelfBack + 0.004f), new(Vector2.Lerp(a, b, to), ShelfBack + 0.004f)], 0.0024f, Matter.Cardboard, 5);
        }
        m.Put(Ball(Matter.Teal, 0.038f, 20), 0.055f, top + 0.045f, z + 0.10f).Put(Ball(Matter.Orange, 0.030f, 18), w - 0.10f, top + 0.036f, z + 0.02f);
        return m.Put(Lights(rows, pitch, 0.02f));
    }

    // ---- Dragon's keep: a table for knights, a mirror of gold, a throne, and a round library ----

    private static Mesh KeepTable()
    {
        const float mid = -0.15f;
        var m = new Mesh();
        for (var i = 0; i < 5; i++) m.Put(Box(i % 2 == 0 ? Matter.Wood : Matter.DarkWood, mid, Top - 0.030f, 0.13f - 0.091f - i * 0.182f, 1.84f, 0.060f, 0.179f, 0.008f));
        // Bands of iron with nails go around it.
        foreach (var x in new[] { mid - 0.74f, mid + 0.74f })
        {
            m.Put(Box(Matter.LampFoot, x, Top - 0.029f, 0.132f, 0.055f, 0.068f, 0.010f, 0.003f));
            foreach (var y in new[] { -0.048f, -0.012f }) m.Put(Ball(Matter.LampFoot, 0.008f, 10), x, Top + y, 0.137f);
            // The legs: turned, on feet that go from front to back.
            foreach (var z in new[] { -0.03f, -0.62f }) m.Put(Pole(Matter.DarkWood, x, z, 32, (0.050f, 0.09f), (0.072f, 0.11f), (0.042f, 0.15f), (0.060f, 0.19f), (0.088f, 0.26f), (0.080f, 0.32f), (0.042f, 0.36f), (0.062f, 0.385f), (0.062f, 0.462f)));
            m.Put(Box(Matter.DarkWood, x, 0.045f, -0.325f, 0.15f, 0.09f, 0.84f, 0.014f)).Put(Box(Matter.DarkWood, x, 0.446f, -0.325f, 0.11f, 0.032f, 0.80f, 0.006f));
        }
        m.Put(Box(Matter.Wood, mid, 0.135f, -0.325f, 1.46f, 0.07f, 0.10f, 0.010f));
        // A cloth lies across, with gold at its ends, and hangs down in front.
        m.Put(Long(Matter.ClothB, 0.52f, 0.001f, new(-0.78f, Top + 0.0005f), new(0.136f, Top + 0.0005f), new(0.1385f, Top - 0.004f), new(0.1385f, 0.29f), new(0.1425f, 0.29f), new(0.1425f, Top + 0.001f), new(0.138f, Top + 0.004f), new(-0.78f, Top + 0.004f)), mid, 0, 0);
        m.Put(Box(Matter.Gold, mid, 0.312f, 0.1430f, 0.52f, 0.010f, 0.002f)).Put(Box(Matter.Gold, mid, 0.334f, 0.1430f, 0.52f, 0.004f, 0.002f));
        for (var i = 0; i < 20; i++) m.Cord([new(mid - 0.25f + i * 0.0263f, 0.292f, 0.1405f), new(mid - 0.25f + i * 0.0263f, 0.258f, 0.1405f)], 0.0042f, Matter.Gold, 6);
        return m;
    }
    private static Mesh KeepTv(Ink ink)
    {
        // A mirror that shows more than who stands before it: a pointed frame of gold with leaves and stones.
        var face = Face(p => { var (sx, sy) = (p.X / (Plan.TvHalfW + 0.026f), p.Y / (Plan.TvHalfH + 0.026f)); return new(sx * 0.368f, sy < 0 ? -0.055f + sy * 0.2575f : sy * (0.235f + 0.115f * MathF.Pow(MathF.Max(0, 1 - MathF.Abs(sx)), 0.8f))); });
        var m = Tv(ink, face, 0.24f, 0.86f, 0.016f, words: 0x3A2408);
        m.Cord([.. face.Append(face[0]).Select(p => new Vector3(p, 0.006f))], 0.013f, Matter.Gold, 10);
        foreach (var s in new[] { -1, 1 })
        {
            // Pillars that twist, with a ball on each.
            for (var k = 0; k < 2; k++) m.Cord([.. Enumerable.Range(0, 41).Select(i => { var (n, c) = MathF.SinCos(i * 0.62f + k * MathF.PI); return new Vector3(s * 0.392f + c * 0.012f, -0.285f + i * 0.0135f, -0.002f + n * 0.012f); })], 0.0115f, Matter.Gold, 8);
            m.Put(Box(Matter.Gold, s * 0.392f, -0.302f, -0.01f, 0.065f, 0.036f, 0.075f, 0.006f)).Put(Box(Matter.Gold, s * 0.392f, 0.262f, -0.002f, 0.056f, 0.022f, 0.056f, 0.005f)).Put(Ball(Matter.Gold, 0.027f, 20), s * 0.392f, 0.297f, -0.002f);
            // Leaves climb up to the stone in the middle.
            for (var i = 0; i < 5; i++) { var x = s * (0.32f - i * 0.058f); var y = 0.250f + i * 0.027f; m.Put(Blade([new(x, y, 0.008f), new(x + s * 0.018f, y + 0.034f, 0.014f), new(x + s * 0.004f, y + 0.066f, 0.008f)], u => 0.015f * MathF.Sin(MathF.PI * (0.12f + 0.88f * u)) + 0.001f, X, Matter.Gold)); }
        }
        m.Put(Ball(Matter.GlowRed, 0.024f, 20), 0, 0.330f, 0.026f).Put(Ring(Matter.Gold, new(0, 0.330f, 0.022f), 0.027f, 0.006f, false));
        foreach (var (x, y, c) in new[] { (-0.335f, 0.10f, Matter.GlowBlue), (0.335f, 0.10f, Matter.GlowBlue), (-0.335f, -0.12f, Matter.GlowGreen), (0.335f, -0.12f, Matter.GlowGreen) }) m.Put(Ball(c, 0.012f, 14), x, y, 0.022f).Put(Ring(Matter.Gold, new(x, y, 0.022f), 0.0145f, 0.0035f, false, 24));
        return m;
    }
    private static Mesh KeepSeat()
    {
        var m = new Mesh();
        // The throne: dark wood with gold, red cushions, and a fur over one arm.
        m.Put(Box(Matter.DarkWood, 0, 0.29f, 0, 0.92f, 0.10f, 0.66f, 0.012f)).Put(Box(Matter.OwnC, 0, 0.045f, 0, 1.24f, 0.09f, 0.98f, 0.015f));
        foreach (var s in new[] { -1, 1 })
        {
            foreach (var z in new[] { -0.28f, 0.28f }) m.Put(Pole(Matter.DarkWood, s * 0.41f, z, 28, (0.040f, 0.09f), (0.055f, 0.11f), (0.034f, 0.15f), (0.050f, 0.20f), (0.042f, 0.25f)));
            m.Put(Pole(Matter.DarkWood, s * 0.42f, -0.27f, 28, (0.034f, 0.33f), (0.026f, 0.40f), (0.040f, 0.47f), (0.030f, 0.535f))).Put(Box(Matter.DarkWood, s * 0.42f, 0.555f, 0.0f, 0.085f, 0.045f, 0.62f, 0.014f)).Put(Ball(Matter.Gold, 0.042f, 20), s * 0.42f, 0.555f, -0.32f);
            m.Put(Pole(Matter.DarkWood, s * 0.42f, 0.32f, 28, (0.040f, 0.30f), (0.040f, 0.72f), (0.050f, 0.735f), (0.030f, 0.755f))).Put(Ball(Matter.Gold, 0.038f, 20), s * 0.42f, 0.785f, 0.32f);
        }
        m.Put(new Mesh().Plate([new(-0.40f, 0.33f), new(0.40f, 0.33f), new(0.40f, 0.70f), new(0.20f, 0.755f), new(0, 0.80f), new(-0.20f, 0.755f), new(-0.40f, 0.70f)], 0.060f, 0.010f, Matter.DarkWood, 2), 0, 0, 0.33f);
        m.Put(Cushion(Matter.ClothB, 0, 0.40f, -0.02f, 0.78f, 0.13f, 0.60f)).Put(Cushion(Matter.ClothB, 0, 0.575f, 0.275f, 0.70f, 0.30f, 0.09f, 3, 0.10f));
        // On its back the sign of the house.
        m.Put(Ring(Matter.Gold, new(0, 0.58f, 0.364f), 0.10f, 0.008f, false));
        m.Put(new Mesh().Plate([new(0, 0.51f), new(0.055f, 0.58f), new(0, 0.65f), new(-0.055f, 0.58f)], 0.012f, 0.004f, Matter.Gold, 2), 0, 0, 0.364f);
        var fur = new Mesh();
        var chance = new Random(4);
        for (var i = 0; i < 260; i++)
        {
            var (u, w) = ((float)chance.NextDouble(), (float)chance.NextDouble());
            var a = (u - 0.5f) * 2.9f;
            var at = new Vector3(0.42f + MathF.Sin(a) * 0.062f, 0.555f + MathF.Cos(a) * 0.036f - MathF.Max(0, MathF.Abs(a) - 0.9f) * 0.12f, -0.20f + 0.42f * w);
            fur.Put(Blade([at, at + new Vector3(MathF.Sin(a) * 0.030f, 0.012f - 0.030f * MathF.Abs(a), 0.010f), at + new Vector3(MathF.Sin(a) * 0.045f, -0.020f - 0.030f * MathF.Abs(a), 0.022f)], q => 0.010f * (1 - q) + 0.001f, Z, Matter.Cream));
        }
        return m.Put(fur);
    }
    private static Mesh KeepBay(int rows, float pitch)
    {
        const float w = Plan.BayStep, mid = w / 2 + Plan.BayPost / 2, z = (ShelfLip + ShelfBack) / 2, deep = ShelfLip - ShelfBack;
        var top = TopOf(rows, pitch);
        var m = new Mesh();
        // Dark cases with a turned pillar between them, a foot of stone, and an arch on top.
        m.Put(Box(Matter.OwnC, w / 2, 0.030f, z + 0.012f, w, 0.06f, deep + 0.05f)).Put(Box(Matter.DarkWood, w / 2, 0.066f, z + 0.004f, w, 0.034f, deep + 0.01f));
        m.Put(Box(Matter.DarkWood, Plan.BayPost / 2, top / 2 + 0.05f, z - 0.01f, Plan.BayPost, top - 0.05f, deep - 0.02f));
        m.Put(Pole(Matter.Wood, Plan.BayPost / 2, ShelfLip + 0.004f, 20, (0.020f, 0.10f), (0.022f, 0.115f), (0.014f, 0.14f), (0.012f, top * 0.5f - 0.05f), (0.021f, top * 0.5f), (0.012f, top * 0.5f + 0.05f), (0.014f, top - 0.05f), (0.022f, top - 0.02f), (0.022f, top)));
        m.Put(Box(Matter.DarkWood, mid, top / 2 + 0.05f, ShelfBack + 0.004f, Plan.BayWide, top - 0.08f, 0.008f));
        m.Put(Boards(rows, pitch, (i, y) => Box(Matter.Wood, mid, y - Plan.Board / 2, z, Plan.BayWide, Plan.Board, deep - 0.004f, 0.002f).Put(Box(Matter.Gold, mid, y - Plan.Board / 2, ShelfLip - 0.0005f, Plan.BayWide, 0.0035f, 0.003f)))).Put(Lights(rows, pitch));
        m.Put(Box(Matter.Wood, w / 2, top + 0.075f, z + 0.012f, w, 0.018f, deep + 0.045f, 0.003f)).Put(Box(Matter.DarkWood, w / 2, top + 0.034f, z + 0.004f, w, 0.066f, deep + 0.012f));
        // Points like those of the towers.
        for (var i = 0; i < 6; i++) m.Put(Slab(Matter.Wood, 0.020f, new(-0.052f, 0), new(0.052f, 0), new(0.030f, 0.040f), new(0, 0.090f), new(-0.030f, 0.040f)), w * (i + 0.5f) / 6, top + 0.084f, ShelfLip + 0.006f);
        return m.Put(Ball(Matter.Gold, 0.020f, 16), Plan.BayPost / 2, top + 0.106f, ShelfLip + 0.004f);
    }
    private static Mesh KeepEnd(int rows, float pitch) => Box(Matter.DarkWood, Plan.BayPost / 2, TopOf(rows, pitch) / 2 + 0.03f, (ShelfLip + ShelfBack) / 2, Plan.BayPost, TopOf(rows, pitch) + 0.06f, ShelfLip - ShelfBack, 0.003f);

    // ---- Pixel land: everything out of blocks ----

    private static Mesh PixelTable()
    {
        const float mid = -0.15f, b = 0.13f;
        var m = new Mesh();
        // A row of bricks, on two green pipes, with a block of gold in the middle.
        for (var x = 0; x < 14; x++) for (var z = 0; z < 7; z++) m.Put(Box((x + z) % 2 == 0 ? Matter.Wood : Matter.Brown, mid + (x - 6.5f) * b, Top - 0.045f, 0.13f - b / 2 - z * b, b - 0.004f, 0.090f, b - 0.004f, 0.004f));
        m.Put(Box(Matter.DarkWood, mid, Top - 0.050f, -0.325f, 14 * b - 0.012f, 0.078f, 7 * b - 0.012f));
        foreach (var x in new[] { mid - 0.60f, mid + 0.60f })
        {
            m.Put(Box(Matter.Lime, x, 0.17f, -0.33f, 0.34f, 0.34f, 0.60f, 0.006f)).Put(Box(Matter.Lime, x, 0.385f, -0.33f, 0.44f, 0.09f, 0.70f, 0.006f));
            m.Put(Box(Matter.White, x - 0.115f, 0.17f, -0.028f, 0.030f, 0.33f, 0.004f)).Put(Box(Matter.White, x - 0.155f, 0.385f, 0.022f, 0.030f, 0.075f, 0.004f)).Put(Box(Matter.PadGreen, x + 0.125f, 0.17f, -0.028f, 0.050f, 0.33f, 0.004f)).Put(Box(Matter.PadGreen, x + 0.165f, 0.385f, 0.022f, 0.050f, 0.075f, 0.004f));
        }
        var ask = Box(Matter.Yellow, 0, 0, 0, 0.26f, 0.26f, 0.26f, 0.006f);
        string[] sign = ["..000..", ".00.00.", "....00.", "...00..", "...00..", ".......", "...00.."];
        for (var y = 0; y < 7; y++) for (var x = 0; x < 7; x++) if (sign[y][x] == '0') ask.Put(Box(Matter.White, (x - 3) * 0.026f, (3 - y) * 0.026f, 0.132f, 0.026f, 0.026f, 0.008f));
        foreach (var x in new[] { -1, 1 }) foreach (var y in new[] { -1, 1 }) ask.Put(Box(Matter.Brown, x * 0.105f, y * 0.105f, 0.131f, 0.020f, 0.020f, 0.006f));
        return m.Put(ask, mid, 0.13f, -0.10f);
    }
    private static Mesh PixelTv(Ink ink)
    {
        // Its corners are steps.
        const float s = 0.032f, w = 0.37f, up = 0.2475f, low = -0.3125f;
        Vector2[] steps = [new(w, up - 2 * s), new(w - s, up - 2 * s), new(w - s, up - s), new(w - 2 * s, up - s), new(w - 2 * s, up)];
        var face = Face(p =>
        {
            // Each quarter of the opening goes to a corner of steps.
            var (sx, sy) = (p.X < 0 ? -1 : 1, p.Y < 0 ? -1 : 1);
            var a = MathF.Atan2(MathF.Abs(p.Y) - (Plan.TvHalfH + 0.026f - 0.040f), MathF.Abs(p.X) - (Plan.TvHalfW + 0.026f - 0.040f));
            var at = steps[Math.Clamp((int)MathF.Round(a / (MathF.PI / 2) * 4), 0, 4)];
            return new(sx * at.X, sy > 0 ? at.Y : low + (up - at.Y));
        });
        var m = Tv(ink, face, 0.36f, 0.75f, 0.002f, words: 0xFFE9B0);
        foreach (var x in new[] { -0.23f, 0.23f }) m.Put(Box(Matter.TvTrim, x, -0.3185f, -0.06f, 0.10f, 0.012f, 0.12f));
        // Antennas out of cubes.
        foreach (var x in new[] { -1, 1 }) { for (var i = 0; i < 5; i++) m.Put(Box(Matter.TvTrim, x * (0.030f + i * 0.030f), 0.262f + i * 0.030f, -0.12f, 0.030f, 0.030f, 0.030f)); m.Put(Box(Matter.Yellow, x * 0.195f, 0.427f, -0.12f, 0.045f, 0.045f, 0.045f)); }
        return m;
    }
    private static Mesh PixelSeat()
    {
        const float b = 0.12f;
        var m = new Mesh();
        // A sofa: front, arms and back are cubes, with a light one here and there.
        Matter C(int x, int y, int z) => ((x * 7 + y * 3 + z * 5) % 9) switch { 0 => Matter.Pink, 4 => Matter.Violet, _ => Matter.Red };
        for (var x = 0; x < 13; x++) for (var y = 0; y < 6; y++) for (var z = 0; z < 6; z++)
        {
            var arm = x is 0 or 12 && y < 4;
            var back = z == 5 && !(y == 5 && x is 0 or 12) && (y < 5 || x is > 0 and < 12);
            if (arm || back || y < 2) if (x is 0 or 12 || y is 0 or 1 or 5 || z is 0 or 5 || back) m.Put(Box(C(x, y, z), (x - 6) * b, 0.08f + (y + 0.5f) * b, (z - 2.5f) * b, b - 0.003f, b - 0.003f, b - 0.003f, 0.004f));
        }
        for (var x = 0; x < 2; x++) m.Put(Box(Matter.Yellow, (x - 0.5f) * 5.5f * b, 0.08f + 2.5f * b, -0.5f * b, 5.4f * b, b, 4.9f * b, 0.010f));
        foreach (var x in new[] { -5.5f, 5.5f }) foreach (var z in new[] { -2f, 2f }) m.Put(Box(Matter.Brown, x * b, 0.04f, z * b, 0.08f, 0.08f, 0.08f));
        return m;
    }
    private static Mesh PixelBay(int rows, float pitch)
    {
        const int n = 8;
        const float w = Plan.BayStep, c = (w - 0.10f) / n, z = (ShelfLip + ShelfBack) / 2;
        var m = new Mesh();
        // Islands that hang in the air, each a row of blocks with grass on it and earth that crumbles below.
        for (var i = 0; i < rows; i++)
        {
            var y = Plan.ShelfLow + i * pitch;
            for (var x = 0; x < n; x++)
            {
                var at = 0.05f + (x + 0.5f) * c;
                m.Put(Box((x + i) % 5 == 0 ? Matter.PadGreen : Matter.Lime, at, y - 0.006f, z, c - 0.002f, 0.012f, ShelfLip - ShelfBack, 0.002f));
                m.Put(Box((x * 3 + i) % 4 == 0 ? Matter.DarkWood : Matter.Brown, at, y - 0.021f, z - 0.002f, c - 0.002f, 0.018f, ShelfLip - ShelfBack - 0.012f, 0.002f));
                // Drops of grass over its edge.
                if ((x * 5 + i * 3) % 3 != 0) m.Put(Box(Matter.Lime, at, y - 0.017f, ShelfLip - 0.004f, c * 0.45f, 0.012f, 0.006f));
            }
        }
        // Clouds of cubes behind them.
        foreach (var (x, y, s) in new[] { (0.22f, 0.42f, 0.055f), (0.66f, 1.02f, 0.062f) })
            foreach (var (dx, dy) in new[] { (-2, 0), (-1, 0), (0, 0), (1, 0), (2, 0), (-1, 1), (0, 1), (1, 1), (0, 2) }) m.Put(Box(Matter.White, x + dx * s, y + dy * s, ShelfBack - 0.06f, s, s, s));
        // A flag on top.
        var top = TopOf(rows, pitch);
        m.Put(Box(Matter.Lime, w / 2, top - 0.006f, z, w - 0.10f, 0.012f, 0.18f, 0.002f)).Put(Box(Matter.Brown, w / 2, top - 0.022f, z, w - 0.13f, 0.020f, 0.16f, 0.002f));
        m.Put(Box(Matter.White, 0.12f, top + 0.13f, z, 0.012f, 0.26f, 0.012f));
        for (var i = 0; i < 4; i++) m.Put(Box(Matter.Red, 0.136f + i * 0.022f, top + 0.215f, z, 0.022f, 0.088f - i * 0.022f, 0.008f));
        return m.Put(Lights(rows, pitch, 0.06f));
    }

    // ---- Haunted night: a coffin, a stone, a chair that saw better days, and shelves nobody built straight ----

    private static Vector2[] Coffin(float w, float h) => [new(-w * 0.30f, 0), new(w * 0.30f, 0), new(w * 0.5f, h * 0.70f), new(w * 0.32f, h), new(-w * 0.32f, h), new(-w * 0.5f, h * 0.70f)];
    private static Mesh HauntedTable()
    {
        const float mid = -0.15f;
        var m = new Mesh();
        // It lies across, head to the right, on two trestles.
        Vector2[] line = [new(mid - 0.94f, -0.09f), new(mid + 0.42f, -0.135f), new(mid + 0.95f, -0.02f), new(mid + 0.95f, 0.66f), new(mid + 0.42f, 0.785f), new(mid - 0.94f, 0.70f)];
        m.Put(new Mesh().Plate(line, 0.034f, 0.006f, Matter.Wood, 2), Upright * Matrix4x4.CreateTranslation(0, Top - 0.017f, 0));
        m.Put(new Mesh().Plate(Mesh.Inset(line, 0.030f), 0.25f, 0.004f, Matter.DarkWood, 1), Upright * Matrix4x4.CreateTranslation(0, Top - 0.160f, 0));
        m.Put(new Mesh().Plate(Mesh.Inset(line, 0.012f), 0.022f, 0.005f, Matter.Wood, 2), Upright * Matrix4x4.CreateTranslation(0, Top - 0.280f, 0));
        // Handles, and nails that hold the lid.
        foreach (var x in new[] { -0.62f, -0.10f, 0.40f })
        {
            var z = 0.092f + 0.045f * (x + 0.94f) / 1.36f - 0.012f;
            m.Cord(Mesh.Curve(6, new(mid + x - 0.075f, 0.385f, z), new(mid + x - 0.070f, 0.350f, z + 0.025f), new(mid + x, 0.338f, z + 0.030f), new(mid + x + 0.070f, 0.350f, z + 0.025f), new(mid + x + 0.075f, 0.385f, z)), 0.0075f, Matter.LampFoot, 8);
            foreach (var s in new[] { -1, 1 }) m.Put(Ball(Matter.LampFoot, 0.016f, 14), mid + x + s * 0.075f, 0.388f, z);
        }
        foreach (var x in new[] { mid - 0.62f, mid + 0.60f })
        {
            foreach (var s in new[] { -1, 1 }) m.Cord([new(x - s * 0.02f, 0.235f, -0.33f - s * 0.10f), new(x + s * 0.02f, 0.01f, -0.33f + s * 0.36f)], 0.024f, Matter.DarkWood, 8);
            m.Put(Box(Matter.DarkWood, x, 0.222f, -0.33f, 0.08f, 0.035f, 0.74f, 0.005f));
        }
        // Wax ran down where a candle stood.
        m.Put(Pole(Matter.Cream, mid + 0.83f, -0.02f, 24, (0.034f, Top), (0.030f, Top + 0.006f), (0.019f, Top + 0.012f), (0.018f, Top + 0.075f), (0.013f, Top + 0.080f), (0.002f, Top + 0.074f)));
        return m.Put(Ball(Matter.GlowGold, 0.0075f, 12, 1.9f), mid + 0.83f, Top + 0.097f, -0.02f);
    }
    private static Mesh HauntedTv(Ink ink)
    {
        // Somebody cut the stone for it: round on top, cracked, and with moss on its shoulders.
        var face = Face(p => { var (sx, sy) = (p.X / (Plan.TvHalfW + 0.026f), p.Y / (Plan.TvHalfH + 0.026f)); return new(sx * 0.375f, sy < 0 ? sy * 0.3125f : sy * (0.215f + 0.215f * MathF.Sqrt(MathF.Max(0, 1 - sx * sx)))); });
        var m = Tv(ink, face, 0.20f, 0.96f, 0.010f, words: 0x14120F);
        ink.Write(m, "R.I.P.  GAME OVER", 0x1A1712, new(0, 0.292f, 0.0219f), X, Y, 0.044f, true, "Georgia");
        m.Cord([new(0.355f, 0.17f, 0.0215f), new(0.330f, 0.135f, 0.0215f), new(0.338f, 0.10f, 0.0215f), new(0.312f, 0.055f, 0.0215f)], 0.0022f, Matter.Hole, 5);
        m.Put(Box(Matter.TvShell, 0, -0.300f, -0.05f, 0.82f, 0.026f, 0.22f, 0.006f));
        // Its rods are bent, and a spider is at home between them.
        m.Cord(Mesh.Curve(6, new(-0.02f, 0.41f, -0.08f), new(-0.10f, 0.52f, -0.09f), new(-0.13f, 0.60f, -0.09f), new(-0.23f, 0.63f, -0.10f)), 0.0034f, Matter.LampFoot, 7).Cord(Mesh.Curve(6, new(0.02f, 0.41f, -0.08f), new(0.09f, 0.55f, -0.09f), new(0.19f, 0.60f, -0.09f), new(0.21f, 0.69f, -0.10f)), 0.0034f, Matter.LampFoot, 7);
        for (var i = 1; i <= 6; i++) { var u = i / 6.5f; m.Cord(Mesh.Curve(5, new(-0.02f - 0.10f * u, 0.41f + 0.17f * u, -0.085f), new(0.01f, 0.41f + 0.13f * u, -0.085f), new(0.02f + 0.12f * u, 0.41f + 0.17f * u, -0.085f)), 0.0007f, Matter.White, 4); }
        foreach (var x in new[] { -0.05f, 0.005f, 0.06f }) m.Cord([new(0, 0.41f, -0.085f), new(x, 0.565f, -0.085f)], 0.0007f, Matter.White, 4);
        return m.Cord([new(0.06f, 0.565f, -0.085f), new(0.06f, 0.49f, -0.082f)], 0.0006f, Matter.White, 4).Put(Ball(Matter.Rubber, 0.0095f, 12), 0.06f, 0.482f, -0.082f).Put(Ball(Matter.Rubber, 0.0055f, 10), 0.06f, 0.470f, -0.080f);
    }
    private static Mesh HauntedSeat()
    {
        var m = new Mesh();
        // A chair with wings and buttons. Its feet are claws, and something sprang out of it.
        var back = new Mesh().Plate(Loop(4, new(-0.36f, 0), new(0.36f, 0), new(0.40f, 0.34f), new(0.26f, 0.45f), new(0, 0.49f), new(-0.26f, 0.45f), new(-0.40f, 0.34f)), 0.14f, 0.055f, Matter.Cloth, 4);
        m.Put(back, Matrix4x4.CreateRotationX(8 * Deg) * Matrix4x4.CreateTranslation(0, 0.30f, 0.30f));
        for (var y = 0; y < 3; y++) for (var x = 0; x < 4 - y % 2; x++) foreach (var s in new[] { -1, 1 }) m.Put(Ball(Matter.LampFoot, 0.010f, 10), (x - 1.5f + y % 2 * 0.5f) * 0.16f, 0.42f + y * 0.11f, 0.30f + s * 0.074f + (0.12f + y * 0.11f) * 0.14f);
        m.Put(Cushion(Matter.Cloth, 0, 0.37f, -0.03f, 0.70f, 0.17f, 0.62f)).Put(Box(Matter.DarkWood, 0, 0.24f, 0, 0.90f, 0.08f, 0.68f, 0.012f));
        foreach (var s in new[] { -1, 1 })
        {
            m.Put(Cushion(Matter.Cloth, s * 0.42f, 0.40f, 0, 0.13f, 0.30f, 0.66f, 0, 0.04f)).Cord([new(s * 0.42f, 0.555f, -0.33f), new(s * 0.42f, 0.555f, 0.30f)], 0.072f, Matter.Cloth, 18);
            foreach (var e in new[] { -0.33f, 0.30f }) m.Put(Ball(Matter.Cloth, 0.072f, 18), s * 0.42f, 0.555f, e);
            m.Put(new Mesh().Turned(Matter.DarkWood, true, true, 24, (0.050f, 0), (0.046f, 0.012f), (0.022f, 0.016f), (0.018f, 0.028f)), Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(s * 0.42f, 0.555f, -0.388f));
            foreach (var z in new[] { -0.28f, 0.28f }) m.Cord(Mesh.Curve(6, new(s * 0.36f, 0.22f, z), new(s * 0.43f, 0.15f, z * 1.10f), new(s * 0.39f, 0.07f, z * 1.05f), new(s * 0.42f, 0.02f, z * 1.20f)), 0.026f, Matter.DarkWood, 10).Put(Ball(Matter.DarkWood, 0.036f, 14, 0.7f), s * 0.42f, 0.024f, z * 1.20f);
        }
        m.Cord([.. Enumerable.Range(0, 60).Select(i => { var (n, c) = MathF.SinCos(i * 0.75f); return new Vector3(0.19f + c * 0.020f + i * 0.0006f, 0.445f + i * 0.0019f, -0.14f + n * 0.020f); })], 0.0022f, Matter.Chrome, 6);
        return m.Put(new Mesh().Put(new Mesh().Plate(Mesh.Round(0.15f, 0.13f, 0.01f), 0.004f, 0.001f, Matter.ClothB, 1), Matrix4x4.CreateRotationX(8 * Deg) * Matrix4x4.CreateRotationZ(0.2f) * Matrix4x4.CreateTranslation(-0.17f, 0.50f, 0.402f)));
    }
    private static Mesh HauntedBay(int rows, float pitch)
    {
        const float w = Plan.BayStep, mid = w / 2, z = (ShelfLip + ShelfBack) / 2, deep = ShelfLip - ShelfBack;
        var top = TopOf(rows, pitch);
        var m = new Mesh();
        // A coffin that stands on its foot, wide at the shoulders. The boards go through it, so that all games have their place.
        Vector2[] line = [new(0.018f, 0.02f), new(w - 0.018f, 0.02f), new(w - 0.002f, top * 0.80f), new(w - 0.13f, top + 0.22f), new(0.13f, top + 0.22f), new(0.002f, top * 0.80f)];
        var inner = Mesh.Inset(line, 0.022f);
        for (var i = 0; i < line.Length; i++)
        {
            var (a, b, c, d) = (line[i], line[(i + 1) % line.Length], inner[(i + 1) % line.Length], inner[i]);
            m.Put(Slab(Matter.Wood, deep + 0.012f, a, b, c, d), 0, 0, z - 0.004f);
        }
        m.Put(Slab(Matter.DarkWood, 0.012f, line), 0, 0, ShelfBack + 0.002f);
        m.Put(Boards(rows, pitch, (i, y) => i == rows ? new() : Box(Matter.DarkWood, mid, y - Plan.Board / 2, z + 0.004f, w - 0.016f, Plan.Board, deep - 0.002f, 0.004f).Put(Box(Matter.Wood, mid + 0.05f * (i % 3 - 1), y - Plan.Board / 2, ShelfLip + 0.004f, w - 0.13f, 0.010f, 0.005f, 0.002f)))).Put(Lights(rows, pitch, 0.03f));
        // A cross on its head, nails, and webs in the corners.
        m.Put(Box(Matter.LampFoot, mid, top + 0.100f, ShelfBack + 0.016f, 0.018f, 0.120f, 0.012f, 0.003f)).Put(Box(Matter.LampFoot, mid, top + 0.120f, ShelfBack + 0.016f, 0.072f, 0.018f, 0.012f, 0.003f));
        foreach (var p in line) m.Put(Ball(Matter.LampFoot, 0.007f, 10), p.X + (mid - p.X) * 0.025f, p.Y + (p.Y > 1 ? -0.012f : 0.012f), ShelfLip + 0.004f);
        foreach (var s in new[] { -1, 1 })
        {
            var corner = new Vector3(mid + s * (w / 2 - 0.155f), top + 0.190f, ShelfLip - 0.03f);
            for (var i = 0; i < 4; i++) { var (n, c) = MathF.SinCos(i * 0.52f); m.Cord([corner, corner + new Vector3(-s * c, -n, 0) * 0.17f], 0.0007f, Matter.White, 4); }
            for (var k = 1; k < 5; k++) m.Cord([.. Enumerable.Range(0, 4).Select(i => { var (n, c) = MathF.SinCos(i * 0.52f); return corner + new Vector3(-s * c, -n, 0) * 0.035f * k; })], 0.0006f, Matter.White, 4);
        }
        return m;
    }
}
