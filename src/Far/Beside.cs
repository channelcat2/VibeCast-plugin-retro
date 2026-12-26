using System.Collections.Concurrent;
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
/// <param name="Moves">How it comes and goes.</param>
/// <param name="Person">Whose place it is.</param>
internal sealed record SidePanel(int Player, bool Right, int X, int Up, Piece From, Avatar? Who, Piece At, Entrance? Moves = null, string Person = "");

/// <summary>How somebody comes up from below the edge, sinks a little while asleep, and goes down again. Told by the page, and read by the thread that draws.</summary>
internal sealed class Entrance(double from)
{
    private const double Up = 0.55, Down = 0.4, Nod = 1.4;
    public static double Now => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;

    private sealed record Way(double Since, double From, double To, double Takes);
    private volatile Way _way = new(from, 1, 0, Up);

    public void Come() => Go(0, Up);
    public void Doze() => Go(Slump, Nod);
    public void Leave() => Go(1, Down);
    private void Go(double to, double takes) { if (_way.To != to) _way = new(Now, Below(Now), to, takes); }

    /// <summary>How far one nods down in the chair, which the name below does not follow.</summary>
    public const double Slump = 0.12;

    /// <summary>How far it is below its place: 1 is out of sight. A little less than 0 for a moment, when it jumps up.</summary>
    public double Below(double now)
    {
        var w = _way;
        var t = Math.Clamp((now - w.Since) / w.Takes, 0, 1);
        if (w.To == 1) t *= t;
        else if (w.Takes == Up) t = 1 + 2.2 * Math.Pow(t - 1, 3) + 1.2 * Math.Pow(t - 1, 2);
        else t = t * t * (3 - 2 * t);
        return w.From + (w.To - w.From) * t;
    }
}

/// <summary>The people of a shared game, ready for the thread that draws it: only pieces of one picture are put on the screen.</summary>
/// <param name="Gear">The console beside whoever runs the game, once it is made.</param>
/// <param name="With">How that one comes and goes.</param>
internal sealed record SideView(Words Sheet, IReadOnlyList<SidePanel> Panels, Gear? Gear = null, Entrance? With = null);

/// <summary>Draws the people of a shared game, small in the lower corners, each as their character who plays with the controller of the console, and tells VibeCast where their faces are.</summary>
internal sealed class Crowd(Retro retro)
{
    // Two beside each other fit into the black at the side of a 4:3 picture.
    private const double Wide = 106, Tall = 108, High = 134, Edge = 12, Low = 6;
    /// <summary>From one to the next, where no console stands between them.</summary>
    private const double Apart = 120;
    private const int Beside = 2;
    private const int MostLooking = 4;
    // The console stands beside its owner, to the middle of the screen, on the ground on which their chair is.
    public const double GearWide = 78;
    private const double GearAside = 161, GearUp = 27;
    private string _made = "";
    private SideView? _view;
    /// <summary>They go on as they were when somebody else comes or goes.</summary>
    private readonly Dictionary<string, Avatar> _avatars = [];

    /// <summary>Somebody at the edge, who stays there for a moment after they left the game, and for as long as the party keeps their place.</summary>
    private sealed class Guest(Side side, Entrance moves)
    {
        public Side Side = side;
        public readonly Entrance Moves = moves;
        public long GoneAt, WavedAt, BackAt; // 0 while they are there.
        public bool Asleep, Sinks;
    }
    private readonly Dictionary<Side, Guest> _guests = [];
    // Most connections are back in a moment, and whoever left on purpose is known by the server right away.
    private const int LostMs = 3500, KnownMs = 700, ReturnMs = 20000, WaveMs = 1500, SinkMs = 450;
    private const string Wave = "\U0001F44B";

