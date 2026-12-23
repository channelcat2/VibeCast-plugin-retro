using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast.Retro.Far;

/// <summary>Somebody in a shared game.</summary>
/// <param name="Player">From 0, or -1 for one who only looks on.</param>
internal sealed record Side(string Person, string Name, int Player);

/// <summary>A piece of a <see cref="SideView.Sheet"/>, in pixels.</summary>
internal readonly record struct Piece(int X, int Y, int W, int H);

/// <summary>A lit button, and where it goes on a panel.</summary>
internal readonly record struct Lamp(Button Button, Piece From, int X, int Y);

/// <summary>The top of a stick, where it lies when nobody touches it, and how far it goes.</summary>
/// <param name="Lit">The same while the stick is pressed in, by <see cref="Button"/>. Null for one that can't be.</param>
internal readonly record struct Knob(bool Other, Piece From, Button Button, Piece? Lit, int X, int Y, int Reach);

/// <param name="Y">Its upper edge, from the middle of the screen.</param>
/// <param name="Who">The character of whoever it is, for the thread that draws the game.</param>
/// <param name="At">Where the character goes on the panel.</param>
internal sealed record SidePanel(int Player, bool Right, int Y, Piece From, Avatar? Who, Piece At);

/// <summary>The people of a shared game beside its picture, ready for the thread that draws the game: only pieces of one picture are put on the screen.</summary>
internal sealed record SideView(Words Sheet, int Edge, IReadOnlyList<SidePanel> Panels, IReadOnlyList<Lamp> Lamps, IReadOnlyList<Knob> Knobs);

/// <summary>Draws the people of a shared game, each as their character who plays with the controller of the console, and tells VibeCast where their faces are.</summary>
internal sealed class Crowd(Retro retro)
{
    private const double Wide = 208, Edge = 16, Low = 84, Between = 14;
    private const int MostLooking = 4;
    private string _made = "";
    private SideView? _view;
    /// <summary>They go on as they were when somebody else comes or goes.</summary>
    private readonly Dictionary<string, Avatar> _avatars = [];
    /// <summary>How high a character is. The more there are below each other, the less room there is.</summary>
    private double _tall;
    private double High => _tall + 200;
    private double PadTop => _tall + 72;

    /// <summary>The same as before while nothing has changed. Null when there is nobody to show.</summary>
    public SideView? Of(FrameworkElement at, GameSystem console, IReadOnlyList<Side>? people)
    {
        if (people is not { Count: > 0 } || !retro.Settings.Beside || at.ActualHeight <= 0) { Gone(); return null; }
        var scale = PlayScreen.ScaleOf(at);
        var who = people.Select(s => (Side: s, Person: retro.Host.Server.People.FirstOrDefault(p => p.Id == s.Person))).ToList();
        var now = $"{console.Id} {scale:0.0000} " + string.Join('|', who.Select(w => $"{w.Side} {w.Person?.Name} {w.Person?.Face} {w.Person?.Colour} {w.Person?.Avatar}")) + Stage.Faceless;
        if (now == _made) return _view;
        _made = now;
        return _view = Make(console, scale, who);
    }

    public void Gone()
    {
        if (_made == "") return;
        (_made, _view) = ("", null);
        retro.Host.PlacePeople(null);
    }

