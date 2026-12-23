using System.Numerics;
using System.Windows.Media;

namespace VibeCast.Retro.Room;

/// <summary>
/// The controllers. They are made standing, with x to the right, y away from whoever holds them and z up from their face, and then laid on the table.
/// </summary>
internal static class Grips
{
    private static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY;
    private static Matrix4x4 Move(float x, float y, float z) => Matrix4x4.CreateTranslation(x, y, z);
    private static Matrix4x4 Turn(float a) => Matrix4x4.CreateRotationZ(a);

    /// <summary>A button with a soft edge, and a dark gap around it.</summary>
    internal static Mesh Button(float r, float high, Matter m, float hollow = 0, float dome = 0) => new Mesh()
        .Turned(Matter.Hole, true, false, 32, (r + 0.0006f, -0.0010f), (r + 0.0006f, 0.0003f))
        .Turned(m, true, false, 36, (r, -0.0010f), (r, high * 0.70f), (r * 0.965f, high * 0.88f), (r * 0.88f, high), (r * 0.5f, high - hollow * 0.7f + dome * 0.7f), (r * 0.02f, high - hollow + dome));

    internal static Mesh Key(Vector2[] line, float high, float round, Matter m)
    {
        var all = new Mesh().Fill(Mesh.Inset(line, -0.0006f), 0.0003f, true, Matter.Hole, line);
        return all.Put(new Mesh().Plate(line, high + 0.004f, round, m, 3), 0, 0, high / 2 - 0.002f);
    }

    /// <summary>A stick with a hollow in its cap.</summary>
    private static Mesh Stick(float r, float high, Matter cap, bool rings = false)
    {
        var m = new Mesh().Turned(cap, true, false, 36, (r * 0.75f, -0.002f), (r * 0.52f, high * 0.25f), (r * 0.48f, high * 0.55f), (r * 0.90f, high * 0.74f), (r, high * 0.82f), (r, high * 0.92f), (r * 0.93f, high), (r * 0.80f, high * 1.00f), (r * 0.62f, high * 0.95f), (r * 0.02f, high * 0.93f));
        if (rings) for (var i = 1; i < 4; i++) m.Turned(cap, false, false, 30, (r * 0.19f * i + 0.0004f, high * 0.93f), (r * 0.19f * i, high * 0.975f), (r * 0.19f * i - 0.0004f, high * 0.93f));
        return m;
    }

    private static Vector2[] CrossOf(float size, float arm, float round) => Kit.Cross(size, arm, round);
    private static Mesh Say(Ink ink, string text, uint colour, float high, bool bold = true, string font = "Arial", bool slanted = false) { var m = new Mesh(); ink.Write(m, text, colour, new(0, 0, 0.0002f), X, Y, high, bold, font, slanted); return m; }

    /// <summary>One of the four signs of the PlayStation, as a line.</summary>
    internal static void Sign(DrawingContext d, int which, uint colour, double x, double y, double r, double thick)
    {
        var pen = new Pen(Ink.Solid(colour), thick) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (which == 1) d.DrawEllipse(null, pen, new(x, y), r, r);
        else if (which == 2) { d.DrawLine(pen, new(x - r * 0.86, y - r * 0.86), new(x + r * 0.86, y + r * 0.86)); d.DrawLine(pen, new(x + r * 0.86, y - r * 0.86), new(x - r * 0.86, y + r * 0.86)); }
        else if (which == 3) d.DrawRectangle(null, pen, new(x - r * 0.88, y - r * 0.88, r * 1.76, r * 1.76));
        else { var (a, b, c) = (new System.Windows.Point(x, y - r * 1.05), new System.Windows.Point(x + r * 1.05, y + r * 0.78), new System.Windows.Point(x - r * 1.05, y + r * 0.78)); d.DrawLine(pen, a, b); d.DrawLine(pen, b, c); d.DrawLine(pen, c, a); }
    }

    // ---- PlayStation ----

