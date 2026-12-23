using System.Numerics;
using System.Windows.Media;
using static VibeCast.Retro.Room.Cast;

namespace VibeCast.Retro.Room;

/// <summary>
/// The cartridges as they really are, in millimetres. Their proportions, and where everything is on them, were measured in scans of real ones from the
/// front and from behind.
/// </summary>
internal static class Carts
{
    private const string Off = "Turn the power off before the game goes in or out.", Clean = "Keep the contacts clean, and do not touch them.", Dry = "Keep it dry, and away from heat and cold.", Shut = "Do not take it apart.";

    // ---- Super Nintendo ----

    /// <summary>The American one: a wide middle that stands out, and ribbed sides.</summary>
    public static Mesh Snes(Ink ink, bool near)
    {
        var c = new Cast(ink, near, Matter.Cart);
        const float w = 68, h = 44.5f, mid = 46.6f, side = 41.5f, zb = -9.5f, zf = 9.5f;
        float[] cuts = [28.0f, 13.4f, -0.9f, -15.6f, -30.3f];
        // The back half, with grooves over all of it that stop at the sticker.
        var back = On();
        foreach (var y in cuts)
            if (y > -4) foreach (var s in new[] { -1, 1 }) back.Dents.Add(new(Rect(s * 41.5f, y - 0.4f, s * (w - 0.55f), y + 0.4f), 0.9f, 0.2f));
            else back.Dents.Add(new(Rect(-w + 0.55f, y - 0.4f, w - 0.55f, y + 0.4f), 0.9f, 0.2f));
        foreach (var s in new[] { -1, 1 }) back.Dents.Add(new(Rect(s * 53.5f, -h + 0.55f, s * 58.5f, -h + 13, 2.4f, 5), 5, 0.4f));
        back.Dents.Add(new(Rect(-40.5f, -2.4f, 40.5f, 29.4f, 2.2f), 0.35f, 0.15f));
        c.Print(back, 0, 13.5f, 80, 31, 0x57555B, 0xD8D6DC, "IMPORTANT", [Off, Clean, "Clean it regularly with a kit made for it.", Dry, "The booklet of the console says more."], "SNS", -0.30f);
        c.Oval(back, "Nintendo", 0, -23, 29);
        c.Piece(Line(1.2f, w, -h, w, side, mid, side, mid, h, -mid, h, -mid, side, -w, side, -w, -h), zb, 2.6f, (0.25f, 1.2f), behind: back, mouth: new(-43, 43, -5.6f, 1.6f, 13));
        // Each rib of its sides is a block of its own.
        for (var i = 0; i <= cuts.Length; i++)
            foreach (var s in new[] { -1, 1 })
            {
                var front = On();
                if (i == cuts.Length) c.Screw(front, s * 56, -37.6f, 2.7f, 3.2f);
                c.Piece(Rect(s * (mid - 0.4f), i == cuts.Length ? -h : cuts[i] + 0.25f, s * w, i == 0 ? side : cuts[i - 1] - 0.25f, 0.7f, 3), 2.6f, 8.2f, (0.8f, 0.05f), front);
            }
        // The middle in two layers: the upper one leaves a place for the thumb free, which goes down to the lower edge.
        var floor = On();
        if (near) floor.Dents.Add(new(Rect(-13, -40, 13, -10.6f), 2.6f, 0, Slope: 0));
        c.Piece(Rect(-mid + 0.4f, -h, mid - 0.4f, h - 0.4f, 0.8f), 2.6f, 6.9f, (0.3f, 0.05f), floor);
        var face = On();
        // A thin groove runs around the sticker, which goes on over the upper edge.
        const float lx = 42.65f, ly = 5.7f;
        if (near) face.Dents.Add(new(Around(-lx, lx, ly, h - 1.3f, 2.4f, 0.05f, 0.8f), 0.5f, 0.12f));
        c.Label(face, [.. Rect(-lx, ly, lx, h + 6, 2.4f).Where(p => p.Y < h - 2), new(lx, h - 1.1f), new(-lx, h - 1.1f)], 0.06f);
        c.Over(-lx, lx, zf, _ => h, 1.1f, h - ly, 4.5f);
        c.Piece([.. Line(1.0f, mid, -h, mid, h, -mid, h, -mid, -h, -mid + 4.2f, -h), .. Arch(-mid + 4.2f, mid - 4.2f, -10.0f, 4), new(mid - 4.2f, -h)], 6.9f, zf, (1.1f, 0.05f), face);
        c.Board(77, 1.2f, -2.0f, -h + 1.5f, -h + 13, 31, 2.32f, (true, true), ([4, 27], 1.5f));
        return c.Mesh;
    }

    /// <summary>A groove around the lower part of a sticker that goes on over the upper edge.</summary>
    /// <param name="gap">From the sticker to the groove, and how wide that is.</param>
    private static Vector2[] Around(float x0, float x1, float low, float top, float round, float gap, float wide)
    {
        Vector2[] Below(float by) => [.. Rect(x0 - by, low - by, x1 + by, top + 20, round + by).Where(p => p.Y < top)];
        var (o, i) = (gap + wide, gap);
        return [.. Below(o), new(x1 + o, top), new(x1 + i, top), .. Below(i).Reverse(), new(x0 - i, top), new(x0 - o, top)];
    }

    /// <summary>From the lower left end of an arch with round corners to its lower right end, clockwise.</summary>
    private static IEnumerable<Vector2> Arch(float x0, float x1, float top, float r)
    {
        for (var i = 0; i <= 5; i++) { var a = MathF.PI / 2 * i / 5; yield return new(x0 + r - r * MathF.Cos(a), top - r + r * MathF.Sin(a)); }
        for (var i = 0; i <= 5; i++) { var a = MathF.PI / 2 * i / 5; yield return new(x1 - r + r * MathF.Sin(a), top - r + r * MathF.Cos(a)); }
    }

    /// <summary>The one of Japan and Europe: rounder, with small ribs at its upper corners.</summary>
    public static Mesh SnesRound(Ink ink, bool near)
    {
        var c = new Cast(ink, near, Matter.Cart);
        const float w = 64, h = 44, z = 9.5f, groove = 43.7f;
        var line = Rect(-w, -h, w, h, 3.0f);
        var back = On();
        foreach (var s in new[] { -1, 1 }) back.Dents.Add(new(Rect(s * (41.6f - 0.3f), -h + 1, s * (41.6f + 0.3f), h - 1), 0.5f, 0.12f));
        foreach (var s in new[] { -1, 1 }) c.Screw(back, s * 55, -36.5f, 2.6f, 4, Head.Star);
        back.Dents.Add(new(Rect(-37, -36, 37, -4, 2), 0.35f, 0.15f));
        c.Print(back, 0, -20, 72.5f, 31, 0x9C9AA0, 0x33333A, "IMPORTANT", [Off, Clean, Dry, "The booklet of the console says more."], "SNSP", -0.30f);
        if (near) back.Dents.Add(new(Rect(-23, 17, 23, 35, 2), 0.5f, 0.3f));
        c.Oval(back, "Nintendo", 0, 27.5f, 29, -0.5f);
        c.Piece(line, -z, 2, (0.25f, 2.0f), behind: back, mouth: new(-43, 43, -5.6f, 1.2f, 13));
        var front = On();
        foreach (var s in new[] { -1, 1 })
        {
            front.Dents.Add(new(Rect(s * (groove - 0.3f), -h + 2.2f, s * (groove + 0.3f), 2.0f), 0.6f, 0.12f));
            for (var i = 0; i < 5; i++) front.Dents.Add(new(Rect(s * 58.2f, 34.2f - i * 4.4f, s * (w - 2.15f), 36.4f - i * 4.4f, 1.0f, 3), 1.6f, 0.3f));
            c.Screw(front, s * 56.6f, -37.8f, 2.6f, 3.2f, Head.Star);
        }
        front.Dents.Add(new(Rect(-55.9f, 2.7f, 55.9f, 39.4f, 3.2f), 0.45f, 0.2f));
        c.Label(front, Rect(-55.5f, 3.1f, 55.5f, 39.0f, 2.9f), -0.38f);
        front.Dents.Add(new(Rect(-37.5f, -17.6f, 37.5f, -9.4f, 3.6f, 5), 3.2f, 0.6f, In: near ? [new(Rect(-35, -14.6f, 35, -12.0f, 1.2f), 1.6f, 0.2f)] : null));
        c.Piece(line, 2, z, (2.0f, 0.25f), front);
        c.Board(77, 1.2f, -2.0f, -h + 1.5f, -h + 13, 31, 2.32f, (true, true), ([4, 27], 1.5f));
        return c.Mesh;
    }

