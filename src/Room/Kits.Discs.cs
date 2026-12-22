using System.Numerics;

namespace VibeCast.Retro.Room.Kits;

/// <summary>The tall black console whose disc goes in on a tray.</summary>
internal sealed class PlayStation2 : Kit
{
    public override string Id => "ps2";
    public override Vector3 Box => new(0.130f, 0.184f, 0.0145f);
    public override BoxKind Kind => BoxKind.Case;
    public override Matter Shell => Matter.CaseBlack;
    public override uint Band => 0x16203F;
    public override Vector3 MediaSize => new(0.120f, 0.120f, 0.0014f);
    public override bool Blown => false;
    public override bool HasLid => true;

    private const float W = 0.301f, D = 0.182f, Roof = 0.0780f, TrayX = 0.0480f, TrayY = 0.0590f, TrayZ = 0.0140f;
    /// <summary>It lies down on the tray with its picture up, and goes in with it.</summary>
    public override Vector3 Slides => new(0, 0, 0.1380f);
    public override Pose Above => new(TrayX, 0.1700f, TrayZ + 0.1900f, -62);
    public override Pose? Between => Slot with { At = Slot.At + Slides };
    public override Pose Slot => new(TrayX, TrayY + 0.0030f, TrayZ, -90);
    public override (Vector3 At, Vector3 To) Close => (new(0.14f, 0.96f, 0.66f), new(0.015f, 0.585f, 0.02f));
    public override Vector3 Button => new(0.1370f, 0.0655f, D / 2);
    public override (Vector3 At, Vector3 To) Again => (At.At + Button + new Vector3(0.02f, 0.085f, 0.235f), At.At + Button + new Vector3(-0.035f, 0.004f, 0));

    public override Mesh Media(Ink ink) => new Mesh().Disc(0.0600f, 0.0075f, 0.0012f);
    protected override void Tray(Mesh body) => PlayStation.Holder(body, 0.0600f, Box.Z, Matter.CaseBlack);

