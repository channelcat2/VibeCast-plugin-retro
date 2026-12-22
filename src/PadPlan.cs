using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace VibeCast.Retro;

/// <summary>A button of a drawn controller.</summary>
/// <param name="Label">What is printed on it, or beside it at <paramref name="At"/>.</param>
/// <param name="Behind">It lies on the back or the upper edge, so that the body covers a part of it.</param>
internal sealed record PadPart(Button Button, Geometry Shape, Color Colour, string Label, Color Ink, double Size, Point At, bool Behind);

/// <summary>A stick. It lights when it is pressed in, on the consoles that know that.</summary>
internal sealed record PadStick(bool Other, Point Middle, double Size, Color Colour, string Label, Button? Button);

/// <summary>
/// How the own controller of a console looks: its outline, its colours and where its buttons lie. Drawn from the shapes of the real ones,
/// without the names of their makers. A handheld is shown as a whole.
/// </summary>
internal sealed class PadPlan
{
    public Rect Frame { get; private init; } = new(0, -34, 760, 414);
    public List<Action<DrawingContext>> Body { get; } = [];
    public List<PadPart> Parts { get; } = [];
    public List<PadStick> Sticks { get; } = [];

    private readonly GameSystem _console;
    private PadPlan(GameSystem console) => _console = console;

    private static readonly Color White = Look.Rgb(0xF4F5F8), Black = Look.Rgb(0x1B1C21), Red = Look.Rgb(0xD6353A), Blue = Look.Rgb(0x2F62CF), Green = Look.Rgb(0x2E9A55), Yellow = Look.Rgb(0xE9B52B), Night = Look.Rgb(0x33353D), Grey = Look.Rgb(0x7C7E8B);

    /// <param name="console">Null for one that stands for all of them.</param>
    public static PadPlan Of(GameSystem? console)
    {
        var c = console ?? GameSystem.Snes;
        var p = new PadPlan(c) { Frame = c.Id switch { "gb" or "gbc" => new(0, 0, 300, 480), "gg" or "gba" => new(0, 14, 760, 366), "nes" or "sms" => new(0, 10, 760, 340), "genesis" => new(0, 40, 760, 324), "n64" => new(0, 6, 760, 404), "snes" => new(0, 4, 760, 336), _ => new(0, -34, 760, 414) } };
        switch (c.Id)
        {
            case "nes": p.Nes(); break;
            case "sms": p.Master(); break;
            case "genesis": p.Genesis(); break;
            case "gb": p.GameBoy(Look.Rgb(0xC9C8C2), Look.Rgb(0x6D6F7C), Look.Rgb(0x8E1F50), Look.Rgb(0x8B8D93), Look.Rgb(0x2C3180)); break;
            case "gbc": p.GameBoy(Look.Rgb(0x14A39C), Black, Look.Rgb(0x26272D), Look.Rgb(0x26272D), White); break;
            case "gba": p.Advance(); break;
            case "gg": p.GameGear(); break;
            case "psx": p.Shock(Look.Rgb(0xC4C5CA), Look.Rgb(0x9FA0A8), Look.Rgb(0x55565F), Look.Rgb(0x55565F)); break;
            case "ps2": case "ps3": p.Shock(Look.Rgb(0x34363E), Look.Rgb(0x1D1E23), Look.Rgb(0x4A4C57), Look.Rgb(0xB9BBC6)); break;
            case "n64": p.N64(); break;
            case "xbox": p.Xbox(); break;
            case "gc": p.Cube(); break;
            case "dos" or Mac.Id: p.Computer(); break;
            default: p.Snes(); break;
        }
        return p;
    }

    // ---- What they are made of ----

    private static Geometry Bar(double x, double y, double w, double h, double round) => new RectangleGeometry(new Rect(x, y, w, h), round, round);
    private static Geometry Disc(double x, double y, double r) => new EllipseGeometry(new Point(x, y), r, r);
    private static Geometry Turned(Geometry g, double angle, double x, double y) { g.Transform = new RotateTransform(angle, x, y); return g; }
    private static Geometry Both(params Geometry[] all) => all.Aggregate((a, b) => new CombinedGeometry(GeometryCombineMode.Union, a, b));
    private static Color Mix(Color a, Color b, double by) => Color.FromRgb((byte)(a.R + (b.R - a.R) * by), (byte)(a.G + (b.G - a.G) * by), (byte)(a.B + (b.B - a.B) * by));