    // ---- NES ----

    public static Mesh Nes(Ink ink, bool near)
    {
        var c = new Cast(ink, near, Matter.Cart);
        const float w = 60, h = 66.75f, foot = 53, step = -42.7f, z = 8.25f, low = 4.4f, x0 = -41.4f, x1 = -15.6f;
        var back = On();
        foreach (var (x, y) in new[] { (-52.5f, 58.5f), (52.5f, 58.5f), (-52.5f, -34.5f), (52.5f, -34.5f), (0f, 7.5f) }) c.Screw(back, x, y, 2.3f, 3.6f);
        back.Dents.Add(new(Rect(15, 50.5f, 41, h - 2.9f, 1), 4.4f, 0.4f));
        if (near) for (var i = 0; i < 5; i++) back.On.Block(new(28, 53.0f + i * 2.3f, -3.9f), new(25.2f, 1.1f, 1.4f), 0.3f, Matter.Cart, 1);
        back.Dents.Add(new(Rect(-40.4f, -29.4f, 40.4f, 2.4f, 1.6f), 0.35f, 0.15f));
        c.Print(back, 0, -13.5f, 80, 31, 0x57555B, 0xE4E0E2, "CAUTION", [Dry, "Do not let water in.", "Do not clean it with solvents.", Shut], "NES", -0.30f, middle: true);
        back.Dents.Add(new(Rect(-25, -56, 25, -41.5f, 0.6f), 0.4f, 0.15f));
        c.Words(back, "Nintendo", -5, -46.5f, 5.2f, -0.4f);
        c.Words(back, "MADE IN JAPAN", -5, -52.5f, 3.4f, -0.4f, bold: false);
        c.Piece(Line(0.8f, foot, -h, foot, step, w, step, w, h, -w, h, -w, step, -foot, step, -foot, -h), -z, 0, (0.25f, 2.6f), behind: back, mouth: new(-48, 48, -4.6f, -0.2f, 12));
        // The front in two layers. The upper one leaves a column free at the left, which is full of ribs.
        c.Piece(Line(0.8f, foot, -h, foot, step, w, step, w, h, -w, h, -w, step, -foot, step, -foot, -h), 0, low, (0.05f, 0.25f), mouth: null);
        c.Piece(Line(0.7f, x0, -h, x0, h, -w, h, -w, step, -foot, step, -foot, -h), low, z, (0.8f, 0.05f));
        var face = On();
        const float l0 = -11.5f, l1 = 43.7f, ly = -23.0f;
        c.Label(face, [.. Rect(l0, ly, l1, h + 6, 1.4f).Where(p => p.Y < h - 2), new(l1, h - 0.8f), new(l0, h - 0.8f)], 0.06f);
        c.Over(l0, l1, z, _ => h, 0.8f, h - ly, 6);
        if (near)
        {
            face.Dents.Add(new(Rect(-13.4f, -h + 1.2f, -12.9f, h - 1.2f), 0.35f, 0.08f));
            face.Dents.Add(new(Line(0.4f, 0, -40.8f, 5.6f, -31.6f, -5.6f, -31.6f), 0.35f, 0.15f));
            foreach (var x in new[] { 50f }) face.Dents.Add(new(Rect(x, h - 2.4f, x + 7, h - 0.95f), 1.4f, 0.1f));
        }
        c.Piece(Line(0.7f, foot, -h, foot, step, w, step, w, h, x1, h, x1, -h), low, z, (0.8f, 0.05f), face);
        const float first = 49.0f, last = -52.5f; const int ribs = 28;
        for (var i = 0; i < ribs; i++) c.Mesh.Block(new Vector3((x0 + x1) / 2, first - (i + 0.5f) * (first - last) / ribs, (low + z - 1.1f) / 2) * 0.001f, new Vector3(x1 - x0 + 0.4f, (first - last) / ribs - 0.75f, z - 1.1f - low + 0.4f) * 0.001f, near ? 0.0004f : 0, Matter.Cart, near ? 2 : 1);
        for (var i = 0; i < 4; i++) c.Mesh.Block(new Vector3((x0 + x1) / 2, 52.5f + i * 3.7f, low + 0.2f) * 0.001f, new Vector3(x1 - x0 + 0.4f, 1.2f, 1.4f) * 0.001f, near ? 0.0003f : 0, Matter.Cart, 1);
        c.Piece(Rect(x0 - 0.2f, -h, x1 + 0.2f, last - 0.6f, 0.9f), low, z - 0.6f, (0.5f, 0.05f));
        c.Board(92, 1.3f, -2.4f, -h + 1.5f, -h + 12, 36, 2.50f, (true, true));
        return c.Mesh;
    }

    /// <summary>The black one that Tengen made by itself. It goes in with its upper end.</summary>
    public static Mesh Tengen(Ink ink, bool near)
    {
        var c = new Cast(ink, near, Matter.CartGloss);
        const float w = 59, h = 66.75f, neck = 53, step = 41.8f, z = 8.25f;
        // Made with its mouth down, and turned around at the end.
        var line = Line(1.6f, neck, -h, neck, -step, w, -step, w, 48, w - 1.6f, h, -w + 1.6f, h, -w, 48, -w, -step, -neck, -step, -neck, -h);
        var (front, back) = (On(), On());
        var label = Rect(-45.4f, -26.0f, 45.4f, 62.6f, 1.6f);
        front.Dents.Add(new(Rect(-46, -26.6f, 46, 63.2f, 2), 0.5f, 0.2f));
        c.Piece(line, 0, z, (1.6f, 0.2f), front);
        foreach (var (x, y) in new[] { (-50f, 58f), (50f, 58f), (0f, -28f) }) c.Screw(back, x, y, 2.4f, 3.6f, Head.Cross);
        back.Dents.Add(new(Rect(-38, 2, 38, 34, 1.5f), 0.35f, 0.15f));
        c.Piece(line, -z, 0, (0.2f, 1.6f), behind: back, mouth: new(-48, 48, -4.6f, -0.4f, 12));
        c.Board(92, 1.3f, -2.4f, -h + 1.5f, -h + 12, 36, 2.50f, (true, true));
        var m = new Mesh().Put(c.Mesh, Matrix4x4.CreateRotationZ(MathF.PI));
        // What is read stands the right way up.
        var d = new Cast(ink, near, Matter.CartGloss);
        var (ahead, behind) = (On(), On());
        d.Label(ahead, [.. label.Select(p => -p)], -0.40f);
        if (near) for (var i = 0; i < 3; i++) d.Shape(ahead, $"tengen{i}", 0, 31.5f + i * 6.2f, 41 - i * 14, 5, Wedge(41 - i * 14, 5));
        d.Print(behind, 0, -18, 75, 31, 0x0E0E10, 0xC8C4B8, "CAUTION", [Off, Clean, Dry, Shut], "TENGEN", -0.30f);
        m.Put(ahead.On, Matrix4x4.CreateScale(0.001f) * Matrix4x4.CreateTranslation(0, 0, z * 0.001f));
        m.Put(behind.On, Matrix4x4.CreateScale(0.001f) * Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(0, 0, -z * 0.001f));
        return m;
    }
    private static Func<Geometry> Wedge(double w, double h) => () => Geometry.Parse(FormattableString.Invariant($"M {w * 0.17},0.6 L {w * 0.83},0.6 L {w - 0.6},{h - 0.6} L 0.6,{h - 0.6} Z"));

