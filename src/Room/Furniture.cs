using System.Numerics;
using System.Windows;
using System.Windows.Media;

namespace VibeCast.Retro.Room;

/// <summary>Where things stand. In metres; the middle of the television is at x = 0, and the wall behind everything at z = -0.8.</summary>
internal static class Plan
{
    public const float WallZ = -0.80f, TableY = 0.52f, TableFront = 0.13f, TvZ = -0.235f;
    public static readonly Vector3 TvScreen = new(0, TableY + 0.014f + 0.108f + 0.2025f, TvZ - 0.022f);
    public const float TvHalfW = 0.27f, TvHalfH = 0.2025f, TvBulge = 0.017f;
    /// <summary>Where the shelf begins, its front, and the inside of one part of it.</summary>
    public const float ShelfX = 0.90f, ShelfFront = -0.555f, BayWide = 0.90f, BayPost = 0.022f, ShelfLow = 0.10f, ShelfHigh = 1.36f, Board = 0.016f;
    public const float BayStep = BayWide + BayPost;
}

/// <summary>The room, its furniture and the television.</summary>
internal static class Furniture
{
    private static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY, Z = Vector3.UnitZ;

    /// <summary>The glass of a picture tube or a small screen. Its points know where they are in the picture.</summary>
    public static Mesh Pane(float halfW, float halfH, float over, int steps)
    {
        var m = new Mesh();
        for (var y = 0; y <= steps; y++)
            for (var x = 0; x <= steps; x++)
            {
                var c = new Vector2(x * 2f / steps - 1, y * 2f / steps - 1) * over;
                m.Vertices.Add(new(new(c.X * halfW, c.Y * halfH, 0), Z, c, (int)Matter.Tube));
            }
        for (var y = 0; y < steps; y++)
            for (var x = 0; x < steps; x++)
            {
                var a = y * (steps + 1) + x;
                m.Indices.AddRange([a, a + 1, a + steps + 2, a, a + steps + 2, a + steps + 1]);
            }
        return m;
    }