    private void Fill(Geometry g, Color top, Color? bottom = null, Color? edge = null)
    {
        g.Freeze();
        var brush = Pieces.Slope(top, bottom ?? top, 90);
        var pen = edge is { } e ? new Pen(Pieces.Solid(e), 3) : null;
        pen?.Freeze();
        Body.Add(dc => dc.DrawGeometry(brush, pen, g));
    }
    private void Shell(Geometry g, Color colour) => Fill(g, Mix(colour, White, 0.1), Mix(colour, Black, 0.18), Mix(colour, Black, 0.4));

    private void Put(Button b, Geometry g, Color colour, Color? ink = null, double size = 28, Point? at = null, bool behind = false, string? label = null)
    {
        if (!_console.Buttons.TryGetValue(b, out var own)) return;
        g.Freeze();
        var box = g.Bounds;
        Parts.Add(new(b, g, colour, label ?? own, ink ?? White, size, at ?? new(box.X + box.Width / 2, box.Y + box.Height / 2), behind));
    }

    private void Cross(double x, double y, double thick, double arm, Color colour, bool apart = false)
    {
        var (h, gap) = (thick / 2, apart ? 7.0 : 0);
        if (!apart) Fill(Bar(x - h, y - h, thick, thick, 0), colour);
        Put(Button.Up, Bar(x - h, y - h - arm - gap, thick, arm, 6), colour, label: "");
        Put(Button.Down, Bar(x - h, y + h + gap, thick, arm, 6), colour, label: "");
        Put(Button.Left, Bar(x - h - arm - gap, y - h, arm, thick, 6), colour, label: "");
        Put(Button.Right, Bar(x + h + gap, y - h, arm, thick, 6), colour, label: "");
        if (!apart) { var d = Disc(x, y, thick * 0.26); Fill(d, Mix(colour, Black, 0.35)); }
    }

    /// <summary>A small button with its word under it.</summary>
    private void Word(Button b, Geometry g, Color colour, Color ink, double x, double y, double size = 17) => Put(b, g, colour, ink, size, new(x, y), label: _console.Buttons.GetValueOrDefault(b)?.ToUpperInvariant());

    private void Stick(bool other, double x, double y, double size, Color colour, Color well, string label = "")
    {
        Fill(Disc(x, y, size * 1.5), Mix(well, Black, 0.35), well);
        var b = other ? Button.R3 : Button.L3;
        Sticks.Add(new(other, new(x, y), size, colour, label, _console.Buttons.TryGetValue(b, out var own) && own == label ? b : null));
    }

    private const string Handles = "M160 66C215 42 300 46 326 66H434C460 46 545 42 600 66C672 92 704 180 724 280C736 344 712 374 680 372C640 368 612 318 584 268H176C148 318 120 368 80 372C48 374 24 344 36 280C56 180 88 92 160 66Z";

    // ---- The consoles ----

    private void Nes()
    {
        var (light, ink) = (Look.Rgb(0xCFCDC8), Look.Rgb(0xB3201F));
        Shell(Bar(20, 30, 720, 300, 12), light);
        Fill(Bar(46, 84, 668, 222, 10), Black);
        for (var i = 0; i < 4; i++) Fill(Bar(292, 84 + (i < 2 ? i * 40 : 148 + (i - 2) * 40), 176, 30, 6), Look.Rgb(0xA9A8A6));
        Fill(Bar(292, 172, 176, 52, 8), light);
        Cross(166, 196, 50, 48, Look.Rgb(0x3A3B42));
        Word(Button.Select, Bar(308, 186, 62, 24, 12), Look.Rgb(0x2B2C31), ink, 339, 139, 16);
        Word(Button.Start, Bar(390, 186, 62, 24, 12), Look.Rgb(0x2B2C31), ink, 421, 139, 16);
        foreach (var (b, x) in new[] { (Button.B, 546.0), (Button.A, 648.0) })
        {
            Fill(Bar(x - 44, 150, 88, 88, 10), light);
            Put(b, Disc(x, 194, 36), Red, Look.Rgb(0xE8504B), 28, new(x + 28, 268));
        }
    }

