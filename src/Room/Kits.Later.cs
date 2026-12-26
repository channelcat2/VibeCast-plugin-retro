using System.Numerics;

namespace VibeCast.Retro.Room.Kits;

/// <summary>The dark console with a hump in its bent front, two round feet that come out of its front corners, and a sunken tongue that takes the cartridge.</summary>
internal sealed class Nintendo64 : Kit
{
    public override string Id => "n64";
    public override Vector3 Box => new(0.178f, 0.127f, 0.030f);
    public override BoxStyle Style => BoxStyle.End;
    public override uint Band => 0xA8201F;
    public override Vector3 MediaSize => new(0.116f, 0.0777f, 0.0190f);
    public override float Sticker => 56.8f / 64.0f;
    public override Pose Slot => new(0, 0.0690f, SlotZ);
    public override Pose Above => new(0, 0.1650f, SlotZ);
    public override Vector3 Lift => new(0.030f, 0.095f, 0);

    public override string[] Forms => ["", "pair"];
    public override Mesh Media(Ink ink, string form, bool near) => Carts.N64(ink, near, form == "pair");

    private const float SlotZ = -0.0330f, Back = -0.0950f, Tongue = 0.0560f, Seam = 0.0330f, FootX = 0.1040f, FootZ = 0.0670f, SwitchX = 0.0680f, SwitchZ = 0.0580f;
    public override Vector3 Button => new(SwitchX, Top(SwitchX, SwitchZ), SwitchZ);

    /// <summary>The wings are nearly flat. Between them is a hump, high at the front, which runs out towards the back.</summary>
    private static float Top(float x, float z)
    {
        var hump = 0.5f + 0.5f * MathF.Cos(MathF.PI * Math.Min(1, Math.Abs(x) / 0.0820f));
        return 0.0575f - 0.0055f * Ease.Soft(z, Back, 0.09f) + 0.0205f * hump * Ease.Soft(z, -0.0350f, 0.0850f);
    }
    /// <summary>The front is a little bent.</summary>
    private static float Front(float x) => 0.0910f - 0.92f * x * x;
    private static float Port(int s) => (s < 2 ? -1 : 1) * (s is 0 or 3 ? 0.0655f : 0.0375f);