    /// <summary>Who is there now, and who is still on the way out.</summary>
    private List<Guest> Follow(IReadOnlyList<Side> people)
    {
        var (now, first) = (Environment.TickCount64, _guests.Count == 0);
        var server = retro.Host.Server;
        // Somebody whose controller got another number is the same person, not one who comes and goes.
        foreach (var g in _guests.Values.Where(g => !people.Contains(g.Side)).ToList())
        {
            if (people.FirstOrDefault(p => p.Person == g.Side.Person && !_guests.ContainsKey(p)) is not { } other) continue;
            _guests.Remove(g.Side);
            g.Side = other;
            _guests[other] = g;
        }
        foreach (var s in people)
        {
            if (!_guests.TryGetValue(s, out var g))
            {
                _guests[s] = new(s, new(Entrance.Now + (first ? 0.12 * _guests.Count : 0)));
                if (!first) Tell(s.Person, a => a.Feel(Wave));
                continue;
            }
            if (g.GoneAt == 0) continue;
            (g.GoneAt, g.WavedAt, g.BackAt, g.Asleep, g.Sinks) = (0, 0, 0, false, false); // The character wakes up by itself.
            g.Moves.Come();
        }
        foreach (var g in _guests.Values.Where(g => !people.Contains(g.Side)).ToList())
        {
            if (g.GoneAt == 0) g.GoneAt = now;
            var gone = now - g.GoneAt;
            var member = server.Party?.Members.Contains(g.Side.Person) == true;
            var lost = member && server.People.FirstOrDefault(p => p.Id == g.Side.Person) is { Online: false };
            if (lost && g.WavedAt == 0)
            {
                g.BackAt = 0;
                if (gone < LostMs || g.Asleep) continue;
                g.Asleep = true;
                g.Moves.Doze();
            }
            else if (g.Asleep && !g.Sinks && member && people.All(p => p.Person != g.Side.Person) && (g.BackAt == 0 || now - g.BackAt < ReturnMs))
            {
                if (g.BackAt == 0) g.BackAt = now; // They are back, and soon in the game again.
            }
            else if (g.Asleep && !g.Sinks || people.Any(p => p.Person == g.Side.Person)) { (g.Sinks, g.WavedAt) = (true, now - WaveMs); g.Moves.Leave(); }
            else if (g.WavedAt == 0)
            {
                if (gone < KnownMs) continue;
                g.WavedAt = now;
                Tell(g.Side.Person, a => { a.Act = AvatarAct.Idle; a.Feel(Wave); });
            }
            else if (!g.Sinks && now - g.WavedAt >= WaveMs) { g.Sinks = true; g.Moves.Leave(); }
            else if (g.Sinks && now - g.WavedAt >= WaveMs + SinkMs) _guests.Remove(g.Side);
        }
        return [.. _guests.Values];
    }

    private void Tell(string person, Action<Avatar> what) { if (_avatars.TryGetValue(person, out var a)) lock (a) what(a); }

    /// <summary>The same as before while nothing has changed. Null when there is nobody to show.</summary>
    /// <param name="runs">The person on whose PC the game runs. Null when nobody knows.</param>
    /// <param name="passing">It is shown large how the game goes over, so nothing has to be thrown here.</param>
    public SideView? Of(FrameworkElement at, GameSystem console, IReadOnlyList<Side>? people, string? runs = null, bool passing = false)
    {
        if (people is not { Count: > 0 } || !retro.Settings.Beside || at.ActualHeight <= 0) { Gone(); return null; }
        var scale = PlayScreen.ScaleOf(at);
        var who = Follow(people).Select(g => (Guest: g, g.Side, Person: retro.Host.Server.People.FirstOrDefault(p => p.Id == g.Side.Person))).ToList();
        var now = $"{console.Id} {scale:0.0000} " + string.Join('|', who.Select(w => $"{w.Side} {w.Guest.Asleep} {w.Guest.WavedAt > 0} {w.Person?.Name} {w.Person?.Face} {w.Person?.Colour} {w.Person?.Avatar}")) + Stage.Faceless + $" {runs} {runs is not null && Ready(console)}";
        if (now == _made) return _view;
        _made = now;
        var view = Make(console, scale, who, runs);
        return _view = Stage.Faceless || runs is null || !Ready(console) ? view : Give(view, console, at.ActualWidth * scale, scale, runs, passing);
    }

