using System.Numerics;

namespace VibeCast.Retro.Room.Kits;

/// <summary>The dark console on four feet, with the hump that takes the cartridge.</summary>
internal sealed class Nintendo64 : Kit
{
    public override string Id => "n64";
    public override Vector3 Box => new(0.178f, 0.127f, 0.030f);
    public override BoxStyle Style => BoxStyle.End;
    public override uint Band => 0xA8201F;
    public override Vector3 MediaSize => new(0.116f, 0.075f, 0.0190f);
    public override float Sticker => 0.0560f / 0.0616f;
    public override Pose Slot => new(0, 0.0890f, -0.030f);
    public override Pose Above => new(0, 0.1750f, -0.030f);

    public override Mesh Media(Ink ink)
    {
        const float w = 0.116f, h = 0.075f, t = 0.0185f;
        // Its upper edge is one wide bow, and it is narrower where it goes in.
        var line = new List<Vector2> { new(w / 2 - 0.0035f, -h / 2), new(w / 2 - 0.0035f, -h / 2 + 0.012f), new(w / 2, -h / 2 + 0.015f), new(w / 2, h / 2 - 0.013f) };
        for (var i = 0; i <= 16; i++) { var u = 1 - i / 8f; line.Add(new(u * (w / 2 - 0.005f), h / 2 - 0.0085f * u * u)); }
        line.AddRange([new(-w / 2, h / 2 - 0.013f), new(-w / 2, -h / 2 + 0.015f), new(-w / 2 + 0.0035f, -h / 2 + 0.012f), new(-w / 2 + 0.0035f, -h / 2)]);
        var m = Husk(Soften([.. line], 0.0028f, 3), t, 0.0036f, Matter.N64Cart, 0.080f, 0.0095f, -h / 2);
        m.Block(new(0, 0, t / 2), new(0.0580f, 0.0636f, 0.0009f), 0.0004f, Matter.N64Cart, 1);
        Label(m, 0, 0, t / 2 + 0.0006f, 0.0560f, 0.0616f, 0.0040f);
        // Grooves for the fingers at both sides.
        foreach (var s in new[] { -1, 1 }) for (var i = 0; i < 4; i++) m.Block(new(s * 0.0515f, 0.014f - i * 0.0060f, t / 2 - 0.0001f), new(0.0070f, 0.0016f, 0.0006f), 0, Matter.Hole);
        Contacts(m, 0.074f, 0.0088f, -h / 2 - 0.0004f, 25);
        return m;
    }

    private const float W = 0.260f, D = 0.190f;
    /// <summary>How high the shell is from the left to the right: a hump between two shoulders.</summary>
    private static float High(float x) => 0.0390f + 0.0320f * Ease.Soft(1 - (Math.Abs(x) - 0.066f) / 0.040f);
    /// <summary>It slopes down to whoever plays.</summary>
    public override Vector3 Button => new(0.0540f, Top(0.0540f, 0.0480f), Bow(0.0540f, 0.0480f));

    private static float Slope(float z) => 1 - 0.20f * Ease.Soft(z, -0.005f, D / 2);
    private static float Top(float x, float z) => High(x) * Slope(z);
    /// <summary>The front is bent.</summary>
    private static float Bow(float x, float z) => z + 0.020f * (1 - x * x / (W * W / 4)) * Ease.Part(z, 0, D / 2);