    /// <summary>The one with two sticks, that all three had.</summary>
    /// <param name="keys">Its buttons.</param>
    /// <param name="wide">The later one has no cable, and a button in its middle.</param>
    public static Mesh Shock(Ink ink, Matter shell, Matter keys, Matter stick, uint words, bool late)
    {
        // Two round shoulders, a bridge that is lower, a long handle at each side, and a round foot for each stick.
        var bridge = Clay.Loaf(Mesh.Round(0.098f, 0.046f, 0.010f, 5, 0, 0.0060f), _ => -0.0100f, q => 0.0092f - 0.0012f * MathF.Abs(q.Y - 0.006f) / 0.023f, 0.0045f, 0.0070f);
        var shoulder = Clay.Loaf(Clay.Ring(0.0262f, 0.0475f, 0.0060f), _ => -0.0120f, _ => 0.0118f, 0.0036f, 0.0090f);
        var handle = Clay.Join(0.0060f, Clay.Bar(new(0.0530f, 0.0020f, -0.0030f), new(0.0610f, -0.0320f, -0.0075f), 0.0160f, 0.0142f), Clay.Bar(new(0.0605f, -0.0300f, -0.0070f), new(0.0640f, -0.0600f, -0.0150f), 0.0140f, 0.0098f));
        var foot = Clay.Loaf(Clay.Ring(0.0150f, 0.0260f, -0.0190f), _ => -0.0090f, _ => 0.0085f, 0.0030f, 0.0060f);
        var body = Clay.Twice(Clay.Join(0.0060f, Clay.Join(0.0110f, shoulder, handle), bridge, foot));
        var form = Clay.Cut(0.0012f, body, Clay.Twice(Clay.Loaf(Clay.Ring(0.0118f, 0.0260f, -0.0190f), _ => 0.0060f, _ => 0.03f, 0.0005f)));
        var m = Clay.Cast(form, new(-0.084f, -0.074f, -0.030f), new(0.084f, 0.038f, 0.018f), 0.00125f, shell);
        foreach (var s in new[] { -1, 1 })
        {
            m.Put(new Mesh().Turned(Matter.Hole, true, false, 36, (0.0112f, 0.0062f), (0.0100f, 0.0061f)), s * 0.0260f, -0.0190f, 0);
            m.Put(Stick(0.0096f, 0.0125f, stick, true), s * 0.0260f, -0.0190f, 0.0066f);
            // Two buttons on each side of the edge, one over the other.
            m.Put(new Mesh().Plate(Mesh.Round(0.0250f, 0.0090f, 0.0035f), 0.0066f, 0.0022f, keys), Matrix4x4.CreateRotationZ(-s * 0.05f) * Move(s * 0.0480f, 0.0310f, 0.0032f));
            m.Put(new Mesh().Plate(Mesh.Round(0.0250f, 0.0120f, 0.0045f), 0.0080f, 0.0028f, keys), Matrix4x4.CreateRotationZ(-s * 0.05f) * Move(s * 0.0480f, 0.0305f, -0.0070f));
        }
        const float top = 0.0119f, y = 0.0060f, x = 0.0475f;
        // Four keys that point to their middle, in a shallow cross.
        m.Put(new Mesh().Turned(shell, false, false, 48, (0.0205f, 0), (0.0200f, 0.0004f), (0.0194f, 0.0001f)), -x, y, top);
        m.Put(new Mesh().Turned(shell, false, false, 48, (0.0205f, 0), (0.0200f, 0.0004f), (0.0194f, 0.0001f)), x, y, top);
        for (var i = 0; i < 4; i++)
            m.Put(Key(Kit.Soft([new(0.0038f, 0.0044f), new(0.0038f, 0.0135f), new(-0.0038f, 0.0135f), new(-0.0038f, 0.0044f), new(0, 0.0014f)], 0.0011f), 0.0030f, 0.0010f, keys), Turn(i * MathF.PI / 2) * Move(-x, y, top + 0.0005f));
        foreach (var (bx, by, n, c) in new[] { (0f, 0.0122f, 0, 0x45C79Au), (0.0122f, 0f, 1, 0xE8665Cu), (0f, -0.0122f, 2, 0x86A4ECu), (-0.0122f, 0f, 3, 0xDE92C4u) })
        {
            m.Put(Button(0.0050f, 0.0034f, keys, 0.0002f), x + bx, y + by, top);
            ink.Draw(m, 60, 60, d => Sign(d, n, c, 30, 30, 15, 4.5), new(x + bx, y + by, top + 0.0037f), X, Y, 0.0082f);
        }
        var plate = Clay.On(form, 0, 0.0100f, 0, 0).Translation.Z;
        m.Put(Key(Mesh.Round(0.0070f, 0.0030f, 0.0008f), 0.0012f, 0.0005f, keys), -0.0098f, 0.0072f, plate);
        m.Put(Key(Kit.Soft([new(0.0040f, 0), new(-0.0032f, 0.0022f), new(-0.0032f, -0.0022f)], 0.0006f), 0.0012f, 0.0005f, keys), 0.0098f, 0.0072f, plate);
        m.Put(Say(ink, "SELECT", words, 0.0026f), -0.0098f, 0.0112f, plate);
        m.Put(Say(ink, "START", words, 0.0026f), 0.0098f, 0.0112f, plate);
        if (late) m.Put(Button(0.0050f, 0.0012f, Matter.GenGloss), 0, -0.0010f, plate - 0.0002f);
        else
        {
            m.Put(Key(Mesh.Round(0.0060f, 0.0030f, 0.0008f), 0.0010f, 0.0005f, keys), 0, -0.0045f, plate - 0.0002f);
            m.Put(new Mesh().Turned(Matter.Led, true, false, 12, (0.0009f, 0), (0.0009f, 0.0003f)), 0, 0.0008f, plate);
            m.Put(Say(ink, "ANALOG", words, 0.0022f), 0, -0.0085f, plate - 0.0002f);
        }
        return new Mesh().Put(m, Mesh.Lying);
    }

    // ---- Nintendo 64 ----