    private Gear? _gear;
    private Task<bool>? _ready;
    private bool Ready(GameSystem console) => (_ready ??= Room.ShowpiecePainter.Ready(console.Id)) is { IsCompletedSuccessfully: true, Result: true };

    /// <summary>What the party played on last, for the next game, which has a page of its own.</summary>
    private static (Gear Gear, double Wide, long At)? _last;
    private const int Remembered = 10 * 60_000;

    /// <summary>Where each of them sits, in the order of the panels, for finding whoever runs the game.</summary>
    private readonly List<(string Person, SidePanel At)> _seats = [];
    private Spot SpotOf(SidePanel p, double wide, double scale)
    {
        var x = p.X + GearAside * scale;
        return new((float)(p.Right ? wide - x : x), (float)(p.Up + GearUp * scale), (float)(GearWide * scale));
    }

    /// <summary>The console beside whoever runs the game, on its way from where it was.</summary>
    private SideView Give(SideView view, GameSystem console, double wide, double scale, string runs, bool passing)
    {
        if (_seats.Find(s => s.Person == runs) is not { Person: not null } seat) return view;
        var (spot, now) = (SpotOf(seat.At, wide, scale), Entrance.Now);
        if (_gear is not { } old)
        {
            // The first of this game: another console takes the place of the last one, and the same one was there all along.
            var last = _last is { } l && Environment.TickCount64 - l.At < Remembered && l.Wide == wide ? l.Gear : null;
            // Whoever has it comes up first.
            var since = now + 0.7;
            _gear = last is null ? new(console.Id, runs, spot, null, null, since) : last.Console != console.Id ? new(console.Id, runs, spot, last.At, last.Console, since)
                : new(console.Id, runs, spot, last.At, null, last.Owner == runs ? Gear.Long : since);
        }
        else if (old.Owner != runs || old.At != spot)
            // In another size of the screen everything is somewhere else at once.
            _gear = new(console.Id, runs, spot, old.At, null, passing || old.At.Size != spot.Size ? Gear.Long : now);
        _last = (_gear, wide, Environment.TickCount64);
        return view with { Gear = _gear, With = seat.At.Moves };
    }

    public void Gone()
    {
        _guests.Clear();
        if (_gear is not null && _last is { } l) _last = l with { At = Environment.TickCount64 };
        _gear = null;
        if (_made == "") return;
        (_made, _view) = ("", null);
        retro.Host.PlacePeople(null);
    }

    /// <summary>
    /// Who sits where: the first at the left, the second at the right, and so on, from the corners inwards and then upwards. With a console everybody sits
    /// at the edge and has room for it beside them, so nobody moves when somebody else gets it.
    /// </summary>
    internal static (bool Right, int Column, int Row)[] Places(int count, bool console)
    {
        var beside = console ? 1 : Beside;
        return [.. Enumerable.Range(0, count).Select(i => (i % 2 == 1, i / 2 % beside, i / 2 / beside))];
    }

    /// <summary>At which side somebody sits, and how far up. Null when they have no place here.</summary>
    public (bool Right, int Up)? Seat(string person) => _seats.Find(s => s.Person == person) is { Person: not null } seat ? (seat.At.Right, seat.At.Up) : null;