    private SideView Make(GameSystem console, double scale, List<(Side Side, Person? Person)> who)
    {
        int Px(double v) => (int)Math.Round(v * scale);
        var playing = who.Where(w => w.Side.Player >= 0).OrderBy(w => w.Side.Player).ToList();
        var looking = who.Where(w => w.Side.Player < 0).ToList();
        _tall = Fitting(playing.Count, Math.Min(looking.Count, MostLooking));
        // The first at the left, the second at the right, and so on. Those who look on go where there is more room.
        var columns = new List<(FrameworkElement What, double High, Side? Side)>[] { [], [] };
        foreach (var (w, i) in playing.Select((w, i) => (w, i))) columns[i % 2].Add((Panel(console, w.Side, w.Person), High, w.Side));
        for (var i = 0; i < Math.Min(looking.Count, MostLooking); i++)
        {
            var last = i == MostLooking - 1 && looking.Count > MostLooking;
            var to = columns[0].Sum(c => c.High) < columns[1].Sum(c => c.High) ? 0 : 1;
            columns[to].Add((last ? More(looking.Count - i) : Small(looking[i].Side, looking[i].Person), Low, last ? null : looking[i].Side));
        }

        var sheet = new Canvas();
        var (panels, places) = (new List<SidePanel>(), new Dictionary<string, Point>());
        var x = 0;
        foreach (var right in new[] { false, true })
        {
            var column = columns[right ? 1 : 0];
            var y = -(column.Sum(c => c.High) + Between * (column.Count - 1)) / 2;
            foreach (var (what, high, side) in column)
            {
                Put(sheet, what, x / scale, 0);
                var (left, top, w, h) = side is { Player: >= 0 } ? (Wide / 2 - Math.Min(100, _tall * 0.55), 4, Math.Min(200, _tall * 1.1), _tall) : (4.0, 1.0, 68.0, 82.0);
                panels.Add(new(side?.Player ?? -1, right, Px(y), new(x, 0, Px(Wide), Px(high)), side is null || Stage.Faceless ? null : Act(console, side, who.First(p => p.Side == side).Person, right), new(Px(left), Px(top), Px(w), Px(h))));
                x += Px(Wide) + 2;
                if (side is not null)
                    places.TryAdd(side.Person, new(right ? 1920 - Edge - (side.Player < 0 ? Wide - 38 : Wide / 2) : Edge + (side.Player < 0 ? 38 : Wide / 2), Math.Clamp(540 + y + (side.Player < 0 ? 32 : 4 + _tall * 0.36), 240, 920)));
                y += high + Between;
            }
        }
        var across = Math.Max(x, Px(Wide) * 3);

        // Each button lit, one beside the other under the panels.
        var (lamps, knobs) = (new List<Lamp>(), new List<Knob>());
        var (cx, cy, row) = (0, Px(High) + 2, 0);
        Piece Cell(PadSketch.Part part, bool lit, out int px, out int py)
        {
            var b = part.Shape.Bounds;
            b.Inflate(4, 4);
            (px, py) = ((int)Math.Floor(b.X * scale), (int)Math.Floor((b.Y + PadTop) * scale));
            var (w, h) = ((int)Math.Ceiling(b.Right * scale) - px, (int)Math.Ceiling((b.Bottom + PadTop) * scale) - py);
            if (cx + w > across) (cx, cy, row) = (0, cy + row + 2, 0);
            Put(sheet, new Drawing(dc => PadSketch.Draw(dc, part, lit)), (cx - px) / scale, (cy - py) / scale + PadTop);
            var at = new Piece(cx, cy, w, h);
            (cx, row) = (cx + w + 2, Math.Max(row, h));
            return at;
        }
        if (playing.Count > 0)
            foreach (var part in PadSketch.Of(console))
            {
                var from = Cell(part, !part.Knob, out var px, out var py);
                if (part.Knob) knobs.Add(new(part.Button == Button.R3, from, part.Button, console.Has(part.Button) && console.Buttons[part.Button] == part.Button.ToString() ? Cell(part, true, out _, out _) : null, px, py, Px(PadSketch.Reach)));
                else lamps.Add(new(part.Button, from, px, py));
            }
        retro.Host.PlacePeople(places);
        return new(Picture(sheet, across, cy + row + 2, scale), Px(Edge), panels, lamps, knobs);
    }

    /// <summary>How high the characters of the players can be, so that the longer side of the screen still holds everybody.</summary>
    internal static double Fitting(int playing, int looking)
    {
        const double most = 206, least = 48, room = 1060, foot = 200;
        for (var tall = most; tall > least; tall -= 2)
        {
            double[] high = [0, 0];
            for (var i = 0; i < playing; i++) high[i % 2] += tall + foot + Between;
            for (var i = 0; i < looking; i++) high[high[0] < high[1] ? 0 : 1] += Low + Between;
            if (high.Max() - Between <= room) return tall;
        }
        return least;
    }

