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
internal sealed class PlayScreen : Screen
{
    private readonly Retro _retro;
    private readonly Game _game;
    private readonly Saves _saves;
    private readonly GameView _view = new();
    private readonly TextBlock _note = Ui.Label("", 26, Ui.Dim);
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private string? _slot;
    private Runner? _runner;
    private bool _closed, _starting, _hdr, _front = true, _over;
    private int _keys, _pulses;
    private DateTime _since = DateTime.UtcNow;

    /// <param name="slot">The saved place to go to, or null for the beginning.</param>
    public PlayScreen(Retro retro, Game game, string? slot)
    {
        (_retro, _game, _slot, _saves) = (retro, game, slot, new Saves(retro.Host.Data, game));
        Background = Brushes.Black;
        _note.HorizontalAlignment = HorizontalAlignment.Center;
        _note.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(_note);
        Children.Add(_view);
        _view.Visibility = Visibility.Hidden;
        _view.Mouse += (x, y, left, right) => _runner?.MoveMouse(x, y, left, right);
        _watch.Tick += (_, _) => Watch();
        _count = retro.Pads.All.Count;
        retro.Pads.Changed += OnPads;
        Loaded += (_, _) => Start();
    }

    public override bool Busy => !_closed;

    private Showing Showing()
    {
        var choice = GameMenu.FilterOf(_retro, _game);
        var all = _retro.Host.Filters;
        // Without a filter the pixels are still drawn cleanly, which stretching alone does not.
        var filter = all.FirstOrDefault(f => f.Id == choice.Filter) ?? all.First(f => f.Id == Retro.Plain);
        return new(filter, filter.Values(filter.Id == choice.Filter ? choice : new()), _retro.Settings.Of(_game).Settings.Shape ?? "tv", _retro.Settings.White);
    }

    private async void Start()
    {
        if (_starting || _closed) return;
        _starting = true;
        try
        {
            Sounds.Stop();
            _retro.Pads.Taken = true;
            _retro.Pads.For = _game.Console.Id;
            var settings = _retro.Settings.Of(_game).Settings;
            if (_retro.Settings.Hdr && _retro.Host.Hdr is { Supported: true, On: false }) { _hdr = true; await _retro.Host.UseHdr(true); }
            var (rom, saves) = await Task.Run(() => _saves.Prepare(_game, _retro.Host.Data));
            var state = _slot is null ? null : await Task.Run(() => _saves.Read(_slot));
            if (_closed) return;
            _view.Visibility = Visibility.Visible;
            UpdateLayout();
            Settle();
            var library = Path.Combine(_retro.Host.Folder, _game.Console.Library);
            var session = new Session(_game.Console, _game.Console.Hands ? Path.Combine(saves, Path.GetFileNameWithoutExtension(rom)) : null, Fit.Ahead(_game, settings), library, rom, saves, _retro.Host.Data, Fit.Options(_game, settings), Fit.First(_game, settings), Fit.Second(_game, settings, _retro.Pads.All.Count), _retro.Host.Hdr.On, settings.Volume ?? 100, GameMenu.SoundNow(_retro, _game));
            var runner = _runner = new Runner(session, _view.Handle, _retro.Pads, Showing(), _retro.Host.Log);
            runner.Failed += why => _retro.Host.Later(() => Fail(why));
            runner.MenuAsked += () => _retro.Host.Later(OpenMenu);
            runner.Minute += (s, picture) => Task.Run(() => Keep("auto", s, picture));
            runner.MenuWith = _retro.Settings.MenuWith;
            runner.Started += () => _retro.Host.Later(() => { if (!_closed && _runner == runner) runner.Say(Drawn(MenuButton.Say(_retro.Settings.MenuWith, _game.Console, _retro.Pads.All.FirstOrDefault()))); });
            if (state is not null) _ = runner.Restore(state).ContinueWith(t => { if (!t.Result) _retro.Host.Log("a saved place could not be read"); }, TaskContinuationOptions.OnlyOnRanToCompletion);
            _view.TakeMouse(UsesMouse(session.Port1, session.Port2));
            _since = DateTime.UtcNow;
            _watch.Start();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _retro.Host.Log($"{_game.File} did not start: {e.Message}");
            Fail("The file of this game can't be read. Check that its drive is connected.");
        }
    }

    /// <summary>
    /// Gives the window of the game its place and size now. WPF does that only when something is laid out again, which can be never, and by where
    /// the page is at that moment: so the page doesn't grow into view as others do.
    /// </summary>
    private void Settle()
    {
        if (_closed) return;
        RenderTransform = Transform.Identity;
        _view.UpdateWindowPos();
    }