    public override IEnumerable<Part> Console(Ink ink)
    {
        var m = new Mesh();
        // Outlines of the shell from the back to the front, each a little different.
        Vector2[] Line(float z, float inset)
        {
            var all = new List<Vector2>();
            var half = W / 2 - inset;
            const int n = 72;
            all.Add(new(half - 0.004f, 0.0060f + inset));
            all.Add(new(half, 0.0100f + inset));
            for (var i = 0; i <= n; i++)
            {
                var x = half * MathF.Cos(MathF.PI * i / n);
                // The shoulders are round at the outside.
                var round = MathF.Sqrt(Math.Max(0, 1 - MathF.Pow(Math.Max(0, (Math.Abs(x) - half + 0.014f) / 0.014f), 2)));
                all.Add(new(x, Math.Max(0.0110f + inset, Top(x, z) - 0.013f * (1 - round) - inset)));
            }
            all.Add(new(-half, 0.0100f + inset));
            all.Add(new(-half + 0.004f, 0.0060f + inset));
            return [.. all];
        }
        var rings = new List<(Vector2[], float)>();
        for (var i = 0; i <= 5; i++) { var a = MathF.PI / 2 * i / 5; rings.Add((Line(-D / 2, 0.008f * (1 - MathF.Sin(a))), -D / 2 + 0.008f * (1 - MathF.Cos(a)))); }
        for (var i = 1; i < 26; i++) { var z = -D / 2 + 0.008f + (D - 0.016f) * i / 26; rings.Add((Line(z, 0), z)); }
        for (var i = 5; i >= 0; i--) { var a = MathF.PI / 2 * i / 5; rings.Add((Line(D / 2, 0.008f * (1 - MathF.Sin(a))), D / 2 - 0.008f * (1 - MathF.Cos(a)))); }
        m.Skin(rings, Matter.N64Shell, true, true);
        m.Bend(p => p with { Z = Bow(p.X, p.Z) });
        // Four feet that come out at the corners.
        foreach (var s in new[] { -1, 1 })
            foreach (var z in new[] { -0.070f, 0.074f })
                m.Block(new(s * 0.1130f, 0.0095f, z), new(0.034f, 0.019f, 0.040f), 0.0060f, Matter.N64Shell, 4);
        // The slot, with its two flaps a little below.
        var up = Top(0, -0.030f);
        m.Block(new(0, up, -0.030f), new(0.1240f, 0.0016f, 0.0270f), 0.0006f, Matter.GenGloss, 1);
        m.Block(new(0, up + 0.0004f, -0.030f), new(0.1190f, 0.0014f, 0.0222f), 0, Matter.Hole);
        foreach (var z in new[] { -0.0354f, -0.0246f }) m.Block(new(0, up + 0.0001f, z), new(0.1160f, 0.0024f, 0.0098f), 0.0008f, Matter.N64Shell, 1);
        // Vents behind.
        for (var i = 0; i < 15; i++) m.Block(new(-0.049f + i * 0.007f, Top(0, -0.072f) + 0.0001f, -0.072f), new(0.0034f, 0.0008f, 0.026f), 0, Matter.Hole);
        // The cover over the memory, and the two switches on the slope.
        Matrix4x4 On(float x, float z, float lift = 0)
        {
            var along = new Vector3(0, Top(x, z + 0.004f) - Top(x, z - 0.004f), 0.008f);
            return Matrix4x4.CreateRotationX(MathF.Atan2(-along.Y, along.Z)) * Move(x, Top(x, z) + lift, Bow(x, z));
        }
        m.Put(new Mesh().Block(Vector3.Zero, new(0.0640f, 0.0030f, 0.0400f), 0.0012f, Matter.N64Shell, 2), On(0, 0.052f));
        for (var i = 0; i < 4; i++) m.Put(new Mesh().Block(Vector3.Zero, new(0.0300f, 0.0010f, 0.0012f), 0.0004f, Matter.GenGloss, 1), On(0, 0.060f + i * 0.003f, 0.0017f));
        m.Put(new Mesh().Block(Vector3.Zero, new(0.0200f, 0.0012f, 0.0340f), 0.0005f, Matter.GenGloss, 1), On(-0.0540f, 0.046f));
        void Say(string t, float x, float z) { var s = new Mesh(); ink.Write(s, t, 0xC9C9CE, new(0, 0.0004f, 0), X, -Z, 0.0048f); m.Put(s, On(x, z)); }
        Say("POWER", -0.0540f, 0.0690f);
        Say("RESET", 0.0540f, 0.0690f);
        // Four sockets in the bent front.
        for (var s = 0; s < 4; s++)
        {
            var x = -0.0660f + s * 0.0440f;
            var turn = MathF.Atan(0.040f * -x / (W * W / 4));
            var at = Matrix4x4.CreateRotationY(-turn) * Move(x, 0.0215f, Bow(x, D / 2));
            m.Put(new Mesh().Plate(Mesh.Round(0.0300f, 0.0210f, 0.0085f), 0.0060f, 0.0014f, Matter.N64Grey), at);
            m.Put(new Mesh().Plate(Mesh.Round(0.0235f, 0.0145f, 0.0068f), 0.0064f, 0.0003f, Matter.Hole), at);
            for (var i = -1; i <= 1; i++) m.Put(new Mesh().Turned(Matter.Metal, true, false, 10, (0.0012f, 0.0030f), (0.0012f, 0.0042f)), Move(i * 0.0052f, -0.0010f, 0) * at);
        }
        yield return new(m);
        Mesh Switch_() => new Mesh().Block(new(0, 0.0036f, 0), new(0.0135f, 0.0080f, 0.0110f), 0.0024f, Matter.N64Grey, 3);
        yield return new(Switch_(), a => On(-0.0540f, 0.0520f - 0.0120f * a.On));
        yield return new(Knob(0.0085f, 0.0060f, Matter.N64Grey, 0.0010f), a => Mesh.Lying * On(0.0540f, 0.0480f, -0.0028f * a.Reset));
        yield return new(Furniture.Light(0.0019f), _ => Matrix4x4.CreateRotationX(-MathF.PI / 2) * On(-0.0540f, 0.0265f, 0.0008f)) { Led = true };
        foreach (var part in Wired(Pad(ink), -0.24f, new(0.262f, 0.0170f, 0.078f), W / 2, new(0.0660f, 0.0215f, Bow(0.066f, D / 2) + 0.004f))) yield return part;
        yield return new(new Mesh().Put(new Mesh().Plate(Mesh.Round(0.0225f, 0.0135f, 0.0062f), 0.0220f, 0.0020f, Matter.N64Grey), 0.0660f, 0.0215f, Bow(0.066f, D / 2) + 0.010f));
    }

