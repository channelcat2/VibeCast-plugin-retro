using System.Numerics;

namespace VibeCast.Retro.Room.Kits;

/// <summary>The small white console with a round lid and four sockets in front.</summary>
internal sealed class Dreamcast : Kit
{
    public override string Id => "dc";
    // The case of a CD, as in America. Those in Europe were blue.
    public override Vector3 Box => new(0.142f, 0.125f, 0.0104f);
    public override BoxStyle Style => BoxStyle.Jewel;
    public override Matter Shell => Matter.ClearCase;
    public override Matter Lining => Matter.ClearCase;
    public override Matter Under => Matter.TrayCard;
    public override string? Molded => "Dreamcast";
    public override uint Band => 0xE8E6E0;
    public override Vector3 MediaSize => new(0.120f, 0.120f, 0.0014f);
    public override bool Blown => false;
    public override bool HasLid => true;

    private const float W = 0.190f, D = 0.196f, Roof = 0.0660f, Well = 0.0500f, LidZ = -0.0180f, LidR = 0.0720f, Hinge = LidZ - 0.0700f;
    // It lies down on the spindle with its picture up.
    public override Pose Above => new(0, 0.1850f, 0.055f, -62);
    public override Pose? Between => new(0, 0.0800f, LidZ, -90);
    public override Pose Slot => new(0, 0.0570f, LidZ, -90);
    public override (Vector3 At, Vector3 To) Close => (new(0.10f, 1.02f, 0.56f), new(0.0f, 0.590f, -0.05f));
    // It never had a button for that: four on the controller did it. Here the one that turns it on does.
    public override Vector3 Button => new(-0.0660f, Roof, 0.0720f);
    public override bool HasReset => false;

    public override Mesh Media(Ink ink, string form, bool near) => new Mesh().Disc(0.0600f, 0.0075f, 0.0012f);
    internal override void Tray(Mesh body, float floor) => PlayStation.Holder(body, 0.0600f, floor, Hub, Lining);

