using WiiRemote = VibeCast.Retro.Remote;
using VibeCast.Core;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace VibeCast.Retro;

/// <summary>A game that runs, over the whole page. The menu lies over it, with the picture of the game standing still behind it.</summary>
internal sealed class PlayScreen : Room.Running
{
    private readonly Retro _retro;
    private readonly Game _game;
    /// <summary>What it goes on with, which can be a shared save, and one's own with all slots.</summary>
    private Saves _saves, _own;
    private Saves In(string slot) => slot == "auto" ? _saves : _own;
    private readonly GameView _view;
    private readonly Room.Lent? _lent;
    /// <summary>What is held over the game while that waits, such as its manual.</summary>
    private HeldOver? _held;
    /// <summary>Something else has the buttons for a moment, with the game waiting: what is held over it, or in the room its console before the button is pressed.</summary>
    private bool _away;
    private readonly Action? _leave, _reach;
    private Task<(byte[] State, BitmapSource? Picture)>? _last;
    private readonly TextBlock _note = Ui.Label("", 26, Ui.Dim);
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private string? _slot;
    private Runner? _runner;
    private bool _wait; // A long start, during which there is nothing but the way back.
    private bool _closed, _starting, _hdr, _front = true, _over;
    private int _keys, _pulses;
    private DateTime _since = DateTime.UtcNow;

    /// <param name="slot">The saved place to go to, or null for the beginning.</param>
    /// <param name="room">The game room, when the game starts there: its window, the screen that it lends, the way back, and what goes to its console to start it again. Null for a page of its own.</param>
    public PlayScreen(Retro retro, Game game, string? slot, (GameView View, Room.Lent Lent, Action Leave, Action Reach)? room = null)
    {
        (_view, _lent, _leave, _reach) = (room?.View ?? new(), room?.Lent, room?.Leave, room?.Reach);
        (_retro, _game, _slot, _saves, _own) = (retro, game, slot, retro.Saves.Of(game), retro.Saves.Own(game));
        if (room is null) Background = Brushes.Transparent; // Until the game is there: see GamesScreen.
        if (room is null)
        {
            Children.Add(_loader = new Loader(game.Title, Telling, [game.Crc], retro.Boxes.Get(game), 0.35, 0.4) { Scale = () => retro.Host.UiScale });
            SizeChanged += (_, _) => Spread();
        }
        _note.HorizontalAlignment = HorizontalAlignment.Center;
        _note.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(_note);
        if (room is null)
        {
            Children.Add(_view);
            _view.Visibility = Visibility.Hidden;
        }
        _view.Mouse += OnMouse;
        _watch.Tick += (_, _) => Watch();
        _count = retro.Pads.All.Count;
        (_crowd, _passes) = (new(retro), new(retro));
        retro.Pads.Changed += OnPads;
        if (_game.Console.Computer) TryFollow(true);
        retro.NetplayChanged += OnNetplay;
        Loaded += (_, _) => Start();
    }

    public override bool Busy => !_closed;

    // ---- Until it runs ----

    private Loader? _loader;
    /// <summary>What is being done until the first picture is there, and how much of it is done when that is known. It can be said from any thread.</summary>
    private (string What, double? Share) _doing = ("Preparing game", null);
    /// <summary>The same, for the room. Null when the game runs, or can't.</summary>
    public override (string, double?)? Doing => _began || _over ? null : (_brief ?? Telling().Item1, _doing.Share);
    /// <summary>The same in fewer words, for a picture that has the name of the game and how much of it is there.</summary>
    private string? _brief;
    private (string, double?) Telling()
    {
        if (_runner is null || _game.Console.Patience <= 60) return _doing;
        var minutes = (int)(DateTime.UtcNow - _since).TotalMinutes;
        return ($"{_doing.What}{(minutes > 0 ? $", for {minutes} {(minutes == 1 ? "minute" : "minutes")} now" : "")}\nPreparing the game for the first time can take several minutes. {InHand.Say("Press Back to leave.")}", _doing.Share);
    }
    public override bool Began => _began;
    private volatile bool _began;

    /// <summary>The first picture is there.</summary>
    private void Begin()
    {
        _began = true;
        if (_game.Console.Patience > 60) Offer();
        Tell();
        if (_loader is not { } l || _closed || _over) return;
        if (_wait) _retro.Pads.Taken = _runner?.Paused == false;
        _wait = false;
        l.Leave(() =>
        {
            Children.Remove(l);
            Background = Brushes.Black;
            _loader = null;
            if (_closed || _over) return;
            _view.Visibility = Visibility.Visible;
            UpdateLayout();
            Settle();
        });
    }

    /// <summary>Over the whole width of a screen that is wider than the page.</summary>
    private void Spread()
    {
        if (_loader is null || ActualWidth <= 0 || _retro.Host.UiScale <= 0 || _retro.Host.Window is not { ActualWidth: > 0 } w) return;
        var side = Math.Max(0, (w.ActualWidth / _retro.Host.UiScale - ActualWidth) / 2);
        _loader.Margin = new Thickness(-side, 0, -side, 0);
    }

    public override Showing Showing() => ShowingOf(_retro, _game);

    /// <summary>How the picture of a game is drawn, as it is chosen now.</summary>
    internal static Showing ShowingOf(Retro retro, Game game)
    {
        var choice = GameMenu.FilterOf(retro, game);
        var all = retro.Host.Filters;
        // Without a filter the pixels are still drawn cleanly, which stretching alone does not.
        var filter = all.FirstOrDefault(f => f.Id == choice.Filter) ?? all.First(f => f.Id == Retro.Plain);
        return new(filter, filter.Values(filter.Id == choice.Filter ? choice : new()), retro.Settings.Of(game).Settings.Shape ?? "tv", retro.Settings.White) { NoEdges = game.Console.Id == "n64" && retro.Settings.Of(game).Settings.AllLines != true };
    }

