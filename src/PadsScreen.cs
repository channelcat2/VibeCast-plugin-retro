using VibeCast.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace VibeCast.Retro;

/// <summary>The own controller of a console, drawn. Its buttons light up and its sticks move.</summary>
internal sealed class PadDrawing : FrameworkElement
{
    private readonly PadPlan _plan;
    private int _held;
    private Button? _asked;
    private (float X, float Y, float OtherX, float OtherY) _sticks;

    public PadDrawing(GameSystem? console)
    {
        _plan = PadPlan.Of(console);
        (Width, Height) = (_plan.Frame.Width, _plan.Frame.Height);
    }

    /// <summary>Lights the buttons that are held, and the one that is asked for.</summary>
    public void Light(int held, Button? asked = null, bool bright = true, (float X, float Y, float OtherX, float OtherY) sticks = default)
    {
        if (asked is { } a && bright) held |= 1 << (int)a;
        if (held == _held && asked == _asked && sticks == _sticks) return;
        (_held, _asked, _sticks) = (held, asked, sticks);
        InvalidateVisual();
    }

    private static readonly Pen Ring = new(Brushes.White, 5), Edge = new(Pieces.Solid(Color.FromArgb(0x70, 0, 0, 0)), 2);

    private void Draw(DrawingContext dc, PadPart p)
    {
        var on = (_held & (1 << (int)p.Button)) != 0;
        dc.DrawGeometry(on ? Ui.Accent : Pieces.Solid(p.Colour), on || p.Button == _asked ? Ring : Edge, p.Shape);
        PadPlan.Write(dc, p.Label, p.At, p.Size, on && p.Shape.Bounds.Contains(p.At) ? Look.Rgb(0x1B1C21) : p.Ink);
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.PushTransform(new TranslateTransform(-_plan.Frame.X, -_plan.Frame.Y));
        foreach (var p in _plan.Parts.Where(p => p.Behind)) Draw(dc, p);
        foreach (var body in _plan.Body) body(dc);
        foreach (var p in _plan.Parts.Where(p => !p.Behind)) Draw(dc, p);
        foreach (var s in _plan.Sticks)
        {
            var on = s.Button is { } b && (_held & (1 << (int)b)) != 0;
            var (x, y) = s.Other ? (_sticks.OtherX, _sticks.OtherY) : (_sticks.X, _sticks.Y);
            var at = new Point(s.Middle.X + x * s.Size * 0.4, s.Middle.Y + y * s.Size * 0.4);
            dc.DrawEllipse(on ? Ui.Accent : Pieces.Solid(s.Colour), on || s.Button is { } own && own == _asked ? Ring : Edge, at, s.Size, s.Size);
            dc.DrawEllipse(null, Edge, at, s.Size * 0.66, s.Size * 0.66);
            PadPlan.Write(dc, s.Label, at, s.Size * 0.5, s.Colour.R + s.Colour.G + s.Colour.B > 380 ? Look.Rgb(0x1B1C21) : Colors.White);
        }
        dc.Pop();
    }
}

