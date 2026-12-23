using System.Numerics;
using System.Windows;
using System.Windows.Media;

namespace VibeCast.Retro.Room;

/// <summary>One thing that belongs to a room of some years.</summary>
/// <param name="AtEnd">It stands at the right end of the room, and its x is counted from where the bookcase ends.</param>
internal sealed record Prop(Mesh Shape, Matrix4x4 At, bool AtEnd = false, bool NoShadow = false)
{
    /// <summary>What it does at a time, before it is put into its place.</summary>
    public Func<float, Matrix4x4>? Moves { get; init; }
    /// <summary>Where it is on its way at a time, seen from its place, and how large it is there.</summary>
    public Func<float, Era, (Vector3 At, float Size)>? Travel { get; init; }
    /// <summary>It belongs to the desk or the seat, and is gone when a machine stands there, see <see cref="Kit.Stands"/>. Null when that is told by its place.</summary>
    public bool? Desk { get; init; }
    /// <summary>It is there once for each part of the bookcase that is in the room.</summary>
    public bool InBays { get; init; }
    /// <summary>There is one of it after each such distance, along the whole bookcase, and it goes along when that slides.</summary>
    public float Every { get; init; }
    public Vector3 Tint { get; init; } = new(0.5f);
    /// <summary>How it bends by itself: how far, how fast, when, and which way: 1 like grass, from its foot, 2 like a fish, 3 like a bell of a jellyfish, 4 like a flag that hangs, 5 like wings. See Place in room.hlsl.</summary>
    public Vector4 Sway { get; init; }
}

/// <summary>What lies, hangs and stands around in each room. All of it is made here; no brand and no picture is anybody else's.</summary>
internal static class Dressing
{
    private static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY, Z = Vector3.UnitZ;
    private const float Top = Plan.TableY, Wall = Plan.WallZ, Deg = MathF.PI / 180;
    private static readonly Matrix4x4 Up = Mesh.Lying;
    private static Matrix4x4 At(float x, float y, float z, float yaw = 0) => Matrix4x4.CreateRotationY(yaw * Deg) * Matrix4x4.CreateTranslation(x, y, z);

    public static List<Prop> Of(Era era, Ink ink) => [.. Everywhere(), .. era.Id switch { "80s" => Eighties(ink), "early90s" => Early(ink), "late90s" => Late(ink), _ => New(ink) }];

    /// <summary>For boards on which no games stand: small groups of things, each no deeper than a box.</summary>
    public static Mesh[] Fillers(Ink ink)
    {
        static Mesh Small(Mesh m, float by, float x = 0, float turn = 0) => new Mesh().Put(m, Matrix4x4.CreateScale(by) * At(x, 0, 0, turn));
        return
        [
            Small(Books(11, 9, 0.30f), 0.70f), Small(Books(23, 6, 0.24f), 0.66f), Small(Tapes(ink, 3), 0.80f, 0, 3), Small(Cassettes(ink), 1, 0, 8), Small(Puzzle(), 0.9f, 0, 28),
            Small(Discs(7), 0.80f, 0, -6), Small(Mug(Matter.Teal), 0.9f, 0, 30), Small(Ball(), 0.42f).Bend(p => p with { Y = p.Y + 0.0505f }),
        ];
    }

    private static IEnumerable<Prop> Everywhere()
    {
        yield return new(Window(), Matrix4x4.CreateRotationY(MathF.PI / 2) * Matrix4x4.CreateTranslation(Era.WindowAt), NoShadow: true);
        yield return new(Couch(), At(0.15f, 0, 2.42f, 180));
        // Where the television gets its power.
        var plug = new Mesh().Block(Vector3.Zero, new(0.070f, 0.115f, 0.006f), 0.002f, Matter.Cream, 2);
        foreach (var y in new[] { -0.024f, 0.024f }) { plug.Block(new(-0.007f, y, 0.0028f), new(0.0025f, 0.010f, 0.002f), 0, Matter.Hole); plug.Block(new(0.007f, y, 0.0028f), new(0.0025f, 0.010f, 0.002f), 0, Matter.Hole); }
        yield return new(plug, At(0.83f, 0.33f, Wall + 0.003f), NoShadow: true);
    }

    private static IEnumerable<Prop> Eighties(Ink ink)
    {
        yield return new(Poster(ink, 0.50f, 0.66f, true, Laser), At(-0.70f, 1.47f, Wall));
        yield return new(Poster(ink, 0.60f, 0.42f, true, Mountains), At(0.52f, 1.50f, Wall));
        yield return new(Boombox(ink), At(-0.79f, Top, -0.06f, 24));
        yield return new(Recorder(ink), At(-0.15f, 0.112f, -0.10f));
        yield return new(Tapes(ink, 5), At(-0.15f, 0.198f, -0.13f, 4));
        yield return new(Puzzle(), At(0.665f, Top, -0.32f, 31));
        yield return new(Books(3, 7, 0.24f), At(0.44f, Top, -0.60f));
        yield return new(Mug(Matter.Orange), At(-0.47f, Top, 0.045f, 40));
        yield return new(Furniture.Plant(), At(-1.45f, 0, -0.42f));
        yield return new(Bag(Matter.ClothB), At(-1.30f, 0, 0.62f, 20));
        yield return new(Magazines(ink, 4), At(-0.55f, 0.014f, 0.62f, -18));
        yield return new(Speaker(), At(0.33f, 0, -0.55f, -7), true);
        yield return new(Record(ink), Matrix4x4.CreateRotationX(-0.16f) * At(0.62f, 0.158f, -0.66f, -14), true);
        yield return new(Poster(ink, 0.50f, 0.66f, true, Sunset), At(0.46f, 1.52f, Wall), true);
        yield return new(Poster(ink, 0.70f, 0.48f, true, Mountains), At(Era.Beyond, 1.48f, 0.55f, -90), true);
    }

    private static IEnumerable<Prop> Early(Ink ink)
    {
        yield return new(Poster(ink, 0.46f, 0.66f, false, Shapes), Matrix4x4.CreateRotationZ(0.02f) * At(-0.62f, 1.07f, Wall));
        yield return new(Poster(ink, 0.52f, 0.36f, false, Skate), Matrix4x4.CreateRotationZ(-0.035f) * At(-0.06f, 1.255f, Wall));
        yield return new(Poster(ink, 0.36f, 0.50f, false, Dinosaur), Matrix4x4.CreateRotationZ(0.03f) * At(0.62f, 1.16f, Wall));
        yield return new(Lava(), At(0.60f, Top, -0.56f));
        yield return new(Alarm("4:15", Matter.GlowRed), At(-0.55f, Top, -0.10f, 22));
        yield return new(Can(ink, 0xD5447F, "FIZZ"), At(-0.43f, Top, 0.055f, 30));
        yield return new(Cassettes(ink), At(0.68f, Top, -0.33f, -20));
        yield return new(Recorder(ink), At(-0.15f, 0.112f, -0.10f));
        yield return new(Tapes(ink, 3), At(-0.20f, 0.198f, -0.13f, -6));
        yield return new(Magazines(ink, 5), At(-0.60f, 0.014f, 0.58f, 12));
        yield return new(Ball(), At(-1.35f, 0.12f, -0.30f, 25));
        yield return new(Bag(Matter.Cloth), At(-1.42f, 0, 0.62f, -15));
        yield return new(Board(), Matrix4x4.CreateRotationZ(-MathF.PI / 2 + 0.10f) * Matrix4x4.CreateRotationY(MathF.PI - 0.35f) * Matrix4x4.CreateTranslation(0.22f, 0.41f, -0.68f), true);
        yield return new(Bag(Matter.ClothB), At(0.62f, 0, -0.25f, 80), true);
        yield return new(Poster(ink, 0.46f, 0.66f, false, Space), At(0.52f, 1.12f, Wall), true);
        yield return new(Poster(ink, 0.46f, 0.62f, false, Laser), At(Era.Beyond, 1.10f, 0.45f, -90), true);
    }