    private void Master()
    {
        Shell(Bar(20, 56, 720, 270, 18), Look.Rgb(0x26272C));
        Fill(Bar(46, 82, 668, 6, 3), Red);
        Fill(Bar(70, 112, 180, 180, 22), Look.Rgb(0x15161A));
        Cross(160, 202, 52, 50, Look.Rgb(0x4A4C57));
        foreach (var (b, x) in new[] { (Button.B, 520.0), (Button.A, 640.0) })
        {
            Fill(Disc(x, 202, 54), Look.Rgb(0x15161A));
            Put(b, Disc(x, 202, 43), Look.Rgb(0x50525E), size: 34);
        }
        // This one is on the console itself.
        Fill(Bar(284, 168, 156, 118, 14), Look.Rgb(0x15161A));
        Word(Button.Start, Bar(325, 186, 74, 36, 10), Look.Rgb(0x8B8D99), White, 362, 244);
        Text("on the console", 362, 268, 15, Grey);
    }

    private void Genesis()
    {
        Put(Button.Select, Bar(590, 54, 110, 50, 16), Look.Rgb(0x4A4C57), size: 19, at: new(645, 70), behind: true, label: "MODE");
        Shell(Geometry.Parse("M190 80H570C680 80 738 150 738 225C738 310 680 352 610 352C560 352 530 322 480 318H280C230 322 200 352 150 352C80 352 22 310 22 225C22 150 80 80 190 80Z"), Look.Rgb(0x2A2B31));
        Fill(Disc(160, 212, 96), Look.Rgb(0x17181C));
        Cross(160, 212, 50, 46, Look.Rgb(0x4A4C57));
        Word(Button.Start, Bar(346, 186, 68, 28, 14), Look.Rgb(0x8B8D99), White, 380, 236);
        foreach (var (b, x, y, r) in new[] { (Button.L, 500.0, 176.0, 27.0), (Button.X, 566, 158, 27), (Button.R, 632, 141, 27), (Button.Y, 512, 258, 35), (Button.B, 591, 241, 35), (Button.A, 670, 222, 35) })
            Put(b, Disc(x, y, r), Look.Rgb(0x5A5C69), size: r > 30 ? 30 : 24);
    }

    private void Snes()
    {
        var dark = Look.Rgb(0x4A4B57);
        Put(Button.L, Bar(85, 12, 190, 60, 28), Grey, size: 22, at: new(180, 27), behind: true);
        Put(Button.R, Bar(485, 12, 190, 60, 28), Grey, size: 22, at: new(580, 27), behind: true);
        Shell(Geometry.Parse("M180 45H580A143 143 0 1 1 478 288H282A143 143 0 1 1 180 45Z"), Look.Rgb(0xCDCED5));
        Fill(Disc(580, 188, 122), Look.Rgb(0xA3A4B1));
        Cross(180, 188, 58, 52, dark);
        Word(Button.Select, Turned(Bar(296, 190, 64, 20, 10), -38, 328, 200), dark, Look.Rgb(0x5A5B68), 330, 250);
        Word(Button.Start, Turned(Bar(384, 190, 64, 20, 10), -38, 416, 200), dark, Look.Rgb(0x5A5B68), 420, 250);
        Put(Button.X, Disc(580, 122, 34), Blue);
        Put(Button.Y, Disc(514, 188, 34), Green);
        Put(Button.A, Disc(646, 188, 34), Red);
        Put(Button.B, Disc(580, 254, 34), Yellow);
    }