    /// <summary>Its controller has three handles, and the stick is on the one in the middle.</summary>
    private static Mesh Pad(Ink ink)
    {
        Vector2[] half = [new(0.0130f, -0.0640f), new(0.0170f, -0.0100f), new(0.0380f, -0.0120f), new(0.0540f, -0.0580f), new(0.0700f, -0.0620f), new(0.0770f, -0.0520f), new(0.0760f, 0.0180f), new(0.0620f, 0.0390f), new(0.0300f, 0.0420f)];
        Vector2[] line = [.. half, .. half.Reverse().Select(p => new Vector2(-p.X, p.Y))];
        var m = new Mesh().Plate(Soften(line, 0.018f, 6), 0.0290f, 0.0105f, Matter.N64Grey, 6);
        const float top = 0.0143f;
        m.Put(new Mesh().Plate(CrossLine(0.0240f, 0.0088f, 0.0014f), 0.0050f, 0.0014f, Matter.ButtonGrey), -0.0500f, 0.0130f, top + 0.0012f);
        // The stick in its eight-cornered hole.
        m.Put(new Mesh().Turned(Matter.PsxDark, true, false, 8, (0.0125f, 0), (0.0125f, 0.0012f), (0.0112f, 0.0016f)), 0, -0.0230f, top - 0.0002f);
        m.Put(new Mesh().Turned(Matter.Hole, true, false, 8, (0.0095f, 0), (0.0095f, 0.0017f)), 0, -0.0230f, top - 0.0001f);
        m.Put(new Mesh().Turned(Matter.N64Grey, true, false, 24, (0.0034f, 0), (0.0034f, 0.0090f), (0.0078f, 0.0100f), (0.0080f, 0.0118f), (0.0070f, 0.0126f), (0.0050f, 0.0120f)), 0, -0.0230f, top);
        m.Put(Knob(0.0050f, 0.0035f, Matter.NesRed, 0.0005f), 0, 0.0120f, top);
        foreach (var (x, y, r, c, t) in new[] { (0.0440f, -0.0040f, 0.0056f, Matter.PadBlue, "A"), (0.0345f, 0.0065f, 0.0056f, Matter.PadGreen, "B") })
        {
            m.Put(Knob(r, 0.0042f, c, 0.0004f), x, y, top);
            ink.Write(m, t, 0xF0F0F0, new(x, y, top + 0.0042f), X, Y, 0.0058f);
        }
        foreach (var (x, y) in new[] { (0.0560f, 0.0290f), (0.0560f, 0.0110f), (0.0470f, 0.0200f), (0.0650f, 0.0200f) }) m.Put(Knob(0.0042f, 0.0036f, Matter.PadYellow, 0.0004f), x, y, top);
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Block(Vector3.Zero, new(0.034f, 0.0070f, 0.0110f), 0.0030f, Matter.ButtonGrey, 2), Matrix4x4.CreateRotationZ(-s * 0.10f) * Move(s * 0.0480f, 0.0395f, 0));
        return new Mesh().Put(m, Mesh.Lying);
    }
}