    /// <summary>Without its glass. The middle of the picture is at 0, 0.</summary>
    public static Mesh Television(Ink ink)
    {
        const float w = 0.70f, h = 0.560f, down = -0.0325f; // The picture sits a little above the middle.
        var m = new Mesh();
        Vector2[] Line(float inset, float r) => Mesh.Round(w - 2 * inset, h - 2 * inset, r, 8, 0, down);
        Vector2[] Hole(float out_, float r) => Mesh.Round(2 * Plan.TvHalfW + 2 * out_, 2 * Plan.TvHalfH + 2 * out_, r, 8);
        m.Skin([(Line(0.003f, 0.014f), -0.115f), (Line(0, 0.016f), -0.110f), (Line(0, 0.016f), 0.012f), (Line(0.0025f, 0.015f), 0.0185f), (Line(0.008f, 0.013f), 0.0215f), (Hole(0.026f, 0.040f), 0.0215f)], Matter.TvFront);
        // The dark frame that leads down to the glass.
        m.Skin([(Hole(0.026f, 0.040f), 0.0215f), (Hole(0.0225f, 0.038f), 0.0195f), (Hole(0.002f, 0.022f), 0.0005f), (Hole(-0.004f, 0.018f), -0.012f)], Matter.TvTrim);
        // Behind it the shell gets smaller, for the neck of the tube.
        Vector2[] Back(float ww, float hh, float r, float y) => Mesh.Round(ww, hh, r, 8, 0, y);
        m.Skin([(Back(0.30f, 0.26f, 0.03f, down - 0.02f), -0.475f), (Back(0.33f, 0.29f, 0.03f, down - 0.02f), -0.462f), (Back(0.42f, 0.37f, 0.035f, down - 0.015f), -0.36f), (Back(0.60f, 0.49f, 0.03f, down), -0.20f), (Back(0.672f, 0.535f, 0.022f, down), -0.135f), (Back(0.672f, 0.535f, 0.022f, down), -0.112f)], Matter.TvShell, back: true);
        for (var i = 0; i < 14; i++) m.Block(new(-0.13f + i * 0.02f, 0.198f, -0.19f), new(0.008f, 0.03f, 0.09f), 0, Matter.Hole);
        // Loudspeakers at both sides: slats with dark between them.
        foreach (var s in new[] { -1, 1 })
            for (var i = 0; i < 26; i++) m.Block(new(s * 0.3225f, 0.150f - i * 0.0125f, 0.0212f), new(0.026f, 0.0055f, 0.0016f), 0.0006f, Matter.Hole, 1);
        // A panel with buttons below.
        m.Block(new(0, down - h / 2 + 0.032f, 0.0205f), new(0.46f, 0.030f, 0.004f), 0.0018f, Matter.TvTrim, 2);
        for (var i = 0; i < 5; i++) m.Block(new(0.045f + i * 0.030f, down - h / 2 + 0.032f, 0.0232f), new(0.020f, 0.007f, 0.004f), 0.0015f, Matter.TvFront, 2);
        m.Put(new Mesh().Turned(Matter.TvFront, true, false, 28, (0.0095f, 0), (0.0095f, 0.0035f), (0.0085f, 0.0045f)), 0.212f, down - h / 2 + 0.032f, 0.022f);
        string[] names = ["MENU", "VOL −", "VOL +", "CH −", "CH +"];
        for (var i = 0; i < 5; i++) ink.Write(m, names[i], 0x9A9AA0, new(0.045f + i * 0.030f, down - h / 2 + 0.0415f, 0.0226f), X, Y, 0.0052f, false);
        ink.Write(m, "VIBECAST", 0xC8C8CC, new(0, down - h / 2 + 0.0585f, 0.0216f), X, Y, 0.0125f, true, "Arial");
        // Sockets for a camera.
        foreach (var (at, c) in new[] { (-0.205f, Matter.GenRed), (-0.188f, Matter.White), (-0.171f, Matter.GbaShell) }) m.Put(new Mesh().Turned(c, true, false, 18, (0.0048f, 0), (0.0048f, 0.002f), (0.0025f, 0.002f), (0.0025f, 0.0005f)), at, down - h / 2 + 0.032f, 0.0222f);
        foreach (var s in new[] { -1, 1 }) m.Block(new(s * 0.27f, down - h / 2 - 0.006f, -0.06f), new(0.06f, 0.016f, 0.10f), 0.003f, Matter.Rubber, 1);
        return m;
    }
    public static readonly Vector3 TvLed = new(-0.142f, -0.0325f - 0.28f + 0.032f, 0.0226f);

    public static Mesh Light(float size)
    {
        var m = new Mesh();
        return m.Turned(Matter.Led, true, false, 14, (size, 0), (size, size * 0.4f), (size * 0.7f, size * 0.9f));
    }

    /// <summary>Walls, floor and rug.</summary>
    public static Mesh Shell()
    {
        var m = new Mesh();
        m.Quad(new(0, 1.4f, Plan.WallZ), X * 120, Y * 2.9f, Matter.Wall);
        m.Quad(new(0, 0, 4), X * 120, -Z * 10, Matter.Floor);
        m.Block(new(0, 0.05f, Plan.WallZ + 0.008f), new(120, 0.10f, 0.016f), 0.004f, Matter.Skirting, 2);
        m.Quad(new(-0.05f, 0.012f, 0.95f), X * 2.6f, -Z * 1.6f, Matter.Rug);
        return m;
    }