    private void GameBoy(Color shell, Color bezel, Color round, Color small, Color ink)
    {
        Shell(Geometry.Parse("M16 4H284A12 12 0 0 1 296 16V410A66 66 0 0 1 230 476H16A12 12 0 0 1 4 464V16A12 12 0 0 1 16 4Z"), shell);
        Fill(Geometry.Parse("M34 32H266A10 10 0 0 1 276 42V196A34 34 0 0 1 242 230H34A10 10 0 0 1 24 220V42A10 10 0 0 1 34 32Z"), bezel);
        Fill(Bar(66, 54, 168, 152, 3), _console.Id == "gb" ? Look.Rgb(0x8E9B2A) : Look.Rgb(0x5C6B6A));
        Cross(80, 316, 34, 33, Look.Rgb(0x2A2B31));
        Put(Button.B, Disc(192, 334, 25), round, ink, 21, new(200, 373));
        Put(Button.A, Disc(252, 306, 25), round, ink, 21, new(260, 345));
        Word(Button.Select, Turned(Bar(82, 404, 48, 15, 7.5), -25, 106, 411), small, ink, 112, 438, 14);
        Word(Button.Start, Turned(Bar(150, 404, 48, 15, 7.5), -25, 174, 411), small, ink, 180, 438, 14);
        for (var i = 0; i < 4; i++) Fill(Turned(Bar(226 + i * 14, 402, 6, 44, 3), 25, 229 + i * 14, 424), Mix(shell, Black, 0.35));
    }

    private void Advance()
    {
        Put(Button.L, Bar(44, 24, 170, 60, 24), Grey, size: 22, at: new(122, 38), behind: true);
        Put(Button.R, Bar(546, 24, 170, 60, 24), Grey, size: 22, at: new(638, 38), behind: true);
        Shell(Geometry.Parse("M120 52C300 34 460 34 640 52C718 62 750 116 746 200C742 296 704 346 620 356C460 374 300 374 140 356C56 346 18 296 14 200C10 116 42 62 120 52Z"), Look.Rgb(0x5A4FBE));
        Fill(Bar(214, 78, 332, 236, 16), Black);
        Fill(Bar(242, 98, 276, 184, 3), Look.Rgb(0x5C6B6A));
        Cross(116, 166, 42, 38, Look.Rgb(0xB9BBC6));
        Put(Button.B, Disc(612, 188, 30), Look.Rgb(0xB9BBC6), Night, 26);
        Put(Button.A, Disc(684, 154, 30), Look.Rgb(0xB9BBC6), Night, 26);
        Word(Button.Start, Disc(180, 258, 12), Look.Rgb(0xB9BBC6), White, 132, 258, 15);
        Word(Button.Select, Disc(180, 292, 12), Look.Rgb(0xB9BBC6), White, 132, 292, 15);
    }

    private void GameGear()
    {
        Shell(Geometry.Parse("M90 42H670C724 42 750 84 750 196C750 308 724 352 670 352H90C36 352 10 308 10 196C10 84 36 42 90 42Z"), Look.Rgb(0x2C2E36));
        Fill(Bar(204, 72, 352, 250, 18), Black);
        Fill(Bar(252, 100, 256, 192, 3), Look.Rgb(0x5C6B6A));
        Fill(Disc(108, 196, 78), Look.Rgb(0x1A1B20));
        Cross(108, 196, 42, 36, Look.Rgb(0x5A5C69));
        Put(Button.B, Disc(612, 236, 33), Look.Rgb(0x5A5C69));
        Put(Button.A, Disc(690, 196, 33), Look.Rgb(0x5A5C69));
        Word(Button.Start, Bar(620, 92, 64, 24, 12), Look.Rgb(0x3E77D8), White, 652, 138);
    }

