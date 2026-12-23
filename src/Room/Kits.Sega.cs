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
    public override Pose Slot => new(-0.022f, 0.0790f, -0.030f);
    public override Pose Above => new(-0.022f, 0.1650f, -0.030f);
    public override Vector3 Button => new(0.1000f, 0.0545f, 0.0630f);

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
        return m;
    }

    public override IEnumerable<Part> Console(Ink ink)
    {
        const float w = 0.280f, d = 0.212f;
        var m = new Mesh();
        Mesh Shell(float ww, float dd, float r, float low, float high, float slope, Matter c, float x = 0, float z = 0)
        {
            Vector2[] L(float inset) => Mesh.Round(ww - 2 * inset, dd - 2 * inset, r, 8, x, -z);
            return new Mesh().Put(new Mesh().Skin([(L(0.003f), low), (L(0), low + 0.003f), (L(slope), high - 0.003f), (L(slope + 0.0012f), high - 0.0010f), (L(slope + 0.004f), high)], c, true, true), Mesh.Lying);
        }
        m.Put(Shell(w, d, 0.010f, 0.004f, 0.026f, 0.001f, Matter.GenBlack));
        m.Put(Shell(w - 0.004f, d - 0.004f, 0.010f, 0.025f, 0.0285f, 0, Matter.Hole));
        m.Put(Shell(w, d, 0.010f, 0.0275f, 0.052f, 0.004f, Matter.GenBlack));
        // Vents at the left and right behind.
        for (var i = 0; i < 12; i++) foreach (var x in new[] { -0.122f, 0.100f }) m.Block(new(x, 0.0521f, -0.092f + i * 0.0062f), new(0.022f, 0.0010f, 0.0028f), 0, Matter.Hole);
        // The round part with its glossy ring, and the slot.
        void Disc(float r, float low, float high, Matter c, float soft) => m.Put(new Mesh().Turned(c, true, false, 72, (r, low), (r, high - soft), (r - soft * 0.4f, high - soft * 0.25f), (r - soft, high)), Lay(-0.022f, 0, -0.030f));
        Disc(0.0820f, 0.050f, 0.0565f, Matter.GenGloss, 0.0020f);
        Disc(0.0700f, 0.055f, 0.0605f, Matter.GenBlack, 0.0022f);
        m.Block(new(-0.022f, 0.0604f, -0.030f), new(0.1080f, 0.0012f, 0.0225f), 0, Matter.Hole);
        foreach (var z in new[] { -0.0353f, -0.0247f }) m.Block(new(-0.022f, 0.0598f, z), new(0.1020f, 0.0022f, 0.0096f), 0.0008f, Matter.GenGloss, 1);
        ink.Write(m, "16-BIT", 0xC9A24A, new(-0.022f, 0.0606f, 0.0160f), X, -Z, 0.0125f, true, "Arial", true);
        ink.Write(m, "HIGH DEFINITION GRAPHICS", 0xB8B8BC, new(-0.022f, 0.0566f, 0.0458f), X, -Z, 0.0036f, true);
        // Volume at the left, power and reset at the right.
        m.Block(new(-0.1180f, 0.0522f, 0.048f), new(0.0200f, 0.0010f, 0.064f), 0.0004f, Matter.GenGloss, 1);
        for (var i = 0; i < 9; i++) m.Block(new(-0.1255f, 0.0529f, 0.0200f + i * 0.007f), new(0.0035f, 0.0002f, 0.0008f), 0, Matter.White);
        m.Block(new(-0.1165f, 0.0555f, 0.036f), new(0.0105f, 0.0060f, 0.0070f), 0.0014f, Matter.GenBlack, 2);
        m.Block(new(0.1000f, 0.0522f, 0.026f), new(0.0350f, 0.0010f, 0.018f), 0.0004f, Matter.GenGloss, 1);
        ink.Write(m, "PHONES", 0xB8B8BC, new(-0.1180f, 0.0528f, 0.0860f), X, -Z, 0.0038f);
        ink.Write(m, "OFF     POWER     ON", 0xB8B8BC, new(0.1000f, 0.0522f, 0.0390f), X, -Z, 0.0040f);
        ink.Write(m, "RESET", 0xB8B8BC, new(0.1000f, 0.0522f, 0.0760f), X, -Z, 0.0040f);
        // Two sockets in the front.
        foreach (var s in new[] { 0, 1 })
        {
            m.Put(new Mesh().Plate(Mesh.Round(0.0330f, 0.0140f, 0.0040f), 0.0030f, 0.0008f, Matter.GenGloss), 0.0420f + s * 0.048f, 0.0165f, d / 2);
            for (var i = 0; i < 9; i++) m.Block(new(0.0420f + s * 0.048f + (i < 5 ? (i - 2) * 0.0050f : (i - 6.5f) * 0.0050f), i < 5 ? 0.0190f : 0.0140f, d / 2 + 0.0017f), new(0.0014f, 0.0014f, 0.0022f), 0, Matter.Metal);
            ink.Write(m, s == 0 ? "1" : "2", 0xB8B8BC, new(0.0190f + s * 0.048f, 0.0165f, d / 2 - 0.0002f), X, Y, 0.0055f);
        }
        yield return new(m);
        yield return new(new Mesh().Block(Vector3.Zero, new(0.0300f, 0.0055f, 0.0120f), 0.0016f, Matter.GenBlack, 2), a => Move(0.1000f, 0.0545f - 0.0022f * a.Reset, 0.0630f));
        yield return new(new Mesh().Block(Vector3.Zero, new(0.0110f, 0.0060f, 0.0095f), 0.0016f, Matter.GenRed, 2), a => Move(0.0915f + 0.017f * a.On, 0.0553f, 0.026f));
        yield return new(Furniture.Light(0.0022f), _ => Matrix4x4.CreateRotationX(-MathF.PI / 2) * Move(0.0560f, 0.0522f, 0.0550f)) { Led = true };
        // Its controller, like a small boomerang.
        Vector2[] line = Soften([new(0.0700f, -0.0300f), new(0.0740f, 0.0020f), new(0.0560f, 0.0280f), new(0.0200f, 0.0310f), new(-0.0200f, 0.0310f), new(-0.0560f, 0.0280f), new(-0.0740f, 0.0020f), new(-0.0700f, -0.0300f), new(-0.0480f, -0.0380f), new(-0.0220f, -0.0170f), new(0.0220f, -0.0170f), new(0.0480f, -0.0380f)], 0.018f, 6);
        var pad = new Mesh().Plate(line, 0.0230f, 0.0080f, Matter.GenBlack, 5);
        pad.Put(new Mesh().Turned(Matter.GenGloss, true, false, 36, (0.0180f, 0), (0.0180f, 0.0010f), (0.0170f, 0.0016f)), -0.0430f, -0.0010f, 0.0110f);
        pad.Put(new Mesh().Plate(CrossLine(0.0240f, 0.0090f, 0.002f), 0.0050f, 0.0016f, Matter.GenBlack), -0.0430f, -0.0010f, 0.0145f);
        foreach (var (x, y, n) in new[] { (0.0270f, -0.0080f, "A"), (0.0430f, -0.0010f, "B"), (0.0580f, 0.0070f, "C") })
        {
            pad.Put(Knob(0.0060f, 0.0045f, Matter.GenBlack, 0.0008f), x, y, 0.0108f);
            ink.Write(pad, n, 0xD8D8DC, new(x - 0.0035f, y + 0.0100f, 0.0117f), X, Y, 0.0050f);
        }
        pad.Put(new Mesh().Plate(Mesh.Round(0.0130f, 0.0050f, 0.0024f), 0.0030f, 0.0010f, Matter.ButtonGrey), 0.0330f, 0.0190f, 0.0120f);
        ink.Write(pad, "START", 0xD8D8DC, new(0.0140f, 0.0190f, 0.0117f), X, Y, 0.0042f);
        foreach (var part in Wired(new Mesh().Put(pad, Mesh.Lying), -0.20f, new(0.262f, 0.0118f, 0.085f), w / 2, new(0.0420f, 0.0165f, d / 2 + 0.002f))) yield return part;
        yield return new(new Mesh().Block(new(0.0420f, 0.0165f, d / 2 + 0.010f), new(0.0300f, 0.0135f, 0.020f), 0.003f, Matter.Rubber, 2));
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
    public override Pose Slot => new(-0.040f, 0.0800f, -0.028f);
    public override Pose Above => new(-0.040f, 0.1600f, -0.028f);
    public override Vector3 Button => new(0.1340f, 0.0575f, 0.0520f);

    public override Mesh Media(Ink ink)
    {
        const float w = 0.108f, h = 0.070f, t = 0.0165f;
        var m = Husk(Soften([new(w / 2, -h / 2), new(w / 2, h / 2 - 0.004f), new(w / 2 - 0.004f, h / 2), new(-w / 2 + 0.004f, h / 2), new(-w / 2, h / 2 - 0.004f), new(-w / 2, -h / 2)], 0.0015f), t, 0.0016f, Matter.SmsBlack, 0.084f, 0.0090f, -h / 2);
        for (var i = 0; i < 5; i++) m.Block(new(0, 0.0165f - i * 0.0018f, t / 2 + 0.0001f), new(0.1060f, 0.0007f, 0.0004f), 0, Matter.Hole);
        // Only a strip at its upper edge has a sticker.
        Label(m, 0, 0.0257f, t / 2 + 0.0002f, 0.1040f, 0.0145f, 0.0006f);
        Contacts(m, 0.078f, 0.0085f, -h / 2 - 0.0004f, 25);
        return m;
    }

    public override IEnumerable<Part> Console(Ink ink)
    {
        const float w = 0.365f, d = 0.170f;
        var m = new Mesh();
        Mesh Shell(float ww, float dd, float r, float low, float high, float slope, Matter c, float x = 0, float z = 0)
        {
            Vector2[] L(float inset) => Mesh.Round(ww - 2 * inset, dd - 2 * inset, r, 5, x, -z);
            return new Mesh().Put(new Mesh().Skin([(L(0.006f), low), (L(0), low + 0.008f), (L(slope), high - 0.0020f), (L(slope + 0.0018f), high)], c, true, true), Mesh.Lying);
        }
        m.Put(Shell(w, d, 0.004f, 0.004f, 0.030f, 0.0005f, Matter.SmsBlack));
        m.Put(Shell(w - 0.003f, d - 0.003f, 0.004f, 0.029f, 0.0325f, 0, Matter.Hole));
        m.Put(Shell(w, d, 0.004f, 0.0245f, 0.0560f, 0.0150f, Matter.SmsBlack));
        m.Put(Shell(0.190f, 0.108f, 0.004f, 0.0540f, 0.0640f, 0.0050f, Matter.SmsBlack, -0.040f, -0.018f));
        m.Block(new(-0.040f, 0.0641f, -0.028f), new(0.1130f, 0.0010f, 0.0215f), 0, Matter.Hole);
        m.Block(new(-0.040f, 0.0632f, -0.028f), new(0.1090f, 0.0022f, 0.0180f), 0.0008f, Matter.GenGloss, 1);
        // Red lines, a plan of it in white, and its two buttons.
        for (var i = 0; i < 3; i++) m.Block(new(-0.040f, 0.0641f, 0.0010f + i * 0.0034f), new(0.170f, 0.0005f, 0.0014f), 0, Matter.SmsRed);
        ink.Write(m, "MASTER SYSTEM", 0xE8E8EA, new(-0.040f, 0.0642f, 0.0195f), X, -Z, 0.0130f, true, "Arial", true);
        for (var i = 0; i < 16; i++) m.Block(new(0.112f, 0.0562f, -0.058f + i * 0.0058f), new(0.066f, 0.0008f, 0.0024f), 0, Matter.Hole);
        m.Block(new(0.1000f, 0.0575f, 0.0520f), new(0.0240f, 0.0050f, 0.0110f), 0.0016f, Matter.GenGloss, 2);
        ink.Write(m, "PAUSE", 0xE8E8EA, new(0.1000f, 0.0562f, 0.0420f), X, -Z, 0.0042f);
        ink.Write(m, "RESET", 0xE8E8EA, new(0.1340f, 0.0562f, 0.0420f), X, -Z, 0.0042f);
        ink.Write(m, "POWER", 0xE8E8EA, new(-0.1280f, 0.0470f, 0.0790f), X, Vector3.Normalize(new(0, 0.9f, -0.5f)), 0.0040f);
        foreach (var s in new[] { 0, 1 })
        {
            m.Put(new Mesh().Plate(Mesh.Round(0.0300f, 0.0130f, 0.0030f), 0.0030f, 0.0008f, Matter.GenGloss), 0.0500f + s * 0.052f, 0.0180f, d / 2);
            for (var i = 0; i < 9; i++) m.Block(new(0.0500f + s * 0.052f + (i < 5 ? (i - 2) * 0.0046f : (i - 6.5f) * 0.0046f), i < 5 ? 0.0204f : 0.0158f, d / 2 + 0.0017f), new(0.0013f, 0.0013f, 0.0022f), 0, Matter.Metal);
        }
        yield return new(m);
        yield return new(new Mesh().Block(Vector3.Zero, new(0.0240f, 0.0050f, 0.0110f), 0.0016f, Matter.GenGloss, 2), a => Move(0.1340f, 0.0575f - 0.0020f * a.Reset, 0.0520f));
        yield return new(new Mesh().Block(Vector3.Zero, new(0.0300f, 0.0085f, 0.0060f), 0.0014f, Matter.SmsRed, 2), a => Move(-0.1280f, 0.0200f, d / 2 + 0.0018f - 0.0025f * a.On));
        yield return new(Furniture.Light(0.0022f), _ => Move(-0.1000f, 0.0200f, d / 2 - 0.0006f)) { Led = true };
        var pad = new Mesh().Plate(Mesh.Round(0.115f, 0.050f, 0.0030f), 0.0160f, 0.0020f, Matter.SmsBlack);
        pad.Put(new Mesh().Plate(Mesh.Round(0.0300f, 0.0300f, 0.0050f), 0.0020f, 0.0008f, Matter.GenGloss), -0.0320f, 0, 0.0080f);
        pad.Put(new Mesh().Plate(Mesh.Round(0.0220f, 0.0220f, 0.0060f), 0.0040f, 0.0016f, Matter.SmsBlack), -0.0320f, 0, 0.0098f);
        foreach (var (x, n) in new[] { (0.0210f, "1"), (0.0400f, "2") }) { pad.Put(Knob(0.0066f, 0.0040f, Matter.GenGloss, 0.0008f), x, -0.0040f, 0.0078f); ink.Write(pad, n, 0xE8E8EA, new(x, 0.0085f, 0.0082f), X, Y, 0.0055f); }
        pad.Block(new(0.0300f, 0.0170f, 0.0081f), new(0.040f, 0.0012f, 0.0003f), 0, Matter.SmsRed);
        foreach (var part in Wired(new Mesh().Put(pad, Mesh.Lying), -0.22f, new(0.292f, 0.0082f, 0.082f), w / 2, new(0.0500f, 0.0180f, d / 2 + 0.002f))) yield return part;
        yield return new(new Mesh().Block(new(0.0500f, 0.0180f, d / 2 + 0.010f), new(0.0280f, 0.0125f, 0.020f), 0.003f, Matter.Rubber, 2));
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
    protected override Vector3 Led => new(-0.0480f, 0.0330f, 0.0178f);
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
        return m;
    }

    protected override Mesh Body(Ink ink)
    {
        const float w = 0.209f, h = 0.113f, t = 0.034f;
        var line = Mesh.Round(w, h, 0.0400f, 12).Select(p => new Vector2(p.X, p.Y * (1 - 0.06f * MathF.Pow(Math.Abs(p.X) / (w / 2), 2)))).ToArray();
        var m = new Mesh().Plate(line, t, 0.0100f, Matter.GgShell, 6);
        m.Put(new Mesh().Plate(Mesh.Round(0.1080f, 0.0800f, 0.0080f, 8), 0.0022f, 0.0009f, Matter.GgGlass), 0, 0.0050f, t / 2 - 0.0002f);
        ink.Write(m, "GAME GEAR", 0xDADCE4, new(0, -0.0275f, t / 2 + 0.0010f), X, Y, 0.0080f, true, "Arial", true);
        m.Put(new Mesh().Turned(Matter.GgGlass, true, false, 36, (0.0180f, 0), (0.0180f, 0.0010f), (0.0170f, 0.0016f)), -0.0790f, 0.0020f, t / 2 - 0.0008f);
        m.Put(new Mesh().Plate(CrossLine(0.0240f, 0.0085f, 0.002f), 0.0050f, 0.0014f, Matter.ButtonGrey), -0.0790f, 0.0020f, t / 2 + 0.0022f);
        foreach (var (x, y, n) in new[] { (0.0700f, -0.0040f, "1"), (0.0860f, 0.0050f, "2") }) { m.Put(Knob(0.0062f, 0.0042f, Matter.ButtonGrey, 0.0006f), x, y, t / 2 - 0.0012f); ink.Write(m, n, 0xDADCE4, new(x, y - 0.0105f, t / 2), X, Y, 0.0050f); }
        m.Put(new Mesh().Plate(Mesh.Round(0.0130f, 0.0050f, 0.0024f), 0.0030f, 0.0010f, Matter.GbaShell), 0.0720f, 0.0260f, t / 2 + 0.0002f);
        ink.Write(m, "START", 0xDADCE4, new(0.0720f, 0.0320f, t / 2), X, Y, 0.0040f);
        for (var i = 0; i < 5; i++) m.Put(new Mesh().Plate(Mesh.Round(0.0200f - Math.Abs(i - 2) * 0.004f, 0.0016f, 0.0008f), 0.0004f, 0, Matter.Hole, 1), -0.0790f, -0.0240f - i * 0.0030f, t / 2);
        return m;
    }
}
