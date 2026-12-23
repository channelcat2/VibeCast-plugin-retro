using System.Numerics;
using System.Windows;
using System.Windows.Media;

namespace VibeCast.Retro.Room.Kits;

/// <summary>The grey console with the purple switches.</summary>
internal sealed class Snes : Kit
{
    public override string Id => "snes";
    public override Vector3 Box => new(0.178f, 0.127f, 0.030f);
    public override BoxStyle Style => BoxStyle.End;
    public override uint Band => 0x3A2E78;
    public override Vector3 MediaSize => new(0.136f, 0.087f, 0.020f);
    public override float Sticker => 0.0838f / 0.0370f;
    public override Pose Slot => new(0, 0.0905f, -0.018f);
    public override Pose Above => new(0, 0.185f, -0.018f);

    public override Mesh Media(Ink ink)
    {
        const float w = 0.136f, h = 0.087f, t = 0.0185f;
        // A wide middle and two lower shoulders with ribs.
        Vector2[] body = Soften([new(w * 0.36f, -h / 2), new(w * 0.36f, h / 2), new(-w * 0.36f, h / 2), new(-w * 0.36f, -h / 2)], 0.004f);
        var m = Husk(body, t, 0.0022f, Matter.CartGrey, 0.080f, 0.010f, -h / 2);
        foreach (var s in new[] { -1, 1 })
        {
            m.Block(new(s * w * 0.425f, -0.0015f, 0), new(w * 0.152f, h - 0.003f, t * 0.80f), 0.0026f, Matter.CartGrey);
            for (var i = 0; i < 6; i++) m.Block(new(s * w * 0.427f, 0.031f - i * 0.0048f, t * 0.40f), new(w * 0.115f, 0.0020f, 0.0018f), 0.0008f, Matter.CartGrey, 1);
            m.Block(new(s * w * 0.425f, -h / 2 + 0.012f, t * 0.40f), new(w * 0.10f, 0.010f, 0.0004f), 0, Matter.Hole);
        }
        // The sticker begins at the upper edge. Below is the place for the thumb.
        Label(m, 0, 0.0224f, t / 2 + 0.0002f, 0.0838f, 0.0370f, 0.0022f);
        m.Block(new(0, -0.0255f, t / 2 - 0.0002f), new(0.0860f, 0.0300f, 0.0012f), 0.0005f, Matter.CartGrey, 1);
        m.Block(new(0, -0.0205f, t / 2 + 0.0002f), new(0.0270f, 0.0200f, 0.0012f), 0.0005f, Matter.CartGrey, 1);
        Contacts(m, 0.074f, 0.0095f, -h / 2 - 0.0004f, 25);
        Rear(m, ink, t, 0.0110f, 0.0720f, 0.0340f, new(0.0420f, -0.0290f));
        return m;
    }

    public override Vector3 Button => new(0.0545f, High(0.0630f) + 0.0040f, 0.0630f);

