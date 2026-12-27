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
    private readonly PassingOver _passes;
    private GuestSide? _side; // For taking the game over.
    private Runner? _own; // It waits, or runs here in place of the host's.
    private bool _taking, _stepped, _offers;
    private string? _getting;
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
        (_retro, _item, _crowd, _passes) = (retro, item, new(retro), new(retro));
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
    private string Host => _retro.Host.Server.People.FirstOrDefault(p => p.Id == _item.By)?.Name ?? "Someone";
    public override bool Busy => !_closed;

    private async void Start()
    {
        if (_far is not null || _closed) return;
        Sounds.Stop();
        _retro.Pads.Taken = _lent is null;
        if (_lent is null && _retro.Settings.Hdr && _retro.Host.Hdr is { Supported: true, On: false }) { _hdr = true; await _retro.Host.UseHdr(true); }
        if (!_closed) await _retro.Host.UseSurround(AllSpeakers(GameMenu.AroundOf(_retro, _game)));
        if (_closed) return;
        UpdateLayout();
        Settle();
        var far = _far = new Joining(_retro.Host.Server, _item.Key, _view.Handle, _retro.Host.Hdr.On, _retro.Pads, Showing(), _retro.Host.Log, _lent) { Deaf = _lent is not null, Silent = _lent is not null && !_powered, MenuWith = _retro.Settings.MenuWith, Taken = () => _retro.Host.ButtonsTaken };
        var side = _side = new GuestSide(far, _retro.Host.Log) { Step = Step };
        side.Changed += () => _retro.Host.Later(OnSide);
        side.Refused += why => _retro.Host.Later(() => Refused(why));
        side.Offered += () => _retro.Host.Later(() => { _offers = true; TakeOver(); });
        side.Stays += why => _retro.Host.Later(() => { if (!_closed && !_gone && !_leaving) _retro.Host.Tell($"The game stays on {Host}'s PC", $"{char.ToUpper(why[0])}{why[1..]}.", MenuIcons.About); });
        far.Distant.Surrounds += () => _retro.Host.Later(Surrounds);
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
        Deafen(_retro.Host.MenuOpen);
        _retro.Pads.Taken = !f.Deaf;
        _watch.Start();
        Beside();
    }

    public override void Leave()
    {
        if (_leaving) return;
        _leaving = true;
        _held?.Dispose();
        _watch.Stop();
        _crowd.Gone();
        _retro.Pads.Taken = false;
        if (_far is not { } f) return;
        (f.Deaf, f.Keys, _keys, f.Sides, f.Says) = (true, 0, 0, null, null);
        if (_runner is { } r) (r.Sides, r.Stays) = (null, null);
        if (_own is { } o) (o.Deaf, o.Keys, o.Sides, o.Stays, o.Passing) = (true, 0, null, null, null);
        Handed();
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
            if (_offers) TakeOver();
        }
        Beside();
        Say();
    }

    private void Beside() { if (_far is { } f && !_gone && !_leaving && (_lent is null || _arrived) && _crowd.Of(this, _game.Console, f.Info?.People, f.Info is { } i ? i.At ?? (i.Runs is null ? _item.By : null) : null, _passes.Going) is var sides) { f.Sides = sides; if (_runner is { } r) r.Sides = sides; if (_own is { } o) o.Sides = sides; } }

    // ---- Taking the game over ----

    private bool Runs => _side?.Runs == true;
    private void Deafen(bool on)
    {
        if (_far is { } f) f.Deaf = on;
        if (_own is { } o) o.Deaf = on;
        if (on && _own is { } r) r.Keys = 0;
    }

    /// <summary>Gets the game ready here while it goes on there, and then asks for it.</summary>
    private async void TakeOver()
    {
        if (_taking || _closed || _gone || _leaving || _side is not { Runs: false, Coming: false } side || _far?.Info is not { Takes: { } net } info || GameSystem.Of(info.Console) is not { } console) return;
        var offered = _offers;
        (_taking, _offers) = (true, false);
        void Cannot(string why) { Refused(why); if (offered) side.Decline(why); }
        try
        {
            if (_own is null)
            {
                _getting = "Getting ready to take over";
                Say();
                using var trying = _trying = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
                var (began, first) = (DateTime.UtcNow, 0.0);
                var getting = Ready(net, console, trying.Token);
                while (await Task.WhenAny(getting, Task.Delay(500)) != getting)
                {
                    if (_part < 0) continue;
                    if (first == 0) (first, began) = (Math.Max(_part, 0.0001), DateTime.UtcNow);
                    var took = (DateTime.UtcNow - began).TotalSeconds;
                    var left = took > 2 && _part > first ? took * (1 - _part) / (_part - first) : -1;
                    _getting = $"Downloading the game to take over, {Math.Floor(_part * 100):0}%" + (left < 0 ? "" : $", {Left(left)} left");
                    _far?.Say(false, Coming());
                    Say();
                }
                var (session, why) = await getting;
                if (_trying == trying) _trying = null;
                _part = -1;
                _far?.Say(false, null);
                if (_closed || _gone || _leaving || _net is not null) return;
                if (session is null) { if (!trying.IsCancellationRequested) Cannot(why ?? "something went wrong"); return; }
                _getting = "Getting ready to take over";
                Say();
                var warm = new TaskCompletionSource<bool>();
                var own = _own = new Runner(session with { Standby = true }, _view.Handle, _retro.Pads, Showing(), _retro.Host.Log, _lent) { Taken = () => _retro.Host.ButtonsTaken, Deaf = _retro.Host.MenuOpen };
                (own.MenuWith, own.Sticks) = (_retro.Settings.MenuWith, info.Sticks); // The menu itself is opened by the line to the host, which looks for its button too.
                own.Warmed += () => warm.TrySetResult(true);
                own.Failed += why => { warm.TrySetResult(false); _retro.Host.Later(() => { if (_own != own) return; _retro.Host.Log($"{_item.Title} stopped here: {why}"); _side?.Broken(); DropOwn(); }); };
                Refresh();
                Beside();
                var ready = await warm.Task;
                if (_closed || _gone || _leaving) return;
                if (!ready || _own != own) { Cannot("the game didn't start on this PC"); return; }
                side.Runner = own;
            }
            side.Ask(net);
        }
        catch (Exception e) { _retro.Host.Log($"take over: {e}"); Cannot("something went wrong"); }
        finally { (_taking, _getting) = (false, null); if (!_closed) Say(); }
    }
    internal static string Left(double seconds) => seconds < 55 ? $"{Math.Max(5, Math.Ceiling(seconds / 5) * 5):0} seconds" : Math.Round(seconds / 60) is var m && m <= 1 ? "1 minute" : $"{m:0} minutes";

    /// <summary>The screen goes from the stream to the game here, without a moment in between. Waits for that.</summary>
    private Task Step(Runner r)
    {
        var done = new TaskCompletionSource();
        _retro.Host.Later(() =>
        {
            try { if (_own == r && !_closed && _far is { } f) { r.Step(f.HandOver()); _stepped = true; } }
            finally { done.TrySetResult(); }
        });
        return done.Task;
    }

    private void OnSide()
    {
        if (_closed || _gone) return;
        if (_side is { } s) s.Rests = Runs && OnTop && _retro.Host.MenuOpen;
        Beside();
        Say();
    }

    private void Refused(string why)
    {
        if (_closed || _gone || _leaving) return;
        _retro.Host.Log($"{_item.Title}: not taken over, {why}");
        _retro.Host.Tell("Couldn't take over", $"{char.ToUpper(why[0])}{why[1..]}.", MenuIcons.About);
    }

    /// <summary>The game here is not needed any more, and what comes from afar is shown again.</summary>
    private void DropOwn()
    {
        if (_own is not { } r) return;
        _own = null;
        if (_side is { } s) { s.Broken(); s.Runner = null; }
        r.HandsOver = true;
        r.Dispose();
        _retro.Host.Log($"{_item.Title}: {r.Describe()}");
        if (_stepped && !_closed && !_leaving && _net is null) _far?.Stream(true);
        _stepped = false;
    }

    private Task? _handed;
    /// <summary>Whoever leaves gives the game back first.</summary>
    private void Handed() { if (_side is { } s) _handed ??= Task.Run(() => s.Leave(1500)); }

    // ---- Netplay, or the stream ----

    /// <summary>Whoever runs the game says whether the others may run it too.</summary>
    private void Choose(NetGame? net, GameSystem console)
    {
        if (_asked && net == _net || _gone || _leaving) return;
        (_asked, _net) = (true, net);
        if (net is not null) DropOwn();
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
        if (session is null) { _retro.Host.Log($"{_item.Title} is streamed: {why}"); Streamed(why); if (why == Netplay.Differs) _retro.Host.Tell("Netplay isn't available", $"{char.ToUpper(why[0])}{why[1..]}.", MenuIcons.About); return; }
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
            _retro.Host.Tell("Switched to streaming", $"Netplay stopped: {reason}.", MenuIcons.About);
        });
    }

    /// <summary>What to say while it is streamed only because the game is not here yet.</summary>
    private string Coming() => _part < 0 ? "the game is still downloading" : $"the game is downloading, {Math.Floor(_part * 100):0}%";

    /// <summary>The same game with the same emulator, or why it can't be had. The reason stands in the middle of a sentence.</summary>
    private async Task<(Session? Session, string? Why)> Ready(NetGame net, GameSystem console, CancellationToken ct)
    {
        try
        {
            if (!Netplay.Knows(console)) return (null, "this console doesn't support netplay");
            var library = _retro.Library;
            if (!library.Looked) await library.Look(_retro.Settings.Folder);
            await _retro.Shared.Programs(console, ct);
            var (programs, data, system, hdr, sound) = (_retro.Host.Folder, _retro.Host.Data, ConsoleFiles.Folder(_retro, console), _retro.Host.Hdr.On, GameMenu.SoundNow(_retro, _game));
            var file = System.IO.Path.Combine(programs, console.Library);
            if (await Task.Run(() => Netplay.Mark(file, console, system), ct) != net.Mark) return (null, console.Id == "psx" ? "the emulator or BIOS is different on this PC" : Netplay.Differs);
            var game = library.Games.FirstOrDefault(g => g.Id == net.Id && g.Console == console);
            if (_far is not { } far) return (null, "the game was left");
            // The server is asked first, so that the host's line has nothing more to carry.
            if (game is not null && _retro.Shared.Owns(game))
                try
                {
                    _served = true;
                    await _retro.Shared.Fetch(game, p => _part = p, ct, new(() => far.Delay));
                }
                catch (Exception e) when (Shared.IsTrouble(e) && e is not Shared.NoRoom && !ct.IsCancellationRequested && far.Info?.Lends is not null)
                {
                    _retro.Host.Log($"{_item.Title} can't be had from the server, so it comes from the host: {e.Message}");
                    game = null;
                }
            if (game is null)
            {
                if (far.Info?.Lends is not { } lends) return (null, "the game isn't on this PC");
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
        catch (Exception e) when (e is Borrowing.Full or Shared.NoRoom) { return (null, "this PC doesn't have enough free space"); }
        catch (OperationCanceledException) { return (null, "the game couldn't be downloaded"); }
        catch (Exception e) when (Shared.IsTrouble(e) || e is System.IO.InvalidDataException) { _retro.Host.Log($"no netplay: {e.Message}"); return (null, "the game couldn't be downloaded"); }
        catch (Exception e) { _retro.Host.Log($"no netplay: {e}"); return (null, "something went wrong"); }
    }

    /// <summary>The party has something else on, or nothing: the game is over.</summary>
    private void OnParty()
    {
        if (_closed || _gone || !_retro.Host.Server.Online) return;
        if (_retro.Host.Server.Party?.Now?.Item.Id == _item.Id) return;
        _gone = true;
        _held?.Dispose();
        _held = null;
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
        // Who follows the host goes on with them.
        var follows = _retro.Host.Server is { Party: { } p, Me.Id: var me } && (p.Locked || p.Follows?.Contains(me) == true);
        await Task.Delay(follows ? 1500 : 5000);
        if (OnTop && !_retro.Host.MenuOpen) _retro.Host.CloseScreen();
    }

    private void Say()
    {
        var info = _far?.Info;
        _note.Text = _gone ? $"{Host} ended the game.\n\n{InHand.Say("Press Back.")}"
            : info is { Paused: true } ? $"{Host} paused {_item.Title}" : $"Joining {Host}'s game\n{_item.Title}";
        // The window of the game lies over the page, so once there is a picture the words are drawn into it.
        var me = _retro.Host.Server.Me?.Id;
        string NameOf(string person) => _retro.Host.Server.People.FirstOrDefault(p => p.Id == person)?.Name ?? "Someone";
        var over = _far?.Connected == false ? $"Connection to {Host} lost. Reconnecting" : info?.Paused == true ? info.By == me && me is not null ? null : $"{(info.By is { } by ? NameOf(by) : Host)} paused the game"
            : _getting ?? (_side is { Coming: true } ? "Taking over" : info?.Pass is { Now: false } to && to.To != me ? $"{NameOf(to.To)} is taking over" : null);
        if (_far is { } line && !_leaving && _lent is null | _arrived)
        {
            var passing = _passes.See(this, info?.Pass, _game.Console, _crowd.Seat);
            line.Passing = passing;
            if (_own is { } o) o.Passing = passing;
        }
        if (over != _over && _far is { } f)
        {
            f.Says = (_over = over) is null ? null : PlayScreen.Drawn(this, over!, null);
            if (_runner is { } r) r.Stays = over is null ? null : PlayScreen.Drawn(this, over, null);
            if (_own is { } w) w.Stays = over is null ? null : PlayScreen.Drawn(this, over, null);
        }
        // Whoever becomes a player hears of it.
        var player = _far?.Mine.Select(s => s.Player).DefaultIfEmpty(-1).First() ?? -1;
        if (player == _player || info is null) return;
        _player = player;
        if (player >= 0) Sounds.Play(Cue.Open);
    }

    /// <summary>What comes over the line is stereo, so only surround hidden in that needs all speakers.</summary>
    private bool AllSpeakers(Around.Plan plan) => plan.Hidden == Audio.Hidden.Yes || GameMenu.ModeOf(_retro, _game).Surround;
    private void Surrounds()
    {
        if (_closed) return;
        _retro.Settings.Of(_game).Surround = true;
        _retro.Settings.Save();
        Refresh();
    }

    private void Refresh()
    {
        if (_far is not { } f) return;
        f.Showing = Showing();
        (f.Filter, f.Mode) = (GameMenu.SoundNow(_retro, _game), GameMenu.ModeOf(_retro, _game));
        var around = GameMenu.AroundOf(_retro, _game);
        f.Distant.Hidden = around.Hidden;
        if (!_closed) _ = _retro.Host.UseSurround(AllSpeakers(around));
        if (_own is { } o) { o.Showing = f.Showing; _ = o.Sound(f.Filter); _ = o.Mode(f.Mode); _ = o.Hidden(around.Hidden); }
        if (_runner is not { } r) return;
        r.Showing = f.Showing;
        _ = r.Sound(f.Filter);
        _ = r.Mode(f.Mode);
        _ = r.Hidden(around.Hidden);
    }

    // ---- The menu ----

    private bool OnTop => !_closed && !_leaving && _held is null && (_lent is null || _arrived) && IsVisible;
    private void Out() { if (_leave is null) _retro.Host.CloseScreen(); else _leave(); }

    private void OpenMenu()
    {
        if (!OnTop || _gone || _far is not { } f || _retro.Host.MenuOpen) return;
        Deafen(true);
        (f.Keys, _keys) = (0, 0);
        if (_side is { } side) side.Rests = Runs;
        _retro.Pads.Taken = false;
        _retro.Host.ShowMenu(Items, _item.Title, null, () =>
        {
            if (_closed || _gone || !OnTop) return;
            Deafen(false);
            if (_side is { } s) s.Rests = false;
            _retro.Pads.Taken = true;
        });
    }

    private HeldOver? _held;
    /// <summary>Holds the box, the manual or a guide over the game, as <see cref="PlayScreen"/> does. The game of the host may go on meanwhile, and is seen again after that.</summary>
    private void Look(Wish what, string? guide)
    {
        if (_closed || _gone || _leaving || _held is not null || _far is not { } f) return;
        _held = new(_retro, this, _game, what, guide, (_runner ?? (Runs ? _own : null))?.Still() ?? f.Still(), () => { _held = null; OnShown(); });
    }

    private IEnumerable<MenuItem> Items()
    {
        yield return new("Resume", () => { }) { Icon = MenuIcons.Play, Help = Runs ? "The game is paused for everyone while this menu is open." : "The game keeps running while this menu is open." };
        yield return new("Leave game", Out, _leave is null ? Then.Leave : Then.Close) { Icon = MenuIcons.Leave, Help = "You stay in the party and can rejoin from Party." };
        if (Runs) yield return new("Give back", () => _side!.Back()) { Icon = MenuIcons.Screen, Help = $"The game continues on {Host}'s PC." };
        else if (_taking || _side is { Coming: true }) yield return new("Cancel take over", () => { _trying?.Cancel(); _side!.Back(); }) { Icon = MenuIcons.Leave };
        else if (_far?.Info is { Takes: not null, Net: null }) yield return new("Take over", TakeOver) { Icon = MenuIcons.Pad, Help = "The game continues on your PC, so your buttons have almost no input lag. Everyone else sees your stream." };
        yield return GameMenu.Filters(_retro, _game, Refresh, null, GameMenu.Sound(_retro, _game, Refresh));
        yield return new("Players", () => { }) { Icon = MenuIcons.People, Value = () => _far is { } f ? Mine(f) : "", Sub = Players, Help = "Who plays, your controller, and the party." };
        yield return GameMenu.Books(_retro, _game, Look);
    }

    private IEnumerable<MenuItem> Players()
    {
        if (_far is { } f)
        {
            yield return new("You are", () => { }, Then.Stay) { Icon = MenuIcons.Pad, Value = () => Mine(f), Help = $"{Host} assigns the players." };
            foreach (var who in Everybody(f)) yield return who;
        }
        yield return new("Assign buttons", () => _retro.Host.Open(new PadsScreen(_retro, _game.Console)), Then.Leave) { Icon = MenuIcons.Settings };
        yield return ShareMenu.Beside(_retro, Beside);
        yield return MenuItem.Heading("Party");
        foreach (var i in PlayersMenu.Invite(_retro)) yield return i;
        yield return new("Leave party", () => { ShareMenu.Ask(_retro, new(PartyDo.Leave)); Out(); }, _leave is null ? Then.Leave : Then.Close) { Icon = MenuIcons.Leave, Help = "You also leave the game." };
        if (_runner is null && _net is null && !Runs && _far is not { Delay: > 0 }) yield break;
        yield return MenuItem.Heading("Connection");
        if (_runner is not null) yield return new("Netplay", () => { }, Then.Stay) { Icon = MenuIcons.About, Value = () => "On", Help = $"The game runs on both PCs. Only button presses are sent." };
        else if (_net is not null && _why is { } why) yield return new("Netplay", () => { }, Then.Stay) { Icon = MenuIcons.About, Value = () => _part < 0 ? "Streamed" : $"Downloading, {Math.Floor(_part * 100):0} %", Help = _part < 0 ? $"The game is streamed from {Host} because {why}." : _served ? $"The game is downloading from the VibeCast server. You see {Host}'s stream until it's ready." : $"The game is downloading from {Host}. You see {Host}'s stream until it's ready. The download is deleted when the party ends." };
        if (Runs) yield return new("Game runs on", () => { }, Then.Stay) { Icon = MenuIcons.About, Value = () => "Your PC", Help = "Your buttons work without any delay from the connection." };
        else if (_runner is null && _far is { Delay: > 0 } d) yield return new("Input lag", () => { }, Then.Stay) { Icon = MenuIcons.About, Value = () => $"{d.Delay} ms", Help = "The time between a button press and seeing it on screen. Under 80 ms feels responsive. A wired connection helps." };
    }

    private static string Mine(Joining f) => string.Join(", ", f.Mine.Select(s => s.Player < 0 ? "Watching" : $"Player {s.Player + 1}").Distinct()) is { Length: > 0 } s ? s : "Watching";

    private IEnumerable<MenuItem> Everybody(Joining f)
    {
        yield return new(Host, () => { }, Then.Stay) { Icon = MenuIcons.Person, Value = () => "Host" };
        foreach (var s in f.Info?.Seats ?? [])
            yield return new(s.Person, () => { }, Then.Stay) { Icon = MenuIcons.Person, Value = () => s.Player < 0 ? "Watching" : $"Player {s.Player + 1}", Help = s.Title };
    }

    public override void OnShown()
    {
        if (_held is not null) return; // That is still over the game.
        if (_far is not { } f || _closed || _gone || _leaving) return;
        _retro.Host.Later(Settle);
        _retro.Pads.For = _game.Console.Id;
        _retro.Pads.Sticks = f.Info?.Sticks ?? false;
        (f.MenuWith, f.Deaf, _retro.Pads.Taken) = (_retro.Settings.MenuWith, false, true);
        Deafen(false);
        if (_side is { } s) s.Rests = false;
    }

    /// <summary>First the game that runs here, for the line goes with the other.</summary>
    private void End()
    {
        _end.Cancel();
        if (!_gone) { Handed(); try { _handed?.Wait(2000); } catch (AggregateException e) { _retro.Host.Log($"take over: {e.InnerException?.Message}"); } }
        DropOwn();
        _side?.Dispose();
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
        if (IsVisible && _began && !_gone) { if (_lent is null) _view.UpdateWindowPos(); SetThreadExecutionState(3); Beside(); Say(); }
    }

    public override void Close()
    {
        if (_closed) return;
        _closed = true;
        _held?.Dispose();
        Room.HeldScene.Forget();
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
        _ = _retro.Host.UseSurround(false);
    }

    // ---- Keyboard and remote ----

    public override bool OnKey(Key key, bool down, bool repeat)
    {
        if (_held is { } held) return held.OnKey(key, down, repeat);
        if (_gone || _far is not { Deaf: false } f || !PlayScreen.Keyboard.TryGetValue(key, out var b)) return false;
        _keys = down ? _keys | 1 << (int)b : _keys & ~(1 << (int)b);
        f.Keys = _keys;
        if (_own is { } o) o.Keys = _keys;
        return true;
    }

    public override bool OnEscape() { if (_held is { } held) return held.OnNav(Nav.Back); if (_gone || _far is null) return false; OpenMenu(); return true; }

    public override bool OnNav(Nav key)
    {
        if (_held is { } held) return held.OnNav(key);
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
        if (_own is { } o) o.Keys = f.Keys;
        await Task.Delay(110);
        if (turn != _pulses) return;
        f.Keys = _keys;
        if (_own is { } r) r.Keys = _keys;
    }

    [System.Runtime.InteropServices.DllImport("kernel32")] private static extern uint SetThreadExecutionState(uint flags);
}