    private static IEnumerable<Prop> Late(Ink ink)
    {
        yield return new(Poster(ink, 0.46f, 0.66f, false, Tunnel), Matrix4x4.CreateRotationZ(-0.02f) * At(-0.52f, 1.27f, Wall));
        yield return new(Poster(ink, 0.40f, 0.56f, false, Space), Matrix4x4.CreateRotationZ(0.025f) * At(0.60f, 1.22f, Wall));
        yield return new(Bulbs(), Matrix4x4.Identity, NoShadow: true);
        yield return new(Lava(), At(0.63f, Top, -0.58f));
        yield return new(Discs(9), At(0.62f, Top, -0.30f, -12));
        yield return new(Can(ink, 0x2F9E57, "BOLT"), At(-0.45f, Top, 0.050f, -20));
        yield return new(Can(ink, 0x2B62C0, "KOLA"), At(-0.52f, Top, -0.03f, 60));
        yield return new(Alarm("11:47", Matter.GlowGreen), At(-0.60f, Top, -0.12f, 20));
        yield return new(Recorder(ink), At(-0.15f, 0.112f, -0.10f));
        yield return new(Magazines(ink, 6), At(-0.62f, 0.014f, 0.55f, 20));
        yield return new(Bag(Matter.ClothB), At(-1.40f, 0, 0.55f, 30));
        yield return new(Tower(), At(0.20f, 0, -0.68f), true);
        yield return new(Guitar(), Matrix4x4.CreateRotationX(-0.17f) * Matrix4x4.CreateRotationZ(0.05f) * Matrix4x4.CreateTranslation(0.60f, 0.25f, -0.56f), true);
        yield return new(Poster(ink, 0.60f, 0.42f, false, Skate), At(Era.Beyond, 1.15f, 0.45f, -90), true);
    }

    private static IEnumerable<Prop> New(Ink ink)
    {
        yield return new(Poster(ink, 0.50f, 0.66f, true, Bands), At(-0.78f, 1.30f, Wall));
        yield return new(Poster(ink, 0.34f, 0.46f, true, Tunnel), At(0.60f, 1.24f, Wall));
        yield return new(Recorder(ink, true), At(-0.15f, 0.112f, -0.10f));
        yield return new(Books(5, 9, 0.30f), At(0.40f, Top, -0.62f));
        yield return new(Discs(6), At(0.66f, Top, -0.32f, -16));
        yield return new(Mug(Matter.White), At(-0.47f, Top, 0.045f, 60));
        yield return new(Phones(), At(-0.62f, Top, -0.04f, 32));
        yield return new(Furniture.Plant(), At(-1.42f, 0, -0.40f));
        yield return new(Bag(Matter.Cloth), At(-1.38f, 0, 0.68f, 10));
        yield return new(Speaker(true), At(0.26f, 0, -0.58f, -8), true);
        yield return new(Guitar(), Matrix4x4.CreateRotationX(-0.17f) * Matrix4x4.CreateRotationZ(-0.04f) * Matrix4x4.CreateTranslation(0.66f, 0.25f, -0.56f), true);
        yield return new(Poster(ink, 0.60f, 0.60f, true, Bands), At(Era.Beyond, 1.12f, 0.50f, -90), true);
        yield return new(Poster(ink, 0.50f, 0.66f, true, Mountains), At(0.46f, 1.32f, Wall), true);
    }

    // ---- Pictures for the walls ----

    private delegate void Painter(DrawingContext d, double w, double h);
    private static Brush B(uint c, double a = 1) => Ink.Solid(c, a);
    private static LinearGradientBrush Fade(uint a, uint b, double way = 90) => new(Ink.Solid(a).Color, Ink.Solid(b).Color, way);
    private static void Path(DrawingContext d, Brush b, params double[] p)
    {
        var g = new StreamGeometry();
        using (var c = g.Open()) { c.BeginFigure(new(p[0], p[1]), true, true); for (var i = 2; i < p.Length; i += 2) c.LineTo(new(p[i], p[i + 1]), true, true); }
        d.DrawGeometry(b, null, g);
    }
    private static void Words(DrawingContext d, string t, double size, uint c, double x, double y, bool slanted = false, string font = "Arial Black")
    {
        var f = Ink.Text(t, size, B(c), true, font, slanted);
        d.DrawText(f, new(x - f.Width / 2, y));
    }

