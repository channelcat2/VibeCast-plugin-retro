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
        Rear(m, ink, t, 0.0040f, 0.0640f, 0.0310f, new(0.0420f, -0.0200f));
        return m;
    }

    private const float W = 0.260f, D = 0.190f;
    /// <summary>How high the shell is from the left to the right: a hump between two shoulders.</summary>
    private static float High(float x) => 0.0440f + 0.0270f * Ease.Soft(1 - (Math.Abs(x) - 0.066f) / 0.052f);
    /// <summary>It slopes down to whoever plays.</summary>
    public override Vector3 Button => new(0.0600f, Top(0.0600f, 0.0480f), 0.0480f);

    private static float Slope(float z) => 1 - 0.20f * Ease.Soft(z, -0.005f, D / 2);
    private static float Top(float x, float z) => High(x) * Slope(z);
    /// <summary>The front is bent.</summary>
    private static float Front(float x) => D / 2 + 0.0200f * (1 - x * x / (W * W / 4));
    private const float PortY = 0.0255f;
    private static float Port(int s) => (s < 2 ? -1 : 1) * (s is 0 or 3 ? 0.0680f : 0.0390f);

    public override IEnumerable<Part> Console(Ink ink)
    {
        // Seen from above: a wide body whose front is a bow, and a round foot at each corner that comes out of it.
        var plan = new List<Vector2>();
        for (var i = 0; i <= 24; i++) { var x = 0.1280f * (1 - i / 12f); plan.Add(new(x, D / 2)); }
        for (var i = 0; i <= 24; i++) { var x = -0.1280f * (1 - i / 12f); plan.Add(new(x, -Front(x))); }
        var shell = Clay.Loaf(Soften([.. plan], 0.0060f, 4), _ => 0.0080f, q => Top(q.X, -q.Y), 0.0110f, 0.0060f);
        Form Foot(float z, float r, float high) => Clay.Loaf(Clay.Ring(r, 0.1070f, -z), _ => 0.0010f, q => high - 0.10f * (Math.Abs(q.X) - 0.1060f), 0.0130f, 0.0040f);
        var form = Clay.Twice(Clay.Join(0.0200f, shell, Foot(0.0740f, 0.0275f, 0.0400f), Foot(-0.0700f, 0.0260f, 0.0420f)));
        var m = new Mesh().Put(Clay.Cast(form, new(-0.140f, -0.122f, -0.003f), new(0.140f, 0.103f, 0.080f), 0.0019f, Matter.N64Shell), Mesh.Lying);
        Matrix4x4 On(float x, float z, float lift = 0) => Clay.On(form, x, -z, lift) * Mesh.Lying;
        // The slot, with its two flaps a little below, and rows of vents before and behind it.
        var up = Top(0, -0.030f);
        m.Block(new(0, up - 0.0002f, -0.030f), new(0.1260f, 0.0022f, 0.0280f), 0.0008f, Matter.GenGloss, 1);
        m.Block(new(0, up + 0.0005f, -0.030f), new(0.1190f, 0.0014f, 0.0222f), 0, Matter.Hole);
        foreach (var z in new[] { -0.0354f, -0.0246f }) m.Block(new(0, up + 0.0002f, z), new(0.1160f, 0.0024f, 0.0098f), 0.0008f, Matter.N64Shell, 1);
        for (var i = 0; i < 19; i++) foreach (var (z, deep) in new[] { (-0.0110f, 0.0065f), (-0.0620f, 0.0240f) }) m.Put(new Mesh().Block(Vector3.Zero, new(0.0034f, deep, 0.0006f), 0, Matter.Hole), On(-0.0567f + i * 0.0063f, z));
        // The cover over the memory with its grip, and the hollows of the two switches.
        m.Put(new Mesh().Plate(Mesh.Round(0.0620f, 0.0420f, 0.0060f), 0.0006f, 0.0001f, Matter.Hole), On(0, 0.0420f));
        m.Put(new Mesh().Plate(Mesh.Round(0.0608f, 0.0408f, 0.0054f), 0.0018f, 0.0008f, Matter.N64Shell), On(0, 0.0420f));
        m.Put(new Mesh().Plate(Mesh.Round(0.0200f, 0.0070f, 0.0030f), 0.0004f, 0, Matter.Hole, 1), On(0, 0.0290f, 0.0008f));
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Plate(Mesh.Round(0.0220f, 0.0330f, 0.0105f), 0.0010f, 0.0005f, Matter.GenGloss), On(s * 0.0600f, 0.0480f));
        void Say(string t, float x, float z) => m.Put(new Mesh().Put(Word(ink, t, 0xC9C9CE, 0.0042f)), On(x, z, 0.0002f));
        Say("POWER", -0.0600f, 0.0700f);
        Say("RESET", 0.0600f, 0.0700f);
        // Two sockets at each side of a shining plate in the bent front.
        Matrix4x4 Before(float x, float y, float lift = 0) => Move(0, 0, lift) * Matrix4x4.CreateRotationY(MathF.Atan(2 * 0.0200f * x / (W * W / 4))) * Move(x, y, Front(x));
        for (var s = 0; s < 4; s++)
        {
            var at = Before(Port(s), PortY);
            m.Put(new Mesh().Turned(Matter.N64Grey, true, false, 48, (0.0138f, -0.0030f), (0.0136f, 0.0010f), (0.0126f, 0.0016f), (0.0116f, 0.0014f)), at);
            Vector2[] mouth = Soften([new(0.0092f, 0.0062f), new(-0.0092f, 0.0062f), new(-0.0092f, -0.0022f), new(-0.0050f, -0.0070f), new(0.0050f, -0.0070f), new(0.0092f, -0.0022f)], 0.0040f, 5);
            m.Put(new Mesh().Plate(mouth, 0.0006f, 0.0001f, Matter.Hole), Move(0, 0, 0.0015f) * at);
            for (var i = -1; i <= 1; i++) m.Put(new Mesh().Turned(Matter.Metal, true, false, 12, (0.0013f, 0.0017f), (0.0013f, 0.0024f)), Move(i * 0.0052f, 0, 0) * at);
        }
        var plate = new Mesh().Plate(Mesh.Round(0.0480f, 0.0250f, 0.0050f), 0.0030f, 0.0010f, Matter.Piano);
        ink.Write(plate, "NINTENDO 64", 0xC9CBD4, new(0, 0, 0.0016f), X, Y, 0.0056f, true, "Arial", true);
        for (var i = 0; i < 4; i++) plate.Block(new(-0.0135f + i * 0.0090f, -0.0072f, 0.0015f), new(0.0080f, 0.0016f, 0.0004f), 0, new[] { Matter.PadGreen, Matter.PadBlue, Matter.NesRed, Matter.PadYellow }[i]);
        m.Put(plate, Before(0, PortY + 0.0040f, 0.0004f));
        yield return new(m);
        var slide = new Mesh().Plate(Mesh.Round(0.0160f, 0.0150f, 0.0060f), 0.0070f, 0.0026f, Matter.N64Shell);
        for (var i = 0; i < 3; i++) slide.Block(new(0, -0.0032f + i * 0.0032f, 0.0036f), new(0.0100f, 0.0010f, 0.0008f), 0.0003f, Matter.N64Shell, 1);
        yield return new(slide, a => On(-0.0600f, 0.0540f - 0.0110f * a.On, 0.0010f));
        yield return new(new Mesh().Plate(Mesh.Round(0.0180f, 0.0280f, 0.0085f), 0.0070f, 0.0022f, Matter.N64Shell), a => On(0.0600f, 0.0480f, 0.0006f - 0.0024f * a.Reset));
        yield return new(Furniture.Light(0.0017f), _ => Before(0, 0.0125f, 0.0002f)) { Led = true };
        foreach (var part in Wired(Grips.Trident(ink), -0.24f, new(0.270f, 0.0250f, 0.078f), W / 2 + 0.004f, new(Port(3), PortY, Front(Port(3)) + 0.004f))) yield return part;
        yield return new(new Mesh().Put(new Mesh().Plate(Mesh.Round(0.0190f, 0.0135f, 0.0058f), 0.0220f, 0.0028f, Matter.N64Grey), Port(3), PortY, Front(Port(3)) + 0.012f));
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

    public override Mesh Media(Ink ink) => new Mesh().Disc(0.0600f, 0.0075f, 0.0012f, Matter.DiscBack);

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
        const float f = D / 2;
        // One skin: up the sides, over the top to the round hole, and down into the well.
        Vector2[] Around(float inset) => Dense(Mesh.Round(W - 2 * inset, D - 2 * inset, 0.0050f, 6));
        var middle = new Vector2(0, -LidZ);
        Vector2[] Hole(float r) => [.. Around(0).Select(p => middle + Vector2.Normalize(p - middle) * r)];
        m.Put(new Mesh().Skin([(Around(0.0045f), 0.0040f), (Around(0.0030f), 0.0055f), (Around(0.0030f), 0.0240f), (Around(0.0042f), 0.0243f), (Around(0.0042f), 0.0254f), (Around(0), 0.0257f), (Around(0), Roof - 0.0024f), (Around(0.0007f), Roof - 0.0007f), (Around(0.0024f), Roof), (Hole(0.0670f), Roof), (Hole(0.0655f), Roof - 0.0010f), (Hole(0.0640f), Well)],
            Matter.PsxGrey, true, true, r => r switch { 3 => Matter.Hole, >= 9 => Matter.PsxDark, _ => Matter.PsxGrey }), Mesh.Lying);
        foreach (var (x, z) in new[] { (-1, -1), (-1, 1), (1, -1), (1, 1) }) m.Put(new Mesh().Turned(Matter.Rubber, true, true, 20, (0.0080f, 0), (0.0080f, 0.0045f)), Lay(x * 0.1150f, 0, z * 0.0750f));
        // In the well: the spindle, and the eye on its rails.
        m.Put(new Mesh().Turned(Matter.PsxGrey, true, false, 36, (0.0150f, 0), (0.0150f, 0.0050f), (0.0140f, 0.0060f)), Lay(0, Well, LidZ));
        m.Put(new Mesh().Turned(Matter.ButtonGrey, true, false, 30, (0.0070f, 0), (0.0070f, 0.0085f), (0.0050f, 0.0100f)), Lay(0, Well, LidZ));
        m.Block(new(0.0200f, Well + 0.0004f, LidZ + 0.0300f), new(0.0300f, 0.0012f, 0.0380f), 0.0004f, Matter.Hole, 1);
        m.Block(new(0.0200f, Well + 0.0022f, LidZ + 0.0270f), new(0.0230f, 0.0030f, 0.0170f), 0.0008f, Matter.NesBlack, 1);
        m.Put(new Mesh().Turned(Matter.GbaGlass, true, false, 20, (0.0036f, 0), (0.0036f, 0.0010f), (0.0020f, 0.0018f)), Lay(0.0200f, Well + 0.0037f, LidZ + 0.0270f));
        // Upright ribs all along both sides, from the seam to the roof.
        foreach (var s in new[] { -1, 1 }) for (var i = 0; i < 26; i++) m.Block(new(s * (W / 2 + 0.0002f), 0.0355f, -0.0810f + i * 0.0064f), new(0.0022f, 0.0190f, 0.0036f), 0.0007f, Matter.PsxGrey, 1);
        foreach (var s in new[] { -1, 1 }) for (var i = 0; i < 26; i++) m.Block(new(s * (W / 2 - 0.0028f), 0.0145f, -0.0810f + i * 0.0064f), new(0.0022f, 0.0140f, 0.0036f), 0.0007f, Matter.PsxGrey, 1);
        // Two seams run from the lid to the back.
        foreach (var s in new[] { -1, 1 }) m.Block(new(s * 0.0740f, Roof, -0.0520f), new(0.0012f, 0.0006f, 0.0800f), 0, Matter.Hole);
        m.Put(new Mesh().Turned(Matter.PsxGrey, false, false, 96, (0.0755f, 0), (0.0750f, 0.0008f), (0.0738f, 0.0008f), (0.0732f, 0.0001f)), Lay(0, Roof, LidZ));
        // Hollows for the buttons.
        foreach (var x in new[] { -0.1040f, 0.1040f }) m.Put(new Mesh().Turned(Matter.Hole, true, false, 48, (0.0147f, 0), (0.0147f, 0.0002f)), Lay(x, Roof, 0.0560f));
        m.Put(new Mesh().Turned(Matter.Hole, true, false, 32, (0.0066f, 0), (0.0066f, 0.0002f)), Lay(-0.1040f, Roof, 0.0110f));
        ink.Write(m, "RESET", 0x5C5C62, new(-0.1040f, Roof, 0.0225f), X, -Z, 0.0038f);
        // The front: a lower field with two sockets, each below the slot of a memory card.
        foreach (var s in new[] { -1, 1 })
        {
            var x = s * 0.0420f;
            m.Block(new(x, 0.0230f, f - 0.0010f), new(0.0620f, 0.0330f, 0.0024f), 0.0010f, Matter.PsxGrey, 2);
            m.Block(new(x, 0.0320f, f + 0.0004f), new(0.0540f, 0.0116f, 0.0012f), 0.0004f, Matter.PsxDark, 1);
            m.Block(new(x, 0.0315f, f + 0.0007f), new(0.0470f, 0.0066f, 0.0010f), 0, Matter.Hole);
            m.Block(new(x, 0.0302f, f + 0.0010f), new(0.0470f, 0.0010f, 0.0012f), 0, Matter.PsxDark);
            Sockets(m, x, 0.0150f, f - 0.0004f, Matter.PsxDark);
            ink.Write(m, s < 0 ? "1" : "2", 0x44444A, new(x, 0.0432f, f), X, Y, 0.0048f);
            ink.Write(m, "MEMORY CARD", 0x9A9AA0, new(x, 0.0366f, f + 0.0010f), X, Y, 0.0026f);
        }
        yield return new(m);
        Mesh Round(string word, uint colour)
        {
            var key = new Mesh().Turned(Matter.PsxGrey, true, false, 56, (0.0140f, 0), (0.0140f, 0.0024f), (0.0136f, 0.0031f), (0.0124f, 0.0034f), (0.0090f, 0.0029f), (0.0002f, 0.0027f));
            ink.Write(key, word, colour, new(0, 0, 0.0030f), X, Y, 0.0050f);
            return key;
        }
        yield return new(Round("POWER", 0x2F8F80), a => Lay(-0.1040f, Roof - 0.0018f * a.On, 0.0560f));
        yield return new(Round("OPEN", 0x3E6FB4), a => Lay(0.1040f, Roof - 0.0020f * a.Lid, 0.0560f));
        yield return new(Knob(0.0060f, 0.0026f, Matter.PsxGrey, 0.0004f), a => Lay(-0.1040f, Roof - 0.0020f * a.Reset, 0.0110f));
        yield return new(Furniture.Light(0.0016f, Matter.LedGreen), _ => Lay(-0.1040f, Roof + 0.0001f, 0.0365f)) { Led = true };
        // The lid is round in front and straight at its hinge.
        var line = new List<Vector2>();
        for (var i = 0; i <= 72; i++) { var a = -MathF.PI + MathF.PI * i / 72; line.Add(new(0.0725f * MathF.Cos(a), Hinge - LidZ + 0.0725f * MathF.Sin(a))); }
        line.AddRange([new(0.0725f, -0.0040f), new(0.0670f, 0), new(-0.0670f, 0), new(-0.0725f, -0.0040f)]);
        var lid = new Mesh().Put(new Mesh().Plate([.. line], 0.0072f, 0.0020f, Matter.PsxGrey, 4), Mesh.Lying);
        var far = LidZ - Hinge;
        // The four signs, near the front of the lid.
        ink.Draw(lid, 260, 70, d => { for (var i = 0; i < 4; i++) Grips.Sign(d, i, new[] { 0x2F9E7Du, 0xC8413Bu, 0x4A6CC0u, 0xC06AA4u }[i], 35 + i * 63, 35, 19, 7); }, new(0, 0.0037f, far + 0.0440f), X, -Z, 0.0100f);
        lid.Put(new Mesh().Turned(Matter.PsxDark, true, false, 30, (0.0150f, 0), (0.0150f, 0.0014f), (0.0130f, 0.0018f)), Matrix4x4.CreateRotationX(MathF.PI / 2) * Move(0, -0.0036f, far));
        yield return new(lid, a => Matrix4x4.CreateRotationX(-1.22f * a.Lid) * Move(0, Roof + 0.0040f, Hinge));
        foreach (var part in Wired(Grips.Shock(ink, Matter.PsxGrey, Matter.PsxKey, Matter.PsxKey, 0x55555B, false), -0.22f, new(0.268f, 0.0170f, 0.075f), W / 2, new(0.0420f, 0.0150f, f + 0.003f))) yield return part;
        yield return new(new Mesh().Put(new Mesh().Plate(Mesh.Round(0.0420f, 0.0110f, 0.0030f), 0.0200f, 0.0026f, Matter.PsxGrey), 0.0420f, 0.0150f, f + 0.0100f));
    }
}