    public override IEnumerable<Part> Console(Ink ink)
    {
        const float f = 0.1210f;
        var m = new Mesh();
        void Fill(float x0, float x1, float y0, float y1, float z0, float z1, Matter c, float r = 0.0014f, int steps = 2) => m.Block(new((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new(x1 - x0, y1 - y0, z1 - z0), r, c, steps);
        Mesh Shell(float ww, float dd, float r, Matter c, float x, float z, params (float In, float Y)[] up) => new Mesh().Put(new Mesh().Skin([.. up.Select(u => (Mesh.Round(ww - 2 * u.In, dd - 2 * u.In, Math.Max(0.0006f, r - u.In * 0.5f), 7, x, -z), u.Y))], c, true, true), Mesh.Lying);
        // Two shells with a seam. The front of the upper one slopes, and behind it is a raised deck.
        m.Put(Shell(0.200f, 0.242f, 0.0100f, Matter.SnesLight, 0, 0, (0.0040f, 0.0030f), (0.0022f, 0.0045f), (0.0010f, 0.0330f), (0.0018f, 0.0338f)));
        m.Put(Shell(0.196f, 0.238f, 0.0090f, Matter.Hole, 0, 0, (0, 0.0330f), (0, 0.0362f)));
        m.Put(Shell(0.200f, 0.242f, 0.0100f, Matter.SnesLight, 0, 0, (0.0010f, 0.0350f), (0, 0.0358f), (0.0026f, 0.0545f), (0.0036f, 0.0570f), (0.0060f, 0.0584f)));
        m.Put(Shell(0.1880f, 0.1560f, 0.0080f, Matter.SnesLight, 0, -0.0370f, (0, 0.0560f), (0.0030f, 0.0655f), (0.0044f, 0.0690f), (0.0070f, 0.0705f)));
        // Between the deck and the front runs a slope that carries the switches.
        m.Put(new Mesh().Skin([(Tilt(0.0940f, 0.0360f, 0.0855f), -0.0900f), (Tilt(0.0940f, 0.0360f, 0.0855f), 0.0900f)], Matter.SnesLight, true, true), Matrix4x4.CreateRotationY(MathF.PI / 2));
        // The slot in its darker frame, with two flaps a little below.
        m.Put(Shell(0.1500f, 0.0560f, 0.0060f, Matter.SnesLight, 0, -0.0180f, (0, 0.0690f), (0.0012f, 0.0728f), (0.0026f, 0.0740f)));
        m.Put(Shell(0.1430f, 0.0290f, 0.0030f, Matter.SnesDark, 0, -0.0180f, (0, 0.0730f), (0.0004f, 0.0743f), (0.0010f, 0.0746f)));
        Fill(-0.0700f, 0.0700f, 0.0736f, 0.0748f, -0.0292f, -0.0068f, Matter.Hole, 0);
        foreach (var z in new[] { -0.0232f, -0.0128f }) Fill(-0.0590f, 0.0590f, 0.0725f, 0.0751f, z - 0.0048f, z + 0.0048f, Matter.SnesDark, 0.0010f, 1);
        ink.Write(m, "SUPER NINTENDO", 0x6A6872, new(0, 0.0706f, 0.0185f), X, -Z, 0.0088f, true, "Arial", true);
        // Vents at both sides behind.
        foreach (var s in new[] { -1, 1 }) for (var i = 0; i < 11; i++) Fill(s * 0.0730f - 0.0110f, s * 0.0730f + 0.0110f, 0.0700f, 0.0708f, -0.1060f + i * 0.0058f, -0.1034f + i * 0.0058f, Matter.Hole, 0);
        // A darker strip in the middle, that runs down over the front, and the lever that lets the game go.
        m.Put(new Mesh().Block(Vector3.Zero, new(0.0420f, 0.0012f, 0.0480f), 0.0005f, Matter.SnesDark, 1), Sloped(0, 0.0640f));
        m.Put(new Mesh().Block(Vector3.Zero, new(0.0360f, 0.0050f, 0.0200f), 0.0018f, Matter.SnesLight, 2), Sloped(0, 0.0530f, 0.0014f));
        for (var i = 0; i < 4; i++) m.Put(new Mesh().Block(Vector3.Zero, new(0.0280f, 0.0008f, 0.0011f), 0.0003f, Matter.SnesDark, 1), Sloped(0, 0.0475f + i * 0.0032f, 0.0040f));
        // The ditches the two switches move in.
        foreach (var s in new[] { -1, 1 })
        {
            m.Put(new Mesh().Block(Vector3.Zero, new(0.0520f, 0.0010f, 0.0330f), 0.0004f, Matter.SnesDark, 1), Sloped(s * 0.0545f, 0.0600f));
            m.Put(Word(ink, s < 0 ? "POWER" : "RESET", 0x55535C, 0.0050f), Mesh.Lying * Sloped(s * 0.0545f, 0.0800f, 0.0002f));
        }
        m.Put(Word(ink, "EJECT", 0xD8D6DE, 0.0046f), Mesh.Lying * Sloped(0, 0.0800f, 0.0007f));
        // The front: two dark sockets, a grille of ribs along its foot.
        foreach (var s in new[] { -1, 1 })
        {
            m.Put(new Mesh().Plate(Mesh.Round(0.0560f, 0.0170f, 0.0030f), 0.0040f, 0.0010f, Matter.SnesDark), s * 0.0480f, 0.0205f, f - 0.0010f);
            m.Put(new Mesh().Plate(Mesh.Round(0.0480f, 0.0115f, 0.0056f), 0.0014f, 0.0004f, Matter.Rubber), s * 0.0480f, 0.0205f, f + 0.0010f);
            for (var i = 0; i < 7; i++) m.Put(new Mesh().Turned(Matter.Hole, true, false, 16, (0.0021f, 0), (0.0021f, 0.0002f)).Turned(Matter.Metal, true, false, 10, (0.0009f, 0), (0.0009f, 0.0006f)), s * 0.0480f + (i - 3) * 0.0058f + (i > 3 ? 0.0018f : -0.0010f), 0.0205f, f + 0.0017f);
            ink.Write(m, s < 0 ? "1" : "2", 0x55535C, new(s * 0.0480f, 0.0317f, f - 0.0010f), X, Y, 0.0046f);
        }
        for (var i = 0; i < 34; i++) Fill(-0.0925f + i * 0.0056f, -0.0897f + i * 0.0056f, 0.0050f, 0.0108f, f - 0.0040f, f - 0.0002f, Matter.SnesLight, 0.0006f, 1);
        yield return new(m);
        // Power goes away from whoever plays, reset springs back.
        yield return new(Slider(), a => Sloped(-0.0545f, 0.0630f - 0.0070f * a.On, 0.0026f));
        yield return new(Slider(), a => Sloped(0.0545f, 0.0630f - 0.0070f * a.Reset, 0.0026f));
        yield return new(Furniture.Light(0.0020f), _ => Move(-0.0870f, 0.0445f, f - 0.0008f)) { Led = true };
        foreach (var part in Wired(Grips.Bone(ink), -0.22f, new(0.225f, 0.0110f, 0.078f), 0.100f, new(-0.0480f, 0.0205f, f + 0.002f))) yield return part;
        yield return new(new Mesh().Put(new Mesh().Plate(Mesh.Round(0.0480f, 0.0130f, 0.0060f), 0.0220f, 0.0024f, Matter.SnesDark), -0.0480f, 0.0205f, f + 0.0120f));
    }

    /// <summary>The slope behind the front edge, seen from the side.</summary>
    private static float High(float z) => 0.0705f - (z - 0.0360f) / (0.0880f - 0.0360f) * 0.0125f;
    private static Vector2[] Tilt(float _, float back, float front) => [new(-front, 0.0560f), new(-front, High(front)), new(-back, High(back)), new(-back, 0.0560f)];
    private static Matrix4x4 Sloped(float x, float z, float lift = 0) => Matrix4x4.CreateTranslation(0, lift, 0) * Matrix4x4.CreateRotationX(MathF.Atan(0.0125f / 0.0520f)) * Move(x, High(z), z);

    /// <summary>A wide switch with a raised edge that a finger pushes against.</summary>
    private static Mesh Slider()
    {
        var m = new Mesh().Block(Vector3.Zero, new(0.0480f, 0.0052f, 0.0170f), 0.0020f, Matter.SnesPurple, 3);
        m.Block(new(0, 0.0026f, 0.0050f), new(0.0440f, 0.0034f, 0.0044f), 0.0015f, Matter.SnesPurple, 2);
        for (var i = 0; i < 3; i++) m.Block(new(0, 0.0027f, -0.0052f + i * 0.0026f), new(0.0380f, 0.0008f, 0.0010f), 0.0003f, Matter.SnesPurple, 1);
        return m;
    }

}

/// <summary>The grey box with the flap at its front.</summary>
internal sealed class Nes : Kit
{
    public override string Id => "nes";
    public override Vector3 Box => new(0.127f, 0.178f, 0.023f);
    public override uint Band => 0x1B1B1C;
    public override Vector3 MediaSize => new(0.120f, 0.133f, 0.0165f);
    public override float Sticker => 0.0554f / 0.0876f;
    public override bool HasLid => true;
    // It lies on its back, contacts first, and is pushed down when it is in.
    public override Pose Above => new(-0.031f, 0.0700f, 0.215f, -90, 180);
    public override Pose? Between => new(-0.031f, 0.0635f, 0.030f, -90, 180);
    public override Pose Slot => new(-0.031f, 0.0535f, 0.030f, -90, 180);
    public override (Vector3 At, Vector3 To) Close => (new(0.16f, 0.86f, 0.66f), new(-0.02f, 0.585f, 0.0f));
    public override Vector3 Button => new(-0.0570f, 0.02125f, 0.1013f);
    public override (Vector3 At, Vector3 To) Again => (At.At + Button + new Vector3(0.05f, 0.085f, 0.235f), At.At + Button + new Vector3(0.018f, 0.014f, 0));

    public override Mesh Media(Ink ink)
    {
        const float w = 0.120f, h = 0.133f, t = 0.0165f;
        var m = Husk(Mesh.Round(w, h, 0.0022f), t, 0.0014f, Matter.CartGrey, 0.098f, 0.009f, -h / 2);
        // A recess for the sticker, that goes over the top, and grooves beside it.
        Label(m, 0.0161f, 0.0212f, t / 2 + 0.0002f, 0.0554f, 0.0876f, 0.0012f);
        for (var i = 0; i < 19; i++) m.Block(new(-0.0285f, 0.0560f - i * 0.0058f, t / 2 + 0.0001f), new(0.0255f, 0.0016f, 0.0004f), 0, Matter.Hole);
        foreach (var s in new[] { -1, 1 }) m.Block(new(s * 0.0585f, 0.02f, 0), new(0.0035f, 0.070f, t * 0.55f), 0.0006f, Matter.Hole, 1);
        for (var i = 0; i < 3; i++) m.Block(new(0.0161f, -0.0300f - i * 0.0022f, t / 2 + 0.0001f), new(0.0110f - i * 0.003f, 0.0012f, 0.0003f), 0, Matter.Hole);
        Contacts(m, 0.092f, 0.0085f, -h / 2 - 0.0004f, 36);
        Rear(m, ink, t, 0.0260f, 0.0800f, 0.0400f, new(0.0480f, -0.0400f));
        return m;
    }

    public override IEnumerable<Part> Console(Ink ink)
    {
        const float w = 0.256f, d = 0.203f, f = d / 2;
        var m = new Mesh();
        void Fill(float x0, float x1, float y0, float y1, float z0, float z1, Matter c, float r = 0.0014f, int steps = 2) => m.Block(new((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new(x1 - x0, y1 - y0, z1 - z0), r, c, steps);
        // Dark below and getting narrower to the floor, light above, with a shadow between.
        Vector2[] L(float inset) => Mesh.Round(w - 2 * inset, d - 2 * inset, 0.0022f, 3);
        m.Put(new Mesh().Skin([(L(0.0150f), 0.0040f), (L(0.0140f), 0.0052f), (L(0.0022f), 0.0370f), (L(0.0022f), 0.0400f)], Matter.NesDark, true, true), Mesh.Lying);
        Fill(-w / 2 + 0.0035f, w / 2 - 0.0035f, 0.0390f, 0.0420f, -f + 0.0035f, f - 0.0035f, Matter.Hole, 0);
        foreach (var (x, z) in new[] { (-1, -1), (-1, 1), (1, -1), (1, 1) }) m.Put(new Mesh().Turned(Matter.Rubber, true, true, 20, (0.0070f, 0), (0.0070f, 0.0045f)), Lay(x * 0.1000f, 0, z * 0.0740f));
        // The upper shell is open at the front, where the flap is. A black band runs over it at the right.
        const float low = 0.0408f, high = 0.0895f, left = -w / 2, slotL = -0.104f, slotR = 0.0400f, bandL = 0.0480f, bandR = 0.0980f;
        Fill(left, slotL, low, high, -f, f, Matter.NesLight, 0.0016f);
        Fill(slotR, bandL + 0.0010f, low, high, -f, f, Matter.NesLight, 0.0004f);
        Fill(bandR - 0.0010f, w / 2, low, high, -f, f, Matter.NesLight, 0.0016f);
        Fill(slotL - 0.002f, slotR + 0.002f, 0.0815f, high, -f, f - 0.0008f, Matter.NesLight, 0.0010f);
        Fill(slotL - 0.002f, slotR + 0.002f, low, 0.0815f, -f, -0.052f, Matter.NesLight, 0.0010f);
        Fill(slotL, slotR, low - 0.001f, 0.0435f, -0.052f, f - 0.002f, Matter.NesBlack);
        Fill(slotL, slotR, 0.043f, 0.083f, -0.0535f, -0.0515f, Matter.Hole, 0);
        foreach (var x in new[] { slotL + 0.0003f, slotR - 0.0003f }) Fill(x - 0.0006f, x + 0.0006f, 0.043f, 0.083f, -0.052f, f - 0.004f, Matter.NesBlack, 0);
        // The band: black at the back and down the front, light ribs across its middle.
        Fill(bandL, bandR, low, high - 0.0010f, -f + 0.0006f, f - 0.0008f, Matter.NesBlack, 0.0012f);
        for (var i = 0; i < 21; i++) Fill(bandL + 0.0002f, bandR - 0.0002f, high - 0.0030f, high + 0.0002f, -0.0560f + i * 0.0056f, -0.0524f + i * 0.0056f, Matter.NesLight, 0.0005f, 1);
        // It goes on below, around the two sockets.
        Fill(bandL, bandR, 0.0050f, 0.0420f, f - 0.0300f, f - 0.0012f, Matter.NesBlack, 0.0010f);
        foreach (var s in new[] { 0, 1 })
        {
            var x = 0.0610f + s * 0.0240f;
            var mouth = new Mesh().Plate(Soften([new(0.0090f, -0.0140f), new(0.0090f, 0.0140f), new(-0.0045f, 0.0140f), new(-0.0090f, 0.0095f), new(-0.0090f, -0.0140f)], 0.0010f), 0.0026f, 0.0006f, Matter.Rubber);
            m.Put(mouth, x, 0.0230f, f - 0.0008f);
            for (var i = 0; i < 7; i++) m.Put(new Mesh().Turned(Matter.Hole, true, false, 14, (0.0019f, 0), (0.0019f, 0.0002f)).Turned(Matter.Metal, true, false, 10, (0.0009f, 0), (0.0009f, 0.0008f)), x + (i < 3 ? -0.0042f : 0.0042f), (i < 3 ? 0.0295f - i * 0.0062f : 0.0325f - (i - 3) * 0.0062f), f + 0.0005f);
            ink.Write(m, s == 0 ? "1" : "2", 0xC0342C, new(x, 0.0400f, f - 0.0012f), X, Y, 0.0040f);
        }
        // A plate with the two switches and the light.
        Fill(-0.1120f, -0.0400f, 0.0110f, 0.0315f, f - 0.0100f, f - 0.0040f, Matter.NesDark, 0.0012f);
        foreach (var x in new[] { -0.0860f, -0.0570f }) Fill(x - 0.0128f, x + 0.0128f, 0.0135f, 0.0290f, f - 0.0060f, f - 0.0036f, Matter.Hole, 0.0004f, 1);
        yield return new(m);
        Mesh Key(string word)
        {
            var key = new Mesh().Block(Vector3.Zero, new(0.0240f, 0.0140f, 0.0080f), 0.0018f, Matter.NesDark, 3);
            ink.Write(key, word, 0xC0342C, new(0, 0, 0.0040f), X, Y, 0.0042f);
            return key;
        }
        yield return new(Key("POWER"), a => Move(-0.0860f, 0.02125f, f - 0.0010f - 0.0026f * a.On));
        yield return new(Key("RESET"), a => Move(-0.0570f, 0.02125f, f - 0.0010f - 0.0030f * a.Reset));
        yield return new(Furniture.Light(0.0021f), _ => Move(-0.1050f, 0.0215f, f - 0.0040f)) { Led = true };
        // The flap turns up about its upper edge. It has a lip along its foot and red words.
        var flap = new Mesh();
        flap.Block(new((slotL + slotR) / 2, -0.0195f, 0.0012f), new(slotR - slotL - 0.0012f, 0.0405f, 0.0042f), 0.0012f, Matter.NesLight, 2);
        flap.Block(new((slotL + slotR) / 2, -0.0120f, 0.0032f), new(slotR - slotL - 0.0080f, 0.0006f, 0.0006f), 0, Matter.Hole);
        flap.Block(new((slotL + slotR) / 2, -0.0375f, 0.0036f), new(slotR - slotL - 0.0012f, 0.0040f, 0.0036f), 0.0012f, Matter.NesLight, 2);
        ink.Write(flap, "NINTENDO", 0xC0342C, new(slotL + 0.0310f, -0.0205f, 0.0033f), X, Y, 0.0105f, true, "Arial");
        ink.Write(flap, "ENTERTAINMENT SYSTEM", 0xC0342C, new(slotL + 0.0385f, -0.0295f, 0.0033f), X, Y, 0.0064f, true, "Arial", true);
        yield return new(flap, a => Matrix4x4.CreateRotationX(-1.52f * a.Lid) * Move(0, 0.0815f, f - 0.0030f));
        foreach (var part in Wired(Grips.Brick(ink), -0.16f, new(0.262f, 0.0094f, 0.075f), w / 2, new(0.0610f, 0.0230f, f + 0.002f))) yield return part;
        yield return new(new Mesh().Block(new(0.0610f, 0.0230f, f + 0.0080f), new(0.0165f, 0.0260f, 0.0190f), 0.0020f, Matter.Rubber, 2));
    }
}

/// <summary>What the handhelds have in common: they lean on a small wooden stand, turned to whoever looks.</summary>
internal abstract class Handheld : Kit
{
    /// <summary>Their own shape, standing with the screen to the front around their middle.</summary>
    protected abstract float High { get; }
    protected virtual float Deep => 0.028f;
    protected const float Lean = -17;
    public override Pose At => new(0, Plan.TableY, 0.005f);
    protected Pose Held => new(0, High / 2 * MathF.Cos(Lean * MathF.PI / 180) + 0.018f, 0, Lean);
    /// <summary>The game in its slot at the back of the upper edge, its sticker away from the player.</summary>
    protected abstract Vector3 SlotAt { get; }
    public override Pose Slot => new Pose(SlotAt, Pose.Turned(0, 180)).In(Held);
    public override Pose Above => new Pose(SlotAt + new Vector3(0, 0.062f, 0), Pose.Turned(0, 180)).In(Held);
    public override (Vector3 At, Vector3 To) Close => (new(0.10f, 0.80f, 0.40f), new(0.0f, 0.62f, 0.0f));
    public override (Vector3 At, Vector3 To) Ready => (new(0.045f, 0.735f, 0.47f), new(0.0f, 0.590f, 0.0f));
    /// <summary>The middle of the glass and half its size, seen from the middle of the device.</summary>
    protected abstract (Vector3 At, float HalfW, float HalfH) Glass { get; }
    public override (Pose Middle, float HalfW, float HalfH)? Own => (new Pose(Glass.At, Quaternion.Identity).In(Held), Glass.HalfW, Glass.HalfH);

    protected abstract Mesh Body(Ink ink);
    protected abstract Vector3 Led { get; }
    protected abstract IEnumerable<(Mesh Shape, Func<Act, Vector3> At)> Moving();
    /// <summary>Its power switch, seen from the middle of the device. None of them has a reset button.</summary>
    protected abstract Vector3 Power { get; }
    public override bool HasReset => false;
    public override Vector3 Button => new Pose(Power, Quaternion.Identity).In(Held).At;
    public override (Vector3 At, Vector3 To) Again
    {
        get
        {
            var to = At.At + Vector3.Lerp(Held.At, Button, 0.75f);
            return (to + new Vector3(Math.Sign(Power.X) * 0.045f, 0.060f, 0.185f), to);
        }
    }

    public override IEnumerable<Part> Console(Ink ink)
    {
        yield return new(Body(ink), _ => Held.Matrix);
        yield return new(Furniture.Pane(Glass.HalfW, Glass.HalfH, 1.0f, 2), _ => new Pose(Glass.At, Quaternion.Identity).In(Held).Matrix) { Screen = true };
        yield return new(Furniture.Light(0.0014f), _ => new Pose(Led, Quaternion.Identity).In(Held).Matrix) { Led = true };
        foreach (var (shape, at) in Moving()) yield return new(shape, a => new Pose(at(a), Quaternion.Identity).In(Held).Matrix);
        // The stand: a block with a ledge, and a back to lean on.
        var stand = new Mesh();
        stand.Block(new(0, 0.007f, -0.018f), new(0.105f, 0.014f, 0.085f), 0.003f, Matter.DarkWood, 2);
        stand.Block(new(0, 0.0175f, 0.0185f), new(0.105f, 0.009f, 0.007f), 0.002f, Matter.DarkWood, 2);
        yield return new(stand);
        yield return new(new Mesh().Block(new(0, 0, -Deep / 2 - 0.0055f), new(0.060f, High * 0.62f, 0.008f), 0.002f, Matter.DarkWood, 2), _ => new Pose(0, -High * 0.14f, 0).In(Held).Matrix);
    }
}

internal sealed class GameBoy : Handheld
{
    public override string Id => "gb";
    public override Vector3 Box => new(0.125f, 0.125f, 0.024f);
    public override uint Band => 0x6E6E74;
    public override Vector3 MediaSize => new(0.057f, 0.065f, 0.0078f);
    public override float Sticker => 0.0423f / 0.0371f;
    protected override float High => 0.148f;
    protected override float Deep => 0.030f;
    protected override Vector3 SlotAt => new(0, 0.0500f, -0.0085f);
    protected override (Vector3, float, float) Glass => (new(0, 0.0330f, 0.0158f), 0.0235f, 0.02115f);
    protected override Vector3 Led => new(-0.0335f, 0.0395f, 0.0150f);
    public override Mesh Media(Ink ink) => Pak(ink, Matter.GbCart);

    internal static Mesh Pak(Ink ink, Matter c)
    {
        const float w = 0.057f, h = 0.065f, t = 0.0078f;
        // One of its upper corners is lower than the rest.
        Vector2[] line = Soften([new(w / 2, -h / 2), new(w / 2, h / 2 - 0.0045f), new(w / 2 - 0.0035f, h / 2 - 0.0045f), new(w / 2 - 0.0035f, h / 2), new(-w / 2, h / 2), new(-w / 2, -h / 2)], 0.0012f);
        var m = Husk(line, t, 0.0010f, c, 0.046f, 0.0042f, -h / 2);
        for (var i = 0; i < 3; i++) foreach (var s in new[] { -1, 1 }) m.Block(new(s * 0.0215f, 0.0295f - i * 0.0026f, t / 2 + 0.0001f), new(0.0100f, 0.0012f, 0.0003f), 0, Matter.Hole);
        m.Put(new Mesh().Plate(Mesh.Round(0.030f, 0.0078f, 0.0038f), 0.0008f, 0.0003f, c), -0.0005f, 0.0268f, t / 2);
        Label(m, 0, -0.0055f, t / 2 + 0.0002f, 0.0423f, 0.0371f, 0.0010f);
        m.Block(new(0, -0.0280f, t / 2 + 0.0001f), new(0.0070f, 0.0030f, 0.0003f), 0, Matter.Hole);
        Contacts(m, 0.042f, 0.0040f, -h / 2 - 0.0003f, 32);
        Rear(m, ink, t, 0.0080f, 0.0440f, 0.0220f, new(0, -0.0130f), 0.0022f);
        return m;
    }

    protected override Mesh Body(Ink ink)
    {
        const float w = 0.090f, h = 0.148f, t = 0.030f;
        // Its lower right corner is much rounder than the others.
        var line = new List<Vector2>();
        foreach (var (cx, cy, r) in new[] { (1, 1, 0.0045f), (-1, 1, 0.0045f), (-1, -1, 0.0045f), (1, -1, 0.0200f) })
            for (var i = 0; i <= 8; i++) { var a = MathF.PI / 2 * ((cx, cy) switch { (1, 1) => 0, (-1, 1) => 1, (-1, -1) => 2, _ => 3 } + i / 8f); line.Add(new(cx * (w / 2 - r) + r * MathF.Cos(a), cy * (h / 2 - r) + r * MathF.Sin(a))); }
        var m = new Mesh().Plate([.. line], t, 0.0030f, Matter.DmgGrey, 4);
        m.Block(new(0, h / 2 - 0.0085f, t / 2), new(w - 0.001f, 0.0009f, 0.0004f), 0, Matter.Hole);
        foreach (var s in new[] { -1, 1 }) m.Block(new(s * 0.0372f, h / 2 - 0.0042f, t / 2), new(0.0009f, 0.0084f, 0.0004f), 0, Matter.Hole);
        // The frame of the screen, also with one round corner.
        Vector2[] frame = [.. Mesh.Round(0.0775f, 0.0590f, 0.0040f, 8).Select(p => p)];
        for (var i = 27; i < 36; i++) { var a = MathF.PI / 2 * (3 + (i - 27) / 8f); frame[i] = new(0.0775f / 2 - 0.0125f + 0.0125f * MathF.Cos(a), -0.0590f / 2 + 0.0125f + 0.0125f * MathF.Sin(a)); }
        m.Put(new Mesh().Plate(frame, 0.0016f, 0.0006f, Matter.DmgDark), 0, 0.0325f, t / 2 - 0.0002f);
        m.Block(new(-0.0215f, 0.0580f, t / 2 + 0.0006f), new(0.0265f, 0.0006f, 0.0003f), 0, Matter.DmgMagenta);
        m.Block(new(0.0330f, 0.0580f, t / 2 + 0.0006f), new(0.0070f, 0.0006f, 0.0003f), 0, Matter.DmgMagenta);
        m.Block(new(-0.0215f, 0.0565f, t / 2 + 0.0006f), new(0.0265f, 0.0006f, 0.0003f), 0, Matter.GbaShell);
        m.Block(new(0.0330f, 0.0565f, t / 2 + 0.0006f), new(0.0070f, 0.0006f, 0.0003f), 0, Matter.GbaShell);
        ink.Write(m, "DOT MATRIX WITH STEREO SOUND", 0xC8C8D0, new(0.0108f, 0.0573f, t / 2 + 0.0007f), X, Y, 0.0028f, false);
        ink.Write(m, "BATTERY", 0xC8C8D0, new(-0.0320f, 0.0350f, t / 2 + 0.0007f), X, Y, 0.0024f, false);
        ink.Write(m, "GAME BOY", 0x2B2E7A, new(-0.0165f, -0.0035f, t / 2), X, Y, 0.0075f, true, "Arial", true);
        m.Put(new Mesh().Turned(Matter.DmgGrey, false, false, 30, (0.0135f, 0), (0.0132f, 0.0003f), (0.0126f, 0.0001f)), -0.0265f, -0.0265f, t / 2 - 0.0001f);
        m.Put(Grips.Key(CrossLine(0.0215f, 0.0072f, 0.0009f), 0.0030f, 0.0010f, Matter.Rubber), -0.0265f, -0.0265f, t / 2);
        // The seam around it, and ribs for the fingers low at its right side.
        m.Put(new Mesh().Plate(Inset([.. line], -0.0001f), 0.0008f, 0.0001f, Matter.Hole, 1), 0, 0, -0.0010f);
        for (var i = 0; i < 9; i++) foreach (var s in new[] { -1, 1 }) m.Block(new(s * w / 2, -0.0080f - i * 0.0036f, -0.0070f), new(0.0014f, 0.0018f, 0.0090f), 0.0005f, Matter.DmgGrey, 1);
        foreach (var (x, y, n) in new[] { (0.0180f, -0.0295f, "B"), (0.0335f, -0.0235f, "A") })
        {
            m.Put(Grips.Button(0.0053f, 0.0030f, Matter.DmgMagenta, 0.0003f), x, y, t / 2);
            ink.Write(m, n, 0x2B2E7A, new(x + 0.003f, y - 0.0088f, t / 2), X, Y, 0.0036f);
        }
        var slant = Matrix4x4.CreateRotationZ(0.42f);
        foreach (var (x, n) in new[] { (-0.0140f, "SELECT"), (0.0020f, "START") })
        {
            m.Put(new Mesh().Plate(Mesh.Round(0.0098f, 0.0030f, 0.0015f), 0.0030f, 0.0010f, Matter.ButtonGrey), slant * Matrix4x4.CreateTranslation(x, -0.0510f, t / 2 + 0.0004f));
            ink.Write(m, n, 0x2B2E7A, new(x + 0.0018f, -0.0553f, t / 2), Vector3.TransformNormal(X, slant), Vector3.TransformNormal(Y, slant), 0.0027f);
        }
        for (var i = 0; i < 6; i++) m.Put(new Mesh().Plate(Mesh.Round(0.0022f, 0.0190f, 0.0011f), 0.0004f, 0, Matter.Hole, 1), Matrix4x4.CreateRotationZ(0.50f) * Matrix4x4.CreateTranslation(0.0135f + i * 0.0043f, -0.0595f + i * 0.0021f, t / 2));
        return m;
    }

    protected override Vector3 Power => new(-0.0270f, 0.0752f, 0.0050f);
    protected override IEnumerable<(Mesh, Func<Act, Vector3>)> Moving() { yield return (new Mesh().Block(Vector3.Zero, new(0.0085f, 0.0040f, 0.0060f), 0.0008f, Matter.ButtonGrey, 1), a => Power + X * (0.0070f * a.On)); }
}

internal sealed class GameBoyColor : Handheld
{
    public override string Id => "gbc";
    public override Vector3 Box => new(0.125f, 0.125f, 0.024f);
    public override uint Band => 0x4B2F8E;
    public override Vector3 MediaSize => new(0.057f, 0.065f, 0.0078f);
    public override float Sticker => 0.0423f / 0.0371f;
    protected override float High => 0.1335f;
    protected override float Deep => 0.027f;
    protected override Vector3 SlotAt => new(0, 0.0420f, -0.0075f);
    protected override (Vector3, float, float) Glass => (new(0, 0.0310f, 0.0141f), 0.0220f, 0.0198f);
    protected override Vector3 Led => new(-0.0300f, 0.0400f, 0.0141f);
    // At its right side.
    protected override Vector3 Power => new(0.0393f, 0.0270f, 0.0020f);
    protected override IEnumerable<(Mesh, Func<Act, Vector3>)> Moving() { yield return (new Mesh().Block(Vector3.Zero, new(0.0040f, 0.0085f, 0.0060f), 0.0008f, Matter.ButtonGrey, 1), a => Power + Y * (0.0070f * a.On)); }
    public override Mesh Media(Ink ink) => GameBoy.Pak(ink, Matter.GbcCart);

    protected override Mesh Body(Ink ink)
    {
        const float w = 0.0780f, h = 0.1335f, t = 0.027f, top = t / 2;
        // Straight sides, and a foot that is a wide bow.
        var line = new List<Vector2> { new(w / 2, -h / 2 + 0.0110f), new(w / 2, h / 2), new(-w / 2, h / 2), new(-w / 2, -h / 2 + 0.0110f) };
        for (var i = 1; i < 14; i++) { var u = -1 + i / 7f; line.Add(new(u * w / 2, -h / 2 + 0.0110f * MathF.Pow(Math.Abs(u), 2.6f))); }
        var m = new Mesh().Plate(Soften([.. line], 0.0065f, 5), t, 0.0050f, Matter.GbcShell, 5);
        // The seam around it, and the darker window with its bow below.
        var seam = new Mesh().Plate(Inset(Soften([.. line], 0.0065f, 5), -0.0001f), 0.0008f, 0.0001f, Matter.Hole, 1);
        m.Put(seam, 0, 0, -0.0010f);
        var window = new List<Vector2> { new(0.0345f, 0.0050f), new(0.0345f, 0.0605f), new(-0.0345f, 0.0605f), new(-0.0345f, 0.0050f) };
        for (var i = 1; i < 12; i++) { var u = -1 + i / 6f; window.Add(new(u * 0.0345f, 0.0050f - 0.0070f * (1 - u * u))); }
        m.Put(new Mesh().Plate(Soften([.. window], 0.0055f, 5), 0.0014f, 0.0005f, Matter.GbaGlass), 0, 0, top - 0.0004f);
        ink.Write(m, "GAME BOY", 0xC9CBD4, new(-0.0085f, 0.0040f, top + 0.0006f), X, Y, 0.0056f, true, "Arial", true);
        var at = 0.0110f;
        foreach (var (c, k) in new[] { ("C", 0xE0453Au), ("O", 0x7C5BD0u), ("L", 0x5DBB4Au), ("O", 0xE8B53Au), ("R", 0x3FA0DAu) }) { ink.Write(m, c, k, new(at, 0.0040f, top + 0.0006f), X, Y, 0.0056f, true, "Arial"); at += 0.0040f; }
        ink.Write(m, "POWER", 0xC9CBD4, new(-0.0285f, 0.0345f, top + 0.0006f), X, Y, 0.0024f, false);
        for (var i = 0; i < 3; i++) ink.Write(m, ")", 0xC9CBD4, new(-0.0272f + i * 0.0014f, 0.0400f, top + 0.0006f), X, Y, 0.0030f, false);
        // The cross in a shallow round, two buttons, two small keys.
        m.Put(new Mesh().Turned(Matter.GbcShell, false, false, 48, (0.0135f, 0), (0.0131f, 0.0005f), (0.0124f, 0.0001f)), -0.0225f, -0.0215f, top);
        m.Put(Grips.Key(CrossLine(0.0205f, 0.0068f, 0.0009f), 0.0026f, 0.0010f, Matter.Rubber), -0.0225f, -0.0215f, top);
        foreach (var (x, y, n) in new[] { (0.0140f, -0.0245f, "B"), (0.0285f, -0.0195f, "A") }) m.Put(Grips.Button(0.0050f, 0.0026f, Matter.Rubber, 0, 0.0003f), x, y, top).Put(Word(ink, n, 0x9A9AA2, 0.0044f), x, y, top + 0.0030f);
        foreach (var (x, n) in new[] { (-0.0080f, "SELECT"), (0.0065f, "START") })
        {
            m.Put(Grips.Key(Mesh.Round(0.0082f, 0.0034f, 0.0017f), 0.0016f, 0.0008f, Matter.Rubber), x, -0.0430f, top);
            m.Put(Word(ink, n, 0x17474B, 0.0026f), x, -0.0472f, top);
        }
        // Rings of holes for the sound.
        m.Put(new Mesh().Turned(Matter.Hole, true, false, 12, (0.0009f, 0), (0.0009f, 0.0002f)), 0.0255f, -0.0480f, top);
        foreach (var (r, n) in new[] { (0.0032f, 6), (0.0064f, 12) }) for (var i = 0; i < n; i++) m.Put(new Mesh().Turned(Matter.Hole, true, false, 12, (0.0009f, 0), (0.0009f, 0.0002f)), 0.0255f + r * MathF.Cos(i * MathF.Tau / n), -0.0480f + r * MathF.Sin(i * MathF.Tau / n), top);
        return m;
    }
}

internal sealed class GameBoyAdvance : Handheld
{
    public override string Id => "gba";
    public override Vector3 Box => new(0.125f, 0.125f, 0.024f);
    public override uint Band => 0x3B34A0;
    public override Vector3 MediaSize => new(0.057f, 0.0345f, 0.0078f);
    public override float Sticker => 0.0414f / 0.0224f;
    protected override float High => 0.082f;
    protected override float Deep => 0.0245f;
    protected override Vector3 SlotAt => new(0, 0.0310f, -0.0060f);
    protected override (Vector3, float, float) Glass => (new(0, 0.0030f, 0.0131f), 0.0306f, 0.0204f);
    protected override Vector3 Led => new(0.0530f, 0.0205f, 0.0122f);
    // At the left of its lower edge.
    protected override Vector3 Power => new(-0.0600f, -0.0322f, 0.0020f);
    protected override IEnumerable<(Mesh, Func<Act, Vector3>)> Moving() { yield return (new Mesh().Block(Vector3.Zero, new(0.0080f, 0.0050f, 0.0060f), 0.0008f, Matter.ButtonWhite, 1), a => Power + new Vector3(0.0065f, -0.0020f, 0) * a.On); }

    public override Mesh Media(Ink ink)
    {
        const float w = 0.057f, h = 0.0345f, t = 0.0078f;
        Vector2[] line = Soften([new(w / 2 - 0.0020f, -h / 2), new(w / 2 - 0.0020f, 0.0080f), new(w / 2, 0.0095f), new(w / 2, h / 2), new(-w / 2, h / 2), new(-w / 2, 0.0095f), new(-w / 2 + 0.0020f, 0.0080f), new(-w / 2 + 0.0020f, -h / 2)], 0.0012f);
        var m = Husk(line, t, 0.0010f, Matter.GbcCart, 0.046f, 0.0042f, -h / 2);
        Label(m, 0, -0.0014f, t / 2 + 0.0002f, 0.0414f, 0.0224f, 0.0014f);
        m.Block(new(0, 0.0146f, t / 2 + 0.0001f), new(0.030f, 0.0010f, 0.0003f), 0, Matter.Hole);
        Contacts(m, 0.042f, 0.0040f, -h / 2 - 0.0003f, 32);
        Rear(m, ink, t, 0.0030f, 0.0360f, 0.0170f, new(0.0225f, 0.0030f), 0.0018f);
        return m;
    }

    protected override Mesh Body(Ink ink)
    {
        const float t = 0.0245f, top = t / 2;
        // A wide middle, shoulders that slope down to the hands, and a foot that is a bow.
        Vector2[] half = [new(0.0300f, -0.0400f), new(0.0560f, -0.0350f), new(0.0690f, -0.0250f), new(0.0722f, 0.0000f), new(0.0700f, 0.0240f), new(0.0560f, 0.0330f), new(0.0400f, 0.0360f), new(0.0330f, 0.0405f)];
        var line = Soften([.. half, .. half.Reverse().Select(p => new Vector2(-p.X, p.Y))], 0.0130f, 7);
        var m = new Mesh().Plate(line, t, 0.0060f, Matter.GbaShell, 6);
        // White edges on both sides, that are the shoulder keys above.
        foreach (var s in new[] { -1, 1 })
        {
            Vector2[] rim = [new(0.0430f, 0.0340f), new(0.0560f, 0.0300f), new(0.0665f, 0.0220f), new(0.0690f, 0.0000f), new(0.0660f, -0.0230f), new(0.0610f, -0.0280f), new(0.0665f, -0.0275f), new(0.0722f, -0.0210f), new(0.0752f, 0.0000f), new(0.0730f, 0.0260f), new(0.0600f, 0.0362f), new(0.0440f, 0.0385f)];
            var edge = Soften(s > 0 ? rim : [.. rim.Reverse().Select(p => new Vector2(-p.X, p.Y))], 0.0060f, 5);
            m.Put(new Mesh().Plate(edge, 0.0125f, 0.0024f, Matter.ButtonWhite), 0, 0, -0.0035f);
        }
        var window = new List<Vector2> { new(0.0410f, -0.0215f), new(0.0420f, 0.0290f), new(-0.0420f, 0.0290f), new(-0.0410f, -0.0215f) };
        for (var i = 1; i < 12; i++) { var u = -1 + i / 6f; window.Add(new(u * 0.0410f, -0.0215f - 0.0060f * (1 - u * u))); }
        m.Put(new Mesh().Plate(Soften([.. window], 0.0070f, 6), 0.0016f, 0.0006f, Matter.GbaGlass), 0, 0, top - 0.0002f);
        ink.Write(m, "GAME BOY", 0xD8DAE4, new(-0.0125f, -0.0222f, top + 0.0006f), X, Y, 0.0050f, true, "Arial", true);
        ink.Write(m, "ADVANCE", 0xAEB2C4, new(0.0145f, -0.0222f, top + 0.0006f), X, Y, 0.0050f, false, "Arial", true);
        m.Put(new Mesh().Turned(Matter.GbaShell, false, false, 48, (0.0128f, 0), (0.0124f, 0.0005f), (0.0118f, 0.0001f)), -0.0560f, 0.0120f, top);
        m.Put(Grips.Key(CrossLine(0.0190f, 0.0064f, 0.0009f), 0.0026f, 0.0010f, Matter.ButtonWhite), -0.0560f, 0.0120f, top);
        foreach (var (x, y, n) in new[] { (0.0500f, 0.0020f, "B"), (0.0635f, 0.0065f, "A") }) m.Put(Grips.Button(0.0048f, 0.0024f, Matter.ButtonWhite, 0, 0.0003f), x, y, top).Put(Word(ink, n, 0x8A8A92, 0.0042f), x, y, top + 0.0028f);
        foreach (var (y, n) in new[] { (-0.0065f, "START"), (-0.0145f, "SELECT") })
        {
            m.Put(new Mesh().Plate(Mesh.Round(0.0170f, 0.0062f, 0.0031f), 0.0006f, 0.0003f, Matter.GbaShell), Matrix4x4.CreateRotationZ(-0.35f) * Move(-0.0520f, y, top));
            m.Put(Grips.Button(0.0023f, 0.0014f, Matter.ButtonWhite, 0, 0.0002f), -0.0470f, y - 0.0018f, top + 0.0002f);
            m.Put(Word(ink, n, 0xB4B2DC, 0.0024f), Matrix4x4.CreateRotationZ(-0.35f) * Move(-0.0555f, y + 0.0013f, top + 0.0003f));
        }
        for (var i = 0; i < 5; i++) m.Put(new Mesh().Plate(Mesh.Round(0.0130f, 0.0012f, 0.0006f), 0.0004f, 0, Matter.Hole, 1), 0.0555f - i * 0.0006f, -0.0125f - i * 0.0030f, top);
        ink.Write(m, "POWER", 0xB4B2DC, new(0.0610f, 0.0205f, top), X, Y, 0.0024f, false);
        return m;
    }
}
