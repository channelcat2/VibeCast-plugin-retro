using VibeCast.Core;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using VibeCast.Retro.Room;
using Strip = VibeCast.Retro.Room.Themes;

namespace VibeCast.Retro;

/// <summary>The games, in the way the person chose: as a list of boxes, or in the game room. Everything that happens goes on to the one that is there.</summary>
internal sealed class GamesScreen : Screen
{
    public const string List = "list", Room = "room";

    private readonly Retro _retro;
    private Screen? _inner;
    private string _view = "";
    private bool _broken, _shown, _closed;
    /// <summary>Over everything until there is something to see.</summary>
    private Loader? _loader;

    /// <summary>What to go on to as soon as the games are there.</summary>
    private PartyItem? _start;

    public GamesScreen(Retro retro, PartyItem? start = null)
    {
        (_retro, _start) = (retro, start);
        if (start is not null) retro.At = Far.HostGames.IdOf(start) ?? start.Key;
        Background = Ui.Background;
        SizeChanged += (_, _) => Spread();
        _retro.Library.Changed += OnLibrary;
        _retro.Theirs.Changed += Pick;
        if (!_retro.Library.Looked) _ = _retro.Library.Look(_retro.Settings.Folder);
        Pick();
    }

    /// <summary>The way that fits now. A room without games is no use: the list says where they are looked for.</summary>
    private void Pick()
    {
        if (_closed) return;
        var lib = _retro.Library;
        var none = _retro.Games.Count == 0;
        // While the games are looked for the first time, nothing is shown that would go away again.
        if (none && (lib.Looking || !lib.Looked)) { if (_inner is null) Load(); return; }
        var view = _retro.Settings.View == Room && !_broken && !none ? Room : List;
        if (view == _view) return;
        Away();
        if (_inner is Room.RoomScreen { Busy: true } or Room.RoomScreen { Holds: true }) return;
        Shut(true);
        var old = _inner;
        _view = view;
        if (old is not null) Children.Remove(old);
        old?.Close();
        if (view == Room) Load();
        if (view == List || _loader is null) Background = view == Room ? Brushes.Black : Ui.Background;
        _inner = view == Room ? new Room.RoomScreen(_retro, this, old is not null || _start is not null, () => { _broken = true; Pick(); }, Ready) : new LibraryScreen(_retro, this, old is null ? null : _retro.At);
        Children.Insert(0, _inner);
        if (_shown) _inner.OnShown();
        if (view == List) Ready();
        if (_start is not { } start) return;
        _start = null;
        // This page has to be there first.
        _retro.Host.Later(() => { if (!_closed && !Takes(start) && Far.HostGames.IdOf(start) is not null) _retro.Host.Open(new Far.FarScreen(_retro, start)); });
    }

    /// <summary>Goes on to what somebody else runs, or to a game that somebody asked for. False when that needs a page of its own.</summary>
    public bool Takes(PartyItem item)
    {
        if (_closed || _inner is null) return false;
        if (_inner is Room.RoomScreen room && room.Want(item)) return true;
        if (Far.HostGames.IdOf(item) is not null) { _retro.Host.Open(new Far.FarScreen(_retro, item)); return true; }
        if (_retro.Library.Games.Find(g => g.Id == item.Key) is not { } game) return false;
        _retro.Host.Open(new PlayScreen(_retro, game, _retro.Saves.Of(game).When("auto") is null ? null : "auto"));
        return true;
    }
    /// <summary>Goes to the game that the host of the party has in focus, in the way they are shown here. False while that isn't possible.</summary>
    public bool Follow(Browsing sees)
    {
        if (_closed || _loader is not null || sees.Item is not { } id) return false;
        if (_inner is Room.RoomScreen room) { Away(); return room.Follow(sees); }
        if (_inner is not LibraryScreen list) return false;
        var shown = HeldThere.Read(sees.Place);
        if (_box is { } old && (old.Game.Id != id || old.What != shown?.What)) Away();
        if (!list.Follow(id)) return false;
        if (shown is null || _retro.Games.FirstOrDefault(g => g.Id == id) is not { } game) return true;
        if (_box is null) Children.Add(_box = new BoxScreen(_retro, game, shown.What, Away));
        _box.Lead(shown);
        return true;
    }