    private SideView Make(GameSystem console, double scale, List<(Guest Guest, Side Side, Person? Person)> who, string? runs)
    {
        int Px(double v) => (int)Math.Round(v * scale);
        var playing = who.Where(w => w.Side.Player >= 0).OrderBy(w => w.Side.Player).ToList();
        var looking = who.Where(w => w.Side.Player < 0).ToList();
        // The first at the left, the second at the right, and so on, from the corners inwards. Those who look on come after them.
        var seats = playing.Concat(looking.Take(looking.Count > MostLooking ? MostLooking - 1 : MostLooking)).Select(w => ((Guest Guest, Side Side, Person? Person)?)w).ToList();
        if (looking.Count > MostLooking) seats.Add(null);

        var sheet = new Canvas();
        var (panels, places) = (new List<SidePanel>(), new Dictionary<string, Point>());
        _seats.Clear();
        var chairs = Places(seats.Count, !Stage.Faceless && Room.Kit.All.ContainsKey(console.Id));
        for (var i = 0; i < seats.Count; i++)
        {
            var ((right, column, row), from) = (chairs[i], i * (Px(Wide) + 2));
            var (x, up) = (Edge + column * Apart, Low + row * High);
            if (seats[i] is not var (guest, side, person)) { Put(sheet, Name($"+{looking.Count - MostLooking + 1}"), from / scale, 0); panels.Add(new(-1, right, Px(x), Px(up), new(from, 0, Px(Wide), Px(High)), null, default)); continue; }
            Put(sheet, Label(side, person), from / scale, 0);
            panels.Add(new(side.Player, right, Px(x), Px(up), new(from, 0, Px(Wide), Px(High)), Stage.Faceless ? null : Act(console, guest, person, right), new(0, 0, Px(Wide), Px(Tall)), guest.Moves, side.Person));
            _seats.Add((side.Person, panels[^1]));
            places.TryAdd(side.Person, new(right ? 1920 - x - Wide / 2 : x + Wide / 2, 1080 - up - High + Tall * 0.4));
        }
        retro.Host.PlacePeople(places);
        return new(Picture(sheet, seats.Count * (Px(Wide) + 2), Px(High), scale), panels);
    }