    private async void Start()
    {
        if (_starting || _closed) return;
        _starting = true;
        try
        {
            Sounds.Stop();
            if (!await Fetched(_game) || !await Unpacking()) return;
            double? part = null;
            var newest = _retro.Saves.Begin(_game, p => part = p);
            // Mostly it is over before anybody could read about it.
            for (var wait = 700; await Task.WhenAny(newest, Task.Delay(wait)) != newest && !_closed; wait = 250) { _doing = ($"Syncing saves from {_retro.Saves.Title}", part); Waiting?.Invoke(); }
            if (await newest is { } wrong) { Fail(wrong); return; }
            _doing = ("Preparing game", null);
            _begun = true;
            if (_closed) { Finish(); return; }
            (_saves, _own) = (_retro.Saves.Of(_game), _retro.Saves.Own(_game));
            // What the newest version of a shared save has is only known now.
            if (_saves.Shared) _slot = _saves.When("auto") is null ? null : "auto";
            _retro.Pads.Taken = _lent is null;
            _retro.Pads.For = _game.Console.Id;
            var (state, card) = _slot is null ? (null, _retro.Settings.Of(_game).Settings.Card) : await Task.Run(() => Read(_slot));
            if (IsDos) await Insert(card);
            var settings = Settings();
            if (Program is not null) settings.Program = Program;
            _retro.Pads.Sticks = Fit.Sticks(_game, settings);
            if (_lent is null && _retro.Settings.Hdr && _retro.Host.Hdr is { Supported: true, On: false }) { _hdr = true; await _retro.Host.UseHdr(true); }
            var around = GameMenu.AroundOf(_retro, _game);
            if (!_closed) await _retro.Host.UseSurround(around.Speakers); // Before the sound starts.
            _six = around.Six && (!Around.IsReal(_game.Console) || await Task.Run(Audio.There) > 2);
            await _retro.Shared.Programs(_game.Console, _gone.Token);
            if (await Task.Run(() => ConsoleFiles.Missing(_retro, _game.Console) ?? Arcade.Missing(_game) ?? WiiU.Missing(_retro, _game)) is { } missing)
            {
                if (_game.Console.Id != "ps3") { Fail(missing); return; }
                if (!await Software(missing)) return;
            }
            // The others see at the same time how it is put into its console. Only what takes minutes to start is first waited for.
            if (_game.Console.Patience <= 60) Offer();
            if (_game.Inside is not null) _doing = ("Unpacking game", null);
            var (rom, saves) = await Task.Run(() => _saves.Prepare(_game, _retro.Host.Data, _discs, settings));
            if (IsMyst && await Task.Run(() => Myst.Missing(rom)) is { } parts) { Fail(parts); return; }
            var mac = IsMac ? await Task.Run(() => Mac.Plan(_retro, _game, settings, _discs)) : null;
            if (IsMac && mac is null) { _retro.Host.Log($"{_game.Title}: no disk with a system for the Mac among {_retro.Library.Games.Count(g => g.Console.Id == Mac.Id)}"); Fail(Mac.NoSystem); return; }
            if (mac?.From is { } from && !await Fetched(from)) return;
            if (mac?.Packed is { } packed)
            {
                var at = packed.Discs.Count > 1 ? packed.Discs.ToList().IndexOf(mac.Disks[0]) : 0;
                var open = await _retro.Unpacked.Open(packed, null, _gone.Token);
                mac = mac with { Disks = [open[Math.Max(0, at)], .. mac.Disks.Skip(1)] };
            }
            if (mac is { From: not null } or { Disks.Count: > 1 }) mac = mac with { Disks = [await Task.Run(() => MacExtras.Start(mac.Disks[0], mac.Disks.Skip(1), Mac.Others(_retro, _game, _gone.Token), _retro.Host.Data, _retro.Host.Log)), .. mac.Disks.Skip(1)] };
            if (mac is not null) rom = Mac.List(saves, mac.Disks);
            var opens = mac is null ? null : await Task.Run(() => mac.Opens(_game, settings));
            if (mac is { From: not null } && opens is not null && settings.Program is null && MacApps.Installs(opens))
            {
                var library2 = Path.Combine(_retro.Host.Folder, mac.Library);
                var installing = Task.Run(() => MacInstall.Installed(mac.Disks[0], saves, _game.Title) is not null || state is null && !MacInstall.Asks(mac.Disks.Skip(1), opens) && MacInstall.Run(library2, mac.Disks, saves, _retro.Host.Data,
                    Mac.Options(_game, new GameSettings { Speed = "4" }, _retro.Host.Data, mac.Second, opens), _game.Title, _retro.Host.Log, _gone.Token));
                for (var wait = 500; await Task.WhenAny(installing, Task.Delay(wait)) != installing; wait = 500)
                {
                    (_doing, _brief) = (($"Installing {_game.Title} (first time only)", null), "Installing (first time only)");
                    Waiting?.Invoke();
                }
                try { if (await installing) opens = await Task.Run(() => MacInstall.Installed(mac.Disks[0], saves, _game.Title)); }
                catch (OperationCanceledException) { Finish(); return; }
                // The person sees the installer then, and answers it.
                catch (Exception e) { _retro.Host.Log($"{_game.Title} was not installed: {e.Message}"); }
                (_doing, _brief) = (("Preparing game", null), null);
            }
            if (mac is not null) _retro.Host.Log($"{_game.Title}: {(opens is null ? "the Mac desktop" : "opens " + opens.Path)}");
            if (_closed) return;
            if (_lent is null)
            {
                // During a long start there is the way back, also on a controller.
                if (_wait = _game.Console.Patience > 60) _retro.Pads.Taken = false;
                UpdateLayout();
                Settle();
            }
            _doing = (state is null ? $"Starting the {_game.Console.Name}" : "Resuming game", null);
            var library = Path.Combine(_retro.Host.Folder, mac?.Library ?? (IsMyst ? Myst.Library : _game.Console.Library));
            var system = IsMyst ? Myst.Folder(_retro) : ConsoleFiles.Folder(_retro, _game.Console); // First, since the intro is in what this brings there.
            var intro = state is null && Intro;
            var session = new Session(_game.Console, _game.Console.Hands ? Path.Combine(saves, Path.GetFileNameWithoutExtension(rom)) : null, Fit.Ahead(_game, settings), library, rom, saves, system, mac is null ? Shaders.Named(_game.Console, Around.Asked(Fit.Options(_game, settings, _retro.Pads.All.Count, intro), _game, _six), _retro.Host.Data, _retro.Host.Folder) : Mac.Options(_game, settings, _retro.Host.Data, mac.Second, opens), Fit.First(_game, settings), Fit.Second(_game, settings, _retro.Pads.All.Count), _retro.Host.Hdr.On, settings.Volume ?? 100, GameMenu.SoundNow(_retro, _game), Fit.Finer(_game, settings), _retro.Settings.Of(_game).Edges, Fit.Unswept(_game));
            _core = await Task.Run(() => Far.Netplay.Mark(library));
            if (_closed) return;
            var runner = _runner = new Runner(session, _view.Handle, _retro.Pads, Showing(), _retro.Host.Log, _lent) { Deaf = _lent is not null, Taken = () => _retro.Host.ButtonsTaken };
            _ = runner.Mode(GameMenu.ModeOf(_retro, _game));
            _ = runner.Hidden(around.Hidden);
            runner.Surrounds += () => _retro.Host.Later(() => { if (!_closed && _runner == runner) Surrounds(); });
            runner.Shares = _sharing;
            if (_sharing?.Net is not null) Apply();
            runner.Failed += why => _retro.Host.Later(() => Fail(_game.Console.Id == Arcade.Id && why == Runner.Refused ? Arcade.Refused(_game) : why));
            runner.Over += () => _retro.Host.Later(() => { if (_runner == runner) Quit(); });
            runner.MenuAsked += () => _retro.Host.Later(OpenMenu);
            runner.Screens = settings.Screens;
            runner.OtherScreen += () => _retro.Host.Later(() => { if (!_closed && _runner == runner) SwapScreens(); });
            runner.TooFast += () => _retro.Host.Later(() => { if (!_closed && _runner == runner) Say("Fast forward isn't available during netplay"); });
            runner.Minute += (s, picture) => Task.Run(() => Keep("auto", s, picture));
            (runner.Sticks, runner.Aim, runner.Pointer.Speed) = (Fit.Sticks(_game, settings), settings.Aim, settings.Pointer);
            runner.MenuWith = _retro.Settings.MenuWith;
            _tell = () => _retro.Host.Later(() => { if (!_closed && _runner == runner && !(InHand.With == Hand.Remote && Introduce()) && _retro.Settings.Hints()) runner.Say(Drawn(MenuButton.Say(_retro.Settings.MenuWith, _game.Console, _retro.Pads.Used))); });
            runner.Started += () => _retro.Host.Later(() => { if (_runner == runner) Begin(); });
            if (_lent is null) runner.Started += _tell;
            else if (_powered) runner.Paused = false;
            if (state is not null) _ = runner.Restore(state, In(_slot!).Disc(_slot!)).ContinueWith(t =>
            {
                if (t.Result) return;
                _retro.Host.Log("a saved place could not be read");
                _retro.Host.Later(() => { if (_runner != runner || _closed) return; if (_saves.Shared) _retro.Saves.Broke(_game); Say("Couldn't load this save. It may be from another version of the emulator"); });
            }, TaskContinuationOptions.OnlyOnRanToCompletion);
            _mouse = UsesMouse(session.Port1, session.Port2) || Pointing(settings);
            if (_lent is null) _view.TakeMouse(_mouse);
            _since = DateTime.UtcNow;
            if (_lent is null) _watch.Start();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _retro.Host.Log($"{_game.File} did not start: {e.Message}");
            Fail("Couldn't read the game file. Check that its drive is connected.");
        }
    }

    /// <summary>A game of the server comes here first, unless it did before. False when it did not, or nobody waits for it any more.</summary>
    private async Task<bool> Fetched(Game game)
    {
        if (!_retro.Shared.Owns(game)) return true;
        var part = 0.0;
        var task = _retro.Shared.Fetch(game, p => part = p, _gone.Token);
        // Small ones are here before anybody could read about it.
        for (var wait = 500; await Task.WhenAny(task, Task.Delay(wait)) != task; wait = 250)
        {
            if (_closed) break;
            (_doing, _brief) = (($"Downloading {game.Title} from {_retro.Shared.Title}\n{part:P0}", part), $"Downloading from {_retro.Shared.Title}");
            Waiting?.Invoke();
        }
        try { await task; }
        catch (OperationCanceledException) when (_gone.IsCancellationRequested) { }
        catch (Exception e) when (Shared.IsTrouble(e)) { _retro.Host.Log($"{game.Title} can't be fetched: {e.Message}"); Fail(Shared.Why(e)); return false; }
        (_doing, _brief) = (("Preparing game", null), null);
        return !_closed && !_leaving;
    }

