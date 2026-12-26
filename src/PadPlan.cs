using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace VibeCast.Retro;

/// <summary>A button of a drawn controller.</summary>
/// <param name="Label">What is printed on it, or beside it at <paramref name="At"/>.</param>
/// <param name="Behind">It lies on the back or the upper edge, so that the body covers a part of it.</param>
internal sealed record PadPart(Button Button, Geometry Shape, Color Colour, string Label, Color Ink, double Size, Point At, bool Behind)
{
    /// <summary>One arm of a cross that is drawn in one piece, so that this shows only while it is lit.</summary>
    public bool Arm { get; init; }
}

/// <summary>A stick. It lights when it is pressed in, on the consoles that know that.</summary>
/// <param name="Rings">Its cap has ridges all around, and not a hollow for the thumb.</param>
internal sealed record PadStick(bool Other, Point Middle, double Size, Color Colour, string Label, Button? Button, bool Rings = false);

/// <summary>
/// How the own controller of a console looks: its outline, its colours and where its buttons lie. The proportions were measured on photos of the
/// real ones, and the names of their makers are left out. A handheld is shown as a whole. What is the same on both sides is written once, for
/// the left one, around a middle at 380.
/// </summary>
internal sealed class PadPlan
{
    public Rect Frame { get; private init; }
    public List<Action<DrawingContext>> Body { get; } = [];
    /// <summary>The line around its body, and the colour of that.</summary>
    public (Geometry Line, Color Colour)? Shape { get; private set; }
    /// <summary>Where the remote of the Wii lies in its picture.</summary>
    public static Rect Remote { get; } = new(400, -26, 130, 556);
    public List<PadPart> Parts { get; } = [];
    public List<PadStick> Sticks { get; } = [];

    private readonly GameSystem _console;
    private PadPlan(GameSystem console) => _console = console;

    private static readonly Color White = Look.Rgb(0xF4F5F8), Black = Look.Rgb(0x1B1C21), Red = Look.Rgb(0xD6353A), Blue = Look.Rgb(0x2F62CF), Green = Look.Rgb(0x2E9A55), Yellow = Look.Rgb(0xE9B52B), Night = Look.Rgb(0x33353D), Grey = Look.Rgb(0x7C7E8B);

    /// <param name="console">Null for one that stands for all of them.</param>
    public static PadPlan Of(GameSystem? console)
    {
        var c = console ?? GameSystem.Snes;
        var p = new PadPlan(c)
        {
            Frame = c.Id switch
            {
                "gb" => new(-6, -4, 312, 500), "gbc" => new(-6, -4, 312, 520), "nes" => new(0, 0, 760, 344), "sms" => new(0, 6, 760, 344), "snes" => new(0, -22, 760, 366), "genesis" => new(0, -4, 760, 428),
                "gba" => new(0, 4, 760, 446), "gg" => new(0, 0, 760, 418), "n64" => new(20, 0, 720, 610), "xbox" => new(20, -36, 720, 574), "x360" => new(20, -58, 720, 586), "gc" => new(10, -56, 740, 604), "wii" => new(20, -40, 720, 590), "dc" => new(60, -8, 640, 636), WiiU.Id => new(4, -34, 752, 446), "arcade" => new(8, -38, 744, 484), _ => new(8, -42, 744, 518),
            },
        };
        switch (c.Id)
        {
            case "nes": p.Nes(); break;
            case "sms": p.Master(); break;
            case "genesis": p.Genesis(); break;
            case "gb": p.GameBoy(); break;
            case "gbc": p.GameBoyColor(); break;
            case "gba": p.Advance(); break;
            case "gg": p.GameGear(); break;
            case "psx": p.Shock(Look.Rgb(0xB3B1B5), Look.Rgb(0x3E3F46), Look.Rgb(0x55565D), Look.Rgb(0x4A4B52)); break;
            case "ps2": p.Shock(Look.Rgb(0x2C2D32), Look.Rgb(0x17181C), Look.Rgb(0x303138), Look.Rgb(0xA9ABB6)); break;
            case "ps3": p.Shock(Look.Rgb(0x303238), Look.Rgb(0x17181C), Look.Rgb(0x34363D), Look.Rgb(0xD5D7DF), home: true); break;
            case "n64": p.N64(); break;
            case "xbox": p.Xbox(); break;
            case "x360": p.Xbox360(); break;
            case "gc": p.Cube(); break;
            case "wii": p.Wii(); break;
            case "dc": p.Dream(); break;
            case WiiU.Id: p.Slate(); break;
            case "arcade": p.Panel(); break;
            case "dos": case Mac.Id: p.Computer(); break;
            default: p.Snes(); break;
        }
        return p;
    }

    /// <summary>The button at this point, for the pointer.</summary>
    public Button? At(Point at)
    {
        foreach (var s in Sticks) if (s.Button is { } b && (at - s.Middle).Length < s.Size * 1.2) return b;
        return Parts.Where(p => p.Shape.FillContains(at)).Reverse().OrderBy(p => p.Behind).FirstOrDefault()?.Button;
    }

    // ---- What they are made of ----

    private static Geometry Bar(double x, double y, double w, double h, double round) => new RectangleGeometry(new Rect(x, y, w, h), round, round);
    private static Geometry Disc(double x, double y, double r) => new EllipseGeometry(new Point(x, y), r, r);
    private static Geometry Turned(Geometry g, double angle, double x, double y) { g.Transform = new RotateTransform(angle, x, y); return g; }
    private static Geometry Both(params Geometry[] all) => all.Aggregate((a, b) => new CombinedGeometry(GeometryCombineMode.Union, a, b)).GetOutlinedPathGeometry();
    private static Color Mix(Color a, Color b, double by) => Color.FromRgb((byte)(a.R + (b.R - a.R) * by), (byte)(a.G + (b.G - a.G) * by), (byte)(a.B + (b.B - a.B) * by));
    private static Color Lit(double by) => Color.FromArgb((byte)(by * 255), 255, 255, 255);
    private static Color Dark(double by) => Color.FromArgb((byte)(by * 255), 0, 0, 0);
    private static Pen Line(Brush b, double thick) { var p = new Pen(b, thick) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }

    private static Geometry Mirrored(Geometry g) { var m = g.Clone(); m.Transform = new MatrixTransform(-1, 0, 0, 1, 760, 0); return m; }
    /// <summary>The left side, which reaches a little over the middle, and the same at the right.</summary>
    private static Geometry Sides(params Geometry[] left) { var l = Both(left); return Both(l, Mirrored(l)); }

    /// <summary>A shape with these corners, all of them a little round.</summary>
    private static Geometry Cut(double round, params (double X, double Y)[] all)
    {
        var points = all.Select(p => new Point(p.X, p.Y)).ToArray();
        Point To(Point from, Point to) => from + (to - from) * Math.Min(0.5, round / (to - from).Length);
        var g = new StreamGeometry();
        using (var s = g.Open())
            for (var i = 0; i < points.Length; i++)
            {
                var (before, at, after) = (points[(i + points.Length - 1) % points.Length], points[i], points[(i + 1) % points.Length]);
                if (i == 0) s.BeginFigure(To(at, before), true, true); else s.LineTo(To(at, before), true, true);
                s.QuadraticBezierTo(at, To(at, after), true, true);
            }
        return g;
    }
    private static Geometry Eight(double x, double y, double r) => Cut(4, [.. Enumerable.Range(0, 8).Select(i => (x + r * Math.Cos((i + 0.5) * Math.PI / 4), y + r * Math.Sin((i + 0.5) * Math.PI / 4)))]);

