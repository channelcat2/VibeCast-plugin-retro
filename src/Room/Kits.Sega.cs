using System.Numerics;

namespace VibeCast.Retro.Room.Kits;

/// <summary>The black console with the ring.</summary>
internal sealed class Genesis : Kit
{
    public override string Id => "genesis";
    public override Vector3 Box => new(0.127f, 0.178f, 0.026f);
    public override BoxStyle Style => BoxStyle.Clam;
    public override bool Tab => true;
    public override bool Sideways => true;
    public override string? Molded => "SEGA ENTERPRISES, LTD.";
    public override Matter Shell => Matter.CaseBlack;
    public override uint Band => 0x101012;
    public override Vector3 MediaSize => new(0.103f, 0.076f, 0.0170f);
    public override float Sticker => 0.0732f / 0.0600f;
    private const float DiscX = 0.0300f, DiscZ = -0.0050f;
    public override Pose Slot => new(DiscX, 0.0820f, DiscZ - 0.0100f);
    public override Pose Above => new(DiscX, 0.1680f, DiscZ - 0.0100f);
    public override Vector3 Button => new(-0.0900f, 0.0536f, 0.0610f);

    public override Mesh Media(Ink ink)
    {
        const float w = 0.103f, h = 0.076f, t = 0.0170f;
        // Its upper edge is a wide arc, and its shoulders are round.
        var line = new List<Vector2> { new(w / 2 - 0.004f, -h / 2), new(w / 2 - 0.004f, -h / 2 + 0.018f), new(w / 2, -h / 2 + 0.021f), new(w / 2, h / 2 - 0.016f) };
        for (var i = 0; i <= 14; i++) { var u = 1 - i / 7f; line.Add(new(u * (w / 2 - 0.006f), h / 2 - 0.0075f * u * u)); }
        line.AddRange([new(-w / 2, h / 2 - 0.016f), new(-w / 2, -h / 2 + 0.021f), new(-w / 2 + 0.004f, -h / 2 + 0.018f), new(-w / 2 + 0.004f, -h / 2)]);
        var m = Husk(Soften([.. line], 0.0022f, 2), t, 0.0024f, Matter.GenBlack, 0.082f, 0.0090f, -h / 2);
        // The sticker goes over the upper edge, which is bent.
        var sticker = new List<Vector2> { new(0.0344f, -0.0245f), new(0.0366f, -0.0223f) };
        for (var i = 0; i <= 12; i++) { var x = 0.0366f * (1 - i / 6f); sticker.Add(new(x, h / 2 - 0.0025f - 0.0075f * MathF.Pow(x / (w / 2 - 0.006f), 2))); }
        sticker.AddRange([new(-0.0366f, -0.0223f), new(-0.0344f, -0.0245f)]);
        m.Fill([.. sticker], t / 2 + 0.0002f, true, Matter.Label);
        Contacts(m, 0.078f, 0.0085f, -h / 2 - 0.0004f, 32);
        Rear(m, ink, t, 0.0040f, 0.0600f, 0.0300f, new(0.0380f, -0.0200f));
        return m;
    }

