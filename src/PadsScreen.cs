using VibeCast.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace VibeCast.Retro;

/// <summary>A controller, drawn, with the letters that a console has on its buttons. They light up.</summary>
internal sealed class PadDrawing : Canvas
{
    private readonly Dictionary<Button, (Shape Shape, Brush Calm)> _buttons = [];
    private static readonly Brush Body = Pieces.Slope(Color.FromRgb(0xD9, 0xDA, 0xE0), Color.FromRgb(0xA9, 0xAA, 0xB6), 90), Dark = Pieces.Solid(Color.FromRgb(0x4A, 0x4B, 0x57)), Well = Pieces.Solid(Color.FromRgb(0x8E, 0x8F, 0x9E));

    private readonly Func<Button, string?> _letter;

    public PadDrawing(GameSystem? console)
    {
        _letter = b => (console ?? GameSystem.Snes).Buttons.GetValueOrDefault(b);
        (Width, Height) = (760, 380);
        // Shoulders first, for they lie behind, and the triggers behind those.
        if (_letter(Button.L2) is not null) Put(Button.L2, new Rectangle { Width = 130, Height = 60, RadiusX = 26, RadiusY = 26 }, 115, -26, Pieces.Solid(Color.FromRgb(0x5E, 0x5F, 0x6E)), "L2", 0, -14, Colors.White);
        if (_letter(Button.R2) is not null) Put(Button.R2, new Rectangle { Width = 130, Height = 60, RadiusX = 26, RadiusY = 26 }, 515, -26, Pieces.Solid(Color.FromRgb(0x5E, 0x5F, 0x6E)), "R2", 0, -14, Colors.White);
        Put(Button.L, new Rectangle { Width = 190, Height = 60, RadiusX = 28, RadiusY = 28 }, 85, 12, Pieces.Solid(Color.FromRgb(0x7C, 0x7D, 0x8C)), "L", 0, -17, Colors.White);
        Put(Button.R, new Rectangle { Width = 190, Height = 60, RadiusX = 28, RadiusY = 28 }, 485, 12, Pieces.Solid(Color.FromRgb(0x7C, 0x7D, 0x8C)), "R", 0, -17, Colors.White);
        Add(new Path { Data = Geometry.Parse("M180 45H580A155 155 0 1 1 488 325H272A155 155 0 1 1 180 45Z"), Fill = Body }, 0, 0);
        Add(new Ellipse { Width = 220, Height = 220, Fill = Well, Opacity = 0.35 }, 470, 90);
        Add(new Rectangle { Width = 62, Height = 62, Fill = Dark }, 149, 169);
        const string up = "M4 64V10A8 8 0 0 1 12 2H50A8 8 0 0 1 58 10V64Z";
        Put(Button.Up, new Path { Data = Geometry.Parse(up) }, 149, 107, Dark);
        Put(Button.Down, new Path { Data = Geometry.Parse(up), RenderTransform = new RotateTransform(180, 31, 32) }, 149, 229, Dark);
        Put(Button.Left, new Path { Data = Geometry.Parse(up), RenderTransform = new RotateTransform(-90, 31, 31) }, 87, 169, Dark);
        Put(Button.Right, new Path { Data = Geometry.Parse(up), RenderTransform = new RotateTransform(90, 31, 31) }, 211, 169, Dark);
        Add(new Ellipse { Width = 26, Height = 26, Fill = Pieces.Solid(Color.FromRgb(0x3A, 0x3B, 0x45)) }, 167, 187);
        if (_letter(Button.L3) is not null) Put(Button.L3, new Ellipse { Width = 66, Height = 66 }, 240, 254, Dark, "L3");
        if (_letter(Button.R3) is not null) Put(Button.R3, new Ellipse { Width = 66, Height = 66 }, 454, 254, Dark, "R3");
        foreach (var (b, x) in new[] { (Button.Select, 300.0), (Button.Start, 385.0) })
        {
            Put(b, new Rectangle { Width = 64, Height = 20, RadiusX = 10, RadiusY = 10, RenderTransform = new RotateTransform(-38, 32, 10) }, x, 205, Dark);
            if (_letter(b) is not { } word) continue;
            var t = Pieces.OneLine(word.ToUpperInvariant(), 15, Pieces.Solid(Color.FromRgb(0x5A, 0x5B, 0x68)), true);
            Add(t, x + 2, 246);
        }
        Put(Button.X, Round(), 545, 98, Pieces.Solid(Color.FromRgb(0x3E, 0x6F, 0xD0)), "X");
        Put(Button.Y, Round(), 479, 166, Pieces.Solid(Color.FromRgb(0x2E, 0x9A, 0x55)), "Y");
        Put(Button.A, Round(), 611, 166, Pieces.Solid(Color.FromRgb(0xD6, 0x3C, 0x3C)), "A");
        Put(Button.B, Round(), 545, 234, Pieces.Solid(Color.FromRgb(0xE0, 0xB0, 0x2A)), "B");
    }