/// <summary>The flat grey console with the round lid.</summary>
internal sealed class PlayStation : Kit
{
    public override string Id => "psx";
    public override Vector3 Box => new(0.142f, 0.125f, 0.0105f);
    public override BoxStyle Style => BoxStyle.Jewel;
    public override Matter Shell => Matter.Jewel;
    public override Matter Under => Matter.Ribbed;
    public override Matter Lining => Matter.CaseBlack;
    public override uint Band => 0x101012;
    public override Vector3 MediaSize => new(0.120f, 0.120f, 0.0014f);
    public override bool Blown => false;
    public override bool HasLid => true;
    public override bool Turns => true;

    private const float W = 0.270f, D = 0.188f, Roof = 0.0480f, Well = 0.0340f, LidZ = -0.012f, Hinge = -0.0860f;
    // It lies down on the spindle with its picture up.
    public override Pose Above => new(0, 0.1650f, 0.060f, -62);
    public override Pose? Between => new(0, 0.0620f, LidZ, -90);
    public override Pose Slot => new(0, 0.0410f, LidZ, -90);
    public override (Vector3 At, Vector3 To) Close => (new(0.10f, 1.00f, 0.56f), new(0.0f, 0.575f, -0.05f));
    public override Vector3 Button => new(-0.1040f, Roof, 0.0110f);

    public override Mesh Media(Ink ink) => new Mesh().Disc(0.0600f, 0.0075f, 0.0012f);

    internal override void Tray(Mesh body, float floor) => Holder(body, 0.0600f, floor, Hub, Lining);
    /// <summary>What holds a disc in its case.</summary>
    internal static void Holder(Mesh body, float radius, float floor, Vector2 at, Matter m)
    {
        body.Put(new Mesh().Turned(m, true, false, 48, (radius + 0.0015f, 0), (radius + 0.0015f, 0.0006f), (radius, 0.0006f), (radius - 0.0002f, 0.0002f)), at.X, at.Y, floor);
        body.Put(Knob(0.0070f, 0.0040f, m, 0.0006f), at.X, at.Y, floor);
    }