    public override IEnumerable<Part> Console(Ink ink)
    {
        var m = new Mesh();
        // One skin: up the sides, over the top to the round hole, and down into the well.
        Vector2[] Around(float inset)
        {
            // The steps are counted on the outermost ring, so that every ring has as many.
            var (corners, whole) = (Mesh.Round(W - 2 * inset, D - 2 * inset, 0.0160f, 8), Mesh.Round(W, D, 0.0160f, 8));
            var all = new List<Vector2>();
            for (var i = 0; i < corners.Length; i++)
            {
                var (a, b) = (corners[i], corners[(i + 1) % corners.Length]);
                var n = Math.Max(1, (int)(Vector2.Distance(whole[i], whole[(i + 1) % whole.Length]) / 0.006f));
                for (var k = 0; k < n; k++) all.Add(Vector2.Lerp(a, b, (float)k / n));
            }
            return [.. all];
        }
        var middle = new Vector2(0, -LidZ);
        Vector2[] Hole(float r) => [.. Around(0).Select(p => middle + Vector2.Normalize(p - middle) * r)];
        var rings = new List<(Vector2[], float)> { (Around(0.0100f), 0.0040f), (Around(0.0070f), 0.0060f), (Around(0.0020f), 0.0220f), (Around(0.0006f), 0.0300f), (Around(0), 0.0380f) };
        for (var i = 0; i <= 6; i++) { var a = MathF.PI / 2 * i / 6; rings.Add((Around(0.0120f * (1 - MathF.Cos(a))), Roof - 0.0140f + 0.0140f * MathF.Sin(a))); }
        var top = rings.Count;
        rings.AddRange([(Hole(0.0690f), Roof), (Hole(0.0675f), Roof - 0.0010f), (Hole(0.0645f), Well)]);
        m.Put(new Mesh().Skin(rings, Matter.White, true, true, r => r >= top ? Matter.DmgGrey : Matter.White), Mesh.Lying);
        // In the well: the spindle, and the eye on its rails.
        m.Put(new Mesh().Turned(Matter.DmgGrey, true, false, 36, (0.0150f, 0), (0.0150f, 0.0050f), (0.0140f, 0.0060f)), Lay(0, Well, LidZ));
        m.Put(new Mesh().Turned(Matter.ButtonGrey, true, false, 30, (0.0070f, 0), (0.0070f, 0.0085f), (0.0050f, 0.0100f)), Lay(0, Well, LidZ));
        m.Block(new(-0.0200f, Well + 0.0004f, LidZ + 0.0300f), new(0.0300f, 0.0012f, 0.0380f), 0.0004f, Matter.Hole, 1);
        m.Block(new(-0.0200f, Well + 0.0022f, LidZ + 0.0270f), new(0.0230f, 0.0030f, 0.0170f), 0.0008f, Matter.NesBlack, 1);
        m.Put(new Mesh().Turned(Matter.GbaGlass, true, false, 20, (0.0036f, 0), (0.0036f, 0.0010f), (0.0020f, 0.0018f)), Lay(-0.0200f, Well + 0.0037f, LidZ + 0.0270f));
        // The front: a grey strip with four sockets.
        const float f = D / 2 - 0.0022f;
        m.Put(new Mesh().Plate(Mesh.Round(0.1560f, 0.0200f, 0.0050f), 0.0050f, 0.0012f, Matter.PsxGrey), 0, 0.0260f, f);
        for (var s = 0; s < 4; s++)
        {
            var x = -0.0555f + s * 0.0370f;
            m.Put(new Mesh().Plate(Mesh.Round(0.0230f, 0.0120f, 0.0030f), 0.0030f, 0.0008f, Matter.DmgGrey), x, 0.0260f, f + 0.0018f);
            m.Block(new(x, 0.0260f, f + 0.0030f), new(0.0170f, 0.0064f, 0.0014f), 0, Matter.Hole);
            for (var i = 0; i < 5; i++) m.Block(new(x + (i - 2) * 0.0032f, 0.0260f, f + 0.0034f), new(0.0010f, 0.0022f, 0.0010f), 0, Matter.Metal);
            ink.Write(m, "ABCD"[s].ToString(), 0x55555B, new(x, 0.0390f, f + 0.0013f), X, Y, 0.0052f);
        }
        // Slits for the air at both sides.
        foreach (var s in new[] { -1, 1 }) for (var i = 0; i < 9; i++) m.Block(new(s * (W / 2 - 0.0004f), 0.0360f, -0.0560f + i * 0.0100f), new(0.0012f, 0.0100f, 0.0044f), 0.0002f, Matter.Hole, 1);
        ink.Write(m, "POWER", 0x77757A, new(-0.0660f, Roof + 0.0001f, 0.0848f), X, -Z, 0.0040f);
        ink.Write(m, "OPEN", 0x77757A, new(0.0660f, Roof + 0.0001f, 0.0848f), X, -Z, 0.0040f);
        yield return new(m);
        yield return new(Knob(0.0092f, 0.0040f, Matter.DmgGrey, 0.0008f), a => Lay(-0.0660f, Roof - 0.0004f - 0.0016f * a.On - 0.0012f * a.Reset, 0.0720f));
        yield return new(Knob(0.0092f, 0.0040f, Matter.DmgGrey, 0.0008f), a => Lay(0.0660f, Roof - 0.0004f - 0.0020f * Ease.Clamp(4 * a.Lid * (1 - a.Lid)), 0.0720f));
        // The lamp is a small triangle in front of the lid.
        yield return new(Furniture.Light(0.0022f, Matter.GlowGold), _ => Lay(0, Roof + 0.0002f, 0.0660f)) { Led = true };
        var far = LidZ - Hinge;
        var lid = new Mesh().Put(new Mesh().Turned(Matter.White, true, false, 72, (LidR, 0), (LidR, 0.0016f), (LidR - 0.0012f, 0.0032f), (LidR - 0.0050f, 0.0042f), (0.0400f, 0.0050f), (0.0200f, 0.0054f)), Lay(0, 0, far));
        lid.Put(new Mesh().Turned(Matter.DmgGrey, true, false, 72, (LidR - 0.0012f, 0), (LidR - 0.0012f, 0.0012f), (0.0180f, 0.0014f)), Matrix4x4.CreateRotationX(MathF.PI / 2) * Move(0, 0.0012f, far));
        // An orange line that winds itself up, drawn anew.
        ink.Draw(lid, 200, 200, d =>
        {
            var line = new System.Windows.Media.StreamGeometry();
            using (var c = line.Open())
                for (var i = 0; i <= 150; i++)
                {
                    var (t, r) = (i / 150.0, 8 + 74 * Math.Pow(i / 150.0, 1.15));
                    var p = new System.Windows.Point(100 + r * Math.Cos(0.6 + t * 4.4 * Math.PI), 100 + r * Math.Sin(0.6 + t * 4.4 * Math.PI) * 0.94);
                    if (i == 0) c.BeginFigure(p, false, false); else c.LineTo(p, true, true);
                }
            d.DrawGeometry(null, new System.Windows.Media.Pen(Ink.Solid(0xE2661E), 11) { StartLineCap = System.Windows.Media.PenLineCap.Round, EndLineCap = System.Windows.Media.PenLineCap.Round }, line);
        }, new(0, 0.0053f, far + 0.0260f), X, -Z, 0.0260f);
        lid.Put(new Mesh().Turned(Matter.PsxDark, true, false, 30, (0.0150f, 0), (0.0150f, 0.0014f), (0.0130f, 0.0018f)), Matrix4x4.CreateRotationX(MathF.PI / 2) * Move(0, -0.0010f, far));
        yield return new(lid, a => Matrix4x4.CreateRotationX(-1.15f * a.Lid) * Move(0, Roof + 0.0004f, Hinge));
        foreach (var part in Wired(Pad(ink), -0.20f, new(0.262f, 0.0180f, 0.085f), W / 2, new(-0.0555f, 0.0260f, f + 0.004f))) yield return part;
        yield return new(new Mesh().Put(new Mesh().Plate(Mesh.Round(0.0190f, 0.0095f, 0.0030f), 0.0180f, 0.0020f, Matter.DmgGrey), -0.0555f, 0.0260f, f + 0.0100f));
    }

