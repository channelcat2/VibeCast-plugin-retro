using System.Numerics;

namespace VibeCast.Retro.Room.Kits;

/// <summary>A beige PC that lies on the table with its monitor on top, a keyboard and a mouse. A game comes on a floppy disk, or on a CD, see <see cref="DosDisc"/>.</summary>
internal class DosPc : Kit
{
    public override string Id => "dos";
    public override Vector3 Box => new(0.146f, 0.184f, 0.034f);
    public override uint Band => 0x2B2E36;
    public override Vector3 MediaSize => new(0.090f, 0.094f, 0.0034f);
    public override string Medium => "disk";
    public override bool Shutters => true;
    public override bool Blown => false;

    private const float W = 0.300f, H = 0.0860f, D = 0.200f, Foot = 0.0050f, Front = D / 2, DriveX = 0.0620f, DriveY = 0.0640f;
    /// <summary>It is as large as a real one. Everything below is written down smaller by this.</summary>
    private const float Large = 1.3f;
    private const float Tall = H * Large, ScreenY = Tall + 0.1940f, ScreenZ = 0.1000f, GlassW = 0.1380f, GlassH = 0.1035f;
    public override Pose At => new(0, Plan.TableY, -0.215f);
    public override bool Brings => true;
    public override float Bulge => 0.0090f;
    public override (Pose Middle, float HalfW, float HalfH)? Own => (new Pose(0, ScreenY, ScreenZ - 0.0200f), GlassW, GlassH);
    public override (Vector3 At, Vector3 To) Ready => (new(0.040f, 0.930f, 0.840f), new(0, 0.768f, -0.150f));
    /// <summary>It goes in flat, with the metal first and its sticker up.</summary>
    public override Pose Above => new(DriveX * Large, DriveY * Large, Front * Large + 0.0900f, -90, 180);
    public override Pose Slot => new(DriveX * Large, DriveY * Large, Front * Large - MediaSize.Y / 2 - 0.0015f, -90, 180);
    public override (Vector3 At, Vector3 To) Close => (new(0.18f, 0.86f, 0.52f), new(0.055f, 0.620f, -0.08f));
    public override Vector3 Button => new(-0.0620f * Large, 0.0300f * Large, Front * Large);
    public override (Vector3 At, Vector3 To) Again => (At.At + Button + new Vector3(0.05f, 0.105f, 0.265f), At.At + Button + new Vector3(0.018f, 0.018f, 0));

    public const string Cd = "disc";
    protected static readonly Vector3 CdSize = new(0.120f, 0.120f, 0.0014f);
    public override string[] Forms => ["", Cd];
    public override Vector3 SizeOf(string form) => form == Cd ? CdSize : new(0.090f, 0.094f, 0.0034f);
    public override Mesh Media(Ink ink, string form, bool near) => form == Cd ? new Mesh().Disc(0.0600f, 0.0075f, 0.0012f) : Carts.Floppy(ink, near);

    /// <summary>The tray of the CD drive: where its middle is while it is shut, and how far it comes out.</summary>
    protected const float TrayX = DriveX * Large, TrayY = 0.0390f, TrayZ = Front * Large - 0.0680f;
    protected static readonly Vector3 Out = new(0, 0, 0.1380f);
    private static Mesh CdTray(Ink ink)
    {
        const float face = Front * Large;
        var tray = PlayStation2.Tray(TrayZ, face + 0.0005f, 0.1261f, 0.0156f, Matter.Cream, 0.0622f, 0.0670f, 0.0612f);
        ink.Write(tray, "COMPACT DISC", 0x7A766A, new(0, 0, face + 0.0027f), X, Y, 0.0044f);
        return tray;
    }