    // ---- Nintendo 64 ----

    public static Mesh N64(Ink ink, bool near, bool pair = false)
    {
        var c = new Cast(ink, near, Matter.Cart);
        const float w = 58, h = 38.85f, side = 27.6f, z = 9.2f, groove = 34.6f;
        float Top(float x) => h - (h - side) * MathF.Pow(Math.Abs(x) / w, 2.1f);
        var line = new List<Vector2> { new(w - 1.5f, -h), new(w, -h + 1.5f), new(w, side - 1.6f) };
        for (var i = 0; i <= 24; i++) { var x = (w - 1.2f) * (1 - i / 12f); line.Add(new(x, Top(x))); }
        line.AddRange([new(-w, side - 1.6f), new(-w, -h + 1.5f), new(-w + 1.5f, -h)]);
        Vector2[] all = [.. line];
        var back = On();
        foreach (var s in new[] { -1, 1 })
        {
            back.Dents.Add(new(Rect(s * groove - 0.3f, 14.0f, s * groove + 0.3f, 22.6f), 0.6f, 0.12f));
            back.Dents.Add(new(Rect(s * groove - 0.3f, -h + 1.6f, s * groove + 0.3f, -28.2f), 0.6f, 0.12f));
            c.Screw(back, s * groove, 25.6f, 2.5f, 3.4f);
            back.Dents.Add(new(Rect(s * 40.4f, -h + 1.55f, s * 51.4f, -30.6f, 1.4f), 5.5f, 0.4f, Matter.Hole));
        }
        back.Dents.Add(new(Rect(-40.4f, -27.4f, 40.4f, 13.0f, 2.6f), 0.4f, 0.2f));
        c.Print(back, 0, -7.2f, 79.6f, 39.2f, 0x2B2B30, 0xE6E6EA, "GAME PAK", [Off, "Do not switch the power on and off quickly.", Clean, "Clean it regularly.", Dry, Shut, "The booklet of the console says more."], "NUS", -0.34f);
        c.Oval(back, "Nintendo", 0, 23.6f, 30);
        c.Piece(all, -z, 0, (0.25f, 1.5f), behind: back, mouth: new(-34, 34, -4.6f, -0.6f, 12), of: pair ? Matter.CartSilver : null);
        var front = On();
        front.Dents.Add(new(Rect(-29.0f, -32.6f, 29.0f, 32.6f, 3.2f), 0.45f, 0.2f));
        c.Label(front, Rect(-28.4f, -32.0f, 28.4f, 32.0f, 2.8f), -0.38f);
        foreach (var s in new[] { -1, 1 })
        {
            front.Dents.Add(new(Rect(s * groove - 0.3f, -h + 1.7f, s * groove + 0.3f, Top(groove) - 1.9f), 0.6f, 0.12f));
            // The lower corners are cut off by a line, where the fingers push it down.
            if (near) front.Dents.Add(new(s > 0 ? Line(0.3f, 40.0f, -h + 1.75f, 40.7f, -h + 1.75f, 46.6f, -31.0f, 56.2f, -31.0f, 56.2f, -30.4f, 46.3f, -30.4f) : Line(0.3f, -40.0f, -h + 1.75f, -46.3f, -30.4f, -56.2f, -30.4f, -56.2f, -31.0f, -46.6f, -31.0f, -40.7f, -h + 1.75f), 0.5f, 0.1f));
        }
        c.Piece(all, 0, z, (1.5f, 0.25f), front);
        c.Board(64, 1.2f, -2.6f, -h + 1.5f, -h + 12, 25, 2.50f, (true, true));
        return c.Mesh;
    }

    // ---- Game Boy ----

    /// <summary>Its grey one, and the black one of games that play on both.</summary>
    public static Mesh Gb(Ink ink, bool near) => Pak(ink, near, false);
    /// <summary>The clear one of games that need the Game Boy Color. Nothing keeps it out of the older one but a corner that is there.</summary>
    public static Mesh Gbc(Ink ink, bool near) => Pak(ink, near, true);

    private static Mesh Pak(Ink ink, bool near, bool clear)
    {
        var c = new Cast(ink, near, clear ? Matter.CartClear : Matter.Cart);
        const float w = 28.5f, h = 32.15f, z = 3.9f;
        var line = clear ? Line(1.4f, w - 0.4f, -h, w - 0.4f, 5.4f, w, 5.8f, w, h, -w, h, -w, 5.8f, -w + 0.4f, 5.4f, -w + 0.4f, -h)
            : Line(1.0f, w - 0.4f, -h, w - 0.4f, 5.4f, w, 5.8f, w, h - 2.8f, w - 5.0f, h - 2.8f, w - 5.0f, h, -w, h, -w, 5.8f, -w + 0.4f, 5.4f, -w + 0.4f, -h);
        var back = On();
        c.Screw(back, 0, 10.2f, 2.3f, 2.6f);
        back.Dents.Add(new(Rect(-17, -13.5f, 17, 2.5f, 1.5f), 0.4f, 0.2f));
        c.Oval(back, "Nintendo", 0, -2.2f, 18, -0.4f);
        c.Words(back, clear ? "MODEL NO. CGB-002" : "MODEL NO. DMG-006", 0, -7.0f, 2.6f, -0.4f);
        c.Words(back, "MADE IN JAPAN", 0, -10.4f, 2.6f, -0.4f);
        c.Piece(line, -z, 0, (0.15f, 0.9f), behind: back, mouth: new(-22.5f, 22.5f, -2.6f, -0.3f, 9));
        var front = On();
        // The wide hollow for the thumb with the name in it, and ribs at both sides.
        if (clear)
        {
            var field = new List<Vector2> { new(22.6f, 17.6f), new(22.6f, 24.0f) };
            for (var i = 0; i <= 10; i++) { var x = 22.6f * (1 - i / 5f); field.Add(new(x, 25.0f + 3.6f * (1 - x * x / (22.6f * 22.6f)))); }
            field.AddRange([new(-22.6f, 24.0f), new(-22.6f, 17.6f)]);
            front.Dents.Add(new(Kit.Soft([.. field], 0.8f), 0.7f, 0.35f));
            c.Words(front, "GAME BOY COLOR", 0, 22.4f, 5.2f, -0.7f, slanted: true);
        }
        else
        {
            front.Dents.Add(new(Rect(-22.8f, 16.7f, 22.4f, 28.4f, 5.8f, 8), 0.9f, 0.5f));
            c.Words(front, "Nintendo GAME BOY", -0.2f, 22.5f, 4.6f, -0.9f, slanted: true);
        }
        for (var i = 0; i < (clear ? 4 : 5); i++)
        {
            var y = 26.6f - i * 2.15f - (clear ? 1.2f : 0);
            // Beside the round ends of the hollow they are longer above and below.
            var inner = clear ? 24.2f : 18.0f + MathF.Sqrt(Math.Max(0, 5.8f * 5.8f - MathF.Pow(Math.Max(0, Math.Abs(y - 22.55f) - 1.2f), 2)));
            foreach (var s in new[] { -1, 1 }) front.Dents.Add(new(Rect(s * inner, y - 0.5f, s * (w - 1.05f), y + 0.5f, 0.3f, 2), 0.7f, 0.15f));
        }
        front.Dents.Add(new(Rect(-21.9f, -24.7f, 21.9f, 13.6f, 1.6f), 0.5f, 0.25f));
        c.Label(front, Rect(-21.2f, -24.0f, 21.2f, 12.9f, 1.5f), -0.42f);
        front.Dents.Add(new(Line(0.4f, 0, -30.6f, 4.4f, -26.2f, -4.4f, -26.2f), 0.35f, 0.2f));
        c.Piece(line, 0, z, (0.9f, 0.15f), front);
        c.Board(43, 0.9f, -1.35f, -h + 1.0f, -h + 9, 32, 1.27f, (true, false));
        if (clear)
        {
            // Inside: the board with its chips and the cell that keeps what was saved.
            var board = On();
            board.On.Plate(Rect(-24, -h + 8, 24, 14.8f, 1), 0.9f, 0.1f, Matter.Circuit, 1);
            var inside = On();
            c.Chip(inside, 11, 3, 15, 9, 0.4f, 12);
            c.Chip(inside, 10, -10, 12, 7, 0.4f, 9);
            c.Chip(inside, -5, 6, 8, 7, 0.4f, 7);
            inside.On.Put(new Mesh().Turned(Matter.Silver, true, false, near ? 32 : 10, (6.6f, 0), (6.6f, 1.5f), (6.2f, 1.8f)), -12, -8, 0.4f);
            foreach (var (side, turn) in new[] { (inside, false), (inside, true) })
                c.Mesh.Put(side.On, Matrix4x4.CreateScale(1, 1, 0.8f) * (turn ? Matrix4x4.CreateRotationY(MathF.PI) : Matrix4x4.Identity) * Matrix4x4.CreateTranslation(0, 0, turn ? -1.35f : -1.35f) * Matrix4x4.CreateScale(0.001f));
            c.Mesh.Put(board.On, Matrix4x4.CreateTranslation(0, 0, -1.35f) * Matrix4x4.CreateScale(0.001f));
        }
        return c.Mesh;
    }