    private void Shock(Color shell, Color dark, Color button, Color ink)
    {
        foreach (var (l, x) in new[] { (true, 122.0), (false, 498.0) })
        {
            Put(l ? Button.L2 : Button.R2, Bar(x + 6, -28, 128, 70, 20), Mix(dark, Black, 0.3), size: 20, at: new(x + 70, -12), behind: true);
            Put(l ? Button.L : Button.R, Bar(x, 14, 140, 60, 16), Mix(dark, Black, 0.1), size: 20, at: new(x + 70, 30), behind: true);
        }
        Shell(Both(Geometry.Parse(Handles), Disc(282, 254, 84), Disc(478, 254, 84)), shell);
        Fill(Disc(172, 154, 82), dark);
        Fill(Disc(588, 154, 82), dark);
        Cross(172, 154, 32, 34, button, true);
        Word(Button.Select, Bar(306, 134, 44, 20, 4), button, ink, 328, 114, 14);
        Word(Button.Start, Geometry.Parse("M412 131L452 144L412 157Z"), button, ink, 432, 114, 14);
        var signs = Look.Rgb(0x24252B);
        Put(Button.X, Disc(588, 106, 27), signs, Look.Rgb(0x3FC98E), 36);
        Put(Button.A, Disc(636, 154, 27), signs, Look.Rgb(0xF2605A), 36);
        Put(Button.B, Disc(588, 202, 27), signs, Look.Rgb(0x7FA6F2), 36);
        Put(Button.Y, Disc(540, 154, 27), signs, Look.Rgb(0xEB92CC), 36);
        Stick(false, 282, 254, 42, button, dark, "L3");
        Stick(true, 478, 254, 42, button, dark, "R3");
    }

    /// <summary>A computer had none of its own. This is one of today, with the keys that its buttons press.</summary>
    private void Computer()
    {
        var (shell, dark, button) = (_console.Colour, Look.Rgb(0x6E6858), Look.Rgb(0x3A3831));
        foreach (var (l, x) in new[] { (true, 122.0), (false, 498.0) })
        {
            Put(l ? Button.L2 : Button.R2, Bar(x + 6, -28, 128, 70, 20), dark, size: 20, at: new(x + 70, -12), behind: true);
            Put(l ? Button.L : Button.R, Bar(x, 14, 140, 60, 16), Mix(dark, White, 0.15), size: 20, at: new(x + 70, 30), behind: true);
        }
        Shell(Both(Geometry.Parse(Handles), Disc(282, 254, 84), Disc(478, 254, 84)), shell);
        Cross(172, 154, 32, 34, button);
        Word(Button.Select, Bar(306, 134, 44, 20, 6), button, button, 328, 114, 16);
        Word(Button.Start, Bar(410, 134, 44, 20, 6), button, button, 432, 114, 16);
        Put(Button.X, Disc(588, 98, 31), button, White, 16);
        Put(Button.A, Disc(644, 154, 31), button, White, 16);
        Put(Button.B, Disc(588, 210, 31), button, White, 16);
        Put(Button.Y, Disc(532, 154, 31), button, White, 16);
        var mac = _console.Id == Mac.Id;
        Stick(false, 282, 254, 42, button, dark, mac ? "Mouse" : "Keys");
        Stick(true, 478, 254, 42, button, dark, mac ? "Slow" : "F2");
    }

    private void N64()
    {
        var shell = Look.Rgb(0xA6A8B0);
        Put(Button.L, Bar(96, 18, 170, 70, 24), Grey, size: 24, at: new(172, 38), behind: true);
        Put(Button.R, Bar(494, 18, 170, 70, 24), Grey, size: 24, at: new(588, 38), behind: true);
        // On the back of the middle handle.
        Put(Button.L2, Bar(246, 288, 110, 74, 18), Look.Rgb(0x55575F), size: 26, at: new(274, 324), behind: true);
        Shell(Geometry.Parse("M150 66C230 38 530 38 610 66C692 88 732 150 738 232C744 316 730 372 694 374C656 376 636 326 620 280C590 268 510 266 466 272C458 340 444 402 380 402C316 402 302 340 294 272C250 266 170 268 140 280C124 326 104 376 66 374C30 372 16 316 22 232C28 150 68 88 150 66Z"), shell);
        Cross(146, 166, 44, 42, Look.Rgb(0x55575F));
        Put(Button.Start, Disc(380, 116, 24), Red, Look.Rgb(0x4A4C55), 17, new(380, 156), label: "START");
        Fill(Geometry.Parse("M356 190H404L438 224V272L404 306H356L322 272V224Z"), Look.Rgb(0x8A8C95), Look.Rgb(0x74767F), Look.Rgb(0x64666E));
        Sticks.Add(new(false, new(380, 248), 32, Look.Rgb(0xCFD0D6), "", null));
        Put(Button.Y, Disc(494, 158, 30), Green);
        Put(Button.B, Disc(552, 216, 30), Blue);
        foreach (var (b, x, y) in new[] { (Button.X, 634.0, 108.0), (Button.L3, 590, 152), (Button.R3, 678, 152), (Button.A, 634, 196) })
            Put(b, Disc(x, y, 25), Yellow, Look.Rgb(0x5E4708), 22, label: _console.Buttons[b][1..]);
        Text("C", 634, 152, 26, Look.Rgb(0x5A5C65));
    }