    /// <summary>Its controller: wide and white, with a stick over the cross, and a window for the small screen of its memory.</summary>
    private static Mesh Pad(Ink ink)
    {
        Vector2[] half = [new(0.0150f, -0.0250f), new(0.0360f, -0.0290f), new(0.0560f, -0.0560f), new(0.0730f, -0.0540f), new(0.0800f, -0.0300f), new(0.0760f, 0.0180f), new(0.0600f, 0.0360f), new(0.0300f, 0.0400f)];
        Vector2[] line = [.. half, .. half.Reverse().Select(p => new Vector2(-p.X, p.Y))];
        var m = new Mesh().Plate(Soften(line, 0.018f, 6), 0.0320f, 0.0105f, Matter.White, 5);
        const float top = 0.0160f;
        // The window between the hands, with the memory behind it.
        m.Put(new Mesh().Plate(Mesh.Round(0.0420f, 0.0340f, 0.0050f), 0.0024f, 0.0008f, Matter.DmgGrey), 0, 0.0160f, top);
        m.Put(new Mesh().Plate(Mesh.Round(0.0340f, 0.0240f, 0.0030f), 0.0010f, 0.0004f, Matter.DmgGlass), 0, 0.0170f, top + 0.0012f);
        // The stick at the left with four dots, and the cross below.
        m.Put(new Mesh().Turned(Matter.DmgGrey, true, false, 40, (0.0150f, 0), (0.0150f, 0.0010f), (0.0132f, 0.0016f), (0.0115f, 0.0004f)), -0.0490f, 0.0160f, top);
        m.Put(new Mesh().Turned(Matter.CaseWhite, true, false, 32, (0.0040f, 0), (0.0040f, 0.0070f), (0.0090f, 0.0080f), (0.0098f, 0.0096f), (0.0086f, 0.0108f), (0.0060f, 0.0102f)), -0.0490f, 0.0160f, top);
        m.Put(new Mesh().Plate(CrossLine(0.0230f, 0.0080f, 0.0016f), 0.0060f, 0.0016f, Matter.PsxGrey), -0.0490f, -0.0160f, top + 0.0008f);
        foreach (var (x, y, n, c) in new[] { (0f, -0.0115f, "A", 0xCC3A32u), (0.0115f, 0f, "B", 0x2F62CFu), (-0.0115f, 0f, "X", 0xD9A81Eu), (0f, 0.0115f, "Y", 0x2E9A55u) })
        {
            m.Put(Knob(0.0056f, 0.0050f, Matter.CaseWhite, 0.0003f), 0.0490f + x, 0.0080f + y, top);
            ink.Write(m, n, c, new(0.0490f + x, 0.0080f + y, top + 0.0052f), X, Y, 0.0064f, true, "Arial", true);
        }
        m.Put(new Mesh().Plate(Soften([new(0.0056f, -0.0036f), new(0, 0.0058f), new(-0.0056f, -0.0036f)], 0.0012f), 0.0030f, 0.0008f, Matter.PsxGrey), 0, -0.0130f, top);
        ink.Write(m, "START", 0x77757A, new(0, -0.0208f, top + 0.0001f), X, Y, 0.0034f);
        // Its triggers.
        foreach (var s in new[] { -1, 1 }) m.Block(new(s * 0.0500f, 0.0360f, -0.0060f), new(0.0200f, 0.0140f, 0.0150f), 0.0040f, Matter.DmgGrey, 3);
        return new Mesh().Put(m, Mesh.Lying);
    }
}
