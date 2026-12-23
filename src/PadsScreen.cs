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
    private DrawingGroup? _body;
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

    protected override void OnRender(DrawingContext dc)
    {
        if (_body is null)
        {
            _body = new DrawingGroup();
            using (var body = _body.Open()) foreach (var draw in _plan.Body) draw(body); // Painted once, for the sticks move all the time.
            _body.Freeze();
        }
        // So that the pointer finds it everywhere.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, Width, Height));
        dc.PushTransform(new TranslateTransform(-_plan.Frame.X, -_plan.Frame.Y));
        foreach (var p in _plan.Parts) if (p.Behind) PadPlan.Paint(dc, p, _held, _asked);
        dc.DrawDrawing(_body);
        foreach (var p in _plan.Parts) if (!p.Behind) PadPlan.Paint(dc, p, _held, _asked);
        foreach (var s in _plan.Sticks) PadPlan.Paint(dc, s, s.Other ? _sticks.OtherX : _sticks.X, s.Other ? _sticks.OtherY : _sticks.Y, _held, _asked);
        dc.Pop();
    }

    /// <summary>The button at this point of the drawing.</summary>
    public Button? At(Point at) => _plan.At(new(at.X + _plan.Frame.X, at.Y + _plan.Frame.Y));
}

/// <summary>
/// The controllers, on one page: what each button does, and to assign it right there. The buttons are a list, and the one that is highlighted is
/// marked on the drawing. OK on it, or a click on the drawing, and the next button pressed on the controller is it.
/// </summary>
internal sealed class PadsScreen : Screen
{
    private static readonly (Button Button, string Place)[] Places =
        [(Button.B, "The lowest of the four"), (Button.A, "The one at the right"), (Button.Y, "The one at the left"), (Button.X, "The one at the top"), (Button.L, "Left shoulder"), (Button.R, "Right shoulder"), (Button.L2, "Left trigger"), (Button.R2, "Right trigger"), (Button.L3, "The left stick, pressed in"), (Button.R3, "The right stick, pressed in"), (Button.Start, ""), (Button.Select, ""), (Button.Up, ""), (Button.Down, ""), (Button.Left, ""), (Button.Right, "")];
    private const string Fast = "Fast forward";
    private const int Patience = 8;
    private enum Row { Console, Pad, All, Button, Usual, Player, Menu, Kind, Heading }

    /// <summary>The console whose buttons are shown and assigned, or null for what goes for all of them.</summary>
    private GameSystem? _console;
    private readonly string? _before;
    private Button[] _order = [];