    /// <summary>Over the list: the box or manual that the one holds who is followed. When that ends, it is one's own to put back.</summary>
    private BoxScreen? _box;
    private void Away()
    {
        if (_box is not { } box) return;
        _box = null;
        Children.Remove(box);
        box.Close();
    }
    /// <summary>Other games are shown now, or none.</summary>
    public void Again() => _retro.Host.Later(Pick);

    // ---- While it takes a moment ----

    private void Load()
    {
        if (_loader is not null) return;
        Background = Brushes.Transparent; // VibeCast lets the colour of a page fade in at both its sides, and this one goes on there.
        Children.Add(_loader = new Loader("Retro games", Doing, _retro.Games.Select(g => g.Crc), soft: _inner is null ? 0 : 0.12, still: _inner is null ? 0.45 : 0) { Scale = () => _retro.Host.UiScale });
        Spread();
    }

    private (string, double?) Doing()
    {
        if (_inner is Room.RoomScreen room) return room.Doing;
        var (done, all) = _retro.Library.Progress;
        return all == 0 ? ("Searching for games", null) : ($"Scanning games: {done:N0} of {all:N0} files", (double)done / all);
    }

    private void Ready()
    {
        if (_loader is not { } l) { (_inner as Room.RoomScreen)?.Reveal(); return; }
        l.Leave(() =>
        {
            Children.Remove(l);
            Background = _view == Room ? Brushes.Black : Ui.Background;
            if (_loader == l) _loader = null;
            if (!_closed) (_inner as Room.RoomScreen)?.Reveal();
        });
    }

    /// <summary>Over the whole width of a screen that is wider than the page.</summary>
    private void Spread()
    {
        if (_loader is null || ActualWidth <= 0 || _retro.Host.UiScale <= 0 || _retro.Host.Window is not { ActualWidth: > 0 } w) return;
        var side = Math.Max(0, (w.ActualWidth / _retro.Host.UiScale - ActualWidth) / 2);
        _loader.Margin = new Thickness(-side, 0, -side, 0);
    }

    private void OnLibrary() => _retro.Host.Later(Pick);

    // ---- From one way to the other ----

    /// <summary>What is pressed to choose a theme on what is used now. Null when it has nothing for it, and the menu does it.</summary>
    public static string? ThemeKey => InHand.With switch
    {
        Hand.Keyboard => "Tab", Hand.Controller => PadNames.Of(InHand.Pad, PadButton.RightTrigger),
        // A remote without Play/Pause has no other keys for films either.
        Hand.Remote when InHand.Name(Nav.PlayPause) is not null => "▶▶", _ => null,
    };
    /// <summary>The same for the bar with all consoles in the room.</summary>
    public static string? ConsolesKey => InHand.With switch
    {
        Hand.Keyboard => "F5", Hand.Controller => PadNames.Of(InHand.Pad, PadButton.LeftTrigger), Hand.Remote when InHand.Name(Nav.PlayPause) is not null => "◀◀", _ => null,
    };
    /// <summary>The same for looking at the box of the game one is at.</summary>
    public static string? LookKey => InHand.With == Hand.Keyboard ? "F4" : InHand.Name(Nav.PlayPause);

    /// <summary>A box or a manual is in the hand, and the buttons are for that.</summary>
    private bool Holds => _inner is Room.RoomScreen { Holds: true };

    /// <summary>The strip of themes over the list. The room has its own, in its picture.</summary>
    private Strip? _themes;
    private ThemesBar? _strip;