    private static Ellipse Round() => new() { Width = 70, Height = 70 };
    private void Add(UIElement e, double x, double y) { SetLeft(e, x); SetTop(e, y); Children.Add(e); }

    private void Put(Button b, Shape s, double x, double y, Brush calm, string? letter = null, double dx = 0, double dy = 0, Color? ink = null)
    {
        // A button that this console never had is only a dent.
        if (_letter(b) is not { } own) { (s.Fill, s.Opacity) = (Well, 0.6); Add(s, x, y); return; }
        s.Fill = calm;
        _buttons[b] = (s, calm);
        Add(s, x, y);
        if (letter is null) return;
        letter = own;
        var t = Pieces.OneLine(letter, b is Button.L or Button.R or Button.L2 or Button.R2 or Button.L3 or Button.R3 ? 22 : 28, Pieces.Solid(ink ?? Colors.White), true);
        t.IsHitTestVisible = false;
        t.Measure(new Size(200, 200));
        Add(t, x + (s.Width - t.DesiredSize.Width) / 2 + dx, y + (s.Height - t.DesiredSize.Height) / 2 - 2 + dy);
    }

    /// <summary>Lights the buttons that are held, and the one that is asked for.</summary>
    public void Light(int held, Button? asked = null, bool bright = true)
    {
        foreach (var (b, (s, calm)) in _buttons)
        {
            var on = (held & (1 << (int)b)) != 0;
            var ask = b == asked;
            s.Fill = on || ask && bright ? Ui.Accent : calm;
            (s.Stroke, s.StrokeThickness) = on || ask ? (Brushes.White, 5) : (null, 0);
        }
    }
}

/// <summary>The controllers: how many there are, whose each one is, and what its buttons do.</summary>
internal sealed class PadsScreen : Screen
{
    private static readonly (Button Button, string Place)[] Places =
        [(Button.B, ", the lowest"), (Button.A, ", at the right"), (Button.Y, ", at the left"), (Button.X, ", at the top"), (Button.L, ", left shoulder"), (Button.R, ", right shoulder"), (Button.L2, ", left trigger"), (Button.R2, ", right trigger"), (Button.L3, ", left stick pressed in"), (Button.R3, ", right stick pressed in"), (Button.Start, ""), (Button.Select, ""), (Button.Up, ""), (Button.Down, ""), (Button.Left, ""), (Button.Right, "")];
    /// <summary>The console whose buttons are shown and bound, or null for what goes for all of them.</summary>
    private GameSystem? _console;
    private readonly string? _before;
    private (Button Button, string Letter, string Name)[] _order = [];

    private readonly Retro _retro;
    private readonly MenuList _list = new(92, 25) { Width = 700 };
    private PadDrawing _drawing = new(null);
    private readonly Viewbox _picture = new() { Height = 380, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _title = Ui.Label("", 36, bold: true), _hint = Ui.Label("", 23, Ui.Dim, maxWidth: 760), _count = Ui.Label("", 27, Ui.Dim);
    private readonly TextBlock _keys = Ui.Label("", 20, Ui.Dim, maxWidth: 760);
    private readonly WrapPanel _legend = new() { Width = 760, Margin = new Thickness(0, 20, 0, 0) };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(25) };
    private readonly Border _own = new() { Width = 210, Margin = new Thickness(0, 0, 30, 0), VerticalAlignment = VerticalAlignment.Top };
    private PadPicture? _ownPicture;
    private PadStyle _ownStyle;
    private Binding? _binding;
    private long _since;

