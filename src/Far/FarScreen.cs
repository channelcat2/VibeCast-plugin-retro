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
    private Runner? _runner; // With netplay.
    private Following? _follow;
    private NetGame? _net;
    private bool _asked;
    private string? _why;
    private readonly CancellationTokenSource _end = new();
    private CancellationTokenSource? _trying;
    /// <summary>How much of the game has come, from 0 to 1. Below 0 when it is not on its way.</summary>
    private double _part = -1;
    /// <summary>It comes from the VibeCast server, and else from whoever runs it.</summary>
    private bool _served;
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

    public override (string, double?)? Doing => _began || _gone ? null : ($"Joining {Host}'s game", _part >= 0 ? _part : null);
    public override bool Began => _began;
    public override Showing Showing() => PlayScreen.ShowingOf(_retro, _game);
    public override void Power() { _powered = true; if (_far is { } f) f.Silent = false; if (_runner is { } r) r.Paused = false; }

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
        if (_runner is { } r) (r.Sides, r.Stays) = (null, null);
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
            Choose(info.Net, console);
        }
        Beside();
        Say();
    }

    private void Beside() { if (_far is { } f && !_gone && !_leaving && (_lent is null || _arrived) && _crowd.Of(this, _game.Console, f.Info?.People) is var sides) { f.Sides = sides; if (_runner is { } r) r.Sides = sides; } }

    // ---- Netplay, or the stream ----

    /// <summary>Whoever runs the game says whether the others may run it too.</summary>
    private void Choose(NetGame? net, GameSystem console)
    {
        if (_asked && net == _net || _gone || _leaving) return;
        (_asked, _net) = (true, net);
        _trying?.Cancel();
        if (net is null) { Streamed(null); return; }
        _ = Try(net, console);
    }

    /// <summary>What came over the line is shown.</summary>
    private void Streamed(string? why)
    {
        if (_far is not { } f) return;
        _why = why;
        if (_runner is { } r)
        {
            (_runner, _follow, f.Follow) = (null, null, null);
            r.HandsOver = true;
            r.Dispose();
            _retro.Host.Log($"{_item.Title}: {r.Describe()}");
        }
        f.Say(false, why);
        f.Stream(true);
    }

    private async Task Try(NetGame net, GameSystem console)
    {
        using var trying = _trying = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
        var began = DateTime.UtcNow;
        var getting = Ready(net, console, trying.Token);
        // It is streamed until the game is here.
        if (await Task.WhenAny(getting, Task.Delay(1500)) != getting && _net == net && !_closed && !_gone) Streamed(Coming());
        var said = _part;
        while (await Task.WhenAny(getting, Task.Delay(1000)) != getting)
        {
            // Whoever runs the game sees it too.
            if (_net != net || _closed || _gone || _part < said + 0.05) continue;
            said = _part;
            _far?.Say(false, _why = Coming());
        }
        var (session, why) = await getting;
        if (_trying == trying) _trying = null;
        var lent = _part >= 0;
        _part = -1;
        if (_closed || _gone || _leaving || _net != net || _far is not { } f) return;
        if (session is null) { _retro.Host.Log($"{_item.Title} is streamed: {why}"); Streamed(why); return; }
        var follow = _follow = new Following(console, () => f.Holding, () => f.Players, () => f.Number, () => f.Info?.Paused == true, () => f.Info?.Sticks == true, f.Send, _retro.Host.Log);
        follow.Lost = Lost;
        f.Stream(false);
        f.Follow = follow;
        _why = null;
        f.Say(true, null);
        var runner = _runner = new Runner(session with { Follow = follow }, _view.Handle, _retro.Pads, Showing(), _retro.Host.Log, _lent) { Paused = _lent is not null && !_powered };
        runner.Started += () => _retro.Host.Later(() => { if (_runner == runner) Begin(); });
        runner.Failed += Lost;
        Refresh();
        Beside();
        Say();
        _over = null;
        if (lent) _retro.Host.Log($"{_item.Title} came from the {(_served ? "server" : "host")} in {(DateTime.UtcNow - began).TotalSeconds:0} s");

        void Lost(string reason) => _retro.Host.Later(() =>
        {
            if (_follow != follow || _closed || _gone || _leaving) return;
            _retro.Host.Log($"{_item.Title} is streamed from now on: {reason}");
            Streamed(reason);
            Say();
            _retro.Host.Tell("The game is streamed from now on", $"Netplay stopped: {reason}.", MenuIcons.About);
        });
    }

    /// <summary>What to say while it is streamed only because the game is not here yet.</summary>
    private string Coming() => _part < 0 ? "the game is still being fetched" : $"the game is on its way to this PC, {Math.Floor(_part * 100):0} % is here";

    /// <summary>The same game with the same emulator, or why it can't be had. The reason stands in the middle of a sentence.</summary>
    private async Task<(Session? Session, string? Why)> Ready(NetGame net, GameSystem console, CancellationToken ct)
    {
        try
        {
            if (!Netplay.Knows(console)) return (null, "netplay does not work for this console");
            var library = _retro.Library;
            if (!library.Looked) await library.Look(_retro.Settings.Folder);
            await _retro.Shared.Programs(console, ct);
            var (programs, data, system, hdr, sound) = (_retro.Host.Folder, _retro.Host.Data, ConsoleFiles.Folder(_retro, console), _retro.Host.Hdr.On, GameMenu.SoundNow(_retro, _game));
            var file = System.IO.Path.Combine(programs, console.Library);
            if (await Task.Run(() => Netplay.Mark(file, console, system), ct) != net.Mark) return (null, console.Id == "psx" ? "the emulator or the console's starting program is another one here" : "the emulator is another version here");
            var game = library.Games.FirstOrDefault(g => g.Id == net.Id && g.Console == console);
            if (_far is not { } far) return (null, "the game was left");
            // The server is asked first, so that the host's line has nothing more to carry.
            if (game is not null && _retro.Shared.Owns(game) && !_retro.Shared.Here(game))
                try
                {
                    (_served, _part) = (true, 0);
                    await _retro.Shared.Fetch(game, p => _part = p, ct, new(() => far.Delay));
                }
                catch (Exception e) when (Shared.IsTrouble(e) && e is not Shared.NoRoom && !ct.IsCancellationRequested && far.Info?.Lends is not null)
                {
                    _retro.Host.Log($"{_item.Title} can't be had from the server, so it comes from the host: {e.Message}");
                    game = null;
                }
            if (game is null)
            {
                if (far.Info?.Lends is not { } lends) return (null, "this PC does not have the game");
                (_served, _part) = (false, 0);
                game = await _retro.Borrowed.Get(net, console, lends, far.Send, take => far.Lent = take, p => _part = p, ct);
            }
            var discs = Unpacked.Needs(game) ? await _retro.Unpacked.Open(game, null, ct) : null;
            var s = _retro.Settings.Of(_game).Settings;
            var edges = _retro.Settings.Games.GetValueOrDefault(game.Id)?.Edges;
            return await Task.Run<(Session?, string?)>(() =>
            {
                // One's own saves are left alone: what the cartridge remembers comes from whoever runs the game.
                var folder = System.IO.Path.Combine(data, "netplay");
                if (System.IO.Directory.Exists(folder)) foreach (var old in System.IO.Directory.GetFiles(folder)) System.IO.File.Delete(old);
                var (rom, saves) = new Saves(folder).Prepare(game, data, discs);
                return (new Session(console, null, 0, file, rom, saves, system, Netplay.Options(console, Fit.Options(game, new() { Sharper = s.Sharper })), Fit.First(game, new()), Device.Controller, hdr, s.Volume ?? 100, sound, Edges: edges, Unswept: Fit.Unswept(game)), null);
            }, ct);
        }
        catch (Exception e) when (e is Borrowing.Full or Shared.NoRoom) { return (null, "this PC has no room left for the game"); }
        catch (OperationCanceledException) { return (null, "the game could not be fetched"); }
        catch (Exception e) when (Shared.IsTrouble(e) || e is System.IO.InvalidDataException) { _retro.Host.Log($"no netplay: {e.Message}"); return (null, "the game could not be fetched"); }
        catch (Exception e) { _retro.Host.Log($"no netplay: {e}"); return (null, "something went wrong"); }
    }

    /// <summary>The party has something else on, or nothing: the game is over.</summary>
    private void OnParty()
    {
        if (_closed || _gone || !_retro.Host.Server.Online) return;
        if (_retro.Host.Server.Party?.Now?.Item.Id == _item.Id) return;
        _gone = true;
        _end.Cancel();
        _crowd.Gone();
        if (_leave is not null) { _leave(); return; } // There it is seen that it is over.
        End();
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
        if (over != _over && _far is { } f)
        {
            f.Says = (_over = over) is null ? null : PlayScreen.Drawn(this, over!, null);
            if (_runner is { } r) r.Stays = over is null ? null : PlayScreen.Drawn(this, over, null);
        }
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
        if (_runner is not { } r) return;
        r.Showing = f.Showing;
        _ = r.Sound(f.Filter);
        _ = r.Mode(f.Mode);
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
        yield return new("Go on", () => { }) { Icon = MenuIcons.Play, Help = _runner is null ? $"The game runs at {Host}'s and goes on while this menu is open." : "The game goes on while this menu is open." };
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
        yield return new("Assign buttons", () => _retro.Host.Open(new PadsScreen(_retro, _game.Console)), Then.Leave) { Icon = MenuIcons.Settings };
        if (_runner is not null) yield return new("Netplay", () => { }, Then.Stay) { Icon = MenuIcons.About, Value = () => "On", Help = $"The game runs on this PC too, and only the buttons go between you and {Host}." };
        else if (_net is not null && _why is { } why) yield return new("Netplay", () => { }, Then.Stay) { Icon = MenuIcons.About, Value = () => _part < 0 ? "Streamed" : $"Getting the game, {Math.Floor(_part * 100):0} %", Help = _part < 0 ? $"The picture comes from {Host}, because {why}." : _served ? $"The game is on its way to this PC from the VibeCast server. Until it is here you see {Host}'s picture, and then it goes on by itself." : $"{Host}'s game is on its way to this PC. Until it is here you see {Host}'s picture, and then it goes on by itself. It is removed again when the party is over." };
        if (_runner is null && _far is { Delay: > 0 } d) yield return new("From button to picture", () => { }, Then.Stay) { Icon = MenuIcons.About, Value = () => $"{d.Delay} ms", Help = "How long it takes until you see what you pressed. Under 80 feels like at home. The way over the internet is most of it, and a cable helps more than Wi-Fi." };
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

    /// <summary>First the game that runs here, for the line goes with the other.</summary>
    private void End()
    {
        _end.Cancel();
        if (_runner is { } r)
        {
            _runner = null;
            r.Dispose();
            _retro.Host.Log($"{_item.Title}: {_follow?.Describe()}; {r.Describe()}");
        }
        _far?.Dispose();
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
            End();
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
