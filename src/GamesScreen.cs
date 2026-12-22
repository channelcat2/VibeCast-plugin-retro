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

    public GamesScreen(Retro retro)
    {
        _retro = retro;
        Background = Ui.Background;
        _retro.Library.Changed += OnLibrary;
        _retro.Pads.Pressed += OnPad;
        if (_retro.Pads.All.Count > 0) _with = With.Pad;
        if (!_retro.Library.Looked) _ = _retro.Library.Look(_retro.Settings.Folder);
        Pick();
    }

    /// <summary>The way that fits now. A room without games is no use: the list says where they are looked for.</summary>
    private void Pick()
    {
        if (_closed) return;
        var lib = _retro.Library;
        var none = lib.Games.Count == 0;
        // While the games are looked for the first time, nothing is shown that would go away again.
        if (_retro.Settings.View == Room && !_broken && none && (lib.Looking || !lib.Looked)) { if (_inner is null) Background = Brushes.Black; return; }
        var view = _retro.Settings.View == Room && !_broken && !none ? Room : List;
        if (view == _view) return;
        if (_inner is Room.RoomScreen { Busy: true }) return;
        var old = _inner;
        _view = view;
        Children.Clear();
        old?.Close();
        Background = view == Room ? Brushes.Black : Ui.Background;
        _inner = view == Room ? new Room.RoomScreen(_retro, this, old is not null, () => { _broken = true; Pick(); }) : new LibraryScreen(_retro, this, old is null ? null : _retro.At);
        Children.Add(_inner);
        if (_shown) _inner.OnShown();
    }

    private void OnLibrary() => _retro.Host.Later(Pick);

    // ---- From one way to the other ----

    private (string Id, string Name, string Icon, string Help) Other => Views[(Views.ToList().FindIndex(v => v.Id == _view) + 1) % Views.Length];
    public string OtherName => Other.Name;
    /// <summary>What is pressed for that, on what the person has in the hands.</summary>
    public string SwapKey => _with == With.Keyboard ? "Tab" : _with == With.Pad && _retro.Pads.All.Count > 0 ? _retro.Pads.All[0].WestName : "Play/Pause";
    /// <summary>Somebody took the remote, a controller or the keyboard.</summary>
    public event Action? SwapKeyChanged;
    private enum With { Remote, Pad, Keyboard }
    private With _with;
    private void Uses(With what)
    {
        if (_with == what) return;
        _with = what;
        SwapKeyChanged?.Invoke();
    }

    public void Swap()
    {
        if (_closed || Busy || _retro.Library.Games.Count == 0) return;
        Sounds.Play(Cue.Select);
        _broken = false;
        _retro.Settings.View = Other.Id;
        _retro.Settings.Save();
        _retro.Host.Later(Pick);
    }
    /// <summary>The same as a line of a menu.</summary>
    public MenuItem SwapItem => new(_view == Room ? "Show as a list" : "Go to the game room", Swap) { Icon = Other.Icon, Value = () => SwapKey, Help = Other.Help };

    // ---- Everything goes on to the one that is there ----

    public override bool OnNav(Nav key)
    {
        // Controllers and the keyboard have said so just before.
        if (Environment.TickCount64 - _told > 150) Uses(With.Remote);
        if (key == Nav.PlayPause && !Busy && _retro.Library.Games.Count > 0) { Swap(); return true; }
        return _inner?.OnNav(key) ?? key != Nav.Back;
    }
    private long _told;
    private void OnPad(Nav key) { _told = Environment.TickCount64; Uses(With.Pad); }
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
        // Some remotes type these as well.
        if (key is not (Key.Up or Key.Down or Key.Left or Key.Right or Key.Enter or Key.Back or Key.MediaPlayPause or Key.BrowserBack or Key.Apps)) { _told = Environment.TickCount64; Uses(With.Keyboard); }
        if (key != Key.Tab || Keyboard.Modifiers != ModifierKeys.None) return false;
        if (!repeat) Swap();
        return true;
    }
    public override bool OnEscape() => _inner?.OnEscape() ?? false;
    public override bool Busy => _inner?.Busy ?? false;
    public override void OnLeaving() => _inner?.OnLeaving();
    public override void Close()
    {
        _closed = true;
        _retro.Library.Changed -= OnLibrary;
        _retro.Pads.Pressed -= OnPad;
        _inner?.Close();
    }
}