    public override IEnumerable<Part> Console(Ink ink)
    {
        // Shapes are made lying on their back: x to the right, y away from whoever plays, z up.
        var plan = new List<Vector2> { new(0.1130f, -Back), new(-0.1130f, -Back) };
        for (var i = 0; i <= 24; i++) { var x = -0.1185f * (1 - i / 12f); plan.Add(new(x, -Front(x))); }
        var line = Corners([.. plan], 0.0200f);
        var body = Clay.Loaf(line, _ => 0.0100f, q => Top(q.X, -q.Y), 0.0042f, 0.0030f);
        // The tongue: sunken, with a round front under the hump, and wider at the back.
        var tongue = new List<Vector2> { new(0.0800f, 0.1100f), new(-0.0800f, 0.1100f), new(-0.0680f, 0.0300f) };
        for (var i = 0; i <= 20; i++) { var t = MathF.PI * i / 20; tongue.Add(new(-0.0670f * MathF.Cos(t), 0.0130f - 0.0215f * MathF.Pow(Math.Max(0, MathF.Sin(t)), 0.8f))); }
        tongue.Add(new(0.0680f, 0.0300f));
        body = Clay.Cut(0.0040f, body, Clay.Loaf([.. tongue], _ => Tongue, _ => 0.12f, 0.0020f));
        // The hole for the cartridge, whose front is bent.
        Vector2[] mouth = Soften([new(0.0640f, 0.0465f), new(-0.0640f, 0.0465f), new(-0.0620f, 0.0215f), new(-0.0300f, 0.0193f), new(0.0300f, 0.0193f), new(0.0620f, 0.0215f)], 0.0060f, 5);
        body = Clay.Cut(0.0012f, body, Clay.Loaf(mouth, _ => 0.0400f, _ => 0.12f, 0.0008f));
        // The hollows of the two switches run out towards the back.
        body = Clay.Cut(0.0016f, body, Clay.Loaf(Mesh.Round(0.0205f, 0.0370f, 0.0100f, 8, SwitchX, -SwitchZ + 0.0035f), q => Top(q.X, -q.Y) - 0.0030f * Ease.Soft(1 - (q.Y + SwitchZ - 0.0080f) / 0.0150f), _ => 0.12f, 0.0006f));
        // A foot is round at the front and runs out along the side. Its top is a shelf that rises towards the body.
        var sole = new List<Vector2> { new(0.1125f, -0.0080f), new(0.0980f, -0.0080f), new(0.0800f, -FootZ + 0.0060f) };
        for (var i = 0; i <= 24; i++) { var t = MathF.PI * (1.04f + 1.02f * i / 24); sole.Add(new(FootX + 0.0262f * MathF.Cos(t), -FootZ + 0.0262f * MathF.Sin(t))); }
        var foot = Clay.Loaf([.. sole], _ => 0.0072f, q => 0.0420f + 0.0060f * Ease.Soft(1 - (Vector2.Distance(q, new(FootX - 0.004f, -FootZ + 0.006f)) - 0.0060f) / 0.0190f) * Ease.Soft(1 - (q.X - 0.096f) / 0.024f), 0.0024f, 0.0006f);
        var half = Clay.Join(0.0016f, body, foot);
        var shell = Clay.Twice(half);
        // At the back are the bays of the power supply and of the cable to the television.
        var form = Clay.Cut(0.0010f, shell, Clay.Block(new(-0.0250f, -Back, 0.0270f), new(0.1240f, 0.0500f, 0.0380f), 0.0020f), Clay.Block(new(0.0790f, -Back, 0.0240f), new(0.0400f, 0.0300f, 0.0200f), 0.0020f));
        bool Deep(Vector3 p) => p.Y is > 0.0705f and < 0.0935f && p.Z is > 0.0105f and < 0.0455f && p.X is > -0.0868f and < 0.0985f || p.Z < 0.0500f && Math.Abs(p.X) < 0.0645f && p.Y is > 0.0185f and < 0.0475f;
        var m = new Mesh().Put(Clay.Cast(form, new(-0.134f, -0.097f, 0.004f), new(0.134f, 0.099f, 0.077f), 0.0013f, p => Deep(p) ? Matter.GenBlack : Matter.N64Shell), Mesh.Lying);
        Matrix4x4 On(float x, float z, float lift = 0) => Clay.On(form, x, -z, lift) * Mesh.Lying;

        // Thin lines on the skin: around the body where its halves meet, and around the cover over the memory.
        void Groove(IReadOnlyList<Vector3> way, float wide, bool closed)
        {
            var cut = new Mesh();
            var skin = way.Select(p => { for (var i = 0; i < 12; i++) p -= Clay.Normal(shell, p) * shell(p) * 0.9f; return p; }).ToArray();
            for (var i = 0; i < skin.Length; i++)
            {
                var (before, after) = (skin[closed ? (i + skin.Length - 1) % skin.Length : Math.Max(0, i - 1)], skin[closed ? (i + 1) % skin.Length : Math.Min(skin.Length - 1, i + 1)]);
                var n = Clay.Normal(shell, skin[i]);
                var across = Vector3.Normalize(Vector3.Cross(n, after - before)) * wide / 2;
                foreach (var s in new[] { -1, 1 }) cut.Vertices.Add(new(skin[i] + n * 0.00025f + across * s, n, default, (int)Matter.Hole));
                if (i == skin.Length - 1 && !closed) break;
                var (a, b) = (2 * i, 2 * ((i + 1) % skin.Length));
                cut.Indices.AddRange([a, b + 1, a + 1, a, b, b + 1]);
            }
            m.Put(cut, Mesh.Lying);
        }
        List<Vector3> Around(float high)
        {
            // From the middle outwards until it is out of the shape, all the way round.
            var way = new List<Vector3>();
            for (var i = 0; i < 480; i++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * i / 480);
                var r = 0.180f;
                for (var k = 0; k < 160 && shell(new(r * cos, r * sin, high)) is var d && d > 0.00005f; k++) r -= d * 0.6f;
                way.Add(new(r * cos, r * sin, high));
            }
            return way;
        }
        Groove([.. Around(Seam).Where(p => p.Y < 0.080f || Math.Abs(p.X) > 0.101f).OrderBy(p => (MathF.Atan2(p.Y, p.X) + MathF.Tau * 0.75f) % MathF.Tau)], 0.0008f, false);
        const float coverZ = 0.0490f;
        var cover = Soften([new(0.0300f, 0.0200f), new(-0.0300f, 0.0200f), new(-0.0330f, -0.0215f), new(-0.0180f, -0.0235f), new(0.0180f, -0.0235f), new(0.0330f, -0.0215f)], 0.0085f, 6);
        Groove([.. Fine(cover, 0.002f).Select(p => new Vector3(p.X, p.Y - coverZ, Top(p.X, coverZ - p.Y)))], 0.0008f, true);
        m.Put(new Mesh().Plate(Mesh.Round(0.0150f, 0.0052f, 0.0018f), 0.0004f, 0, Matter.Hole, 1), On(0, coverZ - 0.0168f, 0.0002f));
        m.Put(new Mesh().Plate(Mesh.Round(0.0126f, 0.0030f, 0.0010f), 0.0010f, 0.0004f, Matter.N64Shell, 2), On(0, coverZ - 0.0164f, 0.0004f));
        for (var i = 0; i < 4; i++) m.Put(new Mesh().Plate(Mesh.Circle(0.0007f, 10), 0.0003f, 0, Matter.Hole, 1), On(-0.0105f + i * 0.0070f, coverZ - 0.0100f, 0.0001f));
        void Say(string t, float x, float z, uint colour, float high) => m.Put(new Mesh().Put(Word(ink, t, colour, high)), On(x, z, 0.0002f));
        Say("MEMORY EXPANSION", 0, coverZ + 0.0120f, 0x101012, 0.0026f);
        Say("ON", -SwitchX - 0.0165f, SwitchZ - 0.0050f, 0x0C0C0E, 0.0026f);
        Say("OFF", -SwitchX - 0.0165f, SwitchZ + 0.0010f, 0x0C0C0E, 0.0026f);
        // A row of vents under the lip of the hump, which follows it, and the badge at the back of the tongue.
        for (var i = -9; i <= 9; i++)
        {
            var (x, end) = (i * 0.0060f, 0.0062f - 0.0110f * MathF.Pow(Math.Abs(i) / 9f, 2.4f));
            const float deep = 0.0085f;
            var start = Math.Max(end - deep, -0.0140f);
            m.Put(new Mesh().Plate([new(0.0017f + 0.0010f, (end - start) / 2), new(-0.0017f + 0.0010f, (end - start) / 2), new(-0.0017f - 0.0010f, (start - end) / 2), new(0.0017f - 0.0010f, (start - end) / 2)], 0.0004f, 0, Matter.Hole, 1), Lay(x, Tongue + 0.0001f, (start + end) / 2));
        }
        m.Put(new Mesh().Plate(Mesh.Round(0.0330f, 0.0085f, 0.0042f), 0.0004f, 0, Matter.Hole, 1), Lay(0, Tongue, -0.0700f));
        m.Put(new Mesh().Plate(Mesh.Round(0.0318f, 0.0073f, 0.0036f), 0.0006f, 0.0001f, Matter.N64Shell, 1), Lay(0, Tongue, -0.0700f));
        m.Put(Word(ink, "NINTENDO", 0x0C0C0E, 0.0040f), Lay(0, Tongue + 0.0005f, -0.0700f));
        // The slits in both sides, below the seam, and the black pads under the feet.
        foreach (var s in new[] { -1, 1 })
        {
            for (var i = 0; i < 14; i++)
            {
                var z = -0.0790f + i * 0.0062f;
                var x = 0.150f;
                for (var k = 0; k < 160 && shell(new(x, -z, 0.0215f)) is var d && d > 0.00005f; k++) x -= d * 0.6f;
                m.Block(new(s * x, 0.0215f, z), new(0.0006f, 0.0190f, 0.0030f), 0, Matter.Hole);
            }
            m.Put(new Mesh().Turned(Matter.GenBlack, true, true, 48, (0.0236f, 0), (0.0246f, 0.0008f), (0.0246f, 0.0064f), (0.0236f, 0.0074f)), Lay(s * FootX, 0, FootZ));
            m.Put(new Mesh().Turned(Matter.GenBlack, true, true, 32, (0.0110f, 0), (0.0130f, 0.0110f)), Lay(s * 0.0860f, 0, -0.0660f));
        }