    // ---- Game Boy Advance ----

    public static Mesh Gba(Ink ink, bool near, bool clear)
    {
        var c = new Cast(ink, near, clear ? Matter.CartClear : Matter.Cart);
        const float w = 28.5f, foot = 27.0f, h = 16.5f, step = 9.9f, z = 3.9f;
        var line = Line(1.1f, foot, -h, foot, step - 0.6f, w, step, w, h, -w, h, -w, step, -foot, step - 0.6f, -foot, -h);
        var back = On();
        c.Screw(back, 0, 13.0f, 1.9f, 2.4f, Head.Wing);
        back.Dents.Add(new(Rect(-11, -0.5f, 11, 9.6f, 0.8f), 0.25f, 0.12f));
        c.Oval(back, "Nintendo", 0, 6.8f, 13, -0.25f);
        c.Words(back, "MODEL NO. AGB-002", 0, 3.5f, 2.2f, -0.25f);
        c.Words(back, "MADE IN JAPAN", 0, 1.2f, 2.2f, -0.25f);
        back.Dents.Add(new(Mesh.Circle(1.9f, 24, 0, -3.4f), 0.5f, 0.5f));
        if (near) back.Dents.Add(new(Rect(-foot + 1.2f, -6.5f, foot - 1.2f, -6.1f), 0.35f, 0.1f));
        c.Piece(line, -z, 0, (0.15f, 0.8f), behind: back, mouth: new(-22.5f, 22.5f, -2.6f, -0.3f, 7));
        var front = On();
        front.Dents.Add(new(Rect(-21.6f, -13.0f, 21.6f, 9.7f, 1.7f), 0.5f, 0.22f));
        c.Label(front, Rect(-21.0f, -12.4f, 21.0f, 9.1f, 1.3f), -0.42f);
        c.Shape(front, "gbaarch", 0, 12.8f, 50, 5, () =>
        {
            var arch = Geometry.Parse("M 1,4.6 Q 25,-2.8 49,4.6 Q 25,-2.1 1,4.6 Z");
            var t = Ink.Text("GAME BOY ADVANCE", 2.25, Brushes.White, true, "Arial");
            return new GeometryGroup { FillRule = FillRule.Nonzero, Children = { arch, t.BuildGeometry(new((50 - t.Width) / 2, 2.0)) } };
        }, fine: 16);
        front.Dents.Add(new(Line(0.2f, 0, -15.5f, 4.6f, -13.9f, -4.6f, -13.9f), 0.3f, 0.1f));
        c.Piece(line, 0, z, (0.8f, 0.15f), front);
        c.Board(43, 0.9f, -1.45f, -h + 1.0f, -h + 7, 32, 1.27f, (true, false));
        if (clear)
        {
            var inside = On();
            inside.On.Plate(Rect(-24, -h + 6, 24, 10.6f, 1), 0.9f, 0.1f, Matter.Circuit, 1);
            c.Mesh.Put(inside.On, Matrix4x4.CreateTranslation(0, 0, -1.45f) * Matrix4x4.CreateScale(0.001f));
        }
        return c.Mesh;
    }

    /// <summary>The words above the label of a large cartridge of the Game Boy Advance.</summary>
    private static void Advance(Cast c, Side on, float y, float wide, float deep) => c.Shape(on, "gbaword" + wide, 0, y, wide, 3.2f * wide / 26, () =>
    {
        var t = Ink.Text("GAME BOY ADVANCE", 2.45 * wide / 26, Brushes.White, true, "Arial");
        return t.BuildGeometry(new((wide - t.Width) / 2, 0.2));
    }, deep, fine: 16);

    /// <summary>A smooth curve through these points of a right half, from its lower end to the middle, and on through the left half.</summary>
    private static float[] Arch(int steps, params float[] xy)
    {
        var right = Enumerable.Range(0, xy.Length / 2).Select(i => new Vector2(xy[i * 2], xy[i * 2 + 1])).ToList();
        Vector2[] all = [.. right, .. right.SkipLast(1).Reverse().Select(p => new Vector2(-p.X, p.Y))];
        var line = new List<float>();
        for (var i = 0; i < all.Length - 1; i++)
        {
            var (a, b, c, d) = (all[Math.Max(0, i - 1)], all[i], all[i + 1], all[Math.Min(all.Length - 1, i + 2)]);
            for (var k = 0; k < steps; k++)
            {
                var t = (float)k / steps;
                var p = 0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
                line.AddRange([p.X, p.Y]);
            }
        }
        return [.. line, all[^1].X, all[^1].Y];
    }

    /// <summary>With a sensor for how it is tilted, higher and with an arch at the top: green in front and white at the back.</summary>
    public static Mesh GbaTilt(Ink ink, bool near)
    {
        var c = new Cast(ink, near, Matter.Cart);
        const float h = 21.35f, foot = 26.65f, step = 5.0f, z = 4.2f;
        var line = Line(0.7f, [foot, -h, foot, step - 0.4f, .. Arch(near ? 5 : 1, 28.5f, step, 27.9f, 10.8f, 26.8f, 15.2f, 24.1f, 18.3f, 19.6f, 19.6f, 10.6f, 20.9f, 0, h), -foot, step - 0.4f, -foot, -h]);
        var back = On();
        back.Dents.Add(new(Rect(-11.2f, 16.5f, 11.2f, 17.7f, 0.5f), 0.35f, 0.15f));
        back.Dents.Add(new(Rect(-8.3f, 14.1f, 8.3f, 15.2f, 0.5f), 0.35f, 0.15f));
        c.Screw(back, 0, 8.3f, 1.9f, 2.4f, Head.Wing);
        back.Dents.Add(new(Mesh.Circle(1.9f, 24, 0, 1.2f), 0.4f, 0.3f));
        back.Dents.Add(new(Rect(-11.1f, -10.4f, 11.1f, -1.6f, 0.8f), 0.25f, 0.12f));
        c.Oval(back, "Nintendo", 0, -3.9f, 13, -0.25f);
        c.Words(back, "MODEL NO. AGB-013", 0, -7.0f, 2.0f, -0.25f);
        c.Words(back, "MADE IN JAPAN", 0, -9.1f, 1.7f, -0.25f);
        if (near) foreach (var s in new[] { -1, 1 }) back.Dents.Add(new(Rect(s * 25.0f, -h + 0.9f, s * 25.3f, -10.0f), 0.35f, 0.1f));
        c.Piece(line, -z, 0, (0.15f, 1.0f), behind: back, mouth: new(-22.5f, 22.5f, -2.6f, -0.3f, 7), of: Matter.CartWhite);
        var front = On();
        front.Dents.Add(new(Line(1.4f, [.. Arch(near ? 5 : 1, 24.8f, 9.6f, 23.6f, 14.6f, 21.4f, 16.4f, 11.6f, 17.9f, 0, 18.5f), .. Arch(near ? 5 : 1, -24.0f, 8.9f, -13.0f, 6.9f, 0, 6.2f)]), 0.4f, 0.25f));
        Advance(c, front, 12.3f, 42, -0.4f);
        front.Dents.Add(new(Rect(-24.3f, -17.9f, 24.3f, 4.2f, 1.6f), 0.5f, 0.22f));
        c.Label(front, Rect(-23.7f, -17.3f, 23.7f, 3.6f, 1.2f), -0.42f);
        front.Dents.Add(new(Line(0.2f, 0, -20.4f, 5.4f, -18.7f, -5.4f, -18.7f), 0.3f, 0.1f));
        c.Piece(line, 0, z, (1.0f, 0.15f), front);
        c.Board(43, 0.9f, -1.45f, -h + 1.0f, -h + 7, 32, 1.27f, (true, false));
        return c.Mesh;
    }