    private Avatar Act(GameSystem console, Side side, Person? p, bool right)
    {
        var id = Avatar.IdOf(p?.Avatar, p?.Face ?? "");
        if (!_avatars.TryGetValue(side.Person, out var a) || a.Id != id) { _avatars[side.Person] = a = new(id, p?.Colour ?? 0); a.StandFor(side.Person); }
        lock (a)
        {
            a.Colour = p?.Colour ?? 0;
            (a.Act, a.Pad, a.Screen) = (side.Player < 0 ? AvatarAct.Watch : AvatarAct.Play, PadSketch.InHand(console), new(right ? -0.7f : 0.7f, 0.05f));
        }
        return a;
    }

    private static void Put(Canvas on, UIElement what, double x, double y) { Canvas.SetLeft(what, x); Canvas.SetTop(what, y); on.Children.Add(what); }

    private static Words Picture(Canvas sheet, int width, int height, double scale)
    {
        sheet.Measure(new Size(width / scale, height / scale));
        sheet.Arrange(new Rect(0, 0, width / scale, height / scale));
        sheet.UpdateLayout();
        var picture = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(sheet);
        var pixels = new byte[width * height * 4];
        picture.CopyPixels(pixels, width * 4, 0);
        return new(pixels, width, height);
    }

    private static readonly Brush Ground = Pieces.Solid(Color.FromArgb(0xC8, 0x14, 0x16, 0x1C));

    private static FrameworkElement FaceOf(Side side, Person? p, double size) => Faces.Draw(p?.Face ?? "", p?.Colour ?? 0, size, p?.Name ?? side.Name);
    private static TextBlock Line(string text, double size, bool bold, Brush? colour = null)
    {
        var t = Ui.Label(text, size, colour, bold: bold);
        (t.TextWrapping, t.TextTrimming, t.TextAlignment, t.HorizontalAlignment) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, TextAlignment.Center, HorizontalAlignment.Center);
        return t;
    }

    private FrameworkElement Panel(GameSystem console, Side side, Person? p)
    {
        var all = new Grid { Width = Wide, Height = High };
        all.Children.Add(new Border { Background = Ground, CornerRadius = new CornerRadius(22) });
        void Add(FrameworkElement e, double top) { e.VerticalAlignment = VerticalAlignment.Top; e.Margin = new Thickness(0, top, 0, 0); all.Children.Add(e); }
        if (Stage.Faceless) { var face = FaceOf(side, p, 96); face.HorizontalAlignment = HorizontalAlignment.Center; Add(face, _tall - 100); }
        var name = Line(p?.Name ?? side.Name, 25, true);
        name.MaxWidth = Wide - 20;
        Add(name, _tall + 6);
        Add(Line($"Player {side.Player + 1}", 18, false, Ui.Dim), _tall + 39);
        Add(new Drawing(dc => PadSketch.Draw(dc, console)) { HorizontalAlignment = HorizontalAlignment.Left }, PadTop);
        return all;
    }

    private static FrameworkElement Small(Side side, Person? p)
    {
        var name = Line(p?.Name ?? side.Name, 21, true);
        (name.TextAlignment, name.HorizontalAlignment, name.MaxWidth) = (TextAlignment.Left, HorizontalAlignment.Left, Wide - 82);
        var what = Line("Watching", 16, false, Ui.Dim);
        what.HorizontalAlignment = HorizontalAlignment.Left;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), Children = { name, what } };
        return new Border { Width = Wide, Height = Low, Background = Ground, CornerRadius = new CornerRadius(22), Child = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 8, 0), Children = { Stage.Faceless ? FaceOf(side, p, 52) : new Border { Width = 58 }, words } } };
    }

    private static FrameworkElement More(int people)
    {
        var text = Line($"{people} more watching", 19, false, Ui.Dim);
        text.VerticalAlignment = VerticalAlignment.Center;
        return new Border { Width = Wide, Height = Low, Background = Ground, CornerRadius = new CornerRadius(22), Child = text };
    }

    private sealed class Drawing(Action<DrawingContext> how) : FrameworkElement { protected override void OnRender(DrawingContext dc) => how(dc); }
}

/// <summary>A small drawing of the controller of a console, 208 wide and 112 high, whose buttons can be lit.</summary>
internal static class PadSketch
{
    public const double Reach = 9;

    /// <param name="Knob">The top of a stick, which moves. It is the button that is pressed with that stick.</param>
    public sealed record Part(Button Button, Geometry Shape, Color Colour, string Label = "", bool Knob = false);

