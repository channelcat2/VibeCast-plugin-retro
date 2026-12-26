using System.Numerics;

namespace VibeCast.Retro.Room.Kits;

/// <summary>The tall black console whose disc goes in on a tray.</summary>
internal sealed class PlayStation2 : Kit
{
    public override string Id => "ps2";
    public override Vector3 Box => new(0.130f, 0.184f, 0.0145f);
    public override BoxStyle Style => BoxStyle.Keep;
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
    public override Vector3 Button => new(0.1370f, 0.0630f, D / 2);
    public override (Vector3 At, Vector3 To) Again => (At.At + Button + new Vector3(0.02f, 0.085f, 0.235f), At.At + Button + new Vector3(-0.035f, 0.004f, 0));

    public override Mesh Media(Ink ink, string form, bool near) => new Mesh().Disc(0.0600f, 0.0075f, 0.0012f);
    internal override void Tray(Mesh body, float floor) => PlayStation.Holder(body, 0.0600f, floor, Hub, Lining);

    public override IEnumerable<Part> Console(Ink ink)
    {
        var m = new Mesh();
        void Fill(float x0, float x1, float y0, float y1, float z0, float z1, Matter c, float r = 0.0012f, int steps = 2) => m.Block(new((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new(x1 - x0, y1 - y0, z1 - z0), r, c, steps);
        const float f = D / 2, left = -W / 2, right = W / 2, bayL = TrayX - 0.0745f, bayR = TrayX + 0.0745f, face = f - 0.0070f;
        // The lower half stands back under the upper one.
        foreach (var (x, z) in new[] { (-1, -1), (-1, 1), (1, -1), (1, 1) }) m.Block(new(x * 0.1200f, 0.0020f, z * 0.0680f), new(0.0200f, 0.0040f, 0.0120f), 0.0010f, Matter.Rubber, 1);
        Fill(left + 0.0110f, right - 0.0110f, 0.0030f, 0.0360f, -f + 0.0020f, face, Matter.MattBlack, 0.0014f);
        // The upper half is four plates with gaps between them, all around it. The two in the middle leave room for the tray.
        Fill(left + 0.0045f, bayL - 0.0002f, 0.0350f, 0.0740f, -f + 0.0040f, f - 0.0045f, Matter.NesBlack, 0);
        Fill(bayR + 0.0002f, right - 0.0045f, 0.0350f, 0.0740f, -f + 0.0040f, f - 0.0045f, Matter.NesBlack, 0);
        Fill(bayL - 0.0010f, bayR + 0.0010f, 0.0350f, 0.0740f, -f + 0.0040f, -0.0650f, Matter.Hole, 0);
        Fill(left, right, 0.0385f, 0.0465f, -f, f, Matter.MattBlack, 0.0010f);
        foreach (var y in new[] { 0.0490f, 0.0590f })
        {
            Fill(left, bayL, y, y + 0.0080f, -f, f, Matter.MattBlack, 0.0008f);
            Fill(bayR, right, y, y + 0.0080f, -f, f, Matter.MattBlack, 0.0008f);
        }
        Fill(left, right, 0.0692f, Roof, -f, f, Matter.MattBlack, 0.0012f);
        // Five fine grooves run over the roof at its left.
        for (var i = 0; i < 5; i++) Fill(left + 0.0100f + i * 0.0068f, left + 0.0114f + i * 0.0068f, Roof - 0.0004f, Roof + 0.0002f, -f + 0.003f, f - 0.003f, Matter.Hole, 0);
        ink.Write(m, "PS2", 0x4F86E8, new(0.0350f, Roof, -0.0020f), X, -Z, 0.0400f, true, "Bahnschrift");
        // Below: two sockets for controllers, each under the slot of a memory card, in blue, and two smaller ones.
        foreach (var s in new[] { 0, 1 })
        {
            var x = -0.1080f + s * 0.0620f;
            Fill(x - 0.0285f, x + 0.0285f, 0.0060f, 0.0345f, face - 0.0010f, face + 0.0006f, Matter.GenGloss, 0.0005f, 1);
            Fill(x - 0.0270f, x + 0.0270f, 0.0212f, 0.0228f, face, face + 0.0010f, Matter.GridBlue, 0.0003f, 1);
            Fill(x - 0.0235f, x + 0.0235f, 0.0248f, 0.0318f, face, face + 0.0010f, Matter.Hole, 0);
            Fill(x - 0.0235f, x + 0.0235f, 0.0262f, 0.0270f, face, face + 0.0014f, Matter.MattBlack, 0);
            Sockets(m, x, 0.0140f, face + 0.0006f, Matter.MattBlack);
            ink.Write(m, s == 0 ? "1" : "2", 0x9A9AA2, new(x - 0.0255f, 0.0283f, face + 0.0008f), X, Y, 0.0050f);
            var u = -0.0030f + s * 0.0175f;
            Fill(u - 0.0072f, u + 0.0072f, 0.0150f, 0.0220f, face - 0.0010f, face + 0.0006f, Matter.Metal, 0);
            Fill(u - 0.0063f, u + 0.0063f, 0.0159f, 0.0211f, face, face + 0.0009f, Matter.Hole, 0);
            Fill(u - 0.0052f, u + 0.0052f, 0.0186f, 0.0202f, face, face + 0.0012f, Matter.White, 0);
        }
        // The grille beside them, two rows of narrow slits.
        for (var i = 0; i < 26; i++) foreach (var y in new[] { 0.0070f, 0.0205f }) Fill(0.0305f + i * 0.0040f, 0.0327f + i * 0.0040f, y, y + 0.0115f, face - 0.0010f, face + 0.0002f, Matter.Hole, 0);
        ink.Write(m, "RESET", 0x9A9AA2, new(0.1370f, 0.0737f, f), X, Y, 0.0030f);
        ink.Write(m, "OPEN", 0x9A9AA2, new(0.1370f, 0.0425f, f), X, Y, 0.0030f);
        yield return new(m);
        Mesh Key() => new Mesh().Block(Vector3.Zero, new(0.0125f, 0.0062f, 0.0050f), 0.0015f, Matter.ButtonGrey, 2);
        yield return new(Key(), a => Move(0.1370f, 0.0630f, f + 0.0010f - 0.0024f * a.Reset));
        yield return new(Key(), a => Move(0.1370f, 0.0530f, f + 0.0010f - 0.0024f * Ease.Clamp(4 * a.Lid * (1 - a.Lid))));
        yield return new(Furniture.Light(0.0013f, Matter.LedGreen), _ => Move(0.1270f, 0.0630f, f)) { Led = true };
        // The tray, with a round hollow for the disc. Its front carries on the plates beside it.
        var tray = Tray(TrayZ, f - 0.0050f, bayR - bayL + 0.0004f, 0.0190f, Matter.NesBlack);
        foreach (var y in new[] { -0.0060f, 0.0040f }) tray.Block(new(0, y, f - 0.0030f), new(bayR - bayL - 0.0010f, 0.0080f, 0.0060f), 0.0008f, Matter.MattBlack, 2);
        yield return new(tray, a => Move(TrayX, TrayY, 0) * Matrix4x4.CreateTranslation(Slides * a.Lid));
        foreach (var part in Wired(Grips.Shock(ink, Matter.PadBlack, Matter.GenGloss, Matter.Rubber, 0x9A9AA2, false), -0.22f, new(0.272f, 0, 0.085f), W / 2, new(-0.1080f, 0.0140f, f - 0.003f))) yield return part;
        yield return new(new Mesh().Put(new Mesh().Plate(Mesh.Round(0.0420f, 0.0110f, 0.0030f), 0.0200f, 0.0026f, Matter.Rubber), -0.1080f, 0.0140f, f + 0.0030f));
    }

    /// <summary>A tray whose front is at <paramref name="face"/>, with the hollow for the disc around <paramref name="at"/>.</summary>
    /// <param name="x">Half as wide as its plate, and <paramref name="y"/> half as deep.</param>
    /// <param name="hollow">Half as wide as the hollow.</param>
    internal static Mesh Tray(float at, float face, float wide, float high, Matter front, float x = 0.0720f, float y = 0.0740f, float hollow = 0.0625f)
    {
        var tray = new Mesh();
        tray.Put(new Mesh().Skin([(TrayLine(x, y), -0.0030f), (TrayLine(x, y), 0.0030f), (Round(hollow, x, y), 0.0030f), (Round(hollow - 0.0007f, x, y), 0.0012f)], Matter.PsxDark, true, true), Mesh.Lying * Move(0, 0, at));
        tray.Put(new Mesh().Turned(Matter.ButtonGrey, true, false, 30, (0.0170f, 0), (0.0170f, 0.0010f), (0.0070f, 0.0012f), (0.0070f, 0.0036f), (0.0055f, 0.0044f)), Mesh.Lying * Move(0, 0.0012f, at));
        tray.Block(new(0, 0.0013f, face + 0.0006f), new(wide, high, 0.0030f), 0.0012f, front, 2);
        return tray;
    }
    private static Vector2[] TrayLine(float x, float y)
    {
        var all = new List<Vector2>();
        foreach (var (a, b) in Edges(x, y)) for (var k = 0; k < 24; k++) all.Add(Vector2.Lerp(a, b, k / 24f));
        return [.. all];
    }
    private static IEnumerable<(Vector2, Vector2)> Edges(float x, float y) => [(new(x, -y), new(x, y)), (new(x, y), new(-x, y)), (new(-x, y), new(-x, -y)), (new(-x, -y), new(x, -y))];
    private static Vector2[] Round(float r, float x, float y) => [.. TrayLine(x, y).Select(p => Vector2.Normalize(p) * r)];
}

/// <summary>The small cube with a handle at its back.</summary>
internal sealed class GameCube : Kit
{
    public override string Id => "gc";
    public override Vector3 Box => new(0.130f, 0.184f, 0.0145f);
    public override BoxStyle Style => BoxStyle.Keep;
    public override Matter Shell => Matter.CaseBlack;
    public override uint Band => 0x3A3378;
    public override Vector3 MediaSize => new(0.080f, 0.080f, 0.0014f);
    public override bool Blown => false;
    public override bool Turns => true;
    public override bool HasLid => true;

    private const float W = 0.150f, D = 0.156f, Roof = 0.1060f, Well = 0.0900f, LidZ = -0.0120f, LidR = 0.0540f, Hinge = LidZ - 0.0560f;
    public override Pose Above => new(0, 0.2100f, 0.055f, -62);
    public override Pose? Between => new(0, 0.1180f, LidZ, -90);
    public override Pose Slot => new(0, 0.0970f, LidZ, -90);
    public override (Vector3 At, Vector3 To) Close => (new(0.10f, 1.02f, 0.56f), new(0.0f, 0.610f, -0.05f));
    public override Vector3 Button => new(-0.0590f, Roof, 0.0620f);

    public override Mesh Media(Ink ink, string form, bool near) => new Mesh().Disc(0.0400f, 0.0075f, 0.0012f);
    internal override void Tray(Mesh body, float floor) => PlayStation.Holder(body, 0.0400f, floor, Hub, Lining);

    public override IEnumerable<Part> Console(Ink ink)
    {
        var m = new Mesh();
        const float f = D / 2;
        Vector2[] Around(float inset) => Dense(Mesh.Round(W - 2 * inset, D - 2 * inset, 0.0110f, 8));
        var middle = new Vector2(0, -LidZ);
        Vector2[] Hole(float r) => [.. Around(0).Select(p => middle + Vector2.Normalize(p - middle) * r)];
        // A foot, a seam, the walls, and a roof with a round hole for the disc.
        var rings = new List<(Vector2[], float)> { (Around(0.0050f), 0.0030f), (Around(0.0012f), 0.0048f), (Around(0.0004f), 0.0070f), (Around(0.0004f), 0.0215f), (Around(0.0014f), 0.0219f), (Around(0.0014f), 0.0229f), (Around(0), 0.0233f) };
        for (var i = 0; i <= 5; i++) { var a = MathF.PI / 2 * i / 5; rings.Add((Around(0.0045f * (1 - MathF.Cos(a))), Roof - 0.0045f + 0.0045f * MathF.Sin(a))); }
        var top = rings.Count;
        rings.AddRange([(Hole(0.0500f), Roof), (Hole(0.0485f), Roof - 0.0010f), (Hole(0.0470f), Well)]);
        m.Put(new Mesh().Skin(rings, Matter.GbaShell, true, true, r => r >= top ? Matter.PsxDark : r == 4 ? Matter.Hole : Matter.GbaShell), Mesh.Lying);
        // In the well: the spindle, and the eye on its rails.
        m.Put(new Mesh().Turned(Matter.ButtonGrey, true, false, 30, (0.0130f, 0), (0.0130f, 0.0040f), (0.0070f, 0.0044f), (0.0070f, 0.0085f), (0.0050f, 0.0100f)), Lay(0, Well, LidZ));
        m.Block(new(0.0150f, Well + 0.0004f, LidZ + 0.0250f), new(0.0220f, 0.0012f, 0.0270f), 0.0004f, Matter.Hole, 1);
        m.Put(new Mesh().Turned(Matter.GbaGlass, true, false, 20, (0.0034f, 0), (0.0034f, 0.0010f), (0.0020f, 0.0018f)), Lay(0.0150f, Well + 0.0014f, LidZ + 0.0230f));
        // The front: a silver plate with four sockets, and the doors of two memory cards.
        m.Put(new Mesh().Plate(Mesh.Round(0.1240f, 0.0600f, 0.0050f), 0.0050f, 0.0016f, Matter.SteelGrey), 0, 0.0560f, f);
        for (var s = 0; s < 4; s++)
        {
            var x = -0.0450f + s * 0.0300f;
            m.Put(new Mesh().Turned(Matter.SteelGrey, false, false, 48, (0.0118f, 0), (0.0116f, 0.0006f), (0.0106f, 0.0008f), (0.0098f, 0.0001f)), x, 0.0660f, f + 0.0025f);
            m.Put(new Mesh().Turned(Matter.Hole, true, false, 40, (0.0098f, 0), (0.0098f, 0.0002f)), x, 0.0660f, f + 0.0025f);
            m.Put(new Mesh().Plate(Mesh.Round(0.0100f, 0.0075f, 0.0020f), 0.0010f, 0.0003f, Matter.ButtonGrey), x, 0.0650f, f + 0.0026f);
            for (var i = 0; i < 6; i++) m.Block(new(x + (i % 3 - 1) * 0.0030f, 0.0667f - i / 3 * 0.0034f, f + 0.0033f), new(0.0014f, 0.0014f, 0.0008f), 0, Matter.Metal);
            for (var i = 0; i <= s; i++) m.Put(new Mesh().Turned(Matter.ButtonGrey, true, false, 10, (0.0008f, 0), (0.0008f, 0.0002f)), x + (i - s / 2f) * 0.0028f, 0.0812f, f + 0.0025f);
        }
        foreach (var s in new[] { -1, 1 })
        {
            m.Put(new Mesh().Plate(Mesh.Round(0.0500f, 0.0150f, 0.0022f), 0.0010f, 0.0003f, Matter.Hole), s * 0.0300f, 0.0385f, f + 0.0021f);
            m.Put(new Mesh().Plate(Mesh.Round(0.0490f, 0.0140f, 0.0018f), 0.0014f, 0.0006f, Matter.SteelGrey), s * 0.0300f, 0.0385f, f + 0.0022f);
            m.Block(new(s * 0.0300f, 0.0335f, f + 0.0031f), new(0.0130f, 0.0014f, 0.0006f), 0.0002f, Matter.Mint, 1);
            // A grid of square holes in each side.
            for (var row = 0; row < 7; row++) for (var i = 0; i < 9; i++) m.Block(new(s * (W / 2 + 0.0001f), 0.0360f + row * 0.0078f, -0.0420f + i * 0.0078f), new(0.0006f, 0.0056f, 0.0056f), 0, Matter.Hole);
        }
        // The handle is a bow behind it.
        var bow = new Mesh().Cord(Mesh.Curve(8, [new(-0.0600f, 0, 0.0040f), new(-0.0600f, 0, -0.0060f), new(-0.0560f, 0, -0.0200f), new(-0.0380f, 0, -0.0310f), new(0, 0, -0.0350f), new(0.0380f, 0, -0.0310f), new(0.0560f, 0, -0.0200f), new(0.0600f, 0, -0.0060f), new(0.0600f, 0, 0.0040f)]), 0.0060f, Matter.GbcCart, 20);
        bow.Bend(p => p with { Y = p.Y * 1.55f });
        m.Put(bow, 0, 0.0820f, -f);
        // Hollows at the buttons, and what the front two are for.
        foreach (var (x, z, r) in new[] { (-0.0590f, 0.0620f, 0.0092f), (0.0590f, 0.0620f, 0.0092f), (-0.0590f, -0.0600f, 0.0112f) }) m.Put(new Mesh().Turned(Matter.Hole, true, false, 36, (r, 0), (r, 0.0002f)), Lay(x, Roof, z));
        yield return new(m);
        yield return new(Knob(0.0086f, 0.0026f, Matter.GbaShell, 0.0004f), a => Lay(-0.0590f, Roof - 0.0018f * a.Reset, 0.0620f));
        yield return new(Knob(0.0086f, 0.0026f, Matter.GbaShell, 0.0004f), a => Lay(0.0590f, Roof - 0.0016f * a.On, 0.0620f));
        yield return new(Knob(0.0106f, 0.0036f, Matter.ButtonWhite, 0.0005f), a => Lay(-0.0590f, Roof - 0.0020f * a.Lid, -0.0600f));
        yield return new(Furniture.Light(0.0019f), _ => Lay(0, Roof + 0.0001f, 0.0660f)) { Led = true };
        // The lid is round in front and straight at its hinge.
        var line = new List<Vector2>();
        for (var i = 0; i <= 64; i++) { var a = -MathF.PI + MathF.PI * i / 64; line.Add(new(LidR * MathF.Cos(a), Hinge - LidZ + LidR * MathF.Sin(a))); }
        line.AddRange([new(LidR, -0.0040f), new(LidR - 0.0050f, 0), new(-LidR + 0.0050f, 0), new(-LidR, -0.0040f)]);
        var lid = new Mesh().Put(new Mesh().Plate([.. line], 0.0072f, 0.0022f, Matter.GbaShell, 4), Mesh.Lying);
        var far = LidZ - Hinge;
        lid.Put(new Mesh().Turned(Matter.GbaShell, false, false, 64, (0.0410f, 0), (0.0406f, 0.0008f), (0.0392f, 0.0008f), (0.0386f, 0.0002f)), Lay(0, 0.0035f, far));
        lid.Put(new Mesh().Turned(Matter.Smoke, true, false, 72, (0.0384f, 0), (0.0380f, 0.0009f), (0.0370f, 0.0012f)), Lay(0, 0.0034f, far));
        ink.Write(lid, "GAMECUBE", 0xC9CBD6, new(0, 0.0047f, far), X, -Z, 0.0095f, true, "Arial", true);
        lid.Put(new Mesh().Turned(Matter.PsxDark, true, false, 30, (0.0130f, 0), (0.0130f, 0.0014f), (0.0110f, 0.0018f)), Matrix4x4.CreateRotationX(MathF.PI / 2) * Move(0, -0.0036f, far));
        yield return new(lid, a => Matrix4x4.CreateRotationX(-1.25f * a.Lid) * Move(0, Roof + 0.0038f, Hinge));
        foreach (var part in Wired(Grips.Cube(ink), -0.24f, new(0.205f, 0, 0.090f), W / 2, new(-0.0450f, 0.0660f, f + 0.004f))) yield return part;
        yield return new(new Mesh().Turned(Matter.GbaShell, true, false, 28, (0.0092f, 0), (0.0092f, 0.0110f), (0.0080f, 0.0145f), (0.0046f, 0.0160f), (0.0036f, 0.0200f)), _ => Move(-0.0450f, 0.0660f, f + 0.0024f));
    }
}

/// <summary>The small white one that stands on its edge beside the television, and draws its disc into a slot with a blue rim.</summary>
internal sealed class Wii : Kit
{
    public override string Id => "wii";
    public override Vector3 Box => new(0.130f, 0.184f, 0.0145f);
    public override BoxStyle Style => BoxStyle.Keep;
    public override Matter Shell => Matter.CaseWhite;
    public override Matter Under => Matter.CaseWhite;
    public override uint Band => 0xD8DCE0;
    public override Vector3 MediaSize => new(0.120f, 0.120f, 0.0014f);
    public override bool Blown => false;

    private const float W = 0.044f, H = 0.157f, D = 0.200f, Foot = 0.0130f, f = D / 2, SlotX = 0.0100f, SlotY = Foot + H / 2, Row = -0.0105f, ResetY = Foot + 0.1160f;
    /// <summary>It is taller than the others, so it stands where it does not cover the picture.</summary>
    public override Pose At => new(-0.335f, Plan.TableY, -0.045f);
    /// <summary>The disc stands on its edge as well.</summary>
    public override Pose Above => new(SlotX + 0.0300f, 0.1700f, f + 0.1500f, -14, 34);
    public override Pose? Between => new(SlotX, SlotY, f + 0.0560f, 0, 90);
    public override Pose Slot => new(SlotX, SlotY, f - 0.0640f, 0, 90);
    public override (Vector3 At, Vector3 To) Close => (new(-0.08f, 0.88f, 0.68f), new(-0.285f, 0.610f, 0.03f));
    public override Vector3 Button => new(Row, ResetY, f);
    public override (Vector3 At, Vector3 To) Again => (At.At + Button + new Vector3(0.05f, 0.060f, 0.235f), At.At + Button + new Vector3(0.030f, -0.010f, 0));

    public override Mesh Media(Ink ink, string form, bool near) => new Mesh().Disc(0.0600f, 0.0075f, 0.0012f);
    internal override void Tray(Mesh body, float floor) => PlayStation.Holder(body, 0.0600f, floor, Hub, Lining);

    public override IEnumerable<Part> Console(Ink ink)
    {
        var m = new Mesh();
        void Fill(float x0, float x1, float y0, float y1, float z0, float z1, Matter c, float r = 0.0004f, int steps = 1) => m.Block(new((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new(x1 - x0, y1 - y0, z1 - z0), r, c, steps);
        // A grey foot that is wider below, and the case in it.
        var foot = new Mesh();
        foot.Skin([(Mesh.Round(W + 0.0240f, D - 0.0040f, 0.0070f), 0), (Mesh.Round(W + 0.0240f, D - 0.0040f, 0.0070f), 0.0060f), (Mesh.Round(W + 0.0100f, D - 0.0140f, 0.0060f), Foot + 0.0030f)], Matter.SteelGrey, true, true);
        m.Put(foot, Mesh.Lying);
        m.Put(new Mesh().Plate(Mesh.Round(W, H, 0.0030f, 5), D, 0.0016f, Matter.CaseWhite, 3), 0, SlotY, 0);
        // A seam all around behind the front, the flaps over the sockets for the older controllers on top, and holes for the air in its side.
        m.Skin([(Mesh.Round(W + 0.0002f, H + 0.0002f, 0.0030f, 5, 0, SlotY), f - 0.0130f), (Mesh.Round(W + 0.0002f, H + 0.0002f, 0.0030f, 5, 0, SlotY), f - 0.0124f)], Matter.PsxDark);
        foreach (var (z0, z1) in new[] { (-0.0100f, 0.0720f), (-0.0720f, -0.0140f) })
        {
            Fill(-0.0150f, 0.0150f, Foot + H - 0.0004f, Foot + H + 0.0001f, z0, z1, Matter.PsxDark, 0);
            Fill(-0.0146f, 0.0146f, Foot + H - 0.0004f, Foot + H + 0.0004f, z0 + 0.0004f, z1 - 0.0004f, Matter.CaseWhite, 0.0003f);
        }
        for (var row = 0; row < 5; row++) for (var i = 0; i < 12; i++) Fill(W / 2 - 0.0002f, W / 2 + 0.0002f, 0.0300f + row * 0.0060f, 0.0330f + row * 0.0060f, -0.0880f + i * 0.0060f, -0.0850f + i * 0.0060f, Matter.Hole, 0);
        // The slot, and what is at the left of it: power, reset, a flap for a card, and the button that gives the disc back.
        Fill(SlotX - 0.0014f, SlotX + 0.0014f, SlotY - 0.0620f, SlotY + 0.0620f, f - 0.0010f, f + 0.0004f, Matter.Hole, 0);
        void Around(float y) => m.Put(new Mesh().Turned(Matter.Hole, true, false, 32, (0.0052f, 0), (0.0052f, 0.0002f)), Row, y, f);
        Around(Foot + 0.1350f); Around(ResetY); Around(Foot + 0.0330f);
        m.Put(Knob(0.0046f, 0.0014f, Matter.ButtonWhite, 0.0002f), Row, Foot + 0.1350f, f);
        m.Put(Knob(0.0046f, 0.0014f, Matter.ButtonWhite, 0.0002f), Row, Foot + 0.0330f, f);
        foreach (var (words, y) in new[] { ("POWER", Foot + 0.1430f), ("RESET", ResetY + 0.0078f), ("EJECT", Foot + 0.0408f) }) ink.Write(m, words, 0x8E939A, new(Row, y, f + 0.0002f), X, Y, 0.0024f, true, "Arial");
        Fill(Row - 0.0056f, Row + 0.0056f, Foot + 0.0540f, Foot + 0.0960f, f - 0.0010f, f + 0.0001f, Matter.PsxDark, 0);
        Fill(Row - 0.0053f, Row + 0.0053f, Foot + 0.0543f, Foot + 0.0957f, f - 0.0010f, f + 0.0004f, Matter.CaseWhite, 0.0002f);
        ink.Write(m, "Wii", 0x9A9FA6, new(Row, Foot + 0.0150f, f + 0.0002f), X, Y, 0.0080f, true, "Arial");
        yield return new(m);
        yield return new(Knob(0.0046f, 0.0014f, Matter.ButtonWhite, 0.0002f), a => Move(Row, ResetY, f - 0.0011f * a.Reset));
        yield return new(Furniture.Light(0.0010f, Matter.LedGreen), _ => Move(Row, Foot + 0.1275f, f + 0.0002f)) { Led = true };
        // The blue rim of its slot, which is only there while it is on.
        var rim = new Mesh();
        foreach (var s in new[] { -1, 1 })
        {
            rim.Block(new(SlotX + s * 0.0024f, SlotY, f + 0.0002f), new(0.0012f, 0.1270f, 0.0008f), 0.0003f, Matter.GlowBlue, 1);
            rim.Block(new(SlotX, SlotY + s * 0.0630f, f + 0.0002f), new(0.0060f, 0.0012f, 0.0008f), 0.0003f, Matter.GlowBlue, 1);
        }
        yield return new(rim, a => Move(0, 0, a.On > 0.5f ? 0 : -0.0020f));
        // Its remote lies on the table, and the Nunchuk with its cable beside it.
        var (held, other) = (Grips.Wand(ink), Grips.Egg(ink));
        var (wand, egg) = (Rest(held) * Matrix4x4.CreateRotationY(-0.14f) * Move(0.2350f, 0, 0.0760f), Rest(other) * Matrix4x4.CreateRotationY(0.34f) * Move(0.1560f, 0, 0.0580f));
        yield return new(held, _ => wand) { Pad = true };
        yield return new(other, _ => egg) { Pad = true };
        Vector3 On(Matrix4x4 of, float z, float y = 0) => Vector3.Transform(new(0, y, z), of);
        yield return new(new Mesh().Block(new(0, -0.0020f, 0.0780f), new(0.0160f, 0.0080f, 0.0090f), 0.0016f, Matter.SteelGrey, 2), _ => wand) { Plug = true };
        yield return new(new Mesh().Cord(Mesh.Curve(10, [On(egg, 0.0550f, -0.0135f), On(egg, 0.0660f, -0.0148f), On(egg, 0.0780f, -0.0150f), new(0.1560f, 0.0034f, 0.1460f), new(0.1850f, 0.0032f, 0.1560f), new(0.2080f, 0.0034f, 0.1620f), On(wand, 0.0930f, -0.0090f), On(wand, 0.0850f, -0.0040f), On(wand, 0.0815f, -0.0020f)]), 0.0020f, Matter.ButtonWhite, 10)) { Cable = true };
    }
}

/// <summary>The large black one with a cross over its whole roof and a green jewel in the middle.</summary>
internal sealed class Xbox : Kit
{
    public override string Id => "xbox";
    public override Vector3 Box => new(0.130f, 0.184f, 0.0145f);
    public override BoxStyle Style => BoxStyle.Keep;
    public override Matter Shell => Matter.XboxCase;
    public override Matter Under => Matter.XboxCase;
    public override uint Band => 0x2C7A2E;
    public override Vector3 MediaSize => new(0.120f, 0.120f, 0.0014f);
    public override bool Blown => false;
    public override bool HasLid => true;
    // It has none: its power button is pressed twice.
    public override bool HasReset => false;

    private const float W = 0.324f, D = 0.214f, Roof = 0.0880f, TrayX = -0.0855f, TrayY = 0.0655f, TrayZ = 0.0300f, f = D / 2;
    private static readonly float[] Ports = [-0.1230f, -0.0650f, 0.0720f, 0.1200f];
    public override Vector3 Slides => new(0, 0, 0.1380f);
    public override Pose Above => new(TrayX, 0.1800f, TrayZ + 0.1900f, -62);
    public override Pose? Between => Slot with { At = Slot.At + Slides };
    public override Pose Slot => new(TrayX, TrayY + 0.0030f, TrayZ, -90);
    public override (Vector3 At, Vector3 To) Close => (new(0.10f, 0.99f, 0.68f), new(-0.01f, 0.590f, 0.02f));
    public override Vector3 Button => new(0.0120f, 0.0565f, f);

    public override Mesh Media(Ink ink, string form, bool near) => new Mesh().Disc(0.0600f, 0.0075f, 0.0012f);
    internal override void Tray(Mesh body, float floor) => PlayStation.Holder(body, 0.0600f, floor, Hub, Lining);

    public override IEnumerable<Part> Console(Ink ink)
    {
        var m = new Mesh();
        void Fill(float x0, float x1, float y0, float y1, float z0, float z1, Matter c, float r = 0.0012f, int steps = 2) => m.Block(new((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new(x1 - x0, y1 - y0, z1 - z0), r, c, steps);
        const float left = -W / 2, right = W / 2, bayL = TrayX - 0.0735f, bayR = TrayX + 0.0735f, sideways = 0.0120f;
        foreach (var (x, z) in new[] { (-1, -1), (-1, 1), (1, -1), (1, 1) }) m.Block(new(x * 0.1300f, 0.0020f, z * 0.0800f), new(0.0240f, 0.0040f, 0.0160f), 0.0010f, Matter.Rubber, 1);
        Fill(left + 0.0060f, right - 0.0060f, 0.0030f, 0.0450f, -f + 0.0020f, f - 0.0050f, Matter.MattBlack, 0.0030f);
        Fill(left + 0.0080f, right - 0.0080f, 0.0440f, 0.0490f, -f + 0.0050f, f - 0.0080f, Matter.Hole, 0);
        // The upper part around the opening for the tray.
        const float sill = 0.0480f, eave = 0.0800f, wall = right - 0.0060f;
        Fill(-wall, wall, sill, 0.0535f, -f, f, Matter.MattBlack, 0.0014f);
        Fill(-wall, bayL, 0.0525f, eave, -f, f, Matter.MattBlack, 0.0006f);
        Fill(bayR, wall, 0.0525f, eave, -f, f, Matter.MattBlack, 0.0006f);
        Fill(bayL - 0.0010f, bayR + 0.0010f, 0.0525f, eave, -f, -0.0550f, Matter.Hole, 0);
        Fill(-wall, wall, 0.0788f, Roof - 0.0060f, -f, f, Matter.MattBlack, 0.0016f);
        // Between the arms at the left and at the right are ribs that run out and down the sides, at the front and the back a smooth field.
        for (var i = 0; i < 21; i++)
        {
            var z = (i - 10) * 0.0098f;
            foreach (var s in new[] { -1, 1 })
            {
                m.Block(new(s * (0.0500f + right) / 2, Roof - 0.0072f, z), new(right - 0.0500f, 0.0080f, 0.0052f), 0.0014f, Matter.MattBlack, 2);
                m.Block(new(s * (right - 0.0040f), 0.0655f, z), new(0.0080f, 0.0350f, 0.0052f), 0.0014f, Matter.MattBlack, 2);
            }
        }
        const float a = W / 2, b = f, armX = 0.0800f, armZ = 0.0400f;
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Plate(s < 0 ? [new(-a + armX - 0.01f, -b + 0.0010f), new(a - armX + 0.01f, -b + 0.0010f), new(0.0100f, -0.0350f), new(-0.0100f, -0.0350f)] : [new(0.0100f, 0.0350f), new(a - armX + 0.01f, b - 0.0010f), new(-a + armX - 0.01f, b - 0.0010f), new(-0.0100f, 0.0350f)], 0.0060f, 0.0010f, Matter.MattBlack, 1), Mesh.Lying * Move(0, Roof - 0.0055f, 0));
        Vector2[] cross = [new(a, b - armZ), new(a, b), new(a - armX, b), new(0, 0.0420f), new(-a + armX, b), new(-a, b), new(-a, b - armZ), new(-0.0560f, 0), new(-a, -b + armZ), new(-a, -b), new(-a + armX, -b), new(0, -0.0420f), new(a - armX, -b), new(a, -b), new(a, -b + armZ), new(0.0560f, 0)];
        m.Put(new Mesh().Plate(Soften(cross, 0.0130f, 5), 0.0100f, 0.0034f, Matter.MattBlack, 4), Mesh.Lying * Move(0, Roof - 0.0050f, 0));
        m.Put(new Mesh().Turned(Matter.Hole, true, false, 72, (0.0302f, 0), (0.0300f, 0.0003f)), Lay(0, Roof, 0));
        m.Put(new Mesh().Turned(Matter.Gem, true, false, 72, (0.0293f, 0), (0.0290f, 0.0012f), (0.0270f, 0.0021f), (0.0160f, 0.0030f), (0.0002f, 0.0033f)), Lay(0, Roof, 0));
        ink.Write(m, "XBOX", 0xD6F2D0, new(0, Roof + 0.0034f, 0), X, -Z, 0.0125f, true, "Bahnschrift");
        // A wedge in the middle of the front carries its two buttons.
        m.Put(new Mesh().Plate(Soften([new(0.0190f, -0.0180f), new(0.0235f, 0.0180f), new(-0.0235f, 0.0180f), new(-0.0190f, -0.0180f)], 0.0020f), 0.0080f, 0.0016f, Matter.MattBlack), sideways, 0.0650f, f);
        foreach (var (y, r) in new[] { (0.0725f, 0.0074f), (0.0565f, 0.0066f) }) m.Put(new Mesh().Turned(Matter.Hole, true, false, 40, (r, 0), (r, 0.0002f)), sideways, y, f + 0.0040f);
        // Four sockets below, in pairs.
        for (var s = 0; s < 4; s++)
        {
            var x = Ports[s];
            m.Put(new Mesh().Plate(Mesh.Round(0.0320f, 0.0200f, 0.0060f), 0.0030f, 0.0012f, Matter.GenGloss), x, 0.0240f, f - 0.0048f);
            m.Put(new Mesh().Plate(Mesh.Round(0.0230f, 0.0110f, 0.0036f), 0.0010f, 0.0002f, Matter.Hole), x, 0.0240f, f - 0.0036f);
            m.Block(new(x, 0.0240f, f - 0.0032f), new(0.0160f, 0.0036f, 0.0010f), 0, Matter.ButtonGrey);
            ink.Write(m, $"{s + 1}", 0x8E9096, new(x, 0.0382f, f - 0.0049f), X, Y, 0.0044f);
        }
        yield return new(m);
        yield return new(Knob(0.0060f, 0.0030f, Matter.Silver, 0.0003f), a_ => Move(sideways, 0.0565f, f + 0.0040f - 0.0014f * a_.On));
        yield return new(Knob(0.0060f, 0.0030f, Matter.Silver, 0.0003f), a_ => Move(sideways, 0.0725f, f + 0.0040f - 0.0016f * Ease.Clamp(4 * a_.Lid * (1 - a_.Lid))));
        // A green ring around the one that opens it.
        yield return new(new Mesh().Turned(Matter.LedGreen, true, false, 48, (0.0074f, 0), (0.0073f, 0.0006f), (0.0065f, 0.0006f), (0.0064f, 0.0001f)), _ => Move(sideways, 0.0725f, f + 0.0040f)) { Led = true };
        var tray = PlayStation2.Tray(TrayZ, f, bayR - bayL - 0.0006f, 0.0250f, Matter.MattBlack);
        ink.Write(tray, "XBOX", 0xB9BCC2, new(-0.0480f, 0.0030f, f + 0.0021f), X, Y, 0.0095f, true, "Bahnschrift");
        yield return new(tray, a_ => Move(TrayX, TrayY, 0) * Matrix4x4.CreateTranslation(Slides * a_.Lid));
        foreach (var part in Wired(Grips.Crystal(ink), -0.22f, new(0.282f, 0, 0.085f), W / 2, new(Ports[3], 0.0240f, f))) yield return part;
        yield return new(new Mesh().Put(new Mesh().Plate(Mesh.Round(0.0230f, 0.0110f, 0.0034f), 0.0200f, 0.0024f, Matter.Rubber), Ports[3], 0.0240f, f + 0.0070f));
    }
}

/// <summary>The white one whose sides are drawn in, as if it held its breath. It lies, and four lights go around its power button.</summary>
internal sealed class Xbox360 : Kit
{
    public override string Id => "x360";
    public override Vector3 Box => new(0.130f, 0.184f, 0.0145f);
    public override BoxStyle Style => BoxStyle.Keep;
    public override Matter Shell => Matter.XboxCase;
    public override Matter Under => Matter.XboxCase;
    public override uint Band => 0x6DA32F;
    public override Vector3 MediaSize => new(0.120f, 0.120f, 0.0014f);
    public override bool Blown => false;
    public override bool HasLid => true;
    // It has none: its power button is pressed twice.
    public override bool HasReset => false;

    private const float W = 0.309f, D = 0.214f, Middle = 0.0455f, f = D / 2, TrayX = -0.0420f, TrayY = 0.0560f, TrayZ = 0.0300f, PowerX = 0.1130f, Port = 0.0560f;
    public override Vector3 Slides => new(0, 0, 0.1380f);
    public override Pose Above => new(TrayX, 0.1750f, TrayZ + 0.1900f, -62);
    public override Pose? Between => Slot with { At = Slot.At + Slides };
    public override Pose Slot => new(TrayX, TrayY + 0.0030f, TrayZ, -90);
    public override (Vector3 At, Vector3 To) Close => (new(0.12f, 0.98f, 0.68f), new(0.01f, 0.588f, 0.02f));
    public override Vector3 Button => new(PowerX, Middle, f);

    public override Mesh Media(Ink ink, string form, bool near) => new Mesh().Disc(0.0600f, 0.0075f, 0.0012f);
    internal override void Tray(Mesh body, float floor) => PlayStation.Holder(body, 0.0600f, floor, Hub, Lining);

    /// <summary>Half of its height here. It is lowest in its middle.</summary>
    private static float Half(float x) => 0.0415f - 0.0060f * (1 - MathF.Pow(x / (W / 2), 2));
    /// <summary>It from the front, this much smaller all around.</summary>
    private static Vector2[] Waist(float inset)
    {
        const int n = 24;
        var top = Enumerable.Range(0, n + 1).Select(i => { var x = (W / 2 - inset) * (1 - 2f * i / n); return new Vector2(x, Half(x) - inset); }).ToArray();
        return Soften([.. top, .. top.Reverse().Select(p => p with { Y = -p.Y })], 0.0050f);
    }

    /// <summary>A slice of it with round edges. Its ends are made of upright strips, since triangles across a curved one would be long and thin.</summary>
    private static Mesh Loaf(float back, float front, Matter c)
    {
        const float round = 0.0026f;
        const int steps = 4;
        var edge = Enumerable.Range(0, steps + 1).Select(i => MathF.PI / 2 * i / steps).Select(a => (In: round * (1 - MathF.Sin(a)), Z: round * (1 - MathF.Cos(a)))).ToArray();
        var all = new Mesh().Skin([.. edge.Select(e => (Waist(e.In), back + e.Z)), .. edge.Reverse().Select(e => (Waist(e.In), front - e.Z))], c);
        var line = Waist(round);
        for (var i = 0; i < line.Length / 2 - 1; i++)
        {
            Vector2[] strip = [line[i], line[i + 1], line[^(i + 2)], line[^(i + 1)]];
            all.Fill(strip, front, true, c).Fill(strip, back, false, c);
        }
        return all;
    }

    public override IEnumerable<Part> Console(Ink ink)
    {
        var m = new Mesh();
        void Fill(float x0, float x1, float y0, float y1, float z0, float z1, Matter c, float r = 0.0012f, int steps = 2) => m.Block(new((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new(x1 - x0, y1 - y0, z1 - z0), r, c, steps);
        const float seam = f - 0.0090f, right = W / 2;
        foreach (var (x, z) in new[] { (-1, -1), (-1, 1), (1, -1), (1, 1) }) m.Block(new(x * 0.1250f, 0.0030f, z * 0.0800f), new(0.0240f, 0.0060f, 0.0140f), 0.0010f, Matter.Rubber, 1);
        // The body, and the plate before it that could be changed, with a dark gap between them.
        m.Put(Loaf(-f, seam, Matter.CaseWhite), 0, Middle, 0);
        m.Put(new Mesh().Skin([(Waist(0.0016f), seam - 0.0010f), (Waist(0.0016f), seam + 0.0020f)], Matter.Hole), 0, Middle, 0);
        m.Put(Loaf(seam + 0.0010f, f, Matter.CaseWhite), 0, Middle, 0);
        // Holes for the air in rows at both ends, and the box for the disk at the left one.
        for (var i = 0; i < 17; i++) for (var y = 0; y < 5; y++) Fill(right - 0.0006f, right + 0.0002f, 0.0205f + y * 0.0110f, 0.0265f + y * 0.0110f, -0.0850f + i * 0.0100f, -0.0790f + i * 0.0100f, Matter.Hole, 0);
        Fill(-right - 0.0050f, -right + 0.0020f, 0.0130f, 0.0780f, -0.0850f, 0.0350f, Matter.CaseWhite, 0.0030f);
        Fill(-right - 0.0054f, -right, 0.0260f, 0.0650f, 0.0100f, 0.0260f, Matter.SteelGrey, 0.0006f, 1);
        // The opening for the tray.
        Fill(TrayX - 0.0745f, TrayX + 0.0745f, TrayY - 0.0068f, TrayY + 0.0094f, f - 0.0010f, f + 0.0002f, Matter.Hole, 0);
        // Below it two slots for memory units, and a flap over the sockets for controllers, which is open.
        foreach (var x in new[] { -0.0900f, -0.0480f })
        {
            Fill(x - 0.0185f, x + 0.0185f, 0.0215f, 0.0335f, f - 0.0010f, f + 0.0002f, Matter.Hole, 0);
            Fill(x - 0.0180f, x + 0.0180f, 0.0220f, 0.0330f, f - 0.0010f, f + 0.0007f, Matter.SteelGrey, 0.0005f, 1);
        }
        Fill(Port - 0.0310f, Port + 0.0230f, 0.0200f, 0.0350f, f - 0.0010f, f + 0.0003f, Matter.SteelGrey, 0.0003f, 1);
        foreach (var x in new[] { Port, Port - 0.0200f })
        {
            Fill(x - 0.0068f, x + 0.0068f, 0.0246f, 0.0304f, f, f + 0.0006f, Matter.Hole, 0);
            Fill(x - 0.0055f, x + 0.0055f, 0.0278f, 0.0292f, f, f + 0.0009f, Matter.White, 0);
        }
        m.Put(new Mesh().Turned(Matter.Silver, true, false, 28, (0.0042f, 0), (0.0040f, 0.0012f), (0.0030f, 0.0014f), (0.0002f, 0.0010f)), Port + 0.0150f, 0.0275f, f + 0.0003f);
        // The ring of lights in its hollow, of which one is lit while one plays.
        m.Put(new Mesh().Turned(Matter.SteelGrey, false, false, 72, (0.0190f, 0), (0.0184f, 0.0010f), (0.0172f, 0.0010f), (0.0166f, 0.0002f)), PowerX, Middle, f);
        for (var q = 0; q < 4; q++) if (q != 1) m.Put(Arc(q, Matter.ButtonGrey), PowerX, Middle, f + 0.0002f);
        yield return new(m);
        yield return new(Arc(1, Matter.LedGreen), _ => Move(PowerX, Middle, f + 0.0003f)) { Led = true };
        yield return new(Knob(0.0112f, 0.0032f, Matter.Silver, 0.0005f), a => Move(PowerX, Middle, f - 0.0014f * a.On));
        // The button that opens the tray, beside it.
        yield return new(Knob(0.0042f, 0.0024f, Matter.Silver, 0.0003f), a => Move(TrayX + 0.0830f, TrayY + 0.0013f, f - 0.0014f * Ease.Clamp(4 * a.Lid * (1 - a.Lid))));
        var tray = PlayStation2.Tray(TrayZ, f, 0.1480f, 0.0150f, Matter.SteelGrey);
        ink.Write(tray, "XBOX 360", 0x55585F, new(-0.0480f, 0.0013f, f + 0.0023f), X, Y, 0.0080f, false, "Bahnschrift");
        yield return new(tray, a => Move(TrayX, TrayY, 0) * Matrix4x4.CreateTranslation(Slides * a.Lid));
        foreach (var part in Wired(Grips.Breath(ink), -0.22f, new(0.276f, 0, 0.085f), W / 2, new(Port, 0.0275f, f))) yield return part;
        yield return new(new Mesh().Put(new Mesh().Plate(Mesh.Round(0.0150f, 0.0080f, 0.0020f), 0.0200f, 0.0016f, Matter.PsxDark), Port, 0.0275f, f + 0.0090f));
    }

    /// <summary>A quarter of the ring, counted from the right upwards.</summary>
    private static Mesh Arc(int quarter, Matter m)
    {
        const int n = 10;
        var line = new List<Vector2>();
        for (var i = 0; i <= n; i++) { var a = MathF.PI / 2 * (quarter + 0.06f + 0.88f * i / n); line.Add(new Vector2(MathF.Cos(a), MathF.Sin(a)) * 0.0162f); }
        for (var i = n; i >= 0; i--) { var a = MathF.PI / 2 * (quarter + 0.06f + 0.88f * i / n); line.Add(new Vector2(MathF.Cos(a), MathF.Sin(a)) * 0.0134f); }
        return new Mesh().Fill([.. line], 0.0003f, true, m);
    }
}

/// <summary>The large shining one with a rounded roof. It draws the disc in through a slot.</summary>
internal sealed class PlayStation3 : Kit
{
    public override string Id => "ps3";
    public override Vector3 Box => new(0.135f, 0.171f, 0.0145f);
    public override BoxStyle Style => BoxStyle.Keep;
    public override Matter Shell => Matter.ClearCase;
    public override Matter Under => Matter.ClearCase;
    /// <summary>Above the paper is a wide edge of clear plastic.</summary>
    public override Frame Frame => new(0.0036f, 0.0032f, 0.0165f, 0.0050f);
    public override uint Band => 0x101012;
    public override Vector3 MediaSize => new(0.120f, 0.120f, 0.0014f);
    public override bool Blown => false;
    public override bool HasReset => false;

    private const float W = 0.325f, D = 0.220f, Side = 0.0740f, Roof = 0.0930f, SlotX = 0.0560f, SlotY = 0.0470f, f = D / 2;
    /// <summary>It is held flat in front of the slot, and then drawn in.</summary>
    public override Pose Above => new(SlotX, 0.1700f, f + 0.1500f, -62);
    public override Pose? Between => new(SlotX, SlotY, f + 0.0560f, -90);
    public override Pose Slot => new(SlotX, SlotY, f - 0.0640f, -90);
    public override (Vector3 At, Vector3 To) Close => (new(0.12f, 0.95f, 0.70f), new(0.010f, 0.585f, 0.03f));
    public override Vector3 Button => new(0.1230f, 0.0700f, f);

    public override Mesh Media(Ink ink, string form, bool near) => new Mesh().Disc(0.0600f, 0.0075f, 0.0012f);
    internal override void Tray(Mesh body, float floor) => PlayStation.Holder(body, 0.0600f, floor, Hub, Lining);

    /// <summary>How high the roof is.</summary>
    private static float Arched(float x) => Side - 0.0005f + (Roof - Side) * MathF.Sqrt(Math.Max(0, 1 - x * x / (W * W / 4) * 0.96f));

    /// <summary>The outline of its front between two heights: straight sides, and a roof that is a flat arch.</summary>
    private static Vector2[] Arch(float inset, float low)
    {
        var (w, all) = (W / 2 - inset, new List<Vector2> { new(-W / 2 + inset, low), new(W / 2 - inset, low) });
        for (var i = 0; i <= 40; i++) { var x = w * (1 - i / 20f); all.Add(new(x, Side - inset + (Roof - Side) * MathF.Sqrt(Math.Max(0, 1 - x * x / (w * w) * 0.96f)))); }
        return [.. all];
    }

    public override IEnumerable<Part> Console(Ink ink)
    {
        var m = new Mesh();
        void Fill(float x0, float x1, float y0, float y1, float z0, float z1, Matter c, float r = 0.0012f, int steps = 2) => m.Block(new((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new(x1 - x0, y1 - y0, z1 - z0), r, c, steps);
        const float left = -W / 2, right = W / 2, under = f - 0.0060f;
        // A dull foot that stands back, the lower shell, a bright line all around, and the roof that arches over all of it.
        Fill(left + 0.0140f, right - 0.0140f, 0.0020f, 0.0220f, -f + 0.0100f, f - 0.0150f, Matter.MattBlack, 0.0030f);
        for (var i = 0; i < 44; i++) Fill(left + 0.0240f + i * 0.0063f, left + 0.0270f + i * 0.0063f, 0.0060f, 0.0170f, f - 0.0152f, f - 0.0146f, Matter.Hole, 0);
        m.Put(new Mesh().Plate(Soften([new(right - 0.0010f, Side - 0.0140f), new(left + 0.0010f, Side - 0.0140f), new(left + 0.0040f, 0.0330f), new(left + 0.0160f, 0.0205f), new(right - 0.0160f, 0.0205f), new(right - 0.0040f, 0.0330f)], 0.0100f, 6), D - 0.0120f, 0.0030f, Matter.Piano, 3));
        Fill(left - 0.0004f, right + 0.0004f, Side - 0.0146f, Side - 0.0118f, -f + 0.0010f, f + 0.0004f, Matter.Chrome, 0.0010f);
        m.Put(new Mesh().Plate(Arch(0.0005f, Side - 0.0120f), D, 0.0050f, Matter.Piano, 5));
        // At the right a bright plate with the slot, at the left the flap over the memory cards, and four sockets under it.
        m.Put(new Mesh().Plate(Mesh.Round(0.1560f, 0.0200f, 0.0016f), 0.0050f, 0.0010f, Matter.SteelGrey), SlotX, SlotY, under + 0.0006f);
        Fill(SlotX - 0.0630f, SlotX + 0.0630f, SlotY - 0.0018f, SlotY + 0.0018f, under, under + 0.0036f, Matter.Hole, 0);
        Fill(-0.1430f, -0.0600f, SlotY - 0.0085f, SlotY + 0.0085f, under - 0.0010f, under + 0.0004f, Matter.Hole, 0);
        Fill(-0.1424f, -0.0606f, SlotY - 0.0080f, SlotY + 0.0080f, under - 0.0010f, under + 0.0008f, Matter.Piano, 0.0004f, 1);
        for (var s = 0; s < 4; s++)
        {
            var x = -0.1230f + s * 0.0200f;
            Fill(x - 0.0068f, x + 0.0068f, 0.0268f, 0.0330f, under - 0.0010f, under + 0.0006f, Matter.Metal, 0);
            Fill(x - 0.0060f, x + 0.0060f, 0.0275f, 0.0323f, under, under + 0.0009f, Matter.Hole, 0);
            Fill(x - 0.0050f, x + 0.0050f, 0.0300f, 0.0314f, under, under + 0.0012f, Matter.White, 0);
        }
        // Its name runs along the roof, from the front to the back.
        ink.Write(m, "PLAYSTATION 3", 0xC4C7CE, new(0.0560f, Arched(0.0560f), 0), Z, Vector3.Normalize(new(1, (Arched(0.0580f) - Arched(0.0540f)) / 0.0040f, 0)), 0.0140f, false, "Bahnschrift");
        // Signs for power and for the disc, which are only touched. That for power is a part of its own, so that it can be lit.
        var power = new Mesh();
        ink.Draw(power, 100, 100, d =>
        {
            var pen = new System.Windows.Media.Pen(Ink.Solid(0xE05A4A), 8);
            d.DrawEllipse(null, pen, new(50, 54), 30, 30);
            d.DrawLine(new System.Windows.Media.Pen(Ink.Solid(0x0D0D0F), 26), new(50, 30), new(50, 14));
            d.DrawLine(pen, new(50, 12), new(50, 48));
        }, new(0, 0, 0.0002f), X, Y, 0.0080f);
        ink.Draw(m, 100, 100, d =>
        {
            var pen = new System.Windows.Media.Pen(Ink.Solid(0x6FA8F0), 8);
            d.DrawLine(pen, new(18, 60), new(50, 20)); d.DrawLine(pen, new(50, 20), new(82, 60)); d.DrawLine(pen, new(82, 60), new(18, 60)); d.DrawLine(pen, new(16, 80), new(84, 80));
        }, new(0.1400f, 0.0700f, f + 0.0002f), X, Y, 0.0070f);
        yield return new(m);
        yield return new(power, a => Move(0.1230f, 0.0700f, f + 0.0001f * a.On));
        yield return new(Furniture.Light(0.0011f, Matter.LedGreen), _ => Move(0.1120f, 0.0700f, f + 0.0002f)) { Led = true };
        // Its controller has no cable.
        var pad = Grips.Shock(ink, Matter.PadBlack, Matter.GenGloss, Matter.Rubber, 0x9A9AA2, true);
        var there = Rest(pad) * Matrix4x4.CreateRotationY(-0.22f) * Move(0.284f, 0, 0.085f);
        yield return new(pad, _ => there) { Pad = true };
    }
}
