using System.Numerics;

namespace VibeCast.Retro.Room;

// What the desks, televisions, seats and shelves of the looks are made with. Each look has its own in Sets.Near.cs and Sets.Far.cs.
internal static partial class Skins
{
    private const float ShelfBack = Plan.WallZ + 0.004f, ShelfLip = Plan.ShelfFront + 0.012f;

    /// <summary>A soft closed line through these points.</summary>
    private static Vector2[] Loop(int steps, params Vector2[] p)
    {
        var all = new List<Vector2>();
        for (var i = 0; i < p.Length; i++)
        {
            var (a, b, c, d) = (p[(i + p.Length - 1) % p.Length], p[i], p[(i + 1) % p.Length], p[(i + 2) % p.Length]);
            for (var s = 0; s < steps; s++) { var t = (float)s / steps; all.Add(0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t)); }
        }
        return [.. all];
    }
    /// <summary>A shape as wide as it is said, by its side: x of the line is towards whoever looks, and y up. The line goes around against the clock.</summary>
    private static Mesh Long(Matter m, float wide, float round, params Vector2[] side) => new Mesh().Put(new Mesh().Plate(side, wide, round, m, 4), Matrix4x4.CreateRotationY(-90 * Deg));
    private static Mesh Pole(Matter m, float x, float z, int around, params (float R, float Y)[] line) => new Mesh().Put(new Mesh().Turned(m, true, true, around, line), Upright * Matrix4x4.CreateTranslation(x, 0, z));
    private static Mesh Ring(Matter m, Vector3 at, float radius, float thick, bool lies = true, int around = 40) =>
        new Mesh().Cord([.. Enumerable.Range(0, around + 1).Select(i => { var (s, c) = MathF.SinCos(MathF.Tau * i / around); return at + (lies ? new Vector3(c * radius, 0, s * radius) : new Vector3(c * radius, s * radius, 0)); })], thick, m, 8);
    /// <summary>A soft cushion that lies there.</summary>
    private static Mesh Cushion(Matter m, float x, float y, float z, float w, float h, float d, float lean = 0, float swell = 0.25f)
    {
        var c = new Mesh().Block(default, new(w, h, d), Math.Min(h, d) * 0.45f, m, 5);
        return new Mesh().Put(c.Bend(p => new(p.X, p.Y + MathF.Sign(p.Y) * swell * h * Ease.Clamp(1 - 4 * p.X * p.X / w / w) * Ease.Clamp(1 - 4 * p.Z * p.Z / d / d) * MathF.Min(1, MathF.Abs(p.Y) / h * 2), p.Z)), Matrix4x4.CreateRotationX(lean * Deg) * Matrix4x4.CreateTranslation(x, y, z));
    }

    // ---- Televisions ----

    private static Vector2[] Opening(float more, float round) => Sides(Mesh.Round(2 * (Plan.TvHalfW + more), 2 * (Plan.TvHalfH + more), round, 8));
    /// <summary>Points along its straight sides too, so that these can be bent.</summary>
    private static Vector2[] Sides(Vector2[] round) => [.. round.SelectMany((p, i) => i % 9 < 8 ? new[] { p } : [.. Enumerable.Range(0, 9).Select(k => Vector2.Lerp(p, round[(i + 1) % round.Length], k / 9f))])];
    /// <summary>An outline around the picture, by where each point of its opening goes.</summary>
    private static Vector2[] Face(Func<Vector2, Vector2> how) => [.. Opening(0.026f, 0.040f).Select(how)];
    private static Vector2[] Oblong(float w, float h, float round, float y = -0.0325f) => Sides(Mesh.Round(w, h, round, 8, 0, y));

    /// <summary>A television of any outline, without its glass. The middle of the picture is at 0, 0.</summary>
    /// <param name="deep">How far it goes back, and how much smaller it is there.</param>
    private static Mesh Tv(Ink ink, Vector2[] face, float deep = 0.44f, float back = 0.55f, float round = 0.012f, bool panel = true, uint words = 0xC8C8CC)
    {
        var m = new Mesh();
        Vector2[] Less(float by) => [.. face.Select(p => new Vector2(p.X * by, -0.05f + (p.Y + 0.05f) * by))];
        m.Skin([(Less(back), -deep), (Less(Ease.Mix(back, 1, 0.10f)), -deep + 0.012f), (Less(Ease.Mix(back, 1, 0.72f)), -deep * 0.55f), (Less(0.975f), -deep * 0.30f), (Less(0.975f), -0.115f)], Matter.TvShell, back: true);
        m.Skin([(Less(0.985f), -0.118f), (face, -0.110f), (face, 0.0215f - round), (Mesh.Inset(face, round * 0.3f), 0.0215f - round * 0.3f), (Mesh.Inset(face, round), 0.0215f), (Opening(0.026f, 0.040f), 0.0215f)], Matter.TvFront);
        m.Skin([(Opening(0.026f, 0.040f), 0.0215f), (Opening(0.0225f, 0.038f), 0.0195f), (Opening(0.002f, 0.022f), 0.0005f), (Opening(-0.004f, 0.018f), -0.012f)], Matter.TvTrim);
        if (!panel) return m;
        const float low = -0.2805f;
        m.Block(new(0, low, 0.0205f), new(0.46f, 0.026f, 0.004f), 0.0018f, Matter.TvTrim, 2);
        for (var i = 0; i < 5; i++) m.Block(new(0.045f + i * 0.030f, low, 0.0232f), new(0.020f, 0.007f, 0.004f), 0.0015f, Matter.TvFront, 2);
        m.Put(new Mesh().Turned(Matter.TvFront, true, false, 28, (0.0095f, 0), (0.0095f, 0.0035f), (0.0085f, 0.0045f)), 0.212f, low, 0.022f);
        ink.Write(m, "VIBECAST", words, new(0, low + 0.0245f, 0.0216f), X, Y, 0.0125f, true, "Arial");
        return m;
    }
    /// <summary>Feet, so that it stands on the desk.</summary>
    private static Mesh Feet(Matter m, float apart = 0.27f) { var r = new Mesh(); foreach (var s in new[] { -1, 1 }) r.Block(new(s * apart, -0.3185f, -0.06f), new(0.06f, 0.012f, 0.12f), 0.003f, m, 1); return r; }
    /// <summary>Two rods at the back, as wide apart as it takes to see something.</summary>
    private static Mesh Rods(Matter rod, Matter tip, float y, float left = 0.24f, float right = 0.30f, float high = 0.30f, float ball = 0.010f)
    {
        var m = new Mesh().Put(Ball(rod, 0.036f, 18, 0.7f), 0, y, -0.12f);
        foreach (var x in new[] { -left, right }) m.Cord([new(0, y, -0.12f), new(x, y + high, -0.15f)], 0.0045f, rod, 8).Put(Ball(tip, ball, 12), x, y + high, -0.15f);
        return m;
    }

    // ---- Shelves ----

    /// <summary>The boards of a part of the shelf, one for each line and one on top. What they are is made by the one who asks, from their upper side.</summary>
    private static Mesh Boards(int rows, float pitch, Func<int, float, Mesh> each) { var m = new Mesh(); for (var i = 0; i <= rows; i++) m.Put(each(i, Plan.ShelfLow + i * pitch)); return m; }
    /// <summary>The light under each board but the lowest.</summary>
    private static Mesh Lights(int rows, float pitch, float inset = 0.012f) => Boards(rows, pitch, (i, y) => i == 0 ? new() : Box(Matter.Strip, Plan.BayPost / 2 + Plan.BayStep / 2, y - Plan.Board - 0.002f, ShelfLip - 0.010f, Plan.BayStep - Plan.BayPost - inset * 2, 0.004f, 0.008f, 0.001f));
    private static float TopOf(int rows, float pitch) => Plan.ShelfLow + rows * pitch;
}