    private void Fill(Geometry g, Color top, Color? bottom = null, Color? edge = null, double thick = 2)
    {
        g.Freeze();
        var brush = Pieces.Slope(top, bottom ?? top, 90);
        var pen = edge is { } e ? Line(Pieces.Solid(e), thick) : null;
        Body.Add(dc => dc.DrawGeometry(brush, pen, g));
    }
    private void Trace(string path, Color colour, double thick = 2, bool both = false)
    {
        foreach (var g in both ? new[] { Geometry.Parse(path), Mirrored(Geometry.Parse(path)) } : [Geometry.Parse(path)])
        {
            g.Freeze();
            var pen = Line(Pieces.Solid(colour), thick);
            Body.Add(dc => dc.DrawGeometry(null, pen, g));
        }
    }

    /// <summary>The case: thick, with light on its upper edge and shade on the lower one.</summary>
    private void Shell(Geometry g, Color colour)
    {
        g.Freeze();
        Shape ??= (g, colour);
        var face = new LinearGradientBrush([new(Mix(colour, White, 0.2), 0), new(colour, 0.4), new(Mix(colour, Black, 0.3), 1)], 90);
        var rim = new LinearGradientBrush([new(Lit(0.42), 0), new(Lit(0.1), 0.45), new(Dark(0.3), 1)], 90);
        face.Freeze();
        rim.Freeze();
        Brush under = Pieces.Solid(Mix(colour, Black, 0.72));
        Pen light = Line(rim, 11), edge = Line(Pieces.Solid(Mix(colour, Black, 0.6)), 2);
        Body.Add(dc =>
        {
            dc.PushTransform(new TranslateTransform(0, 6));
            dc.DrawGeometry(under, null, g);
            dc.Pop();
            dc.DrawGeometry(face, null, g);
            dc.PushClip(g);
            dc.DrawGeometry(null, light, g);
            dc.Pop();
            dc.DrawGeometry(null, edge, g);
        });
    }

    /// <summary>Something let into the case: dark at the top and light at the lower edge.</summary>
    private void Well(Geometry g, Color colour)
    {
        g.Freeze();
        var rim = new LinearGradientBrush(Dark(0.55), Lit(0.3), 90);
        rim.Freeze();
        var pen = Line(rim, 3);
        var brush = Pieces.Slope(Mix(colour, Black, 0.35), Mix(colour, White, 0.06), 90);
        Body.Add(dc => dc.DrawGeometry(brush, pen, g));
    }

    private void Put(Button b, Geometry g, Color colour, Color? ink = null, double size = 28, Point? at = null, bool behind = false, string? label = null, bool arm = false)
    {
        if (!_console.Buttons.TryGetValue(b, out var own)) return;
        g.Freeze();
        var box = g.Bounds;
        Parts.Add(new(b, g, colour, label ?? own, ink ?? White, size, at ?? new(box.X + box.Width / 2, box.Y + box.Height / 2), behind) { Arm = arm });
    }

    /// <summary>A cross in one piece, with an arrow on each arm.</summary>
    private void Cross(double x, double y, double thick, double arm, Color colour, Color? hole = null, bool arrows = true)
    {
        var (h, far) = (thick / 2, thick / 2 + arm);
        Geometry Whole(double more) => Both(Bar(x - h - more, y - far - more, thick + more * 2, (far + more) * 2, 5 + more), Bar(x - far - more, y - h - more, (far + more) * 2, thick + more * 2, 5 + more));
        if (hole is { } dark) Well(Whole(4), dark);
        var whole = Whole(0);
        Fill(whole, Mix(colour, White, 0.16), Mix(colour, Black, 0.25), Mix(colour, Black, 0.6));
        foreach (var (b, dx, dy) in new[] { (Button.Up, 0, -1), (Button.Down, 0, 1), (Button.Left, -1, 0), (Button.Right, 1, 0) })
        {
            Put(b, dx == 0 ? Bar(x - h, dy < 0 ? y - far : y + h, thick, arm, 5) : Bar(dx < 0 ? x - far : x + h, y - h, arm, thick, 5), colour, label: "", arm: true);
            if (!arrows) continue;
            var (mx, my, s) = (x + dx * (h + arm * 0.56), y + dy * (h + arm * 0.56), thick * 0.2);
            Fill(Cut(1, (mx + dx * s, my + dy * s), (mx - dx * s * 0.7 - dy * s, my - dy * s * 0.7 + dx * s), (mx - dx * s * 0.7 + dy * s, my - dy * s * 0.7 - dx * s)), Mix(colour, Black, 0.45), edge: Mix(colour, White, 0.12), thick: 1);
        }
        Fill(Disc(x, y, thick * 0.26), Mix(colour, Black, 0.4), Mix(colour, White, 0.1));
    }

    /// <summary>A small button with its word beside it.</summary>
    private void Word(Button b, Geometry g, Color colour, Color ink, double x, double y, double size = 17) => Put(b, g, colour, ink, size, new(x, y), label: _console.Buttons.GetValueOrDefault(b)?.ToUpperInvariant());

    private void Stick(bool other, double x, double y, double size, Color colour, Color well, string label = "", bool eight = false, bool rings = false)
    {
        Well(eight ? Eight(x, y, size * 1.5) : Disc(x, y, size * 1.42), well);
        Fill(Disc(x, y, size * 0.8), Mix(well, Black, 0.6));
        var b = other ? Button.R3 : Button.L3;
        Sticks.Add(new(other, new(x, y), size, colour, label, label.Length > 0 && _console.Buttons.TryGetValue(b, out var own) && own == label ? b : null, rings));
    }

    /// <summary>A display that is off, with a little light across it.</summary>
    private void Glass(double x, double y, double w, double h, Color colour)
    {
        Fill(Bar(x, y, w, h, 3), Mix(colour, White, 0.12), Mix(colour, Black, 0.12), Dark(0.6), 3);
        Fill(Geometry.Parse(FormattableString.Invariant($"M{x + w * 0.1} {y + 2}H{x + w * 0.42}L{x + w * 0.16} {y + h - 2}H{x + 2}V{y + h * 0.36}Z")), Lit(0.1), Lit(0.02));
    }

    // ---- The consoles ----

    private void Nes()
    {
        var (light, ink, pill) = (Look.Rgb(0xD6D4CF), Look.Rgb(0xC92A25), Look.Rgb(0x2B2C31));
        Shell(Bar(10, 10, 740, 320, 10), light);
        Well(Bar(31, 63, 698, 246, 7), Look.Rgb(0x26282B));
        var strip = Look.Rgb(0xA3A29F);
        Fill(Geometry.Parse("M248 64H455V89Q455 97 447 97H256Q248 97 248 89Z"), strip);
        Fill(Bar(248, 110, 207, 32, 8), strip);
        Fill(Bar(248, 154, 207, 34, 8), strip);
        Fill(Geometry.Parse("M248 308H455V298Q455 290 447 290H256Q248 290 248 298Z"), strip);
        Fill(Bar(248, 200, 207, 76, 9), light, Mix(light, Black, 0.12), Dark(0.4));
        Fill(Both(Bar(114, 138, 56, 134, 8), Bar(75, 177, 134, 56, 8)), White, light);
        Cross(142, 205, 40, 38, Look.Rgb(0x25262B), Black);
        foreach (var (b, x) in new[] { (Button.Select, 303.0), (Button.Start, 400.0) })
        {
            Well(Bar(x - 35, 222, 70, 32, 16), light);
            Word(b, Bar(x - 31, 227, 62, 22, 11), pill, ink, x, 170, 17);
        }
        foreach (var (b, x) in new[] { (Button.B, 536.0), (Button.A, 640.0) })
        {
            Fill(Bar(x - 44, 195, 88, 88, 7), White, light, Dark(0.4));
            Well(Disc(x, 239, 39), light);
            Put(b, Disc(x, 239, 35), Look.Rgb(0xDD2B24), Look.Rgb(0xE8504B), 21, new(x + 32, 295));
        }
    }