    /// <summary>With a motor that makes it shake, higher and with ribs to hold it by.</summary>
    public static Mesh GbaRumble(Ink ink, bool near)
    {
        var c = new Cast(ink, near, Matter.Cart);
        const float h = 22.35f, w = 28.5f, foot = 26.75f, step = 4.35f, z = 4.2f;
        var line = Line(0.6f, foot, -h, foot, step - 0.2f, w, step, w, 18.4f, 27.4f, 20.9f, 24.6f, h, -24.6f, h, -27.4f, 20.9f, -w, 18.4f, -w, step, -foot, step - 0.2f, -foot, -h);
        void Ribs(Side on) { foreach (var y in new[] { 19.9f, 17.6f, 15.3f, 13.0f, 10.9f }) { var x = y > 19 ? 24.6f : 27.6f; on.Dents.Add(new(Rect(-x, y - 0.45f, x, y + 0.45f), 0.55f, 0.2f)); } }
        var back = On();
        Ribs(back);
        foreach (var s in new[] { -1, 1 })
        {
            c.Screw(back, s * 22.3f, 7.9f, 1.7f, 2.2f, Head.Wing);
            back.Dents.Add(new(Rect(s * 14.2f, -11.2f, s * 15.4f, 9.2f, 0.4f), 0.35f, 0.12f));
        }
        back.Dents.Add(new(Mesh.Circle(1.4f, 24, 0, 4.2f), 0.4f, 0.3f));
        back.Dents.Add(new(Rect(-11.5f, -8.3f, 11.5f, 1.2f, 0.8f), 0.25f, 0.12f));
        c.Oval(back, "Nintendo", 0, -1.2f, 13, -0.25f);
        c.Words(back, "GAME BOY ADVANCE", 0, -4.6f, 1.8f, -0.25f);
        c.Words(back, "MADE IN JAPAN", 0, -6.7f, 1.7f, -0.25f);
        if (near) back.Dents.Add(new(Rect(-foot + 1.2f, -12.4f, foot - 1.2f, -12.0f), 0.35f, 0.1f));
        c.Piece(line, -z, 0, (0.15f, 0.8f), behind: back, mouth: new(-22.5f, 22.5f, -2.6f, -0.3f, 7));
        var front = On();
        Ribs(front);
        Advance(c, front, 6.7f, 22, 0);
        front.Dents.Add(new(Rect(-24.7f, -19.1f, 24.7f, 3.8f, 1.6f), 0.5f, 0.22f));
        c.Label(front, Rect(-24.1f, -18.5f, 24.1f, 3.2f, 1.2f), -0.42f);
        c.Piece(line, 0, z, (0.8f, 0.15f), front);
        c.Board(43, 0.9f, -1.45f, -h + 1.0f, -h + 7, 32, 1.27f, (true, false));
        return c.Mesh;
    }

    /// <summary>With a sensor for how it is turned, which is in a bulge above the label. It is clear, so that this is seen.</summary>
    public static Mesh GbaGyro(Ink ink, bool near)
    {
        var c = new Cast(ink, near, Matter.CartClear);
        const float h = 26.15f, foot = 27.0f, step = 0.3f, z = 3.9f, bulge = 8.2f;
        var line = Line(0.7f, [foot, -h, foot, step - 0.4f, .. Arch(near ? 5 : 1, 28.5f, step, 27.7f, 11.0f, 26.6f, 19.0f, 24.8f, 22.3f, 21.4f, 23.9f, 12.0f, 25.6f, 0, h), -foot, step - 0.4f, -foot, -h]);
        var back = On();
        c.Screw(back, 0, 11.6f, 1.9f, 2.4f, Head.Wing);
        back.Dents.Add(new(Mesh.Circle(1.9f, 24, 0, 4.4f), 0.4f, 0.3f));
        c.Piece(line, -z, 0, (0.15f, 1.0f), behind: back, mouth: new(-22.5f, 22.5f, -2.6f, -0.3f, 7));
        var front = On();
        Advance(c, front, 2.2f, 24, 0);
        front.Dents.Add(new(Rect(-24.3f, -22.6f, 24.3f, -0.5f, 1.6f), 0.5f, 0.22f));
        c.Label(front, Rect(-23.7f, -22.0f, 23.7f, -0.9f, 1.2f), -0.42f);
        front.Dents.Add(new(Line(0.2f, 0, -25.2f, 5.4f, -23.5f, -5.4f, -23.5f), 0.3f, 0.1f));
        c.Piece(line, 0, z, (0.9f, 0.15f), front);
        var over = Line(0.9f, [.. Arch(near ? 5 : 1, 24.9f, 3.4f, 25.3f, 11.0f, 24.9f, 19.0f, 23.2f, 21.7f, 12.0f, 24.2f, 0, 24.9f), .. Arch(near ? 5 : 1, -22.4f, 6.4f, -18.6f, 8.8f, -10.0f, 9.9f, 0, 10.2f)]);
        c.Piece(over, z - 0.3f, z + bulge, (1.5f, 0.05f));
        c.Board(43, 0.9f, -1.45f, -h + 1.0f, -h + 7, 32, 1.27f, (true, false));
        var inside = On();
        void Put(Vector2[] what, float at, float thick, Matter of) { var part = new Mesh().Plate(what, thick, 0.1f, of, 1); inside.On.Put(part, Matrix4x4.CreateTranslation(0, 0, at)); }
        Put(Rect(-24, -h + 6, 24, 22.0f, 1), -1.45f, 0.9f, Matter.Circuit);
        // The sensor lies across, between two holders, with what drives it above.
        Put(Rect(-10.5f, 14.4f, 10.5f, 16.6f, 0.9f), 6.5f, 2.2f, Matter.Bolt);
        foreach (var s in new[] { -1, 1 }) Put(Rect(s * 10.8f, 11.6f, s * 15.4f, 19.0f, 0.5f), 6.5f, 3.4f, Matter.PrintBlack);
        Put(Rect(-4.8f, 17.4f, 4.8f, 22.0f, 0.4f), 5.5f, 3.0f, Matter.PrintBlack);
        c.Mesh.Put(inside.On, Matrix4x4.CreateScale(0.001f));
        // The middle of its depth is where that of all others is.
        for (var i = 0; i < c.Mesh.Vertices.Count; i++) c.Mesh.Vertices[i] = c.Mesh.Vertices[i] with { At = c.Mesh.Vertices[i].At - new Vector3(0, 0, bulge / 2 * 0.001f) };
        return c.Mesh;
    }