    private static void Laser(DrawingContext d, double w, double h)
    {
        d.DrawRectangle(Fade(0x12082E, 0x7A1D6E), null, new(0, 0, w, h));
        d.DrawEllipse(Fade(0xFFD24A, 0xF0386E), null, new(w / 2, h * 0.46), w * 0.30, w * 0.30);
        for (var i = 0; i < 6; i++) d.DrawRectangle(B(0x4A1558), null, new(0, h * 0.47 + i * h * 0.032, w, 2 + i * 1.6));
        d.DrawRectangle(B(0x140A30), null, new(0, h * 0.66, w, h));
        var pen = new Pen(B(0x35E0E8), 2);
        for (var i = -9; i <= 9; i++) d.DrawLine(pen, new(w / 2 + i * w * 0.045, h * 0.66), new(w / 2 + i * w * 0.30, h));
        for (var i = 0; i < 8; i++) { var y = h * (0.66 + 0.34 * Math.Pow(i / 7.0, 2)); d.DrawLine(pen, new(0, y), new(w, y)); }
        Words(d, "LASER GRID", w * 0.115, 0xF7F2FF, w / 2, h * 0.07, true);
    }
    private static void Mountains(DrawingContext d, double w, double h)
    {
        d.DrawRectangle(Fade(0xF1C98A, 0xE08A5A), null, new(0, 0, w, h));
        d.DrawEllipse(B(0xFFF0CC), null, new(w * 0.68, h * 0.30), h * 0.10, h * 0.10);
        var chance = new Random(3);
        for (var k = 0; k < 4; k++)
        {
            var p = new List<double> { 0, h };
            for (var i = 0; i <= 14; i++) p.AddRange([w * i / 14, h * (0.42 + k * 0.14) - h * (0.16 - k * 0.025) * chance.NextDouble() * (i % 2 == 0 ? 1 : 0.3)]);
            p.AddRange([w, h]);
            Path(d, B(new[] { 0xB4705Au, 0x8A4C4Eu, 0x5B3444u, 0x33212Eu }[k]), [.. p]);
        }
    }
    private static void Sunset(DrawingContext d, double w, double h)
    {
        d.DrawRectangle(B(0xEBDDBB), null, new(0, 0, w, h));
        uint[] c = [0xB6402B, 0xD9772E, 0xE9AE43, 0x5C7F6B, 0x2F4E57];
        for (var i = 0; i < 5; i++) d.DrawEllipse(B(c[i]), null, new(w / 2, h * 0.62), w * (0.42 - i * 0.075), w * (0.42 - i * 0.075));
        d.DrawRectangle(B(0xEBDDBB), null, new(0, h * 0.62, w, h));
        for (var i = 0; i < 5; i++) d.DrawRectangle(B(c[i]), null, new(w * 0.08, h * 0.65 + i * h * 0.040, w * 0.84, h * 0.030));
    }
    private static void Shapes(DrawingContext d, double w, double h)
    {
        d.DrawRectangle(B(0xF2EAD8), null, new(0, 0, w, h));
        var chance = new Random(12);
        uint[] c = [0xE8345E, 0x16A5A0, 0xF6A81C, 0x4B2C82, 0x191923];
        for (var i = 0; i < 26; i++)
        {
            var (x, y, r) = (chance.NextDouble() * w, chance.NextDouble() * h * 0.80, w * (0.05 + 0.10 * chance.NextDouble()));
            var b = B(c[i % 5]);
            switch (i % 4)
            {
                case 0: Path(d, b, x, y - r, x + r, y + r * 0.8, x - r, y + r * 0.8); break;
                case 1: d.DrawEllipse(null, new Pen(b, r * 0.35), new(x, y), r * 0.8, r * 0.8); break;
                case 2: for (var k = 0; k < 4; k++) d.DrawLine(new Pen(b, r * 0.24), new(x + k * r * 0.5, y + (k % 2) * r * 0.6), new(x + (k + 1) * r * 0.5, y + ((k + 1) % 2) * r * 0.6)); break;
                default: for (var k = 0; k < 9; k++) d.DrawEllipse(b, null, new(x + k % 3 * r * 0.5, y + k / 3 * r * 0.5), r * 0.10, r * 0.10); break;
            }
        }
        d.DrawRectangle(B(0x191923), null, new(0, h * 0.84, w, h * 0.16));
        Words(d, "TOTALLY!", w * 0.15, 0xF6A81C, w / 2, h * 0.855, true);
    }
    private static void Skate(DrawingContext d, double w, double h)
    {
        d.DrawRectangle(Fade(0x18B0B0, 0xF2E14C, 20), null, new(0, 0, w, h));
        for (var i = 0; i < 14; i++) Path(d, B(0xE8345E, i % 2 == 0 ? 0.9 : 0), w / 2, h * 0.55, w / 2 + w * Math.Cos(i * Math.PI / 7), h * 0.55 + w * Math.Sin(i * Math.PI / 7), w / 2 + w * Math.Cos((i + 1) * Math.PI / 7), h * 0.55 + w * Math.Sin((i + 1) * Math.PI / 7));
        d.PushTransform(new RotateTransform(-17, w / 2, h / 2));
        d.DrawRoundedRectangle(B(0x14141C), null, new(w * 0.18, h * 0.48, w * 0.64, h * 0.11), h * 0.05, h * 0.05);
        foreach (var x in new[] { 0.30, 0.70 }) d.DrawEllipse(B(0xF7F3E6), null, new(w * x, h * 0.65), h * 0.052, h * 0.052);
        d.Pop();
        Words(d, "SHRED", w * 0.17, 0x14141C, w / 2, h * 0.04, true);
    }
    private static void Dinosaur(DrawingContext d, double w, double h)
    {
        d.DrawRectangle(Fade(0x173A2B, 0x6FA23C), null, new(0, 0, w, h));
        d.DrawEllipse(B(0xF2E7A4), null, new(w * 0.72, h * 0.24), w * 0.15, w * 0.15);
        string[] it = ["......####.", "......#.###", "......#####", "......###..", "#....#####.", "##..#####.#", "#########..", ".########..", "..######...", "...##.##...", "...#...#...", "...##..##.."];
        for (var y = 0; y < it.Length; y++) for (var x = 0; x < it[y].Length; x++) if (it[y][x] == '#') d.DrawRectangle(B(0x0D1C16), null, new(w * (0.12 + x * 0.070), h * (0.34 + y * 0.040), w * 0.0705, h * 0.0405));
        Path(d, B(0x0D1C16), 0, h, 0, h * 0.84, w * 0.4, h * 0.80, w, h * 0.86, w, h);
        Words(d, "ROAR", w * 0.20, 0xF2E7A4, w / 2, h * 0.03);
    }
    private static void Space(DrawingContext d, double w, double h)
    {
        d.DrawRectangle(Fade(0x05060F, 0x1C1440), null, new(0, 0, w, h));
        var chance = new Random(8);
        for (var i = 0; i < 160; i++) d.DrawEllipse(B(0xFFFFFF, 0.2 + 0.8 * chance.NextDouble()), null, new(chance.NextDouble() * w, chance.NextDouble() * h), 0.6 + chance.NextDouble(), 0.6 + chance.NextDouble());
        d.DrawEllipse(Fade(0xE9B26A, 0x7A3550, 40), null, new(w * 0.52, h * 0.52), w * 0.27, w * 0.27);
        d.PushTransform(new RotateTransform(-18, w * 0.52, h * 0.52));
        d.DrawEllipse(null, new Pen(B(0xF3DDB0, 0.85), w * 0.030), new(w * 0.52, h * 0.52), w * 0.44, w * 0.09);
        d.Pop();
        d.PushClip(new RectangleGeometry(new(0, 0, w, h * 0.50)));
        d.DrawEllipse(Fade(0xE9B26A, 0x7A3550, 40), null, new(w * 0.52, h * 0.52), w * 0.268, w * 0.268);
        d.Pop();
        d.DrawEllipse(B(0x8EA6D8), null, new(w * 0.20, h * 0.22), w * 0.055, w * 0.055);
        Words(d, "THE OUTER WORLDS", w * 0.072, 0xE8E4F5, w / 2, h * 0.90, false, "Arial");
    }
    private static void Tunnel(DrawingContext d, double w, double h)
    {
        d.DrawRectangle(B(0x0B0C12), null, new(0, 0, w, h));
        for (var i = 0; i < 17; i++)
        {
            var r = 1 - i / 17.0;
            d.PushTransform(new RotateTransform(i * 7, w / 2, h * 0.46));
            d.DrawRectangle(B(i % 2 == 0 ? 0xD8401Fu : 0x12131Au), null, new(w / 2 - w * 0.72 * r, h * 0.46 - w * 0.72 * r, w * 1.44 * r, w * 1.44 * r));
            d.Pop();
        }
        d.DrawRectangle(B(0x0B0C12), null, new(0, h * 0.86, w, h * 0.14));
        Words(d, "FREQUENCY", w * 0.108, 0xE9E6DF, w / 2, h * 0.885);
    }
    private static void Bands(DrawingContext d, double w, double h)
    {
        d.DrawRectangle(B(0xE6E2D9), null, new(0, 0, w, h));
        uint[] c = [0x1F2A3A, 0x8E2F2A, 0xD08A3A, 0x7E8F8A, 0x1F2A3A];
        d.PushTransform(new RotateTransform(-32, w / 2, h / 2));
        for (var i = 0; i < 9; i++) d.DrawRectangle(B(c[i % 5]), null, new(-w * 0.2 + i * i * 2.0, h * (0.10 + i * 0.095), w * 1.5 - i * 22, h * 0.052));
        d.Pop();
    }