    public PadsScreen(Retro retro, GameSystem? console = null)
    {
        _retro = retro;
        _before = retro.Pads.For;
        Background = Ui.Background;
        var left = Ui.Stack(Ui.Label("Controllers", 50, bold: true), _count.Margin(0, 6, 0, 26));
        left.Children.Add(_list);
        left.Margin = new Thickness(90, 80, 0, 0);
        left.HorizontalAlignment = HorizontalAlignment.Left;
        Children.Add(left);
        DockPanel.SetDock(_own, Dock.Left);
        var about = new DockPanel { Margin = new Thickness(0, 34, 0, 0), Children = { _own, Ui.Stack(_title, _hint.Margin(0, 10, 0, 0)) } };
        var right = Ui.Stack(_picture, about, _keys.Margin(0, 20, 0, 0), _legend);
        (right.VerticalAlignment, right.HorizontalAlignment, right.Margin) = (VerticalAlignment.Center, HorizontalAlignment.Right, new Thickness(0, 0, 100, 0));
        right.Width = 760;
        Children.Add(right);
        _list.Highlighted += _ => About();
        InHand.While(this, () => { if (_binding is null) About(); });
        _list.Chosen += i => { if (i.Then != Then.Stay) i.Do(); };
        _tick.Tick += (_, _) => Tick();
        _retro.Pads.Changed += Fill;
        Loaded += (_, _) => _tick.Start();
        Unloaded += (_, _) => _tick.Stop();
        Turn(console);
    }

    private void Turn(GameSystem? console)
    {
        _console = console;
        _retro.Pads.For = console?.Id;
        _order = [.. Places.Where(p => (console ?? GameSystem.Snes).Has(p.Button)).Select(p => (console ?? GameSystem.Snes).Buttons[p.Button] is var l ? (p.Button, l, l + p.Place) : default)];
        _picture.Child = _drawing = new PadDrawing(console);
        Fill();
    }

    public override void Close()
    {
        _tick.Stop();
        _retro.Pads.Changed -= Fill;
        _retro.Pads.For = _before;
        if (_binding is not null) _retro.Pads.Taken = false;
    }

    private Pad? Chosen => _list.Index < _retro.Pads.All.Count ? _retro.Pads.All[_list.Index] : null;

    private void Fill()
    {
        var all = _retro.Pads.All;
        if (_binding is { } b && !all.Contains(b.Pad)) End("The controller was disconnected.");
        _count.Text = all.Count switch { 0 => "None is connected", 1 => "1 is connected", var n => $"{n} are connected" } + (_console is { } c ? c.Players == 1 ? $". The {c.Name} is for one." : $". {c.Name} games take up to {c.Players}." : ".");
        var at = _list.Index;
        _list.Fill(all.Select(p => new MenuItem(p.Title, () => Menu(p))
        {
            Icon = MenuIcons.Pad, Value = () => $"Player {p.Player + 1}" + (p.Battery is { } c ? $" · {c} %" : ""),
        }).DefaultIfEmpty(new MenuItem("Connect a controller", () => { }, Then.Stay) { Icon = MenuIcons.Plus, Value = () => "" })
            .Append(new("Buttons for", () => { }, Then.Stay) { Icon = MenuIcons.Settings, Value = () => _console?.Name ?? "Every console", Adjust = Other })
            .Append(new("Menu in a game", () => { }, Then.Stay) { Icon = MenuIcons.Play, Value = () => MenuButton.Ways.FirstOrDefault(w => w.Id == _retro.Settings.MenuWith).Name ?? "", Adjust = Way }), Math.Min(at, Math.Max(1, all.Count) + 1));
        _list.Height = Math.Min(660, (Math.Max(1, all.Count) + 2) * 94);
        About();
    }

    /// <summary>Goes on to the next console, and past the last one back to all of them.</summary>
    private void Other(int way)
    {
        if (_binding is not null) return;
        List<GameSystem?> all = [null, .. GameSystem.All];
        Turn(all[(all.IndexOf(_console) + way + all.Count) % all.Count]);
    }

    private void Way(int way)
    {
        var at = Array.FindIndex(MenuButton.Ways, w => w.Id == _retro.Settings.MenuWith);
        _retro.Settings.MenuWith = MenuButton.Ways[(at + way + MenuButton.Ways.Length) % MenuButton.Ways.Length].Id;
        _retro.Settings.Save();
        About();
    }

