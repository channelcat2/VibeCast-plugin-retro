using System.Numerics;

namespace VibeCast.Retro.Room.Kits;

/// <summary>
/// What people play the boards of arcade machines with at home: a black metal box between the board and the television, and a panel with a stick
/// and buttons. The boards are in cartridges here, with the sign that was lit above the machine on each.
/// </summary>
internal sealed class ArcadeBoard : Kit
{
    public override string Id => Arcade.Id;
    // As large as the leaflets that machines were sold with.
    public override Vector3 Box => new(0.146f, 0.190f, 0.028f);
    public override BoxStyle Style => BoxStyle.Clam;
    public override Matter Shell => Matter.CaseBlack;
    public override uint Band => 0xE0457B;
    private const float MW = 0.132f, MH = 0.096f, MT = 0.0190f;
    public override Vector3 MediaSize => new(MW, MH, MT);
    public override float Sticker => 0.1180f / 0.0390f;
    public override Pose Slot => new(0, 0.1010f, -0.040f);
    public override Pose Above => new(0, 0.1900f, -0.040f);
    public override Vector3 Button => new(0.1080f, 0.0720f, 0.0560f);

    public override Mesh Media(Ink ink)
    {
        var m = new Mesh().Plate(Soften([new(MW / 2, -MH / 2 + 0.010f), new(MW / 2, MH / 2), new(-MW / 2, MH / 2), new(-MW / 2, -MH / 2 + 0.010f), new(-MW / 2 + 0.006f, -MH / 2 + 0.006f), new(MW / 2 - 0.006f, -MH / 2 + 0.006f)], 0.0030f, 3), MT, 0.0020f, Matter.CaseBlack, 3);
        m.Quad(new(0, 0.0200f, MT / 2 + 0.0002f), X * 0.1180f, Y * 0.0390f, Matter.Label, 0, 0, 1, 1);
        // Below, a window with the board and its chips behind it.
        m.Block(new(0, -0.0200f, MT / 2), new(0.1120f, 0.0260f, 0.0008f), 0.0003f, Matter.Board, 1);
        for (var i = 0; i < 5; i++) m.Block(new(-0.0420f + i * 0.0210f, -0.0150f, MT / 2 + 0.0008f), new(0.0160f, 0.0056f, 0.0020f), 0.0003f, Matter.NesBlack, 1);
        for (var i = 0; i < 3; i++) m.Block(new(-0.0360f + i * 0.0360f, -0.0260f, MT / 2 + 0.0008f), new(0.0240f, 0.0066f, 0.0020f), 0.0003f, Matter.NesBlack, 1);
        for (var i = 0; i < 28; i++) m.Block(new((i - 13.5f) * 0.0039f, -MH / 2 + 0.0035f, 0), new(0.0024f, 0.0070f, 0.0030f), 0, Matter.Gold);
        return m;
    }