    private void Master()
    {
        var (dark, plate) = (Look.Rgb(0x1E1F23), Look.Rgb(0x7F8189));
        Shell(Bar(10, 14, 740, 324, 9), Look.Rgb(0x2A2B30));
        // The cross lies on a plate of its own, and the right side is a step lower.
        Fill(Bar(300, 24, 440, 74, 5), Look.Rgb(0x35363C), Look.Rgb(0x222327), Dark(0.5));
        Fill(Bar(300, 104, 440, 220, 5), Look.Rgb(0x17181B), edge: Dark(0.6));
        Fill(Bar(24, 26, 268, 300, 5), Look.Rgb(0x141518), edge: Dark(0.6));
        Fill(Bar(33, 35, 250, 282, 10), Look.Rgb(0x141518), edge: Red, thick: 3);
        Fill(Bar(44, 62, 228, 228, 4), Mix(plate, White, 0.15), Mix(plate, Black, 0.3));
        Trace("M44 62L272 290M272 62L44 290", Look.Rgb(0x2A2B30), 3);
        Text("CONTROL PAD", 158, 49, 16, White);
        foreach (var (x, y, a) in new[] { (158.0, 73.0, 0.0), (261, 176, 90), (158, 279, 180), (55, 176, 270) }) Fill(Turned(Cut(1, (x, y - 5), (x + 6, y + 5), (x - 6, y + 5)), a, x, y), White);
        Well(Bar(70, 88, 176, 176, 54), dark);
        Fill(Bar(76, 94, 164, 164, 50), Look.Rgb(0x3B3D44), Look.Rgb(0x1E1F23), Dark(0.6));
        foreach (var (b, x, y, w, h) in new[] { (Button.Up, 134.0, 100.0, 48.0, 48.0), (Button.Down, 134, 204, 48, 48), (Button.Left, 82, 152, 48, 48), (Button.Right, 186, 152, 48, 48) })
            Put(b, Bar(x, y, w, h, 12), Look.Rgb(0x3B3D44), label: "", arm: true);
        Trace("M158 106V126M158 226V246M88 176H108M208 176H228M110 128L122 140M206 128L194 140M110 224L122 212M206 224L194 212", Look.Rgb(0x6B6E78), 4);
        Fill(Disc(158, 176, 20), Look.Rgb(0x17181B), Look.Rgb(0x4A4C55));
        for (var x = 312; x < 474; x += 9) Fill(Bar(x, 112, 3, 38, 1), Look.Rgb(0x4A4C55));
        foreach (var (b, x) in new[] { (Button.B, 546.0), (Button.A, 672.0) })
        {
            Fill(Bar(x - 57, 116, 114, 24, 2), Red);
            Fill(Bar(x - 57, 144, 114, 126, 3), Mix(plate, White, 0.1), Mix(plate, Black, 0.3));
            Well(Disc(x, 207, 46), dark);
            Put(b, Disc(x, 207, 40), Look.Rgb(0x34363D), White, 19, new(x, 128));
        }
        // This one is on the console itself.
        Well(Bar(318, 162, 146, 128, 12), Look.Rgb(0x2A2B30));
        Word(Button.Start, Bar(354, 180, 74, 34, 7), Look.Rgb(0x8B8D99), White, 391, 238);
        Text("on the console", 391, 264, 16, Grey);
    }

    private void Genesis()
    {
        Put(Button.Select, Turned(Bar(556, 20, 104, 70, 12), 22, 608, 55), Look.Rgb(0x3C3E46), size: 16, at: new(618, 47), behind: true, label: "MODE");
        Shell(Sides(Geometry.Parse("M382 20C318 20 262 28 222 44C120 84 52 164 28 254C14 312 18 362 40 388C62 412 100 416 138 402C168 392 188 376 222 360C268 338 322 326 382 326Z")), Look.Rgb(0x28292E));
        Trace("M272 32C262 50 262 60 276 66C340 54 420 54 484 66C498 60 498 50 488 32", Dark(0.5));
        Well(Geometry.Parse("M190 72C262 66 304 104 296 160C286 224 224 274 158 272C92 268 70 220 92 162C110 112 146 76 190 72Z"), Look.Rgb(0x1B1C20));
        Fill(Disc(190, 168, 82), Look.Rgb(0x34353B), Look.Rgb(0x1E1F23), Dark(0.6));
        Cross(190, 168, 46, 44, Look.Rgb(0x3E4047));
        Well(Geometry.Parse("M556 62C634 48 692 82 698 144C704 214 640 268 562 270C486 272 434 236 436 176C438 112 482 76 556 62Z"), Look.Rgb(0x1B1C20));
        Well(Bar(338, 136, 84, 32, 16), Look.Rgb(0x1B1C20));
        Word(Button.Start, Bar(344, 141, 72, 22, 11), Look.Rgb(0x7E808C), White, 380, 190);
        foreach (var (b, x, y, r) in new[] { (Button.L, 482.0, 146.0, 24.0), (Button.X, 546, 114, 24), (Button.R, 614, 98, 24), (Button.Y, 494, 220, 31), (Button.B, 566, 186, 31), (Button.A, 642, 166, 31) })
            Put(b, Disc(x, y, r), r > 30 ? Look.Rgb(0x2D2F36) : Look.Rgb(0x5D606B), size: r > 30 ? 28 : 23);
    }

    private void Snes()
    {
        var (shell, plate, dark, ink) = (Look.Rgb(0xCFCED2), Look.Rgb(0x9C9AA9), Look.Rgb(0x3F4046), Look.Rgb(0x74747F));
        foreach (var (b, x) in new[] { (Button.L, 174.0), (Button.R, 586.0) }) Put(b, Bar(x - 82, -14, 164, 70, 24), Look.Rgb(0xB9B8BF), Night, 22, new(x, 4), true);
        Shell(Both(Disc(168, 176, 156), Disc(592, 176, 156), Geometry.Parse("M168 20H592V296H168Z")), shell);
        Well(Disc(168, 176, 88), Mix(shell, White, 0.2));
        Fill(Disc(168, 176, 85), shell);
        Cross(168, 176, 47, 42, dark, Look.Rgb(0x8A8990));
        Fill(Disc(592, 176, 138), Mix(plate, White, 0.08), Mix(plate, Black, 0.1), Dark(0.3));
        // Two of them lie in a hollow each.
        foreach (var (x, y) in new[] { (557.0, 148.0), (627, 204) }) Well(Turned(Bar(x - 82, y - 38, 164, 76, 38), -38.7, x, y), Mix(shell, White, 0.1));
        foreach (var (b, x) in new[] { (Button.Select, 310.0), (Button.Start, 392.0) })
        {
            Well(Turned(Bar(x - 34, 187, 68, 26, 13), -40, x, 200), shell);
            Word(b, Turned(Bar(x - 30, 190, 60, 20, 10), -40, x, 200), dark, ink, x - 3, 252);
        }
        var (deep, pale) = (Look.Rgb(0x5542A8), Look.Rgb(0xB3AAE0));
        foreach (var (b, c, x, y, tx, ty) in new[] { (Button.X, pale, 592.0, 120.0, 640.0, 82.0), (Button.Y, pale, 522, 176, 478, 216), (Button.A, deep, 662, 176, 708, 136), (Button.B, deep, 592, 232, 544, 270) })
            Put(b, Disc(x, y, 30), c, White, 24, new(tx, ty));
    }