    /// <summary>The one of Boktai: clear, and in its thicker top is the sensor that feels the sun.</summary>
    public static Mesh GbaSun(Ink ink, bool near)
    {
        var c = new Cast(ink, near, Matter.CartClear);
        const float h = 21.5f, foot = 27.0f, step = 6.2f, z = 3.9f, bulge = 2.4f;
        var line = Line(0.7f, [foot, -h, foot, step - 0.4f, .. Arch(near ? 5 : 1, 28.5f, step, 27.6f, 12.5f, 25.6f, 17.8f, 22.4f, 19.6f, 12.0f, 21.0f, 0, h), -foot, step - 0.4f, -foot, -h]);
        var back = On();
        c.Screw(back, 0, 10.4f, 1.9f, 2.4f, Head.Wing);
        back.Dents.Add(new(Mesh.Circle(1.9f, 24, 0, 3.6f), 0.4f, 0.3f));
        c.Piece(line, -z, 0, (0.15f, 1.0f), behind: back, mouth: new(-22.5f, 22.5f, -2.6f, -0.3f, 7));
        var front = On();
        front.Dents.Add(new(Rect(-24.3f, -17.6f, 24.3f, 4.8f, 1.6f), 0.5f, 0.22f));
        c.Label(front, Rect(-23.7f, -17.0f, 23.7f, 4.2f, 1.2f), -0.42f);
        front.Dents.Add(new(Line(0.2f, 0, -20.4f, 5.4f, -18.6f, -5.4f, -18.6f), 0.3f, 0.1f));
        c.Piece(line, 0, z, (0.9f, 0.15f), front);
        c.Piece(Line(0.9f, [.. Arch(near ? 5 : 1, 28.0f, step + 0.3f, 27.1f, 12.4f, 25.1f, 17.4f, 22.0f, 19.1f, 12.0f, 20.5f, 0, 21.0f)]), z - 0.3f, z + bulge, (1.5f, 0.05f));
        c.Board(43, 0.9f, -1.45f, -h + 1.0f, -h + 7, 32, 1.27f, (true, false));
        var inside = On();
        void Put(Vector2[] what, float at, float thick, Matter of) { var part = new Mesh().Plate(what, thick, 0.1f, of, 1); inside.On.Put(part, Matrix4x4.CreateTranslation(0, 0, at)); }
        Put(Rect(-24, -h + 6, 24, 17.4f, 1), -1.45f, 0.9f, Matter.Circuit);
        // Two chips, the sensor beside them with its three legs, and the pads at the ends.
        foreach (var x in new[] { -7.0f, 15.6f })
        {
            Put(Rect(x - 1.9f, 9.8f, x + 1.9f, 14.8f, 0.3f), 0.6f, 1.5f, Matter.PrintBlack);
            if (near) for (var i = 0; i < 4; i++) foreach (var s in new[] { -1, 1 }) Put(Rect(x + s * 2.5f - 0.6f, 10.2f + i * 1.25f, x + s * 2.5f + 0.6f, 10.7f + i * 1.25f), -0.2f, 0.4f, Matter.Bolt);
        }
        Put(Rect(4.6f, 12.4f, 9.6f, 16.0f, 0.4f), 1.4f, 2.0f, Matter.PrintBlack);
        foreach (var (x, y) in new[] { (3.8f, 14.4f), (10.2f, 13.2f), (10.2f, 15.4f) }) Put(Mesh.Circle(0.6f, 12, x, y), 0.2f, 0.8f, Matter.Bolt);
        Put(Rect(-20.2f, 12.4f, -17.4f, 15.2f, 0.2f), -0.4f, 0.2f, Matter.Pad);
        Put(Rect(20.6f, 14.2f, 21.6f, 15.2f, 0.2f), -0.4f, 0.2f, Matter.Pad);
        c.Mesh.Put(inside.On, Matrix4x4.CreateScale(0.001f));
        for (var i = 0; i < c.Mesh.Vertices.Count; i++) c.Mesh.Vertices[i] = c.Mesh.Vertices[i] with { At = c.Mesh.Vertices[i].At - new Vector3(0, 0, bulge / 2 * 0.001f) };
        return c.Mesh;
    }

    // ---- Sega ----

    /// <summary>The usual one of the Genesis: glossy, with ends that curve away.</summary>
    public static Mesh Genesis(Ink ink, bool near)
    {
        var c = new Cast(ink, near, Matter.CartGloss);
        const float w = 51.5f, h = 33.35f, z = 8.5f, lx = 36.4f, ly = -25.6f;
        var line = Line(1.8f, w, -h, w, h, -w, h, -w, -h);
        var back = On();
        back.Dents.Add(new(Rect(-40, 19.0f, 40, 27.5f, 4.2f, 6), 2.2f, 0.6f));
        c.Shape(back, "sega", 0, 11.8f, 24, 7.6f, Sega(24, 7.6));
        back.Dents.Add(new(Rect(-36.4f, -21.9f, 36.4f, 6.4f, 1.6f), 0.35f, 0.15f));
        c.Print(back, 0, -7.75f, 72, 27.5f, 0x0E0E10, 0xD6D6DA, "CAUTION", [Off, Clean, Dry, Shut], "1234", -0.30f);
        foreach (var s in new[] { -1, 1 }) c.Screw(back, s * 42.5f, -13.5f, 2.5f, 3.6f);
        c.Piece(line, -z, 0, (0.2f, 1.6f), behind: back, mouth: new(-41, 41, -5.2f, -0.4f, 12));
        var front = On();
        if (near) front.Dents.Add(new(Around(-lx, lx, ly, h - 1.1f, 1.6f, 0.05f, 0.7f), 0.5f, 0.1f));
        c.Label(front, [.. Rect(-lx, ly, lx, h + 9, 1.6f).Where(p => p.Y < h - 2), new(lx, h - 0.8f), new(-lx, h - 0.8f)], 0.05f);
        c.Over(-lx, lx, z, _ => h, 0.8f, h - ly, 5.5f);
        c.Piece(line, 0, z, (0.8f, 0.2f), front, sides: (8.0f, 6.2f));
        c.Board(78, 1.4f, -2.8f, -h + 1.5f, -h + 12, 32, 2.40f, (true, true));
        return c.Mesh;
    }
    private static Func<Geometry> Sega(double w, double h) => () =>
    {
        // Three lines, one in the other, as the letters are drawn.
        var t = Ink.Text("SEGA", h * 1.05, Brushes.White, true, "Arial Black, Arial", true);
        var g = t.BuildGeometry(new(0, 0));
        var b = g.Bounds;
        g.Transform = new TransformGroup { Children = { new TranslateTransform(-b.X, -b.Y), new ScaleTransform((w - 1.6) / b.Width, (h - 1.6) / b.Height), new TranslateTransform(0.8, 0.8) } };
        return g;
    };

    /// <summary>The tall one that Electronic Arts made for itself, with a yellow tab.</summary>
    public static Mesh GenesisTall(Ink ink, bool near)
    {
        var c = new Cast(ink, near, Matter.CartGloss);
        const float w = 51.5f, h = 48, z = 8.5f, lx0 = -29.0f, lx1 = 43.0f, ly = -30.1f, notch = -33.2f, n0 = 12.4f, n1 = 39.4f;
        // The tab stands in a gap of its left side.
        var line = Line(1.6f, w, -h, w, h, -w, h, -w, n1, notch, n1, notch, n0, -w, n0, -w, -h);
        var back = On();
        back.Dents.Add(new(Rect(-36.4f, -14, 30, 14, 1.6f), 0.35f, 0.15f));
        c.Print(back, -3.2f, 0, 65.5f, 27.2f, 0x0E0E10, 0xD6D6DA, "ELECTRONIC ARTS", [Off, Clean, Dry, Shut], "EA", -0.30f);
        foreach (var (x, y) in new[] { (-42f, 38f), (24f, 38f), (-42f, -20f), (42f, -20f) }) c.Screw(back, x, y, 2.4f, 3.6f, Head.Cross);
        c.Piece(line, -z, 0, (0.2f, 1.4f), behind: back, mouth: new(-41, 41, -5.2f, -0.4f, 12));
        var front = On();
        c.Label(front, [.. Rect(lx0, ly, lx1, h + 9, 2.4f).Where(p => p.Y < h - 3), new(lx1, h - 1.4f), new(lx0, h - 1.4f)], 0.05f);
        c.Over(lx0, lx1, z, _ => h, 1.4f, h - ly, 5);
        if (near)
        {
            front.Dents.Add(new(Around(lx0, lx1, ly, h - 1.7f, 2.4f, 0.35f, 0.65f), 0.5f, 0.1f));
            front.Dents.Add(new(Rect(-46.6f, -h + 1.7f, -46.0f, 10.2f), 0.5f, 0.1f));
        }
        c.Piece(line, 0, z, (1.4f, 0.2f), front);
        var tab = On();
        tab.Dents.Add(new(Rect(-43.6f, 18.4f, -37.2f, 33.4f, 0.6f), 0.7f, 0.2f));
        c.Piece(Rect(-49.6f, n0 + 0.8f, notch + 1, n1 - 0.8f, 1.2f), -6.4f, 7.6f, (1.2f, 1.2f), tab, of: Matter.Yellow);
        c.Board(78, 1.4f, -2.8f, -h + 1.5f, -h + 12, 32, 2.40f, (true, true));
        return c.Mesh;
    }