    private static readonly Color Plain = Look.Rgb(0xE8EAF0), Body = Look.Rgb(0x3A3E49), Dark = Look.Rgb(0x1D1F26);
    private static readonly Dictionary<string, List<Part>> Made = [];

    public static IReadOnlyList<Part> Of(GameSystem console)
    {
        if (Made.TryGetValue(console.Id, out var made)) return made;
        var all = new List<Part>();
        var cross = console.Sticks ? new Point(44, 50) : new Point(46, 62);
        var face = console.Sticks ? new Point(164, 50) : new Point(162, 62);
        void Add(Button b, Geometry shape, Color? colour = null, string? label = null) { if (console.Has(b)) { shape.Freeze(); all.Add(new(b, shape, colour ?? Plain, label ?? Short(console.Buttons[b]))); } }
        void Round(Button b, double x, double y, Color? colour = null, double r = 10.5) => Add(b, new EllipseGeometry(new Point(x, y), r, r), colour);
        static Geometry Bar(double x, double y, double w, double h, double round) => new RectangleGeometry(new Rect(x, y, w, h), round, round);

        const double thick = 15, arm = 14.5;
        Add(Button.Up, Bar(cross.X - thick / 2, cross.Y - thick / 2 - arm, thick, arm, 3), null, "");
        Add(Button.Down, Bar(cross.X - thick / 2, cross.Y + thick / 2, thick, arm, 3), null, "");
        Add(Button.Left, Bar(cross.X - thick / 2 - arm, cross.Y - thick / 2, arm, thick, 3), null, "");
        Add(Button.Right, Bar(cross.X + thick / 2, cross.Y - thick / 2, arm, thick, 3), null, "");

        var (green, red, blue, yellow) = (Look.Rgb(0x3FC46B), Look.Rgb(0xF0504A), Look.Rgb(0x4F8DF5), Look.Rgb(0xF7C32E));
        var shoulders = true;
        switch (console.Id)
        {
            case "genesis": // Six in two rows, with the three it began with below.
                Round(Button.Y, 136, 78); Round(Button.B, 160, 72); Round(Button.A, 184, 66);
                Round(Button.L, 131, 53, null, 8.5); Round(Button.X, 153, 47, null, 8.5); Round(Button.R, 175, 41, null, 8.5);
                shoulders = false;
                break;
            case "arcade": // Two rows of three.
                Round(Button.Y, 141, 48, red, 9); Round(Button.X, 164, 43, yellow, 9); Round(Button.L, 187, 43, blue, 9);
                Round(Button.B, 141, 72, red, 9); Round(Button.A, 164, 67, yellow, 9); Round(Button.R, 187, 67, blue, 9);
                Add(Button.L2, Bar(14, 1, 32, 15, 7)); Add(Button.R2, Bar(162, 1, 32, 15, 7));
                shoulders = false;
                break;
            case "n64": // The four yellow ones are a second cross.
                Round(Button.X, 172, 26, yellow, 8); Round(Button.L3, 156, 42, yellow, 8); Round(Button.R3, 188, 42, yellow, 8); Round(Button.A, 172, 58, yellow, 8);
                Round(Button.B, 150, 78, blue); Round(Button.Y, 130, 58, green);
                break;
            case "gc":
                Round(Button.B, 162, 52, green, 14); Round(Button.Y, 138, 66, red, 8.5);
                Add(Button.A, Bar(180, 39, 13, 28, 6.5)); Add(Button.X, Bar(147, 22, 28, 13, 6.5));
                break;
            default:
                if (console.Has(Button.X))
                {
                    var (up, right, down, left) = console.Id switch
                    {
                        "snes" => (blue, red, yellow, green), // As they were in Europe and Japan.
                        "xbox" => (yellow, red, green, blue),
                        "dc" => (green, blue, red, yellow),
                        _ => (green, red, blue, Look.Rgb(0xE58BC6)), // The four signs of a PlayStation.
                    };
                    Round(Button.X, face.X, face.Y - 19, up); Round(Button.A, face.X + 19, face.Y, right); Round(Button.B, face.X, face.Y + 19, down); Round(Button.Y, face.X - 19, face.Y, left);
                }
                else { Round(Button.B, 147, 68, red, 12.5); Round(Button.A, 177, 58, red, 12.5); }
                break;
        }
        if (shoulders)
        {
            var second = console.Has(Button.L2) || console.Has(Button.R2);
            var (w, y) = (second ? 32.0 : 58.0, 1.0);
            Add(Button.L, Bar(second ? 50 : 18, y, w, 15, 7)); Add(Button.R, Bar(second ? 126 : 132, y, w, 15, 7));
            Add(Button.L2, Bar(14, y, w, 15, 7)); Add(Button.R2, Bar(162, y, w, 15, 7));
        }
        var small = console.Sticks ? 40.0 : 70.0;
        if (console.Has(Button.Select)) { Add(Button.Select, Bar(82, small, 19, 9, 4.5), null, ""); Add(Button.Start, Bar(107, small, 19, 9, 4.5), null, ""); }
        else Add(Button.Start, Bar(94, small, 20, 10, 5), null, "");
        if (console.Sticks)
        {
            void Stick(Button b, double x) { var g = new EllipseGeometry(new Point(x, 86), 10, 10); g.Freeze(); all.Add(new(b, g, Plain, Knob: true)); }
            Stick(Button.L3, console.Id switch { "n64" or "dc" or "arcade" => 104, "gc" => 70, _ => 79 });
            if (console.Id is not ("n64" or "dc" or "arcade")) Stick(Button.R3, console.Id == "gc" ? 113 : 129);
        }
        return Made[console.Id] = all;
    }

