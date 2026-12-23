using System.Numerics;

namespace VibeCast.Retro.Room.Kits;

/// <summary>The dark console on four feet, with the hump that takes the cartridge.</summary>
internal sealed class Nintendo64 : Kit
{
    public override string Id => "n64";
    public override Vector3 Box => new(0.178f, 0.127f, 0.030f);
    public override BoxStyle Style => BoxStyle.End;
    public override uint Band => 0xA8201F;
    public override Vector3 MediaSize => new(0.116f, 0.0777f, 0.0190f);
    public override float Sticker => 56.8f / 64.0f;
    public override Pose Slot => new(0, 0.0903f, -0.030f);
    public override Pose Above => new(0, 0.1750f, -0.030f);

    public override string[] Forms => ["", "pair"];
    public override Mesh Media(Ink ink, string form, bool near) => Carts.N64(ink, near, form == "pair");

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

    public override Mesh Media(Ink ink, string form, bool near) => new Mesh().Disc(0.0600f, 0.0075f, 0.0012f, Matter.DiscBack);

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

/// <summary>The long flat black one with round sides. It draws the disc in through a slot, and its controller has a screen in it.</summary>
internal sealed class WiiUKit : Kit
{
    public override string Id => WiiU.Id;
    public override Vector3 Box => new(0.130f, 0.184f, 0.0145f);
    public override BoxStyle Style => BoxStyle.Keep;
    public override Matter Shell => Matter.WiiUCase;
    public override Matter Under => Matter.WiiUCase;
    public override uint Band => 0x0E8CC0;
    public override Vector3 MediaSize => new(0.120f, 0.120f, 0.0014f);
    public override bool Blown => false;
    public override bool HasReset => false;

    private const float W = 0.172f, D = 0.2685f, H = 0.0460f, Foot = 0.0020f, f = D / 2, SlotX = 0.0060f, SlotY = Foot + 0.0330f, ButtonsX = -0.0700f;
    /// <summary>It is longer than the others, so it stands a little further back.</summary>
    public override Pose At => new(0, Plan.TableY, -0.060f);
    public override Pose Above => new(SlotX, 0.1500f, f + 0.1500f, -62);
    public override Pose? Between => new(SlotX, SlotY, f + 0.0640f, -90);
    public override Pose Slot => new(SlotX, SlotY, f - 0.0640f, -90);
    public override (Vector3 At, Vector3 To) Close => (new(0.10f, 0.92f, 0.70f), new(0.005f, 0.560f, 0.04f));
    public override Vector3 Button => new(ButtonsX, Foot + 0.0135f, f);

    public override Mesh Media(Ink ink, string form, bool near) => new Mesh().Disc(0.0600f, 0.0075f, 0.0012f);
    internal override void Tray(Mesh body, float floor) => PlayStation.Holder(body, 0.0600f, floor, Hub, Lining);