    private void GameBoy()
    {
        var (shell, ink, pill) = (Look.Rgb(0xC9C7C1), Look.Rgb(0x2C3180), Look.Rgb(0x86878E));
        Shell(Geometry.Parse("M14 4H286A10 10 0 0 1 296 14V412A72 72 0 0 1 224 484H14A10 10 0 0 1 4 474V14A10 10 0 0 1 14 4Z"), shell);
        Trace("M5 28H295M24 5V28M276 5V28", Dark(0.28));
        Fill(Geometry.Parse("M32 44H268A10 10 0 0 1 278 54V200A38 38 0 0 1 240 238H32A10 10 0 0 1 22 228V54A10 10 0 0 1 32 44Z"), Look.Rgb(0x777684), Look.Rgb(0x65646F), Dark(0.35));
        Trace("M36 57H264", Look.Rgb(0x8E2A5C));
        Trace("M36 63H264", Look.Rgb(0x34387E));
        Glass(70, 74, 160, 146, Look.Rgb(0x8C9A2E));
        Fill(Disc(44, 118, 5), Look.Rgb(0xC5313A), Look.Rgb(0x7A1B22));
        Cross(74, 318, 32, 29, Look.Rgb(0x26272C), Look.Rgb(0xA6A49E));
        Well(Turned(Bar(156, 280, 126, 58, 29), -25, 219, 309), Mix(shell, White, 0.1));
        foreach (var (b, x, y) in new[] { (Button.B, 189.0, 323.0), (Button.A, 249, 295) }) Put(b, Disc(x, y, 24), Look.Rgb(0x9A1F55), ink, 20, new(x + 13, y + 41));
        foreach (var (b, x) in new[] { (Button.Select, 98.0), (Button.Start, 164.0) })
        {
            Well(Turned(Bar(x - 27, 401, 54, 20, 10), -25, x, 411), shell);
            Word(b, Turned(Bar(x - 23, 404, 46, 14, 7), -25, x, 411), pill, ink, x + 6, 438, 13);
        }
        for (var i = 0; i < 6; i++) Fill(Turned(Bar(206 + i * 13, 408, 5, 48, 2.5), 25, 208 + i * 13, 432), Mix(shell, Black, 0.6), Mix(shell, Black, 0.35));
    }

    private void GameBoyColor()
    {
        var (shell, small) = (Look.Rgb(0x14A39C), Look.Rgb(0x26272D));
        Shell(Geometry.Parse("M20 6C100 1 200 1 280 6Q294 7 295 22L298 452C298 474 290 484 270 488C200 506 100 506 30 488C10 484 2 474 2 452L5 22Q6 7 20 6Z"), shell);
        Fill(Bar(118, 8, 64, 10, 4), Look.Rgb(0x2B2226), Look.Rgb(0x4A3A40));
        Fill(Geometry.Parse("M34 28H266Q278 28 278 40V214C278 232 268 240 252 244C190 258 110 258 48 244C32 240 22 232 22 214V40Q22 28 34 28Z"), Look.Rgb(0x25262B), Look.Rgb(0x17181B), Dark(0.4));
        Glass(66, 48, 168, 152, Look.Rgb(0x7C8A82));
        Fill(Disc(42, 92, 5), Look.Rgb(0xC5313A), Look.Rgb(0x7A1B22));
        Well(Disc(76, 322, 54), Mix(shell, Black, 0.08));
        Cross(76, 322, 31, 28, small);
        foreach (var (b, x, y) in new[] { (Button.B, 188.0, 336.0), (Button.A, 248, 312) })
        {
            Well(Disc(x, y, 28), shell);
            Put(b, Disc(x, y, 24), small, White, 21);
        }
        foreach (var (b, x) in new[] { (Button.Select, 104.0), (Button.Start, 172.0) })
        {
            Well(Bar(x - 27, 400, 54, 20, 10), shell);
            Word(b, Bar(x - 23, 403, 46, 14, 7), small, White, x, 434, 13);
        }
        for (var y = -2; y <= 2; y++) for (var x = -2; x <= 2; x++) if (Math.Abs(x) + Math.Abs(y) < 4) Fill(Disc(246 + x * 13, 436 + y * 13, 3.6), Mix(shell, Black, 0.75));
    }

    private void Advance()
    {
        var (shell, pale) = (Look.Rgb(0x5648B4), Look.Rgb(0xC9CAD2));
        // Light grey at both upper corners, around the edge.
        foreach (var (b, right) in new[] { (Button.L, false), (Button.R, true) })
        {
            var g = Geometry.Parse("M192 22C150 10 96 12 66 36C34 62 20 104 12 150L120 200L220 80Z");
            Put(b, right ? Mirrored(g) : g, Look.Rgb(0xBFC0CA), Night, 22, new(right ? 656 : 104, 38), true);
        }
        Shell(Sides(Geometry.Parse("M382 14C310 14 248 16 210 20C178 24 172 46 142 54C104 62 66 72 48 108C26 156 10 210 10 262C10 316 30 346 72 362C160 396 270 436 382 438Z")), shell);
        Fill(Sides(Geometry.Parse("M382 52H226C200 52 192 64 190 88L178 300C176 332 188 344 214 350C268 362 320 368 382 368Z")), Look.Rgb(0x24252A), Look.Rgb(0x131417), Dark(0.5), 3);
        Glass(222, 84, 316, 212, Look.Rgb(0x6E7672));
        Cross(110, 170, 38, 34, pale, Look.Rgb(0x2C2560));
        foreach (var (b, x, y) in new[] { (Button.B, 612.0, 196.0), (Button.A, 686.0, 168.0) })
        {
            Well(Disc(x, y, 32), Look.Rgb(0x3A3080));
            Put(b, Disc(x, y, 28), pale, Night, 26);
        }
        foreach (var (b, y) in new[] { (Button.Start, 264.0), (Button.Select, 304.0) })
        {
            Well(Bar(28, y - 15, 136, 30, 15), shell);
            Word(b, Disc(148, y, 11), pale, White, 82, y, 16);
        }
        for (var i = 0; i < 6; i++) Fill(Turned(Bar(596, 262 + i * 13, 92, 6, 3), -6, 642, 265 + i * 13), Look.Rgb(0x221C50));
        Fill(Disc(622, 106, 6), Look.Rgb(0x6BDC5B), Look.Rgb(0x2B7A28));
    }

    private void GameGear()
    {
        var shell = Look.Rgb(0x2B2D33);
        Shell(Sides(Geometry.Parse("M382 10H92C52 10 34 26 28 68C16 150 8 230 12 320C14 382 38 404 92 406H382Z")), shell);
        Trace("M29 48C140 38 260 36 380 36C500 36 620 38 731 48", Dark(0.45));
        Fill(Geometry.Parse("M150 50H562C592 50 602 66 594 92L550 250C538 292 520 304 482 304H230C192 304 174 292 162 250L118 92C110 66 120 50 150 50Z"), Look.Rgb(0x1A1B1E), Look.Rgb(0x0C0D0F), Mix(shell, White, 0.18), 3);
        Fill(Bar(226, 62, 260, 226, 6), Look.Rgb(0x74767C), Look.Rgb(0x3A3C41), Dark(0.6));
        Glass(246, 84, 220, 176, Look.Rgb(0x565B5A));
        // Three colours, and the light that says it is on.
        foreach (var (x, c) in new[] { (158.0, Red), (174.0, Green), (190.0, Blue) }) Fill(Turned(Bar(x - 5, 76, 10, 20, 5), 25, x, 86), c);
        Fill(Disc(174, 132, 5), Look.Rgb(0xE24A3F), Look.Rgb(0x7A1B22));
        Well(Disc(76, 176, 54), Look.Rgb(0x1A1B1F));
        Fill(Disc(76, 176, 48), Look.Rgb(0x3A3C43), Look.Rgb(0x1B1C20));
        Cross(76, 176, 30, 28, Look.Rgb(0x41434B));
        for (var y = 0; y < 5; y++) for (var x = 0; x < 6; x++) Fill(Disc(104 + x * 13, 324 + y * 13, 3.6), Look.Rgb(0x0C0D0F));
        Trace("M622 176L662 140", Look.Rgb(0x8B8D99), 2);
        Put(Button.B, Disc(630, 216, 29), Look.Rgb(0x34363D));
        Put(Button.A, Disc(696, 164, 29), Look.Rgb(0x34363D));
        Word(Button.Start, Cut(8, (616, 74), (650, 94), (622, 118)), Look.Rgb(0x3E77D8), White, 690, 96);
    }