    /// <summary>The one of Accolade: slanted upper corners, and ribs for the fingers at both sides.</summary>
    public static Mesh GenesisAccolade(Ink ink, bool near)
    {
        var c = new Cast(ink, near, Matter.CartGloss);
        const float w = 51.5f, h = 48, z = 8.5f, lx = 38.0f, ly = -27.4f;
        var line = Line(0.8f, w, -h, w, h - 6.6f, w - 8.6f, h, -w + 8.6f, h, -w, h - 6.6f, -w, -h);
        var (front, back) = (On(), On());
        back.Dents.Add(new(Rect(-36.4f, -14, 36.4f, 14, 1.6f), 0.35f, 0.15f));
        c.Print(back, 0, 0, 72, 27.2f, 0x0E0E10, 0xD6D6DA, "ACCOLADE", [Off, Clean, Dry, Shut], "1234", -0.30f);
        foreach (var (x, y) in new[] { (-40f, 36f), (40f, 36f), (-42f, -20f), (42f, -20f) }) c.Screw(back, x, y, 2.4f, 3.6f, Head.Cross);
        c.Piece(line, -z, 0, (0.2f, 1.2f), behind: back, mouth: new(-41, 41, -5.2f, -0.4f, 12));
        // The sides are lower than the middle, with grooves up to their edge.
        foreach (var s in new[] { -1, 1 })
            for (var i = 0; i < 4; i++) front.Dents.Add(new(Rect(s * 43.4f, 31.0f - i * 5.6f, s * (w - 1.4f), 34.0f - i * 5.6f, 1.2f, 3), 1.7f, 0.5f));
        if (near) foreach (var s in new[] { -1, 1 }) front.Dents.Add(new(Rect(s * 41.1f, -h + 1.4f, s * 41.7f, h - 1.6f), 0.5f, 0.1f));
        if (near) front.Dents.Add(new(Rect(-40.0f, -h + 1.4f, 40.0f, -h + 1.9f), 0.3f, 0.08f));
        c.Label(front, [.. Rect(-lx, ly, lx, h + 9, 3.0f).Where(p => p.Y < h - 4), new(lx, h - 1.2f), new(-lx, h - 1.2f)], 0.05f);
        c.Over(-lx, lx, z, _ => h, 1.2f, h - ly, 5);
        c.Piece(line, 0, z, (1.2f, 0.2f), front);
        c.Board(78, 1.4f, -2.8f, -h + 1.5f, -h + 12, 32, 2.40f, (true, true));
        return c.Mesh;
    }

    public static Mesh Sms(Ink ink, bool near)
    {
        var c = new Cast(ink, near, Matter.CartGloss);
        const float w = 54, h = 34.75f, z = 8, neck = 52.6f;
        // The end that is held is a little narrower where its ribs are.
        var line = Line(0.8f, w, -h, w, 12.4f, neck, 12.4f, neck, 18.2f, w, 18.2f, w, h, 50.6f, h, 50.6f, h - 0.6f, -50.6f, h - 0.6f, -50.6f, h, -w, h, -w, 18.2f, -neck, 18.2f, -neck, 12.4f, -w, 12.4f, -w, -h);
        var (front, back) = (On(), On());
        foreach (var s in new[] { front, back }) for (var i = 0; i < 3; i++) s.Dents.Add(new(Rect(-neck + 1.0f, 13.1f + i * 1.8f, neck - 1.0f, 14.0f + i * 1.8f), 0.8f, 0.15f));
        front.Dents.Add(new(Rect(-52.3f, 19.0f, 52.3f, 33.0f, 0.7f), 0.45f, 0.15f));
        c.Label(front, Rect(-52.0f, 19.3f, 52.0f, 32.8f, 0.5f), -0.38f);
        back.Dents.Add(new(Rect(-34, -20, 34, 8, 1.2f), 0.35f, 0.15f));
        c.Print(back, 0, -6, 67.2f, 27.2f, 0x0E0E10, 0xD6D6DA, "CAUTION", [Off, Clean, Dry, Shut], "SEGA", -0.30f);
        foreach (var s in new[] { -1, 1 }) c.Screw(back, s * 43, -6, 2.4f, 3.4f);
        c.Shape(back, "sega", 0, 26.0f, 24, 7.6f, Sega(24, 7.6));
        c.Piece(line, -z, 0, (0.2f, 0.8f), behind: back, mouth: new(-38, 38, -4.8f, -0.4f, 12));
        c.Piece(line, 0, z, (0.8f, 0.2f), front);
        c.Board(66, 1.3f, -2.6f, -h + 1.5f, -h + 12, 25, 2.54f, (true, true));
        return c.Mesh;
    }

    public static Mesh Gg(Ink ink, bool near)
    {
        var c = new Cast(ink, near, Matter.CartGloss);
        const float w = 33.5f, h = 34, z = 5, low = 3.4f;
        var line = Line(1.8f, w, -h, w, h, -w, h, -w, -h);
        var back = On();
        back.Dents.Add(new(Rect(-25, 3.4f, 25, 28, 0.6f), 0.35f, 0.15f));
        c.Words(back, "SEGA ENTERPRISES", 0, 21.5f, 4.2f, -0.35f);
        c.Words(back, "GAME GEAR CARTRIDGE", 0, 15.5f, 3.6f, -0.35f);
        c.Words(back, "MADE IN JAPAN", 0, 8.0f, 3.6f, -0.35f);
        c.Screw(back, 0, -12.6f, 3.4f, 2.8f);
        c.Piece(line, -z, 0, (0.15f, 1.2f), behind: back, mouth: new(-27, 27, -3.2f, -0.4f, 9));
        // A round hood lies around the upper part of its sticker.
        var face = On();
        const float x = 27.6f, y0 = -18.6f, y1 = 21.4f;
        Vector2[] Corners(float by) => [.. Mesh.Round(2 * (x + by), y1 - y0 + 2 * by, 6.4f + by, 6, 0, (y0 + y1) / 2).Where(p => p.Y > 0), .. Mesh.Round(2 * (x + by), y1 - y0 + 2 * by, 2.0f + by, 4, 0, (y0 + y1) / 2).Where(p => p.Y < 0)];
        face.Dents.Add(new(Corners(0.5f), 0.45f, 0.2f));
        c.Label(face, Corners(0), -0.38f);
        c.Shape(face, "ggpill", 0, -26.8f, 26, 6.6f, () =>
        {
            Geometry Ring(double i) => new RectangleGeometry(new(i, i, 26 - 2 * i, 6.6 - 2 * i), 3.3 - i, 3.3 - i);
            var word = Sega(16, 6.4)().Clone();
            word.Transform = new TransformGroup { Children = { word.Transform, new TranslateTransform(5, 0.1) } };
            return new GeometryGroup { FillRule = FillRule.Nonzero, Children = { Geometry.Combine(Ring(0.4), Ring(0.75), GeometryCombineMode.Exclude, null), word } };
        }, sunk: true, fine: 14);
        c.Piece(Line(1.4f, w, -h, w, h - 2, -w, h - 2, -w, -h), 0, low, (0.7f, 0.15f), face);
        var hood = On();
        for (var i = 0; i < 3; i++) hood.Dents.Add(new(Rect(-16.4f, 25.6f + i * 1.9f, 16.4f, 26.4f + i * 1.9f), 0.5f, 0.1f));
        const float inner = 29.6f, end = 5.2f, roof = 23.0f, r = 7.4f;
        var arch = new List<Vector2>();
        for (var i = 0; i <= 7; i++) { var a = MathF.PI / 2 * i / 7; arch.Add(new(-inner + r - r * MathF.Cos(a), roof - r + r * MathF.Sin(a))); }
        for (var i = 0; i <= 7; i++) { var a = MathF.PI / 2 * i / 7; arch.Add(new(inner - r + r * MathF.Sin(a), roof - r + r * MathF.Cos(a))); }
        c.Piece([.. Line(1.6f, inner, end, w, end, w, h, -w, h, -w, end, -inner, end), .. arch], 0, z, (1.3f, 0.05f), hood);
        c.Board(52, 1.0f, -1.8f, -h + 1.0f, -h + 9, 45, 1.10f, (true, false));
        return c.Mesh;
    }