    /// <summary>The low cabinet the television stands on.</summary>
    public static Mesh Table()
    {
        var m = new Mesh();
        const float l = -1.06f, r = 0.76f, back = Plan.WallZ + 0.02f, front = Plan.TableFront, top = Plan.TableY;
        var (mid, wide, deep) = ((l + r) / 2, r - l, front - back);
        m.Block(new(mid, top - 0.016f, (front + back) / 2), new(wide, 0.032f, deep), 0.005f, Matter.Wood, 3);
        m.Block(new(mid, 0.10f, (front + back) / 2 - 0.012f), new(wide - 0.05f, 0.024f, deep - 0.03f), 0.003f, Matter.Wood, 1);
        m.Block(new(mid, 0.295f, back + 0.02f), new(wide - 0.05f, 0.39f, 0.012f), 0, Matter.DarkWood);
        foreach (var x in new[] { l + 0.035f, l + wide / 3, r - wide / 3, r - 0.035f }) m.Block(new(x, 0.297f, (front + back) / 2 - 0.012f), new(0.022f, 0.39f, deep - 0.03f), 0.003f, Matter.Wood, 1);
        foreach (var x in new[] { l + 0.09f, r - 0.09f }) foreach (var z in new[] { back + 0.08f, front - 0.09f }) m.Put(new Mesh().Turned(Matter.DarkWood, true, true, 20, (0.017f, 0), (0.024f, 0.09f)), Matrix4x4.CreateRotationX(-MathF.PI / 2) * Matrix4x4.CreateTranslation(x, 0, z));
        // Drawers at both sides, an open part in the middle.
        foreach (var s in new[] { 0, 2 })
            for (var i = 0; i < 2; i++)
            {
                var x = l + wide / 6 + s * wide / 3;
                m.Block(new(x, 0.205f + i * 0.185f, front - 0.022f), new(wide / 3 - 0.036f, 0.174f, 0.018f), 0.003f, Matter.DarkWood, 2);
                m.Put(new Mesh().Turned(Matter.LampFoot, true, false, 20, (0.006f, 0), (0.006f, 0.012f), (0.012f, 0.016f), (0.012f, 0.021f), (0.009f, 0.024f)), x, 0.205f + i * 0.185f, front - 0.013f);
            }
        return m;
    }

    /// <summary>A lamp with a cloth shade. Its bulb is at the place the light comes from.</summary>
    public static Mesh Lamp()
    {
        var up = Matrix4x4.CreateRotationX(-MathF.PI / 2);
        var m = new Mesh();
        m.Put(new Mesh().Turned(Matter.LampFoot, true, true, 40, (0.075f, 0), (0.075f, 0.008f), (0.068f, 0.014f), (0.020f, 0.022f), (0.012f, 0.040f), (0.011f, 0.14f), (0.024f, 0.18f), (0.030f, 0.21f), (0.022f, 0.24f), (0.009f, 0.27f), (0.008f, 0.40f)), up);
        const int n = 48;
        for (var side = 0; side < 2; side++)
        {
            var first = m.Vertices.Count;
            for (var i = 0; i <= n; i++)
                foreach (var (r, y, v) in new[] { (0.150f, 0.345f, 0f), (0.105f, 0.565f, 1f) })
                {
                    var (s, c) = MathF.SinCos(MathF.Tau * i / n);
                    m.Vertices.Add(new(new(c * (r - side * 0.002f), y, s * (r - side * 0.002f)), Vector3.Normalize(new(c, 0.2f, s)) * (side == 0 ? 1 : -1), new((float)i / n, v), (int)Matter.LampShade));
                }
            for (var i = 0; i < n; i++)
            {
                var a = first + i * 2;
                if (side == 0) m.Indices.AddRange([a, a + 1, a + 3, a, a + 3, a + 2]); else m.Indices.AddRange([a, a + 3, a + 1, a, a + 2, a + 3]);
            }
        }
        return m;
    }