    private static bool UsesMouse(Device one, Device two) => one == Device.Mouse || two is Device.Mouse or Device.SuperScope;

    private void Fail(string why)
    {
        if (_closed) return;
        _retro.Pads.Taken = false;
        _over = true;
        _view.Visibility = Visibility.Collapsed;
        _note.Text = why + "\n\nPress Back.";
        _note.TextAlignment = TextAlignment.Center;
    }

    private bool Keep(string slot, byte[] state, BitmapSource? picture)
    {
        try { _saves.Write(slot, state, picture); return true; }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { _retro.Host.Log($"a save could not be written: {e.Message}"); return false; }
    }

    /// <summary>A line of text as the game's thread can draw it, in the pixels of this screen.</summary>
    private Words Drawn(string text)
    {
        var scale = PresentationSource.FromVisual(this) is { CompositionTarget: { } t } ? TransformToAncestor((Visual)PresentationSource.FromVisual(this)!.RootVisual).TransformBounds(new Rect(0, 0, 100, 100)).Height / 100 * t.TransformToDevice.M22 : 1;
        var line = Pieces.OneLine(text, 27, bold: true);
        var box = new Border { Padding = new Thickness(30, 15, 30, 17), CornerRadius = new CornerRadius(33), Background = Pieces.Solid(Color.FromArgb(0xD8, 0x12, 0x13, 0x18)), Child = line };
        box.Measure(new Size(1600, 200));
        box.Arrange(new Rect(box.DesiredSize));
        var picture = new RenderTargetBitmap((int)Math.Ceiling(box.ActualWidth * scale), (int)Math.Ceiling(box.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(box);
        var pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
        picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
        return new(pixels, picture.PixelWidth, picture.PixelHeight);
    }

    // ---- The menu ----

    private bool OnTop => !_closed && IsVisible;

    private void Pause(bool on)
    {
        if (_runner is not { } r || r.Paused == on) return;
        if (on) Count();
        else _since = DateTime.UtcNow;
        (r.Keys, _keys) = (0, 0);
        _retro.Pads.Taken = !on;
        r.Paused = on;
    }

    /// <summary>Adds the time since it went on to what was played.</summary>
    private void Count()
    {
        var record = _retro.Settings.Of(_game);
        record.Seconds += (long)Math.Max(0, (DateTime.UtcNow - _since).TotalSeconds);
        record.Played = _since = DateTime.UtcNow;
        _retro.Settings.Save();
    }

    private void OpenMenu()
    {
        if (!OnTop || _over || _runner is null || _retro.Host.MenuOpen) return;
        Pause(true);
        _retro.Host.ShowMenu(Items, "Paused", LibraryScreen.CardOf(_retro, _game), () => { if (OnTop) Pause(false); });
    }

    private IEnumerable<MenuItem> Items()
    {
        yield return new("Go on", () => { }) { Icon = MenuIcons.Play };
        yield return new("Save", () => _retro.Host.Open(new SavesScreen(_retro, _game, _saves, SaveTo, Resume)), Then.Leave) { Icon = MenuIcons.Save, Help = $"Keeps this exact moment, in one of {Saves.Slots} slots." };
        yield return new("Load", () => _retro.Host.Open(new SavesScreen(_retro, _game, _saves, GoTo, running: true)), Then.Leave) { Icon = MenuIcons.Update, Help = "Goes back to a moment you saved." };
        yield return GameMenu.Filter(_retro, _game, Refresh, TryFilters);
        yield return GameMenu.Sound(_retro, _game, Refresh);
        yield return new("Settings of this game", () => { }) { Icon = MenuIcons.Settings, Sub = () => GameMenu.Settings(_retro, _game, Apply) };
        yield return new("Controllers", () => { }) { Icon = MenuIcons.Pad, Value = () => _retro.Pads.All.Count.ToString(), Sub = () => GameMenu.Controllers(_retro, _game.Console) };
        yield return new("Start again", () => { }) { Icon = MenuIcons.Restart, Sub = () => [new("Yes, press Reset", () => _ = _runner?.Do(c => { c.Reset(); return true; })) { Icon = MenuIcons.Restart, Help = "Like the Reset button of the console. What the game itself has saved stays." }] };
        yield return new("Leave the game", () => _retro.Host.CloseScreen(), Then.Leave) { Icon = MenuIcons.Leave, Help = "You can carry on from here next time." };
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
        if (now != before) Apply();
        if (now < before) OpenMenu();
    }
    private int _count;

    private void Refresh()
    {
        if (_runner is not { } r) return;
        r.Showing = Showing();
        _ = r.Sound(GameMenu.SoundNow(_retro, _game));
    }

    /// <summary>Brings changed settings into the game that runs.</summary>
    private void Apply()
    {
        if (_runner is not { } r) return;
        var s = _retro.Settings.Of(_game).Settings;
        var (options, one, two) = (Fit.Options(_game, s), Fit.First(_game, s), Fit.Second(_game, s, _retro.Pads.All.Count));
        _view.TakeMouse(UsesMouse(one, two));
        _ = r.Change(options, one, two, s.Volume ?? 100, Fit.Ahead(_game, s));
        Refresh();
    }

    /// <summary>True when it is safely on the disk.</summary>
    private async Task<bool> SaveTo(string slot)
    {
        if (_runner is not { } r) return false;
        var (state, picture) = await r.Save();
        return state is not null && await Task.Run(() => Keep(slot, state, picture));
    }

    private async void GoTo(string slot)
    {
        if (_runner is { } r && (await Task.Run(() => _saves.Read(slot)) is not { } state || !await r.Restore(state))) _retro.Host.Log($"save {slot} could not be read");
        Resume();
    }

    /// <summary>Closes the page over the game, which goes on.</summary>
    private void Resume()
    {
        _return = true;
        _retro.Host.CloseScreen();
    }
    private bool _return; // Straight back into the game, without the menu.

    /// <summary>A page over the game was closed.</summary>
    public override void OnShown()
    {
        if (_runner is null) return;
        _retro.Host.Later(Settle);
        _runner.MenuWith = _retro.Settings.MenuWith; // The page of the controllers may have changed it.
        if (_return) { _return = false; Pause(false); }
        else _retro.Host.Later(OpenMenu);
    }

    // ---- In front or not ----

    private void Watch()
    {
        if (IsVisible && !_over) _view.UpdateWindowPos(); // Costs nothing when it is right already.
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
        if (_runner is not { } r) return;
        var (state, picture) = await r.Save();
        if (state is not null) await Task.Run(() => Keep("auto", state, picture));
    }

    public override void OnLeaving() { if (OnTop) { Pause(true); Autosave(); } }

    public override void Close()
    {
        if (_closed) return;
        _closed = true;
        _watch.Stop();
        _retro.Pads.Changed -= OnPads;
        if (_runner is { } r)
        {
            if (!r.Paused) Count();
            try
            {
                if (r.Save() is var last && last.Wait(2000) && last.Result.State is { Length: > 0 } state) Keep("auto", state, last.Result.Picture);
            }
            catch (AggregateException e) { _retro.Host.Log($"the place could not be kept: {e.InnerException?.Message}"); }
            r.Dispose();
            _retro.Host.Log($"{_game.Title}: {r.Describe()}");
        }
        _retro.Pads.Taken = false;
        _retro.Pads.For = null;
        _view.TakeMouse(false);
        _view.Dispose();
        if (_hdr) _ = _retro.Host.UseHdr(false);
    }

    // ---- Keyboard and remote ----

    private static readonly Dictionary<Key, Button> Keyboard = new()
    {
        [Key.Up] = Button.Up, [Key.Down] = Button.Down, [Key.Left] = Button.Left, [Key.Right] = Button.Right, [Key.X] = Button.A, [Key.Z] = Button.B, [Key.Y] = Button.B, [Key.S] = Button.X, [Key.A] = Button.Y,
        [Key.Q] = Button.L, [Key.W] = Button.R, [Key.Enter] = Button.Start, [Key.RightShift] = Button.Select, [Key.Space] = Button.Select,
    };

    public override bool OnKey(Key key, bool down, bool repeat)
    {
        if (_over || _runner is not { Paused: false } r || !Keyboard.TryGetValue(key, out var b)) return false;
        _keys = down ? _keys | 1 << (int)b : _keys & ~(1 << (int)b);
        r.Keys = _keys;
        return true;
    }

    public override bool OnEscape() { if (_over) return false; OpenMenu(); return _runner is not null; }

    /// <summary>A remote can only tell that a button was pressed, so the game sees a short press.</summary>
    public override bool OnNav(Nav key)
    {
        if (_over) return key != Nav.Back && key != Nav.Menu;
        if (_runner is null) return key != Nav.Back;
        if (key is Nav.Back or Nav.Menu or Nav.Pause or Nav.Stop) { OpenMenu(); return true; }
        Button? b = key switch { Nav.Up => Button.Up, Nav.Down => Button.Down, Nav.Left => Button.Left, Nav.Right => Button.Right, Nav.Select => Button.A, Nav.PlayPause or Nav.Play => Button.Start, Nav.PageUp => Button.L, Nav.PageDown => Button.R, _ => null };
        if (b is { } press) Pulse(press);
        return true;
    }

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