    /// <summary>Offers to fetch the system software of the PlayStation 3 from Sony. False when it is still missing, which was said then, or nobody waits any more.</summary>
    private async Task<bool> Software(string missing)
    {
        var wanted = new TaskCompletionSource<bool>();
        _retro.Host.ShowMenu(() =>
        [
            new("Download from Sony", () => wanted.TrySetResult(true)) { Icon = MenuIcons.Chip, Help = "PlayStation 3 games need the console's system software. It's free, about 200 MB, and only has to be downloaded once." },
            new("Cancel", () => wanted.TrySetResult(false)) { Icon = MenuIcons.Previous },
        ], "PlayStation 3 system software", null, () => _retro.Host.Later(() => wanted.TrySetResult(false)));
        using var gone = _gone.Token.Register(() => wanted.TrySetResult(false));
        if (!await wanted.Task) { if (!_closed && !_leaving) Fail(missing); return false; }
        var part = 0.0;
        var task = Task.Run(() => SystemSoftware.Fetch(SystemSoftware.Place(_retro), p => part = p, _gone.Token));
        do
        {
            if (_closed) break;
            (_doing, _brief) = (($"Downloading the PlayStation 3 system software from Sony\n{part:P0}", part), "Downloading system software");
            Waiting?.Invoke();
        } while (await Task.WhenAny(task, Task.Delay(250)) != task);
        try { await task; }
        catch (OperationCanceledException) when (_gone.IsCancellationRequested) { return false; }
        catch (Exception e) when (SystemSoftware.IsTrouble(e)) { _retro.Host.Log($"the system software of the PlayStation 3 can't be fetched: {e.Message}"); Fail(SystemSoftware.Why(e)); return false; }
        (_doing, _brief) = (("Preparing game", null), null);
        return !_closed && !_leaving;
    }

    /// <summary>Discs in an archive are unpacked the first time. False when they can't be, or nobody waits for them any more.</summary>
    private async Task<bool> Unpacking()
    {
        if (!Unpacked.Needs(_game)) return true;
        var part = 0.0;
        var task = _retro.Unpacked.Open(_game, p => part = p, _gone.Token);
        for (var wait = 300; await Task.WhenAny(task, Task.Delay(wait)) != task; wait = 250)
        {
            if (_closed) break;
            (_doing, _brief) = (($"Unpacking {_game.Title} (first time only)\n{part:P0}", part), "Unpacking (first time only)");
            Waiting?.Invoke();
        }
        try { _discs = await task; }
        catch (OperationCanceledException) when (_gone.IsCancellationRequested) { return false; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _retro.Host.Log($"{_game.Title} can't be unpacked: {e.Message}{(e.InnerException is { } from ? $" ({from.GetType().Name}: {from.Message})" : "")}");
            Fail(e is CantUnpack ? e.Message : "Couldn't unpack this game: " + e.Message);
            return false;
        }
        (_doing, _brief) = (("Preparing game", null), null);
        return !_closed && !_leaving;
    }
    /// <summary>Where they are then.</summary>
    private IReadOnlyList<string>? _discs;
    private readonly CancellationTokenSource _gone = new();
    /// <summary>It takes more than a moment. The room shows <see cref="Doing"/> then.</summary>
    public event Action? Waiting;

    private Action? _tell;
    private bool _mouse, _powered, _arrived, _leaving;
    private void OnMouse(int x, int y, bool left, bool right) => _runner?.MoveMouse(x, y, left, right);

    // ---- In the room ----

    /// <summary>It did not start, or it stopped: the room says so. With the reason.</summary>
    public event Action<string>? Failed;
    /// <summary>Its console was turned on.</summary>
    public override void Power()
    {
        _powered = true;
        if (_runner is { } r) r.Paused = false;
        if (_sharing is { } s) s.Paused = false;
    }

    /// <summary>In the room somebody goes to the console first, and presses its button there or not. The game waits meanwhile.</summary>
    private void Reach()
    {
        if (!OnTop) return;
        _away = true;
        _view.TakeMouse(false); // It is for the button now.
        _reach!();
    }

    public override void Again()
    {
        if (_closed || _leaving || _runner is not { } r) return;
        // From here on it is as before it arrived, and the buttons are not for it.
        _away = _arrived = false;
        _watch.Stop();
        (r.Keys, _keys, r.Deaf) = (0, 0, true);
        _retro.Pads.Taken = false;
    }

    private bool Intro => ConsoleFiles.Intro(_retro.Host.Data, _retro.Settings, _game);

    /// <summary>The button is down. In the room the console stands still until it is up again.</summary>
    public override async void Reset()
    {
        if (_closed || _leaving || _runner is not { } r) return;
        await Home();
        if (_reach is not null) r.Paused = true;
        // A game that went on from a saved place was started without the intro. Now it is as if the console was turned on.
        var options = _game.Console.Id == "psx" ? Fit.Options(_game, _retro.Settings.Of(_game).Settings, Playing, Intro) : null;
        _ = r.Do(c => { if (options is not null) c.Options(options); c.Reset(); return true; });
    }

    /// <summary>It fills the screen, so from now on the buttons are for it. It is the one that was played last, which gives it another place on the wall: now, while nobody sees that.</summary>
    public override void Arrive()
    {
        if (_closed || _leaving || _runner is not { } r) return;
        _retro.Settings.Of(_game).Played = DateTime.UtcNow;
        _retro.Settings.Save();
        _arrived = true;
        r.Deaf = false;
        _retro.Pads.Taken = true;
        _view.TakeMouse(_mouse);
        _since = DateTime.UtcNow;
        _front = true;
        _watch.Start();
        _tell?.Invoke();
        if (!_retro.Host.InFront && _wasFront) { Pause(true); Autosave(); }
    }

    /// <summary>The camera goes back into the room. The game is still seen there for a moment, but this is where it goes on next time.</summary>
    public override void Leave()
    {
        if (_leaving) return;
        _leaving = true;
        _held?.Dispose();
        if (_runner is { } now) _last = Now(now, _hands, 1500);
        Unshare(true);
        _watch.Stop();
        _retro.Pads.Taken = false;
        _view.TakeMouse(false);
        if (_runner is not { } r) return;
        if (_arrived && !r.Paused) Count();
        (r.Keys, _keys, r.Deaf, r.Paused) = (0, 0, true, false);
    }

    /// <summary>
    /// Gives the window of the game its place and size now. WPF does that only when something is laid out again, which can be never, and by where
    /// the page is at that moment: so the page doesn't grow into view as others do.
    /// </summary>
    private void Settle()
    {
        if (_closed || _lent is not null) return;
        RenderTransform = Transform.Identity;
        _view.UpdateWindowPos();
        _view.Measure();
    }

    // ---- The sound card of a PC ----

    /// <summary>The one in the PC that runs, which is not always the one that was chosen last. Null for the usual one.</summary>
    private string? _card;
    /// <summary>For DOS, a program that is started instead of the game, such as the one that sets up its sound. The game itself is then left where it was.</summary>
    public string? Program { get; init; }

    /// <summary>What was chosen for this game, with what is in its PC now.</summary>
    private GameSettings Settings()
    {
        var s = _retro.Settings.Of(_game).Settings;
        if (!IsDos) return s;
        s = s.Copy();
        s.Card = _card;
        return s;
    }

    /// <summary>Puts a card into the PC before it is turned on. When what it needs is not there, it gets the usual one.</summary>
    private async Task Insert(string? card)
    {
        var folder = ConsoleFiles.Folder(_retro, _game.Console);
        if (card is not null && !await Task.Run(() => { SoundCard.Prepare(card, folder, _retro.Host.Log); return SoundCard.Ready(card, folder) || GameMenu.FindCard(_retro); }))
        {
            Say($"{SoundCard.Of(card)?.Name} isn't available. Using the default sound card");
            card = null;
        }
        _card = card;
    }

    /// <summary>A saved place, and the card in the PC then.</summary>
    private (byte[]? State, string? Card) Read(string slot) => In(slot).Read(slot) is not { } state ? (null, null) : IsDos ? SoundCard.Unmark(state) : (state, null);

    /// <summary>Turns the PC on again with another card. What the game itself has saved is there.</summary>
    private async Task Rebuild(string? card)
    {
        if (_runner is not { } r) return;
        await Insert(card);
        var s = Settings();
        // The game asks anew which card is there.
        await Task.Run(() => Dos.Listed(_game, _retro.Host.Data, s));
        await r.Rebuild(Around.Asked(Fit.Options(_game, s, Playing, Intro), _game, _six));
    }

