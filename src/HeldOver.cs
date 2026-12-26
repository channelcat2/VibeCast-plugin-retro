using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VibeCast.Core;
using VibeCast.Retro.Room;

namespace VibeCast.Retro;

/// <summary>
/// The box of a game that runs, its manual, its cartridge or a guide, held over its picture as in the game room. The game waits meanwhile. This is what the
/// buttons and the mouse do with it, see <see cref="Holding"/>, and <see cref="HeldScene"/> draws it on a window of its own that lies on that of the game.
/// </summary>
internal sealed class HeldOver : IDisposable
{
    private readonly Retro _retro;
    private readonly Screen _on;
    private readonly Game _game;
    private readonly Kit _kit;
    private readonly string? _guide;
    private readonly GameView _view = new();
    private readonly Holding _held;
    private readonly Grasp _grasp;
    private readonly Action _done;
    private HeldScene? _scene;
    private CancellationTokenSource? _fetch;
    private bool _closed, _letting, _seen;
    private int _notes;

    /// <summary>The graphics card could not do it, so for now the ordinary page is shown.</summary>
    private static bool _cannot;
    /// <summary>There is a box for the console of this game, and it can be shown.</summary>
    public static bool Can(Game g) => !_cannot && Kit.Of(g) is not null;
    /// <summary>What takes longest is made now, for when somebody may want it soon.</summary>
    public static void Prepare(Retro r, Game g) { if (!_cannot && Kit.Of(g) is { } kit) _ = HeldScene.Prepare(kit, Skin.Of(r.Settings.RoomSkin), Wide(r.Host)); }
    private static float Wide(IPluginHost h) => h.Window is { ActualWidth: > 0, ActualHeight: > 0 } w ? (float)(w.ActualWidth / w.ActualHeight) : 16f / 9;

    /// <param name="on">The page of the game.</param>
    /// <param name="guide">A file with a guide that is read in place of the manual, by itself.</param>
    /// <param name="still">What is on the screen now.</param>
    /// <param name="done">It is away again, and the game is seen as before. Not after <see cref="Dispose"/>.</param>
    public HeldOver(Retro retro, Screen on, Game game, Wish what, string? guide, Task<Still?> still, Action done)
    {
        (_retro, _on, _game, _kit, _guide, _done) = (retro, on, game, Kit.Of(game)!, guide, done);
        _held = new Holding(what, _kit.Loose) { Opens = guide is null, Manual = guide is not null || retro.Papers.HasManual(game) };
        _grasp = new(() => retro.Pads.Holds(Nav.Forward), () => !_closed && _held.Slid, () => Handle(_held.Let()));
        _view.Visibility = Visibility.Hidden;
        void Mine(Action what) { if (!_retro.Host.ButtonsTaken) _retro.Host.Later(() => { if (!_closed && !_letting) what(); }); }
        _view.Clicked += (x, y) => Mine(() => Handle(_held.Click(x, y)));
        _view.RightClicked += () => Mine(() => Push(Nav.Back));
        _view.MiddleClicked += () => Mine(() => Push(Nav.Forward, Hand.Keyboard));
        _view.MiddleReleased += () => _retro.Host.Later(() => _grasp.Up());
        _view.Wheel += by => Mine(() =>
        {
            if (_held.Reading) Push(by > 0 ? Nav.Left : Nav.Right);
            else if (by < 0) Push(Nav.PlayPause);
            else if (_held.Manual) Push(Nav.Menu);
        });
        on.Children.Add(_view);
        on.SizeChanged += Spread;
        on.IsVisibleChanged += Seen;
        InHand.Changed += Say;
        Spread(null, null);
        on.UpdateLayout();
        Settle();
        var art = retro.Art;
        var thing = new HeldThing(game, _kit, Skin.Of(retro.Settings.RoomSkin), guide is not null, retro.Host.Data, g => art.Box(g, 640), art.Scan, (g, side) => art.Side(g, side, side == BoxSide.Front ? 1024 : 0),
            () => new Sheets(art.Held, g => art.Cover(g, 1000), art.Scene, art.Scan, retro.Host.Log));
        var scene = _scene = new HeldScene(_view.Handle, retro.Host.Hdr.On, retro.Settings.White, thing, still, retro.Host.Log) { Hears = () => retro.Settings.RoomSound, Wears = retro.Settings.WearsOn };
        scene.Ready += () => retro.Host.Later(() =>
        {
            if (_closed) return;
            _seen = true;
            _view.Visibility = Visibility.Visible;
            _on.UpdateLayout();
            Settle();
            _view.ToFront();
            scene.Shown = _on.IsVisible;
        });
        scene.Put += () => retro.Host.Later(() => { if (_closed) return; Dispose(); _done(); });
        scene.Broken += () => retro.Host.Later(() =>
        {
            if (_closed) return;
            _cannot = true;
            Dispose();
            _done();
        });
        scene.Start();
        Show();
        if (_held.Reading) Fetch();
    }

    /// <summary>The window has its place at once, over the whole width of a screen that is wider than the page, as that of the game.</summary>
    private void Spread(object? _, SizeChangedEventArgs? __)
    {
        var host = _retro.Host;
        if (_on.ActualWidth <= 0 || host.UiScale <= 0 || host.Window is not { ActualWidth: > 0 } w) return;
        var side = Math.Max(0, (w.ActualWidth / host.UiScale - _on.ActualWidth) / 2);
        _view.Margin = new Thickness(-side, 0, -side, 0);
        host.Later(Settle);
    }
    private void Settle() { if (_closed) return; _view.UpdateWindowPos(); _view.Measure(); }
    private void Seen(object _, DependencyPropertyChangedEventArgs __) { if (_seen && _scene is { } s) { s.Shown = _on.IsVisible; if (_on.IsVisible) _retro.Host.Later(() => { Settle(); if (!_closed) _view.ToFront(); }); } }