    /// <summary>On the wall, in a frame or held by four pins.</summary>
    private static Mesh Poster(Ink ink, float w, float h, bool framed, Painter paint)
    {
        var m = new Mesh();
        const int px = 520;
        var (pw, ph) = ((double)px, px * h / w);
        if (framed)
        {
            foreach (var (x, y, ww, hh) in new[] { (0f, h / 2, w + 0.036f, 0.018f), (0f, -h / 2, w + 0.036f, 0.018f), (w / 2, 0f, 0.018f, h), (-w / 2, 0f, 0.018f, h) }) m.Block(new(x + (ww < 0.02f ? Math.Sign(x) * 0.009f : 0), y + (hh < 0.02f ? Math.Sign(y) * 0.009f : 0), 0.010f), new(ww, hh, 0.020f), 0.003f, Matter.DarkWood, 2);
            m.Quad(new(0, 0, 0.004f), X * w, Y * h, Matter.Paper);
            ink.Draw(m, pw, ph, d => { d.DrawRectangle(B(0xEDE7DA), null, new(0, 0, pw, ph)); d.PushTransform(new TranslateTransform(pw * 0.085, pw * 0.085)); d.PushClip(new RectangleGeometry(new(0, 0, pw * 0.83, ph - pw * 0.17))); paint(d, pw * 0.83, ph - pw * 0.17); d.Pop(); d.Pop(); }, new(0, 0, 0.0045f), X, Y, h);
        }
        else
        {
            // Paper that never lies quite flat: its corners come off the wall a little.
            const int n = 14;
            var first = m.Vertices.Count;
            for (var j = 0; j <= n; j++) for (var i = 0; i <= n; i++)
            {
                var (u, v) = (i * 2f / n - 1, j * 2f / n - 1);
                var off = 0.0025f + 0.010f * MathF.Pow(Math.Abs(u * v), 4) + 0.0016f * MathF.Sin(u * 3 + v * 2);
                m.Vertices.Add(new(new(u * w / 2, v * h / 2, off), Vector3.Normalize(new(-0.06f * MathF.Pow(u, 3) * MathF.Pow(Math.Abs(v), 4), -0.06f * MathF.Pow(v, 3) * MathF.Pow(Math.Abs(u), 4), 1)), new((u + 1) / 2, (1 - v) / 2), (int)Matter.Paper));
            }
            for (var j = 0; j < n; j++) for (var i = 0; i < n; i++) { var a = first + j * (n + 1) + i; m.Indices.AddRange([a, a + 1, a + n + 2, a, a + n + 2, a + n + 1]); }
            var on = new Mesh();
            ink.Draw(on, pw, ph, d => paint(d, pw, ph), Vector3.Zero, X, Y, h);
            var (lo, hi) = (on.Vertices[0].Uv, on.Vertices[2].Uv);
            var start = m.Vertices.Count;
            for (var k = first; k < start; k++) { var p = m.Vertices[k]; m.Vertices.Add(new(p.At + new Vector3(0, 0, 0.0005f), p.Normal, new(Ease.Mix(lo.X, hi.X, p.Uv.X), Ease.Mix(hi.Y, lo.Y, p.Uv.Y)), (int)Matter.Decal)); }
            var count = m.Indices.Count;
            for (var k = 0; k < count; k++) m.Indices.Add(m.Indices[k] - first + start);
            foreach (var sx in new[] { -1, 1 }) foreach (var sy in new[] { -1, 1 }) m.Put(new Mesh().Turned(sx * sy > 0 ? Matter.Red : Matter.Yellow, true, false, 14, (0.0045f, 0), (0.0045f, 0.004f), (0.003f, 0.007f)), sx * (w / 2 - 0.014f), sy * (h / 2 - 0.014f), 0.004f);
        }
        return m;
    }

    // ---- Large things ----

    private static Mesh Window()
    {
        var m = new Mesh();
        const float w = Era.WindowHalfWide, h = Era.WindowHalfHigh;
        m.Quad(new(0, 0, 0.006f), X * 2 * w, Y * 2 * h, Matter.Glass);
        foreach (var s in new[] { -1, 1 })
        {
            m.Block(new(s * (w + 0.035f), 0, 0.016f), new(0.075f, 2 * h + 0.15f, 0.034f), 0.005f, Matter.Skirting, 2);
            m.Block(new(0, s * (h + 0.035f), 0.018f), new(2 * w + 0.15f, 0.075f, 0.038f), 0.005f, Matter.Skirting, 2);
            // Curtains, with folds.
            var line = new List<Vector2>();
            const int n = 60;
            for (var i = 0; i <= n; i++) line.Add(new(i * 0.42f / n, 0.102f + 0.024f * MathF.Sin(i * 0.95f) + 0.008f * MathF.Sin(i * 2.3f)));
            for (var i = n; i >= 0; i--) line.Add(new(i * 0.42f / n, 0.092f + 0.024f * MathF.Sin(i * 0.95f) + 0.008f * MathF.Sin(i * 2.3f)));
            var fold = new Mesh().Skin([([.. line.Select(p => new Vector2(p.X, -p.Y)).Reverse()], -h - 0.34f), ([.. line.Select(p => new Vector2(p.X, -p.Y)).Reverse()], h + 0.16f)], Matter.Cloth);
            m.Put(fold, Mesh.Lying * Matrix4x4.CreateTranslation(s > 0 ? w - 0.10f : -w - 0.32f, 0, 0));
        }
        m.Block(new(0, 0, 0.014f), new(0.044f, 2 * h, 0.026f), 0.004f, Matter.Skirting, 1);
        for (var i = 0; i < 25; i++) m.Put(new Mesh().Block(Vector3.Zero, new(2 * w - 0.02f, 0.0016f, 0.048f), 0.0005f, Matter.Blind, 1), Matrix4x4.CreateRotationX(0.42f) * Matrix4x4.CreateTranslation(0, -h + 0.028f + i * 0.056f, 0.036f));
        m.Put(new Mesh().Cord([new(-w - 0.50f, h + 0.17f, 0.10f), new(0, h + 0.17f, 0.10f), new(w + 0.50f, h + 0.17f, 0.10f)], 0.011f, Matter.LampFoot, 12));
        return m;
    }

    private static Mesh Couch()
    {
        var m = new Mesh();
        m.Block(new(0, 0.20f, 0), new(2.05f, 0.26f, 0.86f), 0.05f, Matter.Cloth, 4);
        m.Block(new(0, 0.55f, -0.34f), new(2.0f, 0.62f, 0.22f), 0.08f, Matter.Cloth, 4);
        foreach (var s in new[] { -1, 1 }) { m.Block(new(s * 1.02f, 0.36f, 0), new(0.20f, 0.52f, 0.88f), 0.08f, Matter.Cloth, 4); m.Block(new(s * 0.45f, 0.38f, 0.06f), new(0.88f, 0.16f, 0.70f), 0.05f, Matter.Cloth, 4); }
        return m;
    }

    /// <summary>A bag full of beads that somebody has just got up from.</summary>
    private static Mesh Bag(Matter cloth)
    {
        var m = new Mesh();
        var line = new List<(float, float)>();
        for (var i = 0; i <= 22; i++) { var a = MathF.PI * i / 22; line.Add((0.42f * MathF.Pow(Math.Max(0, MathF.Sin(a)), 0.72f) * (1 - 0.16f * i / 22f) + 0.001f, 0.27f - 0.27f * MathF.Cos(a))); }
        m.Put(new Mesh().Turned(cloth, true, true, 56, [.. line]), Up);
        return m.Bend(p =>
        {
            var a = MathF.Atan2(p.Z, p.X);
            var up = p.Y / 0.54f;
            var r = 1 + 0.045f * MathF.Sin(a * 6 + p.Y * 5) * (0.4f + up) + 0.03f * MathF.Sin(a * 11 + p.Y * 14);
            var dent = 0.12f * MathF.Exp(-((p.X - 0.05f) * (p.X - 0.05f) + (p.Z - 0.08f) * (p.Z - 0.08f)) / 0.075f) * up;
            return new(p.X * r, Math.Max(0, p.Y * (0.92f + 0.05f * MathF.Sin(a * 3)) - dent), p.Z * r - 0.10f * up * up);
        });
    }