    public override IEnumerable<Part> Console(Ink ink)
    {
        const float w = 0.280f, d = 0.212f, f = d / 2, side = -0.1030f;
        var m = new Mesh();
        void Fill(float x0, float x1, float y0, float y1, float z0, float z1, Matter c, float r = 0.0014f, int steps = 2) => m.Block(new((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new(x1 - x0, y1 - y0, z1 - z0), r, c, steps);
        Mesh Shell(float ww, float dd, float r, Matter c, float x, float z, params (float In, float Y)[] up) => new Mesh().Put(new Mesh().Skin([.. up.Select(u => (Mesh.Round(ww - 2 * u.In, dd - 2 * u.In, Math.Max(0.0006f, r - u.In * 0.5f), 7, x, -z), u.Y))], c, true, true), Mesh.Lying);
        m.Put(Shell(w, d, 0.0080f, Matter.MattBlack, 0, 0, (0.0060f, 0.0030f), (0.0035f, 0.0050f), (0.0010f, 0.0225f)));
        m.Put(Shell(w - 0.004f, d - 0.004f, 0.0080f, Matter.Hole, 0, 0, (0, 0.0220f), (0, 0.0252f)));
        m.Put(Shell(w, d, 0.0080f, Matter.MattBlack, 0, 0, (0, 0.0245f), (0.0010f, 0.0400f), (0.0060f, 0.0500f), (0.0085f, 0.0520f)));
        foreach (var (x, z) in new[] { (-1, -1), (-1, 1), (1, -1), (1, 1) }) m.Put(new Mesh().Turned(Matter.Rubber, true, true, 20, (0.0080f, 0), (0.0080f, 0.0045f)), Lay(x * 0.1150f, 0, z * 0.0800f));
        // Ribs behind at the left.
        for (var i = 0; i < 13; i++) Fill(side - 0.0250f, side + 0.0220f, 0.0510f, 0.0545f, -0.0940f + i * 0.0066f, -0.0904f + i * 0.0066f, Matter.MattBlack, 0.0009f, 1);
        // The round part: a wide dish with a shining step, a ring around its middle, and the slot.
        void Turned(Matter c, params (float, float)[] line) => m.Put(new Mesh().Turned(c, true, false, 96, line), Lay(DiscX, 0, DiscZ));
        Turned(Matter.MattBlack, (0.0960f, 0.0500f), (0.0950f, 0.0545f), (0.0925f, 0.0560f));
        Turned(Matter.GenGloss, (0.0905f, 0.0555f), (0.0900f, 0.0580f), (0.0880f, 0.0592f), (0.0840f, 0.0586f));
        Turned(Matter.GenGloss, (0.0810f, 0.0580f), (0.0805f, 0.0605f), (0.0780f, 0.0618f));
        m.Put(Shell(0.1300f, 0.0320f, 0.0100f, Matter.MattBlack, DiscX, DiscZ - 0.0100f, (0, 0.0610f), (0.0008f, 0.0628f), (0.0022f, 0.0635f)));
        Fill(DiscX - 0.0540f, DiscX + 0.0540f, 0.0628f, 0.0638f, DiscZ - 0.0212f, DiscZ + 0.0012f, Matter.Hole, 0);
        foreach (var z in new[] { -0.0153f, -0.0047f }) Fill(DiscX - 0.0510f, DiscX + 0.0510f, 0.0618f, 0.0641f, DiscZ + z - 0.0048f, DiscZ + z + 0.0048f, Matter.GenGloss, 0.0008f, 1);
        ink.Write(m, "GENESIS", 0xE4E4E8, new(DiscX, 0.0619f, DiscZ + 0.0210f), X, -Z, 0.0170f, true, "Arial", true);
        ink.Write(m, "16-BIT", 0xE4E4E8, new(DiscX, 0.0619f, DiscZ + 0.0400f), X, -Z, 0.0140f, true, "Arial", true);
        // A red piece of the ring in front, where the light is.
        var arc = new List<Vector2>();
        for (var i = 0; i <= 16; i++) { var a = -MathF.PI / 2 - 0.30f + 0.60f * i / 16; arc.Add(new(0.0790f * MathF.Cos(a), 0.0790f * MathF.Sin(a))); }
        for (var i = 0; i <= 16; i++) { var a = -MathF.PI / 2 + 0.30f - 0.60f * i / 16; arc.Add(new(0.0600f * MathF.Cos(a), 0.0600f * MathF.Sin(a))); }
        m.Put(new Mesh().Plate([.. arc], 0.0014f, 0.0004f, Matter.GenRed), Lay(DiscX, 0.0616f, DiscZ));
        ink.Write(m, "POWER", 0xE8E8EA, new(DiscX + 0.0060f, 0.0624f, DiscZ + 0.0690f), X, -Z, 0.0044f);
        // At the left the volume in its ditch, the power switch and reset.
        Fill(side - 0.0230f, side - 0.0070f, 0.0512f, 0.0526f, 0.0150f, 0.0720f, Matter.GenGloss, 0.0005f, 1);
        Fill(side - 0.0168f, side - 0.0132f, 0.0520f, 0.0529f, 0.0190f, 0.0680f, Matter.Hole, 0);
        for (var i = 0; i < 8; i++) Fill(side - 0.0066f, side - 0.0040f, 0.0518f, 0.0523f, 0.0200f + i * 0.0066f, 0.0206f + i * 0.0066f, Matter.White, 0);
        m.Block(new(side - 0.0150f, 0.0556f, 0.0400f), new(0.0125f, 0.0070f, 0.0090f), 0.0018f, Matter.MattBlack, 2);
        m.Block(new(side - 0.0150f, 0.0593f, 0.0400f), new(0.0110f, 0.0004f, 0.0008f), 0, Matter.White);
        Fill(side + 0.0010f, side + 0.0250f, 0.0512f, 0.0526f, 0.0150f, 0.0330f, Matter.GenGloss, 0.0005f, 1);
        ink.Write(m, "OFF   ON", 0xC4C4C8, new(side + 0.0130f, 0.0521f, 0.0380f), X, -Z, 0.0042f);
        ink.Write(m, "PHONES", 0xC4C4C8, new(side - 0.0150f, 0.0521f, 0.0780f), X, -Z, 0.0040f);
        ink.Write(m, "RESET", 0xC4C4C8, new(side + 0.0130f, 0.0521f, 0.0740f), X, -Z, 0.0042f);
        // The front: a plug for headphones and two sockets.
        m.Put(new Mesh().Turned(Matter.Chrome, true, false, 28, (0.0050f, 0), (0.0048f, 0.0012f), (0.0036f, 0.0014f)), side, 0.0150f, f - 0.0024f);
        m.Put(new Mesh().Turned(Matter.Hole, true, false, 20, (0.0031f, 0), (0.0031f, 0.0016f)), side, 0.0150f, f - 0.0024f);
        foreach (var s in new[] { 0, 1 }) Nine(m, 0.0420f + s * 0.0480f, 0.0140f, f - 0.0020f, Matter.GenGloss);
        foreach (var s in new[] { 0, 1 }) ink.Write(m, s == 0 ? "1" : "2", 0xC4C4C8, new(0.0190f + s * 0.0480f, 0.0140f, f - 0.0018f), X, Y, 0.0055f);
        yield return new(m);
        yield return new(new Mesh().Block(Vector3.Zero, new(0.0230f, 0.0055f, 0.0120f), 0.0016f, Matter.CaseWhite, 2), a => Move(side + 0.0130f, 0.0536f - 0.0020f * a.Reset, 0.0610f));
        yield return new(new Mesh().Block(Vector3.Zero, new(0.0100f, 0.0070f, 0.0120f), 0.0018f, Matter.MattBlack, 2).Block(new(0, 0.0035f, 0), new(0.0008f, 0.0006f, 0.0090f), 0, Matter.White), a => Move(side + 0.0070f + 0.0120f * a.On, 0.0556f, 0.0240f));
        yield return new(Furniture.Light(0.0022f), _ => Lay(DiscX - 0.0100f, 0.0624f, DiscZ + 0.0690f)) { Led = true };
        foreach (var part in Wired(Grips.Boomerang(ink), -0.20f, new(0.262f, 0.0130f, 0.085f), w / 2, new(0.0420f, 0.0140f, f + 0.002f))) yield return part;
        yield return new(new Mesh().Put(new Mesh().Plate(Mesh.Round(0.0320f, 0.0140f, 0.0040f), 0.0220f, 0.0026f, Matter.Rubber), 0.0420f, 0.0140f, f + 0.0110f));
    }
}

/// <summary>The flat black console with the red letters.</summary>
internal sealed class MasterSystem : Kit
{
    public override string Id => "sms";
    public override Vector3 Box => new(0.127f, 0.178f, 0.026f);
    public override BoxStyle Style => BoxStyle.Clam;
    public override bool Tab => true;
    public override bool Sideways => true;
    public override string? Molded => "SEGA ENTERPRISES, LTD.";
    public override Matter Shell => Matter.CaseBlack;
    public override uint Band => 0xB5211B;
    public override Vector3 MediaSize => new(0.108f, 0.070f, 0.0165f);
    public override float Sticker => 0.1040f / 0.0145f;
    private const float SlotX = 0.0780f, SlotZ = -0.0480f, Deck = 0.0575f;
    public override Pose Slot => new(SlotX, 0.0800f, SlotZ);
    public override Pose Above => new(SlotX, 0.1600f, SlotZ);
    public override Vector3 Button => new(SlotX - 0.0290f, Deck + 0.0026f, -0.0015f);

    public override Mesh Media(Ink ink)
    {
        const float w = 0.108f, h = 0.070f, t = 0.0165f;
        var m = Husk(Soften([new(w / 2, -h / 2), new(w / 2, h / 2 - 0.004f), new(w / 2 - 0.004f, h / 2), new(-w / 2 + 0.004f, h / 2), new(-w / 2, h / 2 - 0.004f), new(-w / 2, -h / 2)], 0.0015f), t, 0.0016f, Matter.SmsBlack, 0.084f, 0.0090f, -h / 2);
        for (var i = 0; i < 5; i++) m.Block(new(0, 0.0165f - i * 0.0018f, t / 2 + 0.0001f), new(0.1060f, 0.0007f, 0.0004f), 0, Matter.Hole);
        // Only a strip at its upper edge has a sticker.
        Label(m, 0, 0.0257f, t / 2 + 0.0002f, 0.1040f, 0.0145f, 0.0006f);
        Contacts(m, 0.078f, 0.0085f, -h / 2 - 0.0004f, 25);
        Rear(m, ink, t, 0.0050f, 0.0620f, 0.0310f, new(0.0400f, -0.0180f));
        return m;
    }

    public override IEnumerable<Part> Console(Ink ink)
    {
        const float w = 0.365f, d = 0.170f, f = d / 2;
        var m = new Mesh();
        void Fill(float x0, float x1, float y0, float y1, float z0, float z1, Matter c, float r = 0.0014f, int steps = 2) => m.Block(new((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new(x1 - x0, y1 - y0, z1 - z0), r, c, steps);
        Mesh Shell(float ww, float dd, float r, Matter c, float x, float z, params (float In, float Y)[] up) => new Mesh().Put(new Mesh().Skin([.. up.Select(u => (Mesh.Round(ww - 2 * u.In, dd - 2 * u.In, Math.Max(0.0006f, r - u.In * 0.5f), 7, x, -z), u.Y))], c, true, true), Mesh.Lying);
        // A straight lower half, and an upper one whose sides slope and carry upright ribs.
        m.Put(Shell(w, d, 0.0030f, Matter.SmsBlack, 0, 0, (0.0060f, 0.0030f), (0.0030f, 0.0055f), (0.0004f, 0.0300f)));
        m.Put(Shell(w - 0.003f, d - 0.003f, 0.0030f, Matter.Hole, 0, 0, (0, 0.0295f), (0, 0.0325f)));
        Vector2[] Upper(float inset, float front) => [new(w / 2 - inset * 2.2f, -f + front), new(w / 2 - inset * 2.2f, f - 0.0030f), new(-w / 2 + inset * 2.2f, f - 0.0030f), new(-w / 2 + inset * 2.2f, -f + front)];
        m.Put(new Mesh().Skin([(Upper(0, 0), 0.0320f), (Upper(0.0004f, 0.0006f), 0.0360f), (Upper(0.0125f, 0.0130f), 0.0560f), (Upper(0.0140f, 0.0145f), Deck)], Matter.SmsBlack, true, true), Mesh.Lying);
        foreach (var s in new[] { -1, 1 }) for (var i = 0; i < 22; i++) m.Put(new Mesh().Block(Vector3.Zero, new(0.0370f, 0.0020f, 0.0032f), 0.0008f, Matter.SmsBlack, 1), Matrix4x4.CreateRotationZ(-s * 0.63f) * Move(s * (w / 2 - 0.0150f), 0.0465f, -0.0700f + i * 0.0064f));
        foreach (var (x, z) in new[] { (-1, -1), (-1, 1), (1, -1), (1, 1) }) m.Put(new Mesh().Turned(Matter.Rubber, true, true, 20, (0.0080f, 0), (0.0080f, 0.0045f)), Lay(x * 0.1500f, 0, z * 0.0650f));
        // The slot at the right, behind a red field with the two buttons and a plan of how it is all connected.
        m.Put(Shell(0.1300f, 0.0340f, 0.0030f, Matter.SmsBlack, SlotX, SlotZ, (0, 0.0560f), (0.0010f, 0.0626f), (0.0024f, 0.0640f)));
        Fill(SlotX - 0.0565f, SlotX + 0.0565f, 0.0632f, 0.0642f, SlotZ - 0.0110f, SlotZ + 0.0110f, Matter.Hole, 0);
        Fill(SlotX - 0.0545f, SlotX + 0.0545f, 0.0622f, 0.0645f, SlotZ - 0.0090f, SlotZ + 0.0090f, Matter.SteelGrey, 0.0008f, 1);
        Fill(SlotX - 0.0640f, SlotX + 0.0640f, Deck - 0.0010f, Deck + 0.0008f, -0.0200f, 0.0660f, Matter.SmsRed, 0.0003f, 1);
        Fill(SlotX - 0.0600f, SlotX + 0.0600f, Deck, Deck + 0.0014f, -0.0110f, 0.0080f, Matter.SmsBlack, 0.0004f, 1);
        ink.Write(m, "CARTRIDGE", 0xF0F0F2, new(SlotX, Deck + 0.0008f, -0.0156f), X, -Z, 0.0042f);
        ink.Draw(m, 480, 200, g =>
        {
            var pen = new System.Windows.Media.Pen(Ink.Solid(0x141416), 5);
            var white = Ink.Solid(0xF0F0F2);
            void Field(double x, double y, double wide, string word, bool dark) { g.DrawRoundedRectangle(dark ? Ink.Solid(0x141416) : white, null, new(x, y, wide, 34), 5, 5); var t = Ink.Text(word, 17, dark ? white : Ink.Solid(0x141416), true, "Arial"); g.DrawText(t, new(x + (wide - t.Width) / 2, y + 7)); }
            g.DrawLine(pen, new(110, 40), new(190, 100)); g.DrawLine(pen, new(110, 160), new(190, 100)); g.DrawLine(pen, new(290, 100), new(360, 40)); g.DrawLine(pen, new(290, 100), new(360, 160)); g.DrawLine(pen, new(290, 100), new(360, 100));
            var body = new System.Windows.Media.StreamGeometry();
            using (var c = body.Open()) { c.BeginFigure(new(180, 58), true, true); c.LineTo(new(310, 100), true, false); c.LineTo(new(180, 142), true, false); }
            body.Freeze();
            g.DrawGeometry(Ink.Solid(0x141416), null, body);
            Field(14, 22, 110, "CARD", false); Field(14, 144, 110, "CARTRIDGE", false); Field(350, 22, 116, "CONTROL 1", true); Field(350, 83, 116, "CONTROL 2", true); Field(350, 144, 116, "TELEVISION", true);
        }, new(SlotX, Deck + 0.0008f, 0.0365f), X, -Z, 0.0480f);
        ink.Write(m, "MASTER SYSTEM", 0xE8E8EA, new(-0.0800f, Deck, -0.0200f), X, -Z, 0.0140f, true, "Arial", true);
        Fill(-0.1360f, -0.0240f, Deck - 0.0002f, Deck + 0.0002f, -0.0090f, -0.0080f, Matter.SmsRed, 0);
        // The front: power, the light, two sockets and a slot for cards.
        Fill(-0.1560f, -0.1080f, 0.0120f, 0.0270f, f - 0.0030f, f + 0.0002f, Matter.GenGloss, 0.0005f, 1);
        ink.Write(m, "POWER", 0xE0483E, new(-0.1320f, 0.0385f, f - 0.0014f), X, Vector3.Normalize(new(0, 1, -0.65f)), 0.0044f);
        foreach (var s in new[] { 0, 1 })
        {
            Nine(m, -0.0350f + s * 0.0420f, 0.0180f, f - 0.0008f, Matter.GenGloss);
            ink.Write(m, $"CONTROL {s + 1}", 0xD8D8DC, new(-0.0350f + s * 0.0420f, 0.0385f, f - 0.0014f), X, Vector3.Normalize(new(0, 1, -0.65f)), 0.0036f);
        }
        Fill(0.0560f, 0.1340f, 0.0100f, 0.0270f, f - 0.0030f, f + 0.0004f, Matter.GenGloss, 0.0010f, 1);
        Fill(0.0620f, 0.1280f, 0.0205f, 0.0232f, f, f + 0.0008f, Matter.Hole, 0);
        ink.Write(m, "CARD", 0xD8D8DC, new(0.0950f, 0.0148f, f + 0.0005f), X, Y, 0.0046f);
        yield return new(m);
        Mesh Bar(string word) { var key = new Mesh().Block(Vector3.Zero, new(0.0540f, 0.0050f, 0.0130f), 0.0014f, Matter.GenGloss, 2); ink.Write(key, word, 0xE8E8EA, new(0, 0.0025f, 0), X, -Z, 0.0048f); return key; }
        yield return new(Bar("RESET"), a => Move(SlotX - 0.0290f, Deck + 0.0026f - 0.0020f * a.Reset, -0.0015f));
        yield return new(Bar("PAUSE"), _ => Move(SlotX + 0.0290f, Deck + 0.0026f, -0.0015f));
        yield return new(new Mesh().Block(Vector3.Zero, new(0.0280f, 0.0100f, 0.0060f), 0.0014f, Matter.SmsRed, 2), a => Move(-0.1360f, 0.0195f, f + 0.0018f - 0.0025f * a.On));
        yield return new(Furniture.Light(0.0022f), _ => Move(-0.1140f, 0.0195f, f + 0.0002f)) { Led = true };
        foreach (var part in Wired(Grips.Plank(ink), -0.22f, new(0.292f, 0.0092f, 0.082f), w / 2, new(-0.0350f, 0.0180f, f + 0.002f))) yield return part;
        yield return new(new Mesh().Put(new Mesh().Plate(Mesh.Round(0.0310f, 0.0135f, 0.0036f), 0.0220f, 0.0026f, Matter.Rubber), -0.0350f, 0.0180f, f + 0.0110f));
    }
}

internal sealed class GameGear : Handheld
{
    public override string Id => "gg";
    public override Vector3 Box => new(0.110f, 0.150f, 0.026f);
    public override uint Band => 0x1D3C78;
    public override Vector3 MediaSize => new(0.066f, 0.067f, 0.0100f);
    public override float Sticker => 0.0530f / 0.0389f;
    protected override float High => 0.113f;
    protected override float Deep => 0.034f;
    protected override Vector3 SlotAt => new(0, 0.0410f, -0.0100f);
    protected override (Vector3, float, float) Glass => (new(0, 0.0055f, 0.0184f), 0.0324f, 0.0243f);
    protected override Vector3 Led => new(-0.0480f, 0.0170f, 0.0178f);
    protected override Vector3 Power => new(-0.0520f, 0.0565f, 0.0040f);
    protected override IEnumerable<(Mesh, Func<Act, Vector3>)> Moving() { yield return (new Mesh().Block(Vector3.Zero, new(0.0110f, 0.0050f, 0.0070f), 0.0010f, Matter.ButtonGrey, 1), a => Power + X * (0.0080f * a.On)); }

    public override Mesh Media(Ink ink)
    {
        const float w = 0.066f, h = 0.067f, t = 0.0100f;
        var m = Husk(Mesh.Round(w, h, 0.0040f), t, 0.0014f, Matter.SmsBlack, 0.052f, 0.0052f, -h / 2);
        // Its upper right corner is much rounder than the others.
        var sticker = Mesh.Round(0.0530f, 0.0389f, 0.0016f, 5, 0, 0.0013f).Skip(6).Concat(Enumerable.Range(0, 9).Select(i => (float)i / 8 * MathF.PI / 2).Select(a => new Vector2(0.0265f - 0.0070f * (1 - MathF.Cos(a)), 0.0013f + 0.01945f - 0.0070f * (1 - MathF.Sin(a)))));
        m.Fill([.. sticker], t / 2 + 0.0002f, true, Matter.Label);
        for (var i = 0; i < 4; i++) m.Block(new(0, -0.0220f - i * 0.0026f, t / 2 + 0.0001f), new(0.030f, 0.0010f, 0.0003f), 0, Matter.Hole);
        Contacts(m, 0.048f, 0.0050f, -h / 2 - 0.0003f, 22);
        Rear(m, ink, t, 0.0060f, 0.0460f, 0.0230f, new(0.0220f, -0.0160f), 0.0022f);
        return m;
    }

    protected override Mesh Body(Ink ink)
    {
        const float w = 0.209f, h = 0.113f, t = 0.034f;
        // Broad at the hands, where the palms lie in hollows, and a flat middle for the window.
        var outline = Clay.Line(Soften([new(w / 2, -h / 2 + 0.0060f), new(w / 2 - 0.0030f, h / 2 - 0.0020f), new(0.0700f, h / 2), new(-0.0700f, h / 2), new(-w / 2 + 0.0030f, h / 2 - 0.0020f), new(-w / 2, -h / 2 + 0.0060f), new(-0.0700f, -h / 2), new(0.0700f, -h / 2)], 0.0160f, 6));
        float High(Vector2 q) { var x = Math.Abs(q.X); return t / 2 + 0.0002f - 0.0040f * Ease.Soft((x - 0.0660f) / 0.0220f) * (1 - Ease.Soft((-q.Y - 0.0150f) / 0.0300f)); }
        var form = Clay.Loaf(outline, _ => -t / 2, High, 0.0070f, 0.0090f);
        var m = Clay.Cast(form, new(-0.1080f, -0.0600f, -0.0200f), new(0.1080f, 0.0600f, 0.0210f), 0.0017f, Matter.GgShell);
        Matrix4x4 On(float x, float y, float tilt = 0.5f) => Clay.On(form, x, y, 0, tilt);
        // The window is wide above and narrow below, with a grey frame around the screen.
        m.Put(new Mesh().Plate(Soften([new(0.0480f, -0.0365f), new(0.0640f, 0.0180f), new(0.0640f, 0.0470f), new(-0.0640f, 0.0470f), new(-0.0640f, 0.0180f), new(-0.0480f, -0.0365f)], 0.0110f, 7), 0.0018f, 0.0006f, Matter.GgGlass), 0, 0, t / 2 - 0.0002f);
        foreach (var (x, y, wide, tall) in new[] { (0f, 0.0315f, 0.0740f, 0.0036f), (0f, -0.0205f, 0.0740f, 0.0036f), (-0.0352f, 0.0055f, 0.0036f, 0.0556f), (0.0352f, 0.0055f, 0.0036f, 0.0556f) }) m.Block(new(x, y, t / 2 + 0.0008f), new(wide, tall, 0.0018f), 0.0006f, Matter.ButtonGrey, 1);
        ink.Write(m, "GAME", 0xE4E6EE, new(-0.0490f, 0.0330f, t / 2 + 0.0007f), X, Y, 0.0072f, true, "Arial", true);
        ink.Write(m, "GEAR", 0xE4E6EE, new(-0.0480f, 0.0265f, t / 2 + 0.0007f), X, Y, 0.0072f, true, "Arial", true);
        foreach (var (i, c) in new[] { (0, Matter.NesRed), (1, Matter.PadGreen), (2, Matter.GridBlue) }) m.Put(new Mesh().Plate(Mesh.Round(0.0020f, 0.0062f, 0.0010f), 0.0004f, 0.0001f, c, 1), Matrix4x4.CreateRotationZ(-0.6f) * Move(-0.0545f + i * 0.0042f, 0.0410f, t / 2 + 0.0008f));
        ink.Write(m, "POWER", 0xE4E6EE, new(-0.0480f, 0.0125f, t / 2 + 0.0007f), X, Y, 0.0026f, false);
        ink.Write(m, "PORTABLE", 0x45B79A, new(0.0480f, 0.0330f, t / 2 + 0.0007f), X, Y, 0.0036f, false);
        ink.Write(m, "VIDEO GAME", 0x45B79A, new(0.0480f, 0.0290f, t / 2 + 0.0007f), X, Y, 0.0036f, false);
        ink.Write(m, "SYSTEM", 0x45B79A, new(0.0480f, 0.0250f, t / 2 + 0.0007f), X, Y, 0.0036f, false);
        // A round pad with the cross on it, two buttons, a blue key to start.
        m.Put(new Mesh().Turned(Matter.Hole, true, false, 48, (0.0136f, -0.0010f), (0.0136f, 0.0004f)).Turned(Matter.GgGlass, true, false, 48, (0.0128f, 0), (0.0128f, 0.0024f), (0.0118f, 0.0034f), (0.0060f, 0.0028f), (0.0002f, 0.0024f)), On(-0.0850f, 0.0180f));
        m.Put(new Mesh().Plate(CrossLine(0.0215f, 0.0074f, 0.0014f), 0.0022f, 0.0008f, Matter.GgShell), Move(0, 0, 0.0034f) * On(-0.0850f, 0.0180f));
        foreach (var (x, y, n) in new[] { (0.0720f, 0.0000f, "1"), (0.0870f, 0.0090f, "2") })
        {
            m.Put(Grips.Button(0.0062f, 0.0034f, Matter.GgGlass, 0, 0.0006f), On(x, y));
            m.Put(Word(ink, n, 0xE4E6EE, 0.0050f), Move(0, 0, 0.0042f) * On(x, y));
        }
        m.Put(Grips.Button(0.0048f, 0.0022f, Matter.GridBlue, 0, 0.0004f), On(0.0750f, 0.0300f));
        m.Put(Word(ink, "START", 0xE4E6EE, 0.0036f), Move(0, 0, 0.0002f) * On(0.0890f, 0.0300f));
        for (var y = 0; y < 5; y++) for (var x = 0; x < 6; x++) if (y is > 0 and < 4 || x is > 0 and < 5) m.Put(new Mesh().Turned(Matter.Hole, true, false, 12, (0.0010f, 0), (0.0010f, 0.0003f)), On(-0.0920f + x * 0.0030f, -0.0140f - y * 0.0030f, 1));
        return m;
    }
}