    private void Show()
    {
        if (_view.ActualHeight > 0) _held.Aspect = _view.ActualWidth / _view.ActualHeight;
        _scene?.Hold(_held.Now);
        Say();
    }

    private void Say()
    {
        if (_closed || _letting) return;
        // A guide that can't be opened leaves nothing to turn.
        if (_guide is not null && !_held.Reading) { _scene?.Say("held", null); return; }
        var c = Caption.Of(_held, _game.Title, _held.Manual, _guide is null ? _kit.Medium : null);
        _scene?.Say("held", c.Key, c.Size, c.Draw);
    }

    private async void Note(string text)
    {
        var mine = ++_notes;
        _scene?.Say("note", text, RoomScreen.NoteSize(text), unit => RoomScreen.Note(unit, text));
        await Task.Delay(RoomScreen.NoteTime(text));
        if (!_closed && mine == _notes) _scene?.Say("note", null);
    }
    private void Unnote() { _notes++; _scene?.Say("note", null); }

    // ---- Buttons ----

    /// <summary>All of them are for what is held.</summary>
    public bool OnNav(Nav key)
    {
        if (_closed || _letting) return true;
        if (_guide is not null)
        {
            // There is only the guide, and no box around it.
            if (!_held.Reading) { if (key is Nav.Back or Nav.Stop) LetGo(); return true; }
            if (key is Nav.PlayPause or Nav.Play) return true;
        }
        Push(key);
        return true;
    }

    /// <summary>Tab holds the shutter of a disk open.</summary>
    public bool OnKey(Key key, bool down, bool repeat)
    {
        if (key != Key.Tab || !_held.Slides || down && Keyboard.Modifiers != ModifierKeys.None) return false;
        if (!down) _grasp.Up(); else if (!repeat) OnNav(Nav.Forward);
        return true;
    }

    private void Push(Nav key, Hand? by = null)
    {
        var did = _held.Press(key);
        if (key == Nav.Forward && _held.Slid) _grasp.Down(by);
        Handle(did);
    }

    private void Handle(Holding.Did did)
    {
        if (_closed || _letting) return;
        if (did != Holding.Did.Nothing && _retro.Settings.RoomSound == Foley.None) Sounds.Play(Cue.Move);
        if (did == Holding.Did.Away) { LetGo(); return; }
        if (did == Holding.Did.Leafed) Keep();
        // Whoever goes on has read that there is no manual.
        if (!_held.Reading && did != Holding.Did.Nothing) Unnote();
        if (did is Holding.Did.Shut or Holding.Did.Taken) _fetch?.Cancel();
        if (did == Holding.Did.Manual && _held.Pages == 0) Fetch();
        Show();
    }

    private void LetGo()
    {
        if (_letting) return;
        _letting = true;
        _fetch?.Cancel();
        Unnote();
        _scene?.Say("held", null);
        _scene?.Hold(null);
    }

    /// <summary>The place where it is opened the next time.</summary>
    private void Keep()
    {
        var record = _retro.Settings.Of(_game);
        if (_guide is null) record.ManualLeaf = _held.Leaf; else record.GuideLeaf = _held.Leaf;
        _retro.Settings.Save();
    }

    private async void Fetch()
    {
        void Without(string why) { _held.Without(); Show(); Note(why); }
        if (_guide is null && !_retro.Papers.HasManual(_game)) { Without("No manual is available for this game.\nTo add one, put a PDF with the same name next to the game file."); return; }
        var stop = _fetch = new CancellationTokenSource();
        bool Over() => _closed || _letting || stop.IsCancellationRequested;
        void Wait(double part) { if (Over() || _held.Pages > 0 || !_held.Reading) return; (_held.Slow, _held.Got) = (true, Math.Max(_held.Got, part)); Show(); }
        try
        {
            var got = _guide is not null ? Task.FromResult(_guide) : _retro.Papers.Manual(_game, part => _retro.Host.Later(() => Wait(part)), stop.Token);
            // One that was read before is there at once, and nothing has to be said.
            if (await Task.WhenAny(got, Task.Delay(350)) != got) Wait(0);
            var book = await Booklet.Open(await got);
            if (Over()) return;
            _scene?.Read(book);
            var record = _retro.Settings.Of(_game);
            _held.Bring(book.Count, book.Shape, (_guide is null ? record.ManualLeaf : record.GuideLeaf) ?? 0);
            Show();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is IOException or System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            _retro.Host.Log($"the {(_guide is null ? "manual" : "guide")} of {_game.Title}: {e.Message}");
            if (!Over()) Without(e is IOException ? e.Message : $"Couldn't open this {(_guide is null ? "manual" : "guide")}.");
        }
    }

    /// <summary>All of it is gone at once.</summary>
    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        _fetch?.Cancel();
        _on.SizeChanged -= Spread;
        _on.IsVisibleChanged -= Seen;
        InHand.Changed -= Say;
        _view.Visibility = Visibility.Hidden;
        if (_scene is not { } scene) { _on.Children.Remove(_view); _view.Dispose(); return; }
        _scene = null;
        scene.Dispose();
        // Its thread draws on the window until it has ended.
        _ = scene.Gone.ContinueWith(_ => _retro.Host.Later(() => { _on.Children.Remove(_view); _view.Dispose(); }), TaskScheduler.Default);
    }
}