    // ---- What is not a cartridge that was sold ----

    /// <summary>The board of an arcade machine in a shell of our own, with a window.</summary>
    public static Mesh Arcade(Ink ink, bool near)
    {
        var c = new Cast(ink, near, Matter.Cart);
        const float w = 66, h = 48, z = 9.5f;
        var line = Line(3.0f, w - 6, -h, w - 6, -h + 7, w, -h + 13, w, h, -w, h, -w, -h + 13, -w + 6, -h + 7, -w + 6, -h);
        var back = On();
        back.Dents.Add(new(Rect(-40.4f, -5.4f, 40.4f, 33.4f, 1.6f), 0.35f, 0.15f));
        c.Print(back, 0, 14, 80, 38, 0x0E0E10, 0xD6D6DA, "CAUTION", [Off, Clean, Dry, Shut], "JAMMA", -0.30f);
        foreach (var (x, y) in new[] { (-54f, 37f), (54f, 37f), (-54f, -27f), (54f, -27f) }) c.Screw(back, x, y, 2.7f, 3.6f, Head.Cross);
        c.Piece(line, -z, 0, (0.2f, 2.0f), behind: back, mouth: new(-57, 57, -4.6f, -0.4f, 13));
        var front = On();
        front.Dents.Add(new(Rect(-59.6f, -0.1f, 59.6f, 40.1f, 1.2f), 0.45f, 0.2f));
        c.Label(front, Rect(-59, 0.5f, 59, 39.5f, 0.8f), -0.38f);
        front.Dents.Add(new(Rect(-57, -34, 57, -6, 2.4f), 4.4f, 0.6f, Matter.Circuit));
        for (var i = 0; i < 5; i++) c.Chip(front, -42 + i * 21, -13.4f, 16, 6, -4.4f, 10);
        for (var i = 0; i < 3; i++) c.Chip(front, -36 + i * 36, -25.6f, 25, 8, -4.4f, 16);
        c.Piece(line, 0, z, (2.0f, 0.2f), front);
        c.Board(110, 1.6f, -2.4f, -h + 1.5f, -h + 13, 28, 3.90f, (true, true));
        return c.Mesh;
    }

    /// <summary>A disk of three and a half inches, with the label above and the metal slide below.</summary>
    /// <param name="shutter">With its shutter, closed. Without it, <see cref="Shutter"/> goes over it.</param>
    public static Mesh Floppy(Ink ink, bool near, bool shutter = true)
    {
        var c = new Cast(ink, near, Matter.Cart);
        const float w = 45, h = 47, z = 1.65f;
        // One corner is cut off, so that it only goes in one way.
        var line = Line(1.2f, w - 4.5f, -h, w, -h + 4.5f, w, h, -w, h, -w, -h);
        var (front, back) = (On(), On());
        // The hollow for the sticker, which goes on over the edge to the back.
        front.Dents.Add(new(Rect(-36.6f, -13.0f, 36.6f, h - 0.7f, 1.2f), 0.18f, 0.08f));
        c.Label(front, Rect(-36, -12.4f, 36, h - 1.0f, 1.0f), -0.14f);
        back.Dents.Add(new(Rect(-36.6f, 26, 36.6f, h - 0.7f, 1.2f), 0.18f, 0.08f));
        back.On.Fill(Rect(-36, 26.6f, 36, h - 1.0f, 1.0f), -0.14f, true, Matter.Paper);
        foreach (var s in new[] { front, back })
        {
            var x = s == front ? 1 : -1;
            // The shutter lies in a field of its own that is as long as it slides.
            // In it is the window to the disk itself.
            s.Dents.Add(new(Rect(x * -29.6f, -h + 0.7f, x * 33.0f, -15.4f, 0.6f), 0.35f, 0.12f, In: near ? [new(Rect(-5.2f, -41.4f, 5.2f, -20.6f, 1.2f), 0.85f, 0.15f, Matter.Magnetic)] : null));
            // Two square holes at its upper corners say that it is a dense one and that it may be written on.
            foreach (var e in new[] { -1, 1 }) s.Dents.Add(new(Rect(e * 39.2f, 38.6f, e * 42.6f, 43.0f), near ? 0.9f : 0.3f, 0.08f, e * x < 0 ? Matter.Hole : null));
        }
        if (near) front.Dents.Add(new(Line(0.1f, -41.0f, -43.0f, -39.0f, -39.6f, -40.4f, -39.6f, -40.4f, -34.6f, -41.6f, -34.6f, -41.6f, -39.6f, -43.0f, -39.6f), 0.25f, 0.05f));
        // The hub of the disk itself.
        back.Dents.Add(new(Mesh.Circle(14.4f, near ? 48 : 16, 0, 2.2f), 0.45f, 0.15f, Matter.Rubber));
        back.On.Put(new Mesh().Turned(Matter.Silver, true, false, near ? 48 : 16, (13.0f, 0), (12.7f, 0.18f), (4.0f, 0.18f)), 0, 2.2f, -0.42f);
        back.On.Fill(Rect(-2, 0.2f, 2, 4.2f, 0.2f, 1), -0.21f, true, Matter.Hole);
        back.On.Fill(Rect(6.6f, -0.6f, 10.4f, 2.0f, 0.2f, 1), -0.21f, true, Matter.Hole);
        c.Words(front, "HD", 41.0f, -30.0f, 4.4f, 0);
        c.Piece(line, -z, z, (0.5f, 0.5f), front, back);
        if (shutter) c.Mesh.Put(Shutter());
        return c.Mesh;
    }

    /// <summary>How far the shutter of a disk slides until its opening is over the window, to the right when the label is in front.</summary>
    public const float Slides = 0.01125f;
    /// <summary>The metal shutter of a disk, bent around its lower edge, where it is when it is closed.</summary>
    public static Mesh Shutter()
    {
        const float low = -47.06f, z = 1.69f;
        var all = new Mesh();
        foreach (var x in new[] { 1, -1 })
        {
            var (line, hole) = (Rect(x * -29, low, x * 21, -16.0f, 0.5f), Rect(x * -17.0f, -42, x * -5.5f, -20, 0.7f));
            var side = new Mesh().Fill(Mesh.Holed(line, [hole]), 0, true, Matter.Shutter);
            side.Skin([(line, -0.34f), (line, 0)], Matter.Shutter);
            side.Skin([([.. hole.Reverse()], -0.22f), ([.. hole.Reverse()], 0)], Matter.Shutter);
            all.Put(side, (x < 0 ? Matrix4x4.CreateRotationY(MathF.PI) : Matrix4x4.Identity) * Matrix4x4.CreateTranslation(0, 0, x * z));
        }
        all.Put(new Mesh().Fill(Rect(-29, -z, 21, z), 0, true, Matter.Shutter), Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(0, low, 0));
        return new Mesh().Put(all, Matrix4x4.CreateScale(0.001f));
    }
}