    private Avatar Act(GameSystem console, Guest guest, Person? p, bool right)
    {
        var side = guest.Side;
        var id = Avatar.IdOf(p?.Avatar, p?.Face ?? "");
        if (!_avatars.TryGetValue(side.Person, out var a) || a.Id != id) { _avatars[side.Person] = a = new(id, p?.Colour ?? 0); a.StandFor(side.Person); }
        lock (a)
        {
            a.Colour = p?.Colour ?? 0;
            (a.Act, a.Pad, a.Screen) = (guest.Asleep ? AvatarAct.Away : guest.WavedAt > 0 ? AvatarAct.Idle : side.Player < 0 ? AvatarAct.Watch : AvatarAct.Play, PadSketch.InHand(console), new(right ? -0.7f : 0.7f, 0.05f));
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

/// <summary>The shape of the controller of a console, 208 wide and 112 high, from which the one in the hands of a character is made.</summary>
internal static class PadSketch
{
    /// <param name="Knob">The top of a stick, which moves. It is the button that is pressed with that stick.</param>
    public sealed record Part(Button Button, Geometry Shape, Color Colour, bool Knob = false);

    private static readonly Color Plain = Look.Rgb(0xE8EAF0);
    private static readonly ConcurrentDictionary<string, List<Part>> Made = [];

    public static IReadOnlyList<Part> Of(GameSystem console)
    {
        if (Made.TryGetValue(console.Id, out var made)) return made;
        var all = new List<Part>();
        var cross = console.Sticks ? new Point(44, 50) : new Point(46, 62);
        var face = console.Sticks ? new Point(164, 50) : new Point(162, 62);
        void Add(Button b, Geometry shape, Color? colour = null) { if (console.Has(b)) { shape.Freeze(); all.Add(new(b, shape, colour ?? Plain)); } }
        void Round(Button b, double x, double y, Color? colour = null, double r = 10.5) => Add(b, new EllipseGeometry(new Point(x, y), r, r), colour);
        static Geometry Bar(double x, double y, double w, double h, double round) => new RectangleGeometry(new Rect(x, y, w, h), round, round);

        const double thick = 15, arm = 14.5;
        Add(Button.Up, Bar(cross.X - thick / 2, cross.Y - thick / 2 - arm, thick, arm, 3));
        Add(Button.Down, Bar(cross.X - thick / 2, cross.Y + thick / 2, thick, arm, 3));
        Add(Button.Left, Bar(cross.X - thick / 2 - arm, cross.Y - thick / 2, arm, thick, 3));
        Add(Button.Right, Bar(cross.X + thick / 2, cross.Y - thick / 2, arm, thick, 3));

        var (green, red, blue, yellow) = (Look.Rgb(0x3FC46B), Look.Rgb(0xF0504A), Look.Rgb(0x4F8DF5), Look.Rgb(0xF7C32E));
        var shoulders = true;
        switch (console.Id)
        {
            case "arcade": // Two rows of three.
                Round(Button.Y, 141, 48, red, 9); Round(Button.X, 164, 43, yellow, 9); Round(Button.L, 187, 43, blue, 9);
                Round(Button.B, 141, 72, red, 9); Round(Button.A, 164, 67, yellow, 9); Round(Button.R, 187, 67, blue, 9);
                Add(Button.L2, Bar(14, 1, 32, 15, 7)); Add(Button.R2, Bar(162, 1, 32, 15, 7));
                shoulders = false;
                break;
            default:
                if (console.Has(Button.X))
                {
                    Round(Button.X, face.X, face.Y - 19, green); Round(Button.A, face.X + 19, face.Y, red); Round(Button.B, face.X, face.Y + 19, blue); Round(Button.Y, face.X - 19, face.Y, yellow);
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
        if (console.Has(Button.Select)) { Add(Button.Select, Bar(82, small, 19, 9, 4.5)); Add(Button.Start, Bar(107, small, 19, 9, 4.5)); }
        else Add(Button.Start, Bar(94, small, 20, 10, 5));
        if (console.Sticks)
        {
            void Stick(Button b, double x) { var g = new EllipseGeometry(new Point(x, 86), 10, 10); g.Freeze(); all.Add(new(b, g, Plain, Knob: true)); }
            Stick(Button.L3, console.Id == "arcade" ? 104 : 79);
            if (console.Id != "arcade") Stick(Button.R3, 129);
        }
        return Made[console.Id] = all;
    }

    private static readonly ConcurrentDictionary<string, Lazy<AvatarPad>> Held = [];

    /// <summary>The same controller for the hands of a character, in the colours it had.</summary>
    public static AvatarPad InHand(GameSystem console) => Held.GetOrAdd(console.Id, _ => new(() => Drawn.Contains(console.Id) ? Exact(console) : Simple(console))).Value;

    /// <summary>Makes it away from the screen, before anybody takes it in their hands.</summary>
    public static Task Ahead(GameSystem console) => Task.Run(() => AvatarPainter.Warm("", InHand(console)));

    private static AvatarPad Simple(GameSystem console)
    {
        var body = console.Id switch
        {
            "nes" => 0xB4B1AAu, "gb" or "gbc" => 0xC2BFB6u, "gba" => 0x6A5FB8u, "sms" or "gg" => 0x30323Au, "arcade" => 0x5A3B78u, _ => 0x3A3E49u,
        };
        var light = (body >> 8 & 255) > 0x90;
        // Sticks come first, for a character has only so many buttons in its hands.
        return new(Outline(console), Look.Rgb(body), [.. Of(console).OrderByDescending(p => p.Knob).Select(p => new AvatarButton((int)p.Button, p.Shape, p.Colour == Plain && light ? Look.Rgb(0x34363F) : p.Colour, p.Knob, p.Button == Button.R3 && p.Knob, p.Shape.Bounds.Top < 10))]);
    }

    /// <summary>Those that are held in the shape of <see cref="PadPlan"/>. The others are too flat or too tall for hands, and have the simpler ones above.</summary>
    internal static readonly HashSet<string> Drawn = ["snes", "genesis", "psx", "ps2", "ps3", "n64", "gc", "xbox", "x360", "dc", "wii", WiiU.Id];

    /// <summary>In the very shape it has on the page for assigning buttons, with keys that are a little larger, for they are small in such hands. The remote of the Wii is held sideways.</summary>
    private static AvatarPad Exact(GameSystem console)
    {
        var plan = PadPlan.Of(console);
        var (line, body) = plan.Shape!.Value;
        static Geometry By(Geometry g, Matrix m) { var made = Geometry.Combine(g, Geometry.Empty, GeometryCombineMode.Union, new MatrixTransform(m)); made.Freeze(); return made; }
        static Point Middle(Geometry g) => new(g.Bounds.X + g.Bounds.Width / 2, g.Bounds.Y + g.Bounds.Height / 2);
        // The tall one would reach into a face.
        var (press, turn) = (Matrix.Identity, Matrix.Identity);
        if (console.Id == "dc") press.Scale(1, 0.80);
        if (console.Id == "wii") turn.RotateAt(-90, PadPlan.Remote.X + PadPlan.Remote.Width / 2, PadPlan.Remote.Y + PadPlan.Remote.Height / 2);
        Geometry Placed(Geometry g, double grown)
        {
            var (from, to) = (Middle(g), press.Transform(Middle(g)));
            var m = Matrix.Identity;
            m.ScaleAt(grown, grown, from.X, from.Y);
            m.Translate(to.X - from.X, to.Y - from.Y);
            m.Append(turn);
            return By(g, m);
        }
        // On a dark one they are a little lighter than they are, to be seen at all.
        var dark = body.R + body.G + body.B < 0x130;
        Color Seen(Color c) => dark && c.R + c.G + c.B < 0x130 ? Color.FromRgb((byte)(c.R + 70), (byte)(c.G + 70), (byte)(c.B + 74)) : c;
        var (parts, sticks) = (plan.Parts, plan.Sticks);
        if (console.Id == "wii") (line, parts, sticks) = (new RectangleGeometry(PadPlan.Remote, 22, 22), [.. parts.Where(p => !p.Behind && PadPlan.Remote.Contains(p.Shape.Bounds))], []);
        var keys = sticks.Select(s => new AvatarButton((int)(s.Other ? Button.R3 : Button.L3), Placed(new EllipseGeometry(s.Middle, s.Size, s.Size), 1), Seen(s.Colour), Knob: true, s.Other)).ToList();
        for (var i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            var shape = p.Shape;
            // Of two behind it, one before the other, only what is seen of the farther one.
            if (p.Behind) foreach (var over in parts.Skip(i + 1).Where(o => o.Behind)) shape = Geometry.Combine(shape, over.Shape, GeometryCombineMode.Exclude, null);
            keys.Add(new((int)p.Button, Placed(shape, p.Behind || p.Arm ? 1 : 1.15), Seen(p.Colour), Shoulder: p.Behind));
        }
        return new(By(line, press * turn), body, keys);
    }

    /// <summary>The body, by which one tells whose controller it is.</summary>
    private static Geometry Outline(GameSystem console) => console.Id switch
    {
        "nes" or "sms" or "arcade" => new RectangleGeometry(new Rect(4, 16, 200, 90), 7, 7),
        "gb" or "gbc" or "gba" or "gg" => new RectangleGeometry(new Rect(3, 15, 202, 92), 30, 30),
        _ => new CombinedGeometry(GeometryCombineMode.Union, new RectangleGeometry(new Rect(46, 20, 116, 72), 14, 14),
            new CombinedGeometry(GeometryCombineMode.Union, new EllipseGeometry(new Point(48, 62), 45, 45), new EllipseGeometry(new Point(160, 62), 45, 45))),
    };
}
