using System.Numerics;

namespace VibeCast.Retro.Room;

// The furniture of Sunset drive, Midnight arcade, Orbit, Neon rain and Inside the machine.
internal static partial class Skins
{
    // ---- Sunset drive: the back of a sports car, its seats, and one long row of covers over a rail of light ----

    private static Mesh DriveTable(Ink ink)
    {
        const float mid = -0.15f, front = 0.13f;
        var m = new Mesh();
        // Low and wide, its nose to the sunset. The television stands where others have a boot.
        m.Put(Long(Matter.Wood, 1.84f, 0.035f, new(-1.60f, 0.16f), new(0.075f, 0.16f), new(0.125f, 0.24f), new(0.130f, 0.40f), new(0.105f, 0.505f), new(0.080f, Top), new(-0.86f, Top), new(-1.60f, 0.47f)), mid, 0, 0);
        m.Put(Long(Matter.DarkWood, 1.30f, 0.05f, new(-1.58f, 0.46f), new(-0.80f, 0.50f), new(-0.96f, 0.62f), new(-1.20f, 0.72f), new(-1.46f, 0.70f), new(-1.60f, 0.60f)), mid, 0, 0);
        for (var i = 0; i < 5; i++) m.Put(Box(Matter.Wood, mid, 0.545f + i * 0.037f, -0.84f - i * 0.066f, 1.10f, 0.012f, 0.075f, 0.004f));
        // A dark band with lights from one side to the other, the plate, a bumper, and pipes.
        m.Put(Box(Matter.TvTrim, mid, 0.385f, front - 0.004f, 1.72f, 0.115f, 0.016f, 0.006f));
        foreach (var s in new[] { -1, 1 })
        {
            for (var k = 0; k < 3; k++) m.Put(Box(Matter.OwnD, mid + s * 0.555f, 0.418f - k * 0.033f, front + 0.006f, 0.56f, 0.013f, 0.010f, 0.004f));
            m.Put(Box(Matter.OwnF, mid + s * 0.235f, 0.385f, front + 0.005f, 0.055f, 0.075f, 0.010f, 0.004f));
            foreach (var x in new[] { 0.50f, 0.60f }) m.Put(new Mesh().Turned(Matter.Chrome, true, true, 24, (0.036f, -0.10f), (0.036f, 0.03f), (0.030f, 0.032f), (0.027f, 0.02f), (0.026f, -0.08f)), mid + s * x, 0.155f, front - 0.01f);
            // Wheels, with a star of chrome in each.
            var wheel = new Mesh().Put(new Mesh().Turned(Matter.Rubber, true, true, 40, (0.15f, -0.12f), (0.175f, -0.10f), (0.175f, 0.10f), (0.15f, 0.12f)), Matrix4x4.CreateRotationY(90 * Deg));
            m.Put(wheel, mid + s * 0.76f, 0.175f, -0.26f).Put(wheel, mid + s * 0.76f, 0.175f, -1.36f);
            m.Put(Box(Matter.Chrome, mid + s * 0.922f, 0.33f, -0.75f, 0.006f, 0.012f, 1.62f, 0.002f));
        }
        m.Put(Box(Matter.White, mid, 0.385f, front + 0.004f, 0.34f, 0.088f, 0.008f, 0.004f));
        ink.Write(m, "VIBE 86", 0xC2186E, new(mid, 0.383f, front + 0.0086f), X, Y, 0.056f, true, "Arial Black, Arial");
        m.Put(Long(Matter.TvTrim, 1.80f, 0.02f, new(-0.02f, 0.185f), new(front + 0.02f, 0.185f), new(front + 0.035f, 0.21f), new(front + 0.035f, 0.265f), new(front + 0.015f, 0.285f), new(-0.02f, 0.285f)), mid, 0, 0);
        m.Put(Straight(Matter.OwnE, 0.004f, new(mid - 0.89f, 0.300f, front + 0.018f), new(mid + 0.89f, 0.300f, front + 0.018f)));
        // Light under it, so that it seems to float.
        return m.Put(Straight(Matter.OwnE, 0.009f, new(mid - 0.86f, 0.115f, -1.5f), new(mid - 0.86f, 0.115f, 0.05f), new(mid + 0.86f, 0.115f, 0.05f), new(mid + 0.86f, 0.115f, -1.5f)));
    }
    private static Mesh DriveTv(Ink ink)
    {
        var face = Oblong(0.80f, 0.560f, 0.05f);
        var m = Tv(ink, face, 0.40f, 0.62f).Put(Feet(Matter.Chrome));
        // A line of light around it, and fins.
        m.Cord([.. Mesh.Inset(face, -0.006f).Append(Mesh.Inset(face, -0.006f)[0]).Select(p => new Vector3(p, 0.004f))], 0.0052f, Matter.OwnD, 8);
        foreach (var s in new[] { -1, 1 })
        {
            for (var i = 0; i < 9; i++) m.Block(new(s * 0.355f, 0.155f - i * 0.040f, 0.0225f), new(0.052f, 0.006f, 0.004f), 0.002f, i % 2 == 0 ? Matter.OwnE : Matter.Chrome, 1);
            m.Put(Slab(Matter.TvShell, 0.016f, new(-0.30f, 0), new(-0.02f, 0), new(-0.27f, 0.13f)), Matrix4x4.CreateRotationY(-90 * Deg) * Matrix4x4.CreateTranslation(s * 0.33f, 0.235f, -0.02f));
        }
        return m.Put(Rods(Matter.Chrome, Matter.OwnE, 0.245f, 0.34f, 0.40f, 0.26f, 0.011f));
    }
    private static Mesh DriveSeat()
    {
        var m = new Mesh();
        // Two seats out of such a car, on one frame.
        foreach (var x in new[] { -0.40f, 0.40f })
        {
            m.Put(Cushion(Matter.Cloth, x, 0.36f, 0.02f, 0.60f, 0.15f, 0.56f, -5)).Put(Cushion(Matter.ClothB, x - 0.285f, 0.40f, 0.02f, 0.09f, 0.17f, 0.56f, -5)).Put(Cushion(Matter.ClothB, x + 0.285f, 0.40f, 0.02f, 0.09f, 0.17f, 0.56f, -5));
            var back = new Mesh().Put(new Mesh().Plate(Loop(5, new(-0.30f, 0), new(0.30f, 0), new(0.31f, 0.28f), new(0.24f, 0.50f), new(-0.24f, 0.50f), new(-0.31f, 0.28f)), 0.13f, 0.055f, Matter.Cloth, 4));
            back.Put(new Mesh().Plate(Loop(5, new(-0.26f, 0.03f), new(0.26f, 0.03f), new(0.265f, 0.27f), new(0.20f, 0.45f), new(-0.20f, 0.45f), new(-0.265f, 0.27f)), 0.03f, 0.012f, Matter.TvShell, 3), 0, 0, 0.065f);
            back.Put(Straight(Matter.OwnD, 0.006f, new(-0.17f, 0.10f, 0.084f), new(0, 0.36f, 0.084f), new(0.17f, 0.10f, 0.084f), new(-0.17f, 0.10f, 0.084f)));
            m.Put(back, Matrix4x4.CreateRotationX(12 * Deg) * Matrix4x4.CreateTranslation(x, 0.36f, 0.30f));
        }
        m.Put(Box(Matter.TvTrim, 0, 0.20f, 0.02f, 1.30f, 0.12f, 0.50f, 0.03f));
        return m.Put(Straight(Matter.OwnE, 0.008f, new(-0.66f, 0.13f, 0.30f), new(0.66f, 0.13f, 0.30f))).Put(Straight(Matter.OwnE, 0.008f, new(-0.66f, 0.13f, -0.26f), new(0.66f, 0.13f, -0.26f)));
    }
    private static Mesh DriveBay(int rows, float pitch)
    {
        const float w = Plan.BayStep, mid = w / 2 + Plan.BayPost / 2, z = (ShelfLip + ShelfBack) / 2, deep = ShelfLip - ShelfBack;
        var top = TopOf(rows, pitch);
        // Boards of dark glass between chrome, and light along each edge.
        var m = DriveEnd(rows, pitch);
        m.Put(Box(Matter.DarkWood, mid, top / 2 + 0.05f, ShelfBack + 0.004f, Plan.BayWide, top - 0.08f, 0.006f));
        m.Put(Boards(rows, pitch, (i, y) => Box(Matter.Wood, mid, y - Plan.Board / 2, z, Plan.BayWide, Plan.Board, deep - 0.004f, 0.003f)
            .Put(Straight(i % 2 == 0 ? Matter.OwnD : Matter.OwnE, 0.0042f, new(Plan.BayPost, y - Plan.Board / 2, ShelfLip + 0.002f), new(w, y - Plan.Board / 2, ShelfLip + 0.002f))))).Put(Lights(rows, pitch));
        // A great triangle of light rises behind each part.
        return m.Put(Straight(Matter.OwnE, 0.008f, new(0.10f, top + 0.03f, ShelfBack), new(mid, top + 0.40f, ShelfBack), new(w - 0.08f, top + 0.03f, ShelfBack), new(0.10f, top + 0.03f, ShelfBack)));
    }
    private static Mesh DriveEnd(int rows, float pitch)
    {
        var (m, top) = (new Mesh(), TopOf(rows, pitch));
        foreach (var z in new[] { ShelfLip - 0.008f, ShelfBack + 0.012f }) m.Put(Pole(Matter.Chrome, Plan.BayPost / 2, z, 20, (0.018f, 0), (0.018f, 0.012f), (0.0095f, 0.020f), (0.0095f, top + 0.02f), (0.004f, top + 0.030f)));
        return m;
    }

