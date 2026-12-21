using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace VibeCast.Retro;

/// <summary>A SNES controller, drawn. Its buttons light up.</summary>
internal sealed class PadDrawing : Canvas
{
    private readonly Dictionary<Button, (Shape Shape, Brush Calm)> _buttons = [];
    private static readonly Brush Body = Pieces.Slope(Color.FromRgb(0xD9, 0xDA, 0xE0), Color.FromRgb(0xA9, 0xAA, 0xB6), 90), Dark = Pieces.Solid(Color.FromRgb(0x4A, 0x4B, 0x57)), Well = Pieces.Solid(Color.FromRgb(0x8E, 0x8F, 0x9E));

    public PadDrawing()
    {
        (Width, Height) = (760, 380);
        // Shoulders first, for they lie behind.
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
        foreach (var (b, x) in new[] { (Button.Select, 300.0), (Button.Start, 385.0) })
        {
            Put(b, new Rectangle { Width = 64, Height = 20, RadiusX = 10, RadiusY = 10, RenderTransform = new RotateTransform(-38, 32, 10) }, x, 205, Dark);
            var t = Pieces.OneLine(b.ToString().ToUpperInvariant(), 15, Pieces.Solid(Color.FromRgb(0x5A, 0x5B, 0x68)), true);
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
        s.Fill = calm;
        _buttons[b] = (s, calm);
        Add(s, x, y);
        if (letter is null) return;
        var t = Pieces.OneLine(letter, b is Button.L or Button.R ? 22 : 28, Pieces.Solid(ink ?? Colors.White), true);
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
    private static readonly (Button Button, string Name)[] Order =
        [(Button.B, "B, the lowest"), (Button.A, "A, at the right"), (Button.Y, "Y, at the left"), (Button.X, "X, at the top"), (Button.L, "L"), (Button.R, "R"), (Button.Start, "Start"), (Button.Select, "Select"), (Button.Up, "Up"), (Button.Down, "Down"), (Button.Left, "Left"), (Button.Right, "Right")];

    private readonly Retro _retro;
    private readonly MenuList _list = new(92, 25) { Width = 700 };
    private readonly PadDrawing _drawing = new();
    private readonly TextBlock _title = Ui.Label("", 36, bold: true), _hint = Ui.Label("", 23, Ui.Dim, maxWidth: 760), _count = Ui.Label("", 27, Ui.Dim);
    private readonly TextBlock _keys = Ui.Label("", 20, Ui.Dim, maxWidth: 760);
    private readonly WrapPanel _legend = new() { Width = 760, Margin = new Thickness(0, 20, 0, 0) };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(25) };
    private Binding? _binding;
    private long _since;

    public PadsScreen(Retro retro)
    {
        _retro = retro;
        Background = Ui.Background;
        var left = Ui.Stack(Ui.Label("Controllers", 50, bold: true), _count.Margin(0, 6, 0, 26));
        left.Children.Add(_list);
        left.Margin = new Thickness(90, 80, 0, 0);
        left.HorizontalAlignment = HorizontalAlignment.Left;
        Children.Add(left);
        var right = Ui.Stack(new Viewbox { Child = _drawing, Height = 380, HorizontalAlignment = HorizontalAlignment.Left }, _title.Margin(0, 34, 0, 0), _hint.Margin(0, 10, 0, 0), _keys.Margin(0, 20, 0, 0), _legend);
        (right.VerticalAlignment, right.HorizontalAlignment, right.Margin) = (VerticalAlignment.Center, HorizontalAlignment.Right, new Thickness(0, 0, 100, 0));
        right.Width = 760;
        Children.Add(right);
        _list.Highlighted += _ => About();
        _list.Chosen += i => { if (i.Then != Then.Stay) i.Do(); };
        _tick.Tick += (_, _) => Tick();
        _retro.Pads.Changed += Fill;
        Loaded += (_, _) => _tick.Start();
        Unloaded += (_, _) => _tick.Stop();
        Fill();
    }

    public override void Close()
    {
        _tick.Stop();
        _retro.Pads.Changed -= Fill;
        if (_binding is not null) _retro.Pads.Taken = false;
    }

    private Pad? Chosen => _list.Index < _retro.Pads.All.Count ? _retro.Pads.All[_list.Index] : null;

    private void Fill()
    {
        var all = _retro.Pads.All;
        if (_binding is { } b && !all.Contains(b.Pad)) End("The controller was disconnected.");
        _count.Text = all.Count switch { 0 => "None is connected", 1 => "1 is connected", var n => $"{n} are connected" } + ". SNES games take up to 5.";
        var at = _list.Index;
        _list.Fill(all.Select(p => new MenuItem(p.Name, () => Menu(p))
        {
            Icon = MenuIcons.Pad, Value = () => $"Player {p.Player + 1}" + (p.Battery is { } c ? $" · {c} %" : ""),
        }).DefaultIfEmpty(new MenuItem("Connect a controller", () => { }, Then.Stay) { Icon = MenuIcons.Plus, Value = () => "" }), Math.Min(at, Math.Max(0, all.Count - 1)));
        _list.Height = Math.Min(560, Math.Max(1, all.Count) * 94);
        About();
    }

    private void About()
    {
        if (_binding is not null) return;
        _legend.Children.Clear();
        if (Chosen is not { } p)
        {
            (_title.Text, _hint.Text, _keys.Text) = ("Any controller will do", "Plug it in with a cable, or pair it in the Bluetooth settings of Windows. Those of Xbox, PlayStation, Switch and most others are known.",
                "On a keyboard: arrows, Z is B, X is A, A is Y, S is X, Q and W are L and R, Enter is Start and Space is Select.");
            return;
        }
        _title.Text = p.Name;
        _hint.Text = !p.Known && p.Bound.Count == 0 ? "This one is not known yet. Press OK and bind its buttons." : $"Press its buttons to try them. OK opens what can be changed.{(p.Battery is < 20 and var c ? $" Its battery is at {c} %." : "")}";
        _keys.Text = "";
        foreach (var o in Order.Take(8))
        {
            var what = Pieces.OneLine(p.Say(o.Button), 20, Ui.Dim);
            what.Margin = new Thickness(14, 0, 0, 0);
            var name = Pieces.OneLine(o.Button.ToString(), 20, bold: true);
            name.Width = 64;
            _legend.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Width = 380, Margin = new Thickness(0, 0, 0, 8), Children = { name, what } });
        }
    }

    private void Menu(Pad p) => _retro.Host.ShowMenu(() =>
    [
        new("Player", () => { }, Then.Stay) { Icon = MenuIcons.Person, Value = () => (p.Player + 1).ToString(), Adjust = way => _retro.Pads.Seat(p, (p.Player + way + 5) % 5), Help = "Left and Right. Whoever has that place now changes with this one." },
        new("Bind all buttons", () => Begin(p, Order.Select(o => o.Button))) { Icon = MenuIcons.Restart, Help = "Press each button once, as the drawing asks for it." },
        new("Bind one button", () => { }) { Icon = MenuIcons.Settings, Sub = () => Order.Select(o => new MenuItem(o.Name, () => Begin(p, [o.Button])) { Value = () => p.Say(o.Button) }) },
        new("Back to the usual", () => { _retro.Pads.Bind(p, null); About(); }) { Icon = MenuIcons.Check, Help = "Every button where it lies on a SNES controller. For all controllers of this kind." },
    ], p.Name, new MenuCard(p.Name, $"Player {p.Player + 1}", Mark: s => MenuIcons.Draw(MenuIcons.Pad, s, Brushes.White), Fill: Pieces.Solid(Pieces.PlayerColour(p.Player))));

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
        _title.Text = $"Press the button for {Order.First(o => o.Button == b).Name}";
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
            if (Chosen is { } p) _retro.Pads.Read(_ => held = p.Buttons);
            _drawing.Light(held);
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
    public Dictionary<Button, int[]> Bound { get; } = Enum.GetValues<Button>().Where(b => pad.For(b).Length > 0).ToDictionary(b => b, b => pad.For(b));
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