    private bool IsDos => _game.Console.Id == Dos.Id && !IsMyst;
    private bool IsMyst => Myst.Is(_game);
    private bool IsMac => _game.Console.Id == Mac.Id;
    /// <summary>The mouse points at the screen like the remote of a Wii.</summary>
    private bool Pointing(GameSettings s) => _game.Console.Id == WiiRemote.Id && WiiRemote.Points(WiiRemote.KindOf(_game, s));
    private bool UsesMouse(Device one, Device two) => _game.Console.Computer || _game.Console.Id == WiiU.Id && _retro.Settings.Of(_game).Settings.Screens is not null || one == Device.Mouse || two is Device.Mouse or Device.SuperScope;

    /// <summary>The game was quit in the game itself. There is no place to continue from then, so the next time it starts from its beginning.</summary>
    private void Quit()
    {
        if (_closed || _leaving) return;
        if (Program is null && !IsMyst) _saves.Delete("auto"); // Myst can be left by its own menu, in the middle of the game.
        if (_leave is null) _retro.Host.CloseScreen(); else _leave();
    }

    private void Fail(string why)
    {
        if (_closed) return;
        _retro.Pads.Taken = false;
        _over = true;
        Unshare(true);
        if (_lent is not null) { Failed?.Invoke(why); return; }
        _view.Visibility = Visibility.Collapsed;
        Children.Remove(_loader);
        _loader = null;
        Background = Brushes.Black;
        _note.Text = why + "\n\n" + InHand.Say("Press Back.");
        _note.TextAlignment = TextAlignment.Center;
        _note.MaxWidth = 1100;
        _note.TextWrapping = TextWrapping.Wrap;
    }

    private bool _begun;
    private void Finish() { if (!_begun) return; _begun = false; _retro.Saves.Ended(_game, _with); }
    /// <summary>Who else held a controller, for the list of those who played a shared save.</summary>
    private readonly HashSet<string> _with = [];
    private string? _core;

    private bool Keep(string slot, byte[] state, BitmapSource? picture)
    {
        if (!_game.Console.Moments || Program is not null) return false;
        try { In(slot).Write(slot, IsDos ? SoundCard.Mark(state, _card) : state, picture, _runner?.Disc ?? 0, _core); return true; }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { _retro.Host.Log($"a save could not be written: {e.Message}"); return false; }
    }

    /// <summary>A line of text as the game's thread can draw it, in the pixels of this screen.</summary>
    private Words Drawn(string text) => Drawn(this, text, _retro.Pads.Used);

    /// <summary>Pixels of the screen for each of the 1080 that a page is high.</summary>
    internal static double ScaleOf(Visual at) => PresentationSource.FromVisual(at) is { CompositionTarget: { } t } s ? at.TransformToAncestor(s.RootVisual).TransformBounds(new Rect(0, 0, 100, 100)).Height / 100 * t.TransformToDevice.M22 : 1;

    internal static Words Drawn(Visual at, string text, Pad? used)
    {
        var line = Pieces.OneLine(text, 27, bold: true);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (used is { Known: true, Style: not PadStyle.Other } pad) row.Children.Add(new PadPicture(pad.Style) { Height = 58, Margin = new Thickness(0, -6, 20, -6) });
        line.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(line);
        return Drawn(at, row);
    }