    public static Mesh Plant()
    {
        var m = new Mesh();
        var up = Matrix4x4.CreateRotationX(-MathF.PI / 2);
        m.Put(new Mesh().Turned(Matter.Pot, false, true, 36, (0.10f, 0), (0.135f, 0.22f), (0.145f, 0.225f), (0.145f, 0.255f), (0.130f, 0.255f), (0.125f, 0.20f)), up);
        m.Put(new Mesh().Fill(Mesh.Circle(0.126f, 24), 0.225f, true, Matter.Hole), up);
        var chance = new Random(7);
        for (var i = 0; i < 26; i++)
        {
            var (turn, lean, tall) = (i * 2.399f + (float)chance.NextDouble() * 0.4f, 0.18f + 0.75f * (float)chance.NextDouble(), 0.42f + 0.42f * (float)chance.NextDouble());
            var wide = 0.020f + 0.014f * (float)chance.NextDouble();
            const int steps = 14;
            var first = m.Vertices.Count;
            for (var side = 0; side < 2; side++)
                for (var s = 0; s <= steps; s++)
                {
                    var t = (float)s / steps;
                    var a = lean * t * t * 1.7f + 0.08f;
                    var way = new Vector3(MathF.Cos(turn), 0, MathF.Sin(turn));
                    var at = Vector3.UnitY * (0.20f + tall * t * MathF.Cos(a * 0.55f)) + way * (tall * t * MathF.Sin(a) + 0.03f);
                    var across = Vector3.Cross(way, Vector3.UnitY) * wide * MathF.Sin(MathF.PI * (0.08f + 0.92f * t)) * 1.1f;
                    var n = Vector3.Normalize(Vector3.UnitY * MathF.Sin(a) * 0.9f - way * MathF.Cos(a) * 0.6f + Vector3.UnitY * 0.3f) * (side == 0 ? 1 : -1);
                    m.Vertices.Add(new(at - across, Vector3.Normalize(n - across * 9), new(0, t), (int)Matter.Leaf));
                    m.Vertices.Add(new(at + across, Vector3.Normalize(n + across * 9), new(1, t), (int)Matter.Leaf));
                }
            for (var side = 0; side < 2; side++)
                for (var s = 0; s < steps; s++)
                {
                    var a = first + (side * (steps + 1) + s) * 2;
                    if (side == 0) m.Indices.AddRange([a, a + 2, a + 1, a + 1, a + 2, a + 3]); else m.Indices.AddRange([a, a + 1, a + 2, a + 1, a + 3, a + 2]);
                }
        }
        return m;
    }

    /// <summary>One part of the shelf with this many boards, from the left edge of its left post.</summary>
    public static Mesh Bay(int rows, float pitch)
    {
        var m = new Mesh();
        const float back = Plan.WallZ + 0.004f, front = Plan.ShelfFront + 0.012f, deep = front - back, mid = (front + back) / 2;
        var top = Plan.ShelfLow + rows * pitch;
        m.Block(new(Plan.BayPost / 2, (top + 0.02f) / 2, mid), new(Plan.BayPost, top + 0.02f, deep), 0.002f, Matter.Wood, 1);
        m.Quad(new(Plan.BayPost + Plan.BayWide / 2, top / 2 + 0.03f, back + 0.004f), X * Plan.BayWide, Y * top, Matter.DarkWood);
        // Right behind the boxes, so that the light of the shelves is seen on it.
        m.Quad(new(Plan.BayPost + Plan.BayWide / 2, (top + Plan.ShelfLow) / 2, Plan.ShelfFront - 0.112f), X * Plan.BayWide, Y * (top - Plan.ShelfLow), Matter.Panel);
        for (var i = 0; i <= rows; i++) m.Block(new(Plan.BayPost + Plan.BayWide / 2, Plan.ShelfLow + i * pitch - Plan.Board / 2, mid), new(Plan.BayWide, Plan.Board, deep - 0.003f), 0.002f, Matter.Wood, 1);
        for (var i = 0; i < rows; i++)
        {
            // A rail in front of the boxes, and a strip of light under the board above them.
            m.Block(new(Plan.BayPost + Plan.BayWide / 2, Plan.ShelfLow + i * pitch + 0.003f, front - 0.006f), new(Plan.BayWide, 0.006f, 0.0025f), 0.0008f, Matter.Sign, 1);
            m.Block(new(Plan.BayPost + Plan.BayWide / 2, Plan.ShelfLow + (i + 1) * pitch - Plan.Board - 0.002f, front - 0.010f), new(Plan.BayWide - 0.02f, 0.004f, 0.008f), 0.001f, Matter.Strip, 1);
        }
        m.Block(new(Plan.BayPost + Plan.BayWide / 2, (Plan.ShelfLow - Plan.Board) / 2, front - 0.03f), new(Plan.BayWide, Plan.ShelfLow - Plan.Board, 0.014f), 0, Matter.Wood);
        // A board on top that sticks out a little, for the sign.
        m.Block(new(Plan.BayPost + Plan.BayWide / 2, top + 0.032f, mid + 0.004f), new(Plan.BayStep + 0.002f, 0.064f, deep + 0.008f), 0.002f, Matter.Wood, 1);
        return m;
    }
    public static Mesh BayEnd(int rows, float pitch) => new Mesh().Block(new(Plan.BayPost / 2, (Plan.ShelfLow + rows * pitch + 0.064f) / 2, (Plan.WallZ + Plan.ShelfFront) / 2 + 0.008f), new(Plan.BayPost, Plan.ShelfLow + rows * pitch + 0.064f, Plan.ShelfFront - Plan.WallZ + 0.012f), 0.002f, Matter.Wood, 1);