    private static Mesh Speaker(bool silver = false)
    {
        var m = new Mesh();
        var (box, cloth) = (silver ? Matter.TvFront : Matter.Wood, silver ? Matter.Leather : Matter.Leather);
        m.Block(new(0, 0.40f, 0), new(0.30f, 0.78f, 0.27f), 0.006f, box, 2);
        m.Block(new(0, 0.40f, 0.134f), new(0.272f, 0.750f, 0.006f), 0.002f, cloth, 1);
        foreach (var (y, r) in new[] { (0.22f, 0.105f), (0.47f, 0.070f), (0.65f, 0.030f) })
        {
            m.Put(new Mesh().Turned(Matter.Silver, true, false, 44, (r + 0.010f, 0), (r + 0.010f, 0.004f), (r, 0.006f), (r - 0.004f, 0.0015f)), 0, y, 0.136f);
            m.Put(new Mesh().Turned(Matter.Rubber, true, false, 44, (r - 0.003f, 0.003f), (r * 0.88f, 0.008f), (r * 0.80f, 0.003f), (r * 0.34f, -0.010f + 0.013f), (r * 0.30f, 0.009f), (r * 0.12f, 0.012f)), 0, y, 0.136f);
        }
        return m;
    }

    private static Mesh Guitar()
    {
        var half = new List<Vector2>();
        for (var i = 0; i <= 30; i++)
        {
            var t = i / 30f;
            var y = -0.24f + 0.48f * t;
            var r = 0.190f * MathF.Sqrt(Math.Max(0, 1 - MathF.Pow((t - 0.30f) / 0.305f, 2)));
            var q = 0.142f * MathF.Sqrt(Math.Max(0, 1 - MathF.Pow((t - 0.77f) / 0.235f, 2)));
            var waist = 0.118f * Ease.Soft(t, 0.18f, 0.4f) * (1 - Ease.Soft(t, 0.75f, 0.93f));
            half.Add(new(Math.Max(Math.Max(r, q), waist) + 0.0005f, y));
        }
        Vector2[] line = [.. half, .. half.AsEnumerable().Reverse().Select(p => new Vector2(-p.X, p.Y))];
        var m = new Mesh().Plate(line, 0.100f, 0.005f, Matter.DarkWood, 2, Matter.Guitar);
        m.Put(new Mesh().Turned(Matter.Hole, true, false, 40, (0.047f, 0), (0.047f, 0.0004f)), 0, 0.055f, 0.0500f);
        m.Put(new Mesh().Turned(Matter.DarkWood, false, false, 40, (0.056f, 0), (0.056f, 0.0008f), (0.047f, 0.0008f)), 0, 0.055f, 0.0500f);
        m.Block(new(0, 0.400f, 0.0485f), new(0.052f, 0.50f, 0.022f), 0.006f, Matter.DarkWood, 2);
        for (var i = 0; i < 17; i++) m.Block(new(0, 0.625f - 0.62f * (1 - MathF.Pow(2, -i / 12f)), 0.0600f), new(0.050f, 0.0016f, 0.0014f), 0, Matter.Metal);
        m.Put(new Mesh().Block(Vector3.Zero, new(0.070f, 0.165f, 0.016f), 0.004f, Matter.DarkWood, 2), Matrix4x4.CreateRotationX(-0.22f) * Matrix4x4.CreateTranslation(0, 0.725f, 0.036f));
        foreach (var s in new[] { -1, 1 }) for (var i = 0; i < 3; i++) m.Put(new Mesh().Block(Vector3.Zero, new(0.022f, 0.012f, 0.008f), 0.003f, Matter.Chrome, 2), s * 0.046f, 0.680f + i * 0.045f, 0.040f - i * 0.010f);
        m.Block(new(0, -0.115f, 0.054f), new(0.150f, 0.022f, 0.009f), 0.003f, Matter.DarkWood, 2);
        for (var i = 0; i < 6; i++) { var x = (i - 2.5f) * 0.0078f; m.Put(new Mesh().Cord([new(x * 1.25f, -0.115f, 0.0605f), new(x, 0.640f, 0.0625f)], 0.0005f + 0.0002f * (5 - i) / 2, Matter.Metal, 5)); }
        return m;
    }

    private static Mesh Board()
    {
        var m = new Mesh().Plate(Mesh.Round(0.79f, 0.200f, 0.099f, 12), 0.011f, 0.003f, Matter.Wood, 2, Matter.Rubber);
        m.Bend(p => p with { Z = p.Z + 0.9f * MathF.Pow(Math.Max(0, Math.Abs(p.X) - 0.24f), 2) });
        foreach (var s in new[] { -1, 1 })
        {
            m.Block(new(s * 0.21f, 0, -0.026f), new(0.050f, 0.120f, 0.036f), 0.008f, Matter.Silver, 2);
            foreach (var q in new[] { -1, 1 }) m.Put(new Mesh().Turned(Matter.Lime, true, true, 28, (0.022f, -0.016f), (0.027f, -0.011f), (0.027f, 0.011f), (0.022f, 0.016f)), Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(s * 0.21f, q * 0.080f, -0.045f));
        }
        return m;
    }

    private static Mesh Tower()
    {
        var m = new Mesh();
        m.Block(new(0, 0.010f, 0), new(0.24f, 0.020f, 0.20f), 0.004f, Matter.DarkWood, 2);
        m.Block(new(0, 1.105f, 0), new(0.18f, 0.016f, 0.17f), 0.004f, Matter.DarkWood, 2);
        foreach (var x in new[] { -0.079f, 0.079f }) m.Block(new(x, 0.56f, 0), new(0.012f, 1.08f, 0.15f), 0.003f, Matter.DarkWood, 1);
        var chance = new Random(4);
        Matter[] c = [Matter.Cream, Matter.Navy, Matter.Red, Matter.CaseBlack, Matter.CaseBlack, Matter.White, Matter.Teal, Matter.Violet, Matter.Orange, Matter.CaseBlack];
        for (var y = 0.028f; y < 1.08f; y += 0.0125f) if (chance.NextDouble() < 0.93) m.Block(new(0, y, 0.004f + 0.006f * (float)chance.NextDouble()), new(0.142f, 0.0102f, 0.125f), 0.0008f, c[chance.Next(c.Length)], 1);
        return m;
    }

    // ---- Small things ----

    /// <summary>The numbers of a clock, in seven strokes each.</summary>
    private static void Digits(Mesh m, string text, Vector3 middle, float high, Matter glow)
    {
        string[] on = ["abcdef", "bc", "abged", "abgcd", "fgbc", "afgcd", "afgedc", "abc", "abcdefg", "abcdfg"];
        var (w, t) = (high * 0.52f, high * 0.13f);
        var x = middle.X - text.Sum(c => c == ':' ? w * 0.6f : w * 1.45f) / 2 + w * 0.7f;
        foreach (var c in text)
        {
            if (c == ':') { foreach (var s in new[] { -1, 1 }) m.Block(new(x - w * 0.42f, middle.Y + s * high * 0.2f, middle.Z), new(t, t, 0.0008f), 0, glow); x += w * 0.6f; continue; }
            foreach (var k in on[c - '0'])
            {
                var (dx, dy, flat) = k switch { 'a' => (0f, 1f, true), 'd' => (0f, -1f, true), 'g' => (0f, 0f, true), 'b' => (1f, 0.5f, false), 'c' => (1f, -0.5f, false), 'e' => (-1f, -0.5f, false), _ => (-1f, 0.5f, false) };
                m.Block(new(x + dx * w / 2, middle.Y + dy * high / 2, middle.Z), flat ? new(w * 0.80f, t, 0.0008f) : new(t, high * 0.40f, 0.0008f), 0, glow);
            }
            x += w * 1.45f;
        }
    }