/// <summary>The controllers: how many there are, whose each one is, and what its buttons do.</summary>
internal sealed class PadsScreen : Screen
{
    private static readonly (Button Button, string Place)[] Places =
        [(Button.B, ", the lowest"), (Button.A, ", at the right"), (Button.Y, ", at the left"), (Button.X, ", at the top"), (Button.L, ", left shoulder"), (Button.R, ", right shoulder"), (Button.L2, ", left trigger"), (Button.R2, ", right trigger"), (Button.L3, ", left stick pressed in"), (Button.R3, ", right stick pressed in"), (Button.Start, ""), (Button.Select, ""), (Button.Up, ""), (Button.Down, ""), (Button.Left, ""), (Button.Right, "")];
    private const string Fast = "Fast forward";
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
        // One that is held upright gets more room, or its buttons would be tiny.
        _picture.Height = _drawing.Height > _drawing.Width ? 470 : Math.Min(400, 760 * _drawing.Height / _drawing.Width);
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
                + (_console.Computer ? " These are the keys most games start with. For many known games the emulator chooses fitting ones itself, and its own page for the controller, behind On-screen keyboard in the menu of a game, changes them for one game." : _console.Id == "n64" ? " The left stick is its stick, and the right one all four yellow C buttons." : _console.Sticks ? " Both sticks are its sticks, in games that know them. In the others the left one is the cross." : "");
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
        foreach (var o in _order.Where(o => o.Button is not (Button.Up or Button.Down or Button.Left or Button.Right)).Append((Button: Button.Fast, Letter: Fast, Name: Fast)))
        {
            var what = Pieces.OneLine(p.Say(o.Button), 20, Ui.Dim);
            what.Margin = new Thickness(14, 0, 0, 0);
            var name = Pieces.OneLine(o.Letter, 20, bold: true);
            name.Width = o.Button == Button.Fast ? 130 : 64;
            _legend.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Width = o.Button == Button.Fast ? 760 : 380, Margin = new Thickness(0, 0, 0, 8), Children = { name, what } });
        }
    }

    private void Menu(Pad p) => _retro.Host.ShowMenu(() =>
    [
        new("Player", () => { }, Then.Stay) { Icon = MenuIcons.Person, Value = () => (p.Player + 1).ToString(), Adjust = way => _retro.Pads.Seat(p, (p.Player + way + 5) % 5), Help = "Left and Right. Whoever has that place now changes with this one." },
        new("Bind all buttons", () => Begin(p, _order.Select(o => o.Button))) { Icon = MenuIcons.Restart, Help = "Press each button once, as the drawing asks for it. " + (_console is null ? "For every console." : $"Only for the {_console.Name}.") },
        new("Bind one button", () => { }) { Icon = MenuIcons.Settings, Sub = () => _order.Select(o => new MenuItem(o.Name, () => Begin(p, [o.Button])) { Value = () => p.Say(o.Button) })
            .Append(new(Fast, () => Begin(p, [Button.Fast])) { Value = () => p.Say(Button.Fast), Help = "Hold it, and the game goes faster. A button that a console needs itself stays with that console." }) },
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
        _title.Text = $"Press the button for {(b == Button.Fast ? "fast forward" : _order.First(o => o.Button == b).Name)}";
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
            (float, float, float, float) sticks = default;
            if (Chosen is { } p) _retro.Pads.Read(_ => (held, lit, sticks) = (p.Buttons, p.Lit, (Runner.Dead(p.Axis(0)), Runner.Dead(p.Axis(1)), Runner.Dead(p.Axis(2)), Runner.Dead(p.Axis(3)))));
            _drawing.Light(held, sticks: sticks);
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
    public Dictionary<Button, int[]> Bound { get; } = Enum.GetValues<Button>().Where(b => b != Button.Fast && pad.InputsOf(b).Length > 0).ToDictionary(b => b, b => pad.InputsOf(b));
    /// <summary>What it was, for the button that has what is pressed now. Fast forward is only written down once somebody chose it.</summary>
    private int[] Before(Button b) => Bound.TryGetValue(b, out var own) ? own : b == Button.Fast ? pad.InputsOf(b) : [];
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
        // What it did before goes to the button that had it, or one press would do two things. Fast forward leaves the buttons of other consoles alone, for it gives way there.
        var before = Before(b);
        foreach (var other in Bound.Where(o => o.Key != b && o.Value.Contains(to) && (b != Button.Fast || Pad.Console(pad.For).Has(o.Key))).Select(o => o.Key).ToList()) Bound[other] = before.Contains(to) ? [] : before;
        Bound[b] = both.Contains(to) ? both : [to];
        _ask.Dequeue();
        return true;
    }

    public void Skip() { if (_ask.Count > 0) _ask.Dequeue(); }
}
