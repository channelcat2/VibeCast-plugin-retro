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

    /// <summary>A stick: a dome that moves with it, a neck and a cap with a hollow.</summary>
    /// <param name="r">Of its cap.</param>
    private static Mesh Stick(float r, float high, Matter cap, bool rings = false, Matter? foot = null)
    {
        var m = new Mesh().Turned(foot ?? cap, true, false, 32, (r * 1.10f, -0.0020f), (r * 1.06f, high * 0.06f), (r * 0.94f, high * 0.18f), (r * 0.74f, high * 0.29f), (r * 0.46f, high * 0.36f));
        m.Turned(cap, true, false, 36, (r * 0.44f, high * 0.30f), (r * 0.42f, high * 0.56f), (r * 0.52f, high * 0.64f), (r * 0.88f, high * 0.72f), (r * 0.98f, high * 0.79f), (r, high * 0.86f), (r * 0.97f, high * 0.94f), (r * 0.88f, high * 0.99f), (r * 0.76f, high), (r * 0.60f, high * 0.965f), (r * 0.30f, high * 0.945f), (r * 0.02f, high * 0.94f));
        if (rings) for (var i = 1; i < 5; i++) m.Turned(cap, false, false, 30, (r * 0.16f * i + 0.0005f, high * 0.94f), (r * 0.16f * i, high * 0.985f), (r * 0.16f * i - 0.0005f, high * 0.94f));
        return m;
    }

    /// <summary>What a stick stands in: a round slope, and in it an opening with eight corners that go down.</summary>
    private static Mesh Gate(float outer, float wide, float deep, Matter shell, float rim = 0.0004f)
    {
        const int around = 64;
        Vector2[] Eight(float r) => [.. Enumerable.Range(0, around).Select(i => { var a = MathF.Tau * i / around; var in8 = (a + MathF.PI / 8) % (MathF.PI / 4) - MathF.PI / 8; return new Vector2(MathF.Cos(a), MathF.Sin(a)) * r * MathF.Cos(MathF.PI / 8) / MathF.Cos(in8); })];
        var m = new Mesh().Skin([(Mesh.Circle(outer, around), -0.0010f), (Mesh.Circle(outer, around), rim * 0.4f), (Mesh.Circle(outer - 0.0005f, around), rim), (Mesh.Circle(outer - 0.0011f, around), rim * 0.6f), (Eight(wide + 0.0004f), -0.0008f), (Eight(wide), -0.0012f), (Eight(wide - 0.0003f), -deep)], shell);
        return m.Fill(Mesh.Circle(wide, 40), -deep + 0.0002f, true, Matter.Hole);
    }

    /// <summary>The line around a box where its two halves meet.</summary>
    private static Mesh Split(Vector2[] outline, Matter m) => new Mesh().Plate(Mesh.Inset(outline, -0.00008f), 0.0005f, 0.0001f, m, 1);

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
        // Two round shoulders that lie on the handles with an edge of their own, a bridge that is lower, and a round foot for each stick.
        var bridge = Clay.Loaf(Mesh.Round(0.098f, 0.046f, 0.010f, 5, 0, 0.0060f), _ => -0.0120f, q => 0.0092f - 0.0012f * MathF.Abs(q.Y - 0.006f) / 0.023f, 0.0035f, 0.0070f);
        var shoulder = Clay.Loaf(Clay.Ring(0.0265f, 0.0480f, 0.0060f), _ => -0.0130f, _ => 0.0118f, 0.0024f, 0.0090f);
        var handle = Clay.Horn(0.92f, (0.0500f, 0.0060f, -0.0120f, 0.0222f), (0.0545f, -0.0180f, -0.0130f, 0.0205f), (0.0595f, -0.0400f, -0.0150f, 0.0176f), (0.0630f, -0.0560f, -0.0190f, 0.0150f));
        var foot = Clay.Loaf(Clay.Ring(0.0160f, 0.0260f, -0.0195f), _ => -0.0150f, _ => 0.0085f, 0.0020f, 0.0040f);
        // What the buttons at the edge sit in.
        var brow = Clay.Loaf(Mesh.Round(0.0270f, 0.0300f, 0.0050f, 5, 0.0480f, 0.0230f), _ => -0.0120f, q => 0.0096f - 0.0040f * Ease.Soft(q.Y, 0.0260f, 0.0400f), 0.0022f, 0.0030f);
        var body = Clay.Twice(Clay.Join(0.0022f, Clay.Join(0.0070f, handle, bridge), brow, shoulder, foot));
        var form = Clay.Cut(0.0010f, body, Clay.Twice(Clay.Loaf(Clay.Ring(0.0122f, 0.0260f, -0.0195f), _ => 0.0030f, _ => 0.03f, 0.0005f)));
        var m = Clay.Cast(form, new(-0.086f, -0.078f, -0.040f), new(0.086f, 0.042f, 0.018f), 0.00130f, shell);
        m.Put(Clay.Seam(form, q => -0.0050f - 0.0130f * Ease.Soft(-q.Y, 0.0000f, 0.0700f), 0.0500f, 0.0005f, Matter.Hole));
        foreach (var s in new[] { -1, 1 })
        {
            m.Put(new Mesh().Turned(Matter.Hole, true, false, 36, (0.0124f, 0.0033f), (0.0100f, 0.0034f)), s * 0.0260f, -0.0195f, 0);
            m.Put(Stick(0.0104f, 0.0165f, stick, false), s * 0.0260f, -0.0195f, 0.0040f);
            // Two buttons on each side of the edge, one over the other.
            m.Put(new Mesh().Plate(Mesh.Round(0.0240f, 0.0090f, 0.0030f), 0.0070f, 0.0022f, keys), s * 0.0480f, 0.0365f, 0.0010f);
            m.Put(new Mesh().Plate(Mesh.Round(0.0250f, 0.0120f, 0.0045f), 0.0085f, 0.0028f, keys), s * 0.0480f, 0.0360f, -0.0085f);
        }
        const float top = 0.0119f, y = 0.0060f, x = 0.0480f;
        // Four keys that point to their middle. Around these and the four buttons is a shallow cross.
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Plate(CrossOf(0.0410f, 0.0165f, 0.0022f), 0.0010f, 0.0003f, shell, 2), s * x, y, top - 0.0002f);
        for (var i = 0; i < 4; i++)
            m.Put(Key(Kit.Soft([new(0.0038f, 0.0044f), new(0.0038f, 0.0135f), new(-0.0038f, 0.0135f), new(-0.0038f, 0.0044f), new(0, 0.0014f)], 0.0011f), 0.0030f, 0.0010f, keys), Turn(i * MathF.PI / 2) * Move(-x, y, top + 0.0003f));
        foreach (var (bx, by, n, c) in new[] { (0f, 0.0122f, 0, 0x45C79Au), (0.0122f, 0f, 1, 0xE8665Cu), (0f, -0.0122f, 2, 0x86A4ECu), (-0.0122f, 0f, 3, 0xDE92C4u) })
        {
            m.Put(Button(0.0052f, 0.0036f, keys, 0.0002f), x + bx, y + by, top + 0.0003f);
            ink.Draw(m, 60, 60, d => Sign(d, n, c, 30, 30, 15, 4.5), new(x + bx, y + by, top + 0.0042f), X, Y, 0.0084f);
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
        // A face with round ends lies on three handles, deep where they begin and slender where they end. The one in the middle is the longest.
        static float Dome(Vector2 q) => 0.0112f - 0.0030f * MathF.Pow(Math.Max(0, Math.Abs(q.X) - 0.024f) / 0.054f, 2) - 0.0020f * MathF.Pow(Math.Max(0, -q.Y) / 0.030f, 2);
        var end = Clay.Loaf(Clay.Ring(0.0270f, 0.0495f, 0.0090f), _ => -0.0110f, Dome, 0.0050f, 0.0090f);
        var bridge = Clay.Loaf(Kit.Soft([new(0.0480f, -0.0180f), new(0.0560f, 0.0350f), new(-0.0560f, 0.0350f), new(-0.0480f, -0.0180f)], 0.0060f, 4), _ => -0.0120f, Dome, 0.0050f, 0.0090f);
        var brow = Clay.Loaf(Kit.Soft([new(0.0290f, 0.0050f), new(0.0310f, 0.0440f), new(0.0160f, 0.0520f), new(-0.0160f, 0.0520f), new(-0.0310f, 0.0440f), new(-0.0290f, 0.0050f)], 0.0060f, 4), _ => -0.0150f, q => 0.0110f + 0.0032f * Ease.Soft(q.Y, 0.0050f, 0.0330f), 0.0024f, 0.0050f);
        var side = Clay.Horn(1.1f, (0.0540f, 0.0060f, -0.0160f, 0.0200f), (0.0620f, -0.0170f, -0.0165f, 0.0178f), (0.0670f, -0.0400f, -0.0195f, 0.0140f), (0.0680f, -0.0590f, -0.0230f, 0.0090f));
        var middle = Clay.Horn(1.0f, (0, -0.0060f, -0.0140f, 0.0200f), (0, -0.0340f, -0.0125f, 0.0208f), (0, -0.0620f, -0.0170f, 0.0172f), (0, -0.0880f, -0.0230f, 0.0105f));
        // Under it is the place for a memory card.
        var card = Clay.Loaf(Mesh.Round(0.0460f, 0.0330f, 0.0030f, 4, 0, 0.0330f), _ => -0.0330f, _ => 0, 0.0020f);
        var body = Clay.Twice(Clay.Join(0.0090f, Clay.Join(0.0018f, Clay.Join(0.0040f, bridge, end), brow, side, card), middle));
        const float stickY = -0.0300f;
        var form = Clay.Cut(0.0010f, body, Clay.Loaf(Mesh.Circle(0.0150f, 40, 0, stickY), _ => 0.0020f, _ => 0.04f, 0.0004f));
        var m = Clay.Cast(form, new(-0.088f, -0.106f, -0.040f), new(0.088f, 0.058f, 0.020f), 0.00140f, Matter.N64Grey);
        m.Put(Clay.Seam(form, q => -0.0040f - 0.0140f * Ease.Soft(-q.Y, 0.0050f, 0.0900f), 0.0700f, 0.0005f, Matter.PsxDark));
        // The stick in a dark bowl with eight corners.
        var bowl = Clay.On(body, 0, stickY, 0, 0.5f);
        m.Put(new Mesh().Turned(Matter.ButtonGrey, false, false, 48, (0.0168f, -0.0090f), (0.0167f, 0.0008f), (0.0160f, 0.0014f), (0.0145f, 0.0011f)), bowl).Put(Gate(0.0150f, 0.0098f, 0.0060f, Matter.ButtonGrey, 0.0011f), bowl);
        m.Put(new Mesh().Turned(Matter.CaseWhite, true, false, 32, (0.0046f, -0.0060f), (0.0032f, -0.0030f), (0.0032f, 0.0052f), (0.0064f, 0.0062f), (0.0076f, 0.0072f), (0.0077f, 0.0084f), (0.0070f, 0.0090f), (0.0060f, 0.0084f), (0.0050f, 0.0088f), (0.0040f, 0.0084f), (0.0030f, 0.0088f), (0.0018f, 0.0084f), (0.0004f, 0.0084f)), bowl);
        Matrix4x4 On(float x, float y, float tilt = 0.8f) => Clay.On(form, x, y, 0, tilt);
        m.Put(new Mesh().Turned(Matter.N64Grey, true, false, 56, (0.0172f, -0.0010f), (0.0172f, 0.0002f), (0.0166f, 0.0004f), (0.0150f, 0.0001f)), On(-0.0500f, 0.0070f, 1));
        m.Put(Key(CrossOf(0.0260f, 0.0088f, 0.0010f), 0.0036f, 0.0010f, Matter.ButtonGrey), On(-0.0500f, 0.0070f, 1));
        for (var i = 0; i < 4; i++) m.Put(new Mesh().Fill([new(0.0018f, 0.0074f), new(0, 0.0104f), new(-0.0018f, 0.0074f)], 0.0037f, true, Matter.PsxDark), Turn(i * MathF.PI / 2) * On(-0.0500f, 0.0070f, 1));
        m.Put(Button(0.0058f, 0.0034f, Matter.NesRed, 0, 0.0004f), On(0, 0.0015f)).Put(Say(ink, "START", 0xE8A8A0, 0.0026f), Move(0, 0, 0.0039f) * On(0, 0.0015f));
        foreach (var (x, y, r, c, t) in new[] { (0.0410f, -0.0085f, 0.0062f, Matter.PadBlue, "A"), (0.0300f, 0.0026f, 0.0062f, Matter.PadGreen, "B") })
            m.Put(Button(r, 0.0040f, c, 0, 0.0004f), On(x, y)).Put(Say(ink, t, 0xF0F0F0, 0.0056f), Move(0, 0, 0.0045f) * On(x, y));
        // The four yellow ones on a thin ring.
        m.Put(new Mesh().Turned(Matter.PsxDark, false, false, 48, (0.0101f, 0.0001f), (0.0100f, 0.0003f), (0.0096f, 0.0003f), (0.0095f, 0.0001f)), On(0.0532f, 0.0121f, 1)).Put(Say(ink, "C", 0x6A6A70, 0.0046f), On(0.0532f, 0.0121f, 1));
        foreach (var (x, y, turn) in new[] { (0f, 0.0094f, 0f), (0f, -0.0094f, MathF.PI), (-0.0094f, 0f, MathF.PI / 2), (0.0094f, 0f, -MathF.PI / 2) })
        {
            m.Put(Button(0.0046f, 0.0032f, Matter.PadYellow, 0, 0.0002f), On(0.0532f + x, 0.0121f + y));
            m.Put(new Mesh().Fill([new(0.0016f, -0.0010f), new(0, 0.0015f), new(-0.0016f, -0.0010f)], 0, true, Matter.Brown), Turn(turn) * Move(0, 0, 0.0036f) * On(0.0532f + x, 0.0121f + y));
        }
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Plate(Mesh.Round(0.0360f, 0.0110f, 0.0040f), 0.0120f, 0.0034f, Matter.ButtonGrey), Turn(-s * 0.17f) * Move(s * 0.0500f, 0.0335f, -0.0015f));
        m.Put(new Mesh().Plate(Mesh.Round(0.0340f, 0.0080f, 0.0039f), 0.0008f, 0.0004f, Matter.N64Grey), On(0, 0.0360f, 1)).Put(Say(ink, "N64", 0x6A6A70, 0.0052f), Move(0, 0, 0.0005f) * On(0, 0.0360f, 1));
        // The trigger behind the middle handle.
        m.Put(new Mesh().Plate(Mesh.Round(0.0110f, 0.0200f, 0.0030f), 0.0080f, 0.0024f, Matter.ButtonGrey), 0, 0.0020f, -0.0300f);
        return new Mesh().Put(m, Mesh.Lying);
    }

    // ---- GameCube ----

    /// <summary>The large green button is in the middle of the others, and each of the four is another shape.</summary>
    public static Mesh Cube(Ink ink)
    {
        // Two round faces with a smaller round foot each lie on a body that runs in one bow from the tip of one handle to that of the other. The handles are
        // much deeper than wide, the widest in the palm.
        const float high = 0.0100f, sx = 0.0430f, low = -0.0212f;
        var face = Clay.Loaf(Clay.Ring(0.0245f, sx, high), _ => -0.0120f, _ => 0.0100f, 0.0032f, 0.0080f);
        var foot = Clay.Loaf(Clay.Ring(0.0180f, 0.0230f, low), _ => -0.0070f, _ => 0.0084f, 0.0030f, 0.0024f);
        Vector2[] arch = [new(0.0420f, 0.0020f), new(0.0420f, 0.0310f), new(0.0220f, 0.0365f), new(0, 0.0385f), new(-0.0220f, 0.0365f), new(-0.0420f, 0.0310f), new(-0.0420f, 0.0020f), new(-0.0180f, -0.0010f), new(0, 0.0005f), new(0.0180f, -0.0010f)];
        var bridge = Clay.Loaf(Kit.Soft(arch, 0.0120f, 6), _ => -0.0120f, q => 0.0092f - 0.0016f * Ease.Soft(q.Y, 0.0180f, 0.0400f), 0.0060f, 0.0080f);
        var bow = Clay.Horn(1.5f, (0, 0.0190f, -0.0180f, 0.0150f), (0.0260f, 0.0185f, -0.0190f, 0.0155f), (0.0480f, 0.0080f, -0.0205f, 0.0166f), (0.0578f, -0.0150f, -0.0212f, 0.0150f), (0.0600f, -0.0350f, -0.0245f, 0.0126f), (0.0585f, -0.0540f, -0.0290f, 0.0078f));
        var body = Clay.Twice(Clay.Join(0.0060f, Clay.Join(0.0016f, Clay.Join(0.0100f, bow, bridge), face), foot));
        var form = Clay.Cut(0.0010f, body, Clay.Loaf(Clay.Ring(0.0130f, -sx, high), _ => 0.0030f, _ => 0.04f, 0.0004f), Clay.Loaf(Clay.Ring(0.0122f, 0.0230f, low), _ => 0.0020f, _ => 0.04f, 0.0004f));
        var m = Clay.Cast(form, new(-0.078f, -0.070f, -0.050f), new(0.078f, 0.044f, 0.016f), 0.00140f, Matter.GbaShell);
        m.Put(Clay.Seam(form, q => -0.0060f - 0.0200f * Ease.Soft(-q.Y, -0.0100f, 0.0640f), 0.0500f, 0.0005f, Matter.Hole));
        Matrix4x4 On(float x, float y, float tilt = 0.7f) => Clay.On(form, x, y, 0, tilt);
        // The grey stick with its rings in a wide dish, and the yellow one, whose skirt fills all of its opening.
        var left = Clay.On(body, -sx, high, 0, 0);
        m.Put(Gate(0.0165f, 0.0114f, 0.0060f, Matter.GbaShell, 0.0007f), left).Put(Stick(0.0092f, 0.0150f, Matter.ButtonWhite, true), Move(0, 0, -0.0045f) * left);
        var right = Clay.On(body, 0.0230f, low, 0, 0);
        m.Put(Gate(0.0142f, 0.0112f, 0.0050f, Matter.GbaShell, 0.0004f), right);
        m.Put(new Mesh().Turned(Matter.PadYellow, true, false, 40, (0.0104f, -0.0048f), (0.0100f, -0.0020f), (0.0080f, -0.0004f), (0.0044f, 0.0006f), (0.0038f, 0.0034f), (0.0056f, 0.0044f), (0.0064f, 0.0056f), (0.0062f, 0.0068f), (0.0052f, 0.0075f), (0.0036f, 0.0070f), (0.0001f, 0.0069f)), right).Put(Say(ink, "C", 0x9A6A10, 0.0050f), Move(0, 0, 0.0071f) * right);
        m.Put(new Mesh().Turned(Matter.GbaShell, true, false, 48, (0.0135f, -0.0010f), (0.0134f, 0.0003f), (0.0128f, 0.0005f), (0.0116f, 0.0001f)), On(-0.0230f, low, 0));
        m.Put(Key(CrossOf(0.0190f, 0.0066f, 0.0009f), 0.0036f, 0.0009f, Matter.ButtonWhite), On(-0.0230f, low, 0));
        for (var i = 0; i < 4; i++) m.Put(new Mesh().Fill([new(0.0014f, 0.0054f), new(0, 0.0076f), new(-0.0014f, 0.0054f)], 0.0037f, true, Matter.SteelGrey), Turn(i * MathF.PI / 2) * On(-0.0230f, low, 0));
        m.Put(Button(0.0084f, 0.0048f, Matter.PadGreen, 0, 0.0006f), On(sx, high, 0)).Put(Say(ink, "A", 0xD8F0E0, 0.0066f), Move(0, 0, 0.0056f) * On(sx, high, 0));
        m.Put(Button(0.0053f, 0.0038f, Matter.NesRed, 0, 0.0004f), On(0.0268f, 0.0018f, 0)).Put(Say(ink, "B", 0xF4D8D8, 0.0044f), Move(0, 0, 0.0043f) * On(0.0268f, 0.0018f, 0));
        // Two like beans lie around the green one.
        Vector2[] Bean(float r, float half, float wide)
        {
            var all = new List<Vector2>();
            for (var i = 0; i <= 14; i++) { var a = -half + 2 * half * i / 14; all.Add(new((r + wide) * MathF.Cos(a), (r + wide) * MathF.Sin(a))); }
            for (var i = 0; i <= 14; i++) { var a = half - 2 * half * i / 14; all.Add(new((r - wide) * MathF.Cos(a), (r - wide) * MathF.Sin(a))); }
            return Kit.Soft([.. all], 0.0036f, 5);
        }
        foreach (var (turn, name) in new[] { (0.16f, "X"), (1.78f, "Y") })
            m.Put(Key(Bean(0.0156f, 0.46f, 0.0039f), 0.0036f, 0.0014f, Matter.ButtonWhite), Turn(turn) * On(sx, high, 0)).Put(Say(ink, name, 0x8A8C94, 0.0044f), Move(0.0156f * MathF.Cos(turn), 0.0156f * MathF.Sin(turn), 0.0038f) * On(sx, high, 0));
        m.Put(Button(0.0034f, 0.0018f, Matter.ButtonWhite, 0, 0.0002f), On(0, 0.0095f)).Put(Say(ink, "START/PAUSE", 0x2C2768, 0.0022f), On(0, 0.0158f, 1));
        m.Put(Say(ink, "GAMECUBE", 0xD8DAEC, 0.0052f, true, "Arial", true), On(0, 0.0270f, 1));
        foreach (var s in new[] { -1, 1 })
        {
            // A trigger is hollow where the finger lies.
            var trigger = Clay.Cut(0.0024f, Clay.Loaf(Mesh.Round(0.0235f, 0.0190f, 0.0070f, 5, s * 0.0450f, 0.0290f), _ => -0.0310f, _ => -0.0020f, 0.0050f, 0.0090f), Clay.Bar(new(s * 0.0200f, 0.0450f, -0.0125f), new(s * 0.0700f, 0.0430f, -0.0125f), 0.0100f, 0.0100f));
            m.Put(Clay.Cast(trigger, new(Math.Min(s * 0.0310f, s * 0.0590f), 0.0170f, -0.0330f), new(Math.Max(s * 0.0310f, s * 0.0590f), 0.0410f, 0), 0.0014f, Matter.ButtonWhite));
        }
        // The blue one before the right trigger.
        m.Put(new Mesh().Plate(Mesh.Round(0.0230f, 0.0080f, 0.0034f), 0.0046f, 0.0018f, Matter.GridBlue), Turn(-0.42f) * Move(0.0490f, 0.0325f, 0.0010f));
        return new Mesh().Put(m, Mesh.Lying);
    }

    // ---- Wii ----

    /// <summary>The remote: long and white, with a cross at the far end.</summary>
    public static Mesh Wand(Ink ink)
    {
        const float top = 0.0150f;
        var m = new Mesh().Plate(Mesh.Round(0.0362f, 0.1480f, 0.0050f), 2 * top, 0.0050f, Matter.ButtonWhite, 5).Put(Split(Mesh.Round(0.0362f, 0.1480f, 0.0050f), Matter.PsxGrey), 0, 0, -0.0010f);
        // The trigger underneath, in its hollow, and the lid of the batteries.
        m.Put(new Mesh().Plate(Mesh.Round(0.0230f, 0.0300f, 0.0060f), 0.0040f, 0.0016f, Matter.ButtonWhite, 3), Matrix4x4.CreateRotationX(0.10f) * Move(0, 0.0420f, -top - 0.0010f));
        m.Put(new Mesh().Plate(Mesh.Round(0.0300f, 0.0700f, 0.0030f), 0.0010f, 0.0004f, Matter.ButtonWhite, 1), 0, -0.0310f, -top);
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
        // Its back is a bow from the thick end with the stick to the slender one with the cable, and its far end is cut off.
        var form = Clay.Cut(0.0050f, Clay.Horn(1.0f, (0, 0.0420f, 0.0000f, 0.0185f), (0, 0.0180f, 0.0008f, 0.0190f), (0, -0.0080f, -0.0010f, 0.0172f), (0, -0.0320f, -0.0070f, 0.0132f), (0, -0.0500f, -0.0130f, 0.0088f)),
            Clay.Block(new(0, 0.0760f, 0), new(0.1f, 0.0600f, 0.1f), 0.0010f), Clay.Block(new(0, 0.0300f, 0.0590f), new(0.0420f, 0.0460f, 0.0860f), 0.0060f));
        var m = Clay.Cast(form, new(-0.024f, -0.062f, -0.026f), new(0.024f, 0.050f, 0.024f), 0.00125f, Matter.ButtonWhite);
        m.Put(Clay.Seam(form, q => -0.0005f - 0.0110f * Ease.Soft(-q.Y, -0.0100f, 0.0560f), 0.0700f, 0.0005f, Matter.PsxDark, 0));
        var at = Clay.On(form, 0, 0.0250f, 0, 0);
        m.Put(new Mesh().Turned(Matter.ButtonWhite, true, false, 48, (0.0148f, -0.0020f), (0.0147f, 0.0004f), (0.0140f, 0.0008f)), at).Put(Gate(0.0142f, 0.0106f, 0.0030f, Matter.ButtonWhite, 0.0010f), Move(0, 0, 0.0003f) * at);
        m.Put(new Mesh().Turned(Matter.Hole, true, false, 40, (0.0105f, 0.0004f), (0.0100f, 0.0005f)), at).Put(Stick(0.0088f, 0.0135f, Matter.ButtonWhite, true), at);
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
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Plate(Mesh.Round(0.0440f, 0.1060f, 0.0200f, 10), 0.0220f, 0.0100f, Matter.PadBlack, 6), s * 0.0960f, 0.0000f, -0.0095f);
        m.Put(new Mesh().Plate(Mesh.Round(0.1440f, 0.0850f, 0.0020f), 0.0004f, 0.0001f, Matter.Hole, 1), 0, 0.0010f, top);
        m.Put(new Mesh().Plate(Mesh.Round(0.1370f, 0.0780f, 0.0008f), 0.0004f, 0.0001f, Matter.GbaGlass, 1), 0, 0.0010f, top + 0.0002f);
        // Behind the dark strip above it is what the remote is aimed at, and in front of it the camera.
        m.Put(new Mesh().Plate(Mesh.Round(0.0600f, 0.0090f, 0.0020f), 0.0004f, 0.0001f, Matter.Smoke, 1), 0, 0.0545f, top);
        m.Put(new Mesh().Turned(Matter.GenGloss, true, false, 20, (0.0022f, 0), (0.0020f, 0.0004f)), 0, 0.0475f, top);
        foreach (var s in new[] { -1, 1 })
        {
            m.Put(new Mesh().Turned(Matter.PadBlack, true, false, 48, (0.0140f, 0), (0.0139f, 0.0005f), (0.0132f, 0.0008f), (0.0122f, 0.0004f)), s * x, 0.0380f, top);
            m.Put(Stick(0.0094f, 0.0125f, Matter.Rubber, false, Matter.GenGloss), s * x, 0.0380f, top + 0.0003f);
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
        // A face with its own edge, which ends in a bow at each handle. The handles are like almonds.
        Vector2[] half = [new(0.0180f, -0.0310f), new(0.0350f, -0.0385f), new(0.0510f, -0.0270f), new(0.0625f, -0.0080f), new(0.0650f, 0.0120f), new(0.0560f, 0.0320f), new(0.0310f, 0.0430f), new(0.0230f, 0.0385f)];
        var face = Clay.Loaf(Kit.Soft([.. half, .. half.Reverse().Select(p => new Vector2(-p.X, p.Y))], 0.0110f, 6), _ => -0.0140f, q => 0.0120f - 0.0030f * MathF.Pow(q.X / 0.065f, 2) - 0.0020f * Ease.Soft(-q.Y, 0.0100f, 0.0380f), 0.0034f, 0.0080f);
        var handle = Clay.Horn(1.1f, (0.0480f, 0.0080f, -0.0135f, 0.0200f), (0.0565f, -0.0160f, -0.0150f, 0.0190f), (0.0605f, -0.0400f, -0.0190f, 0.0160f), (0.0600f, -0.0590f, -0.0240f, 0.0105f));
        // Each stick and the cross stand on a low hill, and behind the middle is the place for memory cards.
        static Form Hill(float x, float y, float r, float high) => Clay.Loaf(Clay.Ring(r, x, y), _ => -0.0100f, _ => high, 0.0050f);
        var back = Clay.Loaf(Mesh.Round(0.0440f, 0.0300f, 0.0040f, 4, 0, 0.0300f), _ => -0.0200f, q => 0.0112f - 0.0030f * Ease.Soft(q.Y, 0.0260f, 0.0450f), 0.0026f);
        const float sx = 0.0410f, high = 0.0140f, lx = 0.0208f, low = -0.0100f;
        var body = Clay.Join(0.0060f, Clay.Twice(Clay.Join(0.0016f, face, handle, back)), Hill(-sx, high, 0.0165f, 0.0128f), Hill(-lx, low, 0.0168f, 0.0136f), Hill(lx, low, 0.0168f, 0.0136f));
        var form = Clay.Cut(0.0010f, body, Clay.Loaf(Clay.Ring(0.0128f, -sx, high), _ => 0.0040f, _ => 0.04f, 0.0004f), Clay.Loaf(Clay.Ring(0.0128f, lx, low), _ => 0.0040f, _ => 0.04f, 0.0004f));
        var m = Clay.Cast(form, new(-0.084f, -0.074f, -0.038f), new(0.084f, 0.048f, 0.020f), 0.00138f, Matter.GenBlack);
        m.Put(Clay.Seam(form, q => -0.0060f - 0.0130f * Ease.Soft(-q.Y, 0.0000f, 0.0680f), 0.0600f, 0.0005f, Matter.Hole));
        Matrix4x4 On(float x, float y, float tilt = 0.6f) => Clay.On(form, x, y, 0, tilt);
        foreach (var (x, y) in new[] { (-sx, high), (lx, low) })
        {
            var at = Clay.On(body, x, y, 0, 0);
            m.Put(new Mesh().Turned(Matter.GenGloss, true, false, 40, (0.0136f, -0.0010f), (0.0135f, 0.0004f), (0.0128f, 0.0006f), (0.0120f, -0.0010f), (0.0112f, -0.0060f)), at);
            m.Put(Stick(0.0092f, 0.0165f, Matter.Rubber, false, Matter.GenGloss), Move(0, 0, -0.0050f) * at);
        }
        var cross = Clay.On(form, -lx, low, 0, 0);
        m.Put(new Mesh().Turned(Matter.GenGloss, true, false, 48, (0.0134f, -0.0010f), (0.0133f, 0.0012f), (0.0126f, 0.0020f), (0.0110f, 0.0018f), (0.0010f, 0.0010f)), cross);
        m.Put(new Mesh().Plate(CrossOf(0.0236f, 0.0076f, 0.0014f), 0.0044f, 0.0014f, Matter.GenGloss), Move(0, 0, 0.0010f) * cross);
        // The four stand in a glossy field.
        m.Put(new Mesh().Plate(Mesh.Circle(0.0112f, 44), 0.0006f, 0.0002f, Matter.GenGloss), On(sx, high));
        foreach (var (x, y, c, t) in new[] { (0f, -0.0105f, Matter.PadGreen, "A"), (0.0105f, 0f, Matter.NesRed, "B"), (-0.0105f, 0f, Matter.PadBlue, "X"), (0f, 0.0105f, Matter.PadYellow, "Y") })
            m.Put(Button(0.0052f, 0.0040f, c, 0, 0.0008f), On(sx + x, high + y)).Put(Say(ink, t, 0xF4F4F0, 0.0050f), Move(0, 0, 0.0049f) * On(sx + x, high + y));
        foreach (var (x, y, r, c) in new[] { (0.0410f, -0.0155f, 0.0040f, Matter.White), (0.0520f, -0.0065f, 0.0040f, Matter.GenGloss), (-0.0530f, -0.0065f, 0.0032f, Matter.PsxDark), (-0.0465f, -0.0140f, 0.0032f, Matter.PsxDark) })
            m.Put(new Mesh().Turned(Matter.GenGloss, true, false, 28, (r + 0.0014f, -0.0010f), (r + 0.0013f, 0.0003f), (r + 0.0006f, 0.0004f), (r + 0.0002f, 0.0001f)), On(x, y)).Put(Button(r, 0.0018f, c, 0, 0.0005f), On(x, y));
        // The jewel in its frame.
        var jewel = On(0, 0.0165f, 1);
        m.Put(new Mesh().Turned(Matter.GenBlack, false, false, 56, (0.0146f, -0.0010f), (0.0145f, 0.0006f), (0.0138f, 0.0010f), (0.0128f, 0.0004f)), jewel);
        m.Put(new Mesh().Turned(Matter.GenGloss, true, false, 56, (0.0128f, 0.0002f), (0.0122f, 0.0012f), (0.0090f, 0.0022f), (0.0045f, 0.0027f), (0.0002f, 0.0028f)), jewel);
        foreach (var turn in new[] { 0.62f, -0.62f }) m.Put(new Mesh().Plate([new(0.0082f, 0), new(0.0012f, 0.0011f), new(-0.0012f, 0.0011f), new(-0.0082f, 0), new(-0.0012f, -0.0011f), new(0.0012f, -0.0011f)], 0.0010f, 0.0002f, Matter.Lime, 1), Turn(turn) * Move(0, 0, 0.0025f) * jewel);
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Plate(Mesh.Round(0.0230f, 0.0140f, 0.0050f), 0.0200f, 0.0050f, Matter.GenGloss, 4), Turn(-s * 0.36f) * Move(s * 0.0430f, 0.0340f, -0.0200f));
        return new Mesh().Put(m, Mesh.Lying);
    }

    // ---- Xbox 360 ----

    /// <summary>The white one, with a silver button in its middle that has a ring of lights around it.</summary>
    public static Mesh Breath(Ink ink)
    {
        // All in one soft piece: shoulders, a hollow between them at the back, and handles that grow out of it. Its underside is grey.
        Vector2[] half = [new(0.0200f, -0.0290f), new(0.0350f, -0.0380f), new(0.0520f, -0.0300f), new(0.0640f, -0.0080f), new(0.0650f, 0.0130f), new(0.0540f, 0.0330f), new(0.0340f, 0.0360f), new(0.0170f, 0.0290f)];
        var face = Clay.Loaf(Kit.Soft([.. half, .. half.Reverse().Select(p => new Vector2(-p.X, p.Y))], 0.0130f, 7), _ => -0.0140f, q => 0.0112f - 0.0050f * MathF.Pow(q.X / 0.065f, 2) - 0.0020f * Ease.Soft(-q.Y, 0.0100f, 0.0380f), 0.0080f, 0.0080f);
        var handle = Clay.Horn(1.05f, (0.0470f, 0.0090f, -0.0125f, 0.0205f), (0.0550f, -0.0160f, -0.0135f, 0.0205f), (0.0605f, -0.0420f, -0.0175f, 0.0172f), (0.0615f, -0.0600f, -0.0220f, 0.0120f));
        static Form Hill(float x, float y, float r, float high) => Clay.Loaf(Clay.Ring(r, x, y), _ => -0.0100f, _ => high, 0.0050f);
        const float sx = 0.0410f, high = 0.0130f, lx = 0.0205f, low = -0.0100f;
        var body = Clay.Join(0.0080f, Clay.Twice(Clay.Join(0.0120f, face, handle)), Hill(-sx, high, 0.0160f, 0.0112f), Hill(-lx, low, 0.0165f, 0.0122f), Hill(lx, low, 0.0165f, 0.0122f));
        var form = Clay.Cut(0.0010f, body, Clay.Loaf(Clay.Ring(0.0128f, -sx, high), _ => 0.0030f, _ => 0.04f, 0.0004f), Clay.Loaf(Clay.Ring(0.0128f, lx, low), _ => 0.0030f, _ => 0.04f, 0.0004f));
        static float Split(Vector2 q) => -0.0090f - 0.0100f * Ease.Soft(-q.Y, 0.0100f, 0.0680f);
        var m = Clay.Cast(form, new(-0.084f, -0.076f, -0.038f), new(0.084f, 0.042f, 0.018f), 0.00138f, p => p.Z < Split(new(p.X, p.Y)) - 0.0003f ? Matter.PsxDark : Matter.CaseWhite);
        m.Put(Clay.Seam(form, q => Split(q), 0.0600f, 0.0024f, Matter.PsxDark));
        Matrix4x4 On(float x, float y, float tilt = 0.6f) => Clay.On(form, x, y, 0, tilt);
        foreach (var (x, y) in new[] { (-sx, high), (lx, low) })
        {
            var at = Clay.On(body, x, y, 0, 0);
            m.Put(new Mesh().Turned(Matter.CaseWhite, true, false, 48, (0.0138f, -0.0010f), (0.0137f, 0.0004f), (0.0130f, 0.0006f), (0.0121f, -0.0008f)), at);
            m.Put(new Mesh().Turned(Matter.GenGloss, true, false, 40, (0.0122f, -0.0006f), (0.0112f, -0.0060f)), at);
            m.Put(Stick(0.0094f, 0.0165f, Matter.PsxDark, false, Matter.GenGloss), Move(0, 0, -0.0050f) * at);
        }
        var cross = Clay.On(form, -lx, low, 0, 0);
        m.Put(new Mesh().Turned(Matter.PsxDark, true, false, 48, (0.0132f, -0.0010f), (0.0131f, 0.0016f), (0.0124f, 0.0024f), (0.0110f, 0.0022f), (0.0010f, 0.0012f)), cross);
        m.Put(new Mesh().Plate(CrossOf(0.0236f, 0.0086f, 0.0018f), 0.0046f, 0.0014f, Matter.PsxDark), Move(0, 0, 0.0014f) * cross);
        foreach (var (x, y, c, t) in new[] { (sx, high - 0.0104f, Matter.PadGreen, "A"), (sx + 0.0104f, high, Matter.NesRed, "B"), (sx - 0.0104f, high, Matter.PadBlue, "X"), (sx, high + 0.0104f, Matter.PadYellow, "Y") })
            m.Put(Button(0.0050f, 0.0038f, c, 0, 0.0008f), On(x, y)).Put(Say(ink, t, 0xF4F4F0, 0.0048f), Move(0, 0, 0.0047f) * On(x, y));
        foreach (var s in new[] { -1, 1 })
        {
            m.Put(Button(0.0033f, 0.0014f, Matter.CaseWhite, 0, 0.0002f), On(s * 0.0165f, 0.0120f));
            m.Put(new Mesh().Fill(Kit.Soft([new(s * 0.0014f, 0), new(-s * 0.0010f, s * 0.0013f), new(-s * 0.0010f, -s * 0.0013f)], 0.0001f), 0, true, Matter.PsxDark), Move(0, 0, 0.0018f) * On(s * 0.0165f, 0.0120f));
            m.Put(new Mesh().Plate(Mesh.Round(0.0280f, 0.0080f, 0.0034f), 0.0080f, 0.0030f, Matter.CaseWhite, 4), Turn(-s * 0.20f) * Move(s * 0.0440f, 0.0330f, 0.0000f));
            m.Put(new Mesh().Plate(Mesh.Round(0.0170f, 0.0160f, 0.0050f), 0.0150f, 0.0050f, Matter.PsxDark, 4), Turn(-s * 0.20f) * Move(s * 0.0460f, 0.0330f, -0.0130f));
        }
        m.Put(new Mesh().Turned(Matter.PsxDark, true, false, 48, (0.0098f, -0.0010f), (0.0096f, 0.0008f), (0.0084f, 0.0009f)), On(0, 0.0130f));
        m.Put(new Mesh().Turned(Matter.Silver, true, false, 48, (0.0084f, 0.0004f), (0.0080f, 0.0016f), (0.0052f, 0.0026f), (0.0002f, 0.0030f)), On(0, 0.0130f));
        foreach (var turn in new[] { 0.80f, -0.80f }) m.Put(new Mesh().Plate([new(0.0066f, 0.0008f), new(0, 0.0003f), new(-0.0066f, 0.0008f), new(-0.0066f, -0.0008f), new(0, -0.0003f), new(0.0066f, -0.0008f)], 0.0010f, 0.0002f, Matter.PadGreen, 1), Turn(turn) * Move(0, 0, 0.0026f) * On(0, 0.0130f));
        // The first of four players.
        m.Put(new Mesh().Fill([.. Enumerable.Range(0, 7).Select(i => MathF.PI / 2 * (1.08f + 0.84f * i / 6)).Select(a => new Vector2(MathF.Cos(a), MathF.Sin(a)) * 0.0094f), .. Enumerable.Range(0, 7).Select(i => MathF.PI / 2 * (1.92f - 0.84f * i / 6)).Select(a => new Vector2(MathF.Cos(a), MathF.Sin(a)) * 0.0084f)], 0, true, Matter.LedGreen), Move(0, 0, 0.0012f) * On(0, 0.0130f));
        return new Mesh().Put(m, Mesh.Lying);
    }

    // ---- Dreamcast ----

    /// <summary>Wide and white, with two pointed handles, a stick over the cross, and a window for the small screen of its memory.</summary>
    public static Mesh Shield(Ink ink)
    {
        Vector2[] half = [new(0.0270f, -0.0620f), new(0.0390f, -0.0730f), new(0.0500f, -0.0940f), new(0.0600f, -0.0880f), new(0.0690f, -0.0520f), new(0.0735f, -0.0150f), new(0.0700f, 0.0270f), new(0.0500f, 0.0340f), new(0.0340f, 0.0470f), new(0.0140f, 0.0560f)];
        // It gets thinner to its edges, and the handles go down. The back is a deep bow, the deepest where the memory is.
        static float Hang(Vector2 q) => 0.0120f * Ease.Soft(-q.Y, 0.0200f, 0.1000f);
        var body = Clay.Loaf(Kit.Soft([.. half, .. half.Reverse().Select(p => new Vector2(-p.X, p.Y))], 0.0100f, 6), q => -0.0120f - 0.0080f * (1 - Ease.Soft(q.Length(), 0.0150f, 0.0600f)) - Hang(q), q => 0.0140f - 0.0030f * Ease.Soft(Math.Abs(q.X), 0.0400f, 0.0740f) - Hang(q), 0.0060f, 0.0105f);
        const float sx = 0.0535f, sy = 0.0080f, cx = 0.0480f, cy = -0.0060f;
        var form = Clay.Join(0.0040f, body, Clay.Loaf(Clay.Ring(0.0160f, -sx, sy), _ => -0.0060f, _ => 0.0158f, 0.0040f));
        var m = Clay.Cast(form, new(-0.080f, -0.100f, -0.036f), new(0.080f, 0.062f, 0.020f), 0.00140f, Matter.White);
        m.Put(Clay.Seam(form, q => -0.0010f - Hang(q), 0.0700f, 0.0005f, Matter.PsxDark, 0));
        Matrix4x4 On(float x, float y, float tilt = 0.8f) => Clay.On(form, x, y, 0, tilt);
        // Its middle is a round piece of its own, with a thin gap around it.
        Mesh Gap(float r, float from, float to) => On2(Enumerable.Range(0, 61).Select(i => (from + (to - from) * i / 60) * MathF.PI / 180).Select(a => new Vector2(r * MathF.Cos(a), -0.0015f + r * MathF.Sin(a))).ToList());
        Mesh On2(List<Vector2> way)
        {
            var line = new Mesh();
            for (var i = 0; i < way.Count - 1; i++)
            {
                var (a, b) = (Vector3.Transform(default, Clay.On(form, way[i].X, way[i].Y, 0.00014f)), Vector3.Transform(default, Clay.On(form, way[i + 1].X, way[i + 1].Y, 0.00014f)));
                var side = Vector3.Normalize(Vector3.Cross(b - a, Vector3.UnitZ)) * 0.0003f;
                var first = line.Vertices.Count;
                foreach (var p in new[] { a - side, a + side, b + side, b - side }) line.Vertices.Add(new(p, Vector3.UnitZ, default, (int)Matter.PsxDark));
                line.Indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
            }
            return line;
        }
        m.Put(Gap(0.0560f, -139, -34)).Put(Gap(0.0560f, 20, 40)).Put(Gap(0.0560f, 140, 152));
        // The grey field with the window, and the memory behind that.
        var flat = On(0, 0.0120f, 0);
        Vector2[] field = [new(0.0245f, 0.0385f), new(0.0245f, -0.0200f), new(0.0140f, -0.0340f), new(-0.0140f, -0.0340f), new(-0.0245f, -0.0200f), new(-0.0245f, 0.0385f)];
        m.Put(new Mesh().Plate(Mesh.Inset(Kit.Soft([.. field.Reverse()], 0.0120f, 6), -0.0004f), 0.0004f, 0.0001f, Matter.PsxDark, 1), flat);
        m.Put(new Mesh().Plate(Kit.Soft([.. field.Reverse()], 0.0120f, 6), 0.0012f, 0.0004f, Matter.DmgGrey, 2), flat);
        m.Put(new Mesh().Plate(Mesh.Round(0.0370f, 0.0330f, 0.0050f), 0.0022f, 0.0008f, Matter.DmgGrey), Move(0, -0.0020f, 0) * flat);
        m.Put(new Mesh().Plate(Mesh.Round(0.0320f, 0.0280f, 0.0030f), 0.0006f, 0.0001f, Matter.Hole, 1), Move(0, -0.0020f, 0.0010f) * flat);
        m.Put(new Mesh().Plate(Mesh.Round(0.0300f, 0.0220f, 0.0014f), 0.0006f, 0.0001f, Matter.Mint, 1), Move(0, -0.0010f, 0.0011f) * flat);
        m.Put(Say(ink, "Dreamcast", 0x6A6A70, 0.0046f, false), Move(0, 0.0230f, 0.0008f) * flat);
        // The stick has no hole around it, only a round hill.
        var stick = On(-sx, sy, 0);
        m.Put(new Mesh().Turned(Matter.PsxDark, true, false, 44, (0.0114f, 0), (0.0112f, 0.0003f)), stick);
        m.Put(new Mesh().Turned(Matter.DmgGrey, true, false, 44, (0.0106f, 0), (0.0108f, 0.0036f), (0.0104f, 0.0050f), (0.0092f, 0.0058f), (0.0060f, 0.0050f), (0.0001f, 0.0045f)), stick);
        for (var i = 0; i < 12; i++) m.Put(new Mesh().Turned(Matter.DmgGrey, true, false, 8, (0.0005f, 0), (0.0004f, 0.0004f)), Move(0.0058f * MathF.Cos(MathF.Tau * i / 12), 0.0058f * MathF.Sin(MathF.Tau * i / 12), 0.0050f) * stick);
        m.Put(Key(CrossOf(0.0250f, 0.0092f, 0.0012f), 0.0042f, 0.0014f, Matter.DmgGrey), On(-0.0470f, -0.0240f, 0.6f));
        foreach (var (x, y, n, c) in new[] { (0f, -0.0128f, "A", Matter.NesRed), (0.0128f, 0f, "B", Matter.PadBlue), (-0.0128f, 0f, "X", Matter.PadYellow), (0f, 0.0128f, "Y", Matter.PadGreen) })
            m.Put(Button(0.0060f, 0.0044f, c, 0, 0.0005f), On(cx + x, cy + y)).Put(Say(ink, n, 0xF2F0EA, 0.0058f), Move(0, 0, 0.0050f) * On(cx + x, cy + y));
        m.Put(Key(Kit.Soft([new(0.0064f, -0.0042f), new(0, 0.0066f), new(-0.0064f, -0.0042f)], 0.0014f), 0.0030f, 0.0010f, Matter.DmgGrey), On(0, -0.0490f));
        m.Put(Say(ink, "START", 0x77757A, 0.0032f), On(0, -0.0565f, 1));
        // Its triggers.
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Plate(Mesh.Round(0.0210f, 0.0160f, 0.0050f), 0.0190f, 0.0050f, Matter.DmgGrey, 4), Turn(-s * 0.30f) * Move(s * 0.0560f, 0.0270f, -0.0110f));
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
        m.Put(Clay.Seam(form, _ => -0.0010f, 0.0500f, 0.0005f, Matter.Hole));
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
        m.Put(Clay.Seam(form, _ => -0.0008f, 0.0450f, 0.0005f, Matter.PsxDark));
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
        // The long keys at the edge follow the round ends.
        foreach (var s in new[] { -1, 1 })
        {
            Vector2 At(float a, float by) => new(s * (d + (r + by) * MathF.Sin(a)), (r + by) * MathF.Cos(a));
            Vector2[] bow = [.. Enumerable.Range(0, 15).Select(i => At(-0.62f + 1.24f * i / 14, 0.0032f)), .. Enumerable.Range(0, 15).Select(i => At(0.62f - 1.24f * i / 14, -0.0040f))];
            m.Put(new Mesh().Plate(Kit.Soft(s > 0 ? [.. bow.Reverse()] : bow, 0.0022f), 0.0100f, 0.0030f, Matter.SnesDark), 0, 0, -0.0005f);
        }
        return new Mesh().Put(m, Mesh.Lying);
    }

    // ---- NES and Master System: flat, with straight edges ----

    public static Mesh Brick(Ink ink)
    {
        var m = new Mesh().Plate(Mesh.Round(0.1220f, 0.0530f, 0.0026f), 0.0180f, 0.0016f, Matter.NesLight, 3).Put(Split(Mesh.Round(0.1220f, 0.0530f, 0.0026f), Matter.PsxDark), 0, 0, -0.0015f);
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
        var m = new Mesh().Plate(Mesh.Round(0.1180f, 0.0500f, 0.0040f), 0.0170f, 0.0026f, Matter.SmsBlack, 3).Put(Split(Mesh.Round(0.1180f, 0.0500f, 0.0040f), Matter.Hole), 0, 0, -0.0010f);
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