    private static Mesh Recorder(Ink ink, bool silver = false)
    {
        var m = new Mesh();
        var (shell, face) = (silver ? Matter.Silver : Matter.GenBlack, silver ? Matter.Silver : Matter.GenGloss);
        m.Block(new(0, 0.043f, 0), new(0.40f, 0.078f, 0.29f), 0.003f, shell, 2);
        m.Block(new(0, 0.043f, 0.1445f), new(0.394f, 0.072f, 0.004f), 0.0015f, face, 1);
        m.Block(new(silver ? 0 : -0.090f, 0.054f, 0.1470f), new(silver ? 0.150f : 0.196f, silver ? 0.012f : 0.030f, 0.0016f), 0.0006f, Matter.Hole, 1);
        m.Block(new(0.105f, 0.054f, 0.1468f), new(0.110f, 0.026f, 0.0014f), 0.0004f, Matter.Hole, 1);
        Digits(m, "12:00", new(0.105f, 0.054f, 0.1480f), 0.0135f, silver ? Matter.GlowBlue : Matter.GlowGreen);
        for (var i = 0; i < 6; i++) m.Block(new(-0.165f + i * 0.030f, 0.020f, 0.1472f), new(0.023f, 0.0085f, 0.004f), 0.001f, silver ? Matter.Chrome : Matter.TvTrim, 1);
        ink.Write(m, silver ? "DVD PLAYER" : "VIDEO  HI-FI", 0xA8A8AE, new(0.130f, 0.024f, 0.1466f), X, Y, 0.0080f, true);
        foreach (var x in new[] { -0.16f, 0.16f }) m.Block(new(x, 0.002f, 0.09f), new(0.03f, 0.005f, 0.03f), 0, Matter.Rubber);
        return m;
    }

    private static Mesh Tapes(Ink ink, int count)
    {
        var m = new Mesh();
        string[] names = ["SATURDAY CARTOONS", "BIRTHDAY '87", "DO NOT ERASE!!", "MOVIES 3", "WORLD CUP", "HOLIDAY"];
        var chance = new Random(9);
        for (var i = 0; i < count; i++)
        {
            var (x, turn) = ((float)(chance.NextDouble() - 0.5) * 0.02f, (float)(chance.NextDouble() - 0.5) * 0.14f);
            var one = new Mesh().Block(Vector3.Zero, new(0.187f, 0.0245f, 0.103f), 0.0012f, i % 3 == 1 ? Matter.Cream : Matter.CaseBlack, 1);
            one.Block(new(0, 0, 0.0514f), new(0.150f, 0.0165f, 0.0004f), 0, Matter.Paper);
            ink.Write(one, names[i % names.Length], i % 2 == 0 ? 0x1F2E7Au : 0x8A1F1Fu, new(0, 0, 0.0517f), X, Y, 0.0115f, true, "Segoe Print");
            m.Put(one, Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(x, 0.0125f + i * 0.0250f, 0));
        }
        return m;
    }

