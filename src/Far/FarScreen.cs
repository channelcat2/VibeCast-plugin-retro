using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using VibeCast.Core;

namespace VibeCast.Retro.Far;

/// <summary>A game that somebody else in the party runs, over the whole page or on the television of the room. Its menu lies over it while the game goes on.</summary>
internal sealed class FarScreen : Room.Running
{
    private readonly Retro _retro;
    private readonly PartyItem _item;
    private readonly GameView _view;
    private readonly Room.Lent? _lent;
    private readonly Action? _leave;
    private readonly TextBlock _note = Ui.Label("", 30, Ui.Dim);
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly Crowd _crowd;
    private Joining? _far;
    private Game _game; // Stands for it in the settings, for this PC may not have it. One for each console.
    private bool _closed, _began, _hdr, _gone, _powered, _arrived, _leaving;
    private int _keys, _pulses, _player = -2;
    private string? _over;
    private DateTime _since = DateTime.UtcNow;

    /// <param name="room">The game room, when it is seen there: its window, the screen that it lends, and the way back. Null for a page of its own.</param>
    public FarScreen(Retro retro, PartyItem item, GameSystem? console = null, (GameView View, Room.Lent Lent, Action Leave)? room = null)
    {
        (_retro, _item, _crowd) = (retro, item, new(retro));
        (_view, _lent, _leave) = (room?.View ?? new(), room?.Lent, room?.Leave);
        _game = Stand(console ?? GameSystem.Snes);
        retro.With = this;
        _watch.Tick += (_, _) => Watch();
        Loaded += (_, _) => Start();
        if (room is not null) return;
        Background = Brushes.Black;
        _note.HorizontalAlignment = HorizontalAlignment.Center;
        _note.VerticalAlignment = VerticalAlignment.Center;
        _note.TextAlignment = TextAlignment.Center;
        _note.TextWrapping = TextWrapping.Wrap;
        _note.MaxWidth = 1100;
        Children.Add(_note);
        Children.Add(_view);
        _view.Visibility = Visibility.Hidden;
        Say();
    }

    /// <summary>How the games of others are drawn here, for a console.</summary>
    public static Showing LookOf(Retro retro, GameSystem console) => PlayScreen.ShowingOf(retro, new($"far/{console.Id}", "", null, 0, 0) { Console = console });
    private Game Stand(GameSystem console) => new($"far/{console.Id}", "", null, 0, 0) { Console = console, Title = _item.Title };
    private string Host => _retro.Host.Server.People.FirstOrDefault(p => p.Id == _item.By)?.Name ?? "Somebody";
    public override bool Busy => !_closed;

    private async void Start()
    {
        if (_far is not null || _closed) return;
        Sounds.Stop();
        _retro.Pads.Taken = _lent is null;
        if (_lent is null && _retro.Settings.Hdr && _retro.Host.Hdr is { Supported: true, On: false }) { _hdr = true; await _retro.Host.UseHdr(true); }
        if (_closed) return;
        UpdateLayout();
        Settle();
        var far = _far = new Joining(_retro.Host.Server, _item.Key, _view.Handle, _retro.Host.Hdr.On, _retro.Pads, Showing(), _retro.Host.Log, _lent) { Deaf = _lent is not null, Silent = _lent is not null && !_powered, MenuWith = _retro.Settings.MenuWith, Taken = () => _retro.Host.ButtonsTaken };
        Refresh();
        far.Started += () => _retro.Host.Later(Begin);
        far.Changed += () => _retro.Host.Later(OnFar);
        far.MenuAsked += () => _retro.Host.Later(OpenMenu);
        _retro.Host.Server.Changed += OnParty;
        if (_lent is null) _watch.Start();
        OnParty();
    }

    private void Begin()
    {
        if (_closed || _gone) return;
        _began = true;
        if (_lent is not null) return;
        _view.Visibility = Visibility.Visible;
        UpdateLayout();
        Settle();
    }

    // ---- In the room ----

    public override string? Doing => _began || _gone ? null : $"Joining {Host}'s game";
    public override bool Began => _began;
    public override Showing Showing() => PlayScreen.ShowingOf(_retro, _game);
    public override void Power() { _powered = true; if (_far is { } f) f.Silent = false; }

    public override void Arrive()
    {
        if (_closed || _leaving || _far is not { } f) return;
        _arrived = true;
        f.Deaf = _retro.Host.MenuOpen;
        _retro.Pads.Taken = !f.Deaf;
        _watch.Start();
        Beside();
    }

