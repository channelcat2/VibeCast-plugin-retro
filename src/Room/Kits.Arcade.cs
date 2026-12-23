using System.Numerics;

namespace VibeCast.Retro.Room.Kits;

/// <summary>
/// A machine as it stood in the arcades, with its own picture tube, a sign that lights up with the name of the game, two sticks and a door for coins.
/// It stands where the desk is for the others. The boards come in cartridges, as they did for the machines that could play several games.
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
    public override string Medium => "game board";
    public override float Sticker => 0.1180f / 0.0390f;

    // Its side, from the back at the bottom around to the back at the top: how far to the front, and how high.
    private static readonly Vector2[] Side = [new(-0.42f, 0.02f), new(0.28f, 0.02f), new(0.28f, 0.78f), new(0.365f, 0.825f), new(0.365f, 0.905f), new(0.085f, 0.995f), new(-0.035f, 1.485f), new(0.165f, 1.500f), new(0.165f, 1.725f), new(0.110f, 1.770f), new(-0.42f, 1.770f)];
    private const float W = 0.650f, Thick = 0.019f, Inner = W / 2 - Thick, Wide = 2 * Inner, GlassW = 0.2360f, GlassH = 0.1770f, Up = 0.0200f, Tilt = 14.7f;
    /// <summary>The slope with the sticks, and the one with the picture: their middle, looking up and to the front.</summary>
    private static readonly Pose Desk = new(new(0, 0.9425f, 0.21f), Pose.Turned(15.8f, 0)), Front = new(0, 1.2325f, -0.005f, -Tilt);
    private static readonly Vector3 Start = new(-0.1300f, 0.0060f, -0.1080f), Coins = new(0.0560f, 0.6000f, 0.2860f);

    public override Pose At => new(0, 0, -0.33f);
    public override bool Brings => true;
    public override bool Stands => true;
    public override float Bulge => 0.0130f;
    public override (Pose Middle, float HalfW, float HalfH)? Own => (new Pose(0, Up, -0.0240f).In(Front), GlassW, GlassH);
    public override Pose Slot => new(0, 1.0010f, 0.0850f);
    public override Pose Above => new(0, 1.1050f, 0.1000f);
    public override Vector3 Button => new Pose(Start, Quaternion.Identity).In(Desk).At;
    public override (Vector3 At, Vector3 To) Close => (new(0.150f, 1.330f, 0.640f), new(0.010f, 0.985f, -0.180f));
    public override (Vector3 At, Vector3 To)? Pays => (new(0.165f, 0.755f, 0.370f), new(0.040f, 0.612f, -0.045f));
    public override (Vector3 At, Vector3 To) Ready => (new(0.060f, 1.380f, 1.420f), new(0, 1.240f, -0.330f));
    public override (Vector3 At, Vector3 To) Again => (At.At + Button + new Vector3(0.060f, 0.230f, 0.290f), At.At + Button + new Vector3(0.045f, 0.020f, 0));

    public override Mesh Media(Ink ink)
    {
        var m = new Mesh().Plate(Soften([new(MW / 2, -MH / 2 + 0.010f), new(MW / 2, MH / 2), new(-MW / 2, MH / 2), new(-MW / 2, -MH / 2 + 0.010f), new(-MW / 2 + 0.006f, -MH / 2 + 0.006f), new(MW / 2 - 0.006f, -MH / 2 + 0.006f)], 0.0030f, 3), MT, 0.0020f, Matter.CaseBlack, 3);
        m.Quad(new(0, 0.0200f, MT / 2 + 0.0002f), X * 0.1180f, Y * 0.0390f, Matter.Label, 0, 0, 1, 1);
        // Below, a window with the board and its chips behind it.
        m.Block(new(0, -0.0200f, MT / 2), new(0.1120f, 0.0260f, 0.0008f), 0.0003f, Matter.Board, 1);
        for (var i = 0; i < 5; i++) m.Block(new(-0.0420f + i * 0.0210f, -0.0150f, MT / 2 + 0.0008f), new(0.0160f, 0.0056f, 0.0020f), 0.0003f, Matter.NesBlack, 1);
        for (var i = 0; i < 3; i++) m.Block(new(-0.0360f + i * 0.0360f, -0.0260f, MT / 2 + 0.0008f), new(0.0240f, 0.0066f, 0.0020f), 0.0003f, Matter.NesBlack, 1);
        for (var i = 0; i < 28; i++) m.Block(new((i - 13.5f) * 0.0039f, -MH / 2 + 0.0035f, 0), new(0.0024f, 0.0070f, 0.0030f), 0, Matter.Gold);
        Rear(m, ink, MT, 0.0140f, 0.0800f, 0.0380f, new(0.0540f, -0.0280f));
        return m;
    }

    private static readonly Matrix4x4 SideOn = Matrix4x4.CreateRotationY(-MathF.PI / 2);

    public override IEnumerable<Part> Console(Ink ink)
    {
        var m = new Mesh();
        void Face(Vector2 a, Vector2 b, Matter of, float wide = Wide, float x = 0, float off = 0)
        {
            var up = new Vector3(0, b.Y - a.Y, b.X - a.X);
            m.Quad(new Vector3(x, (a.Y + b.Y) / 2, (a.X + b.X) / 2) + Vector3.Normalize(Vector3.Cross(X, up)) * off, X * wide, up, of);
        }
        // Two boards, painted on their outside, with a band of plastic around their edge.
        foreach (var s in new[] { -1, 1 })
        {
            var x = s * (W / 2 - Thick / 2);
            m.Put(new Mesh().Plate(Soften(Side, 0.030f, 6), Thick, 0.0015f, Matter.Navy, 2), SideOn * Move(x, 0, 0));
            var edge = Soften(Side, 0.030f, 6);
            m.Cord([.. edge.Append(edge[0]).Select(p => new Vector3(x, p.Y, p.X))], Thick / 2 + 0.0008f, Matter.Yellow, 10);
            Paint(m, s);
        }
        // Between them: the foot, the front with its door, the edge that the hands lie on.
        Face(new(0.225f, 0.02f), new(0.225f, 0.115f), Matter.Hole);
        Face(new(0.225f, 0.115f), new(0.272f, 0.115f), Matter.MattBlack);
        m.Block(new(0, 0.4500f, 0.262f), new(Wide, 0.670f, 0.020f), 0.0010f, Matter.MattBlack, 1);
        Face(new(0.272f, 0.785f), new(0.355f, 0.830f), Matter.MattBlack);
        for (var i = 0; i < 3; i++) m.Block(new(0, 0.8420f + i * 0.0230f, 0.3540f), new(Wide, 0.0228f, 0.0120f), 0.0010f, i switch { 0 => Matter.GenRed, 1 => Matter.Orange, _ => Matter.Yellow }, 1);
        Door(m, ink);
        // Where the sticks are.
        m.Put(Controls(ink), Desk.Matrix);
        // The frame around the tube, down to the glass.
        Vector2[] Hole(float more, float round) => Mesh.Round(2 * (GlassW + more), 2 * (GlassH + more), round, 8, 0, Up);
        var frame = new Mesh().Skin([(Mesh.Round(Wide, 0.5300f, 0.0010f, 8), 0), (Hole(0.0270f, 0.0400f), 0), (Hole(0.0255f, 0.0390f), -0.0010f), (Hole(0.0010f, 0.0200f), -0.0165f), (Hole(-0.0030f, 0.0170f), -0.0190f)], Matter.MattBlack);
        foreach (var s in new[] { -1, 1 })
        {
            ink.Write(frame, s < 0 ? "1 OR 2 PLAYERS" : "INSERT COIN", s < 0 ? 0xFFC23Au : 0xFF5A8Cu, new(s * 0.1500f, -0.2130f, 0.0003f), X, Y, 0.0150f, true, "Arial", true);
        }
        for (var i = 0; i < 3; i++) frame.Block(new(0, -0.2300f - i * 0.0052f, 0.0002f), new(Wide, 0.0036f, 0.0006f), 0, i switch { 0 => Matter.Yellow, 1 => Matter.Orange, _ => Matter.GenRed });
        m.Put(frame, Front.Matrix);
        // Above it the loudspeakers, behind many small holes, and the box of the sign.
        Face(new(-0.050f, 1.4840f), new(0.150f, 1.4990f), Matter.MattBlack);
        foreach (var s in new[] { -1, 1 })
            for (var r = 0; r < 6; r++) for (var i = 0; i < 14; i++) m.Block(new(s * 0.1500f + (i - 6.5f) * 0.0110f, 1.4838f + 0.075f * (0.020f + r * 0.0150f + 0.050f), 0.020f + r * 0.0150f), new(0.0060f, 0.0016f, 0.0060f), 0, Matter.Hole);
        Face(new(0.1450f, 1.5000f), new(0.1450f, 1.7300f), Matter.Hole);
        foreach (var y in new[] { 1.5080f, 1.7170f }) m.Block(new(0, y, 0.1540f), new(Wide, 0.0150f, 0.0160f), 0.0015f, Matter.Chrome, 2);
        Face(new(0.1600f, 1.7240f), new(0.1080f, 1.7660f), Matter.MattBlack);
        m.Block(new(0, 1.7600f, -0.1550f), new(Wide, 0.0120f, 0.5300f), 0.0010f, Matter.MattBlack, 1);
        m.Block(new(0, 0.8900f, -0.4100f), new(Wide, 1.7400f, 0.0120f), 0, Matter.MattBlack);
        m.Put(Lamps());
        yield return new(m);
        yield return new(Furniture.Pane(GlassW, GlassH, 1.05f, 24), _ => Own!.Value.Middle.Matrix) { Screen = true };
        // The sign, with lamps behind it.
        yield return new(new Mesh().Quad(new(0, 1.6125f, 0.1500f), X * Wide, Y * 0.1980f, Matter.Marquee), _ => Matrix4x4.Identity) { Named = true, Led = true, Tint = 0x4A1060 };
        // The button that begins a game, and the other one.
        Mesh Go() => Knob(0.0120f, 0.0070f, Matter.White, 0.0008f);
        yield return new(Go(), a => Lay(Start.X, Start.Y - 0.0036f * a.Reset, Start.Z) * Desk.Matrix);
        yield return new(Go(), _ => Lay(-Start.X, Start.Y, Start.Z) * Desk.Matrix);
        yield return new(Coin(), a => a.Pay is <= 0 or >= 0.90f ? Move(0, -9, 0) : Falls(a.Pay));
        yield return new(Stool());
    }

    /// <summary>The coin comes from a hand, turns its edge to the slot, and is gone in it.</summary>
    private static Matrix4x4 Falls(float u)
    {
        var (near, into) = (Ease.Soft(u, 0, 0.52f), Ease.Soft(u, 0.56f, 0.86f));
        var at = Coins + new Vector3(0, 0.0120f, 0) + Vector3.Lerp(new(0.0500f, 0.0200f, 0.1900f), new(0, 0, 0.0160f), near) + new Vector3(0, 0, -0.0420f * into);
        return Matrix4x4.CreateRotationZ(2.2f * (1 - near)) * Matrix4x4.CreateRotationY(MathF.PI / 2 * Ease.Mix(0.35f, 1, near)) * Move(at.X, at.Y, at.Z);
    }
    private static Mesh Coin()
    {
        var m = new Mesh();
        foreach (var s in new[] { 0, 1 }) m.Put(new Mesh().Turned(Matter.Star, true, false, 40, (0.0130f, 0), (0.0130f, 0.0008f), (0.0127f, 0.0011f), (0.0116f, 0.0011f), (0.0112f, 0.0008f), (0.0060f, 0.0008f), (0.0058f, 0.0011f)), Matrix4x4.CreateRotationY(MathF.PI * s));
        return m;
    }

    /// <summary>What is painted on a side: three bands that rise from the front and bend to the back, over a round sun.</summary>
    private static void Paint(Mesh m, int side)
    {
        var x = side * (W / 2 + 0.0002f);
        void Shape(Matter of, Vector2[] line, float up) => m.Put(new Mesh().Plate(line, 0.0004f, 0, of, 1), SideOn * Move(x + side * up, 0, 0));
        Shape(Matter.Violet, [.. Enumerable.Range(0, 48).Select(i => { var (s, c) = MathF.SinCos(MathF.Tau * i / 48); return new Vector2(-0.12f + 0.185f * c, 1.33f + 0.185f * s); })], 0);
        for (var b = 0; b < 3; b++)
        {
            var (low, high) = (new List<Vector2>(), new List<Vector2>());
            for (var i = 0; i <= 24; i++)
            {
                var u = i / 24f;
                float Up(float o) => 0.10f + o + 1.02f * u * u * (1.6f - 0.6f * u);
                var z = 0.262f - 0.664f * u;
                low.Add(new(z, Up(b * 0.082f)));
                high.Add(new(z, Up(b * 0.082f + 0.066f)));
            }
            high.Reverse();
            // Against the clock, seen from its right side.
            var line = low.AsEnumerable().Reverse().Concat(high.AsEnumerable().Reverse()).ToArray();
            Shape(b switch { 0 => Matter.GenRed, 1 => Matter.Orange, _ => Matter.Yellow }, line, 0.0003f);
        }
    }

    /// <summary>The door of steel with two slots for coins, a lock, and the flap behind which they are given back.</summary>
    private static void Door(Mesh m, Ink ink)
    {
        const float z = 0.2720f, y = 0.5700f;
        m.Put(new Mesh().Plate(Mesh.Round(0.2700f, 0.3100f, 0.0080f), 0.0080f, 0.0020f, Matter.SteelGrey, 2), 0, y, z);
        m.Put(new Mesh().Plate(Mesh.Round(0.2460f, 0.2860f, 0.0060f), 0.0060f, 0.0016f, Matter.TvTrim, 2), 0, y, z + 0.0050f);
        foreach (var s in new[] { -1, 1 })
        {
            var x = s * Coins.X;
            m.Put(new Mesh().Plate(Mesh.Round(0.0640f, 0.1080f, 0.0050f), 0.0060f, 0.0020f, Matter.Silver, 3), x, y + 0.0480f, z + 0.0100f);
            // The slot, in a frame that stands out.
            m.Put(new Mesh().Plate(Mesh.Round(0.0130f, 0.0420f, 0.0030f), 0.0060f, 0.0018f, Matter.Chrome, 3), x, Coins.Y + 0.0120f, z + 0.0140f);
            m.Block(new(x, Coins.Y + 0.0120f, z + 0.0172f), new(0.0036f, 0.0310f, 0.0006f), 0, Matter.Hole);
            // The flap for what is given back.
            m.Put(new Mesh().Plate(Mesh.Round(0.0560f, 0.0600f, 0.0040f), 0.0060f, 0.0016f, Matter.Silver, 2), x, y - 0.0720f, z + 0.0100f);
            m.Put(new Mesh().Plate(Mesh.Round(0.0420f, 0.0420f, 0.0030f), 0.0010f, 0.0003f, Matter.Hole, 1), x, y - 0.0720f, z + 0.0130f);
            m.Put(new Mesh().Plate(Mesh.Round(0.0390f, 0.0360f, 0.0030f), 0.0030f, 0.0010f, Matter.Metal, 2), Matrix4x4.CreateRotationX(0.16f) * Move(x, y - 0.0700f, z + 0.0110f));
        }
        m.Put(new Mesh().Turned(Matter.Silver, true, false, 32, (0.0090f, 0), (0.0088f, 0.0030f), (0.0070f, 0.0040f)).Turned(Matter.Hole, true, false, 4, (0.0024f, 0.0040f), (0.0024f, 0.0043f)), 0, y - 0.0120f, z + 0.0080f);
        foreach (var sx in new[] { -1, 1 }) foreach (var sy in new[] { -1, 1 }) m.Put(new Mesh().Turned(Matter.Silver, true, false, 20, (0.0052f, 0), (0.0046f, 0.0016f), (0.0022f, 0.0026f)), sx * 0.1290f, y + sy * 0.1490f, z + 0.0040f);
        ink.Write(m, "INSERT COIN", 0xE8B860, new(0, y + 0.1230f, z + 0.0082f), X, Y, 0.0130f, true, "Arial");
    }
    /// <summary>Behind the slots a red light.</summary>
    private static Mesh Lamps()
    {
        var m = new Mesh();
        foreach (var s in new[] { -1, 1 }) m.Put(new Mesh().Plate(Mesh.Round(0.0300f, 0.0200f, 0.0030f), 0.0050f, 0.0014f, Matter.GlowRed, 2), s * Coins.X, Coins.Y + 0.0480f, 0.2852f);
        return m;
    }

    /// <summary>The plate with two sticks and six buttons for each, and the frame that the game goes into. Its middle is at 0, and it lies.</summary>
    private static Mesh Controls(Ink ink)
    {
        var m = new Mesh();
        const float deep = 0.3060f;
        m.Block(new(0, -0.0030f, 0), new(Wide, 0.0060f, deep), 0.0010f, Matter.MattBlack, 1);
        // Lines that run to the back, in the colours of the sides.
        for (var b = 0; b < 3; b++)
            foreach (var s in new[] { -1, 1 }) m.Block(new(s * (0.2840f - b * 0.0075f), 0.0001f, 0), new(0.0055f, 0.0004f, deep - 0.004f), 0, b switch { 0 => Matter.Yellow, 1 => Matter.Orange, _ => Matter.GenRed });
        for (var p = 0; p < 2; p++)
        {
            var x = p == 0 ? -0.2120f : 0.0560f;
            Stick(m, x, 0.0350f, p == 0 ? Matter.Red : Matter.PadBlue);
            for (var i = 0; i < 6; i++)
            {
                var (bx, bz) = (x + 0.0720f + i % 3 * 0.0370f, (i < 3 ? 0.0110f : 0.0510f) + (i % 3 == 0 ? 0.0090f : 0));
                m.Put(new Mesh().Turned(Matter.TvTrim, true, false, 40, (0.0168f, 0), (0.0168f, 0.0028f), (0.0150f, 0.0040f), (0.0135f, 0.0040f)), Lay(bx, 0, bz));
                m.Put(Knob(0.0133f, 0.0078f, (i % 3) switch { 0 => Matter.Red, 1 => Matter.Yellow, _ => Matter.PadBlue }, 0.0014f), Lay(bx, 0, bz));
            }
            var at = p == 0 ? Start.X : -Start.X;
            m.Put(new Mesh().Turned(Matter.TvTrim, true, false, 36, (0.0152f, 0), (0.0152f, 0.0030f), (0.0136f, 0.0042f), (0.0124f, 0.0042f)), Lay(at, 0, Start.Z));
            ink.Write(m, p == 0 ? "1 PLAYER" : "2 PLAYERS", 0xF2EFE6, new(at, 0.0002f, Start.Z + 0.0260f), X, -Z, 0.0090f, true, "Arial");
        }
        // The frame of the slot stands upright on the slope.
        var up = Matrix4x4.CreateRotationX(-15.8f * MathF.PI / 180);
        m.Put(new Mesh().Block(new(0, 0, 0), new(0.1560f, 0.0220f, 0.0400f), 0.0030f, Matter.TvTrim, 3).Block(new(0, 0.0112f, 0), new(0.1380f, 0.0010f, 0.0230f), 0, Matter.Hole)
            .Block(new(0, 0.0106f, 0), new(0.1480f, 0.0016f, 0.0310f), 0.0006f, Matter.Silver, 1), up * Move(0, 0.0020f, -0.1300f));
        foreach (var x in new[] { -0.2950f, 0.2950f }) foreach (var z in new[] { -0.1400f, 0.1380f }) m.Put(new Mesh().Turned(Matter.Chrome, true, false, 20, (0.0042f, 0), (0.0038f, 0.0010f), (0.0016f, 0.0016f)), Lay(x, 0, z));
        return m;
    }

    private static void Stick(Mesh m, float x, float z, Matter of)
    {
        m.Put(new Mesh().Turned(Matter.MattBlack, true, false, 44, (0.0250f, 0), (0.0250f, 0.0010f), (0.0235f, 0.0018f)), Lay(x, 0, z));
        m.Put(new Mesh().Turned(Matter.Metal, true, false, 28, (0.0046f, 0), (0.0046f, 0.0480f)), Lay(x, 0, z));
        var ball = new (float, float)[17];
        for (var i = 0; i < ball.Length; i++) { var a = -MathF.PI / 2 + MathF.PI * i / 16; ball[i] = (MathF.Max(0.0001f, 0.0170f * MathF.Cos(a)), 0.0570f + 0.0170f * MathF.Sin(a)); }
        m.Put(new Mesh().Turned(of, false, false, 44, ball), Lay(x, 0, z));
    }

    /// <summary>A round stool beside it, on which the box of the game is put.</summary>
    private static Mesh Stool()
    {
        var m = new Mesh();
        void Round(Matter of, params (float, float)[] line) => m.Put(new Mesh().Turned(of, true, false, 56, line), Lay(0.5450f, 0, 0.2150f));
        const float top = Plan.TableY;
        Round(Matter.Chrome, (0.1900f, 0), (0.1880f, 0.0060f), (0.1500f, 0.0140f), (0.0500f, 0.0240f), (0.0260f, 0.0340f), (0.0240f, 0.0500f), (0.0240f, top - 0.0560f), (0.0600f, top - 0.0480f));
        Round(Matter.Chrome, (0.0600f, top - 0.0480f), (0.1500f, top - 0.0460f), (0.1560f, top - 0.0440f), (0.1580f, top - 0.0340f), (0.1560f, top - 0.0260f));
        Round(Matter.Red, (0.1540f, top - 0.0280f), (0.1600f, top - 0.0180f), (0.1590f, top - 0.0080f), (0.1520f, top - 0.0020f), (0.1400f, top), (0.0010f, top));
        m.Cord([.. Enumerable.Range(0, 41).Select(i => { var (s, c) = MathF.SinCos(MathF.Tau * i / 40); return new Vector3(0.5450f + 0.1350f * c, 0.1900f, 0.2150f + 0.1350f * s); })], 0.0070f, Matter.Chrome, 10);
        for (var i = 0; i < 3; i++) { var (s, c) = MathF.SinCos(MathF.Tau * (i + 0.25f) / 3); m.Cord([new(0.5450f, 0.1900f, 0.2150f), new(0.5450f + 0.1350f * c, 0.1900f, 0.2150f + 0.1350f * s)], 0.0050f, Matter.Chrome, 8); }
        return m;
    }
}