    private void About()
    {
        if (_binding is not null) return;
        ShowOwn(null);
        _legend.Children.Clear();
        if (_list.Index == Math.Max(1, _retro.Pads.All.Count) + 1)
        {
            _title.Text = "Menu in a game";
            _hint.Text = _retro.Settings.MenuWith switch
            {
                MenuButton.Back => "Hold the small button left of the middle for a moment: View, Create, Share or −. A short press is Select, as always.",
                MenuButton.Trigger => "Press the left trigger. For consoles that have one themselves, hold Back.",
                MenuButton.Stick => "Press the right stick in. For consoles that have one themselves, hold Back.",
                _ => "Hold Start and Select together.",
            };
            _keys.Text = "Start and Select together and the Home button always work too, unless Windows opens something of its own with Home. On a keyboard it is Esc.";
            return;
        }
        if (_list.Index >= Math.Max(1, _retro.Pads.All.Count))
        {
            _title.Text = _console?.Name ?? "Every console";
            _hint.Text = _console is null
                ? "Left and Right show another console. What you bind here goes for all of them, except where a console has buttons of its own."
                : "Left and Right show another console. What you bind now is only for this one: go up to a controller and " + InHand.Say("press OK.")
                + (_console.Id == "n64" ? " The left stick is its stick, and the right one all four yellow C buttons." : _console.Sticks ? " Both sticks are its sticks, in games that know them. In the others the left one is the cross." : "");
            _keys.Text = "";
            Legend(_retro.Pads.All.FirstOrDefault());
            return;
        }
        if (Chosen is not { } p)
        {
            (_title.Text, _hint.Text, _keys.Text) = ("Any controller will do", "Plug it in with a cable, or pair it in the Bluetooth settings of Windows. Those of Xbox, PlayStation, Switch and most others are known.",
                "On a keyboard: arrows, Z is B, X is A, A is Y, S is X, Q and W are L and R, Enter is Start and Space is Select.");
            return;
        }
        ShowOwn(p);
        _title.Text = p.Title;
        _hint.Text = !p.Known && p.Bound.Count == 0 ? InHand.Say("This one is not known yet. Press OK and bind its buttons.") : InHand.Say("Press its buttons to try them. OK opens what can be changed.") + $"{(p.Battery is < 20 and var c ? $" Its battery is at {c} %." : "")}";
        _keys.Text = "";
        Legend(p);
    }

    /// <summary>The controller itself, beside what is said about it.</summary>
    private void ShowOwn(Pad? p)
    {
        _own.Visibility = p is { Known: true, Style: not PadStyle.Other } ? Visibility.Visible : Visibility.Collapsed;
        if (_own.Visibility != Visibility.Visible || _ownPicture is not null && _ownStyle == p!.Style) return;
        _own.Child = _ownPicture = new PadPicture(_ownStyle = p!.Style);
    }