    public override void Leave()
    {
        if (_leaving) return;
        _leaving = true;
        _watch.Stop();
        _crowd.Gone();
        _retro.Pads.Taken = false;
        if (_far is not { } f) return;
        (f.Deaf, f.Keys, _keys, f.Sides, f.Says) = (true, 0, 0, null, null);
    }

    private void Settle() { if (_lent is not null) return; RenderTransform = Transform.Identity; _view.UpdateWindowPos(); _view.Measure(); }

    /// <summary>What is known of the game changed.</summary>
    private void OnFar()
    {
        if (_closed || _far is not { } far) return;
        if (far.Info is { } info && GameSystem.Of(info.Console) is { } console)
        {
            if (_game.Console != console || _retro.Pads.For != console.Id) { _game = Stand(console); _retro.Pads.For = console.Id; Refresh(); }
            _retro.Pads.Sticks = info.Sticks;
        }
        Beside();
        Say();
    }

    private void Beside() { if (_far is { } f && !_gone && !_leaving && (_lent is null || _arrived)) f.Sides = _crowd.Of(this, _game.Console, f.Info?.People); }

    /// <summary>The party has something else on, or nothing: the game is over.</summary>
    private void OnParty()
    {
        if (_closed || _gone || !_retro.Host.Server.Online) return;
        if (_retro.Host.Server.Party?.Now?.Item.Id == _item.Id) return;
        _gone = true;
        _crowd.Gone();
        if (_leave is not null) { _leave(); return; } // There it is seen that it is over.
        _far?.Dispose();
        _view.Visibility = Visibility.Collapsed;
        _retro.Pads.Taken = false;
        Say();
        Go();
    }

    /// <summary>Back to where they were, after they could read that it is over.</summary>
    private async void Go()
    {
        await Task.Delay(5000);
        if (OnTop && !_retro.Host.MenuOpen) _retro.Host.CloseScreen();
    }

    private void Say()
    {
        var info = _far?.Info;
        _note.Text = _gone ? $"{Host} has ended the game.\n\n{InHand.Say("Press Back.")}"
            : info is { Paused: true } ? $"{Host} has paused {_item.Title}" : $"Joining {Host}'s game\n{_item.Title}";
        // The window of the game lies over the page, so once there is a picture the words are drawn into it.
        var over = _far?.Connected == false ? $"The connection to {Host}'s game broke. Trying again" : info?.Paused == true ? $"{Host} has paused the game" : null;
        if (over != _over && _far is { } f) f.Says = (_over = over) is null ? null : PlayScreen.Drawn(this, over!, null);
        // Whoever becomes a player hears of it.
        var player = _far?.Mine.Select(s => s.Player).DefaultIfEmpty(-1).First() ?? -1;
        if (player == _player || info is null) return;
        _player = player;
        if (player >= 0) Sounds.Play(Cue.Open);
    }

    private void Refresh()
    {
        if (_far is not { } f) return;
        f.Showing = Showing();
        (f.Filter, f.Mode) = (GameMenu.SoundNow(_retro, _game), GameMenu.ModeOf(_retro, _game));
    }

    // ---- The menu ----

    private bool OnTop => !_closed && !_leaving && (_lent is null || _arrived) && IsVisible;
    private void Out() { if (_leave is null) _retro.Host.CloseScreen(); else _leave(); }

    private void OpenMenu()
    {
        if (!OnTop || _gone || _far is not { } f || _retro.Host.MenuOpen) return;
        (f.Deaf, f.Keys, _keys) = (true, 0, 0);
        _retro.Pads.Taken = false;
        _retro.Host.ShowMenu(Items, _item.Title, null, () =>
        {
            if (_closed || _gone || !OnTop) return;
            f.Deaf = false;
            _retro.Pads.Taken = true;
        });
    }