    /// <summary>The outline with two handles and a stick beside the middle at each side.</summary>
    private static Geometry TwoHandles() => Sides(Disc(170, 150, 106), Bar(236, 72, 146, 214, 0), Disc(266, 262, 78),
        Geometry.Parse("M65 140C58 214 38 300 30 372C22 434 52 466 96 466C138 466 158 438 172 400C188 358 204 330 224 306L262 190Z"));

    private void Shock(Color shell, Color dark, Color stick, Color ink, bool home = false)
    {
        foreach (var (l, x) in new[] { (true, 176.0), (false, 584.0) })
        {
            Put(l ? Button.L2 : Button.R2, Cut(16, (x - 50, -34), (x + 50, -34), (x + 60, 30), (x - 60, 30)), Mix(shell, Black, 0.35), size: 20, at: new(x, -16), behind: true);
            Put(l ? Button.L : Button.R, Cut(18, (x - 60, 4), (x + 60, 4), (x + 72, 80), (x - 72, 80)), Mix(shell, Black, 0.12), size: 20, at: new(x, 24), behind: true);
        }
        Shell(TwoHandles(), shell);
        var seam = Mix(shell, Black, 0.5);
        foreach (var x in new[] { 170.0, 590.0 })
        {
            Fill(Disc(x, 150, 94), Mix(shell, White, 0.1), Mix(shell, Black, 0.08), seam);
            Well(Cut(12, (x - 24, 84), (x + 24, 84), (x + 24, 126), (x + 66, 126), (x + 66, 174), (x + 24, 174), (x + 24, 216), (x - 24, 216), (x - 24, 174), (x - 66, 174), (x - 66, 126), (x - 24, 126)), x < 380 ? shell : Mix(shell, White, 0.1));
        }
        // Each arm is a button of its own, with its point to the middle.
        foreach (var (b, a) in new[] { (Button.Up, 0.0), (Button.Right, 90), (Button.Down, 180), (Button.Left, 270) })
            Put(b, Turned(Cut(6, (152, 90), (188, 90), (188, 118), (170, 138), (152, 118)), a, 170, 150), dark, label: "");
        foreach (var (b, x, y, c) in new[] { (Button.X, 590.0, 92.0, 0x3FC98Eu), (Button.A, 648, 150, 0xF2605Au), (Button.B, 590, 208, 0x7FA6F2u), (Button.Y, 532, 150, 0xEB92CCu) }) Put(b, Disc(x, y, 28), dark, Look.Rgb(c), 30);
        Word(Button.Select, Bar(300, 142, 36, 20, 3), dark, ink, 318, 122, 15);
        Word(Button.Start, Cut(3, (426, 140), (464, 152), (426, 164)), dark, ink, 444, 122, 15);
        if (home)
        {
            Well(Disc(380, 186, 24), shell);
            Fill(Disc(380, 186, 19), Look.Rgb(0x5D606B), Look.Rgb(0x24252A));
        }
        else
        {
            Text("ANALOG", 380, 196, 13, ink);
            Fill(Bar(363, 208, 34, 20, 3), Mix(dark, White, 0.12), dark, Dark(0.5));
            Fill(Bar(370, 236, 20, 6, 2), Look.Rgb(0xE2372F), Look.Rgb(0x8E1B1B));
        }
        foreach (var other in new[] { false, true }) Stick(other, other ? 494 : 266, 262, 46, stick, Mix(shell, Black, 0.35), other ? "R3" : "L3");
    }

    /// <summary>A computer had none of its own. This is one of today, with the keys that its buttons press.</summary>
    private void Computer()
    {
        var (shell, dark, button) = (_console.Colour, Look.Rgb(0x6E6858), Look.Rgb(0x3A3831));
        foreach (var (l, x) in new[] { (true, 176.0), (false, 584.0) })
        {
            Put(l ? Button.L2 : Button.R2, Cut(16, (x - 50, -34), (x + 50, -34), (x + 60, 30), (x - 60, 30)), dark, size: 20, at: new(x, -16), behind: true);
            Put(l ? Button.L : Button.R, Cut(18, (x - 60, 4), (x + 60, 4), (x + 72, 80), (x - 72, 80)), Mix(dark, White, 0.15), size: 20, at: new(x, 24), behind: true);
        }
        Shell(TwoHandles(), shell);
        Well(Disc(170, 150, 84), Mix(shell, Black, 0.12));
        Cross(170, 150, 40, 38, button);
        Well(Bar(294, 138, 48, 26, 13), shell);
        Well(Bar(418, 138, 48, 26, 13), shell);
        Word(Button.Select, Bar(298, 142, 40, 18, 9), button, button, 318, 118, 16);
        Word(Button.Start, Bar(422, 142, 40, 18, 9), button, button, 442, 118, 16);
        foreach (var (b, x, y) in new[] { (Button.X, 590.0, 90.0), (Button.A, 650, 150), (Button.B, 590, 210), (Button.Y, 530, 150) }) Put(b, Disc(x, y, 32), button, White, 17);
        foreach (var other in new[] { false, true })
            Stick(other, other ? 494 : 266, 262, 46, button, dark, _console.Id == Mac.Id ? other ? "Slow" : "Mouse" : other ? "F2" : "Keys");
    }

    private void N64()
    {
        var (shell, dark) = (Look.Rgb(0xA3A5AB), Look.Rgb(0x55575F));
        foreach (var (b, x, a) in new[] { (Button.L, 166.0, -14.0), (Button.R, 594.0, 14.0) }) Put(b, Turned(Bar(x - 66, 58, 132, 80, 22), a, x, 98), Mix(shell, Black, 0.25), size: 24, at: new(x - a * 0.5, 80), behind: true);
        // On the back of the middle handle.
        Put(Button.L2, Bar(222, 352, 110, 80, 18), dark, size: 28, at: new(250, 392), behind: true);
        Shell(Sides(Geometry.Parse("M382 12C338 12 300 16 270 24C258 28 256 36 252 52C248 76 244 88 228 92C174 98 122 108 90 140C62 170 58 216 54 262C46 316 34 366 36 420C38 462 58 488 88 486C122 484 136 452 150 414C162 380 168 344 182 318C194 296 214 290 240 294C260 298 268 312 270 340C276 404 292 470 312 530C326 574 346 596 382 596Z")), shell);
        Trace("M252 52C262 82 300 96 380 96C460 96 498 82 508 52", Dark(0.16), 3);
        Well(Disc(170, 194, 66), Mix(shell, White, 0.06));
        Cross(170, 194, 38, 38, dark);
        Put(Button.Start, Disc(380, 162, 23), Red, Look.Rgb(0x4A4C55), 15, new(380, 199), label: "START");
        // The stick stands in a hollow with eight corners.
        Well(Disc(380, 288, 74), Look.Rgb(0x6A6C74));
        Fill(Eight(380, 288, 52), Look.Rgb(0x3C3E45), Look.Rgb(0x5A5C64), Dark(0.4));
        Sticks.Add(new(false, new(380, 288), 31, Look.Rgb(0xC9CAD0), "", null, true));
        foreach (var (b, x, y, c) in new[] { (Button.Y, 478.0, 196.0, Green), (Button.B, 524.0, 246.0, Blue) }) Put(b, Disc(x, y, 29), c, White, 28);
        Trace("M602 134A46 46 0 1 1 601 134Z", Dark(0.3));
        foreach (var (b, x, y) in new[] { (Button.X, 602.0, 138.0), (Button.L3, 560, 180), (Button.R3, 644, 180), (Button.A, 602, 222) })
            Put(b, Disc(x, y, 23), Yellow, Look.Rgb(0x5E4708), 20, label: _console.Buttons[b][1..]);
        Text("C", 602, 180, 24, Look.Rgb(0x5A5C65));
    }