    /// <summary>What each button is on this controller.</summary>
    private void Legend(Pad? p)
    {
        if (p is null) return;
        foreach (var o in _order.Where(o => o.Button is not (Button.Up or Button.Down or Button.Left or Button.Right)))
        {
            var what = Pieces.OneLine(p.Say(o.Button), 20, Ui.Dim);
            what.Margin = new Thickness(14, 0, 0, 0);
            var name = Pieces.OneLine(o.Letter, 20, bold: true);
            name.Width = 64;
            _legend.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Width = 380, Margin = new Thickness(0, 0, 0, 8), Children = { name, what } });
        }
    }

    private void Menu(Pad p) => _retro.Host.ShowMenu(() =>
    [
        new("Player", () => { }, Then.Stay) { Icon = MenuIcons.Person, Value = () => (p.Player + 1).ToString(), Adjust = way => _retro.Pads.Seat(p, (p.Player + way + 5) % 5), Help = "Left and Right. Whoever has that place now changes with this one." },
        new("Bind all buttons", () => Begin(p, _order.Select(o => o.Button))) { Icon = MenuIcons.Restart, Help = "Press each button once, as the drawing asks for it. " + (_console is null ? "For every console." : $"Only for the {_console.Name}.") },
        new("Bind one button", () => { }) { Icon = MenuIcons.Settings, Sub = () => _order.Select(o => new MenuItem(o.Name, () => Begin(p, [o.Button])) { Value = () => p.Say(o.Button) }) },
        new("Back to the usual", () => { _retro.Pads.Bind(p, null); About(); }) { Icon = MenuIcons.Check, Help = _console is null ? "Every button where it lies on the controller. For all controllers of this kind." : $"The {_console.Name} then has the same buttons as every console." },
        new("Another controller?", () => _retro.Host.ShowSettings("Controllers"), Then.Leave) { Icon = MenuIcons.Pad, Value = () => PadPicture.NameOf(p.Style), Help = "An 8BitDo adapter doesn't say what is paired with it. Say which one it is, and its picture and button names are shown." },
    ], p.Title, new MenuCard(p.Title, $"Player {p.Player + 1}", Mark: s => MenuIcons.Draw(MenuIcons.Pad, s, Brushes.White), Fill: Pieces.Solid(Pieces.PlayerColour(p.Player))));

    // ---- Binding ----

    private void Begin(Pad pad, IEnumerable<Button> buttons)
    {
        _binding = new Binding(pad, buttons);
        _retro.Pads.Taken = true;
        _since = Environment.TickCount64;
        Ask();
    }

    private void Ask()
    {
        _legend.Children.Clear();
        if (_binding is not { Asked: { } b } now) return;
        _title.Text = $"Press the button for {_order.First(o => o.Button == b).Name}";
        _hint.Text = now.Left > 1 ? $"{now.Left} to go. Without a press for 8 seconds, it stays as it is." : "Without a press for 8 seconds, it stays as it is.";
        _keys.Text = "Back or Esc on a remote or keyboard ends it, and changes nothing.";
    }

    private void End(string? why)
    {
        _binding = null;
        _retro.Pads.Taken = false;
        About();
        if (why is not null) _hint.Text = why;
    }

    private void Tick()
    {
        if (_binding is not { } b)
        {
            var held = 0;
            var lit = 0u;
            if (Chosen is { } p) _retro.Pads.Read(_ => (held, lit) = (p.Buttons, p.Lit));
            _drawing.Light(held);
            _ownPicture?.Light(lit);
            return;
        }
        var went = false;
        _retro.Pads.Read(_ => went = b.Look(b.Pad.Inputs.Where(b.Pad.Holds).ToHashSet()));
        if (!went && Environment.TickCount64 - _since > 8000) { b.Skip(); went = true; }
        if (went) { Sounds.Play(Cue.Select); _since = Environment.TickCount64; Ask(); }
        _drawing.Light(0, b.Asked, (Environment.TickCount64 - _since) / 400 % 2 == 0);
        if (b.Asked is not null) return;
        _retro.Pads.Bind(b.Pad, b.Bound);
        End("Bound. Press its buttons to try them.");
    }

    public override bool OnNav(Nav key)
    {
        if (_binding is not null)
        {
            if (key is Nav.Back) End("Nothing was changed.");
            return true;
        }
        return _list.OnNav(key) || key is Nav.Up or Nav.Down or Nav.Left or Nav.Right;
    }

    public override bool OnEscape()
    {
        if (_binding is null) return false;
        End("Nothing was changed.");
        return true;
    }
}

/// <summary>Asks for one button after the other. What was held before only counts once it was let go.</summary>
internal sealed class Binding(Pad pad, IEnumerable<Button> buttons)
{
    private readonly Queue<Button> _ask = new(buttons);
    private HashSet<int>? _held;

    public Pad Pad => pad;
    public Dictionary<Button, int[]> Bound { get; } = Enum.GetValues<Button>().Where(b => pad.InputsOf(b).Length > 0).ToDictionary(b => b, b => pad.InputsOf(b));
    public Button? Asked => _ask.Count > 0 ? _ask.Peek() : null;
    public int Left => _ask.Count;

    /// <summary>Takes what is held now. True when that was the answer.</summary>
    public bool Look(HashSet<int> held)
    {
        if (_held is null) { _held = held; return false; }
        var pressed = held.Where(i => !_held.Contains(i)).ToList();
        _held = held;
        if (pressed.Count == 0 || Asked is not { } b) return false;
        var to = pressed[0];
        // On the cross, the stick goes on to do the same, and the other way round.
        int[] both = b switch { Button.Up => [Pad.Up, Pad.StickUp], Button.Down => [Pad.Down, Pad.StickDown], Button.Left => [Pad.Left, Pad.StickLeft], Button.Right => [Pad.Right, Pad.StickRight], _ => [] };
        // What it did before goes to the button that had it, or one press would do two things.
        var before = Bound.GetValueOrDefault(b, []);
        foreach (var other in Bound.Where(o => o.Key != b && o.Value.Contains(to)).Select(o => o.Key).ToList()) Bound[other] = before.Contains(to) ? [] : before;
        Bound[b] = both.Contains(to) ? both : [to];
        _ask.Dequeue();
        return true;
    }

    public void Skip() { if (_ask.Count > 0) _ask.Dequeue(); }
}