    /// <summary>Opens that. It begins at the room they had last, so that the way back there is two presses.</summary>
    public void Themes()
    {
        if (_closed || _themes is not null || _inner is not LibraryScreen || _loader is not null || _retro.Games.Count == 0) return;
        Sounds.Play(Cue.Move);
        Shut(true);
        _themes = new(Strip.Of(Skin.Of(_retro.Settings.RoomSkin)));
        ThemesBar? strip = null;
        Children.Add(_strip = strip = new(_themes, () => { Children.Remove(strip); if (_strip == strip) _strip = null; }));
    }
    private void Shut(bool now = false)
    {
        _themes = null;
        if (!now) { _strip?.Leave(); return; }
        if (_strip is { } s) Children.Remove(s);
        _strip = null;
    }
    private void Choose(Strip t, Nav key)
    {
        switch (key)
        {
            case Nav.Left or Nav.Up or Nav.PageUp: Move(() => t.Go(-1)); break;
            case Nav.Right or Nav.Down or Nav.PageDown or Nav.Forward: Move(() => t.Go(1)); break;
            case Nav.Select or Nav.Play: Take(t); break;
            case Nav.Back or Nav.Stop or Nav.Menu: Sounds.Play(Cue.Move); Shut(); break;
        }
    }
    private void Move(Action how) { how(); Sounds.Play(Cue.Move); _strip?.Show(); }
    private void Take(Strip t)
    {
        Sounds.Play(Cue.Select);
        Strip.Keep(_retro.Settings, t.Now);
        Shut();
        _broken = false;
        Again();
    }
    /// <summary>While the strip is there, the mouse is for that.</summary>
    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        if (_themes is not { } t || _strip is not { } strip) return;
        (e.Handled, _eats) = (true, true);
        if (e.ChangedButton == MouseButton.Right) Choose(t, Nav.Back);
        else if (e.ChangedButton == MouseButton.Left && strip.Hit(e.GetPosition(strip)) is { } i) { if (i == t.At) Take(t); else Move(() => t.To(i)); }
    }
    /// <summary>The end of such a click is not for the game that lies below it either.</summary>
    protected override void OnPreviewMouseUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseUp(e);
        if (_eats) (e.Handled, _eats) = (true, false);
    }
    private bool _eats;
    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (_themes is not { } t) return;
        e.Handled = true;
        Choose(t, e.Delta > 0 ? Nav.Left : Nav.Right);
    }

    /// <summary>The themes as a line of the menu of the list.</summary>
    public MenuItem ThemeItem => new("Theme", Themes) { Icon = MenuIcons.Screen, Value = () => "List view", Help = "Show your games in a 3D room with the original consoles and a TV." + (ThemeKey is { } key ? $" Shortcut: {key}" : "") };

    // ---- Everything goes on to the one that is there ----

    public override bool OnNav(Nav key)
    {
        if (_themes is { } t) { Choose(t, key); return true; }
        if (_box is { } box) return box.OnNav(key);
        if (key == Nav.Forward && _inner is LibraryScreen && _retro.Games.Count > 0) { Themes(); return true; }
        return _inner?.OnNav(key) ?? key != Nav.Back;
    }
    public override void OnShown()
    {
        _shown = true;
        var was = _inner;
        Pick(); // The settings may have been open over it.
        if (_inner == was) _inner?.OnShown();
    }
    public override void OnLetter(char c) { if (_themes is null && _box is null) _inner?.OnLetter(c); }
    public override bool OnText(string text) => _inner?.OnText(text) ?? false;
    public override void OnHidden() => _inner?.OnHidden();
    public override void SetActive(bool active) => _inner?.SetActive(active);
    public override (Rect Area, ImageSource? Image)? Picture => _inner?.Picture;
    public override bool OnKey(Key key, bool down, bool repeat)
    {
        if (_box?.OnKey(key, down, repeat) == true) return true;
        if (_box is null && _inner?.OnKey(key, down, repeat) == true) return true;
        if (Busy || !down) return false;
        if (key == Key.F4 && Keyboard.Modifiers == ModifierKeys.None) { if (!repeat) OnNav(Nav.PlayPause); return true; }
        if (_inner is Room.RoomScreen)
        {
            if (key == Key.F5 && Keyboard.Modifiers == ModifierKeys.None) { if (!repeat) OnNav(Nav.Rewind); return true; }
            if (key is Key.Left or Key.Right && Keyboard.Modifiers == ModifierKeys.Control) { if (!repeat) OnNav(key == Key.Left ? Nav.Previous : Nav.Next); return true; }
        }
        if (key != Key.Tab || Keyboard.Modifiers != ModifierKeys.None) return false;
        if (!repeat) OnNav(Nav.Forward); // While a box is held, it opens and closes that.
        return true;
    }
    public override bool OnEscape() => _themes is not null ? OnNav(Nav.Back) : _inner?.OnEscape() ?? false;
    public override bool Busy => _inner?.Busy ?? false;
    public override void OnLeaving() => _inner?.OnLeaving();
    public override void Close()
    {
        _closed = true;
        _retro.Library.Changed -= OnLibrary;
        _retro.Theirs.Changed -= Pick;
        Away();
        _inner?.Close();
    }
}