    private IEnumerable<MenuItem> Items()
    {
        yield return new("Go on", () => { }) { Icon = MenuIcons.Play, Help = $"The game runs at {Host}'s and goes on while this menu is open." };
        yield return new("Leave the game", Out, _leave is null ? Then.Leave : Then.Close) { Icon = MenuIcons.Leave, Help = "The others go on. You stay in the party, and can come back through Party." };
        yield return new("Leave the party", () => { ShareMenu.Ask(_retro, new(PartyDo.Leave)); Out(); }, _leave is null ? Then.Leave : Then.Close) { Icon = MenuIcons.Leave, Help = "Leaves the game too. The others go on without you." };
        if (_far is { } f)
        {
            yield return new("You play as", () => { }, Then.Stay) { Icon = MenuIcons.Pad, Value = () => Mine(f), Help = $"{Host} chooses who plays with which controller." };
            yield return new("Who plays", () => { }) { Icon = MenuIcons.People, Sub = () => Everybody(f), Value = () => $"{f.Info?.Seats.Count(s => s.Player >= 0) ?? 0}" };
        }
        yield return ShareMenu.Beside(_retro, Beside);
        yield return GameMenu.Filter(_retro, _game, Refresh);
        yield return GameMenu.Sound(_retro, _game, Refresh);
        yield return GameMenu.Mode(_retro, _game, Refresh);
        yield return new("Try and bind the buttons", () => _retro.Host.Open(new PadsScreen(_retro, _game.Console)), Then.Leave) { Icon = MenuIcons.Settings };
        if (_far is { Delay: > 0 } d) yield return new("From button to picture", () => { }, Then.Stay) { Icon = MenuIcons.About, Value = () => $"{d.Delay} ms", Help = "How long it takes until you see what you pressed. Under 80 feels like at home. The way over the internet is most of it, and a cable helps more than Wi-Fi." };
    }

    private static string Mine(Joining f) => string.Join(", ", f.Mine.Select(s => s.Player < 0 ? "You look on" : $"Player {s.Player + 1}").Distinct()) is { Length: > 0 } s ? s : "You look on";

    private IEnumerable<MenuItem> Everybody(Joining f)
    {
        yield return new(Host, () => { }, Then.Stay) { Icon = MenuIcons.Person, Value = () => "Runs the game" };
        foreach (var s in f.Info?.Seats ?? [])
            yield return new(s.Person, () => { }, Then.Stay) { Icon = MenuIcons.Person, Value = () => s.Player < 0 ? "Looks on" : $"Player {s.Player + 1}", Help = s.Title };
    }

    public override void OnShown()
    {
        if (_far is not { } f || _closed || _gone || _leaving) return;
        _retro.Host.Later(Settle);
        _retro.Pads.For = _game.Console.Id;
        _retro.Pads.Sticks = f.Info?.Sticks ?? false;
        (f.MenuWith, f.Deaf, _retro.Pads.Taken) = (_retro.Settings.MenuWith, false, true);
    }

    private void Watch()
    {
        if (IsVisible && _began && !_gone) { if (_lent is null) _view.UpdateWindowPos(); SetThreadExecutionState(3); Beside(); }
    }

    public override void Close()
    {
        if (_closed) return;
        _closed = true;
        _watch.Stop();
        _crowd.Gone();
        _retro.Host.Server.Changed -= OnParty;
        if (_far is { } f)
        {
            f.Dispose();
            _retro.Host.Log($"{_item.Title}: {f.Describe()}, {(DateTime.UtcNow - _since).TotalMinutes:0} minutes");
        }
        (_retro.Pads.Taken, _retro.Pads.For) = (false, null);
        if (_lent is null)
        {
            _view.Dispose();
            if (_retro.With == this) _retro.With = null; // In the room it is over when the box is back.
        }
        if (_hdr) _ = _retro.Host.UseHdr(false);
    }

    // ---- Keyboard and remote ----

    public override bool OnKey(Key key, bool down, bool repeat)
    {
        if (_gone || _far is not { Deaf: false } f || !PlayScreen.Keyboard.TryGetValue(key, out var b)) return false;
        _keys = down ? _keys | 1 << (int)b : _keys & ~(1 << (int)b);
        f.Keys = _keys;
        return true;
    }

    public override bool OnEscape() { if (_gone || _far is null) return false; OpenMenu(); return true; }

    public override bool OnNav(Nav key)
    {
        if (_lent is not null && !_arrived) return false;
        if (_gone) return key != Nav.Back && key != Nav.Menu;
        if (_far is null) return key != Nav.Back;
        if (key is Nav.Back or Nav.Menu or Nav.Pause or Nav.Stop) { OpenMenu(); return true; }
        if (PlayScreen.Remote(key) is { } b) Pulse(b);
        return true;
    }

    private async void Pulse(Button b)
    {
        if (_far is not { Deaf: false } f) return;
        var turn = ++_pulses;
        f.Keys = _keys | 1 << (int)b;
        await Task.Delay(110);
        if (turn == _pulses) f.Keys = _keys;
    }

    [System.Runtime.InteropServices.DllImport("kernel32")] private static extern uint SetThreadExecutionState(uint flags);
}
