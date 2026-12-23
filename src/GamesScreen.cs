using VibeCast.Core;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace VibeCast.Retro;

/// <summary>The games, in the way the person chose: as a list of boxes, or in the game room. Everything that happens goes on to the one that is there.</summary>
internal sealed class GamesScreen : Screen
{
    public const string List = "list", Room = "room";
    public static readonly (string Id, string Name, string Icon, string Help)[] Views =
    [
        (List, "List", MenuIcons.Rows, "All boxes at a glance, with what is known about each game."),
        (Room, "Game room", MenuIcons.Screen, "A shelf with all your games, a television and the consoles. A game is taken out of its box and put into its console, and then you play on the television."),
    ];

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
        if (_inner is Room.RoomScreen { Busy: true } or Room.RoomScreen { Holds: true }) return;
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
        return all == 0 ? ("Looking for your games", null) : ($"Looking through your games: {done:N0} of {all:N0} files", (double)done / all);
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

    private (string Id, string Name, string Icon, string Help) Other => Views[(Views.ToList().FindIndex(v => v.Id == _view) + 1) % Views.Length];
    public string OtherName => Other.Name;
    /// <summary>What is pressed for that on what is used now. Null when it has nothing for it, and the menu does it.</summary>
    public string? SwapKey => InHand.With == Hand.Keyboard ? "Tab" : InHand.Name(Nav.PlayPause);

    /// <summary>What is pressed to look at the box of the game one is at. Null when what is used has nothing for it, and the menu does it.</summary>
    public static string? LookKey => InHand.With switch
    {
        Hand.Keyboard => "F4", Hand.Controller => PadNames.Of(InHand.Pad, PadButton.RightTrigger),
        // A remote without Play/Pause has no other keys for films either.
        Hand.Remote when InHand.Name(Nav.PlayPause) is not null => "▶▶", _ => null,
    };

    /// <summary>A box or a manual is in the hand, and the buttons are for that.</summary>
    private bool Holds => _inner is Room.RoomScreen { Holds: true };
    public void Swap()
    {
        if (_closed || Busy || Holds || _retro.Games.Count == 0) return;
        Sounds.Play(Cue.Select);
        _broken = false;
        _retro.Settings.View = Other.Id;
        _retro.Settings.Save();
        _retro.Host.Later(Pick);
    }
    /// <summary>What the button does: in the room it goes through its looks and then to the list, and from the list to the room.</summary>
    private void Turn() { if (_inner is not Room.RoomScreen room) Swap(); else room.Restyle(); }
    /// <summary>The way from the list to the room as a line of a menu.</summary>
    public MenuItem SwapItem => new("Go to the game room", Swap) { Icon = Other.Icon, Value = () => SwapKey ?? "", Help = Other.Help };

    // ---- Everything goes on to the one that is there ----

    public override bool OnNav(Nav key)
    {
        if (key == Nav.PlayPause && !Busy && !Holds && _retro.Games.Count > 0) { Turn(); return true; }
        return _inner?.OnNav(key) ?? key != Nav.Back;
    }
    public override void OnShown()
    {
        _shown = true;
        var was = _inner;
        Pick(); // The settings may have been open over it.
        if (_inner == was) _inner?.OnShown();
    }
    public override void OnLetter(char c) => _inner?.OnLetter(c);
    public override bool OnText(string text) => _inner?.OnText(text) ?? false;
    public override void OnHidden() => _inner?.OnHidden();
    public override void SetActive(bool active) => _inner?.SetActive(active);
    public override (Rect Area, ImageSource? Image)? Picture => _inner?.Picture;
    public override bool OnKey(Key key, bool down, bool repeat)
    {
        if (_inner?.OnKey(key, down, repeat) == true) return true;
        if (Busy || !down) return false;
        if (key == Key.F4 && Keyboard.Modifiers == ModifierKeys.None) { if (!repeat) OnNav(Nav.Forward); return true; }
        if (key != Key.Tab || Keyboard.Modifiers != ModifierKeys.None) return false;
        if (Holds) { if (!repeat) OnNav(Nav.PlayPause); }
        else if (!repeat) Turn();
        return true;
    }
    public override bool OnEscape() => _inner?.OnEscape() ?? false;
    public override bool Busy => _inner?.Busy ?? false;
    public override void OnLeaving() => _inner?.OnLeaving();
    public override void Close()
    {
        _closed = true;
        _retro.Library.Changed -= OnLibrary;
        _retro.Theirs.Changed -= Pick;
        _inner?.Close();
    }
}