    private void Xbox()
    {
        var (shell, part, well) = (Look.Rgb(0x2C2D31), Look.Rgb(0x33353B), Look.Rgb(0x141518));
        foreach (var (b, x, a) in new[] { (Button.L2, 206.0, -20.0), (Button.R2, 554.0, 20.0) }) Put(b, Turned(Cut(26, (x - 60, -18), (x + 60, -18), (x + 70, 70), (x - 70, 70)), a, x, 26), Look.Rgb(0x4A4C54), size: 24, at: new(x - a * 0.3, 6), behind: true);
        Shell(Sides(Geometry.Parse("M382 20C342 18 314 8 284 4C254 14 206 40 168 66C132 92 110 128 96 172C74 250 56 340 48 430C44 484 62 524 100 526C140 528 158 496 178 452C192 420 206 392 222 374C262 358 320 354 382 354Z")), shell);
        Trace("M96 176C120 260 172 320 224 372", Dark(0.5), 3, both: true);
        Trace("M97 172C122 254 174 314 226 366", Lit(0.12), 2, both: true);
        Trace("M284 6C296 62 306 80 318 92", Dark(0.5), 3, both: true);
        // The dark jewel with a green star in it.
        Well(Disc(380, 140, 62), well);
        Fill(Disc(380, 140, 54), Look.Rgb(0x2A2D2B), Look.Rgb(0x0C0E0D));
        foreach (var turn in new[] { 35.0, -35.0 }) Fill(Turned(Cut(1, (342, 140), (374, 134), (386, 134), (418, 140), (386, 146), (374, 146)), turn, 380, 140), Look.Rgb(0xA6E84E), Look.Rgb(0x5FA024));
        Fill(new EllipseGeometry(new Point(380, 112), 34, 17), Lit(0.22), Lit(0));
        Stick(false, 170, 142, 40, part, well, "L3");
        Stick(true, 490, 252, 40, part, well, "R3");
        Well(Disc(270, 252, 66), well);
        Fill(Disc(270, 252, 57), Look.Rgb(0x26272C), Look.Rgb(0x17181B));
        Cross(270, 252, 34, 34, Look.Rgb(0x36383F), arrows: false);
        foreach (var (b, x, y, tx, ty) in new[] { (Button.Select, 128.0, 234.0, 128.0, 262.0), (Button.Start, 166.0, 274.0, 166, 302) })
        {
            Well(Disc(x, y, 18), well);
            Word(b, Disc(x, y, 14), Look.Rgb(0x4A4C55), Look.Rgb(0xB9BBC6), tx, ty, 13);
        }
        foreach (var (b, x, y, c) in new[] { (Button.X, 574.0, 92.0, Look.Rgb(0xF0B21E)), (Button.A, 624, 142, Look.Rgb(0xE2461F)), (Button.B, 574, 192, Look.Rgb(0x7DBB2E)), (Button.Y, 524, 142, Look.Rgb(0x4B7BDC)) })
        {
            Well(Disc(x, y, 30), well);
            Put(b, Disc(x, y, 26), c, b == Button.X ? Black : White, 26);
        }
        foreach (var (b, x, y, c) in new[] { (Button.R, 632.0, 226.0, Look.Rgb(0x24252A)), (Button.L, 582, 264, Look.Rgb(0xE6E7EC)) })
        {
            Well(Disc(x, y, 20), well);
            Put(b, Disc(x, y, 16), c, Look.Rgb(0xB9BBC6), 13, new(x, y + 30));
        }
    }

    private void Xbox360()
    {
        var (shell, part, well) = (Look.Rgb(0xD9DBDD), Look.Rgb(0x8E929B), Look.Rgb(0xA9ACB3));
        var ink = Look.Rgb(0x4A4C55);
        foreach (var (l, x, a) in new[] { (true, 200.0, -10.0), (false, 560.0, 10.0) })
        {
            Put(l ? Button.L2 : Button.R2, Turned(Cut(22, (x - 34, -44), (x + 34, -44), (x + 46, 50), (x - 46, 50)), a, x, 10), part, size: 22, at: new(x - a * 0.4, -21), behind: true);
            Put(l ? Button.L : Button.R, Turned(Cut(18, (x - 76, 4), (x + 76, 4), (x + 84, 80), (x - 84, 80)), a, x, 40), Mix(shell, Black, 0.12), ink, 20, new(x + a * 0.4, 19), behind: true);
        }
        Shell(Sides(Geometry.Parse("M382 50C340 50 318 44 286 40C236 34 176 38 142 62C104 92 84 160 68 240C50 330 38 410 44 462C50 510 92 528 130 502C168 476 194 420 232 388C262 364 320 362 382 362Z")), shell);
        // The silver one in the middle, and its ring with the light of the first player.
        Well(Disc(380, 124, 46), shell);
        Fill(Disc(380, 124, 42), Look.Rgb(0xB9BCC3), Look.Rgb(0x8E929B));
        Trace("M343 124A37 37 0 0 1 380 87", Look.Rgb(0x6FD62A), 6);
        Fill(Disc(380, 124, 30), White, Look.Rgb(0x9A9EA7), Dark(0.35));
        Trace("M363 108C372 112 390 130 396 142M397 108C388 112 370 130 364 142", Look.Rgb(0x5FA024), 6);
        Stick(false, 176, 140, 42, part, well, "L3");
        Stick(true, 480, 268, 42, part, well, "R3");
        Well(Disc(280, 268, 66), Mix(shell, Black, 0.08));
        Cross(280, 268, 36, 36, part, arrows: false);
        foreach (var (b, x) in new[] { (Button.Select, 296.0), (Button.Start, 464.0) })
        {
            Well(Bar(x - 24, 121, 48, 26, 13), shell);
            Word(b, Bar(x - 20, 125, 40, 18, 9), part, ink, x, 106, 15);
        }
        foreach (var (b, x, y, c) in new[] { (Button.X, 584.0, 84.0, Look.Rgb(0xF0B21E)), (Button.A, 638, 138, Look.Rgb(0xE2361F)), (Button.B, 584, 192, Look.Rgb(0x6DB32E)), (Button.Y, 530, 138, Look.Rgb(0x2F6FDC)) })
        {
            Well(Disc(x, y, 31), shell);
            Put(b, Disc(x, y, 27), c, b == Button.X ? Black : White, 27);
        }
    }

    /// <summary>The one with a screen in it, which is drawn dark.</summary>
    private void Slate()
    {
        var (shell, part, ink, well) = (Look.Rgb(0x26272C), Look.Rgb(0x36383F), Look.Rgb(0xC9CBD4), Look.Rgb(0x121316));
        foreach (var (l, x) in new[] { (true, 112.0), (false, 648.0) })
        {
            Put(l ? Button.L2 : Button.R2, Cut(16, (x - 50, -26), (x + 50, -26), (x + 60, 40), (x - 60, 40)), Mix(part, White, 0.10), size: 20, at: new(x, -8), behind: true);
            Put(l ? Button.L : Button.R, Cut(20, (x - 66, 12), (x + 66, 12), (x + 80, 90), (x - 80, 90)), part, size: 20, at: new(x, 27), behind: true);
        }
        Shell(Bar(14, 36, 732, 364, 104), shell);
        Well(Bar(172, 94, 416, 244, 8), well);
        Fill(Bar(184, 106, 392, 220, 4), Look.Rgb(0x23303A), Look.Rgb(0x0E1418), Dark(0.6));
        Fill(Bar(300, 54, 160, 24, 6), Look.Rgb(0x101114), Look.Rgb(0x08090A));
        Stick(false, 92, 126, 34, part, well, "L3");
        Stick(true, 668, 126, 34, part, well, "R3");
        Cross(92, 226, 32, 28, part, arrows: false);
        Fill(Bar(74, 292, 36, 28, 4), part, Mix(part, Black, 0.3), Dark(0.5));
        foreach (var (b, x, y) in new[] { (Button.X, 668.0, 190.0), (Button.A, 704, 226), (Button.B, 668, 262), (Button.Y, 632, 226) }) Put(b, Disc(x, y, 20), part, ink, 20);
        Word(Button.Start, Disc(650, 306, 13), part, ink, 650, 332, 18);
        Word(Button.Select, Disc(686, 306, 13), part, ink, 686, 332, 18);
        Well(Disc(380, 368, 18), well);
        Fill(Disc(380, 368, 14), part, Mix(part, Black, 0.3));
    }

