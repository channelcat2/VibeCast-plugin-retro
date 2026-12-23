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

/// <param name="X">Its outer edge, from the edge of the screen at its side.</param>
/// <param name="Up">Its lower edge, from that of the screen.</param>
/// <param name="Who">The character of whoever it is, for the thread that draws the game.</param>
/// <param name="At">Where the character goes on the panel.</param>
internal sealed record SidePanel(int Player, bool Right, int X, int Up, Piece From, Avatar? Who, Piece At);

/// <summary>The people of a shared game, ready for the thread that draws it: only pieces of one picture are put on the screen.</summary>
internal sealed record SideView(Words Sheet, IReadOnlyList<SidePanel> Panels);

/// <summary>Draws the people of a shared game, small in the lower corners, each as their character who plays with the controller of the console, and tells VibeCast where their faces are.</summary>
internal sealed class Crowd(Retro retro)
{
    // Two beside each other fit into the black at the side of a 4:3 picture.
    private const double Wide = 106, Tall = 108, High = 134, Edge = 12, Low = 6;
    private const int Beside = 2;
    private const int MostLooking = 4;
    private string _made = "";
    private SideView? _view;
    /// <summary>They go on as they were when somebody else comes or goes.</summary>
    private readonly Dictionary<string, Avatar> _avatars = [];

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
        // The first at the left, the second at the right, and so on, from the corners inwards. Those who look on come after them.
        var seats = playing.Concat(looking.Take(looking.Count > MostLooking ? MostLooking - 1 : MostLooking)).Select(w => ((Side Side, Person? Person)?)w).ToList();
        if (looking.Count > MostLooking) seats.Add(null);

        var sheet = new Canvas();
        var (panels, places) = (new List<SidePanel>(), new Dictionary<string, Point>());
        for (var i = 0; i < seats.Count; i++)
        {
            var (right, column, row, from) = (i % 2 == 1, i / 2 % Beside, i / 2 / Beside, i * (Px(Wide) + 2));
            var (x, up) = (Edge + column * Wide, Low + row * High);
            if (seats[i] is not var (side, person)) { Put(sheet, Name($"+{looking.Count - MostLooking + 1}"), from / scale, 0); panels.Add(new(-1, right, Px(x), Px(up), new(from, 0, Px(Wide), Px(High)), null, default)); continue; }
            Put(sheet, Label(side, person), from / scale, 0);
            panels.Add(new(side.Player, right, Px(x), Px(up), new(from, 0, Px(Wide), Px(High)), Stage.Faceless ? null : Act(console, side, person, right), new(0, 0, Px(Wide), Px(Tall))));
            places.TryAdd(side.Person, new(right ? 1920 - x - Wide / 2 : x + Wide / 2, 1080 - up - High + Tall * 0.4));
        }
        retro.Host.PlacePeople(places);
        return new(Picture(sheet, seats.Count * (Px(Wide) + 2), Px(High), scale), panels);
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

    /// <summary>The name below a character, and its number for a player.</summary>
    private static Grid Label(Side side, Person? p)
    {
        var name = p?.Name ?? side.Name;
        var all = Name(side.Player < 0 ? name : $"P{side.Player + 1} {name}");
        if (Stage.Faceless) all.Children.Add(new Border { Child = Faces.Draw(p?.Face ?? "", p?.Colour ?? 0, 64, name), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, High - Tall + 4) });
        return all;
    }

    private static Grid Name(string text)
    {
        var t = Ui.Label(text, 16, bold: true);
        (t.TextWrapping, t.TextTrimming, t.MaxWidth) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, Wide - 18);
        // Some of it lies over the picture where that is wide.
        var back = new Border { Background = Ground, CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 0, 6, 1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Child = t };
        return new Grid { Width = Wide, Height = High, Children = { back } };
    }

    private static readonly Brush Ground = Pieces.Solid(Color.FromArgb(0x90, 0x14, 0x16, 0x1C));
}

/// <summary>A small drawing of the controller of a console, 208 wide and 112 high, whose buttons can be lit.</summary>
internal static class PadSketch
{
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