    private readonly Retro _retro;
    private readonly MenuList _list = new(62, 23) { Width = 700, Height = 800 };
    private List<(Row Row, Button Button)> _rows = [];
    private PadDrawing _drawing = new(null);
    private readonly Viewbox _picture = new() { Width = 880, Height = 500 };
    private readonly TextBlock _title = Ui.Label("", 36, bold: true), _hint = Ui.Label("", 23, Ui.Dim, maxWidth: 700), _count = Ui.Label("", 25, Ui.Dim);
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(25) };
    private readonly Border _own = new() { Width = 200, Margin = new Thickness(0, 0, 30, 0), VerticalAlignment = VerticalAlignment.Top };
    private PadPicture? _ownPicture;
    private PadStyle _ownStyle;
    private Pad? _pad;
    private Binding? _binding;
    private bool _all, _filling;
    private Pad? _letGo;
    private long _since, _ended;
    private int _seconds;
    private string? _said;

    /// <param name="console">The one whose game is played. Without it, for all of them.</param>
    public PadsScreen(Retro retro, GameSystem? console = null)
    {
        _retro = retro;
        _before = retro.Pads.For;
        Background = Ui.Background;
        var left = Ui.Stack(Ui.Label(console is null ? "Controllers" : "Assign buttons", 50, bold: true), _count.Margin(0, 6, 0, 24), _list);
        (left.Margin, left.HorizontalAlignment) = (new Thickness(90, 70, 0, 0), HorizontalAlignment.Left);
        Children.Add(left);
        DockPanel.SetDock(_own, Dock.Left);
        // A little lighter than the page, or the black ones would be lost on it.
        var stage = new Border { CornerRadius = new CornerRadius(28), Background = Pieces.Slope(Color.FromArgb(0x24, 255, 255, 255), Color.FromArgb(0x0C, 255, 255, 255), 90), Padding = new Thickness(30, 28, 30, 28), Child = _picture };
        var about = new DockPanel { Margin = new Thickness(6, 30, 0, 0), Height = 210, Children = { _own, Ui.Stack(_title, _hint.Margin(0, 10, 0, 0)) } };
        var right = Ui.Stack(stage, about);
        (right.VerticalAlignment, right.HorizontalAlignment, right.Margin, right.Width) = (VerticalAlignment.Top, HorizontalAlignment.Right, new Thickness(0, 176, 90, 0), 940);
        Children.Add(right);
        _list.Highlighted += _ => { if (_filling) return; _said = null; About(); };
        InHand.While(this, () => { if (_said is null) About(); }); // What came of the last press stays to be read.
        _list.Chosen += i => { if (i.Then != Then.Stay) i.Do(); };
        _tick.Tick += (_, _) => Tick();
        _retro.Pads.Changed += Fill;
        Loaded += (_, _) => _tick.Start();
        Unloaded += (_, _) => _tick.Stop();
        Turn(console);
        _list.Focus(Math.Max(0, _rows.FindIndex(r => r.Row == (Chosen is null ? Row.Pad : Row.All))), moving: false);
    }

    private void Turn(GameSystem? console)
    {
        _console = console;
        _retro.Pads.For = console?.Id;
        _order = [.. Places.Where(p => Shown.Has(p.Button)).Select(p => p.Button)];
        _picture.Child = _drawing = new PadDrawing(console) { Cursor = System.Windows.Input.Cursors.Hand };
        _drawing.MouseMove += (_, e) => { if (_binding is null && Of(_drawing.At(e.GetPosition(_drawing))) is >= 0 and var i && i != _list.Index) _list.Focus(i); };
        _drawing.MouseLeftButtonUp += (_, e) => { if (_drawing.At(e.GetPosition(_drawing)) is { } b) { e.Handled = true; _list.Focus(Of(b)); Begin([b]); } };
        Fill();
    }

    /// <summary>For all of them, the SNES stands in.</summary>
    private GameSystem Shown => _console ?? GameSystem.Snes;
    private int Of(Button? b) => _rows.FindIndex(r => r.Row == Row.Button && r.Button == b);
    private string Called(Button b) => b == Button.Fast ? Fast : Shown.Buttons[b];
    private (Row Row, Button Button) At => _list.Index < _rows.Count ? _rows[_list.Index] : default;
    private Pad? Chosen => _pad;

    public override void Close()
    {
        _tick.Stop();
        _retro.Pads.Changed -= Fill;
        _retro.Pads.For = _before;
        if (_binding is not null || _letGo is not null) _retro.Pads.Taken = false;
    }

    private void Fill()
    {
        var all = _retro.Pads.All;
        if (_pad is null || !all.Contains(_pad)) _pad = all.FirstOrDefault();
        var gone = _binding is { } b && !all.Contains(b.Pad);
        _count.Text = all.Count switch { 0 => "No controller is connected", 1 => "1 controller is connected", var n => $"{n} controllers are connected" } + (_console is { } c ? c.Players == 1 ? $". The {c.Name} is for one." : $". {c.Name} games take up to {c.Players}." : ".");
        var (was, first) = (At, _rows.Count == 0);
        List<(Row, Button)> rows = [];
        List<MenuItem> items = [];
        void Add(MenuItem item, Row row, Button button = default) { items.Add(item); rows.Add((row, button)); }
        Add(new("Buttons for", () => { }, Then.Stay) { Icon = MenuIcons.Settings, Value = () => _console?.Name ?? "Every console", Adjust = Other }, Row.Console);
        Add(_pad is null ? new("Connect a controller", () => { }, Then.Stay) { Icon = MenuIcons.Plus }
            : new("Controller", () => { }, Then.Stay) { Icon = MenuIcons.Pad, Value = () => (_pad.Title is { Length: > 26 } name ? name[..25] + "…" : _pad.Title) + (_pad.Battery is { } full ? $" · {full} %" : ""), Adjust = all.Count > 1 ? Next : null }, Row.Pad);
        Add(new("Assign all buttons", () => Begin(_order, true)) { Icon = MenuIcons.Restart }, Row.All);
        Add(MenuItem.Heading("Buttons"), Row.Heading);
        foreach (var o in _order.Append(Button.Fast))
            Add(new(Called(o), () => Begin([o])) { Value = () => _binding?.Asked == o ? "Press it now …" : _pad?.Say(o) ?? "" }, Row.Button, o);
        Add(new("Back to the usual", Usual) { Icon = MenuIcons.Check }, Row.Usual);
        Add(MenuItem.Heading("Controller"), Row.Heading);
        if (_pad is not null) Add(new("Player", () => { }, Then.Stay) { Icon = MenuIcons.Person, Value = () => (_pad.Player + 1).ToString(), Adjust = way => _retro.Pads.Seat(_pad, (_pad.Player + way + 5) % 5) }, Row.Player);
        Add(new("Menu in a game", () => { }, Then.Stay) { Icon = MenuIcons.Play, Value = () => MenuButton.Ways.FirstOrDefault(w => w.Id == _retro.Settings.MenuWith).Name ?? "", Adjust = Way }, Row.Menu);
        if (_pad is not null) Add(new("Another controller?", () => _retro.Host.ShowSettings("Controllers")) { Icon = MenuIcons.Pad, Value = () => PadPicture.NameOf(_pad.Style) }, Row.Kind);
        _filling = true;
        _rows = rows;
        _list.Fill(items, first ? 0 : Math.Max(0, rows.IndexOf(was) is >= 0 and var same ? same : rows.FindIndex(r => r.Item1 == Row.Console)));
        _filling = false;
        if (gone) End("The controller was disconnected."); else About();
    }

    /// <summary>Goes on to the next console, and past the last one back to all of them.</summary>
    private void Other(int way)
    {
        if (_binding is not null) return;
        List<GameSystem?> all = [null, .. GameSystem.All];
        Turn(all[(all.IndexOf(_console) + way + all.Count) % all.Count]);
    }

    private void Next(int way)
    {
        var all = _retro.Pads.All;
        if (_binding is not null || all.Count == 0) return;
        _pad = all[(all.IndexOf(_pad!) + way + all.Count) % all.Count];
        Fill();
    }

    private void Way(int way)
    {
        var at = Array.FindIndex(MenuButton.Ways, w => w.Id == _retro.Settings.MenuWith);
        _retro.Settings.MenuWith = MenuButton.Ways[(at + way + MenuButton.Ways.Length) % MenuButton.Ways.Length].Id;
        _retro.Settings.Save();
        About();
    }

    private void Usual()
    {
        if (_pad is null) { About(); return; }
        _retro.Pads.Bind(_pad, null);
        _hint.Text = _said = "Every button is where it usually is again.";
    }

    private string Everywhere => _console is null ? "It goes for every console, except where one has buttons of its own." : $"It is only for the {_console.Name}.";

    /// <summary>What is said about the highlighted line.</summary>
    private void About()
    {
        if (_binding is not null) { Ask(); return; }
        ShowOwn(_pad);
        var (row, button) = At;
        (_title.Text, _hint.Text) = row switch
        {
            Row.Menu => ("Menu in a game", _retro.Settings.MenuWith switch
            {
                MenuButton.Back => "Hold the small button left of the middle for a moment: View, Create, Share or −. A short press is Select, as always.",
                MenuButton.Trigger => "Press the left trigger. For consoles that have one themselves, hold Back.",
                MenuButton.Stick => "Press the right stick in. For consoles that have one themselves, hold Back.",
                _ => "Hold Start and Select together.",
            } + " Start and Select together always work too, and Esc on a keyboard."),
            Row.Console => (_console?.Name ?? "Every console", "Left and Right show another console. " + (_console is null ? "What you assign here goes for all of them, except where a console has buttons of its own." : "What you assign now is only for this one.")
                + (_console is not { } c ? "" : c.Computer ? " These are the keys most games start with. For many known games the emulator chooses fitting ones itself, and its own page for the controller, behind On-screen keyboard in the menu of a game, changes them for one game."
                    : c.Id == "n64" ? " The left stick is its stick, and the right one all four yellow C buttons." : c.Sticks ? " Both sticks are its sticks, in games that know them. In the others the left one is the cross." : "")),
            _ when _pad is null => ("Any controller will do", "Plug it in with a cable, or pair it in the Bluetooth settings of Windows. On a keyboard: arrows, Z is B, X is A, A is Y, S is X, Q and W are L and R, Enter is Start and Space is Select."),
            Row.Pad => (_pad.Title, "Press its buttons to try them. They light up on the drawing." + (_retro.Pads.Count > 1 ? " Left and Right choose another controller." : "") + (_pad.Battery is < 20 and var low ? $" Its battery is at {low} %." : "")),
            Row.All => ("Assign all buttons", (!_pad.Known && _pad.Bound.Count == 0 ? "This controller is not known yet, so its buttons have to be assigned once. " : "") + InHand.Say("Press OK, and then each button once, as the drawing asks for it. ") + Everywhere),
            Row.Button when button == Button.Fast => (Fast, "Hold it, and the game goes faster. A button that a console needs itself stays with that console. " + InHand.Say("Press OK, and then the button you want.")),
            Row.Button => (Called(button), $"{(Places.First(p => p.Button == button).Place is { Length: > 0 } place ? place + ". " : "")}Now: {_pad.Say(button)}. " + InHand.Say("Press OK, and then the button you want. ") + Everywhere),
            Row.Usual => ("Back to the usual", _console is null ? "Every button where it lies on the controller. For all controllers of this kind." : $"The {_console.Name} then has the same buttons as every console."),
            Row.Player => ($"Player {_pad.Player + 1}", "Left and Right. Whoever has that place now changes with this one."),
            Row.Kind => (_pad.Title, "An 8BitDo adapter doesn't say what is paired with it. Say which one it is, and its picture and button names are shown."),
            _ => ("", ""),
        };
    }

    /// <summary>The controller itself, beside what is said about it.</summary>
    private void ShowOwn(Pad? p)
    {
        _own.Visibility = p is { Known: true, Style: not PadStyle.Other } ? Visibility.Visible : Visibility.Collapsed;
        if (_own.Visibility != Visibility.Visible || _ownPicture is not null && _ownStyle == p!.Style) return;
        _own.Child = _ownPicture = new PadPicture(_ownStyle = p!.Style);
    }

    // ---- Assigning ----

    /// <summary>
    /// The controller is listened to here. VibeCast reads it as well, and until a plugin has sent it the first press it takes each one for a move
    /// through its pages, unless the page is busy.
    /// </summary>
    public override bool Busy => _binding is not null || _letGo is not null;

    private void Begin(IEnumerable<Button> buttons, bool all = false)
    {
        // Without a controller nothing is waited for: the page goes on saying how to connect one.
        if (_pad is null) { About(); return; }
        (_binding, _all, _letGo, _said) = (new Binding(_pad, buttons), all, null, null);
        _retro.Pads.Taken = true;
        _since = Environment.TickCount64;
        Follow();
    }

    /// <summary>The highlight goes along with what is asked for.</summary>
    private void Follow()
    {
        if (_binding?.Asked is { } b && Of(b) is >= 0 and var i && i != _list.Index) _list.Focus(i);
        _list.Paint();
        Ask();
    }

    private int Remaining => Math.Max(1, Patience - (int)((Environment.TickCount64 - _since) / 1000));

    private void Ask()
    {
        if (_binding is not { Asked: { } b } now) return;
        _seconds = Remaining;
        _title.Text = $"Press the button for {(b == Button.Fast ? "fast forward" : Called(b))}";
        _hint.Text = $"On {now.Pad.Title}. Without a press it stays as it is, in {_seconds} s." + (_all ? $" {now.Left} to go." : "") + "\nBack on a remote or Esc on a keyboard stops, and nothing changes." + (_all ? " Down skips this one." : "");
    }

    private void End(string? why)
    {
        // What was pressed last is still held. If the menus heard of it now, it would be an OK or a Back.
        (_letGo, _ended, _binding) = (_binding?.Pad, Environment.TickCount64, null);
        if (_letGo is null) _retro.Pads.Taken = false;
        _list.Paint();
        About();
        if ((_said = why) is not null) _hint.Text = why;
    }

    private void Tick()
    {
        if (_letGo is { } last)
        {
            var held = false;
            _retro.Pads.Read(_ => held = last.Inputs.Any(last.Holds));
            var over = Environment.TickCount64 - _ended;
            if (over > 60 && !held || over > 1500) { _letGo = null; _retro.Pads.Taken = false; }
        }
        if (_binding is not { } b)
        {
            var held = 0;
            var lit = 0u;
            (float, float, float, float) sticks = default;
            if (Chosen is { } p) _retro.Pads.Read(_ => (held, lit, sticks) = (p.Buttons, p.Lit, (Runner.Dead(p.Axis(0)), Runner.Dead(p.Axis(1)), Runner.Dead(p.Axis(2)), Runner.Dead(p.Axis(3)))));
            _drawing.Light(held, At.Row == Row.Button ? At.Button : null, false, sticks);
            _ownPicture?.Light(lit);
            return;
        }
        var (went, asked) = (false, b.Asked);
        _retro.Pads.Read(_ => went = b.Look(b.Pad.Inputs.Where(b.Pad.Holds).ToHashSet()));
        var pressed = went;
        if (!went && Environment.TickCount64 - _since > Patience * 1000) { b.Skip(); went = true; }
        if (went) Went(b, asked, pressed);
        else if (_seconds != Remaining) Ask();
        if (_binding is not null) _drawing.Light(0, b.Asked, (Environment.TickCount64 - _since) / 400 % 2 == 0);
    }

    /// <summary>One was answered or skipped.</summary>
    private void Went(Binding b, Button? asked, bool pressed)
    {
        Sounds.Play(Cue.Select);
        _since = Environment.TickCount64;
        if (b.Asked is not null) { Follow(); return; }
        if (!_all && !pressed) { End("Nothing was pressed, so it stays as it is."); return; }
        var before = _order.ToDictionary(o => o, b.Pad.Say);
        _retro.Pads.Bind(b.Pad, b.Bound);
        var others = _order.Where(o => o != asked && b.Pad.Say(o) != before[o]).Select(Called).ToList();
        End(_all ? "All done. Press its buttons to try them."
            : $"It is {b.Pad.Say(asked!.Value)} now." + (others.Count > 0 ? $" {string.Join(" and ", others)} changed places with it." : "") + " Press it to try.");
    }

    public override bool OnNav(Nav key)
    {
        if (_binding is { } b)
        {
            // These come from a remote or a keyboard, for the controller is listened to.
            if (key is Nav.Back) End("Nothing was changed.");
            else if (key is Nav.Down && _all) { var asked = b.Asked; b.Skip(); Went(b, asked, false); }
            else if (key is Nav.Up or Nav.Down && !_all) { End(null); _list.OnNav(key); }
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