    private void Xbox()
    {
        var part = Look.Rgb(0x4A4C55);
        Put(Button.L2, Bar(104, 4, 170, 90, 34), Look.Rgb(0x565862), size: 24, at: new(184, 30), behind: true);
        Put(Button.R2, Bar(486, 4, 170, 90, 34), Look.Rgb(0x565862), size: 24, at: new(576, 30), behind: true);
        Shell(Both(Geometry.Parse(Handles), Disc(280, 254, 80), Disc(480, 254, 80)), Look.Rgb(0x2B2C32));
        Fill(Disc(380, 134, 46), Look.Rgb(0x8FD13F), Look.Rgb(0x3E7F1B), Look.Rgb(0x15161A));
        Stick(false, 168, 142, 38, part, Look.Rgb(0x1B1C21), "L3");
        Fill(Disc(276, 252, 66), Look.Rgb(0x1B1C21));
        Cross(276, 252, 34, 34, part);
        Stick(true, 482, 252, 38, part, Look.Rgb(0x1B1C21), "R3");
        Word(Button.Start, Disc(118, 226, 13), part, White, 118, 252, 13);
        Word(Button.Select, Disc(164, 246, 13), part, White, 164, 272, 13);
        Put(Button.X, Disc(596, 92, 26), Yellow, Black, 25);
        Put(Button.A, Disc(642, 138, 26), Red, null, 25);
        Put(Button.B, Disc(596, 184, 26), Green, null, 25);
        Put(Button.Y, Disc(550, 138, 26), Blue, null, 25);
        Put(Button.R, Disc(660, 214, 16), Black, White, 13, new(660, 244));
        Put(Button.L, Disc(610, 246, 16), White, White, 13, new(610, 276));
    }

    private void Cube()
    {
        var part = Look.Rgb(0xB9BBC6);
        Put(Button.L2, Bar(104, 6, 160, 90, 34), part, Night, 24, new(180, 28), true);
        Put(Button.R2, Bar(496, -22, 160, 90, 34), part, Night, 24, new(580, -4), true);
        Put(Button.R, Bar(502, 18, 152, 60, 16), Look.Rgb(0x4B3FB5), null, 20, new(580, 33), true);
        Shell(Both(Geometry.Parse(Handles), Disc(280, 262, 72), Disc(480, 262, 72)), Look.Rgb(0x6A5CC8));
        Stick(false, 164, 148, 40, part, Look.Rgb(0x8F86D6));
        Cross(280, 262, 32, 32, part);
        Stick(true, 480, 262, 34, Yellow, Look.Rgb(0x8F86D6), "C");
        Put(Button.Start, Disc(380, 142, 17), part, White, 15, new(380, 176), label: "START");
        Put(Button.B, Disc(596, 158, 42), Green, null, 36);
        Put(Button.Y, Disc(520, 200, 24), Red, null, 24);
        Put(Button.A, Bow(596, 158, 72, -26, 36, 34), part, Night, 24, new(668, 158));
        Put(Button.X, Bow(596, 158, 72, -126, -64, 34), part, Night, 24, new(596, 86));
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
        var text = new FormattedText(words, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size, Pieces.Solid(ink), 1);
        dc.DrawText(text, new Point(at.X - text.Width / 2, at.Y - text.Height / 2));
    }
}