    private static Mesh Boombox(Ink ink)
    {
        var m = new Mesh();
        m.Block(new(0, 0.115f, 0), new(0.46f, 0.20f, 0.115f), 0.010f, Matter.Silver, 3);
        m.Block(new(0, 0.180f, 0.0575f), new(0.43f, 0.040f, 0.003f), 0.001f, Matter.GenBlack, 1);
        ink.Draw(m, 640, 56, d => { d.DrawRectangle(B(0x101010), null, new(0, 0, 640, 56)); for (var i = 0; i < 33; i++) d.DrawRectangle(B(i % 4 == 0 ? 0xE8E2CCu : 0x8F8B80u), null, new(24 + i * 18, 6, 2, i % 4 == 0 ? 18 : 10)); for (var i = 0; i < 8; i++) d.DrawText(Ink.Text((88 + i * 3).ToString(), 19, B(0xE8E2CC), true, "Arial"), new(14 + i * 72, 26)); d.DrawRectangle(B(0xE03A1E), null, new(398, 2, 4, 52)); }, new(-0.03f, 0.180f, 0.0592f), X, Y, 0.028f);
        foreach (var s in new[] { -1, 1 })
        {
            m.Put(new Mesh().Turned(Matter.Chrome, true, false, 44, (0.070f, 0), (0.070f, 0.003f), (0.064f, 0.005f), (0.063f, 0.001f)), s * 0.148f, 0.088f, 0.0570f);
            m.Put(new Mesh().Turned(Matter.Rubber, true, false, 44, (0.063f, 0.001f), (0.056f, 0.005f), (0.050f, 0.001f), (0.022f, 0.0005f), (0.018f, 0.005f), (0.006f, 0.007f)), s * 0.148f, 0.088f, 0.0570f);
        }
        m.Block(new(0, 0.090f, 0.0580f), new(0.124f, 0.085f, 0.006f), 0.002f, Matter.GenBlack, 2);
        m.Block(new(0, 0.096f, 0.0612f), new(0.104f, 0.056f, 0.0010f), 0.0004f, Matter.GenGloss, 1);
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Turned(Matter.White, true, false, 18, (0.008f, 0), (0.008f, 0.0008f), (0.004f, 0.0010f)), s * 0.020f, 0.096f, 0.0617f);
        for (var i = 0; i < 6; i++) m.Block(new(-0.050f + i * 0.020f, 0.034f, 0.0590f), new(0.017f, 0.012f, 0.008f), 0.001f, i == 5 ? Matter.Red : Matter.Chrome, 1);
        for (var i = 0; i < 3; i++) m.Put(new Mesh().Turned(Matter.Chrome, true, true, 22, (0.010f, 0), (0.010f, 0.010f), (0.008f, 0.012f)), Up * Matrix4x4.CreateTranslation(0.10f + i * 0.036f, 0.214f, 0.018f));
        m.Put(new Mesh().Cord(Mesh.Curve(8, new(-0.205f, 0.19f, 0), new(-0.205f, 0.245f, 0), new(-0.180f, 0.262f, 0), new(0, 0.264f, 0), new(0.180f, 0.262f, 0), new(0.205f, 0.245f, 0), new(0.205f, 0.19f, 0)), 0.0085f, Matter.GenBlack, 12));
        m.Put(new Mesh().Cord([new(-0.19f, 0.20f, -0.045f), new(-0.10f, 0.52f, -0.075f)], 0.0016f, Matter.Chrome, 8));
        return m;
    }

    private static Mesh Puzzle()
    {
        var m = new Mesh();
        Matter[] c = [Matter.Red, Matter.Orange, Matter.White, Matter.Yellow, Matter.Lime, Matter.Navy];
        var chance = new Random(2);
        const float s = 0.0190f;
        for (var x = -1; x <= 1; x++) for (var y = -1; y <= 1; y++) for (var z = -1; z <= 1; z++)
        {
            var at = new Vector3(x, y, z) * s;
            m.Block(at, new(s * 0.985f), 0.0015f, Matter.GenGloss, 2);
            foreach (var n in new[] { X, -X, Y, -Y, Z, -Z })
                if (Vector3.Dot(at, n) > s * 0.5f) m.Block(at + n * (s * 0.4935f + 0.0001f), new Vector3(s * 0.82f) - Abs(n) * (s * 0.82f - 0.0008f), 0.0003f, c[chance.Next(6)], 1);
        }
        return new Mesh().Put(m, 0, 0.0285f, 0);
    }
    private static Vector3 Abs(Vector3 v) => Vector3.Abs(v);

    private static Mesh Books(int seed, int count, float wide)
    {
        var m = new Mesh();
        var chance = new Random(seed);
        Matter[] c = [Matter.Red, Matter.Brown, Matter.Navy, Matter.Cream, Matter.Teal, Matter.Orange, Matter.Leather, Matter.Violet];
        var x = -wide / 2;
        for (var i = 0; i < count; i++)
        {
            var (t, h, d) = (0.020f + 0.018f * (float)chance.NextDouble(), 0.17f + 0.06f * (float)chance.NextDouble(), 0.125f + 0.03f * (float)chance.NextDouble());
            var lean = i == count - 1 ? 0.20f : 0;
            var one = new Mesh().Block(new(0, h / 2, 0), new(t, h, d), 0.002f, c[chance.Next(c.Length)], 2);
            one.Block(new(0, h / 2 + 0.0012f, -0.002f), new(t - 0.005f, h + 0.0002f, d - 0.008f), 0, Matter.Paper);
            foreach (var y in new[] { 0.16f, 0.84f }) one.Block(new(0, h * y, d / 2), new(t * 0.86f, 0.003f, 0.0008f), 0, Matter.Gold);
            m.Put(one, Matrix4x4.CreateRotationZ(lean) * Matrix4x4.CreateTranslation(x + t / 2 + lean * 0.10f, lean * t / 2, 0));
            x += t + 0.001f;
        }
        return m;
    }

    private static Mesh Mug(Matter c)
    {
        var m = new Mesh();
        m.Put(new Mesh().Turned(c, false, true, 40, (0.036f, 0), (0.040f, 0.004f), (0.041f, 0.088f), (0.0395f, 0.091f), (0.0375f, 0.088f), (0.0365f, 0.070f)), Up);
        m.Put(new Mesh().Turned(Matter.Brown, true, false, 40, (0.0368f, 0.069f), (0.0368f, 0.0695f)), Up);
        m.Put(new Mesh().Cord(Mesh.Curve(8, new(0.039f, 0.074f, 0), new(0.060f, 0.071f, 0), new(0.066f, 0.047f, 0), new(0.056f, 0.024f, 0), new(0.038f, 0.020f, 0)), 0.0048f, c, 12));
        return m;
    }

    private static Mesh Can(Ink ink, uint colour, string name)
    {
        var m = new Mesh();
        m.Put(new Mesh().Turned(Matter.Chrome, false, true, 40, (0.024f, 0), (0.0255f, 0.004f), (0.032f, 0.010f), (0.0322f, 0.012f)), Up);
        m.Put(new Mesh().Turned(Matter.Chrome, true, false, 40, (0.0322f, 0.106f), (0.0310f, 0.111f), (0.0268f, 0.119f), (0.0272f, 0.121f), (0.0258f, 0.121f), (0.0250f, 0.1175f)), Up);
        // The print goes around it.
        var on = new Mesh();
        ink.Draw(on, 512, 240, d =>
        {
            d.DrawRectangle(B(colour), null, new(0, 0, 512, 240));
            for (var k = 0; k < 2; k++)
            {
                Path(d, B(0xFFFFFF, 0.92), k * 256, 170, k * 256 + 256, 60, k * 256 + 256, 92, k * 256, 202);
                d.PushTransform(new RotateTransform(-23, k * 256 + 128, 120));
                Words(d, name, 62, 0xFFFFFF, k * 256 + 128, 36, true);
                d.Pop();
            }
        }, Vector3.Zero, X, Y, 1);
        var (lo, hi) = (on.Vertices[0].Uv, on.Vertices[2].Uv);
        const int n = 40;
        for (var side = 0; side < 2; side++)
        {
            var first = m.Vertices.Count;
            for (var i = 0; i <= n; i++) foreach (var y in new[] { 0.012f, 0.106f })
            {
                var (s, c) = MathF.SinCos(MathF.Tau * i / n);
                m.Vertices.Add(new(new(s * (0.0322f + side * 0.0002f), y, c * (0.0322f + side * 0.0002f)), new(s, 0, c), new(Ease.Mix(lo.X, hi.X, (float)i / n), y < 0.05f ? lo.Y : hi.Y), (int)(side == 0 ? Matter.Silver : Matter.Decal)));
            }
            for (var i = 0; i < n; i++) { var a = first + i * 2; m.Indices.AddRange([a, a + 2, a + 3, a, a + 3, a + 1]); }
        }
        return m;
    }

    private static Mesh Alarm(string time, Matter glow)
    {
        var m = new Mesh();
        m.Block(new(0, 0.030f, 0), new(0.180f, 0.056f, 0.095f), 0.006f, Matter.GenBlack, 3);
        m.Block(new(0, 0.031f, 0.0468f), new(0.160f, 0.040f, 0.003f), 0.001f, Matter.GenGloss, 1);
        Digits(m, time, new(0, 0.031f, 0.0490f), 0.024f, glow);
        for (var i = 0; i < 4; i++) m.Block(new(-0.045f + i * 0.026f, 0.0592f, -0.005f), new(0.019f, 0.004f, 0.012f), 0.001f, Matter.Silver, 1);
        return m;
    }

    /// <summary>A lamp with wax that rises and sinks in it. The rest is in room.hlsl.</summary>
    private static Mesh Lava()
    {
        var m = new Mesh();
        m.Put(new Mesh().Turned(Matter.Silver, true, true, 48, (0.052f, 0), (0.053f, 0.004f), (0.028f, 0.052f), (0.027f, 0.060f), (0.036f, 0.098f), (0.040f, 0.104f)), Up);
        const int n = 48, steps = 16;
        var first = m.Vertices.Count;
        for (var s = 0; s <= steps; s++) for (var i = 0; i <= n; i++)
        {
            var t = (float)s / steps;
            var r = Ease.Mix(0.0405f, 0.0220f, t) + 0.006f * MathF.Sin(t * MathF.PI);
            var (sn, c) = MathF.SinCos(MathF.Tau * i / n);
            m.Vertices.Add(new(new(c * r, 0.102f + 0.190f * t, -sn * r), Vector3.Normalize(new(c, 0.10f, -sn)), new((float)i / n, t), (int)Matter.Wax));
        }
        for (var s = 0; s < steps; s++) for (var i = 0; i < n; i++) { var a = first + s * (n + 1) + i; m.Indices.AddRange([a, a + 1, a + n + 2, a, a + n + 2, a + n + 1]); }
        m.Put(new Mesh().Turned(Matter.Silver, true, true, 48, (0.0225f, 0.290f), (0.0232f, 0.292f), (0.0150f, 0.335f), (0.0130f, 0.337f)), Up);
        return m;
    }

    private static Mesh Cassettes(Ink ink)
    {
        var m = new Mesh();
        string[] names = ["MIX TAPE", "SUMMER", "ROCK", "RAP 91"];
        var chance = new Random(6);
        for (var i = 0; i < 4; i++)
        {
            var one = new Mesh().Block(Vector3.Zero, new(0.108f, 0.0155f, 0.069f), 0.001f, i % 2 == 0 ? Matter.CaseBlack : Matter.White, 1);
            one.Block(new(0, 0, 0.0346f), new(0.098f, 0.0120f, 0.0003f), 0, i % 2 == 0 ? Matter.Paper : Matter.Pink);
            ink.Write(one, names[i], 0x1C1C38, new(0, 0, 0.0349f), X, Y, 0.0095f, true, "Segoe Print");
            m.Put(one, Matrix4x4.CreateRotationY((float)(chance.NextDouble() - 0.5) * 0.5f) * Matrix4x4.CreateTranslation(0, 0.008f + i * 0.0158f, 0));
        }
        return m;
    }

    private static Mesh Discs(int count)
    {
        var m = new Mesh();
        var chance = new Random(count);
        Matter[] c = [Matter.CaseBlack, Matter.Navy, Matter.Cream, Matter.Red, Matter.CaseBlack, Matter.Lime, Matter.White];
        for (var i = 0; i < count; i++) m.Put(new Mesh().Block(Vector3.Zero, new(0.142f, 0.0102f, 0.125f), 0.0008f, c[chance.Next(c.Length)], 1), Matrix4x4.CreateRotationY((float)(chance.NextDouble() - 0.5) * 0.34f) * Matrix4x4.CreateTranslation((float)(chance.NextDouble() - 0.5) * 0.012f, 0.0052f + i * 0.0104f, 0));
        return m;
    }

    private static Mesh Magazines(Ink ink, int count)
    {
        var m = new Mesh();
        var chance = new Random(count);
        for (var i = 0; i < count; i++)
        {
            var one = new Mesh().Block(Vector3.Zero, new(0.210f, 0.0045f, 0.275f), 0.0008f, Matter.Paper, 1);
            var c = new[] { 0xD8402Bu, 0x2166B0u, 0xE8B32Au, 0x2F9660u }[(i + count) % 4];
            if (i >= count - 2) ink.Draw(one, 420, 550, d =>
            {
                d.DrawRectangle(Fade(c, 0x101018), null, new(0, 0, 420, 550));
                Words(d, "PIXEL", 104, 0xFFF3D0, 210, 4);
                d.DrawEllipse(B(0xFFFFFF, 0.14), null, new(210, 320), 170, 170);
                string[] ship = ["...##...", "...##...", "..####..", ".######.", "########", "##.##.##", "#..##..#"];
                for (var y = 0; y < 7; y++) for (var x = 0; x < 8; x++) if (ship[y][x] == '#') d.DrawRectangle(B(0xFFE27A), null, new(82 + x * 32, 210 + y * 32, 32.5, 32.5));
                Words(d, "50 SECRETS INSIDE!", 34, 0xFFFFFF, 210, 484, true);
            }, new(0, 0.0026f, 0), X, -Z, 0.272f);
            m.Put(one, Matrix4x4.CreateRotationY((float)(chance.NextDouble() - 0.5) * 0.7f) * Matrix4x4.CreateTranslation((float)(chance.NextDouble() - 0.5) * 0.05f, 0.003f + i * 0.0048f, (float)(chance.NextDouble() - 0.5) * 0.05f));
        }
        return m;
    }

    private static Mesh Ball()
    {
        var m = new Mesh();
        const float r = 0.12f;
        m.Turned(Matter.BallOrange, true, true, 48, [.. Enumerable.Range(0, 25).Select(i => { var (s, c) = MathF.SinCos(MathF.PI * i / 24); return (s * r + 0.0001f, -c * r); })]);
        void Seam(Func<float, Vector3> f) => m.Put(new Mesh().Cord([.. Enumerable.Range(0, 49).Select(i => Vector3.Normalize(f(MathF.Tau * i / 48)) * (r + 0.0002f))], 0.0016f, Matter.Rubber, 6));
        Seam(a => new(MathF.Cos(a), MathF.Sin(a), 0));
        Seam(a => new(0, MathF.Cos(a), MathF.Sin(a)));
        foreach (var s in new[] { -1, 1 }) Seam(a => new(s * (0.55f + 0.25f * MathF.Cos(2 * a)), MathF.Sin(a) * 0.95f, MathF.Cos(a) * 0.95f));
        return m;
    }

    /// <summary>A record in its sleeve.</summary>
    private static Mesh Record(Ink ink)
    {
        var m = new Mesh();
        m.Put(new Mesh().Turned(Matter.GenGloss, true, true, 60, (0.150f, 0), (0.150f, 0.002f)), 0.055f, 0, -0.001f);
        m.Block(Vector3.Zero, new(0.312f, 0.312f, 0.005f), 0.0008f, Matter.Paper, 1);
        ink.Draw(m, 420, 420, d => Sunset(d, 420, 420), new(0, 0, 0.0026f), X, Y, 0.308f);
        return m;
    }

    private static Mesh Phones()
    {
        var m = new Mesh();
        var bow = Enumerable.Range(0, 25).Select(i => { var (s, c) = MathF.SinCos(MathF.PI * i / 24); return new Vector3(c * 0.078f, 0.020f, -s * 0.090f); }).ToList();
        m.Put(new Mesh().Cord(bow, 0.0065f, Matter.Silver, 10));
        foreach (var s in new[] { -1, 1 })
        {
            m.Put(new Mesh().Turned(Matter.Leather, true, true, 34, (0.030f, -0.012f), (0.037f, -0.008f), (0.037f, 0.006f), (0.030f, 0.011f)), Matrix4x4.CreateRotationY(MathF.PI / 2) * Matrix4x4.CreateTranslation(s * 0.074f, 0.036f, 0.012f));
            m.Put(new Mesh().Turned(Matter.Silver, true, true, 34, (0.028f, -0.004f), (0.031f, 0), (0.028f, 0.004f)), Matrix4x4.CreateRotationY(MathF.PI / 2) * Matrix4x4.CreateTranslation(s * 0.089f, 0.036f, 0.012f));
        }
        m.Put(new Mesh().Cord(Mesh.Curve(10, new(-0.074f, 0.010f, 0.045f), new(-0.050f, 0.003f, 0.085f), new(0.020f, 0.003f, 0.070f), new(0.080f, 0.003f, 0.095f), new(0.130f, 0.003f, 0.055f)), 0.0016f, Matter.Cable, 8));
        // Its plug lies at the end of it.
        m.Put(new Mesh().Cord([new(0.129f, 0.0034f, 0.056f), new(0.137f, 0.0034f, 0.039f)], 0.0032f, Matter.Rubber, 12));
        m.Put(new Mesh().Cord([new(0.1365f, 0.0034f, 0.040f), new(0.1420f, 0.0034f, 0.0283f)], 0.0017f, Matter.Gold, 10));
        return m;
    }

    /// <summary>Coloured bulbs on a wire along the wall.</summary>
    private static Mesh Bulbs()
    {
        var m = new Mesh();
        Matter[] c = [Matter.GlowRed, Matter.GlowBlue, Matter.GlowGold, Matter.GlowGreen, Matter.GlowPink];
        float[] nails = [-2.12f, -1.50f, -0.86f, -0.20f, 0.44f, 0.96f];
        var n = 0;
        for (var i = 0; i < nails.Length - 1; i++)
        {
            var (a, b) = (nails[i], nails[i + 1]);
            var way = new List<Vector3>();
            for (var k = 0; k <= 24; k++) { var t = k / 24f; way.Add(new(Ease.Mix(a, b, t), 1.690f - 0.44f * (b - a) * t * (1 - t) * 1.1f, Wall + 0.012f)); }
            m.Put(new Mesh().Cord(way, 0.0016f, Matter.Cable, 6));
            for (var k = 2; k < 24; k += 4)
            {
                var at = way[k];
                m.Put(new Mesh().Turned(Matter.PadGreen, true, true, 10, (0.0042f, 0), (0.0042f, 0.012f)), Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(at - Y * 0.002f));
                m.Put(new Mesh().Turned(c[n++ % 5], true, true, 14, (0.0035f, 0), (0.0075f, 0.007f), (0.0068f, 0.015f), (0.002f, 0.026f)), Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(at - Y * 0.012f));
            }
        }
        return m;
    }
}