    internal static Words Drawn(Visual at, FrameworkElement row)
    {
        var scale = ScaleOf(at);
        var box = new Border { Padding = new Thickness(30, 15, 30, 17), CornerRadius = new CornerRadius(33), Background = Pieces.Solid(Color.FromArgb(0xD8, 0x12, 0x13, 0x18)), Child = row };
        box.Measure(new Size(1600, 200));
        box.Arrange(new Rect(box.DesiredSize));
        var picture = new RenderTargetBitmap((int)Math.Ceiling(box.ActualWidth * scale), (int)Math.Ceiling(box.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(box);
        var pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
        picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
        return new(pixels, picture.PixelWidth, picture.PixelHeight);
    }

    // ---- The menu ----

    private bool OnTop => !_closed && !_leaving && !_away && (_lent is null || _arrived) && IsVisible;

    private void Pause(bool on)
    {
        if (_runner is not { } r || r.Paused == on) return;
        if (on) Count();
        else _since = DateTime.UtcNow;
        (r.Keys, _keys) = (0, 0);
        _retro.Pads.Taken = !on;
        r.Paused = on;
        if (_sharing is { } s) s.Paused = on;
        if (on) Tidy.WhilePaused(() => r.Paused && _hands is not { Stand: not Far.Stand.Here }, () => _retro.Host.Idle); // Nothing stands still while the game moves to another PC.
    }

    /// <summary>Adds the time since it went on to what was played.</summary>
    private void Count()
    {
        var record = _retro.Settings.Of(_game);
        record.Seconds += (long)Math.Max(0, (DateTime.UtcNow - _since).TotalSeconds);
        record.Played = _since = DateTime.UtcNow;
        record.Edges = _runner?.Edges ?? record.Edges;
        _retro.Settings.Save();
    }

    private void OpenMenu()
    {
        if (!OnTop || _over || _wait || _runner is null || _retro.Host.MenuOpen) return;
        Pause(true);
        HeldOver.Prepare(_retro, _game);
        _retro.Host.ShowMenu(Items, "Paused", LibraryScreen.CardOf(_retro, _game), () => { if (OnTop) Pause(false); });
    }

    /// <summary>Holds the box, the manual or a guide over the game. The menu is there again when that is away.</summary>
    private void Look(Wish what, string? guide)
    {
        if (_closed || _leaving || _held is not null || _runner is not { } r) return;
        _away = true;
        _view.TakeMouse(false);
        _held = new(_retro, this, _game, what, guide, r.Still(), () => { _held = null; if (!_closed && !_leaving) OnShown(); });
    }

    /// <summary>
    /// Each line is a button of VibeCast's bar, which shows up to eight of them at once. What only some games have comes after the others as long as there is
    /// room, and else is at the top of the game's settings.
    /// </summary>
    private IEnumerable<MenuItem> Items()
    {
        List<MenuItem> all = [new("Resume", () => { }) { Icon = MenuIcons.Play }];
        all.Add(ExitItem());
        if (_hands is { Stand: not Far.Stand.Here } hands) all.Add(new("Take back", hands.Back) { Icon = MenuIcons.Pad, Value = () => NameOf(hands.Person ?? ""), Help = "The game continues on your PC." });
        all.Add(SaveItem());
        all.Add(GameMenu.Filters(_retro, _game, Refresh, TryFilters, GameMenu.Sound(_retro, _game, Refresh, _runner?.Speakers ?? 0)));
        all.Add(PlayersMenu.Item(_retro, _game.Console, _sharing, PartyLines));
        all.Add(GameMenu.Books(_retro, _game, Look));
        var room = Math.Max(0, GameMenu.Most - 1 - all.Count);
        all.AddRange(Special().Take(room));
        all.Add(new("Game settings", () => { }) { Icon = MenuIcons.Settings, Sub = () => Special().Skip(room).Concat(GameMenu.Settings(_retro, _game, Apply, IsDos ? GameMenu.Card(_retro, _game, () => _card, () => _ = Rebuild(_retro.Settings.Of(_game).Settings.Card)) : null)) });
        return all;
    }

    /// <summary>Right beside Resume. Consoles without save states ask first, for there a press by mistake would cost what wasn't saved in the game.</summary>
    private MenuItem ExitItem()
    {
        void Exit() { if (_leave is null) _retro.Host.CloseScreen(); else _leave(); }
        var then = _leave is null ? Then.Leave : Then.Close;
        if (IsMyst || _game.Console.Moments) return new("Exit game", Exit, then) { Icon = MenuIcons.Leave, Help = IsMyst ? "Your progress is saved. Next time, you continue at the linking book of the Age you're in." : "You can continue from here next time." };
        const string help = "Save in the game first. Save states aren't available for this console.";
        return new("Exit game", () => { }) { Icon = MenuIcons.Leave, Help = help, Sub = () =>
        [
            new("Cancel", () => { }) { Icon = MenuIcons.Previous, Help = "Continue playing." },
            new("Exit game", Exit, then) { Icon = MenuIcons.Leave, Help = help },
        ] };
    }

    /// <summary>Saving, loading and the reset button. The reset asks first: at the console in the game room, and here otherwise.</summary>
    private MenuItem SaveItem()
    {
        const string kept = "Unsaved progress will be lost.";
        var reset = _reach is not null ? new MenuItem("Reset", Reach, Then.Leave) { Icon = MenuIcons.Restart, Help = "Opens the console view, where you can press Reset or cancel. " + kept }
            : new("Reset", () => { }) { Icon = MenuIcons.Restart, Help = "Restarts the game. Asks first.", Sub = () =>
            [
                new("Cancel", () => { }) { Icon = MenuIcons.Previous, Help = "Continue playing." },
                new("Reset game", Reset) { Icon = MenuIcons.Restart, Help = "Restarts the game, like the console's Reset button. " + kept },
            ] };
        if (!_game.Console.Moments) return reset;
        return new("Save, load, reset", () => { })
        {
            Icon = MenuIcons.Save, Help = "Save or load your position, or restart the game.", Sub = () =>
            [
                new("Save", () => _retro.Host.Open(new SavesScreen(_retro, _game, SaveTo, Resume)), Then.Leave) { Icon = MenuIcons.Save, Help = IsMyst ? "Saves your progress. Loading it takes you to the linking book of the Age you were in. Not available during videos." : "Saves your exact position." },
                new("Load", () => _retro.Host.Open(new SavesScreen(_retro, _game, GoTo, running: true)), Then.Leave) { Icon = MenuIcons.Update, Help = _retro.Saves.Shareable(_game) ? "Your saves and shared saves." : "Loads a saved position." },
                reset,
            ],
        };
    }

    /// <summary>What only some games have, the most wanted first.</summary>
    private IEnumerable<MenuItem> Special()
    {
        if (_runner?.Discs > 1) yield return new("Change disc", () => { }) { Icon = MenuIcons.Update, Value = () => $"{_runner?.Disc + 1} of {_runner?.Discs}", Help = "Use this when the game asks for another disc.",
            Sub = () => Enumerable.Range(0, _runner?.Discs ?? 0).Select(i => new MenuItem($"Disc {i + 1}", async () => { await Home(); _ = _runner?.Insert(i); }, Then.Close, _runner?.Disc == i) { Radio = true }) };
        if (IsDos)
        {
            yield return new("On-screen keyboard", () => Pulse(Button.L3), Then.Close) { Icon = MenuIcons.Rows, Help = "Type without a keyboard and change disks. On a controller, press the left stick." };
            yield return new("Start other program", () => _runner?.Choose(), Then.Close) { Icon = MenuIcons.Update, Help = "Restarts the PC and lists its programs, such as the sound setup." };
        }
        if (IsMyst) yield return new("Controls", () => { }) { Icon = MenuIcons.Pad, Help = "What the buttons do in Myst.", Sub = Myst.Controls };
        if (IsMac) yield return new("Type text", Write, Then.Leave) { Icon = MenuIcons.Rows, Help = "Opens the on-screen keyboard." };
    }

    // ---- For others ----

    private Far.Sharing? _sharing;
    /// <summary>How many play, with those who joined from elsewhere.</summary>
    private int Playing => _sharing is { } s ? Math.Max(s.Ordered ? 1 : _retro.Pads.All.Count, s.Sides.Select(p => p.Player + 1).DefaultIfEmpty(0).Max()) : _retro.Pads.All.Count;

    /// <summary>From now on it can be shared.</summary>
    private void Offer()
    {
        if (_closed || _offered) return;
        _offered = true;
        _retro.Host.Server.Changed += ForAll;
        _retro.PartyLines = PartyLines;
        ForAll();
    }
    private bool _offered;
    private IEnumerable<MenuItem> PartyLines() => Far.ShareMenu.Lines(_retro, _game.Console, () => _sharing, () => { _alone = null; ForAll(); }, () => _hands);
    /// <summary>What is to be said over the picture, once there is one.</summary>
    private string? _news;
    private async void Tell()
    {
        await Task.Delay(300); // After how the menu opens, which is said at the same moment.
        if (_news is not { } text || _closed) return;
        _news = null;
        Say(text);
    }
    private void Say(string text) { if (_began && _runner is { } r) r.Say(Drawn(text)); else _news = text; }

    /// <summary>What the host of a party plays is on for everybody, as films are. Also when the others come while it runs.</summary>
    private void ForAll()
    {
        if (_closed || _over || _leaving || _asking || _sharing is not null || _retro.Host.Server is not { Online: true, Me: { } me, Party: { Members.Count: > 1 } party } || party.Host != me.Id || party.Id == _alone) return;
        Share($"Now playing for everyone: {_game.Title}");
    }
    /// <summary>The party for which this game was taken off again, or that went on to something else.</summary>
    private string? _alone;
    private bool _asking;

    /// <summary>Puts this game on for the party, or starts a party with it.</summary>
    private async void Share(string say)
    {
        if (_sharing is not null || _asking) return;
        _asking = true;
        try { await Put(say); }
        finally { _asking = false; }
    }

    private async Task Put(string say)
    {
        var server = _retro.Host.Server;
        var key = Far.HostGames.KeyOf(_game);
        Party? party;
        try { party = (await server.Ask<ServerState>(System.Net.Http.HttpMethod.Post, "v1/party", new PartyAsk(PartyDo.Play, Item: new("", PartyItem.Game, key, _game.Title, null, "")))).Party; }
        catch (Exception e) when (Shared.IsTrouble(e)) { _alone = server.Party?.Id; Say(e is ServerRefused ? e.Message : "The VibeCast server isn't responding"); return; }
        if (_closed || _over || _leaving || _sharing is not null) { Far.ShareMenu.Ask(_retro, new(PartyDo.Stop)); return; }
        var sharing = _sharing = new(server, _game, key, _runner?.Sticks ?? Fit.Sticks(_game, _retro.Settings.Of(_game).Settings), id => server.People.FirstOrDefault(p => p.Id == id)?.Name ?? "Someone", () => _retro.Pads.All.Select(p => p.Player), _retro.Host.Log) { Paused = _began && _runner is { Paused: true } };
        sharing.Changed += () => _retro.Host.Later(() => { if (!_closed && _sharing == sharing) OnShared(); });
        if (Far.Over.Knows(_game.Console))
        {
            var hands = _hands = new(sharing, _game.Console, () => _runner, _retro.Host.Log);
            sharing.Shaken = m => { if (m.Length == 4 && sharing.Mine(0) == m[1]) _retro.Pads.Shake(0, m[2] / 255f, m[3] / 255f); };
            hands.Lost += why => _retro.Host.Later(() => { if (!_closed && _hands == hands) Say($"{why} The game continues on your PC"); });
            hands.Declined += (person, why) => _retro.Host.Later(() => { if (!_closed && _hands == hands) Say($"{NameOf(person)} couldn't take over: {why.Replace("this PC", "their PC")}. The game stays where it is"); });
            hands.Moments += all => _retro.Host.Later(() => Moment(hands, all));
        }
        (_known, _leader, _owed, _weighed) = (false, server.Me?.Id, null, false);
        server.Changed += OnParty;
        OnParty();
        if (_runner is { } r) r.Shares = sharing;
        OnNetplay();
        Say(_game.Console.Players > 1 && server.Me is { } me && party?.PlayerOf(me.Id) is { } at && Far.Places.Player(at, Math.Min(5, _game.Console.Players)) < 0 ? $"{say}. You're watching, because others come first in the party's player order." : say);
        // Somebody may have asked for it.
        foreach (var wish in server.Party?.Queue.Where(i => i.App == PartyItem.Game && i.Key == _game.Id) ?? []) Far.ShareMenu.Ask(_retro, new(PartyDo.Drop, wish.Id));
    }

    /// <summary>Whether the others run the game too, as it is chosen now.</summary>
    private async void OnNetplay()
    {
        if (_sharing is not { } s) return;
        var settings = _retro.Settings.Of(_game).Settings;
        Far.NetGame? net = null;
        if ((_retro.Settings.Netplay || _retro.Settings.TakeOver) && Far.Netplay.Knows(_game.Console) && Far.Netplay.Plugs(Fit.First(_game, settings), Fit.Second(_game, settings, Playing)))
            try
            {
                var (program, system) = (Path.Combine(_retro.Host.Folder, _game.Console.Library), ConsoleFiles.Folder(_retro, _game.Console));
                net = new(_game.Id, await Task.Run(() => Far.Netplay.Mark(program, _game.Console, system)));
                await Task.Run(s.Lend);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { _retro.Host.Log($"{(net is null ? "no netplay" : "the game can't be lent")}: {e.Message}"); }
        // It may have been chosen anew meanwhile.
        if (_closed || _sharing != s) return;
        s.Takes = _retro.Settings is { TakeOver: true, Netplay: false } ? net : null;
        _weighed = true;
        Lead();
        if (s.Takes is null) _hands?.Back();
        if (!_retro.Settings.Netplay) net = null;
        if (s.Net == net) return;
        s.Net = net;
        Apply();
    }

    private int _playing;
    /// <summary>Somebody came, went or changed places. A third player plugs the adapter in.</summary>
    private void OnShared() { foreach (var p in _sharing?.Sides ?? []) if (p.Player >= 0 && p.Person != _retro.Host.Server.Me?.Id) _with.Add(p.Person); if (Playing is var now && now != _playing) { _playing = now; Apply(); } Lead(); Beside(); Passes(); }

    // ---- When somebody else goes on with it ----

    /// <summary>The party's host as it was last, and one who became it and doesn't have the game yet.</summary>
    private string? _leader, _owed;
    /// <summary>It is known whether others may run the game.</summary>
    private bool _weighed;

    /// <summary>The game goes to whoever becomes the party's host, once they have it on screen. When it can't, both hear why.</summary>
    private void Lead()
    {
        if (_closed || _leaving || _sharing is not { } s || _retro.Host.Server is not { Online: true, Party: { } party, Me: { } me }) return;
        if (party.Host != _leader) (_leader, _owed) = (party.Host, party.Host);
        if (_owed is not { } to) return;
        if (to == me.Id) { _owed = null; _hands?.Back(); return; }
        // In netplay it runs on their PC already.
        if (!_weighed || s.Others.Find(o => o.Person == to) is not { Person: not null } other) return;
        if (s.Net is not null) { _owed = null; return; }
        if (_hands is not { } hands) { Stays($"{_game.Console.Name} games can't move to another PC"); return; }
        if (s.Takes is null) { Stays(_retro.Settings.TakeOver ? "this game can't move to another PC" : "letting players take over is turned off"); return; }
        if (hands.Stand is not (Far.Stand.Here or Far.Stand.Away)) return; // It is on its way somewhere, and then there is news again.
        _owed = null;
        if (hands.Number != other.Number) hands.Offer(other.Number);

        void Stays(string why)
        {
            _owed = null;
            _retro.Host.Log($"{_game.Title} stays here with another host: {why}");
            s.ToOne(other.Number, Far.Over.Stays, 0, System.Text.Encoding.UTF8.GetBytes(why));
            Say($"{NameOf(to)} is the host now, but the game stays on your PC: {why}");
        }
    }

    private Far.HostSide? _hands;
    private readonly Far.PassingOver _passes;
    private bool _elsewhere;
    private long _kept;
    private string? _stays;

    /// <summary>What is seen of a game that goes over to somebody else, or that somebody else has paused.</summary>
    private void Passes()
    {
        if (_runner is not { } r) return;
        r.Passing = _passes.See(this, _sharing?.Pass, _game.Console, _crowd.Seat);
        var there = _hands is { Stand: Far.Stand.Away or Far.Stand.Returning };
        if (_elsewhere && !there) Apply(); // It came back with the options that it had there.
        _elsewhere = there;
        var says = _sharing is { PausedThere: true, Paused: false } && _hands?.Person is { } by ? $"{NameOf(by)} paused the game" : null;
        if (says == _stays) return;
        r.Stays = (_stays = says) is null ? null : Drawn(says!);
    }
    private string NameOf(string person) => _retro.Host.Server.People.FirstOrDefault(p => p.Id == person)?.Name ?? "Someone";

    /// <summary>Where it stands on the other PC. Once a minute that is kept here, as it is for a game that runs here.</summary>
    private async void Moment(Far.HostSide hands, byte[] all)
    {
        if (_closed || _leaving || _hands != hands || _runner is not { } r || Environment.TickCount64 - _kept < 60_000) return;
        _kept = Environment.TickCount64;
        var (state, picture) = await r.Keep(all);
        if (state is { Length: > 0 }) await Task.Run(() => Keep("auto", state, picture));
    }

    /// <summary>The place where the game stands now, wherever it runs. On any thread.</summary>
    private static async Task<(byte[] State, BitmapSource? Picture)> Now(Runner r, Far.HostSide? hands, int ms)
    {
        if (hands is not null) await hands.Fresh(ms).ConfigureAwait(false);
        return await r.Save().ConfigureAwait(false);
    }

    /// <summary>For what can only be done with the game here: takes it back first.</summary>
    private async Task Home()
    {
        if (_hands is not { } h || h.Stand == Far.Stand.Here) return;
        h.Back();
        for (var i = 0; i < 1000 && h.Stand != Far.Stand.Here && !_closed; i++) await Task.Delay(10);
    }

    /// <summary>The people beside the picture, as they are now.</summary>
    private void Beside() { if (_runner is { } r) r.Sides = _crowd.Of(this, _game.Console, _sharing?.Sides, _sharing?.RunsAt, _passes.Going); }
    private readonly Far.Crowd _crowd;

    /// <summary>The party went on to something else.</summary>
    private void OnParty()
    {
        if (_sharing is not { } s || !_retro.Host.Server.Online) return;
        // What the server tells may still be from before.
        if (_retro.Host.Server.Party?.Now?.Item.Key == s.Key) { _known = true; Lead(); }
        else if (_known) Unshare(false);
    }
    private bool _known;

    /// <param name="tell">The party doesn't know yet.</param>
    private void Unshare(bool tell)
    {
        if (_sharing is not { } s) return;
        (_sharing, _alone) = (null, _retro.Host.Server.Party?.Id);
        _retro.Host.Server.Changed -= OnParty;
        var (last, hands) = (_last, _hands);
        _hands = null;
        if (_runner is { } r)
        {
            r.Shares = null;
            // Only this game ends for the others; here it goes on.
            if (hands is { Stand: not Far.Stand.Here } && !_closed && !_leaving) last = Bring(r, hands);
        }
        if (s.Net is not null && !_closed && !_leaving) Apply();
        if (tell) Far.ShareMenu.Ask(_retro, new(PartyDo.Stop));
        // What is still to be saved comes over the line first.
        Task.Run(async () => { try { if (last is not null) await last; } catch (Exception e) { _retro.Host.Log($"the place could not be fetched: {e.Message}"); } s.Dispose(); });
        if (!_closed) OnShared();

        static async Task<(byte[], BitmapSource?)> Bring(Runner r, Far.HostSide hands) { await hands.Fresh(1500).ConfigureAwait(false); await r.GoOn().ConfigureAwait(false); return ([], null); }
    }

    /// <summary>The game goes on while the buttons change its filter.</summary>
    private void TryFilters()
    {
        if (!OnTop || _runner is not { } r) return;
        Pause(false);
        (r.Keys, _keys, r.Deaf) = (0, 0, true);
        _retro.Pads.Taken = false;
        _retro.Host.TryFilters(GameMenu.Steps(_retro, _game, Refresh), () =>
        {
            r.Deaf = false;
            if (!_closed) _retro.Pads.Taken = !r.Paused;
        });
    }

    /// <summary>A third controller plugs the adapter in. One that ran out of battery stops the game.</summary>
    private void OnPads()
    {
        var (before, now) = (_count, _retro.Pads.All.Count);
        if (!_retro.Host.InFront) return;
        _count = now;
        if (now != before) { _sharing?.Settle(); Apply(); _sharing?.Tell(); }
        if (now < before) OpenMenu();
    }
    private int _count;

    private void Refresh()
    {
        if (_runner is not { } r) return;
        r.Showing = Showing();
        _ = r.Sound(GameMenu.SoundNow(_retro, _game));
        var mode = GameMenu.ModeOf(_retro, _game);
        _ = r.Mode(mode); // At once. The sound finds out by itself when there are more speakers.
        var around = GameMenu.AroundOf(_retro, _game);
        _ = r.Hidden(around.Hidden);
        _ = _retro.Host.UseSurround(around.Speakers);
    }

    /// <summary>The emulator was asked for six channels when it started. Some can't change that later.</summary>
    private bool _six;

    /// <summary>Surround was found in the stereo of this game. The next time it begins that way.</summary>
    private void Surrounds()
    {
        _retro.Settings.Of(_game).Surround = true;
        _retro.Settings.Save();
        _ = _retro.Host.UseSurround(GameMenu.AroundOf(_retro, _game).Speakers);
    }

    /// <summary>For the Wii U: from the picture of the television to that of its controller, and back.</summary>
    private void SwapScreens()
    {
        var s = _retro.Settings.Of(_game).Settings;
        var now = WiiU.Swapped(s.Screens, _screens);
        (_screens, s.Screens) = (s.Screens, now);
        _retro.Settings.Save();
        Apply();
        Say(now is null ? "TV screen" : now == "GamePad Screen" ? "GamePad screen. Press the right stick to use the touchscreen" : WiiU.Screens.First(w => w.Id == now).Name);
    }
    private string? _screens;

    /// <summary>Brings changed settings into the game that runs.</summary>
    private void Apply()
    {
        if (_runner is not { } r) return;
        var s = Settings();
        var (options, one, two) = (Around.Asked(Fit.Options(_game, s, Playing, Intro), _game, _six), Fit.First(_game, s), Fit.Second(_game, s, Playing));
        if (_sharing?.Net is not null)
        {
            if (Far.Netplay.Plugs(one, two)) options = Far.Netplay.Options(_game.Console, options);
            else OnNetplay(); // A mouse is not sent.
        }
        _mouse = UsesMouse(one, two) || Pointing(s);
        if (_lent is null || _arrived && !_leaving) _view.TakeMouse(_mouse);
        _retro.Pads.Sticks = r.Sticks = Fit.Sticks(_game, s);
        if (_game.Console.Id is "gc" or "wii") r.Finer = Fit.Finer(_game, s); // The others go on as they began.
        (r.Screens, r.Aim, r.Pointer.Speed) = (s.Screens, s.Aim, s.Pointer);
        if (_sharing is { } far) far.Sticks = r.Sticks;
        _ = r.Change(options, one, two, s.Volume ?? 100, _sharing?.Net is not null ? 0 : Fit.Ahead(_game, s));
        Refresh();
    }

    /// <summary>True when it is safely on the disk.</summary>
    private async Task<bool> SaveTo(string slot)
    {
        if (_runner is not { } r) return false;
        var (state, picture) = await Now(r, _hands, 2000);
        return state is not null && await Task.Run(() => Keep(slot, state, picture));
    }

    private async void GoTo(SavePick to)
    {
        // Another save has a memory of its own, so the game starts anew with that.
        if (to.Share != _retro.Saves.Shares.Line(_game) || to.Slot is null)
        {
            _switch = to;
            _retro.Host.CloseScreen();
            return;
        }
        var slot = to.Slot;
        if (_runner is { } r)
        {
            await Home();
            var (state, card) = await Task.Run(() => Read(slot));
            if (state is not null && IsDos && card != _card) await Rebuild(card);
            if (state is null || !await r.Restore(state, In(slot).Disc(slot))) _retro.Host.Log($"save {slot} could not be read");
        }
        Resume();
    }

    /// <summary>Closes the page over the game, which goes on.</summary>
    private void Resume()
    {
        _return = true;
        _retro.Host.CloseScreen();
    }
    private SavePick? _switch;
    /// <summary>The room starts the game anew, with this saved place.</summary>
    public Action<string?>? Next { get; set; }

    private void Switch(SavePick to)
    {
        _retro.Saves.Shares.Use(_game, to.Share);
        if (Next is not null) { Next(to.Slot); return; }
        _retro.Host.CloseScreen();
        _retro.Host.Open(new PlayScreen(_retro, _game, to.Slot));
    }

    private bool _return; // Straight back into the game, without the menu.

    /// <summary>A page over the game was closed.</summary>
    public override void OnShown()
    {
        if (_held is not null) return; // That is still over the game.
        _away = false;
        if (_switch is { } to) { _switch = null; _retro.Host.Later(() => { if (!_closed && !_leaving) Switch(to); }); return; }
        if (_runner is null) return;
        if (_lent is not null && _arrived && !_leaving) _view.TakeMouse(_mouse);
        _retro.Host.Later(Settle);
        _retro.Pads.Sticks = _runner.Sticks;
        _runner.MenuWith = _retro.Settings.MenuWith; // The page of the controllers may have changed it.
        if (_return) { _return = false; Pause(false); }
        else _retro.Host.Later(OpenMenu);
    }

    // ---- In front or not ----

    private void Watch()
    {
        if (IsVisible && !_over && _lent is null) _view.UpdateWindowPos(); // Costs nothing when it is right already.
        if (_sharing is not null) { Beside(); Passes(); } // Somebody may have another face, and the window another size.
        // In a check VibeCast is never in front.
        var front = _retro.Host.InFront;
        if (_front && !front && _wasFront) { if (OnTop && _runner is { Paused: false }) { Pause(true); Autosave(); } }
        else if (!_front && front && OnTop && _runner is { Paused: true } && !_retro.Host.MenuOpen) OpenMenu();
        _wasFront |= front;
        _front = front;
        // A controller doesn't tell Windows that somebody is there, so the screen would go dark.
        if (_runner is { Paused: false }) SetThreadExecutionState(3);
    }
    private bool _wasFront;

    private async void Autosave()
    {
        if (!_began || _runner is not { } r) return;
        var (state, picture) = await Now(r, _hands, 2000);
        if (state is not null) await Task.Run(() => Keep("auto", state, picture));
    }

    public override void OnLeaving() { if (OnTop) { Pause(true); Autosave(); } }

    public override void Close()
    {
        if (_closed) return;
        _closed = true;
        _held?.Dispose();
        Room.HeldScene.Forget();
        _retro.Host.Server.Changed -= ForAll;
        if (_retro.PartyLines == PartyLines) _retro.PartyLines = null;
        if (_began && _hands is { Stand: not Far.Stand.Here } far && _runner is { } at) _last ??= Now(at, far, 1500);
        Unshare(true);
        _crowd.Gone();
        _gone.Cancel();
        _watch.Stop();
        _retro.Pads.Changed -= OnPads;
        if (_follows) TryFollow(false);
        _retro.NetplayChanged -= OnNetplay;
        if (_runner is { } r)
        {
            if (!r.Paused && !_leaving) Count();
            try
            {
                // A game that is left before its first picture has no place worth keeping, and some emulators fall over one.
                if (_began && (_last ?? (_lent is null || _powered ? r.Save() : Task.FromResult<(byte[], BitmapSource?)>(([], null)))) is var last && last.Wait(2500) && last.Result.State is { Length: > 0 } state) Keep("auto", state, last.Result.Picture);
            }
            catch (AggregateException e) { _retro.Host.Log($"the place could not be kept: {e.InnerException?.Message}"); }
            r.Dispose();
            _retro.Host.Log($"{_game.Title}: {r.Describe()}"); _retro.Host.Log($"{_game.Title}: {r.Slow}");
            if (r.Effort is { } effort) _retro.Host.Log($"{_game.Title}: {effort}");
        }
        Finish();
        _retro.Pads.Taken = false;
        _retro.Pads.For = null;
        _view.TakeMouse(false);
        _view.Mouse -= OnMouse;
        if (_lent is null) _view.Dispose();
        if (_hdr) _ = _retro.Host.UseHdr(false);
        _ = _retro.Host.UseSurround(false);
    }

    // ---- Keyboard and remote ----

    internal static readonly Dictionary<Key, Button> Keyboard = new()
    {
        [Key.Up] = Button.Up, [Key.Down] = Button.Down, [Key.Left] = Button.Left, [Key.Right] = Button.Right, [Key.X] = Button.A, [Key.Z] = Button.B, [Key.Y] = Button.B, [Key.S] = Button.X, [Key.A] = Button.Y,
        [Key.Q] = Button.L, [Key.W] = Button.R, [Key.Enter] = Button.Start, [Key.RightShift] = Button.Select, [Key.Space] = Button.Select,
    };

    public override bool OnKey(Key key, bool down, bool repeat)
    {
        if (_held is { } held) return held.OnKey(key, down, repeat);
        if (_game.Console.Computer) return Type(key, down, repeat);
        if (_over || _runner is not { Paused: false } r || !Keyboard.TryGetValue(key, out var b)) return false;
        _keys = down ? _keys | 1 << (int)b : _keys & ~(1 << (int)b);
        r.Keys = _keys;
        return true;
    }

    /// <summary>A game for a computer has the whole keyboard. Only Esc is for both: a short press is for the game, and a long one opens the menu.</summary>
    private bool Type(Key key, bool down, bool repeat)
    {
        if (_over || _wait || !_began || _lent is not null && !_arrived || _runner is not { Paused: false, Deaf: false } r || _retro.Host.MenuOpen) { _escape = null; return false; }
        if (DosKeys.Of(key) is not { } k) return false;
        if (key == Key.Escape)
        {
            if (down && !repeat) Escape();
            else if (!down && _escape is { } held) { _escape = null; held.Cancel(); Tap(DosKeys.Escape); }
            return true;
        }
        if (!repeat) r.Type(k, down);
        return true;
    }
    private CancellationTokenSource? _escape;
    private async void Escape()
    {
        var held = _escape = new();
        try { await Task.Delay(700, held.Token); } catch (OperationCanceledException) { return; }
        if (_escape != held) return;
        _escape = null;
        OpenMenu();
    }
    /// <summary>A key goes down and up again, slowly enough for a game to see it.</summary>
    private async void Tap(uint key)
    {
        if (_runner is not { Paused: false } r) return;
        r.Type(key, true);
        await Task.Delay(90);
        r.Type(key, false);
    }

    /// <summary>The same for a button of a remote that is held, which tells so by pressing it again and again. Until it stops, the key stays down.</summary>
    private async void Push(uint key)
    {
        if (_runner is not { Paused: false } r) return;
        if (_pushed is { } other && other != key) r.Type(other, false);
        var turn = ++_pushes;
        r.Type((_pushed = key).Value, true);
        await Task.Delay(130);
        if (turn != _pushes) return;
        _pushed = null;
        r.Type(key, false);
    }
    private uint? _pushed;
    private int _pushes;

    private void Write() => _retro.Host.Write("Type text", "Goes to the Mac as soon as the game goes on.", "", 200, text => { Typed(text); return Task.FromResult<string?>(null); });
    private async void Typed(string text)
    {
        for (var i = 0; i < 50 && _runner is { Paused: true }; i++) await Task.Delay(100);
        foreach (var c in text)
        {
            if (_closed || _runner is not { Paused: false } r || DosKeys.Of(c) is not var (key, shift)) continue;
            if (shift) { r.Type(DosKeys.LeftShift, true); await Task.Delay(35); }
            r.Type(key, true);
            await Task.Delay(50);
            r.Type(key, false);
            if (shift) { await Task.Delay(35); r.Type(DosKeys.LeftShift, false); }
            await Task.Delay(50);
        }
    }

    // ---- The mouse of a computer, with a remote ----

    private bool Points => Program is null && RemotePointer.For(_game, _retro.Settings.Of(_game).Settings);
    private bool Rights => RemotePointer.Rights(_game, _retro.Settings.Of(_game).Settings);
    /// <summary>The remote is one such as Google's, which has no Menu button, and this VibeCast tells how long its buttons are held.</summary>
    internal static bool Holds => InHand.Name(Nav.Menu) != "Menu" && typeof(IPluginHost).GetMethod("HoldRemote") is not null;
    private bool _introduced;
    private int _locks, _rights, _backs;
    private long _backAt;

    /// <summary>Asks for how long buttons are held. A VibeCast from before that only tells of presses, and then they do.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private void Follow(bool on) => _retro.Host.HoldRemote(on ? Held : null);
    private bool _follows;
    private static PlayScreen? _follower;
    private void TryFollow(bool on)
    {
        if (!on && _follower != this) return; // Another game has them by now.
        try { Follow(on); (_follows, _follower) = (on, on ? this : null); } catch (Exception e) when (e is MissingMethodException or TypeLoadException) { }
    }

    /// <summary>A button of a remote goes down or is let go. True for those the game has.</summary>
    private bool Held(Nav key, bool down)
    {
        if (_runner is not { } r) return false;
        var now = Environment.TickCount64;
        if (!down && key == Nav.Back) { if (now - _backAt >= 600 && !r.Paused) OpenMenu(); return true; }
        if (!down) { if (r.Pointer.Hold(key, false, now)) Dragging(r); return true; }
        if (_over || _wait || !_began || !OnTop || r.Paused || r.Deaf || _retro.Host.MenuOpen || !Points) return false;
        if (key == Nav.Back && Rights)
        {
            // Whoever presses it again and again wants to leave. Google's remote doesn't tell how long this one is held, others do.
            _backs = now - _backAt < 450 ? _backs + 1 : 1;
            _backAt = now;
            if (_backs < 3) RightClick(r, now); else { _backs = 0; OpenMenu(); }
            return true;
        }
        if (key != Nav.Select && !RemotePointer.IsWay(key)) return false;
        Introduce();
        r.Pointer.Hold(key, true, now);
        Dropped(r);
        return true;
    }

    private Words? _drags;
    private void Dragging(Runner r) { if (_locks++ < 3) r.Say(_drags = Drawn("Dragging. Press OK to drop")); }
    private void Dropped(Runner r) { if (_drags is { } words && !r.Pointer.Locked) { _drags = null; r.Unsay(words); } }

    private void RightClick(Runner r, long now)
    {
        r.Pointer.RightClick(now);
        if (!Introduce() && _rights++ < 2) Say("Right-click. Press Input for the menu"); // Whoever wanted to leave finds out how.
    }

    /// <summary>The same from a remote that only tells of presses.</summary>
    private bool Point(Nav key)
    {
        if (!Points || _runner is not { Paused: false } r) return false;
        var now = Environment.TickCount64;
        if (key is Nav.PlayPause or Nav.Play)
        {
            if (Rights) r.Pointer.RightClick(now);
            else if (r.Pointer.Toggle()) Dragging(r);
            else Dropped(r);
        }
        else if (key == Nav.Select || RemotePointer.IsWay(key)) { r.Pointer.Press(key, now); Dropped(r); }
        else return false;
        Introduce();
        return true;
    }

    /// <summary>Shows what the buttons of the remote do, once in each game with a mouse. True when it does so now.</summary>
    private bool Introduce()
    {
        if (_introduced || !_began || !Points || _runner is not { } r) return false;
        _introduced = true;
        var holds = Holds;
        var play = InHand.Name(Nav.PlayPause) is not null;
        List<(string Key, string Says)> all = [("\u2190 \u2191 \u2193 \u2192", "Move"), ("OK", "Click")];
        if (holds) all.Add(("Hold OK", "Drag")); else if (!Rights && play) all.Add(("Play", "Drag"));
        if (Rights && (holds || play)) all.Add((holds ? "Back" : "Play", "Right-click"));
        all.Add((holds && Rights ? "Input" : "Back", "Menu"));
        if (holds && Rights) all.Add(("Home", "Exit"));
        r.Say(Drawn(this, Roles(all)));
        return true;
    }

    internal static FrameworkElement Roles(IEnumerable<(string Key, string Says)> all)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, -34, 0) };
        foreach (var (key, says) in all)
        {
            row.Children.Add(new Border
            {
                Padding = new Thickness(16, 5, 16, 7), CornerRadius = new CornerRadius(14), Background = Pieces.Solid(Color.FromArgb(0x38, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center,
                Child = Pieces.OneLine(key, 25, bold: true),
            });
            var words = Pieces.OneLine(says, 27);
            (words.VerticalAlignment, words.Margin) = (VerticalAlignment.Center, new Thickness(13, 0, 34, 0));
            row.Children.Add(words);
        }
        return row;
    }

    public override bool OnEscape() { if (_held is { } held) return held.OnNav(Nav.Back); if (_over || _wait) return false; OpenMenu(); return _runner is not null; }

    /// <summary>A remote can only tell that a button was pressed, so the game sees a short press.</summary>
    public override bool OnNav(Nav key)
    {
        if (_held is { } held) return held.OnNav(key);
        if (_lent is not null && !_arrived) return false;
        if (_over) return key != Nav.Back && key != Nav.Menu;
        if (_runner is null || _wait) return key != Nav.Back;
        if (key is Nav.Back or Nav.Menu or Nav.Pause or Nav.Stop) { OpenMenu(); return true; }
        if (_game.Console.Computer && Point(key)) return true;
        if (IsDos) { if (DosKeys.Of(key) is { } typed) Tap(typed); }
        else if (IsMyst) { if (Myst.Of(key) is { } own) Push(own); }
        else if (IsMac) { if (Mac.Of(key, _retro.Settings.Of(_game).Settings) is { } own) Push(own); }
        else if (Remote(key) is { } press) Pulse(press);
        return true;
    }

    /// <summary>What a button of a remote is in a game.</summary>
    internal static Button? Remote(Nav key) => key switch
    {
        Nav.Up => Button.Up, Nav.Down => Button.Down, Nav.Left => Button.Left, Nav.Right => Button.Right, Nav.Select => Button.A, Nav.PlayPause or Nav.Play => Button.Start, Nav.PageUp => Button.L, Nav.PageDown => Button.R, _ => null,
    };

    private async void Pulse(Button b)
    {
        if (_runner is not { Paused: false } r) return;
        var turn = ++_pulses;
        r.Keys = _keys | 1 << (int)b;
        await Task.Delay(110);
        if (turn == _pulses) r.Keys = _keys;
    }

    [DllImport("kernel32")] private static extern uint SetThreadExecutionState(uint flags);
}