    private void Panel()
    {
        var (shell, ground, chrome) = (Look.Rgb(0x26272C), Look.Rgb(0x34306A), Look.Rgb(0xB9BBC6));
        foreach (var (b, x) in new[] { (Button.L2, 150.0), (Button.R2, 610.0) }) Put(b, Cut(16, (x - 74, -30), (x + 74, -30), (x + 84, 60), (x - 84, 60)), Look.Rgb(0x4A4B53), White, 22, new(x, -8), true);
        Shell(Bar(16, 14, 728, 416, 30), shell);
        Fill(Bar(40, 38, 680, 368, 16), ground, Mix(ground, Black, 0.35), Dark(0.6), 3);
        Trace("M44 372L250 404M44 344L430 404M44 316L610 404", Color.FromArgb(120, 0xFF, 0x30, 0x60), 7);
        foreach (var (x, y) in new[] { (58.0, 56.0), (702, 56), (58, 388), (702, 388) }) Fill(Disc(x, y, 6), White, Mix(chrome, Black, 0.5), Dark(0.5));
        Well(Disc(186, 226, 96), Look.Rgb(0x1B1C21));
        Cross(186, 226, 50, 44, Look.Rgb(0x3A3C45));
        Stick(false, 186, 226, 30, Red, Look.Rgb(0x15161A));
        foreach (var (b, x, y, c) in new[] { (Button.Y, 398.0, 198.0, Red), (Button.X, 502, 172, Yellow), (Button.L, 606, 172, Blue), (Button.B, 398, 306, Red), (Button.A, 502, 280, Yellow), (Button.R, 606, 280, Blue) })
        {
            Well(Disc(x, y, 43), Mix(c, Black, 0.35));
            Put(b, Disc(x, y, 34), c, c == Yellow ? Black : White, 30);
        }
        foreach (var (b, x) in new[] { (Button.Select, 334.0), (Button.Start, 428.0) })
        {
            Well(Disc(x, 84, 20), Look.Rgb(0x1B1C21));
            Word(b, Disc(x, 84, 15), White, White, x, 118, 15);
        }
    }

    private void Dream()
    {
        var (shell, part, well) = (Look.Rgb(0xE6E5E1), Look.Rgb(0xC9C8C5), Look.Rgb(0xB4B3B0));
        foreach (var (b, x, a) in new[] { (Button.L2, 164.0, -10.0), (Button.R2, 596.0, 10.0) }) Put(b, Turned(Cut(18, (x - 46, 62), (x + 46, 62), (x + 52, 150), (x - 52, 150)), a, x, 106), part, Night, 22, new(x, 82), true);
        Shell(Sides(Disc(162, 198, 62), Geometry.Parse("M382 4C300 4 238 42 206 100L152 106C136 108 130 116 126 130C104 200 90 268 92 324C94 424 128 540 166 602C178 620 204 616 210 598C214 562 222 528 242 512C284 500 330 498 382 498Z")), shell);
        // The seam of the round middle, which ends at the button to start.
        Trace("M163 268C176 360 260 442 356 446", Dark(0.3), 3, both: true);
        Trace("M206 100C190 118 180 134 176 146", Dark(0.22), 3, both: true);
        Fill(Geometry.Parse("M280 34C340 12 420 12 480 34V222C480 282 436 322 380 322S280 282 280 222Z"), Mix(part, White, 0.25), part, Dark(0.45), 3);
        Fill(Bar(300, 98, 160, 142, 20), Mix(part, White, 0.4), Mix(part, Black, 0.12));
        Glass(316, 112, 128, 112, Look.Rgb(0x6E9A86));
        Stick(false, 162, 198, 38, part, Mix(shell, Black, 0.14), rings: true);
        Cross(207, 329, 32, 32, Mix(shell, Black, 0.04), well, arrows: false);
        foreach (var (b, x, y, c) in new[] { (Button.X, 576.0, 205.0, Look.Rgb(0x3FAE62)), (Button.A, 632, 255, Look.Rgb(0x3178C8)), (Button.B, 576, 305, Look.Rgb(0xDB4248)), (Button.Y, 520, 255, Look.Rgb(0xF2C21C)) })
        {
            Well(Disc(x, y, 29), part);
            Put(b, Disc(x, y, 25), c, b == Button.Y ? Black : White, 27);
        }
        Well(Cut(12, (380, 402), (418, 468), (342, 468)), well);
        Word(Button.Start, Cut(9, (380, 412), (408, 462), (352, 462)), part, Night, 380, 482, 14);
    }

    private void Cube()
    {
        var (shell, part, well) = (Look.Rgb(0x6456BE), Look.Rgb(0xC2C4CE), Look.Rgb(0x4A3F94));
        Put(Button.L2, Cut(24, (108, -44), (222, -44), (238, 60), (92, 60)), part, Night, 24, new(166, -14), true);
        Put(Button.R2, Cut(24, (538, -44), (652, -44), (668, 60), (522, 60)), part, Night, 24, new(594, -28), true);
        Put(Button.R, Cut(14, (516, -8), (660, -8), (672, 60), (506, 60)), Look.Rgb(0x2F6FD0), White, 18, new(592, 5), true);
        Shell(Sides(Disc(170, 122, 106), Disc(270, 264, 74), Geometry.Parse("M382 10C300 10 238 18 176 30L236 206H296C318 194 346 188 382 188Z"),
            Geometry.Parse("M66 130C56 200 42 290 46 370C50 440 72 536 112 536C150 536 156 470 170 424C182 384 202 350 226 320L262 200Z")), shell);
        Trace("M64 150C76 206 140 238 200 226C196 262 202 300 226 320", Dark(0.22), 3, both: true);
        Well(Disc(170, 122, 80), Mix(shell, White, 0.12));
        Stick(false, 170, 122, 42, part, well, eight: true, rings: true);
        Well(Disc(270, 264, 56), Mix(shell, White, 0.05));
        Cross(270, 264, 32, 28, part, well);
        Stick(true, 490, 264, 35, Yellow, Mix(Yellow, Black, 0.35), "C", eight: true);
        Put(Button.Start, Disc(380, 130, 17), part, White, 15, new(380, 164), label: "START");
        Well(Disc(590, 122, 44), shell);
        Put(Button.B, Disc(590, 122, 40), Look.Rgb(0x1FA58A), null, 36);
        Put(Button.Y, Disc(514, 158, 25), Red, null, 24);
        Put(Button.A, Bow(590, 122, 69, -28, 32, 34), part, Night, 24, new(659, 122));
        Put(Button.X, Bow(590, 122, 69, -130, -70, 34), part, Night, 24, new(577, 54));
    }