    public override IEnumerable<Part> Console(Ink ink)
    {
        var m = new Mesh();
        void Fill(float x0, float x1, float y0, float y1, float z0, float z1, Matter c, float r = 0, int steps = 1) => m.Block(new((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new(x1 - x0, y1 - y0, z1 - z0), r, c, steps);
        const float right = W / 2, roof = Foot + H, middle = Foot + H / 2;
        foreach (var (x, z) in new[] { (-1, -1), (-1, 1), (1, -1), (1, 1) }) m.Block(new(x * 0.0600f, 0.0012f, z * 0.1080f), new(0.0140f, 0.0024f, 0.0140f), 0.0006f, Matter.Rubber, 1);
        // Seen from the front its sides are round. The face is a piece of its own, with a seam behind it.
        var line = Mesh.Round(W, H, 0.0170f, 10);
        m.Put(new Mesh().Plate(line, D - 0.0200f, 0.0010f, Matter.Piano, 1), 0, middle, -0.0090f);
        m.Put(new Mesh().Plate(Inset(line, 0.0006f), 0.0060f, 0.0004f, Matter.Hole, 1), 0, middle, f - 0.0180f);
        m.Put(new Mesh().Plate(line, 0.0176f, 0.0022f, Matter.Piano, 4), 0, middle, f - 0.0088f);
        // The slot, and the flap over the sockets for sticks and cards.
        m.Put(new Mesh().Plate(Mesh.Round(0.1300f, 0.0056f, 0.0027f), 0.0010f, 0.0003f, Matter.NesBlack), SlotX, SlotY, f - 0.0002f);
        m.Put(new Mesh().Plate(Mesh.Round(0.1266f, 0.0034f, 0.0016f), 0.0010f, 0.0001f, Matter.Hole), SlotX, SlotY, f);
        m.Put(new Mesh().Plate(Mesh.Round(0.0826f, 0.0146f, 0.0026f), 0.0010f, 0.0001f, Matter.Hole), 0.0140f, Foot + 0.0140f, f - 0.0004f);
        m.Put(new Mesh().Plate(Mesh.Round(0.0818f, 0.0138f, 0.0023f), 0.0012f, 0.0004f, Matter.Piano), 0.0140f, Foot + 0.0140f, f - 0.0002f);
        Fill(0.0070f, 0.0210f, Foot + 0.0202f, Foot + 0.0209f, f - 0.0002f, f + 0.0005f, Matter.Hole);
        // The red button that finds controllers.
        m.Put(new Mesh().Turned(Matter.Hole, true, false, 24, (0.0028f, 0), (0.0028f, 0.0002f)), -0.0360f, Foot + 0.0140f, f);
        m.Put(new Mesh().Turned(Matter.NesRed, true, false, 24, (0.0019f, 0), (0.0018f, 0.0005f), (0.0002f, 0.0006f)), -0.0360f, Foot + 0.0140f, f);
        foreach (var (text, x, y) in new[] { ("SYNC", -0.0360f, 0.0074f), ("POWER", ButtonsX, 0.0062f), ("DISC", ButtonsX, 0.0397f), ("EJECT", ButtonsX, 0.0294f) }) ink.Write(m, text, 0xB6B8C0, new(x, Foot + y, f), X, Y, 0.0024f);
        ink.Write(m, "Wii U", 0xAEB0B8, new(0.0700f, Foot + 0.0110f, f), X, Y, 0.0062f, true, "Bahnschrift");
        // Its fan breathes through the right side and the edge of the roof.
        for (var i = 0; i < 10; i++)
        {
            Fill(right - 0.0004f, right + 0.0003f, Foot + 0.0160f, Foot + 0.0195f, 0.0100f - i * 0.0062f, 0.0148f - i * 0.0062f, Matter.Hole);
            Fill(right - 0.0004f, right + 0.0003f, Foot + 0.0215f, Foot + 0.0250f, 0.0100f - i * 0.0062f, 0.0148f - i * 0.0062f, Matter.Hole);
            Fill(right - 0.0004f, right + 0.0003f, Foot + 0.0270f, Foot + 0.0305f, 0.0100f - i * 0.0062f, 0.0148f - i * 0.0062f, Matter.Hole);
        }
        for (var i = 0; i < 6; i++) foreach (var x in new[] { 0.0610f, 0.0655f }) Fill(x, x + 0.0030f, roof - 0.0002f, roof + 0.0002f, -0.0060f - i * 0.0090f, 0.0010f - i * 0.0090f, Matter.Hole);
        yield return new(m);
        // Two buttons at the left, one over the other: a flat one for the disc, and a round one for power with its lamp above.
        var eject = new Mesh().Plate(Mesh.Round(0.0100f, 0.0052f, 0.0020f), 0.0010f, 0.0004f, Matter.NesBlack);
        ink.Draw(eject, 100, 100, d => { d.DrawGeometry(Ink.Solid(0xC6C8D0), null, System.Windows.Media.Geometry.Parse("M50 16L86 58H14ZM14 68H86V82H14Z")); }, new(0, 0, 0.0006f), X, Y, 0.0034f);
        yield return new(eject, a => Move(ButtonsX, Foot + 0.0345f, f + 0.0002f - 0.0004f * Ease.Clamp(4 * a.Lid * (1 - a.Lid))));
        var power = Knob(0.0046f, 0.0010f, Matter.NesBlack);
        ink.Draw(power, 100, 100, d =>
        {
            var pen = new System.Windows.Media.Pen(Ink.Solid(0xC6C8D0), 9);
            d.DrawEllipse(null, pen, new(50, 54), 30, 30);
            d.DrawLine(new System.Windows.Media.Pen(Ink.Solid(0x28282C), 28), new(50, 30), new(50, 14));
            d.DrawLine(pen, new(50, 12), new(50, 48));
        }, new(0, 0, 0.0012f), X, Y, 0.0050f);
        yield return new(power, a => Move(ButtonsX, Foot + 0.0135f, f - 0.0006f * a.On));
        yield return new(Furniture.Light(0.0009f, Matter.GlowBlue), _ => Move(ButtonsX, Foot + 0.0205f, f + 0.0002f)) { Led = true };
        // Its controller has no cable.
        yield return new(Grips.Slate(ink), _ => Matrix4x4.CreateRotationY(-0.16f) * Move(0.262f, 0.0140f, 0.105f)) { Pad = true };
    }
}
