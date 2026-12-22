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
        _inner = view == Room ? new Room.RoomScreen(_retro, Ask, () => { _broken = true; Pick(); }) : new LibraryScreen(_retro, Ask);
        Children.Add(_inner);
        if (_shown) _inner.OnShown();
    }

    private void OnLibrary() => _retro.Host.Later(Pick);

    private void Ask() => _retro.Host.ShowMenu(() => Items(_retro, Turn), "How games are shown");
    private void Turn(string to) { _broken = false; _retro.Settings.View = to; _retro.Settings.Save(); _retro.Host.Later(Pick); }

    public static IEnumerable<MenuItem> Items(Retro retro, Action<string> turn) =>
        Views.Select(v => new MenuItem(v.Name, () => turn(v.Id), Current: retro.Settings.View == v.Id) { Icon = v.Icon, Help = v.Help });

    // ---- Everything goes on to the one that is there ----

    public override bool OnNav(Nav key) => _inner?.OnNav(key) ?? key != Nav.Back;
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
    public override bool OnKey(Key key, bool down, bool repeat) => _inner?.OnKey(key, down, repeat) ?? false;
    public override bool OnEscape() => _inner?.OnEscape() ?? false;
    public override bool Busy => _inner?.Busy ?? false;
    public override void OnLeaving() => _inner?.OnLeaving();
    public override void Close()
    {
        _closed = true;
        _retro.Library.Changed -= OnLibrary;
        _inner?.Close();
    }
}