    // ---- Midnight arcade: a counter that takes coins, stools, and machines with a claw ----

    private static Mesh ArcadeTable(Ink ink)
    {
        const float mid = -0.15f, front = 0.13f;
        var m = new Mesh();
        m.Put(Box(Matter.Wood, mid, Top - 0.018f, -0.325f, 1.82f, 0.036f, 0.91f, 0.008f));
        m.Put(Long(Matter.DarkWood, 1.74f, 0.012f, new(-0.76f, 0.04f), new(0.02f, 0.04f), new(0.06f, 0.10f), new(0.09f, 0.46f), new(0.09f, 0.49f), new(-0.76f, 0.49f)), mid, 0, 0);
        m.Put(Box(Matter.TvTrim, mid, 0.03f, -0.37f, 1.66f, 0.06f, 0.70f));
        // Three doors for coins, each with a slot that shines, a lock, and a cup for those that come back.
        for (var i = 0; i < 3; i++)
        {
            var d = new Mesh();
            d.Put(Box(Matter.TvTrim, 0, 0, 0, 0.40f, 0.33f, 0.018f, 0.012f)).Put(Box(Matter.Silver, 0, 0, 0.006f, 0.37f, 0.30f, 0.014f, 0.008f)).Put(Box(Matter.TvTrim, 0, 0, 0.010f, 0.34f, 0.27f, 0.014f, 0.006f));
            foreach (var s in new[] { -1, 1 })
            {
                d.Put(Box(Matter.GlowRed, s * 0.080f, 0.055f, 0.018f, 0.075f, 0.090f, 0.012f, 0.005f)).Put(Box(Matter.Hole, s * 0.080f, 0.062f, 0.025f, 0.008f, 0.046f, 0.003f)).Put(Box(Matter.Hole, s * 0.080f, -0.075f, 0.016f, 0.080f, 0.060f, 0.006f));
                ink.Write(d, "25¢", 0xFFE9D0, new(s * 0.080f, 0.026f, 0.0246f), X, Y, 0.016f, true, "Arial Black, Arial");
            }
            d.Put(new Mesh().Turned(Matter.Chrome, true, false, 20, (0.014f, 0), (0.014f, 0.010f), (0.010f, 0.012f)), 0, -0.02f, 0.016f);
            m.Put(d, Matrix4x4.CreateRotationX(-4.8f * Deg) * Matrix4x4.CreateTranslation(mid + (i - 1) * 0.56f, 0.275f, 0.079f));
        }
        for (var i = 0; i < 4; i++) m.Put(Box(i % 2 == 0 ? Matter.OwnG : Matter.OwnH, mid + (i - 1.5f) * 0.56f, 0.275f, 0.079f, 0.012f, 0.32f, 0.012f, 0.005f));
        const float l = mid - 0.912f, r = mid + 0.912f;
        return m.Put(Straight(Matter.OwnH, 0.0055f, new(l, Top - 0.018f, -0.78f), new(l, Top - 0.018f, front + 0.001f), new(r, Top - 0.018f, front + 0.001f), new(r, Top - 0.018f, -0.78f))).Put(Straight(Matter.OwnG, 0.006f, new(mid - 0.84f, 0.05f, 0.02f), new(mid + 0.84f, 0.05f, 0.02f)));
    }
    private static Mesh ArcadeTv(Ink ink)
    {
        // The head of a machine: a marquee above the picture, and a rim of light at both sides.
        var m = Tv(ink, Oblong(0.76f, 0.560f, 0.012f), 0.42f, 0.70f).Put(Feet(Matter.TvTrim));
        m.Put(Long(Matter.TvShell, 0.78f, 0.008f, new(-0.30f, 0.245f), new(0.045f, 0.245f), new(0.085f, 0.275f), new(0.060f, 0.42f), new(-0.30f, 0.42f)), 0, 0, 0);
        var head = Matrix4x4.CreateRotationX(-10 * Deg) * Matrix4x4.CreateTranslation(0, 0.348f, 0.0755f);
        var sign = new Mesh().Quad(default, X * 0.72f, Y * 0.112f, Matter.OwnD);
        ink.Write(sign, "VIBECAST", 0x0A0612, new(0, -0.004f, 0.0012f), X, Y, 0.076f, true, "Arial Black, Arial", slanted: true);
        m.Put(sign, head);
        foreach (var s in new[] { -1, 1 }) m.Put(Straight(s < 0 ? Matter.OwnG : Matter.OwnH, 0.006f, new(s * 0.393f, -0.31f, 0.018f), new(s * 0.393f, 0.24f, 0.018f), new(s * 0.398f, 0.275f, 0.088f), new(s * 0.398f, 0.425f, 0.062f), new(s * 0.398f, 0.425f, -0.28f)));
        return m;
    }
    private static Mesh ArcadeSeat()
    {
        var m = new Mesh();
        // Stools with chrome, tufted seats and a small back.
        foreach (var (x, turn, a, b) in new[] { (-0.42f, 14f, Matter.Cloth, Matter.OwnG), (0.42f, -10f, Matter.ClothB, Matter.OwnH) })
        {
            var s = Pole(Matter.Chrome, 0, 0, 48, (0.23f, 0), (0.235f, 0.012f), (0.20f, 0.030f), (0.05f, 0.055f), (0.030f, 0.09f), (0.030f, 0.44f), (0.05f, 0.47f), (0.21f, 0.485f), (0.225f, 0.50f), (0.225f, 0.53f), (0.21f, 0.54f));
            s.Put(Ring(Matter.Chrome, new(0, 0.20f, 0), 0.17f, 0.011f)).Put(Ring(b, new(0, 0.515f, 0), 0.229f, 0.0055f));
            for (var i = 0; i < 4; i++) { var (n, c) = MathF.SinCos(i * MathF.PI / 2 + 0.4f); s.Cord([new(c * 0.03f, 0.20f, n * 0.03f), new(c * 0.17f, 0.20f, n * 0.17f)], 0.007f, Matter.Chrome, 7); }
            s.Put(new Mesh().Put(new Mesh().Turned(a, true, true, 48, (0.205f, 0.535f), (0.222f, 0.560f), (0.215f, 0.595f), (0.17f, 0.618f), (0.08f, 0.626f), (0.006f, 0.612f)), Upright)).Put(Ball(Matter.Chrome, 0.012f, 12), 0, 0.614f, 0);
            for (var i = 0; i < 8; i++) { var (n, c) = MathF.SinCos(i * MathF.PI / 4); s.Put(Ball(Matter.Chrome, 0.007f, 10), c * 0.12f, 0.622f, n * 0.12f); }
            // The back goes around behind.
            var arc = Enumerable.Range(0, 15).Select(i => { var (n, c) = MathF.SinCos((20 + 10 * i) * Deg); return new Vector3(c * 0.215f, 0.74f + 0.010f * MathF.Sin(MathF.PI * i / 14), n * 0.215f); }).ToArray();
            s.Cord(arc, 0.042f, a, 14).Cord([arc[3], arc[3] - Y * 0.20f], 0.009f, Matter.Chrome, 8).Cord([arc[11], arc[11] - Y * 0.20f], 0.009f, Matter.Chrome, 8);
            foreach (var e in new[] { arc[0], arc[^1] }) s.Put(Ball(a, 0.042f, 14), e.X, e.Y, e.Z);
            m.Put(s, At(x, 0, 0, turn));
        }
        return m;
    }
    private static Mesh ArcadeBay(Ink ink, int rows, float pitch)
    {
        var top = TopOf(rows, pitch);
        const float w = Plan.BayStep, mid = w / 2 + Plan.BayPost / 2, deep = ShelfLip - ShelfBack, z = (ShelfLip + ShelfBack) / 2;
        var m = new Mesh();
        // A cabinet with a window: posts that shine, a painted back, thin boards of glass, and a rail for the claw above.
        m.Put(Box(Matter.Chrome, Plan.BayPost / 2, top / 2 + 0.16f, z + 0.10f, 0.018f, top + 0.32f, 0.018f, 0.004f)).Put(Box(Matter.DarkWood, Plan.BayPost / 2, top / 2, z - 0.02f, Plan.BayPost * 0.6f, top, deep - 0.05f));
        m.Put(Straight(Matter.OwnG, 0.0045f, new(Plan.BayPost / 2, 0.02f, ShelfLip + 0.004f), new(Plan.BayPost / 2, top + 0.30f, ShelfLip + 0.004f)));
        m.Quad(new(mid, top / 2 + 0.15f, ShelfBack + 0.01f), X * Plan.BayWide, Y * (top + 0.28f), Matter.OwnC);
        m.Put(Boards(rows, pitch, (i, y) => i == rows ? new() : Box(i == 0 ? Matter.DarkWood : Matter.DmgGlass, mid, y - 0.004f, z, Plan.BayWide, 0.008f, deep - 0.004f, 0.002f).Put(Box(Matter.OwnH, mid, y - 0.004f, ShelfLip - 0.001f, Plan.BayWide, 0.005f, 0.004f)))).Put(Lights(rows, pitch));
        m.Put(Box(Matter.DarkWood, mid, 0.045f, z + 0.004f, Plan.BayWide, 0.09f, deep, 0.006f));
        // Its head, with the name between bulbs.
        m.Put(Long(Matter.Wood, w, 0.008f, new(ShelfBack, top + 0.20f), new(ShelfLip + 0.05f, top + 0.20f), new(ShelfLip + 0.09f, top + 0.24f), new(ShelfLip + 0.07f, top + 0.40f), new(ShelfBack, top + 0.40f)), w / 2, 0, 0);
        var sign = new Mesh().Quad(default, X * 0.70f, Y * 0.105f, Matter.OwnD);
        ink.Write(sign, "GRAB A GAME", 0x0A0612, new(0, -0.003f, 0.0012f), X, Y, 0.060f, true, "Arial Black, Arial", slanted: true);
        m.Put(sign, Matrix4x4.CreateRotationX(-7 * Deg) * Matrix4x4.CreateTranslation(w / 2, top + 0.322f, ShelfLip + 0.0828f));
        for (var i = 0; i < 12; i++) m.Put(Ball(i % 2 == 0 ? Matter.GlowGold : Matter.GlowPink, 0.010f, 10), w * (i + 0.5f) / 12, top + 0.214f, ShelfLip + 0.073f);
        m.Cord([new(0, top + 0.17f, Plan.ShelfFront + 0.10f), new(w, top + 0.17f, Plan.ShelfFront + 0.10f)], 0.007f, Matter.Chrome, 10);
        return m;
    }
    private static Mesh ArcadeEnd(int rows, float pitch) { var top = TopOf(rows, pitch); return Box(Matter.Wood, Plan.BayPost / 2, top / 2 + 0.20f, (ShelfLip + ShelfBack) / 2, Plan.BayPost, top + 0.40f, ShelfLip - ShelfBack, 0.004f).Put(Straight(Matter.OwnG, 0.0045f, new(Plan.BayPost / 2, 0.02f, ShelfLip + 0.004f), new(Plan.BayPost / 2, top + 0.30f, ShelfLip + 0.004f))); }
    /// <summary>It holds a box by its upper edge, which is at 0, and hangs on a long rope.</summary>
    private static Mesh ArcadeClaw()
    {
        var m = new Mesh().Cord([new(0, 0.13f, 0), new(0, 1.6f, 0)], 0.0032f, Matter.Chrome, 8);
        for (var i = 0; i < 9; i++) m.Put(Ring(Matter.Chrome, new(0, 0.140f + i * 0.007f, 0), 0.011f, 0.0024f, around: 16));
        m.Put(Pole(Matter.Chrome, 0, 0, 32, (0.010f, 0.045f), (0.034f, 0.055f), (0.040f, 0.075f), (0.036f, 0.105f), (0.020f, 0.125f), (0.010f, 0.135f))).Put(Ring(Matter.OwnG, new(0, 0.080f, 0), 0.0405f, 0.0032f));
        foreach (var s in new[] { -1, 1 })
            foreach (var z in new[] { -0.012f, 0.012f }) m.Cord(Mesh.Curve(6, new(s * 0.028f, 0.066f, z), new(s * 0.072f, 0.058f, z), new(s * 0.084f, 0.024f, z), new(s * 0.076f, -0.004f, z), new(s * 0.058f, -0.018f, z * 1.6f)), 0.0048f, Matter.Chrome, 8);
        return m.Cord([new(0, 0.06f, 0.034f), new(0, 0.050f, 0.050f), new(0, 0.018f, 0.044f), new(0, -0.016f, 0.026f)], 0.0048f, Matter.Chrome, 8);
    }