        // Two sockets at each side of a shining plate in the bent front.
        Matrix4x4 Before(float x, float y, float lift = 0) => Move(0, 0, lift) * Matrix4x4.CreateRotationY(MathF.Atan(2 * 0.92f * x)) * Move(x, y, Front(x));
        // Round above and flat below.
        static Vector2[] Mouth(float r, float low)
        {
            var from = MathF.Asin(low / r);
            var all = Enumerable.Range(0, 29).Select(i => { var t = from + (MathF.PI - 2 * from) * i / 28; return new Vector2(r * MathF.Cos(t), r * MathF.Sin(t)); });
            return Soften([.. all], 0.0010f, 1);
        }
        for (var s = 0; s < 4; s++)
        {
            var at = Before(Port(s), Seam);
            var socket = new Mesh().Turned(Matter.N64Grey, true, false, 56, (0.0126f, -0.0030f), (0.0126f, 0.0030f), (0.0121f, 0.0038f), (0.0112f, 0.0040f), (0.0105f, 0.0036f));
            socket.Put(new Mesh().Plate(Mouth(0.0090f, -0.0036f), 0.0003f, 0, Matter.Hole, 1), 0, 0.0008f, 0.0037f);
            socket.Put(new Mesh().Plate(Mouth(0.0070f, -0.0020f), 0.0003f, 0.0001f, Matter.N64Grey, 1), 0, 0.0004f, 0.0040f);
            for (var i = -1; i <= 1; i++) socket.Put(new Mesh().Plate(Mesh.Circle(0.0014f, 16), 0.0002f, 0, Matter.Hole, 1), i * 0.0038f, 0.0012f, 0.0043f);
            for (var i = 0; i <= s; i++) socket.Put(new Mesh().Plate(Mesh.Circle(0.0004f, 8), 0.0002f, 0, Matter.Hole, 1), (i - s / 2f) * 0.0020f, -0.0062f, 0.0037f);
            m.Put(socket, at);
        }
        // The plate is wider above, and its upper edge follows the hump. It is bent like the front.
        var edge = new List<Vector2>();
        for (var i = 0; i <= 12; i++) { var x = 0.0262f * (1 - i / 6f); edge.Add(new(x, Top(x, Front(x)) - 0.0072f)); }
        edge.AddRange([new(-0.0225f, 0.0378f), new(-0.0120f, 0.0362f), new(0.0120f, 0.0362f), new(0.0225f, 0.0378f)]);
        var plate = new Mesh().Plate(Corners([.. edge], 0.0050f), 0.0012f, 0.0004f, Matter.Piano, 2);
        ink.Write(plate, "NINTENDO", 0xD4D6DC, new(-0.0030f, 0.0590f, 0.0009f), X, Y, 0.0070f, true, "Arial", true);
        ink.Write(plate, "64", 0xD4D6DC, new(0.0166f, 0.0604f, 0.0009f), X, Y, 0.0050f, true, "Arial", true);
        // A cube in the four colours.
        Vector2 C(float x, float y) => new(x * 0.0064f, 0.0462f + y * 0.0064f);
        plate.Fill([C(0, 0), C(0, -1), C(0.87f, -0.5f), C(0.87f, 0.5f)], 0.0009f, true, Matter.PadBlue).Fill([C(0, 0), C(-0.87f, 0.5f), C(-0.87f, -0.5f), C(0, -1)], 0.0009f, true, Matter.PadGreen);
        plate.Fill([C(0, 0), C(0.87f, 0.5f), C(0, 1)], 0.0009f, true, Matter.PadYellow).Fill([C(0, 0), C(0, 1), C(-0.87f, 0.5f)], 0.0009f, true, Matter.NesRed);
        m.Put(plate.Cut(0.004f).Bend(p => p with { Z = p.Z + Front(p.X) + 0.0003f }));
        yield return new(m);