    /// <summary>Three handles, and the stick on the one in the middle.</summary>
    public static Mesh Trident(Ink ink)
    {
        // Two round ends and a middle that is higher at the back, on three handles that are wide where they begin and nearly pointed where they end.
        static float Dome(Vector2 q) => 0.0112f - 0.0036f * MathF.Pow(Math.Max(0, Math.Abs(q.X) - 0.024f) / 0.054f, 2) - 0.0024f * MathF.Pow(Math.Max(0, -q.Y) / 0.030f, 2);
        var end = Clay.Loaf(Clay.Ring(0.0290f, 0.0490f, 0.0110f), _ => -0.0110f, Dome, 0.0070f, 0.0090f);
        var bridge = Clay.Loaf(Kit.Soft([new(0.0480f, -0.0160f), new(0.0560f, 0.0390f), new(-0.0560f, 0.0390f), new(-0.0480f, -0.0160f)], 0.0060f, 4), _ => -0.0110f, Dome, 0.0070f, 0.0090f);
        var brow = Clay.Loaf(Kit.Soft([new(0.0310f, 0.0180f), new(0.0230f, 0.0480f), new(-0.0230f, 0.0480f), new(-0.0310f, 0.0180f)], 0.0060f, 4), _ => -0.0100f, q => 0.0118f + 0.0026f * Ease.Soft(q.Y, 0.0180f, 0.0300f), 0.0040f, 0.0070f);
        static Form Handle(Vector3 from, Vector3 to, float wide, float small) => Clay.Join(0.0060f, Clay.Bar(from, to, wide, small), Clay.Bar(Vector3.Lerp(from, to, 0.02f) + new Vector3(0, 0, -0.0040f), Vector3.Lerp(from, to, 0.93f) + new Vector3(0, 0, -0.0060f), wide * 0.9f, small * 0.9f));
        var side = Handle(new(0.0560f, 0.0040f, -0.0100f), new(0.0680f, -0.0690f, -0.0170f), 0.0200f, 0.0076f);
        var middle = Handle(new(0, 0.0020f, -0.0110f), new(0, -0.0780f, -0.0190f), 0.0215f, 0.0078f);
        var body = Clay.Twice(Clay.Join(0.0080f, Clay.Join(0.0030f, bridge, end, brow), side, middle));
        const float stickY = -0.0170f;
        var form = Clay.Cut(0.0010f, body, Clay.Loaf(Mesh.Circle(0.0142f, 40, 0, stickY), _ => 0.0062f, _ => 0.04f, 0.0004f));
        var m = Clay.Cast(form, new(-0.088f, -0.092f, -0.036f), new(0.088f, 0.052f, 0.018f), 0.00135f, Matter.N64Grey);
        // The stick in a dark bowl with eight corners.
        m.Put(new Mesh().Turned(Matter.ButtonGrey, true, false, 48, (0.0140f, 0.0060f), (0.0139f, 0.0104f), (0.0132f, 0.0110f), (0.0092f, 0.0098f)), 0, stickY, 0);
        m.Put(new Mesh().Turned(Matter.Hole, true, false, 8, (0.0094f, 0.0099f), (0.0092f, 0.0101f)), 0, stickY, 0);
        m.Put(new Mesh().Turned(Matter.CaseWhite, true, false, 32, (0.0032f, 0), (0.0032f, 0.0072f), (0.0066f, 0.0082f), (0.0074f, 0.0092f), (0.0072f, 0.0104f), (0.0062f, 0.0107f), (0.0054f, 0.0100f), (0.0040f, 0.0100f), (0.0034f, 0.0105f), (0.0004f, 0.0105f)), 0, stickY, 0.0098f);
        Matrix4x4 On(float x, float y, float tilt = 0.8f) => Clay.On(form, x, y, 0, tilt);
        m.Put(new Mesh().Plate(Mesh.Circle(0.0142f, 40), 0.0003f, 0.0001f, Matter.N64Grey), On(-0.0490f, 0.0120f, 1));
        m.Put(Key(CrossOf(0.0245f, 0.0080f, 0.0010f), 0.0034f, 0.0010f, Matter.ButtonGrey), On(-0.0490f, 0.0120f, 1));
        m.Put(Button(0.0052f, 0.0034f, Matter.NesRed, 0, 0.0004f), On(0, 0.0080f));
        foreach (var (x, y, r, c, t) in new[] { (0.0390f, -0.0030f, 0.0056f, Matter.PadBlue, "A"), (0.0290f, 0.0070f, 0.0056f, Matter.PadGreen, "B") })
            m.Put(Button(r, 0.0038f, c, 0, 0.0004f), On(x, y)).Put(Say(ink, t, 0xF0F0F0, 0.0052f), Move(0, 0, 0.0042f) * On(x, y));
        foreach (var (x, y, turn) in new[] { (0.0530f, 0.0275f, 0f), (0.0530f, 0.0105f, MathF.PI), (0.0445f, 0.0190f, MathF.PI / 2), (0.0615f, 0.0190f, -MathF.PI / 2) })
        {
            m.Put(Button(0.0042f, 0.0030f, Matter.PadYellow, 0, 0.0002f), On(x, y));
            m.Put(new Mesh().Fill([new(0.0013f, -0.0008f), new(0, 0.0012f), new(-0.0013f, -0.0008f)], 0, true, Matter.Brown), Turn(turn) * Move(0, 0, 0.0034f) * On(x, y));
        }
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Plate(Mesh.Round(0.0320f, 0.0100f, 0.0040f), 0.0110f, 0.0034f, Matter.ButtonGrey), Turn(-s * 0.16f) * Move(s * 0.0510f, 0.0365f, -0.0010f));
        m.Put(new Mesh().Plate(Mesh.Round(0.0270f, 0.0075f, 0.0036f), 0.0008f, 0.0004f, Matter.N64Grey), On(0, 0.0330f, 1)).Put(Say(ink, "N64", 0x6A6A70, 0.0046f), Move(0, 0, 0.0005f) * On(0, 0.0330f, 1));
        return new Mesh().Put(m, Mesh.Lying);
    }

    // ---- GameCube ----

    /// <summary>The large green button is in the middle of the others, and each of the four is another shape.</summary>
    public static Mesh Cube(Ink ink)
    {
        var bridge = Clay.Loaf(Mesh.Round(0.090f, 0.050f, 0.012f, 5, 0, 0.0080f), _ => -0.0120f, _ => 0.0100f, 0.0060f, 0.0080f);
        var shoulder = Clay.Ball(new(0.0450f, 0.0080f, -0.0030f), new(0.0285f, 0.0290f, 0.0165f));
        var handle = Clay.Bar(new(0.0530f, 0.0020f, -0.0040f), new(0.0620f, -0.0600f, -0.0170f), 0.0168f, 0.0096f);
        var foot = Clay.Loaf(Clay.Ring(0.0165f, 0.0225f, -0.0185f), _ => -0.0120f, _ => 0.0072f, 0.0050f, 0.0070f);
        var form = Clay.Twice(Clay.Join(0.0090f, shoulder, bridge, handle, foot));
        var m = Clay.Cast(form, new(-0.080f, -0.076f, -0.032f), new(0.080f, 0.042f, 0.018f), 0.00125f, Matter.GbaShell);
        Matrix4x4 On(float x, float y, float tilt = 0.7f) => Clay.On(form, x, y, 0, tilt);
        void Hole(float x, float y, float r)
        {
            m.Put(new Mesh().Turned(Matter.GbaShell, true, false, 8, (r * 1.62f, -0.0020f), (r * 1.62f, 0.0014f), (r * 1.54f, 0.0020f), (r * 1.34f, 0.0018f), (r * 1.26f, 0.0004f)), On(x, y));
            m.Put(new Mesh().Turned(Matter.Hole, true, false, 8, (r * 1.27f, 0.0006f), (r * 1.2f, 0.0007f)), On(x, y));
        }
        Hole(-0.0455f, 0.0120f, 0.0092f);
        m.Put(Stick(0.0094f, 0.0125f, Matter.ButtonWhite, true), On(-0.0455f, 0.0120f));
        Hole(0.0225f, -0.0185f, 0.0076f);
        m.Put(Stick(0.0070f, 0.0115f, Matter.PadYellow), On(0.0225f, -0.0185f)).Put(Say(ink, "C", 0x7A5A10, 0.0060f), Move(0, 0, 0.0116f) * On(0.0225f, -0.0185f));
        m.Put(new Mesh().Turned(Matter.GbaShell, true, false, 40, (0.0128f, -0.001f), (0.0126f, 0.0006f), (0.0116f, 0.0006f), (0.0108f, 0.0002f)), On(-0.0225f, -0.0185f));
        m.Put(Key(CrossOf(0.0185f, 0.0062f, 0.0009f), 0.0034f, 0.0009f, Matter.ButtonWhite), On(-0.0225f, -0.0185f));
        m.Put(Button(0.0086f, 0.0048f, Matter.PadGreen, 0, 0.0006f), On(0.0455f, 0.0090f)).Put(Say(ink, "A", 0xD8F0E0, 0.0066f), Move(0, 0, 0.0056f) * On(0.0455f, 0.0090f));
        m.Put(Button(0.0052f, 0.0038f, Matter.NesRed, 0, 0.0004f), On(0.0318f, -0.0005f)).Put(Say(ink, "B", 0xF4D8D8, 0.0044f), Move(0, 0, 0.0043f) * On(0.0318f, -0.0005f));
        // Two like beans lie around the green one.
        Vector2[] Bean(float r, float half, float wide)
        {
            var all = new List<Vector2>();
            for (var i = 0; i <= 14; i++) { var a = -half + 2 * half * i / 14; all.Add(new((r + wide) * MathF.Cos(a), (r + wide) * MathF.Sin(a))); }
            for (var i = 0; i <= 14; i++) { var a = half - 2 * half * i / 14; all.Add(new((r - wide) * MathF.Cos(a), (r - wide) * MathF.Sin(a))); }
            return Kit.Soft([.. all], 0.0028f, 4);
        }
        m.Put(Key(Bean(0.0143f, 0.56f, 0.0031f), 0.0036f, 0.0012f, Matter.ButtonWhite), Turn(0.10f) * On(0.0455f, 0.0090f));
        m.Put(Key(Bean(0.0143f, 0.56f, 0.0031f), 0.0036f, 0.0012f, Matter.ButtonWhite), Turn(1.72f) * On(0.0455f, 0.0090f));
        m.Put(Button(0.0032f, 0.0018f, Matter.ButtonWhite, 0, 0.0002f), On(0, 0.0070f));
        m.Put(Say(ink, "GAMECUBE", 0xD8DAEC, 0.0050f, true, "Arial", true), On(0, 0.0215f, 1));
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Plate(Mesh.Round(0.0300f, 0.0100f, 0.0046f), 0.0150f, 0.0044f, Matter.ButtonWhite, 4), Turn(-s * 0.12f) * Move(s * 0.0450f, 0.0345f, -0.0045f));
        return new Mesh().Put(m, Mesh.Lying);
    }

    // ---- Wii ----

    /// <summary>The remote: long and white, with a cross at the far end.</summary>
    public static Mesh Wand(Ink ink)
    {
        const float top = 0.0150f;
        var m = new Mesh().Plate(Mesh.Round(0.0362f, 0.1480f, 0.0050f), 2 * top, 0.0050f, Matter.ButtonWhite, 5);
        m.Put(Key(CrossOf(0.0190f, 0.0064f, 0.0009f), 0.0026f, 0.0008f, Matter.ButtonWhite), 0, 0.0480f, top);
        m.Put(Button(0.0064f, 0.0018f, Matter.ButtonWhite, 0.0004f), 0, 0.0240f, top).Put(Say(ink, "A", 0x9498A0, 0.0060f), 0, 0.0240f, top + 0.0017f);
        m.Put(Button(0.0026f, 0.0008f, Matter.NesRed), -0.0110f, 0.0660f, top);
        foreach (var (x, t) in new[] { (-0.0105f, "−"), (0f, ""), (0.0105f, "+") }) m.Put(Button(0.0031f, 0.0012f, x == 0 ? Matter.PadBlue : Matter.ButtonWhite), x, 0.0020f, top).Put(Say(ink, t.Length > 0 ? t : " ", 0x6E737B, 0.0046f), x, 0.0020f, top + 0.0012f);
        for (var row = 0; row < 5; row++) for (var i = 0; i < 4; i++) m.Put(new Mesh().Turned(Matter.Hole, true, false, 8, (0.0007f, 0), (0.0007f, 0.0002f)), (i - 1.5f) * 0.0030f, -0.0130f - row * 0.0030f, top);
        foreach (var (y, t) in new[] { (-0.0400f, "1"), (-0.0510f, "2") }) m.Put(Button(0.0042f, 0.0014f, Matter.ButtonWhite), 0, y, top).Put(Say(ink, t, 0x9498A0, 0.0044f), 0, y, top + 0.0014f);
        for (var i = 0; i < 4; i++) m.Block(new((i - 1.5f) * 0.0062f, -0.0610f, top), new(0.0016f, 0.0016f, 0.0004f), 0, i == 0 ? Matter.GlowBlue : Matter.PsxDark);
        m.Put(Say(ink, "Wii", 0x9A9FA6, 0.0050f), 0, -0.0675f, top);
        return new Mesh().Put(m, Mesh.Lying);
    }

    /// <summary>What is held in the other hand: like an egg that gets thinner, with a stick on it and two buttons at its far end.</summary>
    public static Mesh Egg(Ink ink)
    {
        var form = Clay.Bar(new(0, 0.0300f, 0), new(0, -0.0460f, 0), 0.0182f, 0.0100f);
        var m = Clay.Cast(form, new(-0.024f, -0.062f, -0.024f), new(0.024f, 0.054f, 0.024f), 0.00125f, Matter.ButtonWhite);
        var at = Clay.On(form, 0, 0.0260f, 0, 0);
        m.Put(new Mesh().Turned(Matter.SteelGrey, true, false, 8, (0.0136f, -0.0030f), (0.0134f, 0.0012f), (0.0120f, 0.0016f), (0.0108f, 0.0004f)), at);
        m.Put(new Mesh().Turned(Matter.Hole, true, false, 8, (0.0109f, 0.0006f), (0.0100f, 0.0007f)), at).Put(Stick(0.0086f, 0.0115f, Matter.SteelGrey, true), at);
        var front = Matrix4x4.CreateRotationX(-MathF.PI / 2);
        m.Put(new Mesh().Plate(Mesh.Circle(0.0050f, 28), 0.0050f, 0.0012f, Matter.SteelGrey), front * Move(0, 0.0465f, 0.0062f));
        m.Put(new Mesh().Plate(Mesh.Round(0.0170f, 0.0130f, 0.0036f), 0.0070f, 0.0016f, Matter.SteelGrey), front * Move(0, 0.0450f, -0.0070f));
        return new Mesh().Put(m, Mesh.Lying);
    }

    // ---- Wii U ----

    /// <summary>A wide slate with a screen in its middle, the sticks high up at both ends and everything else below them.</summary>
    public static Mesh Slate(Ink ink)
    {
        const float top = 0.0100f, x = 0.1030f;
        var m = new Mesh().Plate(Mesh.Round(0.2550f, 0.1330f, 0.0360f, 14), 0.0200f, 0.0070f, Matter.Piano, 6);
        // Where the hands hold it, its back is thicker.
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Plate(Mesh.Round(0.0420f, 0.0900f, 0.0180f), 0.0100f, 0.0040f, Matter.PadBlack, 3), s * 0.0980f, 0.0020f, -0.0085f);
        m.Put(new Mesh().Plate(Mesh.Round(0.1440f, 0.0850f, 0.0020f), 0.0004f, 0.0001f, Matter.Hole, 1), 0, 0.0010f, top);
        m.Put(new Mesh().Plate(Mesh.Round(0.1370f, 0.0780f, 0.0008f), 0.0004f, 0.0001f, Matter.GbaGlass, 1), 0, 0.0010f, top + 0.0002f);
        // Behind the dark strip above it is what the remote is aimed at, and in front of it the camera.
        m.Put(new Mesh().Plate(Mesh.Round(0.0600f, 0.0090f, 0.0020f), 0.0004f, 0.0001f, Matter.Smoke, 1), 0, 0.0545f, top);
        m.Put(new Mesh().Turned(Matter.GenGloss, true, false, 20, (0.0022f, 0), (0.0020f, 0.0004f)), 0, 0.0475f, top);
        foreach (var s in new[] { -1, 1 })
        {
            m.Put(new Mesh().Turned(Matter.Hole, true, false, 40, (0.0125f, 0), (0.0123f, 0.0003f)), s * x, 0.0380f, top);
            m.Put(Stick(0.0090f, 0.0100f, Matter.Rubber), s * x, 0.0380f, top);
            m.Put(new Mesh().Plate(Mesh.Round(0.0560f, 0.0130f, 0.0060f), 0.0110f, 0.0040f, Matter.PadBlack, 3), Turn(-s * 0.32f) * Move(s * 0.0930f, 0.0600f, 0));
        }
        m.Put(Key(CrossOf(0.0230f, 0.0078f, 0.0010f), 0.0030f, 0.0010f, Matter.PadBlack), -x, 0.0085f, top);
        m.Put(new Mesh().Plate(Mesh.Round(0.0110f, 0.0090f, 0.0012f), 0.0004f, 0.0001f, Matter.PsxDark, 1), -x, -0.0230f, top - 0.0001f);
        m.Put(new Mesh().Plate(Mesh.Round(0.0102f, 0.0082f, 0.0010f), 0.0004f, 0.0001f, Matter.Piano, 1), -x, -0.0230f, top + 0.0001f);
        foreach (var (dx, dy, t) in new[] { (1, 0, "A"), (0, -1, "B"), (0, 1, "X"), (-1, 0, "Y") })
            m.Put(Button(0.0048f, 0.0032f, Matter.PadBlack, 0, 0.0004f), x + dx * 0.0112f, 0.0085f + dy * 0.0112f, top).Put(Say(ink, t, 0xC8CAD0, 0.0042f), x + dx * 0.0112f, 0.0085f + dy * 0.0112f, top + 0.0037f);
        foreach (var (y, t, name) in new[] { (-0.0190f, "+", "START"), (-0.0330f, "−", "SELECT") })
        {
            m.Put(Button(0.0032f, 0.0016f, Matter.PadBlack), x, y, top).Put(Say(ink, t, 0xC8CAD0, 0.0044f), x, y, top + 0.0017f);
            m.Put(Say(ink, name, 0x9A9CA4, 0.0020f), x, y - 0.0052f, top);
        }
        m.Put(Button(0.0052f, 0.0012f, Matter.PadBlack), 0, -0.0535f, top);
        ink.Draw(m, 60, 60, d => d.DrawGeometry(Ink.Solid(0xC8CAD0), null, Geometry.Parse("M30 12L52 32H45V48H34V36H26V48H15V32H8Z")), new(0, -0.0535f, top + 0.0014f), X, Y, 0.0062f);
        m.Put(Button(0.0030f, 0.0012f, Matter.PadBlack), 0.0480f, -0.0535f, top).Put(Say(ink, "TV", 0x54B8E8, 0.0026f), 0.0480f, -0.0535f, top + 0.0013f);
        m.Put(Button(0.0030f, 0.0012f, Matter.PadBlack), 0.0610f, -0.0535f, top).Put(new Mesh().Turned(Matter.NesRed, true, false, 16, (0.0012f, 0), (0.0012f, 0.0002f)), 0.0610f, -0.0535f, top + 0.0012f);
        m.Put(Say(ink, "Wii U", 0xAEB0B8, 0.0058f, true, "Bahnschrift"), -0.0560f, -0.0535f, top);
        return new Mesh().Put(m, Mesh.Lying);
    }

    // ---- Xbox ----

    /// <summary>Four buttons in colour, two small ones, and a jewel in the middle.</summary>
    public static Mesh Crystal(Ink ink)
    {
        var shoulder = Clay.Ball(new(0.0420f, 0.0060f, -0.0030f), new(0.0345f, 0.0350f, 0.0180f));
        var bridge = Clay.Loaf(Mesh.Round(0.080f, 0.060f, 0.016f, 6, 0, 0.0080f), _ => -0.0130f, _ => 0.0120f, 0.0070f, 0.0090f);
        var handle = Clay.Bar(new(0.0530f, -0.0020f, -0.0040f), new(0.0590f, -0.0560f, -0.0140f), 0.0190f, 0.0135f);
        var foot = Clay.Loaf(Clay.Ring(0.0165f, 0.0225f, -0.0170f), _ => -0.0120f, _ => 0.0095f, 0.0050f, 0.0070f);
        var form = Clay.Twice(Clay.Join(0.0100f, shoulder, bridge, handle, foot));
        var m = Clay.Cast(form, new(-0.084f, -0.076f, -0.032f), new(0.084f, 0.046f, 0.020f), 0.00125f, Matter.GenBlack);
        Matrix4x4 On(float x, float y, float tilt = 0.6f) => Clay.On(form, x, y, 0, tilt);
        foreach (var (x, y) in new[] { (-0.0440f, 0.0110f), (0.0225f, -0.0170f) })
        {
            m.Put(new Mesh().Turned(Matter.GenBlack, true, false, 40, (0.0150f, -0.0020f), (0.0148f, 0.0012f), (0.0138f, 0.0018f), (0.0122f, 0.0016f), (0.0114f, 0.0002f)), On(x, y));
            m.Put(new Mesh().Turned(Matter.Hole, true, false, 30, (0.0115f, 0.0004f), (0.0110f, 0.0005f)), On(x, y));
            m.Put(Stick(0.0092f, 0.0130f, Matter.Rubber), On(x, y));
        }
        m.Put(new Mesh().Turned(Matter.GenGloss, true, false, 40, (0.0130f, -0.0010f), (0.0128f, 0.0012f), (0.0112f, 0.0016f), (0.0010f, 0.0006f)), On(-0.0225f, -0.0170f));
        m.Put(Key(CrossOf(0.0190f, 0.0060f, 0.0010f), 0.0036f, 0.0010f, Matter.GenGloss), On(-0.0225f, -0.0170f));
        foreach (var (x, y, c, t) in new[] { (0.0440f, 0.0010f, Matter.PadGreen, "A"), (0.0540f, 0.0110f, Matter.NesRed, "B"), (0.0340f, 0.0110f, Matter.PadBlue, "X"), (0.0440f, 0.0210f, Matter.PadYellow, "Y") })
            m.Put(Button(0.0047f, 0.0038f, c, 0, 0.0008f), On(x, y)).Put(Say(ink, t, 0xF4F4F0, 0.0046f), Move(0, 0, 0.0047f) * On(x, y));
        m.Put(Button(0.0027f, 0.0018f, Matter.White, 0, 0.0003f), On(0.0560f, -0.0050f));
        m.Put(Button(0.0027f, 0.0018f, Matter.GenGloss, 0, 0.0003f), On(0.0500f, -0.0105f));
        foreach (var y in new[] { -0.0095f, -0.0035f }) m.Put(Key(Mesh.Round(0.0062f, 0.0030f, 0.0015f), 0.0012f, 0.0005f, Matter.PsxDark), Turn(-0.5f) * On(-0.0560f + (y + 0.0095f) * 0.5f, y));
        m.Put(new Mesh().Turned(Matter.PsxDark, true, false, 48, (0.0118f, -0.0010f), (0.0116f, 0.0008f), (0.0104f, 0.0010f)), On(0, 0.0140f));
        m.Put(new Mesh().Turned(Matter.PadGreen, true, false, 48, (0.0103f, 0.0004f), (0.0096f, 0.0018f), (0.0062f, 0.0030f), (0.0002f, 0.0035f)), On(0, 0.0140f));
        foreach (var turn in new[] { 0.62f, -0.62f }) m.Put(new Mesh().Block(new(0, 0, 0.0032f), new(0.0140f, 0.0014f, 0.0008f), 0.0003f, Matter.Lime, 1), Turn(turn) * On(0, 0.0140f));
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Plate(Mesh.Round(0.0270f, 0.0110f, 0.0046f), 0.0150f, 0.0044f, Matter.GenGloss, 4), Turn(-s * 0.14f) * Move(s * 0.0430f, 0.0375f, -0.0050f));
        return new Mesh().Put(m, Mesh.Lying);
    }

    // ---- Xbox 360 ----

    /// <summary>The white one, with a silver button in its middle that has a ring of lights around it.</summary>
    public static Mesh Breath(Ink ink)
    {
        var bridge = Clay.Loaf(Mesh.Round(0.092f, 0.048f, 0.012f, 5, 0, 0.0060f), _ => -0.0120f, _ => 0.0105f, 0.0060f, 0.0080f);
        var shoulder = Clay.Ball(new(0.0430f, 0.0070f, -0.0030f), new(0.0310f, 0.0300f, 0.0170f));
        var handle = Clay.Bar(new(0.0500f, 0.0000f, -0.0040f), new(0.0620f, -0.0560f, -0.0160f), 0.0190f, 0.0125f);
        var foot = Clay.Loaf(Clay.Ring(0.0170f, 0.0215f, -0.0170f), _ => -0.0120f, _ => 0.0085f, 0.0050f, 0.0070f);
        var form = Clay.Twice(Clay.Join(0.0100f, shoulder, bridge, handle, foot));
        var m = Clay.Cast(form, new(-0.084f, -0.076f, -0.034f), new(0.084f, 0.042f, 0.018f), 0.00125f, Matter.CaseWhite);
        Matrix4x4 On(float x, float y, float tilt = 0.6f) => Clay.On(form, x, y, 0, tilt);
        foreach (var (x, y) in new[] { (-0.0430f, 0.0110f), (0.0215f, -0.0170f) })
        {
            m.Put(new Mesh().Turned(Matter.CaseWhite, true, false, 48, (0.0142f, -0.0020f), (0.0142f, 0.0012f), (0.0134f, 0.0020f), (0.0122f, 0.0018f), (0.0114f, 0.0004f)), On(x, y));
            m.Put(new Mesh().Turned(Matter.Hole, true, false, 36, (0.0115f, 0.0006f), (0.0108f, 0.0007f)), On(x, y));
            m.Put(Stick(0.0092f, 0.0125f, Matter.SteelGrey, true), On(x, y));
        }
        m.Put(new Mesh().Turned(Matter.CaseWhite, true, false, 48, (0.0138f, -0.0010f), (0.0136f, 0.0010f), (0.0124f, 0.0014f), (0.0010f, 0.0004f)), On(-0.0215f, -0.0170f));
        m.Put(Key(CrossOf(0.0205f, 0.0068f, 0.0011f), 0.0036f, 0.0010f, Matter.SteelGrey), On(-0.0215f, -0.0170f));
        foreach (var (x, y, c, t) in new[] { (0.0430f, 0.0005f, Matter.PadGreen, "A"), (0.0535f, 0.0110f, Matter.NesRed, "B"), (0.0325f, 0.0110f, Matter.PadBlue, "X"), (0.0430f, 0.0215f, Matter.PadYellow, "Y") })
            m.Put(Button(0.0050f, 0.0038f, c, 0, 0.0008f), On(x, y)).Put(Say(ink, t, 0xF4F4F0, 0.0048f), Move(0, 0, 0.0047f) * On(x, y));
        foreach (var s in new[] { -1, 1 })
        {
            m.Put(Key(Mesh.Round(0.0072f, 0.0040f, 0.0019f), 0.0014f, 0.0006f, Matter.SteelGrey), On(s * 0.0165f, 0.0110f));
            m.Put(new Mesh().Fill(Kit.Soft([new(s * 0.0011f, 0), new(-s * 0.0008f, s * 0.0011f), new(-s * 0.0008f, -s * 0.0011f)], 0.0001f), 0, true, Matter.PsxDark), Move(0, 0, 0.0016f) * On(s * 0.0165f, 0.0110f));
            m.Put(new Mesh().Plate(Mesh.Round(0.0300f, 0.0080f, 0.0036f), 0.0090f, 0.0030f, Matter.CaseWhite, 4), Turn(-s * 0.13f) * Move(s * 0.0430f, 0.0360f, 0.0015f));
            m.Put(new Mesh().Plate(Mesh.Round(0.0200f, 0.0130f, 0.0050f), 0.0110f, 0.0046f, Matter.SteelGrey, 4), Turn(-s * 0.13f) * Move(s * 0.0450f, 0.0365f, -0.0110f));
        }
        m.Put(new Mesh().Turned(Matter.SteelGrey, true, false, 48, (0.0098f, -0.0010f), (0.0096f, 0.0008f), (0.0084f, 0.0009f)), On(0, 0.0130f));
        m.Put(new Mesh().Turned(Matter.Silver, true, false, 48, (0.0076f, 0.0004f), (0.0072f, 0.0016f), (0.0046f, 0.0024f), (0.0002f, 0.0027f)), On(0, 0.0130f));
        foreach (var turn in new[] { 0.72f, -0.72f }) m.Put(new Mesh().Block(new(0, 0, 0.0025f), new(0.0094f, 0.0011f, 0.0007f), 0.0003f, Matter.PadGreen, 1), Turn(turn) * On(0, 0.0130f));
        // The first of four players.
        m.Put(new Mesh().Fill([.. Enumerable.Range(0, 7).Select(i => MathF.PI / 2 * (1.08f + 0.84f * i / 6)).Select(a => new Vector2(MathF.Cos(a), MathF.Sin(a)) * 0.0094f), .. Enumerable.Range(0, 7).Select(i => MathF.PI / 2 * (1.92f - 0.84f * i / 6)).Select(a => new Vector2(MathF.Cos(a), MathF.Sin(a)) * 0.0084f)], 0, true, Matter.LedGreen), Move(0, 0, 0.0012f) * On(0, 0.0130f));
        return new Mesh().Put(m, Mesh.Lying);
    }

    // ---- Genesis ----

    /// <summary>Like a small boomerang, with a round hollow for the cross and three buttons in a bow.</summary>
    public static Mesh Boomerang(Ink ink)
    {
        Vector2[] half = [new(0.0100f, -0.0130f), new(0.0270f, -0.0170f), new(0.0430f, -0.0360f), new(0.0600f, -0.0400f), new(0.0720f, -0.0260f), new(0.0730f, 0.0000f), new(0.0610f, 0.0230f), new(0.0350f, 0.0320f), new(0.0120f, 0.0340f)];
        var form = Clay.Cut(0.0022f, Clay.Loaf(Kit.Soft([.. half, .. half.Reverse().Select(p => new Vector2(-p.X, p.Y))], 0.016f, 6), _ => -0.0110f, q => 0.0105f + 0.0010f * MathF.Pow(q.X / 0.07f, 2), 0.0060f, 0.0095f),
            Clay.Ball(new(-0.0440f, -0.0010f, 0.0290f), new(0.0300f, 0.0300f, 0.0215f)), Clay.Bar(new(0.0270f, -0.0090f, 0.0330f), new(0.0600f, 0.0050f, 0.0330f), 0.0245f, 0.0245f));
        var m = Clay.Cast(form, new(-0.080f, -0.046f, -0.014f), new(0.080f, 0.040f, 0.015f), 0.00125f, Matter.GenBlack);
        Matrix4x4 On(float x, float y, float tilt = 0) => Clay.On(form, x, y, 0, tilt);
        m.Put(new Mesh().Turned(Matter.GenGloss, true, false, 48, (0.0140f, -0.0010f), (0.0140f, 0.0014f), (0.0130f, 0.0022f), (0.0010f, 0.0016f)), On(-0.0440f, -0.0010f));
        m.Put(new Mesh().Plate(CrossOf(0.0230f, 0.0080f, 0.0018f), 0.0040f, 0.0014f, Matter.GenGloss), Move(0, 0, 0.0030f) * On(-0.0440f, -0.0010f));
        foreach (var (x, y, n) in new[] { (0.0285f, -0.0085f, "A"), (0.0435f, -0.0025f, "B"), (0.0585f, 0.0045f, "C") })
        {
            m.Put(Button(0.0060f, 0.0046f, Matter.GenGloss, 0.0008f), On(x, y));
            m.Put(Say(ink, n, 0xD8D8DC, 0.0044f), On(x - 0.0040f, y + 0.0118f, 1));
        }
        m.Put(Key(Mesh.Round(0.0130f, 0.0048f, 0.0022f), 0.0022f, 0.0010f, Matter.PsxGrey), Turn(-0.20f) * On(0.0290f, 0.0220f, 1));
        m.Put(Say(ink, "START", 0xD8D8DC, 0.0036f), Turn(-0.20f) * On(0.0410f, 0.0225f, 1));
        m.Put(Say(ink, "GENESIS", 0xD8D8DC, 0.0070f), On(-0.0040f, 0.0170f, 1));
        return new Mesh().Put(m, Mesh.Lying);
    }

    // ---- Super Nintendo ----

    /// <summary>Two circles and a bridge, a dark field around the four buttons.</summary>
    public static Mesh Bone(Ink ink)
    {
        const float r = 0.0315f, d = 0.0405f;
        var bridge = Clay.Line(Mesh.Round(0.070f, 0.0440f, 0.004f, 3, 0, 0.0035f));
        float Side(Vector2 p) { var (a, b) = (Vector2.Distance(new(Math.Abs(p.X), p.Y), new(d, 0)) - r, bridge(p)); var h = Math.Max(0.012f - Math.Abs(a - b), 0) / 0.012f; return Math.Min(a, b) - h * h * 0.003f; }
        var form = Clay.Loaf(Side, _ => -0.0100f, _ => 0.0100f, 0.0040f, 0.0080f);
        var m = Clay.Cast(form, new(-0.078f, -0.037f, -0.015f), new(0.078f, 0.037f, 0.015f), 0.00115f, Matter.SnesLight);
        const float top = 0.0100f;
        m.Put(new Mesh().Turned(Matter.SnesDark, true, false, 56, (0.0262f, -0.0010f), (0.0262f, 0.0003f), (0.0256f, 0.0007f)), d, 0, top);
        m.Put(new Mesh().Turned(Matter.SnesLight, false, false, 48, (0.0142f, -0.0005f), (0.0138f, 0.0004f), (0.0134f, 0.0001f)), -d, 0, top);
        m.Put(Key(CrossOf(0.0225f, 0.0074f, 0.0010f), 0.0034f, 0.0010f, Matter.ButtonGrey), -d, 0, top + 0.0001f);
        // The two pairs lie in soft hollows, on a slant.
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Plate(Mesh.Round(0.0300f, 0.0128f, 0.0064f), 0.0008f, 0.0003f, Matter.SnesLight), Turn(0.72f) * Move(d + s * 0.0060f, -s * 0.0062f, top + 0.0006f));
        foreach (var (x, y, c, t) in new[] { (0.0134f, 0.0010f, Matter.SnesPurple, "A"), (0.0010f, -0.0130f, Matter.SnesPurple, "B"), (-0.0010f, 0.0130f, Matter.SnesPale, "X"), (-0.0134f, -0.0010f, Matter.SnesPale, "Y") })
        {
            m.Put(Button(0.0050f, 0.0034f, c, c == Matter.SnesPale ? 0.0010f : 0, c == Matter.SnesPale ? 0 : 0.0004f), d + x, y, top + 0.0008f);
            m.Put(Say(ink, t, 0xDAD8E2, 0.0040f), d + x * 1.62f, y * 1.62f, top + 0.0008f);
        }
        foreach (var (s, t) in new[] { (0, "SELECT"), (1, "START") })
        {
            m.Put(Key(Mesh.Round(0.0110f, 0.0036f, 0.0018f), 0.0022f, 0.0010f, Matter.ButtonGrey), Turn(0.76f) * Move(-0.0085f + s * 0.0130f, -0.0040f, top));
            m.Put(Say(ink, t, 0x55535C, 0.0025f), -0.0085f + s * 0.0140f, -0.0130f, top);
        }
        m.Put(Say(ink, "SUPER NINTENDO", 0x6A6872, 0.0042f), 0, 0.0150f, top);
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Plate(Mesh.Round(0.0400f, 0.0090f, 0.0040f), 0.0095f, 0.0030f, Matter.SnesDark), Turn(-s * 0.13f) * Move(s * 0.0385f, 0.0280f, -0.0010f));
        return new Mesh().Put(m, Mesh.Lying);
    }

    // ---- NES and Master System: flat, with straight edges ----

    public static Mesh Brick(Ink ink)
    {
        var m = new Mesh().Plate(Mesh.Round(0.1220f, 0.0530f, 0.0026f), 0.0180f, 0.0016f, Matter.NesLight, 3);
        const float top = 0.0090f;
        m.Put(new Mesh().Plate(Mesh.Round(0.1130f, 0.0420f, 0.0016f), 0.0012f, 0.0004f, Matter.NesBlack), 0, -0.0030f, top + 0.0002f);
        const float face = top + 0.0008f;
        // Grey stripes in its middle, a light field around the two small keys.
        foreach (var (y, h) in new[] { (0.0140f, 0.0040f), (0.0080f, 0.0050f), (0.0010f, 0.0060f), (-0.0190f, 0.0040f) }) m.Put(new Mesh().Plate(Mesh.Round(0.0350f, h, 0.0010f), 0.0004f, 0.0001f, Matter.NesDark, 1), -0.0040f, y, face);
        m.Put(new Mesh().Plate(Mesh.Round(0.0350f, 0.0105f, 0.0012f), 0.0006f, 0.0002f, Matter.NesLight, 1), -0.0040f, -0.0095f, face);
        foreach (var s in new[] { -1, 1 }) m.Put(Key(Mesh.Round(0.0098f, 0.0034f, 0.0017f), 0.0014f, 0.0008f, Matter.Rubber), -0.0040f + s * 0.0083f, -0.0095f, face + 0.0003f);
        m.Put(Say(ink, "SELECT", 0xC0342C, 0.0034f), -0.0123f, 0.0010f, face + 0.0001f);
        m.Put(Say(ink, "START", 0xC0342C, 0.0034f), 0.0043f, 0.0010f, face + 0.0001f);
        // The cross in a thin light frame.
        m.Put(new Mesh().Plate(CrossOf(0.0262f, 0.0104f, 0.0014f), 0.0004f, 0.0001f, Matter.NesLight, 1), -0.0405f, -0.0050f, face);
        m.Put(new Mesh().Plate(CrossOf(0.0250f, 0.0092f, 0.0010f), 0.0006f, 0.0001f, Matter.NesBlack, 1), -0.0405f, -0.0050f, face);
        m.Put(Key(CrossOf(0.0225f, 0.0074f, 0.0008f), 0.0024f, 0.0008f, Matter.Rubber), -0.0405f, -0.0050f, face + 0.0002f);
        foreach (var (x, t) in new[] { (0.0280f, "B"), (0.0445f, "A") })
        {
            m.Put(new Mesh().Plate(Mesh.Round(0.0142f, 0.0142f, 0.0014f), 0.0006f, 0.0002f, Matter.NesLight, 1), x, -0.0085f, face);
            m.Put(Button(0.0053f, 0.0022f, Matter.NesRed, 0.0006f), x, -0.0085f, face + 0.0003f);
            m.Put(Say(ink, t, 0xC0342C, 0.0042f), x + 0.0045f, -0.0187f, face);
        }
        m.Put(Say(ink, "NINTENDO", 0xC0342C, 0.0062f, true, "Arial", true), 0.0360f, 0.0085f, face);
        return new Mesh().Put(m, Mesh.Lying);
    }

    public static Mesh Plank(Ink ink)
    {
        var m = new Mesh().Plate(Mesh.Round(0.1180f, 0.0500f, 0.0040f), 0.0170f, 0.0026f, Matter.SmsBlack, 3);
        const float top = 0.0085f;
        m.Put(new Mesh().Plate(Mesh.Round(0.0400f, 0.0400f, 0.0030f), 0.0012f, 0.0005f, Matter.GenGloss), -0.0350f, 0, top);
        m.Put(new Mesh().Plate(Mesh.Round(0.0375f, 0.0375f, 0.0026f), 0.0004f, 0.0001f, Matter.SmsRed, 1), -0.0350f, 0, top + 0.0005f);
        m.Put(new Mesh().Plate(Mesh.Round(0.0365f, 0.0365f, 0.0024f), 0.0004f, 0.0001f, Matter.GenGloss, 1), -0.0350f, 0, top + 0.0007f);
        // One square key with soft corners that tilts to all sides.
        m.Put(Key(Mesh.Round(0.0230f, 0.0230f, 0.0060f), 0.0030f, 0.0016f, Matter.SmsBlack), -0.0350f, -0.0010f, top + 0.0009f);
        m.Put(new Mesh().Turned(Matter.GenGloss, false, false, 40, (0.0090f, 0.0010f), (0.0086f, 0.0034f), (0.0078f, 0.0034f), (0.0060f, 0.0030f)), -0.0350f, -0.0010f, top + 0.0009f);
        m.Put(Say(ink, "CONTROL PAD", 0xE8E8EA, 0.0036f), -0.0350f, 0.0150f, top + 0.0009f);
        m.Put(new Mesh().Plate(Mesh.Round(0.0420f, 0.0062f, 0.0010f), 0.0006f, 0.0002f, Matter.SmsRed, 1), 0.0330f, 0.0125f, top + 0.0002f);
        m.Put(Say(ink, "1   START   2", 0xF0F0F2, 0.0044f), 0.0330f, 0.0125f, top + 0.0005f);
        m.Put(new Mesh().Plate(Mesh.Round(0.0420f, 0.0205f, 0.0024f), 0.0008f, 0.0003f, Matter.GenGloss, 1), 0.0330f, -0.0045f, top + 0.0001f);
        foreach (var x in new[] { 0.0230f, 0.0430f }) m.Put(Button(0.0070f, 0.0026f, Matter.SmsBlack, 0.0008f), x, -0.0045f, top + 0.0005f);
        return new Mesh().Put(m, Mesh.Lying);
    }
}