    // ---- Orbit: a console that floats, the chair of a captain, and a ring that turns ----

    private static Mesh OrbitTable()
    {
        const float mid = -0.15f;
        var m = new Mesh();
        // Its outline is that of a wing: longer in front, round at both ends.
        Vector2[] wing = Loop(6, new(mid - 0.93f, -0.05f), new(mid - 0.62f, 0.11f), new(mid, 0.150f), new(mid + 0.62f, 0.11f), new(mid + 0.93f, -0.05f), new(mid + 0.95f, -0.50f), new(mid + 0.74f, -0.78f), new(mid - 0.74f, -0.78f), new(mid - 0.95f, -0.50f));
        Vector2[] flat = [.. wing.Select(p => p with { Y = -p.Y })];
        m.Put(new Mesh().Plate(flat, 0.044f, 0.020f, Matter.Wood, 4), Upright * Matrix4x4.CreateTranslation(0, Top - 0.022f, 0));
        m.Put(new Mesh().Skin([(Mesh.Inset(flat, 0.24f), 0.27f), (Mesh.Inset(flat, 0.13f), 0.33f), (Mesh.Inset(flat, 0.06f), 0.43f), (Mesh.Inset(flat, 0.045f), 0.48f)], Matter.DarkWood, back: true), Upright);
        m.Cord([.. Mesh.Inset(flat, 0.048f).Append(Mesh.Inset(flat, 0.048f)[0]).Select(p => new Vector3(p.X, 0.470f, -p.Y))], 0.0055f, Matter.OwnD, 8);
        // What holds it up: a column of light between two rings.
        m.Put(Pole(Matter.Wood, mid, -0.34f, 48, (0.42f, 0), (0.42f, 0.014f), (0.34f, 0.040f), (0.16f, 0.055f))).Put(Pole(Matter.OwnD, mid, -0.34f, 32, (0.085f, 0.055f), (0.060f, 0.15f), (0.085f, 0.275f)));
        foreach (var (y, r) in new[] { (0.10f, 0.130f), (0.16f, 0.105f), (0.22f, 0.130f) }) m.Put(Ring(Matter.Chrome, new(mid, y, -0.34f), r, 0.008f));
        // Lamps and switches along its front.
        for (var i = 0; i < 17; i++) { var u = (i - 8) / 8f; m.Put(Ball(i % 4 == 0 ? Matter.GlowGold : i % 4 == 2 ? Matter.GlowBlue : Matter.OwnD, 0.007f, 10), mid + u * 0.60f, 0.425f, 0.062f - 0.040f * u * u); }
        return m;
    }
    private static Mesh OrbitTv(Ink ink)
    {
        // Like the helmet of somebody who goes outside.
        var face = Face(p => { var a = MathF.Atan2(p.Y / 0.80f, p.X); var r = 0.455f; return new(MathF.Cos(a) * r, MathF.Max(-0.3125f, -0.015f + MathF.Sin(a) * r * 0.86f)); });
        var m = Tv(ink, face, 0.46f, 0.42f, 0.045f);
        m.Put(Feet(Matter.Wood, 0.20f));
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Put(new Mesh().Turned(Matter.Chrome, true, true, 40, (0.075f, 0), (0.075f, 0.030f), (0.060f, 0.045f), (0.020f, 0.048f)), Matrix4x4.CreateRotationY(s * 90 * Deg) * Matrix4x4.CreateTranslation(s * 0.425f, -0.02f, -0.07f))).Put(Ball(Matter.OwnD, 0.020f, 14), s * 0.474f, -0.02f, -0.07f);
        m.Cord([new(0.36f, 0.22f, -0.10f), new(0.39f, 0.42f, -0.12f)], 0.005f, Matter.Chrome, 8);
        return m.Put(Ball(Matter.GlowRed, 0.013f, 12), 0.39f, 0.43f, -0.12f);
    }
    private static Mesh OrbitSeat()
    {
        // A shell on one foot, with cushions in it and lights on its arms.
        var m = Pole(Matter.TvShell, 0, 0, 48, (0.30f, 0), (0.30f, 0.014f), (0.16f, 0.035f), (0.045f, 0.06f), (0.040f, 0.24f), (0.12f, 0.27f));
        m.Put(Ring(Matter.OwnD, new(0, 0.018f, 0), 0.303f, 0.005f));
        var shell = new Mesh();
        const int n = 40, k = 14;
        foreach (var inside in new[] { false, true })
        {
            var first = shell.Vertices.Count;
            for (var j = 0; j <= k; j++) for (var i = 0; i <= n; i++)
            {
                var (u, a) = ((float)j / k, MathF.Tau * i / n);
                var (s, c) = MathF.SinCos(a);
                // Open to the front, which is away from whoever looks, and high at the back.
                var rim = 0.44f + 0.34f * Ease.Soft((s + 0.35f) / 1.2f);
                var r = (0.44f - (inside ? 0.022f : 0)) * MathF.Sin(MathF.PI / 2 * MathF.Min(1, u * 1.5f)) * (1 - 0.10f * u);
                var y = 0.25f + (inside ? 0.02f : 0) + (rim - 0.25f) * MathF.Pow(u, 1.6f);
                var out_ = Vector3.Normalize(new Vector3(c, -1.2f * (1 - u), s));
                shell.Vertices.Add(new(new(c * r * 1.05f, y, s * r), inside ? -out_ : out_, new((float)i / n, u), (int)(inside ? Matter.Cloth : Matter.TvShell)));
            }
            for (var j = 0; j < k; j++) for (var i = 0; i < n; i++) { var q = first + j * (n + 1) + i; shell.Indices.AddRange(inside ? [q, q + 1, q + n + 1, q + 1, q + n + 2, q + n + 1] : [q, q + n + 1, q + 1, q + 1, q + n + 1, q + n + 2]); }
        }
        m.Put(shell);
        m.Cord([.. Enumerable.Range(0, n + 1).Select(i => { var (s, c) = MathF.SinCos(MathF.Tau * i / n); return new Vector3(c * 0.388f * 1.05f, 0.44f + 0.34f * Ease.Soft((s + 0.35f) / 1.2f), s * 0.388f); })], 0.013f, Matter.OwnD, 8);
        m.Put(Cushion(Matter.Cloth, 0, 0.41f, -0.03f, 0.62f, 0.13f, 0.58f));
        foreach (var s in new[] { -1, 1 }) { m.Put(Box(Matter.TvShell, s * 0.40f, 0.535f, -0.06f, 0.10f, 0.05f, 0.34f, 0.020f)); for (var i = 0; i < 4; i++) m.Put(Ball(i % 2 == 0 ? Matter.GlowGold : Matter.GlowBlue, 0.008f, 10), s * 0.40f, 0.562f, -0.18f + i * 0.045f); }
        return m;
    }
    private static Mesh OrbitBay(int rows, float pitch)
    {
        var top = TopOf(rows, pitch);
        const float w = Plan.BayStep, z = (ShelfLip + ShelfBack) / 2;
        var m = new Mesh();
        // A piece of a ring: hull above and below, panels with lamps at the back, and fields that hold the boxes over ledges of light.
        foreach (var (y, h) in new[] { (0.035f, 0.10f), (top + 0.050f, 0.115f) })
            m.Put(Long(Matter.Wood, w, 0.001f, new(ShelfBack - 0.03f, y - h / 2), new(ShelfLip + 0.015f, y - h / 2), new(ShelfLip + 0.040f, y - h / 4), new(ShelfLip + 0.040f, y + h / 4), new(ShelfLip + 0.010f, y + h / 2), new(ShelfBack - 0.03f, y + h / 2)), w / 2, 0, 0);
        m.Put(Box(Matter.OwnD, w / 2, 0.092f, ShelfLip + 0.022f, w, 0.006f, 0.010f)).Put(Box(Matter.OwnD, w / 2, top - 0.012f, ShelfLip + 0.022f, w, 0.006f, 0.010f));
        for (var i = 0; i < 3; i++)
        {
            var x = w * (i + 0.5f) / 3;
            m.Put(Box(Matter.DarkWood, x, (0.09f + top) / 2, ShelfBack, w / 3 - 0.012f, top - 0.10f, 0.03f, 0.006f));
            for (var k = 0; k < rows * 2; k++) m.Put(Box(((i + k) * 7 % 5) switch { 0 => Matter.GlowGold, 1 => Matter.OwnD, 2 => Matter.GlowBlue, _ => Matter.TvTrim }, x + ((k * 5 + i) % 3 - 1) * 0.07f, 0.17f + k * pitch / 2, ShelfBack + 0.016f, 0.040f, 0.008f, 0.004f));
        }
        m.Put(Box(Matter.Wood, 0, (0.09f + top) / 2, z - 0.03f, 0.020f, top - 0.09f, 0.17f, 0.006f));
        for (var i = 0; i < rows; i++) m.Put(Box(Matter.DmgGlass, w / 2, Plan.ShelfLow + i * pitch - 0.006f, z + 0.02f, w, 0.006f, 0.19f, 0.002f)).Put(Box(Matter.OwnD, w / 2, Plan.ShelfLow + i * pitch - 0.006f, ShelfLip - 0.004f, w, 0.004f, 0.005f));
        return m.Put(Lights(rows, pitch, 0));
    }
    private static Mesh OrbitEnd(int rows, float pitch) => Box(Matter.Wood, 0, (TopOf(rows, pitch) + 0.10f) / 2, (ShelfLip + ShelfBack) / 2, 0.026f, TopOf(rows, pitch) + 0.10f, ShelfLip - ShelfBack + 0.06f, 0.010f);

    // ---- Neon rain: racks under glass, a low sofa, and machines that sell games ----

    private static Mesh CityTable(Ink ink)
    {
        const float mid = -0.15f, front = 0.13f;
        var m = new Mesh();
        // A slab of dark glass with a rim of light, over cases full of machines that blink.
        m.Put(Box(Matter.Wood, mid, Top - 0.012f, -0.325f, 1.84f, 0.024f, 0.91f, 0.006f)).Put(Straight(Matter.OwnD, 0.0045f, new(mid - 0.92f, Top - 0.013f, front), new(mid + 0.92f, Top - 0.013f, front)));
        foreach (var (x, w) in new[] { (mid - 0.60f, 0.56f), (mid + 0.60f, 0.56f) })
        {
            m.Put(Box(Matter.TvTrim, x, 0.27f, -0.33f, w, 0.45f, 0.80f, 0.012f));
            foreach (var s in new[] { -1, 1 }) foreach (var y in new[] { 0.065f, 0.475f }) m.Put(Box(Matter.Chrome, x + s * (w / 2 - 0.018f), y, front - 0.060f, 0.046f, 0.046f, 0.022f, 0.008f));
            for (var i = 0; i < 5; i++)
            {
                var y = 0.105f + i * 0.077f;
                m.Put(Box(Matter.DarkWood, x, y, front - 0.060f, w - 0.10f, 0.066f, 0.024f, 0.004f));
                for (var k = 0; k < 8; k++) m.Put(Box(((i * 5 + k * 3) % 7) switch { 0 => Matter.OwnD, 1 or 2 => Matter.OwnE, 3 => Matter.GlowGold, _ => Matter.Hole }, x - w / 2 + 0.085f + k * 0.026f, y + 0.014f, front - 0.0465f, 0.012f, 0.006f, 0.003f));
                for (var k = 0; k < 9; k++) m.Put(Box(Matter.Hole, x + 0.050f + k * 0.018f, y, front - 0.0475f, 0.007f, 0.040f, 0.002f));
            }
        }
        // Between them a small fridge, and what is kept in it.
        m.Put(Box(Matter.TvTrim, mid, 0.255f, -0.37f, 0.58f, 0.40f, 0.70f, 0.010f)).Put(Box(Matter.OwnE, mid, 0.435f, -0.016f, 0.50f, 0.008f, 0.010f));
        for (var i = 0; i < 9; i++) for (var y = 0; y < 2; y++) m.Put(Pole(((i * 3 + y) % 4) switch { 0 => Matter.Red, 1 => Matter.Teal, 2 => Matter.Yellow, _ => Matter.Violet }, 0, 0, 16, (0.018f, 0), (0.022f, 0.006f), (0.022f, 0.080f), (0.018f, 0.088f)), mid - 0.22f + i * 0.055f, 0.10f + y * 0.165f, 0.004f);
        foreach (var y in new[] { 0.090f, 0.255f }) m.Put(Box(Matter.Chrome, mid, y, 0.004f, 0.52f, 0.008f, 0.052f));
        ink.Write(m, "COLD", 0x7FE9FF, new(mid, 0.225f, 0.0325f), X, Y, 0.030f, true, "Arial Black, Arial");
        return m.Put(Straight(Matter.OwnE, 0.007f, new(mid - 0.86f, 0.022f, front - 0.09f), new(mid + 0.86f, 0.022f, front - 0.09f)));
    }
    private static Mesh CityTv(Ink ink)
    {
        // Thin edges, a cut corner, and things bolted onto it later.
        var face = Oblong(0.70f, 0.560f, 0.030f);
        face = [.. face.Select(p => p.X > 0.20f && p.Y > 0.12f && p.X + p.Y > 0.52f ? p - new Vector2(p.X + p.Y - 0.52f) / 2 : p)];
        var m = Tv(ink, face, 0.30f, 0.80f).Put(Feet(Matter.Chrome));
        m.Cord([.. Mesh.Inset(face, 0.004f).Append(Mesh.Inset(face, 0.004f)[0]).Select(p => new Vector3(p, 0.0235f))], 0.0028f, Matter.OwnE, 6);
        m.Put(Box(Matter.TvShell, -0.385f, 0.05f, -0.04f, 0.075f, 0.34f, 0.10f, 0.010f));
        for (var i = 0; i < 6; i++) m.Put(Box(i == 2 ? Matter.OwnD : i == 4 ? Matter.GlowGold : Matter.TvTrim, -0.385f, 0.18f - i * 0.050f, 0.0125f, 0.050f, 0.022f, 0.006f, 0.002f));
        m.Cord(Mesh.Curve(8, new(-0.385f, -0.12f, -0.03f), new(-0.42f, -0.20f, -0.02f), new(-0.37f, -0.29f, 0.00f), new(-0.41f, -0.315f, 0.06f)), 0.006f, Matter.Cable, 8);
        m.Cord([new(-0.30f, 0.24f, -0.10f), new(-0.30f, 0.52f, -0.10f)], 0.004f, Matter.Chrome, 8);
        for (var i = 0; i < 4; i++) m.Cord([new(-0.30f - 0.07f + i * 0.012f, 0.40f + i * 0.032f, -0.10f), new(-0.30f + 0.07f - i * 0.012f, 0.40f + i * 0.032f, -0.10f)], 0.0026f, Matter.Chrome, 6);
        return m.Put(Ball(Matter.GlowRed, 0.007f, 10), -0.30f, 0.525f, -0.10f);
    }
    private static Mesh CitySeat()
    {
        var m = new Mesh();
        // A low sofa on a line of light, longer at one side, with cushions that somebody threw there.
        m.Put(Box(Matter.TvTrim, 0, 0.10f, 0, 1.66f, 0.07f, 0.72f, 0.015f)).Put(Straight(Matter.OwnE, 0.008f, new(-0.80f, 0.052f, 0.36f), new(0.80f, 0.052f, 0.36f))).Put(Straight(Matter.OwnE, 0.008f, new(-0.80f, 0.052f, -0.34f), new(0.80f, 0.052f, -0.34f)));
        for (var i = 0; i < 2; i++) m.Put(Cushion(Matter.Cloth, -0.40f + i * 0.80f, 0.235f, -0.05f, 0.79f, 0.20f, 0.64f)).Put(Cushion(Matter.Cloth, -0.40f + i * 0.80f, 0.44f, 0.29f, 0.79f, 0.36f, 0.17f, 6, 0.06f));
        foreach (var s in new[] { -1, 1 }) m.Put(Cushion(Matter.Cloth, s * 0.83f, 0.31f, 0.01f, 0.14f, 0.34f, 0.72f, 0, 0.04f));
        m.Put(Cushion(Matter.ClothB, -0.58f, 0.50f, 0.13f, 0.34f, 0.32f, 0.12f, 14)).Put(new Mesh().Put(Cushion(Matter.Pink, 0, 0, 0, 0.30f, 0.29f, 0.11f), Matrix4x4.CreateRotationZ(0.35f) * Matrix4x4.CreateTranslation(0.52f, 0.52f, 0.14f)));
        return m.Put(Straight(Matter.OwnD, 0.004f, new(-0.78f, 0.36f, 0.383f), new(0.78f, 0.36f, 0.383f)));
    }
    private static Mesh CityBay(Ink ink, int rows, float pitch)
    {
        var top = TopOf(rows, pitch);
        const float w = Plan.BayStep, mid = w / 2, deep = ShelfLip - ShelfBack, z = (ShelfLip + ShelfBack) / 2;
        var m = new Mesh();
        // One machine that sells them: a body with round edges, a lit window, buttons under each line, a slot below.
        foreach (var x in new[] { 0.012f, w - 0.012f }) m.Put(Box(Matter.Wood, x, (top + 0.12f) / 2, z + 0.006f, 0.024f, top + 0.12f, deep + 0.05f, 0.008f));
        m.Quad(new(mid, top / 2 + 0.03f, ShelfBack + 0.012f), X * (w - 0.04f), Y * top, Matter.Panel);
        m.Put(Box(Matter.Wood, mid, 0.042f, z + 0.010f, w - 0.02f, 0.084f, deep + 0.03f, 0.006f)).Put(Box(Matter.Hole, mid - 0.13f, 0.044f, ShelfLip + 0.016f, 0.42f, 0.046f, 0.006f)).Put(Box(Matter.Chrome, mid + 0.27f, 0.046f, ShelfLip + 0.017f, 0.12f, 0.050f, 0.006f, 0.002f)).Put(Box(Matter.OwnE, mid + 0.27f, 0.055f, ShelfLip + 0.021f, 0.050f, 0.005f, 0.003f));
        m.Put(Boards(rows, pitch, (i, y) =>
        {
            if (i == rows) return new();
            var b = Box(Matter.Chrome, mid, y - 0.008f, z, w - 0.05f, 0.016f, deep - 0.004f, 0.002f);
            for (var k = 0; k < 6; k++) b.Put(Box((k + i * 2) % 5 == 0 ? Matter.OwnD : Matter.OwnE, w * (k + 0.5f) / 6, y - 0.008f, ShelfLip + 0.0005f, 0.030f, 0.007f, 0.004f, 0.001f));
            return b;
        })).Put(Lights(rows, pitch, 0.014f));
        m.Put(Box(Matter.Wood, mid, top + 0.080f, z + 0.010f, w, 0.16f, deep + 0.05f, 0.016f)).Put(Box(Matter.OwnE, mid, top + 0.136f, ShelfLip + 0.033f, w - 0.10f, 0.010f, 0.006f, 0.002f)).Put(Box(Matter.OwnD, mid, top - 0.018f, ShelfLip + 0.010f, w - 0.06f, 0.006f, 0.006f));
        ink.Write(m, "ゲーム", 0xFF8AD6, new(0.150f, top + 0.085f, ShelfLip + 0.0360f), X, Y, 0.058f, true, "Yu Gothic UI, Meiryo, Arial");
        ink.Write(m, "24H", 0x9FF2FF, new(w - 0.130f, top + 0.085f, ShelfLip + 0.0360f), X, Y, 0.055f, true, "Arial Black, Arial");
        return m;
    }

    // ---- Inside the machine: a chip for a desk, a cooler for a seat, and a wheel of sockets ----

    private static Mesh MachineTable(Ink ink)
    {
        const float mid = -0.15f;
        var m = new Mesh().Put(Box(Matter.Wood, mid, 0.385f, -0.325f, 1.86f, 0.27f, 0.93f, 0.022f));
        // Gold legs along both long sides, that go out and down to the board.
        for (var i = 0; i < 12; i++)
        {
            var x = mid - 0.80f + i * 1.60f / 11;
            foreach (var (z, s) in new[] { (0.140f, 1), (-0.790f, -1) }) m.Put(Long(Matter.LampFoot, 0.058f, 0.004f, s > 0 ? [new(-0.02f, 0.36f), new(0.045f, 0.36f), new(0.062f, 0.02f), new(0.115f, 0), new(0.115f, 0.016f), new(0.078f, 0.036f), new(0.060f, 0.385f), new(-0.02f, 0.385f)] : [new(0.02f, 0.385f), new(-0.060f, 0.385f), new(-0.078f, 0.036f), new(-0.115f, 0.016f), new(-0.115f, 0), new(-0.062f, 0.02f), new(-0.045f, 0.36f), new(0.02f, 0.36f)]), x, 0, z);
        }
        // What is printed on it, and the mark at its first leg.
        ink.Write(m, "VC-6502A", 0xB9C4BE, new(mid - 0.42f, 0.42f, 0.1412f), X, Y, 0.066f, true, "Consolas");
        ink.Write(m, "GAME PROCESSOR   8651", 0x8E9A94, new(mid + 0.38f, 0.42f, 0.1412f), X, Y, 0.032f, true, "Consolas");
        return m.Put(Straight(Matter.LampFoot, 0.004f, new(mid - 0.90f, 0.300f, 0.142f), new(mid + 0.90f, 0.300f, 0.142f)));
    }
    private static Mesh MachineTv(Ink ink)
    {
        var m = Tv(ink, Oblong(0.74f, 0.560f, 0.008f), 0.16f, 0.96f).Put(Feet(Matter.LampFoot));
        // It is cooled by fins at its back, and held by gold.
        for (var i = 0; i < 15; i++) m.Put(Box(Matter.Silver, -0.336f + i * 0.048f, 0.02f, -0.27f, 0.012f, 0.62f, 0.22f, 0.002f));
        foreach (var x in new[] { -1, 1 }) foreach (var y in new[] { -0.275f, 0.212f }) m.Put(new Mesh().Turned(Matter.LampFoot, true, false, 28, (0.022f, 0), (0.022f, 0.006f), (0.014f, 0.008f), (0.013f, 0.004f), (0.001f, 0.004f)), x * 0.342f, y, 0.0205f);
        for (var i = 0; i < 24; i++) m.Put(Box(Matter.LampFoot, -0.345f + i * 0.030f, 0.258f, -0.045f, 0.014f, 0.022f, 0.030f, 0.002f));
        for (var i = 0; i < 6; i++) m.Put(new Mesh().Turned(i % 3 == 0 ? Matter.GlowGold : Matter.GlowGreen, true, false, 14, (0.006f, 0), (0.005f, 0.004f), (0.001f, 0.006f)), -0.340f, 0.10f - i * 0.036f, 0.0212f);
        return m;
    }
    private static Mesh MachineSeat()
    {
        var m = new Mesh();
        // Fins and pipes of copper, with something soft on them.
        m.Put(Box(Matter.LampFoot, 0, 0.05f, 0, 1.10f, 0.05f, 0.62f, 0.008f));
        for (var i = 0; i < 27; i++) m.Put(Box(Matter.Silver, -0.52f + i * 0.04f, 0.20f, 0, 0.008f, 0.26f, 0.60f, 0.001f));
        foreach (var x in new[] { -0.42f, -0.14f, 0.14f, 0.42f }) m.Cord(Mesh.Curve(8, new(x, 0.06f, -0.20f), new(x, 0.10f, 0.32f), new(x, 0.26f, 0.42f), new(x, 0.52f, 0.41f), new(x, 0.76f, 0.44f)), 0.019f, Matter.Orange, 12);
        for (var i = 0; i < 9; i++) m.Put(Box(Matter.Silver, 0, 0.42f + i * 0.036f, 0.415f + i * 0.004f, 1.12f, 0.007f, 0.11f, 0.001f));
        return m.Put(Cushion(Matter.Cloth, 0, 0.395f, -0.02f, 1.10f, 0.13f, 0.62f)).Put(Cushion(Matter.Cloth, 0, 0.585f, 0.30f, 1.08f, 0.34f, 0.12f, 6, 0.10f));
    }
    /// <summary>A rack of boards: each line of games stands in a socket with gold contacts, with a clip at each end and copper behind it.</summary>
    private static Mesh MachineBay(int rows, float pitch)
    {
        const float w = Plan.BayStep, mid = w / 2 + Plan.BayPost / 2, z = (ShelfLip + ShelfBack) / 2, deep = ShelfLip - ShelfBack;
        var top = TopOf(rows, pitch);
        var m = MachineEnd(rows, pitch);
        m.Put(Box(Matter.DarkWood, mid, top / 2 + 0.05f, ShelfBack + 0.006f, Plan.BayWide, top - 0.08f, 0.010f));
        m.Put(Boards(rows, pitch, (n, y) =>
        {
            var b = Box(Matter.Wood, mid, y - Plan.Board / 2, z, Plan.BayWide, Plan.Board, deep - 0.004f, 0.003f);
            for (var i = 0; i < 44; i++) b.Put(Box(Matter.LampFoot, mid - 0.43f + i * 0.02f, y - Plan.Board / 2, ShelfLip, 0.009f, 0.011f, 0.003f));
            if (n == rows) return b;
            foreach (var s in new[] { -1, 1 }) b.Put(Box(Matter.White, mid + s * (Plan.BayWide / 2 - 0.006f), y + 0.030f, ShelfLip - 0.030f, 0.010f, 0.060f, 0.040f, 0.003f));
            for (var i = 0; i < 9; i++) b.Put(Box(Matter.LampFoot, mid - 0.40f + i * 0.10f, y + pitch * 0.45f, ShelfBack + 0.0125f, 0.004f, pitch * 0.7f, 0.002f));
            return b.Put(Box(Matter.GlowGreen, mid - 0.437f, y + 0.066f, ShelfLip - 0.012f, 0.008f, 0.006f, 0.006f));
        })).Put(Lights(rows, pitch));
        // Fins on top, for the heat.
        for (var i = 0; i < 30; i++) m.Put(Box(Matter.Silver, mid - 0.435f + i * 0.03f, top + 0.095f, ShelfBack + 0.07f, 0.006f, 0.13f, 0.11f, 0.001f));
        return m;
    }
    private static Mesh MachineEnd(int rows, float pitch) => Box(Matter.LampFoot, Plan.BayPost / 2, (TopOf(rows, pitch) + 0.02f) / 2, (ShelfLip + ShelfBack) / 2, Plan.BayPost, TopOf(rows, pitch) + 0.02f, ShelfLip - ShelfBack + 0.012f, 0.004f);
}