    public override IEnumerable<Part> Console(Ink ink)
    {
        const float w = 0.280f, d = 0.180f, roof = 0.0680f;
        var m = new Mesh();
        Vector2[] L(float inset) => Mesh.Round(w - 2 * inset, d - 2 * inset, 0.0050f, 5);
        m.Put(new Mesh().Skin([(L(0.0020f), 0.0060f), (L(0), 0.0080f), (L(0), roof - 0.0020f), (L(0.0006f), roof - 0.0006f), (L(0.0020f), roof)], Matter.TvShell, true, true), Mesh.Lying);
        foreach (var x in new[] { -0.115f, 0.115f }) foreach (var z in new[] { -0.068f, 0.068f }) m.Put(new Mesh().Turned(Matter.Rubber, true, false, 24, (0.0100f, 0), (0.0100f, 0.0065f)), Lay(x, 0, z));
        // The slot, in a frame of metal.
        m.Block(new(0, roof + 0.0008f, -0.040f), new(0.1500f, 0.0030f, 0.0330f), 0.0008f, Matter.Silver, 1);
        m.Block(new(0, roof + 0.0022f, -0.040f), new(0.1360f, 0.0010f, 0.0220f), 0, Matter.Hole);
        // Stripes over the roof, as on the side of a machine.
        for (var i = 0; i < 3; i++) m.Block(new(0, roof + 0.0001f, 0.0060f + i * 0.0085f), new(w - 0.0060f, 0.0004f, 0.0060f), 0, i switch { 0 => Matter.Pink, 1 => Matter.Orange, _ => Matter.Yellow });
        ink.Write(m, "ARCADE", 0xF2EFE6, new(-0.0620f, roof + 0.0002f, 0.0560f), X, -Z, 0.0240f, true, "Arial", true);
        ink.Write(m, "INSERT COIN", 0xE8B860, new(0.0430f, roof + 0.0002f, 0.0560f), X, -Z, 0.0070f);
        // In front: the slots for coins with their lamps, and two plugs.
        const float f = d / 2;
        foreach (var s in new[] { -1, 1 })
        {
            m.Put(new Mesh().Plate(Mesh.Round(0.0300f, 0.0400f, 0.0030f), 0.0030f, 0.0008f, Matter.Silver), s * 0.0200f + 0.0750f, 0.0360f, f);
            m.Block(new(s * 0.0200f + 0.0750f, 0.0400f, f + 0.0016f), new(0.0030f, 0.0200f, 0.0010f), 0, Matter.Hole);
            m.Put(new Mesh().Plate(Mesh.Round(0.0360f, 0.0150f, 0.0030f), 0.0030f, 0.0008f, Matter.TvTrim), s * 0.0240f - 0.0800f, 0.0300f, f);
            for (var i = 0; i < 8; i++) m.Block(new(s * 0.0240f - 0.0800f + (i - 3.5f) * 0.0036f, 0.0300f, f + 0.0018f), new(0.0012f, 0.0050f, 0.0010f), 0, Matter.Metal);
            ink.Write(m, s < 0 ? "PLAYER 1" : "PLAYER 2", 0xB8B8BC, new(s * 0.0240f - 0.0800f, 0.0440f, f + 0.0002f), X, Y, 0.0048f);
        }
        for (var i = 0; i < 12; i++) foreach (var s in new[] { -1, 1 }) m.Block(new(s * (w / 2 - 0.0002f), 0.0400f, -0.050f + i * 0.0080f), new(0.0010f, 0.0260f, 0.0034f), 0, Matter.Hole);
        m.Put(new Mesh().Turned(Matter.TvTrim, true, false, 40, (0.0150f, 0), (0.0150f, 0.0016f), (0.0138f, 0.0022f)), Lay(0.1080f, roof, 0.0560f));
        yield return new(m);
        yield return new(Knob(0.0120f, 0.0060f, Matter.Red, 0.0014f), a => Lay(0.1080f, roof - 0.0006f - 0.0026f * a.Reset, 0.0560f));
        yield return new(new Mesh().Block(Vector3.Zero, new(0.0080f, 0.0070f, 0.0140f), 0.0014f, Matter.Rubber, 2), a => Matrix4x4.CreateRotationX(0.22f - 0.44f * a.On) * Move(-0.1230f, roof, -0.0400f));
        yield return new(Furniture.Light(0.0024f, Matter.GlowGold), _ => Lay(-0.1230f, roof, -0.0220f)) { Led = true };
        foreach (var part in Wired(Panel(ink), -0.16f, new(0.292f, 0.0230f, 0.080f), 0.040f, new(-0.1040f, 0.0300f, f + 0.002f))) yield return part;
        yield return new(new Mesh().Block(new(-0.1040f, 0.0300f, f + 0.010f), new(0.0310f, 0.0110f, 0.020f), 0.002f, Matter.Rubber, 2));
    }

    /// <summary>A stick with a red ball and six buttons.</summary>
    private static Mesh Panel(Ink ink)
    {
        const float w = 0.200f, h = 0.120f, top = 0.0190f;
        var m = new Mesh().Plate(Mesh.Round(w, h, 0.0080f), 0.0380f, 0.0030f, Matter.TvShell, 3);
        m.Put(new Mesh().Plate(Mesh.Round(w - 0.012f, h - 0.012f, 0.0050f), 0.0010f, 0.0003f, Matter.Navy), 0, 0, top + 0.0002f);
        m.Put(new Mesh().Turned(Matter.Metal, true, false, 40, (0.0170f, 0), (0.0170f, 0.0008f), (0.0160f, 0.0014f)), -0.0560f, -0.0040f, top);
        m.Put(new Mesh().Turned(Matter.Metal, true, false, 24, (0.0032f, 0), (0.0032f, 0.0300f)), -0.0560f, -0.0040f, top);
        var ball = new (float, float)[13];
        for (var i = 0; i < ball.Length; i++) { var a = -MathF.PI / 2 + MathF.PI * i / 12; ball[i] = (MathF.Max(0.0001f, 0.0125f * MathF.Cos(a)), 0.0380f + 0.0125f * MathF.Sin(a)); }
        m.Put(new Mesh().Turned(Matter.Red, false, false, 36, ball), -0.0560f, -0.0040f, top);
        for (var i = 0; i < 6; i++)
        {
            var (x, y) = (0.0020f + i % 3 * 0.0290f, (i < 3 ? 0.0100f : -0.0200f) + (i % 3 == 0 ? -0.0060f : 0));
            m.Put(new Mesh().Turned(Matter.TvTrim, true, false, 36, (0.0132f, 0), (0.0132f, 0.0020f), (0.0112f, 0.0028f)), x, y, top);
            m.Put(Knob(0.0106f, 0.0060f, (i % 3) switch { 0 => Matter.Red, 1 => Matter.Yellow, _ => Matter.PadBlue }, 0.0010f), x, y, top);
        }
        foreach (var (x, t) in new[] { (0.0280f, "START"), (0.0580f, "COIN") })
        {
            m.Put(Knob(0.0060f, 0.0040f, Matter.White, 0.0008f), x, 0.0420f, top);
            ink.Write(m, t, 0xF2EFE6, new(x, 0.0320f, top + 0.0012f), X, Y, 0.0044f);
        }
        return new Mesh().Put(m, Mesh.Lying);
    }
}