    public override IEnumerable<Part> Console(Ink ink)
    {
        var m = new Mesh();
        void Fill(float x0, float x1, float y0, float y1, float z0, float z1, Matter c, float r = 0.0012f) => m.Block(new((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new(x1 - x0, y1 - y0, z1 - z0), r, c, 2);
        const float f = D / 2, left = -W / 2, right = W / 2, bayL = TrayX - 0.0745f, bayR = TrayX + 0.0745f;
        // A narrow lower half and a wide upper one, with a gap between them.
        Fill(left + 0.012f, right - 0.012f, 0.0040f, 0.0350f, -f, f - 0.0060f, Matter.GenBlack);
        Fill(left + 0.014f, right - 0.014f, 0.0340f, 0.0385f, -f + 0.004f, f - 0.0100f, Matter.Hole, 0);
        // The upper half around the opening for the tray.
        Fill(left, right, 0.0705f, Roof, -f, f, Matter.GenBlack, 0.0014f);
        Fill(left, right, 0.0375f, 0.0500f, -f, f, Matter.GenBlack, 0.0014f);
        Fill(left, bayL, 0.0490f, 0.0715f, -f, f, Matter.GenBlack, 0.0006f);
        Fill(bayR, right, 0.0490f, 0.0715f, -f, f, Matter.GenBlack, 0.0006f);
        Fill(bayL - 0.001f, bayR + 0.001f, 0.0490f, 0.0715f, -f, -0.0650f, Matter.Hole, 0);
        // Ribs that run around it, and over the top at the left.
        for (var i = 0; i < 4; i++) Fill(left + 0.003f, bayL - 0.004f, 0.0425f + i * 0.0090f, 0.0440f + i * 0.0090f, f - 0.0010f, f + 0.0003f, Matter.Hole, 0);
        foreach (var x in new[] { left, right }) for (var i = 0; i < 4; i++) Fill(x - 0.0003f, x + 0.0003f, 0.0425f + i * 0.0090f, 0.0440f + i * 0.0090f, -f + 0.006f, f - 0.006f, Matter.Hole, 0);
        for (var i = 0; i < 5; i++) Fill(left + 0.0120f + i * 0.0100f, left + 0.0135f + i * 0.0100f, Roof - 0.0004f, Roof + 0.0003f, -f + 0.004f, f - 0.004f, Matter.Hole, 0);
        ink.Write(m, "PS2", 0x3B62C4, new(0.0480f, Roof + 0.0001f, 0.0180f), X, -Z, 0.0300f, true, "Arial", true);
        // Below: two sockets for controllers, each under the slot of a memory card, and two smaller ones.
        foreach (var s in new[] { 0, 1 })
        {
            var x = -0.1080f + s * 0.0620f;
            m.Block(new(x, 0.0275f, f - 0.0060f), new(0.0540f, 0.0090f, 0.0016f), 0.0006f, Matter.GenGloss, 1);
            m.Block(new(x, 0.0275f, f - 0.0055f), new(0.0440f, 0.0052f, 0.0016f), 0, Matter.Hole);
            m.Put(new Mesh().Plate(Mesh.Round(0.0500f, 0.0125f, 0.0040f), 0.0030f, 0.0008f, Matter.GenGloss), x, 0.0140f, f - 0.0060f);
            m.Block(new(x, 0.0140f, f - 0.0046f), new(0.0400f, 0.0060f, 0.0014f), 0, Matter.Hole);
            for (var i = 0; i < 9; i++) m.Block(new(x + (i - 4) * 0.0040f + (i / 3 - 1) * 0.0012f, 0.0140f, f - 0.0042f), new(0.0010f, 0.0020f, 0.0010f), 0, Matter.Metal);
            ink.Write(m, s == 0 ? "1" : "2", 0x9A9AA2, new(x + 0.0290f, 0.0140f, f - 0.0058f), X, Y, 0.0048f);
            m.Block(new(0.0420f + s * 0.0200f, 0.0190f, f - 0.0056f), new(0.0130f, 0.0060f, 0.0010f), 0, Matter.Metal);
            m.Block(new(0.0420f + s * 0.0200f, 0.0190f, f - 0.0053f), new(0.0115f, 0.0045f, 0.0010f), 0, Matter.Hole);
        }
        ink.Write(m, "RESET", 0x9A9AA2, new(0.1370f, 0.0722f, f + 0.0001f), X, Y, 0.0032f);
        ink.Write(m, "OPEN", 0x9A9AA2, new(0.1370f, 0.0475f, f + 0.0001f), X, Y, 0.0032f);
        yield return new(m);
        Mesh Key() => new Mesh().Block(Vector3.Zero, new(0.0135f, 0.0070f, 0.0050f), 0.0016f, Matter.ButtonGrey, 2);
        yield return new(Key(), a => Move(0.1370f, 0.0655f, f + 0.0010f - 0.0024f * a.Reset));
        yield return new(Key(), a => Move(0.1370f, 0.0540f, f + 0.0010f - 0.0024f * Ease.Clamp(4 * a.Lid * (1 - a.Lid))));
        yield return new(Furniture.Light(0.0015f, Matter.LedGreen), _ => Move(0.1265f, 0.0655f, f + 0.0002f)) { Led = true };
        // The tray, with a round hollow for the disc. Its front closes the opening.
        var tray = new Mesh();
        tray.Put(new Mesh().Skin([(TrayLine(0), -0.0030f), (TrayLine(0), 0.0030f), (Round(0.0625f), 0.0030f), (Round(0.0618f), 0.0012f)], Matter.PsxDark, true, true), Mesh.Lying * Move(0, 0, TrayZ));
        tray.Put(new Mesh().Turned(Matter.ButtonGrey, true, false, 30, (0.0170f, 0), (0.0170f, 0.0010f), (0.0070f, 0.0012f), (0.0070f, 0.0036f), (0.0055f, 0.0044f)), Mesh.Lying * Move(0, 0.0012f, TrayZ));
        tray.Block(new(0, 0.0013f, f + 0.0006f), new(bayR - bayL + 0.0008f, 0.0222f, 0.0030f), 0.0012f, Matter.GenBlack, 2);
        for (var i = 0; i < 2; i++) tray.Block(new(0, -0.0035f + i * 0.0090f, f + 0.0021f), new(bayR - bayL - 0.006f, 0.0014f, 0.0004f), 0, Matter.Hole);
        yield return new(tray, a => Move(TrayX, TrayY, 0) * Matrix4x4.CreateTranslation(Slides * a.Lid));
        yield return new(PlayStation.Pad(ink, Matter.GenBlack, Matter.GenGloss, 0x9A9AA2, true), _ => Matrix4x4.CreateRotationY(-0.22f) * Move(0.272f, 0.0150f, 0.085f));
        yield return new(Lead(new(0.281f, 0.014f, 0.048f), new(-0.1080f, 0.0140f, f - 0.003f), 0.010f));
        yield return new(new Mesh().Put(new Mesh().Plate(Mesh.Round(0.0400f, 0.0110f, 0.0030f), 0.0200f, 0.0020f, Matter.Rubber), -0.1080f, 0.0140f, f + 0.0040f));
    }

    private static Vector2[] TrayLine(float inset)
    {
        var all = new List<Vector2>();
        foreach (var (a, b) in Edges(0.0720f - inset, 0.0740f - inset)) for (var k = 0; k < 24; k++) all.Add(Vector2.Lerp(a, b, k / 24f));
        return [.. all];
    }
    private static IEnumerable<(Vector2, Vector2)> Edges(float x, float y) => [(new(x, -y), new(x, y)), (new(x, y), new(-x, y)), (new(-x, y), new(-x, -y)), (new(-x, -y), new(x, -y))];
    private static Vector2[] Round(float r) => [.. TrayLine(0).Select(p => Vector2.Normalize(p) * r)];
}

/// <summary>The small cube with a handle at its back.</summary>
internal sealed class GameCube : Kit
{
    public override string Id => "gc";
    public override Vector3 Box => new(0.130f, 0.184f, 0.0145f);
    public override BoxKind Kind => BoxKind.Case;
    public override Matter Shell => Matter.CaseBlack;
    public override uint Band => 0x3A3378;
    public override Vector3 MediaSize => new(0.080f, 0.080f, 0.0014f);
    public override bool Blown => false;
    public override bool HasLid => true;

    private const float W = 0.150f, D = 0.156f, Roof = 0.1060f, Well = 0.0900f, LidZ = -0.0120f, LidR = 0.0540f, Hinge = LidZ - 0.0560f;
    public override Pose Above => new(0, 0.2100f, 0.055f, -62);
    public override Pose? Between => new(0, 0.1180f, LidZ, -90);
    public override Pose Slot => new(0, 0.0970f, LidZ, -90);
    public override (Vector3 At, Vector3 To) Close => (new(0.10f, 1.02f, 0.56f), new(0.0f, 0.610f, -0.05f));
    public override Vector3 Button => new(-0.0560f, Roof, 0.0600f);

    public override Mesh Media(Ink ink) => new Mesh().Disc(0.0400f, 0.0075f, 0.0012f);
    protected override void Tray(Mesh body) => PlayStation.Holder(body, 0.0400f, Box.Z, Matter.CaseBlack);

    public override IEnumerable<Part> Console(Ink ink)
    {
        var m = new Mesh();
        Vector2[] Around(float inset)
        {
            var corners = Mesh.Round(W - 2 * inset, D - 2 * inset, 0.0110f, 8);
            var all = new List<Vector2>();
            for (var i = 0; i < corners.Length; i++)
            {
                var (a, b) = (corners[i], corners[(i + 1) % corners.Length]);
                var n = Math.Max(1, (int)(Vector2.Distance(a, b) / 0.006f));
                for (var k = 0; k < n; k++) all.Add(Vector2.Lerp(a, b, (float)k / n));
            }
            return [.. all];
        }
        var middle = new Vector2(0, -LidZ);
        Vector2[] Hole(float r) => [.. Around(0).Select(p => middle + Vector2.Normalize(p - middle) * r)];
        var rings = new List<(Vector2[], float)> { (Around(0.0050f), 0.0040f), (Around(0.0010f), 0.0060f), (Around(0), 0.0090f) };
        for (var i = 0; i <= 5; i++) { var a = MathF.PI / 2 * i / 5; rings.Add((Around(0.0055f * (1 - MathF.Cos(a))), Roof - 0.0055f + 0.0055f * MathF.Sin(a))); }
        var top = rings.Count;
        rings.AddRange([(Hole(0.0500f), Roof), (Hole(0.0485f), Roof - 0.0010f), (Hole(0.0470f), Well)]);
        m.Put(new Mesh().Skin(rings, Matter.GbaShell, true, true, r => r >= top ? Matter.PsxDark : Matter.GbaShell), Mesh.Lying);
        // In the well: the spindle, and the eye on its rails.
        m.Put(new Mesh().Turned(Matter.ButtonGrey, true, false, 30, (0.0130f, 0), (0.0130f, 0.0040f), (0.0070f, 0.0044f), (0.0070f, 0.0085f), (0.0050f, 0.0100f)), Lay(0, Well, LidZ));
        m.Block(new(0.0150f, Well + 0.0004f, LidZ + 0.0250f), new(0.0220f, 0.0012f, 0.0270f), 0.0004f, Matter.Hole, 1);
        m.Put(new Mesh().Turned(Matter.GbaGlass, true, false, 20, (0.0034f, 0), (0.0034f, 0.0010f), (0.0020f, 0.0018f)), Lay(0.0150f, Well + 0.0014f, LidZ + 0.0230f));
        // The front: a dark plate with four sockets, and the doors of two memory cards.
        const float f = D / 2;
        m.Put(new Mesh().Plate(Mesh.Round(0.1300f, 0.0560f, 0.0060f), 0.0030f, 0.0010f, Matter.GbcCart), 0, 0.0440f, f);
        for (var s = 0; s < 4; s++)
        {
            var x = -0.0480f + s * 0.0320f;
            m.Put(new Mesh().Turned(Matter.PsxDark, true, false, 36, (0.0122f, 0), (0.0122f, 0.0016f), (0.0112f, 0.0024f), (0.0100f, 0.0020f)), x, 0.0550f, f + 0.0010f);
            m.Put(new Mesh().Turned(Matter.Hole, true, false, 30, (0.0092f, 0), (0.0092f, 0.0024f)), x, 0.0550f, f + 0.0010f);
            for (var i = 0; i < 6; i++) m.Block(new(x + (i % 3 - 1) * 0.0040f, 0.0573f - i / 3 * 0.0046f, f + 0.0032f), new(0.0014f, 0.0014f, 0.0010f), 0, Matter.Metal);
            for (var i = 0; i <= s; i++) m.Put(new Mesh().Turned(Matter.White, true, false, 10, (0.0007f, 0), (0.0007f, 0.0002f)), x + (i - s / 2f) * 0.0026f, 0.0394f, f + 0.0015f);
        }
        foreach (var s in new[] { -1, 1 })
        {
            m.Put(new Mesh().Plate(Mesh.Round(0.0480f, 0.0130f, 0.0024f), 0.0016f, 0.0006f, Matter.PsxDark), s * 0.0320f, 0.0275f, f + 0.0016f);
            m.Block(new(s * 0.0320f, 0.0220f, f + 0.0026f), new(0.0140f, 0.0016f, 0.0010f), 0.0004f, Matter.GbcCart, 1);
            // Vents in its sides.
            for (var i = 0; i < 7; i++) m.Block(new(s * (W / 2 + 0.0001f), 0.0300f + i * 0.0070f, -0.0100f), new(0.0008f, 0.0034f, 0.0600f), 0.0002f, Matter.Hole, 1);
        }
        // The handle.
        foreach (var s in new[] { -1, 1 }) m.Block(new(s * 0.0530f, 0.0780f, -f - 0.0130f), new(0.0130f, 0.0220f, 0.0340f), 0.0040f, Matter.GbcCart, 3);
        m.Block(new(0, 0.0780f, -f - 0.0250f), new(0.1190f, 0.0200f, 0.0110f), 0.0045f, Matter.GbcCart, 3);
        // Words and hollows at the buttons.
        foreach (var (x, z, t) in new[] { (-0.0560f, 0.0600f, "RESET"), (0.0560f, 0.0600f, "POWER"), (0.0600f, -0.0620f, "OPEN") })
        {
            m.Put(new Mesh().Turned(Matter.GbcCart, true, false, 32, (0.0098f, 0), (0.0098f, 0.0003f)), Lay(x, Roof, z));
            if (z > 0) ink.Write(m, t, 0xC9CBE4, new(x - MathF.Sign(x) * 0.0205f, Roof + 0.0001f, z + 0.0035f), X, -Z, 0.0042f);
        }
        yield return new(m);
        yield return new(Knob(0.0085f, 0.0042f, Matter.ButtonGrey, 0.0006f), a => Lay(-0.0560f, Roof - 0.0022f * a.Reset, 0.0600f));
        yield return new(Knob(0.0085f, 0.0042f, Matter.ButtonGrey, 0.0006f), a => Lay(0.0560f, Roof - 0.0018f * a.On, 0.0600f));
        yield return new(Knob(0.0085f, 0.0042f, Matter.ButtonGrey, 0.0006f), a => Lay(0.0600f, Roof - 0.0020f * a.Lid, -0.0620f));
        yield return new(Furniture.Light(0.0019f), _ => Lay(0, Roof + 0.0001f, 0.0640f)) { Led = true };
        // The lid is round in front and straight at its hinge.
        var line = new List<Vector2>();
        for (var i = 0; i <= 48; i++) { var a = -MathF.PI + MathF.PI * i / 48; line.Add(new(LidR * MathF.Cos(a), Hinge - LidZ + LidR * MathF.Sin(a))); }
        line.AddRange([new(LidR, -0.0040f), new(LidR - 0.0050f, 0), new(-LidR + 0.0050f, 0), new(-LidR, -0.0040f)]);
        var lid = new Mesh().Put(new Mesh().Plate([.. line], 0.0072f, 0.0026f, Matter.GbaShell, 4), Mesh.Lying);
        var far = LidZ - Hinge;
        lid.Put(new Mesh().Turned(Matter.GbcCart, true, false, 64, (0.0385f, 0), (0.0382f, 0.0010f), (0.0370f, 0.0014f)), Lay(0, 0.0034f, far));
        lid.Put(new Mesh().Turned(Matter.PsxGrey, true, false, 64, (0.0340f, 0), (0.0338f, 0.0008f), (0.0325f, 0.0012f)), Lay(0, 0.0046f, far));
        ink.Write(lid, "GAMECUBE", 0x3A3A44, new(0, 0.0060f, far), X, -Z, 0.0100f, true, "Arial", true);
        lid.Put(new Mesh().Turned(Matter.PsxDark, true, false, 30, (0.0130f, 0), (0.0130f, 0.0014f), (0.0110f, 0.0018f)), Matrix4x4.CreateRotationX(MathF.PI / 2) * Move(0, -0.0036f, far));
        yield return new(lid, a => Matrix4x4.CreateRotationX(-1.25f * a.Lid) * Move(0, Roof + 0.0038f, Hinge));
        yield return new(Pad(ink), _ => Matrix4x4.CreateRotationY(-0.24f) * Move(0.205f, 0.0160f, 0.090f));
        yield return new(Lead(new(0.216f, 0.015f, 0.050f), new(-0.0480f, 0.0550f, f + 0.004f), 0.006f));
        yield return new(new Mesh().Turned(Matter.GbcCart, true, false, 28, (0.0088f, 0), (0.0088f, 0.0150f), (0.0072f, 0.0190f), (0.0040f, 0.0210f)), _ => Move(-0.0480f, 0.0550f, f + 0.0020f));
    }

    /// <summary>Its controller: the large green button is in the middle of the others, and each of the four is another shape.</summary>
    private static Mesh Pad(Ink ink)
    {
        Vector2[] half = [new(0.0130f, -0.0220f), new(0.0330f, -0.0290f), new(0.0440f, -0.0560f), new(0.0590f, -0.0590f), new(0.0680f, -0.0450f), new(0.0720f, 0.0100f), new(0.0600f, 0.0320f), new(0.0300f, 0.0320f), new(0.0120f, 0.0250f)];
        Vector2[] line = [.. half, .. half.Reverse().Select(p => new Vector2(-p.X, p.Y))];
        var m = new Mesh().Plate(Soften(line, 0.014f, 5), 0.0270f, 0.0095f, Matter.GbaShell, 6);
        const float top = 0.0134f;
        void Stick(float x, float y, float r, Matter c)
        {
            m.Put(new Mesh().Turned(Matter.GbcCart, true, false, 8, (r * 1.55f, 0), (r * 1.55f, 0.0014f), (r * 1.4f, 0.0018f)), x, y, top - 0.0002f);
            m.Put(new Mesh().Turned(c, true, false, 28, (r * 0.45f, 0), (r * 0.45f, 0.0080f), (r * 0.95f, 0.0090f), (r, 0.0106f), (r * 0.85f, 0.0114f), (r * 0.6f, 0.0108f)), x, y, top);
        }
        Stick(-0.0460f, 0.0100f, 0.0088f, Matter.PsxGrey);
        Stick(0.0230f, -0.0170f, 0.0070f, Matter.PadYellow);
        m.Put(new Mesh().Plate(CrossLine(0.0170f, 0.0060f, 0.0010f), 0.0050f, 0.0012f, Matter.PsxGrey), -0.0230f, -0.0170f, top + 0.0010f);
        m.Put(Knob(0.0086f, 0.0052f, Matter.PadGreen, 0.0004f), 0.0460f, 0.0070f, top - 0.0004f);
        m.Put(Knob(0.0052f, 0.0044f, Matter.NesRed, 0.0004f), 0.0315f, -0.0010f, top - 0.0002f);
        m.Put(new Mesh().Plate(Mesh.Round(0.0068f, 0.0150f, 0.0034f), 0.0050f, 0.0014f, Matter.PsxGrey), Matrix4x4.CreateRotationZ(-0.12f) * Move(0.0600f, 0.0090f, top + 0.0008f));
        m.Put(new Mesh().Plate(Mesh.Round(0.0150f, 0.0068f, 0.0034f), 0.0050f, 0.0014f, Matter.PsxGrey), Matrix4x4.CreateRotationZ(0.22f) * Move(0.0420f, 0.0215f, top + 0.0008f));
        m.Put(Knob(0.0034f, 0.0024f, Matter.PsxGrey), 0, 0.0060f, top);
        ink.Write(m, "A", 0xE8F4EC, new(0.0460f, 0.0070f, top + 0.0049f), X, Y, 0.0070f);
        ink.Write(m, "B", 0xF4E4E4, new(0.0315f, -0.0010f, top + 0.0043f), X, Y, 0.0050f);
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Block(Vector3.Zero, new(0.030f, 0.0080f, 0.0120f), 0.0034f, Matter.PsxGrey, 3), Matrix4x4.CreateRotationZ(-s * 0.08f) * Move(s * 0.0470f, 0.0310f, -0.0020f));
        return new Mesh().Put(m, Mesh.Lying);
    }
}