    /// <summary>A plate for the name of a part of the shelf. Its words are painted as the back of a box is, so they run along its length.</summary>
    public static Mesh Sign()
    {
        var m = new Mesh();
        m.Block(new(0, 0, 0), new(0.196f, 0.053f, 0.003f), 0.0014f, Matter.Sign, 2);
        var a = m.Vertices.Count;
        foreach (var (x, y, u, v) in new[] { (-1, -1, 1f, 1f), (1, -1, 1f, 0f), (1, 1, 0f, 0f), (-1, 1, 0f, 1f) }) m.Vertices.Add(new(new(x * 0.094f, y * 0.0235f, 0.0018f), Z, new(u, v), (int)Matter.Spine));
        m.Indices.AddRange([a, a + 1, a + 2, a, a + 2, a + 3]);
        return m;
    }

    /// <summary>For the favourites, on the edge of the board below them.</summary>
    public static Mesh Star() =>
        new Mesh().Plate([.. Enumerable.Range(0, 10).Select(i => { var (s, c) = MathF.SinCos(MathF.PI / 2 + i * MathF.PI / 5); var r = i % 2 == 0 ? 0.0105f : 0.0047f; return new Vector2(c * r, s * r); })], 0.004f, 0.0006f, Matter.Star, 2);

    /// <summary>A framed print for the wall.</summary>
    public static Mesh Print(Ink ink, int which)
    {
        var m = new Mesh();
        m.Block(new(0, 0, 0.006f), new(0.44f, 0.58f, 0.012f), 0.002f, Matter.TvTrim, 1);
        ink.Draw(m, 300, 400, d =>
        {
            var (sky, low, sun) = which == 0 ? (0x1B2A49u, 0xE0705Au, 0xF6C667u) : (0x23395Bu, 0x8FB8A8u, 0xF2E3BCu);
            var g = new LinearGradientBrush(Ink.Solid(sky).Color, Ink.Solid(low).Color, 90);
            d.DrawRectangle(Ink.Solid(0xEFE9DC), null, new Rect(0, 0, 300, 400));
            d.PushClip(new RectangleGeometry(new Rect(26, 26, 248, 348)));
            d.DrawRectangle(g, null, new Rect(26, 26, 248, 348));
            d.DrawEllipse(Ink.Solid(sun), null, new Point(150, 210), 62, 62);
            if (which == 0)
                for (var i = 0; i < 6; i++) d.DrawRectangle(new SolidColorBrush(Ink.Solid(low).Color), null, new Rect(60, 214 + i * 11, 180, 2 + i));
            for (var i = 0; i < 4; i++)
            {
                var hill = new StreamGeometry();
                using (var c = hill.Open())
                {
                    c.BeginFigure(new(0, 400), true, true);
                    for (var x = 0; x <= 300; x += 6) c.LineTo(new(x, 262 + i * 30 + Math.Sin(x * (0.016 + i * 0.006) + i * 2 + which) * (26 - i * 4)), true, true);
                    c.LineTo(new(300, 400), true, true);
                }
                d.DrawGeometry(Ink.Solid(sky, 0.35 + i * 0.2), null, hill);
            }
            d.Pop();
        }, new(0, 0, 0.0121f), X, Y, 0.54f);
        return m;
    }
}