    private static IEnumerable<Part> Unit(Ink ink)
    {
        var m = new Mesh();
        void Fill(float x0, float x1, float y0, float y1, float z0, float z1, Matter c, float r = 0.0014f, int steps = 2) => m.Block(new((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new(x1 - x0, y1 - y0, z1 - z0), r, c, steps);
        const float left = -W / 2, right = W / 2;
        foreach (var (x, z) in new[] { (-1, -1), (-1, 1), (1, -1), (1, 1) }) m.Block(new(x * (W / 2 - 0.025f), 0.0030f, z * (D / 2 - 0.025f)), new(0.022f, 0.006f, 0.022f), 0.001f, Matter.Rubber, 1);
        // The metal hood, and the front of plastic before it with a small gap.
        Fill(left, right, Foot, H, -D / 2, Front - 0.0130f, Matter.Cream, 0.0018f);
        Fill(left + 0.002f, right - 0.002f, Foot + 0.002f, H - 0.002f, Front - 0.0140f, Front - 0.0110f, Matter.Hole, 0);
        Fill(left - 0.0010f, right + 0.0010f, Foot - 0.0005f, H + 0.0010f, Front - 0.0120f, Front, Matter.DmgGrey, 0.0026f);
        // A long groove, and slits for the air at the left.
        Fill(left + 0.004f, right - 0.004f, 0.0438f, 0.0446f, Front - 0.0004f, Front + 0.0003f, Matter.Hole, 0);
        for (var i = 0; i < 12; i++) Fill(left + 0.0130f + i * 0.0052f, left + 0.0154f + i * 0.0052f, 0.0530f, 0.0760f, Front - 0.0004f, Front + 0.0003f, Matter.Hole, 0);
        // The drive: a dark slit with a hollow for the fingers in its middle.
        Fill(DriveX - 0.0530f, DriveX + 0.0530f, 0.0500f, 0.0785f, Front - 0.0030f, Front + 0.0010f, Matter.Cream, 0.0010f);
        Fill(DriveX - 0.0365f, DriveX + 0.0365f, DriveY - 0.0024f, DriveY + 0.0024f, Front + 0.0004f, Front + 0.0013f, Matter.Hole, 0);
        Fill(DriveX - 0.0130f, DriveX + 0.0130f, DriveY - 0.0062f, DriveY + 0.0062f, Front + 0.0004f, Front + 0.0012f, Matter.DmgDark, 0.0004f);
        Fill(DriveX - 0.0365f, DriveX + 0.0365f, DriveY - 0.0021f, DriveY + 0.0021f, Front + 0.0006f, Front + 0.0014f, Matter.Hole, 0);
        // Below it the one for CDs. Its tray is a part of its own.
        Fill(DriveX - 0.0530f, DriveX + 0.0530f, 0.0140f, 0.0400f, Front - 0.0030f, Front + 0.0010f, Matter.Cream, 0.0010f);
        Fill(DriveX - 0.0490f, DriveX + 0.0490f, 0.0245f, 0.0375f, Front, Front + 0.0014f, Matter.Hole, 0.0003f, 1);
        m.Put(new Mesh().Turned(Matter.Chrome, true, false, 20, (0.0026f, 0), (0.0025f, 0.0008f), (0.0018f, 0.0008f)).Turned(Matter.Hole, true, false, 16, (0.0017f, 0), (0.0017f, 0.0009f)), DriveX - 0.0440f, 0.0192f, Front + 0.0010f);
        m.Put(new Mesh().Turned(Matter.Rubber, true, false, 24, (0.0032f, 0), (0.0030f, 0.0016f), (0.0026f, 0.0018f)), DriveX - 0.0340f, 0.0192f, Front + 0.0010f);
        Fill(DriveX + 0.0350f, DriveX + 0.0460f, 0.0172f, 0.0212f, Front, Front + 0.0022f, Matter.ButtonWhite, 0.0008f);
        Fill(DriveX + 0.0270f, DriveX + 0.0310f, 0.0184f, 0.0200f, Front, Front + 0.0014f, Matter.Orange, 0.0002f, 1);
        // A lock, a badge, and the bent edges of the hood with its screws.
        m.Put(new Mesh().Turned(Matter.Chrome, true, false, 28, (0.0048f, 0), (0.0046f, 0.0012f), (0.0036f, 0.0015f)).Turned(Matter.Hole, true, false, 4, (0.0014f, 0.0014f), (0.0014f, 0.0017f)), left + 0.1190f, 0.0660f, Front);
        Fill(left + 0.0840f, left + 0.1060f, 0.0560f, 0.0730f, Front - 0.0010f, Front + 0.0006f, Matter.Silver, 0.0006f, 1);
        ink.Write(m, "486", 0x24324E, new(left + 0.0950f, 0.0660f, Front + 0.0007f), X, Y, 0.0100f, true, "Arial", true);
        ink.Write(m, "DX2", 0x24324E, new(left + 0.0950f, 0.0590f, Front + 0.0007f), X, Y, 0.0040f);
        foreach (var s in new[] { -1, 1 })
        {
            Fill(s * W / 2 - 0.0008f, s * W / 2 + 0.0008f, Foot + 0.0020f, 0.0120f, -D / 2 + 0.0010f, Front - 0.0150f, Matter.Cream, 0.0006f, 1);
            for (var i = 0; i < 9; i++) Fill(s * W / 2 - 0.0003f, s * W / 2 + 0.0003f, 0.0350f, 0.0620f, 0.0100f + i * 0.0060f, 0.0126f + i * 0.0060f, Matter.Hole, 0);
        }
        // How fast it is, in green numbers.
        Fill(left + 0.0140f, left + 0.0460f, 0.0185f, 0.0365f, Front - 0.0020f, Front + 0.0006f, Matter.GenGloss, 0.0008f);
        ink.Write(m, "66", 0x46F07A, new(left + 0.0300f, 0.0275f, Front + 0.0008f), X, Y, 0.0150f, true, "Consolas");
        ink.Write(m, "TURBO", 0x55524A, new(-0.0850f, 0.0390f, Front + 0.0002f), X, Y, 0.0036f);
        ink.Write(m, "RESET", 0x55524A, new(-0.0620f, 0.0390f, Front + 0.0002f), X, Y, 0.0036f);
        ink.Write(m, "POWER", 0x55524A, new(-0.0300f, 0.0390f, Front + 0.0002f), X, Y, 0.0036f);
        // Where the keyboard goes in.
        m.Put(new Mesh().Turned(Matter.Hole, true, false, 20, (0.0062f, 0), (0.0062f, 0.0003f)), 0.1300f, 0.0100f, Front + 0.0001f);
        yield return new(m);
        Mesh Key(float w, float h) => new Mesh().Block(Vector3.Zero, new(w, h, 0.0060f), 0.0014f, Matter.ButtonWhite, 2);
        yield return new(Key(0.0130f, 0.0080f), _ => Move(-0.0850f, 0.0300f, Front + 0.0004f));
        yield return new(Key(0.0130f, 0.0080f), a => Move(-0.0620f, 0.0300f, Front + 0.0012f - 0.0026f * a.Reset));
        yield return new(Key(0.0220f, 0.0130f), a => Move(-0.0300f, 0.0285f, Front + 0.0018f - 0.0026f * a.On));
        yield return new(Key(0.0110f, 0.0050f), a => Move(DriveX + 0.0400f, 0.0545f, Front - 0.0014f + (a.Tray ? 0 : 0.0036f * a.In)));
        yield return new(Furniture.Light(0.0014f, Matter.LedGreen), _ => Move(-0.0850f, 0.0200f, Front + 0.0002f)) { Led = true };
        yield return new(new Mesh().Put(new Mesh().Turned(Matter.Rubber, true, true, 20, (0.0055f, 0), (0.0055f, 0.0120f), (0.0032f, 0.0170f)), 0.1300f, 0.0100f, Front + 0.0010f));
    }

    public override IEnumerable<Part> Console(Ink ink)
    {
        foreach (var p in Unit(ink)) yield return p with { Moves = a => (p.Moves?.Invoke(a) ?? Matrix4x4.Identity) * Matrix4x4.CreateScale(Large) };
        yield return new(CdTray(ink), a => Move(TrayX, TrayY, 0) * Matrix4x4.CreateTranslation(Out * a.Lid));
        yield return new(Monitor(ink));
        yield return new(Furniture.Pane(GlassW, GlassH, 1.05f, 24), _ => Own!.Value.Middle.Matrix) { Screen = true };
        yield return new(Furniture.Light(0.0022f, Matter.LedGreen), _ => Move(0.1360f, ScreenY - 0.1335f, ScreenZ + 0.0006f)) { Led = true };
        foreach (var part in Before(Keyboard(ink), Mouse(true), new(0.1300f * Large, 0.0100f * Large, Front * Large + 0.0220f), W * Large / 2)) yield return part;
    }

    /// <summary>A keyboard in front of a computer and a mouse at its right, with their cables: one to a socket in its front, and one along its side to the back.</summary>
    internal static IEnumerable<Part> Before(Mesh keys, Mesh mouse, Vector3 plug, float side)
    {
        const float thick = 0.0024f;
        var front = plug.Z;
        var where = Matrix4x4.CreateScale(1.3f) * Matrix4x4.CreateRotationY(0.02f) * Move(-0.0200f, 0.0098f, front + 0.0900f);
        yield return new(keys, _ => where) { Pad = true };
        var from = new Vector3(plug.X * 0.35f - 0.0200f, 0.0090f, front + 0.0320f);
        yield return new(new Mesh().Cord([.. Mesh.Curve(10, from, from + new Vector3(0.0040f, -0.0040f, -0.0100f), new(Ease.Mix(from.X, plug.X, 0.45f), thick, front + 0.0120f), new(plug.X - 0.0060f, thick + (plug.Y - thick) * 0.3f, front + 0.0130f), plug + new Vector3(0, 0, 0.0040f), plug).Select(v => v with { Y = Math.Max(v.Y, thick) })], thick, Matter.Cable)) { Cable = true };
        var by = new Vector3(Math.Max(side + 0.0650f, 0.2250f), 0, front + 0.0700f);
        yield return new(mouse, _ => Matrix4x4.CreateRotationY(-0.10f) * Move(by.X, 0, by.Z)) { Pad = true };
        var (nose, wall) = (by + new Vector3(0.0040f, 0.0080f, -0.0350f), side + 0.0140f);
        yield return new(new Mesh().Cord([.. Mesh.Curve(10, nose, nose + new Vector3(0.0020f, -0.0030f, -0.0200f), new(by.X + 0.0120f, thick, front - 0.0300f), new(wall + 0.0200f, thick, front - 0.0900f), new(wall, thick, front - 0.1700f), new(wall - 0.0060f, thick, front - 0.2600f), new(wall - 0.0400f, thick, front - 0.3100f)).Select(v => v with { Y = Math.Max(v.Y, thick) })], thick, Matter.Cable)) { Cable = true };
    }

    /// <summary>A mouse with a ball, and one or two buttons.</summary>
    internal static Mesh Mouse(bool two)
    {
        var m = new Mesh();
        if (!two) return m.Block(new(0, 0.0110f, 0), new(0.0580f, 0.0220f, 0.0940f), 0.0052f, Matter.Cream, 3).Block(new(0, 0.0216f, -0.0270f), new(0.0420f, 0.0026f, 0.0280f), 0.0010f, Matter.DmgGrey, 2);
        // Its back is round and high, and its nose low.
        Vector2[] Line(float inset) => Mesh.Round(0.0600f - 2 * inset, 0.1040f - 2 * inset, 0.0240f - inset, 10);
        var body = new Mesh().Skin([(Line(0.0010f), 0.0020f), (Line(0), 0.0040f), (Line(0.0004f), 0.0150f), (Line(0.0030f), 0.0230f), (Line(0.0080f), 0.0285f), (Line(0.0150f), 0.0310f), (Line(0.0225f), 0.0316f)], Matter.Cream, true);
        m.Put(body, Mesh.Lying);
        m.Bend(p => p with { Y = p.Y * Ease.Mix(1, 0.72f, Ease.Soft((0.012f - p.Z) / 0.064f)) });
        // The gap between its buttons.
        return m.Cord([.. Enumerable.Range(0, 9).Select(i => { var z = -0.0280f + i * 0.0026f; return new Vector3(0, 0.0314f * Ease.Mix(1, 0.72f, Ease.Soft((0.012f - z) / 0.064f)), z); })], 0.0006f, Matter.Hole, 6);
    }

    /// <summary>A monitor of fourteen inches on a foot that turns, on top of the PC.</summary>
    private static Mesh Monitor(Ink ink)
    {
        var m = new Mesh();
        const float w = 0.3500f, h = 0.3060f, low = -0.0110f;
        Vector2[] Line(float inset, float round) => Mesh.Round(w - 2 * inset, h - 2 * inset, round, 8, 0, low);
        Vector2[] Hole(float more, float round) => Mesh.Round(2 * (GlassW + more), 2 * (GlassH + more), round, 8);
        Vector2[] Rear(float ww, float hh, float y) => Mesh.Round(ww, hh, 0.0140f, 8, 0, y);
        var c = new Mesh();
        // The front with a rounded edge, and a slope down to the glass. Behind a seam the hood, that gets smaller for the neck of the tube.
        c.Skin([(Line(0.0008f, 0.0120f), -0.0420f), (Line(0, 0.0125f), -0.0400f), (Line(0, 0.0125f), -0.0060f), (Line(0.0014f, 0.0115f), -0.0018f), (Line(0.0050f, 0.0100f), 0), (Hole(0.0190f, 0.0180f), 0), (Hole(0.0178f, 0.0175f), -0.0008f), (Hole(0.0010f, 0.0130f), -0.0140f), (Hole(-0.0020f, 0.0110f), -0.0155f)], Matter.DmgGrey);
        c.Skin([(Line(0.0040f, 0.0110f), -0.0440f), (Line(0.0040f, 0.0110f), -0.0400f)], Matter.Hole);
        c.Skin([(Rear(0.2100f, 0.1900f, low - 0.012f), -0.3300f), (Rear(0.2160f, 0.1960f, low - 0.012f), -0.3270f), (Rear(0.2500f, 0.2200f, low - 0.012f), -0.2400f), (Rear(0.3300f, 0.2860f, low - 0.004f), -0.1500f), (Line(0.0015f, 0.0120f), -0.1320f), (Line(0.0005f, 0.0125f), -0.0435f)], Matter.Cream, back: true);
        for (var i = 0; i < 26; i++) c.Block(new((i - 12.5f) * 0.0105f, low + h / 2 - 0.0008f, -0.0900f), new(0.0046f, 0.0014f, 0.0560f), 0, Matter.Hole);
        // Below the picture: its name, small wheels for light and contrast, and what turns it on.
        ink.Write(c, "MULTISCAN 14", 0x6A665C, new(-0.1050f, -0.1330f, 0.0002f), X, Y, 0.0058f, true, "Arial");
        for (var i = 0; i < 3; i++) c.Block(new(0.0200f + i * 0.0220f, -0.1335f, 0.0002f), new(0.0150f, 0.0052f, 0.0030f), 0.0010f, Matter.Cream, 2);
        c.Block(new(0.1110f, -0.1335f, 0.0006f), new(0.0260f, 0.0120f, 0.0044f), 0.0014f, Matter.ButtonWhite, 2);
        m.Put(c, 0, ScreenY, ScreenZ);
        // Its foot: a plate, and half a ball in it.
        const float back = -0.0350f;
        m.Put(new Mesh().Turned(Matter.Cream, true, false, 56, (0.1240f, 0), (0.1240f, 0.0060f), (0.1220f, 0.0084f), (0.0980f, 0.0110f), (0.0940f, 0.0110f)), Lay(0, Tall, back));
        m.Put(new Mesh().Turned(Matter.DmgGrey, true, false, 56, (0.0800f, 0.0090f), (0.0980f, 0.0200f), (0.1080f, 0.0330f)), Lay(0, Tall, back));
        return m;
    }

    /// <summary>A keyboard that lies, its back to the screen. Smaller than a real one, see <see cref="Before"/>.</summary>
    internal static Mesh Keyboard(Ink ink)
    {
        const float w = 0.260f, d = 0.092f, step = 0.0112f, key = 0.0100f;
        var m = new Mesh();
        m.Block(new(0, 0, 0), new(w, 0.0130f, d), 0.0030f, Matter.Cream, 2);
        void Cap(float x, float row, float wide, Matter c) => m.Block(new(x, 0.0085f, -d / 2 + 0.0210f + row * step), new(wide, 0.0070f, key), 0.0016f, c, 1);
        // The row of F keys, then four rows of letters, and the last with the space bar.
        float Column(float n) => -w / 2 + 0.0120f + n * step;
        Cap(Column(0), -0.6f, key, Matter.DmgGrey);
        for (var i = 0; i < 12; i++) Cap(Column(1.6f + i + i / 4 * 0.45f), -0.6f, key, i / 4 == 1 ? Matter.DmgGrey : Matter.White);
        foreach (var (row, first, count, last) in new[] { (0.8f, 1f, 13, 2f), (1.8f, 1.5f, 12, 1.5f), (2.8f, 1.8f, 11, 2.2f), (3.8f, 2.3f, 10, 2.7f) })
        {
            Cap(Column((first - 1) / 2), row, key + (first - 1) * step, row < 1 ? Matter.White : Matter.DmgGrey);
            for (var i = 0; i < count; i++) Cap(Column(first + i), row, key, Matter.White);
            Cap(Column(first + count + (last - 1) / 2), row, key + (last - 1) * step, Matter.DmgGrey);
        }
        Cap(Column(0.25f), 4.8f, key * 1.5f, Matter.DmgGrey); Cap(Column(2.6f), 4.8f, key * 1.5f, Matter.DmgGrey);
        Cap(Column(7.2f), 4.8f, step * 6.6f, Matter.White);
        Cap(Column(11.9f), 4.8f, key * 1.5f, Matter.DmgGrey); Cap(Column(14.2f), 4.8f, key * 1.5f, Matter.DmgGrey);
        // Arrows and the block above them.
        for (var i = 0; i < 3; i++)
        {
            Cap(Column(16f + i), 0.8f, key, Matter.DmgGrey); Cap(Column(16f + i), 1.8f, key, Matter.DmgGrey); Cap(Column(16f + i), 4.8f, key, Matter.DmgGrey);
        }
        Cap(Column(17), 3.8f, key, Matter.DmgGrey);
        for (var r = 0; r < 5; r++) for (var i = 0; i < 2; i++) Cap(Column(19.4f + i), 0.8f + r, key, Matter.White);
        return m;
    }
}

/// <summary>The same PC for a game that came on a CD, which goes in on the tray of its second drive.</summary>
internal sealed class DosDisc : DosPc
{
    public override Kit Machine => All["dos"];
    public override Vector3 MediaSize => CdSize;
    public override string Medium => "disc";
    public override bool Shutters => false;
    public override bool HasLid => true;
    public override Vector3 Slides => Out;
    public override Pose Above => new(TrayX, 0.1700f, TrayZ + 0.1900f, -62);
    public override Pose? Between => Slot with { At = Slot.At + Slides };
    public override Pose Slot => new(TrayX, TrayY + 0.0030f, TrayZ, -90);
}

/// <summary>A small computer in one piece with its screen, a disk drive under it, and a keyboard and a square mouse. Its games are on that screen.</summary>
internal sealed class Macintosh : Kit
{
    public override string Id => "mac";
    public override Vector3 Box => new(0.150f, 0.190f, 0.032f);
    public override uint Band => 0xE8E4DA;
    public override Vector3 MediaSize => new(0.090f, 0.094f, 0.0034f);
    public override string Medium => "disk";
    public override bool Shutters => true;
    public override bool Blown => false;

    private const float W = 0.190f, H = 0.240f, D = 0.190f, Foot = 0.0060f, Front = D / 2, DriveX = 0.0300f, DriveY = 0.0720f;
    private const float Large = 1.3f, Look = 0.1620f, GlassW = 0.0865f, GlassH = 0.0649f;
    public override Pose At => new(0, Plan.TableY, -0.200f);
    public override bool Brings => true;
    public override float Bulge => 0.0058f;
    public override (Pose Middle, float HalfW, float HalfH)? Own => (new Pose(0, Look * Large, (Front - 0.0125f) * Large), GlassW, GlassH);
    public override (Vector3 At, Vector3 To) Ready => (new(0.040f, 0.850f, 0.600f), new(0, 0.700f, -0.120f));
    public override Pose Above => new(DriveX * Large, DriveY * Large, Front * Large + 0.0900f, -90, 180);
    public override Pose Slot => new(DriveX * Large, DriveY * Large, Front * Large - MediaSize.Y / 2 - 0.0015f, -90, 180);
    public override (Vector3 At, Vector3 To) Close => (new(0.16f, 0.86f, 0.54f), new(0.020f, 0.635f, -0.08f));
    public override Vector3 Button => new(-W / 2 * Large, 0.0300f * Large, 0.0300f * Large);
    public override (Vector3 At, Vector3 To) Again => (At.At + new Vector3(-0.300f, 0.150f, 0.250f), At.At + new Vector3(-W / 2 * Large, 0.055f, 0.040f));

    public override Mesh Media(Ink ink, string form, bool near) => Carts.Floppy(ink, near);

    public override IEnumerable<Part> Console(Ink ink)
    {
        foreach (var p in Unit(ink)) yield return p with { Moves = a => (p.Moves?.Invoke(a) ?? Matrix4x4.Identity) * Matrix4x4.CreateScale(Large) };
        yield return new(Furniture.Pane(GlassW, GlassH, 1.05f, 24), _ => Own!.Value.Middle.Matrix) { Screen = true };
        foreach (var part in DosPc.Before(DosPc.Keyboard(ink), DosPc.Mouse(false), new(0.0650f * Large, 0.0290f * Large, (Front + 0.0040f) * Large), W * Large / 2)) yield return part;
    }

    private static IEnumerable<Part> Unit(Ink ink)
    {
        var m = new Mesh();
        void Fill(float x0, float x1, float y0, float y1, float z0, float z1, Matter c, float r = 0.0014f) => m.Block(new((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new(x1 - x0, y1 - y0, z1 - z0), r, c, 2);
        const float left = -W / 2, right = W / 2;
        // The case, with a foot that stands back, and the front as a frame of its own.
        Fill(left + 0.006f, right - 0.006f, 0, 0.0200f, -D / 2 + 0.006f, Front - 0.0120f, Matter.Cream, 0.0020f);
        Fill(left, right, 0.0180f, H, -D / 2, Front - 0.0200f, Matter.Cream, 0.0050f);
        // Its edge is round, and the screen lies deep behind a sloping frame. Its glass is a part of its own.
        const float up = (0.0174f + H) / 2, tall = H - 0.0168f, look = Look;
        Vector2[] Edge(float inset) => Mesh.Round(W + 0.0012f - 2 * inset, tall - 2 * inset, 0.0085f - inset, 8, 0, up);
        Vector2[] Opening(float inset, float r) => Mesh.Round(0.1520f - 2 * inset, 0.1200f - 2 * inset, r, 8, 0, look);
        m.Skin([(Edge(0), Front - 0.0260f), (Edge(0), Front - 0.0110f), (Edge(0), Front - 0.0030f), (Edge(0.0009f), Front - 0.0009f), (Edge(0.0030f), Front), (Opening(0, 0.0080f), Front), (Opening(0.0008f, 0.0080f), Front - 0.0006f), (Opening(0.0085f, 0.0110f), Front - 0.0095f), (Opening(0.0092f, 0.0105f), Front - 0.0125f)], Matter.Cream, false, false, r => r >= 6 ? Matter.DmgGrey : Matter.Cream);
        // A groove around the foot of the front, and a small badge at the left.
        Fill(left + 0.0040f, right - 0.0040f, 0.0452f, 0.0460f, Front - 0.0004f, Front + 0.0002f, Matter.DmgDark, 0);
        Fill(left + 0.0150f, left + 0.0260f, 0.0560f, 0.0670f, Front - 0.0006f, Front + 0.0004f, Matter.DmgGrey, 0.0005f);
        // Slits low at both sides, and a hollow to carry it by.
        foreach (var s in new[] { -1, 1 }) for (var i = 0; i < 16; i++) Fill(s * W / 2 - 0.0004f, s * W / 2 + 0.0004f, 0.0560f, 0.0760f, -0.0800f + i * 0.0056f, -0.0774f + i * 0.0056f, Matter.Hole, 0);
        Fill(-0.0450f, 0.0450f, H - 0.0004f, H + 0.0003f, 0.0100f, 0.0330f, Matter.DmgDark, 0);
        // The drive, with the hollow for a finger at its right end.
        Fill(DriveX - 0.0370f, DriveX + 0.0370f, DriveY - 0.0023f, DriveY + 0.0023f, Front - 0.0010f, Front + 0.0005f, Matter.Hole, 0);
        Fill(DriveX + 0.0120f, DriveX + 0.0310f, DriveY - 0.0052f, DriveY + 0.0052f, Front - 0.0010f, Front + 0.0004f, Matter.DmgGrey, 0.0004f);
        Fill(DriveX - 0.0370f, DriveX + 0.0370f, DriveY - 0.0020f, DriveY + 0.0020f, Front + 0.0001f, Front + 0.0007f, Matter.Hole, 0);
        // Slits for the air on top, and where the keyboard goes in.
        for (var i = 0; i < 14; i++) Fill(left + 0.0200f + i * 0.0112f, left + 0.0250f + i * 0.0112f, H - 0.0004f, H + 0.0003f, -D / 2 + 0.0150f, -D / 2 + 0.0650f, Matter.Hole, 0);
        Fill(0.0580f, 0.0720f, 0.0230f, 0.0350f, Front - 0.0010f, Front + 0.0004f, Matter.Hole, 0);
        yield return new(m);
        // What starts it anew sticks out at the left side.
        yield return new(new Mesh().Block(Vector3.Zero, new(0.0060f, 0.0100f, 0.0180f), 0.0014f, Matter.DmgGrey, 2), a => Move(-W / 2 - 0.0012f + 0.0026f * a.Reset, 0.0300f, 0.0300f));
        yield return new(new Mesh().Block(new(0.0650f, 0.0290f, Front + 0.0010f), new(0.0110f, 0.0090f, 0.0060f), 0.0012f, Matter.DmgGrey, 1));
    }
}