        // Two flaps close the slot, and are pushed down by the cartridge.
        foreach (var s in new[] { -1, 1 })
        {
            var flap = new Mesh().Block(new(0, 0, -s * 0.0062f), new(0.1230f, 0.0012f, 0.0122f), 0.0003f, Matter.N64Grey, 1);
            foreach (var x in new[] { -0.0420f, 0.0420f }) flap.Block(new(x, 0.0007f, -s * 0.0062f), new(0.0008f, 0.0004f, 0.0122f), 0, Matter.N64Grey);
            yield return new(flap, a => Matrix4x4.CreateRotationX(-s * 1.45f * Ease.Soft(a.In, 0.55f, 0.80f)) * Move(0, Tongue - 0.0055f, SlotZ + s * 0.0124f));
        }
        // The switch has a ridge, and slides.
        var slide = new Mesh().Plate(Mesh.Round(0.0170f, 0.0210f, 0.0080f), 0.0050f, 0.0020f, Matter.N64Shell, 4);
        slide.Put(new Mesh().Plate(Mesh.Round(0.0150f, 0.0046f, 0.0022f), 0.0040f, 0.0018f, Matter.N64Shell, 4), 0, 0.0064f, 0.0030f).Put(Word(ink, "POWER", 0x0C0C0E, 0.0032f), 0, -0.0020f, 0.0026f);
        yield return new(slide, a => On(-SwitchX, SwitchZ + 0.0040f, 0) * Move(0, 0, -0.0070f * a.On));
        var reset = new Mesh().Plate(Mesh.Round(0.0170f, 0.0240f, 0.0080f), 0.0060f, 0.0020f, Matter.N64Shell, 4).Put(Word(ink, "RESET", 0x0C0C0E, 0.0032f), 0, 0, 0.0031f);
        yield return new(reset, a => On(SwitchX, SwitchZ + 0.0025f, 0.0010f - 0.0026f * a.Reset));
        yield return new(new Mesh().Plate([.. Mesh.Circle(1, 24).Select(p => new Vector2(p.X * 0.0062f, p.Y * 0.0017f))], 0.0008f, 0.0002f, Matter.Led), _ => Before(0, 0.0215f, 0.0002f)) { Led = true };
        foreach (var part in Wired(Grips.Trident(ink), -0.24f, new(0.256f, 0, 0.076f), 0.134f, new(Port(3), Seam, Front(Port(3)) + 0.004f))) yield return part;
        yield return new(new Mesh().Put(new Mesh().Plate(Mesh.Round(0.0180f, 0.0165f, 0.0070f), 0.0220f, 0.0028f, Matter.N64Grey), Port(3), Seam, Front(Port(3)) + 0.012f));
    }

    /// <summary>Points at least this near to each other along an outline.</summary>
    private static List<Vector2> Fine(Vector2[] line, float step)
    {
        var all = new List<Vector2>();
        for (var i = 0; i < line.Length; i++)
        {
            var (a, b) = (line[i], line[(i + 1) % line.Length]);
            var n = (int)MathF.Ceiling(Vector2.Distance(a, b) / step);
            for (var k = 0; k < n; k++) all.Add(Vector2.Lerp(a, b, (float)k / n));
        }
        return all;
    }

    /// <summary>Rounds only what is sharp in an outline: a bow made of many short pieces stays as it is.</summary>
    private static Vector2[] Corners(Vector2[] line, float round)
    {
        var all = new List<Vector2>();
        var fine = Fine(line, 0.001f);
        bool Sharp(int i) { var (a, b, c) = (fine[(i + fine.Count - 1) % fine.Count], fine[i], fine[(i + 1) % fine.Count]); return Vector2.Dot(Vector2.Normalize(b - a), Vector2.Normalize(c - b)) < 0.94f; }
        var sharp = Enumerable.Range(0, fine.Count).Where(Sharp).ToArray();
        var reach = (int)(round / 0.001f);
        for (var i = 0; i < fine.Count; i++)
        {
            var near = sharp.Where(k => Math.Abs((i - k + fine.Count + fine.Count / 2) % fine.Count - fine.Count / 2) < reach).ToArray();
            if (near.Length == 0) { all.Add(fine[i]); continue; }
            if (i != near[0]) continue;
            var (p, q) = (fine[(i + fine.Count - reach) % fine.Count], fine[(i + reach) % fine.Count]);
            for (var s = 0; s <= 10; s++) { var t = s / 10f; all.Add(Vector2.Lerp(Vector2.Lerp(p, fine[i], t), Vector2.Lerp(fine[i], q, t), t)); }
        }
        return [.. all];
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
        foreach (var part in Wired(Grips.Shock(ink, Matter.PsxGrey, Matter.PsxKey, Matter.PsxKey, 0x55555B, false), -0.22f, new(0.268f, 0, 0.075f), W / 2, new(0.0420f, 0.0150f, f + 0.003f))) yield return part;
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
        var pad = Grips.Slate(ink);
        var there = Rest(pad) * Matrix4x4.CreateRotationY(-0.16f) * Move(0.262f, 0, 0.105f);
        yield return new(pad, _ => there) { Pad = true };
    }
}