    private static readonly Dictionary<string, AvatarPad> Held = [];

    /// <summary>The same controller for the hands of a character, in the colours it had.</summary>
    public static AvatarPad InHand(GameSystem console)
    {
        if (Held.TryGetValue(console.Id, out var made)) return made;
        var body = console.Id switch
        {
            "snes" => 0xC4C2CCu, "nes" => 0xB4B1AAu, "n64" => 0x9DA0A8u, "gb" or "gbc" => 0xC2BFB6u, "gba" or "gc" => 0x6A5FB8u, "psx" or "dc" => 0xBFC1C7u, "ps2" or "ps3" => 0x34363Eu, "genesis" or "sms" or "gg" or "xbox" => 0x30323Au, "arcade" => 0x5A3B78u, _ => 0x3A3E49u,
        };
        var light = (body >> 8 & 255) > 0x90;
        // Sticks come first, for a character has only so many buttons in its hands.
        return Held[console.Id] = new(Outline(console), Look.Rgb(body), [.. Of(console).OrderByDescending(p => p.Knob).Select(p => new AvatarButton((int)p.Button, p.Shape, p.Colour == Plain && light ? Look.Rgb(0x34363F) : p.Colour, p.Knob, p.Button == Button.R3 && p.Knob, p.Shape.Bounds.Top < 10))]);
    }

    /// <summary>What is printed on it, as far as it has room.</summary>
    private static string Short(string name) => name switch { "Up" or "Down" or "Left" or "Right" => "", "White" => "Wh", "Black" => "Bl", _ => name.StartsWith('C') && name.Length == 2 ? name[1..] : name.Length > 2 ? name[..2] : name };

    /// <summary>The body, by which one tells whose controller it is.</summary>
    private static Geometry Outline(GameSystem console) => console.Id switch
    {
        "nes" or "sms" or "arcade" => new RectangleGeometry(new Rect(4, 16, 200, 90), 7, 7),
        "gb" or "gbc" or "gba" or "gg" => new RectangleGeometry(new Rect(3, 15, 202, 92), 30, 30),
        "genesis" => Geometry.Parse("M48 17H160C190 17 206 40 206 66C206 92 190 108 168 108C150 108 142 98 128 97H80C66 98 58 108 40 108C18 108 2 92 2 66C2 40 18 17 48 17Z"),
        "n64" => Geometry.Parse("M44 17C66 12 142 12 164 17C192 21 204 38 206 64C208 92 203 110 193 111C183 111 178 100 174 88C160 92 142 92 128 89C126 104 116 117 104 117C92 117 82 104 80 89C66 92 48 92 34 88C30 100 25 111 15 111C5 110 0 92 2 64C4 38 16 21 44 17Z"),
        "psx" or "ps2" or "ps3" or "gc" or "xbox" or "dc" => Geometry.Parse("M44 17C58 13 78 13 86 17H122C130 13 150 13 164 17C188 21 200 48 205 84C207 102 202 111 193 111C181 110 174 98 166 88C154 100 142 108 129 106H79C66 108 54 100 42 88C34 98 27 110 15 111C6 111 1 102 3 84C8 48 20 21 44 17Z"),
        _ => new CombinedGeometry(GeometryCombineMode.Union, new RectangleGeometry(new Rect(46, 20, 116, 72), 14, 14),
            new CombinedGeometry(GeometryCombineMode.Union, new EllipseGeometry(new Point(48, 62), 45, 45), new EllipseGeometry(new Point(160, 62), 45, 45))),
    };