    public override IEnumerable<Part> Console(Ink ink)
    {
        var m = new Mesh();
        // One skin: up the sides, over the top to the round hole, and down into the well.
        Vector2[] Around(float inset)
        {
            var corners = Mesh.Round(W - 2 * inset, D - 2 * inset, 0.007f, 6);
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
        m.Put(new Mesh().Skin([(Around(0.004f), 0.004f), (Around(0.002f), 0.006f), (Around(0.002f), 0.0215f), (Around(0.004f), 0.0218f), (Around(0.004f), 0.0232f), (Around(0), 0.0235f), (Around(0), Roof - 0.0025f), (Around(0.0008f), Roof - 0.0008f), (Around(0.0025f), Roof), (Hole(0.0670f), Roof), (Hole(0.0655f), Roof - 0.0010f), (Hole(0.0640f), Well)],
            Matter.PsxGrey, true, true, r => r switch { 3 => Matter.Hole, >= 9 => Matter.PsxDark, _ => Matter.PsxGrey }), Mesh.Lying);
        // In the well: the spindle, and the eye on its rails.
        m.Put(new Mesh().Turned(Matter.PsxGrey, true, false, 36, (0.0150f, 0), (0.0150f, 0.0050f), (0.0140f, 0.0060f)), Lay(0, Well, LidZ));
        m.Put(new Mesh().Turned(Matter.ButtonGrey, true, false, 30, (0.0070f, 0), (0.0070f, 0.0085f), (0.0050f, 0.0100f)), Lay(0, Well, LidZ));
        m.Block(new(0.0200f, Well + 0.0004f, LidZ + 0.0300f), new(0.0300f, 0.0012f, 0.0380f), 0.0004f, Matter.Hole, 1);
        m.Block(new(0.0200f, Well + 0.0022f, LidZ + 0.0270f), new(0.0230f, 0.0030f, 0.0170f), 0.0008f, Matter.NesBlack, 1);
        m.Put(new Mesh().Turned(Matter.GbaGlass, true, false, 20, (0.0036f, 0), (0.0036f, 0.0010f), (0.0020f, 0.0018f)), Lay(0.0200f, Well + 0.0037f, LidZ + 0.0270f));
        // Vents at both sides.
        foreach (var s in new[] { -1, 1 }) for (var i = 0; i < 11; i++) m.Block(new(s * (W / 2 - 0.0002f), 0.0345f, -0.070f + i * 0.0115f), new(0.0010f, 0.0130f, 0.0050f), 0.0002f, Matter.Hole, 1);
        // Words beside the buttons.
        ink.Write(m, "POWER", 0x55555B, new(-0.1040f, Roof, 0.0800f), X, -Z, 0.0050f);
        ink.Write(m, "RESET", 0x55555B, new(-0.1040f, Roof, 0.0220f), X, -Z, 0.0045f);
        ink.Write(m, "OPEN", 0x55555B, new(0.1040f, Roof, 0.0800f), X, -Z, 0.0050f);
        foreach (var x in new[] { -0.1040f, 0.1040f }) m.Put(new Mesh().Turned(Matter.PsxDark, true, false, 40, (0.0142f, 0), (0.0142f, 0.0004f)), Lay(x, Roof, 0.0560f));
        // The front: two sockets, each below the slot of a memory card.
        foreach (var s in new[] { -1, 1 })
        {
            var x = s * 0.0420f;
            m.Block(new(x, 0.0355f, D / 2), new(0.0560f, 0.0150f, 0.0020f), 0.0008f, Matter.PsxDark, 1);
            m.Block(new(x, 0.0360f, D / 2 + 0.0004f), new(0.0460f, 0.0075f, 0.0020f), 0.0004f, Matter.Hole, 1);
            m.Put(new Mesh().Plate(Mesh.Round(0.0500f, 0.0125f, 0.0040f), 0.0040f, 0.0008f, Matter.PsxDark), x, 0.0140f, D / 2 - 0.0010f);
            m.Block(new(x, 0.0140f, D / 2 + 0.0004f), new(0.0400f, 0.0060f, 0.0014f), 0, Matter.Hole);
            for (var i = 0; i < 9; i++) m.Block(new(x + (i - 4) * 0.0040f + (i / 3 - 1) * 0.0012f, 0.0140f, D / 2 + 0.0008f), new(0.0010f, 0.0020f, 0.0010f), 0, Matter.Metal);
        }
        yield return new(m);
        yield return new(Knob(0.0125f, 0.0050f, Matter.PsxGrey, 0.0008f), a => Lay(-0.1040f, Roof - 0.0018f * a.On, 0.0560f));
        yield return new(Knob(0.0125f, 0.0050f, Matter.PsxGrey, 0.0008f), a => Lay(0.1040f, Roof - 0.0020f * a.Lid, 0.0560f));
        yield return new(Knob(0.0050f, 0.0030f, Matter.PsxDark, 0.0004f), a => Lay(-0.1040f, Roof - 0.0020f * a.Reset, 0.0110f));
        yield return new(Furniture.Light(0.0018f), _ => Lay(-0.1040f, Roof + 0.0002f, 0.0355f)) { Led = true };
        // The lid is round in front and straight at its hinge.
        var line = new List<Vector2>();
        for (var i = 0; i <= 48; i++) { var a = -MathF.PI + MathF.PI * i / 48; line.Add(new(0.0715f * MathF.Cos(a), Hinge - LidZ + 0.0715f * MathF.Sin(a))); }
        line.AddRange([new(0.0715f, -0.0040f), new(0.0660f, 0), new(-0.0660f, 0), new(-0.0715f, -0.0040f)]);
        var lid = new Mesh().Put(new Mesh().Plate([.. line], 0.0072f, 0.0022f, Matter.PsxGrey, 4), Mesh.Lying);
        var far = LidZ - Hinge;
        lid.Put(new Mesh().Turned(Matter.PsxGrey, true, false, 64, (0.0560f, 0), (0.0555f, 0.0008f), (0.0540f, 0.0010f), (0.0530f, 0.0004f)), Lay(0, 0.0035f, far));
        ink.Draw(lid, 200, 200, d =>
        {
            foreach (var (x, y, c, n) in new[] { (100d, 42d, 0x2F9E7Du, 0), (158d, 100d, 0xC8413Bu, 1), (100d, 158d, 0x5B78C0u, 2), (42d, 100d, 0xC07AA8u, 3) })
            {
                var pen = new System.Windows.Media.Pen(Ink.Solid(c), 9);
                if (n == 1) d.DrawEllipse(null, pen, new(x, y), 22, 22);
                else if (n == 2) { d.DrawLine(pen, new(x - 19, y - 19), new(x + 19, y + 19)); d.DrawLine(pen, new(x + 19, y - 19), new(x - 19, y + 19)); }
                else if (n == 3) d.DrawRectangle(null, pen, new System.Windows.Rect(x - 20, y - 20, 40, 40));
                else { d.DrawLine(pen, new(x - 22, y + 18), new(x + 22, y + 18)); d.DrawLine(pen, new(x + 22, y + 18), new(x, y - 20)); d.DrawLine(pen, new(x, y - 20), new(x - 22, y + 18)); }
            }
        }, new(0, 0.0041f, far), X, -Z, 0.0400f);
        lid.Put(new Mesh().Turned(Matter.PsxDark, true, false, 30, (0.0150f, 0), (0.0150f, 0.0014f), (0.0130f, 0.0018f)), Matrix4x4.CreateRotationX(MathF.PI / 2) * Move(0, -0.0036f, far));
        yield return new(lid, a => Matrix4x4.CreateRotationX(-1.22f * a.Lid) * Move(0, Roof + 0.0040f, Hinge));
        foreach (var part in Wired(Pad(ink, Matter.PsxGrey, Matter.PsxDark, 0x55555B, false), -0.22f, new(0.268f, 0.0150f, 0.075f), W / 2, new(0.0420f, 0.0140f, D / 2 + 0.003f))) yield return part;
        yield return new(new Mesh().Put(new Mesh().Plate(Mesh.Round(0.0400f, 0.0110f, 0.0030f), 0.0200f, 0.0020f, Matter.PsxDark), 0.0420f, 0.0140f, D / 2 + 0.0100f));
    }

    /// <summary>Its controller with two handles, and a sign on each of the four buttons.</summary>
    /// <param name="sticks">With the two sticks of the later ones.</param>
    internal static Mesh Pad(Ink ink, Matter shell, Matter dark, uint words, bool sticks)
    {
        Vector2[] half = [.. sticks ? new Vector2[] { new(0.0090f, -0.0270f), new(0.0330f, -0.0335f) } : [], .. new Vector2[] { new(sticks ? 0.0450f : 0.0220f, sticks ? -0.0330f : -0.0170f), new(sticks ? 0.0490f : 0.0400f, sticks ? -0.0380f : -0.0230f), new(0.0560f, -0.0560f), new(0.0700f, -0.0580f), new(0.0760f, -0.0470f), new(0.0700f, 0.0160f), new(0.0560f, 0.0310f), new(0.0300f, 0.0290f), new(0.0200f, 0.0230f) }];
        Vector2[] line = [.. half, .. half.Reverse().Select(p => new Vector2(-p.X, p.Y))];
        var m = new Mesh().Plate(Soften(line, 0.014f, 5), 0.0250f, 0.0085f, shell, 5);
        const float top = 0.0124f;
        foreach (var s in new[] { -1, 1 })
        {
            m.Put(new Mesh().Turned(shell, true, false, 40, (0.0230f, 0), (0.0228f, 0.0012f), (0.0215f, 0.0016f)), s * 0.0470f, 0.0040f, top);
            foreach (var up in new[] { 0, 1 }) m.Block(new(s * 0.0470f, 0.0300f, -0.0045f + up * 0.0085f), new(0.0230f, 0.0080f, 0.0068f), 0.0022f, dark, 2);
        }
        // Four keys that point to their middle.
        for (var i = 0; i < 4; i++)
        {
            var key = new Mesh().Plate(Soften([new(0.0034f, 0), new(0.0074f, 0.0040f), new(0.0074f, 0.0130f), new(-0.0074f, 0.0130f), new(-0.0074f, 0.0040f), new(-0.0034f, 0)], 0.0010f), 0.0044f, 0.0012f, dark);
            m.Put(key, Move(0, 0.0036f, 0) * Matrix4x4.CreateRotationZ(i * MathF.PI / 2) * Move(-0.0470f, 0.0040f, top + 0.0028f));
        }
        foreach (var (x, y, t, c) in new[] { (0f, 0.0125f, "△", 0x4FC09Au), (0.0125f, 0f, "○", 0xE06A60u), (0f, -0.0125f, "✕", 0x8FA6E0u), (-0.0125f, 0f, "□", 0xDA9AC4u) })
        {
            m.Put(Knob(0.0056f, 0.0045f, Matter.ButtonGrey, 0.0003f), 0.0470f + x, 0.0040f + y, top + 0.0012f);
            ink.Write(m, t, c, new(0.0470f + x, 0.0040f + y, top + 0.0058f), X, Y, 0.0080f, true, "Segoe UI Symbol");
        }
        foreach (var s in new[] { -1, 1 }) m.Block(new(s * 0.0090f, -0.0020f, top + 0.0006f), new(0.0080f, 0.0036f, 0.0024f), 0.0010f, dark, 1);
        ink.Write(m, "SELECT", words, new(-0.0090f, 0.0044f, top), X, Y, 0.0034f);
        ink.Write(m, "START", words, new(0.0090f, 0.0044f, top), X, Y, 0.0034f);
        foreach (var s in sticks ? new[] { -1, 1 } : [])
        {
            m.Put(new Mesh().Turned(dark, true, false, 40, (0.0135f, 0), (0.0135f, 0.0012f), (0.0118f, 0.0018f), (0.0100f, 0.0006f)), s * 0.0255f, -0.0190f, top);
            m.Put(new Mesh().Turned(Matter.Rubber, true, false, 28, (0.0042f, 0), (0.0042f, 0.0085f), (0.0080f, 0.0094f), (0.0084f, 0.0110f), (0.0072f, 0.0119f), (0.0050f, 0.0114f)), s * 0.0255f, -0.0190f, top);
        }
        return new Mesh().Put(m, Mesh.Lying);
    }
}