    /// <summary>The remote with the Nunchuk at its left, and beside them what is done by moving them.</summary>
    private void Wii()
    {
        var (shell, part, ink, blue) = (Look.Rgb(0xDFE3E8), Look.Rgb(0xF1F3F6), Look.Rgb(0x4B5058), Look.Rgb(0x38B0DC));
        Put(Button.L, Bar(136, -22, 88, 46, 16), Look.Rgb(0xB9BEC6), ink, 24, new(180, -8), true);
        Put(Button.L2, Bar(236, 4, 60, 78, 16), Look.Rgb(0xB9BEC6), ink, 26, new(280, 40), true);
        Shell(Geometry.Parse("M180 10C246 10 280 58 276 122C272 200 248 280 232 340C224 372 204 390 180 390C156 390 136 372 128 340C112 280 88 200 84 122C80 58 114 10 180 10Z"), shell);
        Stick(false, 180, 116, 44, part, Look.Rgb(0xA9AEB6), eight: true, rings: true);
        Trace("M180 390C180 440 220 470 300 470C380 470 380 500 398 505", Look.Rgb(0xA9AEB6), 9);
        Put(Button.R2, Bar(520, 96, 74, 86, 18), Look.Rgb(0xB9BEC6), ink, 30, new(565, 139), true);
        Shell(new RectangleGeometry(Remote, 22, 22), shell);
        Cross(465, 46, 27, 25, part, Look.Rgb(0xA9AEB6));
        Well(Disc(465, 146, 34), shell);
        Put(Button.B, Disc(465, 146, 30), part, ink, 30);
        foreach (var (b, x) in new[] { (Button.Select, 425.0), (Button.R3, 465.0), (Button.Start, 505.0) }) Put(b, Disc(x, 226, 16), b == Button.R3 ? blue : part, ink, b == Button.R3 ? 15 : 24, b == Button.R3 ? new Point(x, 256) : null);
        for (var i = 0; i < 12; i++) Fill(Disc(451 + i % 3 * 14, 284 + i / 3 * 14, 3), Look.Rgb(0x8E939B));
        Put(Button.L3, Disc(465, 372, 22), part, ink, 24);
        Put(Button.A, Disc(465, 432, 22), part, ink, 24);
        for (var i = 0; i < 4; i++) Fill(Bar(435 + i * 18, 486, 7, 7, 1), i == 0 ? blue : Look.Rgb(0x8E939B));
        // The hand that points, and what one does with the whole of it.
        Stick(true, 662, 60, 40, Look.Rgb(0x2B6F8C), Look.Rgb(0x1D3A48), "", rings: false);
        Text("Pointer", 662, 140, 20, White);
        Put(Button.R, Bar(580, 212, 150, 48, 24), blue, Night, 21);
        Put(Button.Y, Bar(580, 282, 150, 48, 24), blue, Night, 21);
        Put(Button.X, Bar(72, 494, 216, 48, 24), blue, Night, 21);
    }

    /// <summary>A button bent around another one.</summary>
    private static Geometry Bow(double x, double y, double r, double from, double to, double thick)
    {
        Point On(double a) => new(x + r * Math.Cos(a * Math.PI / 180), y + r * Math.Sin(a * Math.PI / 180));
        var line = new PathGeometry([new PathFigure(On(from), [new ArcSegment(On(to), new Size(r, r), 0, false, SweepDirection.Clockwise, true)], false)]);
        return line.GetWidenedPathGeometry(new Pen(Brushes.Black, thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }).GetOutlinedPathGeometry();
    }

    private void Text(string words, double x, double y, double size, Color ink) => Body.Add(dc => Write(dc, words, new(x, y), size, ink));

    public static void Write(DrawingContext dc, string words, Point at, double size, Color ink)
    {
        if (words.Length == 0) return;
        if (Sign(words, at, size / 2) is { } sign) { dc.DrawGeometry(null, Line(Pieces.Solid(ink), size / 9), sign); return; }
        var text = new FormattedText(words, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size, Pieces.Solid(ink), 1);
        dc.DrawText(text, new Point(at.X - text.Width / 2, at.Y - text.Height / 2));
    }

    /// <summary>The four signs of the PlayStation as lines, for no font has them in one size.</summary>
    private static Geometry? Sign(string word, Point at, double r)
    {
        var g = word switch
        {
            "○" => Disc(at.X, at.Y, r), "□" => Bar(at.X - r * 0.9, at.Y - r * 0.9, r * 1.8, r * 1.8, 0),
            "✕" => Geometry.Parse(FormattableString.Invariant($"M{at.X - r * 0.88} {at.Y - r * 0.88}L{at.X + r * 0.88} {at.Y + r * 0.88}M{at.X + r * 0.88} {at.Y - r * 0.88}L{at.X - r * 0.88} {at.Y + r * 0.88}")),
            "△" => Geometry.Parse(FormattableString.Invariant($"M{at.X} {at.Y - r * 1.12}L{at.X + r * 1.05} {at.Y + r * 0.7}H{at.X - r * 1.05}Z")), _ => null,
        };
        g?.Freeze();
        return g;
    }

    // ---- How they are painted ----

    private static readonly Pen Ring = Line(Brushes.White, 4.5), Glow = Line(Pieces.Solid(Color.FromArgb(0x70, 0xF7, 0xBC, 0x35)), 16), Edge = Line(Pieces.Solid(Dark(0.6)), 2);
    private static readonly Dictionary<Color, Brush> Faces = [];

    private static Brush Face(Color c)
    {
        if (Faces.TryGetValue(c, out var b)) return b;
        b = new LinearGradientBrush([new(Mix(c, White, 0.3), 0), new(c, 0.45), new(Mix(c, Black, 0.32), 1)], 90);
        b.Freeze();
        return Faces[c] = b;
    }
    private static readonly Brush Shine = Pieces.Slope(Lit(0.38), Lit(0), 90);

    /// <param name="held">A bit for each button.</param>
    public static void Paint(DrawingContext dc, PadPart p, int held, Button? asked)
    {
        var (on, ringed) = ((held & (1 << (int)p.Button)) != 0, p.Button == asked);
        if (p.Arm && !on && !ringed) return;
        if (on) dc.DrawGeometry(null, Glow, p.Shape);
        dc.DrawGeometry(on ? Ui.Accent : p.Arm ? null : Face(p.Colour), on || ringed ? Ring : Edge, p.Shape);
        var box = p.Shape.Bounds;
        if (!p.Arm && p.Shape is EllipseGeometry) dc.DrawEllipse(Shine, null, new(box.X + box.Width / 2, box.Y + box.Height * 0.29), box.Width * 0.33, box.Height * 0.2);
        Write(dc, p.Label, p.At, p.Size, on && box.Contains(p.At) ? Black : p.Ink);
    }

    /// <param name="x">Where it is moved to, from -1 to 1.</param>
    public static void Paint(DrawingContext dc, PadStick s, float x, float y, int held, Button? asked)
    {
        var (on, ringed) = (s.Button is { } b && (held & (1 << (int)b)) != 0, s.Button is { } own && own == asked);
        var at = new Point(s.Middle.X + x * s.Size * 0.4, s.Middle.Y + y * s.Size * 0.4);
        dc.DrawEllipse(Pieces.Solid(Dark(0.4)), null, new(at.X, at.Y + s.Size * 0.14), s.Size * 1.05, s.Size * 1.05);
        if (on) dc.DrawEllipse(null, Glow, at, s.Size, s.Size);
        dc.DrawEllipse(on ? Ui.Accent : Face(s.Colour), on || ringed ? Ring : Edge, at, s.Size, s.Size);
        var hollow = Pieces.Slope(Dark(0.34), Lit(0.16), 90);
        if (s.Rings) foreach (var r in new[] { 0.78, 0.56, 0.34 }) dc.DrawEllipse(null, Line(hollow, 3), at, s.Size * r, s.Size * r);
        else dc.DrawEllipse(hollow, null, at, s.Size * 0.74, s.Size * 0.74);
        Write(dc, s.Label, at, s.Size * (s.Label.Length > 3 ? 0.42 : 0.5), on || s.Colour.R + s.Colour.G + s.Colour.B > 380 ? Black : White);
    }
}