    /// <summary>The whole controller with nothing pressed.</summary>
    public static void Draw(DrawingContext dc, GameSystem console)
    {
        var body = Pieces.Solid(Body);
        var parts = Of(console);
        // What lies on the upper edge comes from behind the body.
        foreach (var p in parts.Where(p => p.Shape.Bounds.Top < 10)) Draw(dc, p, false);
        var shape = Outline(console);
        dc.DrawGeometry(body, new Pen(Pieces.Solid(Look.Rgb(0x565B69)), 1.5), shape);
        foreach (var p in parts.Where(p => p.Knob)) dc.DrawEllipse(Pieces.Solid(Dark), null, new Point(p.Shape.Bounds.X + 10, 86), 18, 18);
        var up = parts.First(p => p.Button == Button.Up).Shape.Bounds;
        dc.DrawRoundedRectangle(Pieces.Solid(Dark), null, new Rect(up.X - 3, up.Y - 3, 21, 50), 5, 5);
        dc.DrawRoundedRectangle(Pieces.Solid(Dark), null, new Rect(up.X - 17.5, up.Y + 11.5, 50, 21), 5, 5);
        foreach (var p in parts.Where(p => p.Shape.Bounds.Top >= 10 && !p.Knob)) Draw(dc, p, false);
    }

    /// <summary>One button. Lit it is in its full colour with a ring of light.</summary>
    public static void Draw(DrawingContext dc, Part p, bool lit)
    {
        var plain = p.Colour == Plain;
        static Color Mix(Color a, Color b, float by) => Color.FromRgb((byte)(a.R + (b.R - a.R) * by), (byte)(a.G + (b.G - a.G) * by), (byte)(a.B + (b.B - a.B) * by));
        if (p.Knob) { dc.DrawGeometry(Pieces.Solid(lit ? Plain : Mix(Body, Plain, 0.35f)), new Pen(lit ? Brushes.White : Pieces.Solid(Mix(Body, Plain, 0.6f)), lit ? 3 : 1.5), p.Shape); return; }
        var fill = lit ? p.Colour : Mix(Dark, p.Colour, plain ? 0.16f : 0.32f);
        if (lit)
        {
            dc.DrawGeometry(null, new Pen(Pieces.Solid(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)), 7) { LineJoin = PenLineJoin.Round }, p.Shape);
            dc.DrawGeometry(null, new Pen(Brushes.White, 4) { LineJoin = PenLineJoin.Round }, p.Shape);
        }
        else if (p.Shape.Bounds.Height < 11 || plain && p.Label.Length > 0 && p.Shape.Bounds.Top > 15) dc.DrawGeometry(null, new Pen(Pieces.Solid(Dark), 5) { LineJoin = PenLineJoin.Round }, p.Shape); // Or nobody sees them on the body.
        dc.DrawGeometry(Pieces.Solid(fill), null, p.Shape);
        if (p.Label.Length == 0) return;
        var b = p.Shape.Bounds;
        var ink = lit ? Look.Rgb(0x101116) : Mix(p.Colour, Dark, 0.15f);
        var text = new FormattedText(p.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), Math.Min(b.Height * 0.62, 13), Pieces.Solid(ink), 1);
        dc.DrawText(text, new Point(b.X + (b.Width - text.Width) / 2, b.Y + (b.Height - text.Height) / 2));
    }
}
