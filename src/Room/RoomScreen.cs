using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VibeCast.Core;
using VibeCast.Retro.Far;

namespace VibeCast.Retro.Room;

/// <summary>
/// The game room as a page: a shelf with all games, and the console of each. This part knows what was pressed and what is to be said. What is seen
/// is drawn by <see cref="Scene"/>.
/// </summary>
internal sealed class RoomScreen : Screen
{
    private readonly Retro _retro;
    private readonly GamesScreen _around;
    private readonly bool _short;
    private readonly Action _broken, _ready;
    private bool _revealed;
    private readonly GameView _window = new();
    private Scene? _scene;
    private Shelf? _shelf;
    private Place? _focus;
    private Running? _play;
    private string _filled = "";
    private bool _closed, _starting, _hdr, _coming, _arrived;
    private (string? Slot, bool There) _next;
    private int _turn;

    /// <param name="around">What holds this page, and can show the games in another way.</param>
    /// <param name="swapped">It comes in the place of the list, and not from outside.</param>
    /// <param name="broken">The room can't be drawn on this computer.</param>
    /// <param name="ready">It can be seen now, and waits for <see cref="Reveal"/>.</param>
    public RoomScreen(Retro retro, GamesScreen around, bool swapped, Action broken, Action ready)
    {
        (_retro, _around, _short, _broken, _ready) = (retro, around, swapped, broken, ready);
        _teller = new(retro.Host.Server.Browses);
        _page = new(retro, () => _closed ? null : _scene, () => _retro.Host.UiScale * VisualTreeHelper.GetDpi(this).DpiScaleX);
        _grasp = new(() => _retro.Pads.Holds(Nav.Forward), () => _held is { Slid: true }, () => { if (_held is { } h) Handle(h.Let()); });
        InHand.Changed += Tell;
        InHand.Changed += Say;
        Background = Brushes.Black;
        _window.Visibility = Visibility.Hidden;
        // VibeCast has the buttons, as while a guest follows the host. It can't keep the mouse from this window itself.
        _window.Clicked += (x, y) => { if (_retro.Host.ButtonsTaken) return; if (_themes is not null) _retro.Host.Later(() => Point(x, y)); else if (_asks) _retro.Host.Later(Press); else if (_held is not null) _retro.Host.Later(() => { if (_held is { } h) Handle(h.Click(x, y)); }); else if (!_letting && _play is null && !Above(x, y) && !Pressed(x, y)) _scene?.Pick(x, y, p => _retro.Host.Later(() => Click(p)), Known ? who => _retro.Host.Later(() => { if (!_closed && Free && Known) _retro.Host.OpenPerson(who); }) : null); };
        _window.Moved += (x, y) => { if (_scene is { } s) s.Mouse = Free && Known ? new(x, y) : null; };
        _window.RightClicked += () => { if (_retro.Host.ButtonsTaken) return; if (_held is not null || _asks || _themes is not null) _retro.Host.Later(() => OnNav(Nav.Back)); else if (!_letting && _play is null) _retro.Host.Later(() => { if (_play is null && !_closed) OnNav(Nav.Menu); }); };
        _window.MiddleClicked += () => { if (_retro.Host.ButtonsTaken) return; if (_held is not null) _retro.Host.Later(() => { if (_held is { } h) Push(h, Nav.Forward, Hand.Keyboard); }); };
        _window.MiddleReleased += () => _retro.Host.Later(() => _grasp.Up());
        _window.Wheel += by => { if (_retro.Host.ButtonsTaken) return; if (_held is { Reading: false } h) { if (by < 0) Handle(h.Press(Nav.PlayPause)); else if (_retro.Papers.HasManual(_focus!.Game)) Handle(h.Press(Nav.Menu)); } else if (_held is not null || _play is null) OnNav(by > 0 ? Nav.Left : Nav.Right); };
        Children.Add(_window);
        _retro.Library.Changed += OnLibrary;
        _retro.Theirs.Changed += OnLibrary;
        _retro.Host.Server.Changed += Invite;
        _retro.Host.Server.Changed += Unfollow;
        _retro.Host.Server.BrowsingChanged += Looks;
        Loaded += (_, _) => Start();
        SizeChanged += (_, _) => Spread();
        IsVisibleChanged += (_, _) => { if (_scene is { } s) s.Visible = IsVisible; };
        _peek.Tick += (_, _) => Peek();
        _peek.Start();
    }

    // ---- Behind a menu ----

    private readonly System.Windows.Threading.DispatcherTimer _peek = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private int _free;

    /// <summary>The room holds still behind any menu, also one that VibeCast opened itself, until that has slid away.</summary>
    private void Peek()
    {
        if (_scene is not { } scene) return;
        _free = _retro.Host.MenuOpen ? 0 : _free + 1;
        if (_free is 0 or 5) scene.Under = _free == 0;
        if (Pointer.Hidden || !Free || !Known || _free == 0) scene.Mouse = null;
    }

    /// <summary>Somebody is at the shelf, and nothing lies over it.</summary>
    private bool Free => _revealed && _play is null && _held is null && !_letting && !_asks && _themes is null && !_retro.Host.ButtonsTaken;
    /// <summary>There is a party, so there is something to do with those whose characters are here.</summary>
    private bool Known => _retro.Host.Server.Party is not null;

    /// <summary>From taking the box to putting it back.</summary>
    public override bool Busy => _play is not null;

    private async void Start()
    {
        if (_starting || _closed) return;
        _starting = true;
        // Once at the beginning, for the screen goes dark for a moment.
        if (_retro.Settings.Hdr && _retro.Host.Hdr is { Supported: true, On: false }) { _hdr = true; await _retro.Host.UseHdr(true); }
        if (_closed) return;
        // It stays hidden until there is something to see: nothing can be shown over it.
        Spread();
        UpdateLayout();
        Settle();
        var scene = _scene = new Scene(_window.Handle, _retro.Host.Hdr.On, _retro.Host.Data, g => _retro.Art.Box(g, 640), _retro.Art.Scan, (g, side) => _retro.Art.Side(g, side, side == BoxSide.Front ? 1024 : 0),
            new Sheets(_retro.Art.Held, g => _retro.Art.Cover(g, 1000), _retro.Art.Scene, _retro.Art.Scan, _retro.Host.Log), () => _retro.Pads.Taken, _retro.Host.Log) { Box = _retro.Art.Ahead, Close = _retro.Art.Close, Short = _short, Hears = () => _retro.Settings.RoomSound, Wears = _retro.Settings.WearsOn, Skin = Skin.Of(_retro.Settings.RoomSkin) };
        scene.Opened += () => _retro.Host.Later(() => { if (!_closed) _ready(); });
        scene.Switched += () => _retro.Host.Later(() => { _play?.Power(); if (_play is { } p) Tells(p, 450); });
        scene.Pressed += () => _retro.Host.Later(() => _play?.Reset());
        scene.Arrived += () => _retro.Host.Later(() => { _arrived = true; _play?.Arrive(); Fill(true); });
        scene.Ended += () => _retro.Host.Later(End);
        scene.Home += () => _retro.Host.Later(Back);
        scene.Put += () => _retro.Host.Later(Put);
        scene.Broken += () => _retro.Host.Later(() => { if (!_closed) { End(); Over(); var want = _want; _want = null; _broken(); if (want is not null) _around.Takes(want); } });
        scene.Warm = [.. _retro.Games.GroupBy(g => GameMenu.FilterOf(_retro, g).Filter).Take(3).Select(g => PlayScreen.ShowingOf(_retro, g.First()))];
        scene.Over += on => _retro.Host.Later(() => _window.Hand = on);
        scene.Visible = IsVisible;
        Invite();
        Fill();
        _ = _retro.Library.Look(_retro.Settings.Folder);
    }

    /// <summary>The characters of a party come into the room, or go.</summary>
    private void Invite()
    {
        if (_closed || _scene is not { } scene) return;
        var server = _retro.Host.Server;
        var all = _retro.Settings.Walkers ? Together(server.Me, server.People, server.Party, server.BrowsingOf) : [];
        if (all.SequenceEqual(_guests)) return;
        scene.Guests = _guests = all;
        Ready();
        if (_play is not null) Hands();
    }

    /// <summary>Those of a party who are there, whoever looks first. Nobody without a party, or while there is no one else in it.</summary>
    internal static List<Guest> Together(Person? me, IEnumerable<Person> people, Party? party, Func<string, Browsing?> looks)
    {
        if (me is null || party is null) return [];
        Guest Of(Person p)
        {
            var at = p.Id != me.Id && looks(p.Id) is { App: PartyItem.Game } b ? b : null;
            return new(p.Id, Avatar.IdOf(p.Avatar, p.Face), p.Colour, p.Id == me.Id, at?.Item, HeldThere.Console(at?.Place));
        }
        var others = people.Where(p => p.Online && p.Id != me.Id && party.Members.Contains(p.Id)).OrderBy(p => party.PlayerOf(p.Id) is >= 0 and var n ? n : 99).Take(7).ToList();
        return others.Count == 0 ? [] : [Of(me), .. others.Select(Of)];
    }

    /// <summary>What the characters hold while they play.</summary>
    private void Hands() { if (_guests.Count > 0 && _focus is { } played && _scene is { } scene) scene.Pad = PadSketch.InHand(played.Game.Console); }
    /// <summary>The controller of the console in focus is made while one looks around, so that it is there when a game starts.</summary>
    private void Ready() { if (_guests.Count > 0 && _focus is { } at) _ = PadSketch.Ahead(at.Game.Console); }
    private List<Guest> _guests = [];
    private void Looks(string person) { if (_guests.Any(g => !g.Me && g.Key == person)) Invite(); }

    /// <summary>The others of the party are told which game is in focus, or that none is.</summary>
    private void Say(Game? g)
    {
        _sayed = g;
        _teller.Say(g is null ? null : new(PartyItem.Game) { Place = HeldThere.Place(g.Console.Id, _held is { } h ? HeldThere.Of(h) : null, _scene?.Skin.Id), Item = g.Id, Title = g.Title, Detail = g.Console.Name, Picture = Papers.Cover(g) });
    }
    private Game? _sayed;
    private readonly Teller _teller;

    /// <summary>
    /// Goes to a game on the shelf as a press would, and holds its box or manual as the one does who is followed. False, and nothing is done, while something
    /// else is going on or it is not there.
    /// </summary>
    internal bool Follow(Browsing sees)
    {
        if (_closed || !_revealed || _play is not null || _asks || _themes is not null || _bar is not null || _want is not null || _retro.Host.MenuOpen || _shelf?.Find(sees.Item ?? "") is not { } at) return false;
        // In a locked party the room looks as the host's does. Whoever follows by choice keeps their own.
        if (_retro.Host.Server.Party?.Locked == true && HeldThere.LookOf(sees.Place) is { } look && Skin.All.FirstOrDefault(s => s.Id == look) is { } skin && _scene is { } scene && scene.Skin != skin && !Holds) { _lentLook = true; Wear(skin); }
        _sees = sees;
        if (_letting) return true; // It goes on when that is back.
        var shown = HeldThere.Read(sees.Place);
        if (_held is { } h)
        {
            if (shown is { } s && _focus?.Game.Id == at.Game.Id && s.What == h.What) Lead(h, s); else LetGo();
            return true;
        }
        if (at.Game.Id != _focus?.Game.Id) To(at);
        if (shown is { } first) { Take(first.What); if (_held is { } now) Lead(now, first); }
        return true;
    }

    private Browsing? _sees;
    /// <summary>The room has the look of the host, and gets its own back.</summary>
    private bool _lentLook;
    /// <summary>What has no manual here, so that it is said once.</summary>
    private Holding? _lacks;

    private void Lead(Holding h, HeldThere to)
    {
        if (_lacks == h)
        {
            if (to.Reading) to = to with { Reading = false, Near = false, X = 0, Y = 0 };
            else { _lacks = null; _notes++; _scene?.Say("note", null); }
        }
        var did = h.Follow(to);
        if (did != Holding.Did.Nothing) Handle(did);
    }

    private bool Follows => _retro.Host.Server is { Party: { } p, Me.Id: var me } && p.Host != me && (p.Locked || p.Follows?.Contains(me) == true);

    /// <summary>Nobody is followed any more, or not with the look of their room.</summary>
    private void Unfollow()
    {
        if (!Follows && _sees is not null) { _sees = null; Say(); }
        if (!_lentLook || _closed || Holds || Follows && _retro.Host.Server.Party?.Locked == true) return;
        _lentLook = false;
        Wear(Skin.Of(_retro.Settings.RoomSkin));
    }

    /// <summary>What it is doing until it can be seen.</summary>
    public (string, double?) Doing => _scene?.Doing ?? ("Opening game room", null);

    /// <summary>The light goes on.</summary>
    public void Reveal()
    {
        if (_closed || _scene is not { } scene) return;
        _revealed = true;
        _window.Visibility = Visibility.Visible;
        UpdateLayout();
        Settle();
        scene.Reveal();
        Wanted();
    }

    /// <summary>Pages are 16:9 in the middle of a wider screen. A room has something to show beside that.</summary>
    private void Spread()
    {
        var host = _retro.Host;
        if (ActualWidth <= 0 || host.UiScale <= 0 || host.Window is not { ActualWidth: > 0 } w) return;
        var side = Math.Max(0, (w.ActualWidth / host.UiScale - ActualWidth) / 2);
        _window.Margin = new Thickness(-side, 0, -side, 0);
        host.Later(Settle);
    }

    /// <summary>The window has its place at once, and does not grow with the page.</summary>
    private void Settle()
    {
        if (_closed) return;
        for (DependencyObject? e = this; e is FrameworkElement f && f is Screen; e = VisualTreeHelper.GetParent(e)) f.RenderTransform = Transform.Identity;
        _window.UpdateWindowPos();
        _window.Measure();
    }

    private void OnLibrary() => _retro.Host.Later(() => Fill());

    /// <summary>What stands on the shelf.</summary>
    private static (List<Game> Games, List<Game> Lately, List<Game> Favourites) Wall(Retro retro)
    {
        var (games, records) = (retro.Games, retro.Settings.Games);
        if (retro.Theirs.Shown) return (games, [], []); // What was played here says nothing about them.
        return (games, games.Where(g => Kit.All.ContainsKey(g.Console.Id) && records.GetValueOrDefault(g.Id)?.Played is not null).OrderByDescending(g => records[g.Id].Played).Take(Shelf.Recent).ToList(),
            games.Where(g => records.GetValueOrDefault(g.Id)?.Favourite == true).ToList());
    }
    private static float WideOf(Retro retro) => retro.Host.Window is { ActualHeight: > 0 } w ? (float)(w.ActualWidth / w.ActualHeight) : 16 / 9f;

    /// <summary>What takes the longest when the room is opened, done before anybody does that: its models, and the light of the room that will be seen first. On the thread of the interface.</summary>
    public static void Prepare(Retro retro)
    {
        var (games, lately, favourites) = Wall(retro);
        var shelf = new Shelf(games, lately, favourites, Skin.Of(retro.Settings.RoomSkin).Showcase);
        if (shelf.Places.Count == 0) return;
        _ = Models.Ready(Skin.Of(retro.Settings.RoomSkin));
        // The first picture of the loading screen takes ten times as long as the second, and it comes just when the card on the home page starts to grow.
        Loader.Warm();
        _ = Baker.For(Skin.Of(retro.Settings.RoomSkin).For(shelf.Places[0].Kit), World.EndOf(shelf, WideOf(retro)), true);
    }

    /// <param name="playing">While a game runs nobody sees the wall. What was played lately has its new order when they come back.</param>
    private void Fill(bool playing = false)
    {
        if (_closed || _scene is not { } scene || _play is not null != playing || _held is not null || _letting) return;
        if (_retro.Games.Count == 0) return; // The page around this one shows the list then.
        var (games, lately, favourites) = Wall(_retro);
        var filled = $"{(scene.Skin.Showcase is null ? "" : scene.Skin.Id)}|{_retro.Settings.Covers}|{_retro.Theirs.Shown}|{string.Join(',', games.Select(g => g.Id))}|{string.Join(',', lately.Select(g => g.Id))}|{string.Join(',', favourites.Select(g => g.Id))}";
        if (filled != _filled)
        {
            var shelf = new Shelf(games, lately, favourites, scene.Skin.Showcase);
            if (playing && (_focus is null || shelf.Find(_focus.Game.Id) is null)) return;
            (_filled, _shelf) = (filled, shelf);
            if (_shelf.Places.Count == 0) { _broken(); return; }
            // From the list to the same game. Otherwise what was played last is right there.
            _focus = _focus is { } was ? _shelf.Again(was) ?? _shelf.Places[0] : (_short ? _shelf.Find(_retro.At) : null) ?? _shelf.Places[0];
            Baker.For(scene.Skin.For(_focus.Kit), World.EndOf(_shelf, WideOf(_retro)));
            if (_bar is not null) { _bar = null; scene.Bar(null); }
            _consoles = Browse.Consoles(_shelf, _focus);
            scene.Fill(_shelf, _focus);
            Ready();
        }
        if (!playing) Tell();
    }

    // ---- Words ----

    private bool HasPlace(Game g) => !g.Theirs && _retro.Saves.Of(g).When("auto") is not null;

    /// <summary>What is known about the game in focus. While somebody runs along the shelf, nothing is said.</summary>
    private async void Tell()
    {
        if (_focus is not { } p || _scene is not { } scene) return;
        var g = p.Game;
        _retro.At = g.Id;
        _retro.Spots[Part(p)] = g.Id;
        Say(g);
        scene.Faces = _retro.Host.Server.Party is { Members.Count: > 1 };
        var turn = ++_turn;
        await Task.Delay(110);
        if (turn != _turn || _closed) return;
        var record = g.Theirs ? null : _retro.Settings.Games.GetValueOrDefault(g.Id);
        var (starred, resumes) = (record?.Favourite == true, HasPlace(g));
        var facts = string.Join("   ·   ", new[] { g.Theirs ? $"From {_retro.Theirs.Host}'s shelf" : null, g.Console.Name, g.Fact?.Year?.ToString(), g.Fact?.Genre, g.Fact?.Developer ?? g.Fact?.Publisher, Pieces.PlayersText(g), record?.Played is { } when ? "Played " + Pieces.Ago(when.ToLocalTime()) : null }.Where(s => !string.IsNullOrEmpty(s)));
        var (title, about) = (starred ? "★  " + g.Title : g.Title, g.About.Text);
        var hint = _bar is null && (InHand.With == Hand.Mouse || _shelf?.Next(p, Nav.Up) == p);
        scene.Say("hint", hint ? "hint" : null, new Size(Browse.HintWide, Browse.HintHigh), Browse.Hint);
        var play = g.Theirs ? "Add to queue" : resumes ? "Continue" : "Play";
        (Nav Does, string? Key, string Says)[] keys = _bar is not null ? InHand.With == Hand.Mouse ? [] : [(Nav.Select, InHand.Name(Nav.Select), "Select"), (Nav.Back, InHand.Name(Nav.Back), "Cancel")]
            : InHand.With == Hand.Mouse ? [(Nav.Select, "Click", play), (Nav.PlayPause, "View box", ""), (Nav.Menu, "Right-click", "More")]
            : [(Nav.Select, InHand.Name(Nav.Select), play), (Nav.PlayPause, GamesScreen.LookKey, "View box"), (Nav.Menu, InHand.Name(Nav.Menu), "More")];
        PadStyle? pad = InHand.With == Hand.Controller ? InHand.Pad : null;
        keys = [.. keys.Where(k => k.Key is not null)];
        var (places, wide) = Along(pad, keys);
        // A mouse that nobody has moved yet can click it too.
        _clicks = [.. keys.Select((k, n) => (k.Does, (float)((places[n] - 12) / wide), (float)((places[n] + KeyWide(pad, k) + SaysWide(k) + 12) / wide))).Where(k => k.Does == Nav.PlayPause)];
        scene.Say("keys", $"{play} {_bar is null} {pad} {string.Join(' ', keys.Select(k => k.Key))}", new Size(wide, 60), unit => Keys(unit, pad, keys, places, wide));
        // Both are in one line, and the words about the game make room.
        var page = _window.ActualHeight > 0 ? Math.Min(1920, _window.ActualWidth / _window.ActualHeight * 1080) : 1920;
        var room = Math.Min(1080, page - 2 * Scene.Edge - wide - 24);
        scene.Say("info", $"{title}|{facts}|{room}", new Size(room, 330), unit => Info(unit, title, facts, about, room));
    }

    private static readonly Brush Dim = Pieces.Solid(Color.FromRgb(0xC4, 0xC8, 0xD0)), Bright = Pieces.Solid(Color.FromRgb(0xF4, 0xF5, 0xF7)), Shade = Pieces.Solid(Colors.Black, 0.55);

    private static DrawingVisual Info(double unit, string title, string facts, string? about, double room)
    {
        var v = new DrawingVisual();
        using var d = v.RenderOpen();
        d.PushTransform(new ScaleTransform(unit, unit));
        var low = 326.0;
        void Line(string text, double size, Brush colour, bool bold, int lines, double gap)
        {
            var t = Ink.Text(text, size, colour, bold);
            (t.MaxTextWidth, t.MaxLineCount, t.Trimming, t.LineHeight) = (room - 4, lines, TextTrimming.CharacterEllipsis, size * 1.32);
            low -= t.Height;
            var dark = Ink.Text(text, size, Shade, bold);
            (dark.MaxTextWidth, dark.MaxLineCount, dark.Trimming, dark.LineHeight) = (room - 4, lines, TextTrimming.CharacterEllipsis, size * 1.32);
            d.DrawText(dark, new Point(1.5, low + 2));
            d.DrawText(t, new Point(0, low));
            low -= gap;
        }
        if (!string.IsNullOrEmpty(about)) Line(about, 22, Dim, false, 3, 10);
        Line(facts, 21, Bright, false, 1, 4);
        Line(title, title.Length > 40 ? 42 : 54, Bright, true, 1, 0);
        return v;
    }

    private static PadButton ButtonOf(Nav does) => does switch { Nav.Select => PadButton.South, Nav.PlayPause => PadButton.West, Nav.Back => PadButton.East, Nav.Forward => PadButton.RightTrigger, _ => PadButton.North };
    private static double KeyWide(PadStyle? pad, (Nav Does, string? Key, string Says) k) => pad is { } style ? Pieces.Button(style, ButtonOf(k.Does), 40, 1).Wide : Ink.Text(k.Key!, 19, Bright, true).Width + 26;
    private static double SaysWide((Nav Does, string? Key, string Says) k) => k.Says == "" ? 0 : 12 + Ink.Text(k.Says, 21, Bright).Width;

    /// <summary>Where each button begins, and how wide they are all together.</summary>
    private static (double[] Places, double Wide) Along(PadStyle? pad, (Nav Does, string? Key, string Says)[] all)
    {
        var (places, x) = (new double[all.Length], 4.0);
        for (var i = 0; i < all.Length; i++) { places[i] = x; x += KeyWide(pad, all[i]) + SaysWide(all[i]) + 32; }
        return (places, Math.Ceiling(Math.Max(100, x - 28)));
    }

    private static DrawingVisual Keys(double unit, PadStyle? pad, (Nav Does, string? Key, string Says)[] all, double[] places, double wide)
    {
        var v = new DrawingVisual();
        using var d = v.RenderOpen();
        d.PushTransform(new ScaleTransform(unit, unit));
        for (var i = 0; i < all.Length; i++)
        {
            var (x, w) = (places[i], KeyWide(pad, all[i]));
            // The button as it looks on the controller.
            if (pad is { } style) d.DrawImage(Pieces.Button(style, ButtonOf(all[i].Does), 40, unit).Picture, new Rect(x, 10, w, 40));
            else
            {
                var k = Ink.Text(all[i].Key!, 19, Bright, true);
                d.DrawRoundedRectangle(Pieces.Solid(Colors.Black, 0.45), new Pen(Pieces.Solid(Colors.White, 0.6), 1.5), new Rect(x, 12, w, 36), 10, 10);
                d.DrawText(k, new Point(x + 13, 30 - k.Height / 2));
            }
            var t = Ink.Text(all[i].Says, 21, Bright);
            d.DrawText(t, new Point(x + w + 12, 30 - t.Height / 2));
        }
        return v;
    }

    internal static DrawingVisual Note(double unit, string text)
    {
        var v = new DrawingVisual();
        using var d = v.RenderOpen();
        d.PushTransform(new ScaleTransform(unit, unit));
        d.DrawRoundedRectangle(Pieces.Solid(Color.FromRgb(0x12, 0x13, 0x18), 0.92), null, new Rect(new(), NoteSize(text)), 26, 26);
        d.DrawText(NoteText(text), new Point(40, 30));
        return v;
    }
    private static FormattedText NoteText(string text)
    {
        var t = Ink.Text(text, 26, Bright);
        (t.MaxTextWidth, t.TextAlignment, t.LineHeight) = (800, TextAlignment.Center, 38);
        return t;
    }
    /// <summary>As high as its words need: what a console is missing takes many lines.</summary>
    internal static Size NoteSize(string text) => new(880, Math.Ceiling(NoteText(text).Height) + 60);
    /// <summary>Long enough to read it from the couch.</summary>
    internal static int NoteTime(string text) => Math.Clamp(text.Count(c => c == ' ') * 330, 7000, 25000);
    private int _notes;

    private async void SayNote(string text)
    {
        var mine = ++_notes;
        _scene?.Say("note", text, NoteSize(text), unit => Note(unit, text));
        await Task.Delay(NoteTime(text));
        if (!_closed && mine == _notes) _scene?.Say("note", null);
    }

    private Running? _tells;
    /// <summary>The television shows only snow for as long as a console takes. When that is more than a moment, it shows what is being done instead, until the game is there.</summary>
    private async void Tells(Running play, int wait = 0)
    {
        if (wait > 0) await Task.Delay(wait);
        if (_tells == play) return;
        _tells = play;
        while (!_closed && _play == play && !_coming && !_arrived && play.Doing is { } now)
        {
            if (_focus is { } at) _scene?.Tell(at.Game.Title, now.What, now.Share, Drawn(play, at.Kit));
            await Task.Delay(100);
        }
    }

    /// <summary>How the television draws that: as the game will be drawn. The filter of a handheld is for its own small screen.</summary>
    private Showing Drawn(Running play, Kit kit)
    {
        var how = play.Showing() with { Shape = "tv", NoEdges = false };
        return !kit.Handy || _retro.Host.Filters.FirstOrDefault(f => f.Id == Retro.Plain) is not { } plain ? how : how with { Filter = plain, Values = plain.Values(new()) };
    }

    // ---- Moving ----

    public override bool OnNav(Nav key)
    {
        if (_asks)
        {
            if (key is Nav.Select or Nav.Play or Nav.PlayPause) Press(); else if (key is Nav.Back or Nav.Stop or Nav.Menu) Spare();
            return true;
        }
        if (_held is { } held) { Push(held, key); return true; }
        if (_themes is not null) { Choose(key); return true; }
        if (_letting) { if (_play is null && Moves(key)) _then = key; return true; }
        if (_play is { } play)
        {
            if (_coming) { if (Moves(key)) _then = key; _scene?.Hurry(); return true; }
            if (_arrived) return play.OnNav(key);
            if (key is Nav.Back or Nav.Stop or Nav.Menu) Leave();
            else if (key is Nav.Select or Nav.Play or Nav.PlayPause) _scene?.Hurry();
            return true;
        }
        if (_scene is null || !_revealed || _shelf is null || _focus is not { } at) return key != Nav.Back;
        _scene.Touch();
        if (_bar is { } bar && Along(bar, key)) return true;
        at = _focus;
        switch (key)
        {
            case var _ when Moves(key):
                if (_shelf.Next(at, key) is var next && next != at) { Tick(); To(next); }
                else if (key == Nav.Up) Open();
                return true;
            case Nav.Select or Nav.Play: Chosen(at.Game); return true;
            case Nav.PlayPause: Take(Wish.Box); return true;
            case Nav.Forward: Looks(); return true;
            case Nav.Rewind: Open(); return true;
            case Nav.Next or Nav.Previous: Step(key == Nav.Next ? 1 : -1); return true;
            case Nav.Menu:
                _scene.Under = true; // Before it is made, not when it is there.
                _free = 0;
                _retro.Host.ShowMenu(Items, at.Game.Title, LibraryScreen.CardOf(_retro, at.Game));
                return true;
            default: return false;
        }
    }

    // ---- From console to console ----

    /// <summary>All parts of the wall, for going from one to the next.</summary>
    private Browse.Line? _consoles;

    /// <summary>What a part of the wall is remembered by. The games of a host are others.</summary>
    private static string Part(Place p) => $"{(p.Game.Theirs ? "theirs " : "")}{(p.Prized ? p.Section.ToString() : p.Kit.Id)}";
    /// <summary>Where they last were in the part that begins with this place. What was played lately always begins with the newest.</summary>
    private Place? Been(Place first) => first.Section != Section.Lately && _shelf?.Find(_retro.Spots.GetValueOrDefault(Part(first)), first.Section) is { } p && Browse.Together(p, first) ? p : null;
    /// <summary>Where to go in that part: where they last were, or the middle letter when they have not been there.</summary>
    private Place Into(Place first) => Been(first) ?? (_shelf?.Letters(first) is { Count: > 0 } l ? l[Shelf.Middle(l)].First() : first);

    /// <summary>To the next console at once, or to the one before.</summary>
    private void Step(int by)
    {
        if (_consoles is not { All.Count: > 1 and var n } all || _focus is not { } at) return;
        Tick();
        To(Into(all.All[(all.All.ToList().FindIndex(c => Browse.Together(c.First, at)) + by + n) % n].First));
    }

    // ---- Above the shelves ----

    /// <summary>The bar with the consoles and letters, while somebody is there.</summary>
    private Browse? _bar;
    private int _look;

    private void Open()
    {
        if (_shelf is not { } shelf || _focus is not { } at || _bar is not null) return;
        Sounds.Play(Cue.Move);
        _scene?.Bar(_bar = new Browse(shelf, at, Been));
        Tell();
    }

    /// <summary>Back to the shelf, at what was chosen or at the place they came from.</summary>
    private void Shut(Place to)
    {
        _bar = null;
        _look++;
        _scene?.Bar(null);
        To(to);
    }

    /// <summary>A press while the bar is open. False when it is for the game in focus.</summary>
    private bool Along(Browse bar, Nav key)
    {
        switch (key)
        {
            case Nav.Back: Sounds.Play(Cue.Move); Shut(bar.From); return true;
            case Nav.Select: Sounds.Play(Cue.Move); Shut(bar.Goal); return true;
            case Nav.Up or Nav.Down or Nav.Left or Nav.Right:
                var low = bar.Low;
                if (!bar.Go(key, out var moved)) { Sounds.Play(Cue.Move); Shut(bar.Goal); return true; }
                if (moved || low != bar.Low) Sounds.Play(Cue.Move);
                _scene?.Bar(bar);
                if (moved) Glance(bar);
                return true;
            // The button that opened it goes on, as with the themes.
            case Nav.Rewind or Nav.Next or Nav.Previous:
                Sounds.Play(Cue.Move);
                var other = bar.Step(key == Nav.Previous ? -1 : 1);
                _scene?.Bar(bar);
                if (other) Glance(bar);
                return true;
            // Whatever else is pressed is meant for the game that was chosen.
            default: Shut(bar.Goal); return false;
        }
    }

    /// <summary>The shelf goes along, when somebody stays at a choice for a moment. Not to every one on the way, for each console has its own room.</summary>
    private async void Glance(Browse bar)
    {
        var look = ++_look;
        _scene?.Ahead(bar.Goal);
        await Task.Delay(220);
        if (look == _look && !_closed && _bar == bar && _play is null) To(bar.Goal);
    }

    /// <summary>A click on the bar, or on what says that it is there.</summary>
    private bool Above(float x, float y)
    {
        if (!_revealed || _focus is null || _window.ActualHeight <= 0) return false;
        var wide = 1080 * _window.ActualWidth / _window.ActualHeight;
        var (across, down) = ((x + 1) / 2 * wide - (wide - Math.Min(wide, Browse.Page)) / 2, (1 - y) / 2 * 1080);
        if (_bar is not { } bar)
        {
            if (Math.Abs(across - Browse.Page / 2) > Browse.HintWide / 2 || down is < Browse.HintTop or > Browse.HintTop + Browse.HintHigh) return false;
            _retro.Host.Later(Open);
            return true;
        }
        if (bar.At(across, down) is not { } hit) return false;
        _retro.Host.Later(() =>
        {
            if (_bar != bar) return;
            Sounds.Play(Cue.Move);
            var chosen = bar.Low == hit.Low || !hit.Low;
            var moved = bar.Choose(hit.Low, hit.Index);
            // A second click takes it, as with the themes.
            if (!moved && chosen) { Shut(bar.Goal); return; }
            _scene?.Bar(bar);
            if (moved) Glance(bar);
        });
        return true;
    }

    /// <summary>From where to where in the words at the right below a click does something else than on the shelf, from 0 to 1.</summary>
    private (Nav Does, float From, float To)[] _clicks = [];
    /// <summary>A click on "View box".</summary>
    private bool Pressed(float x, float y)
    {
        if (!_revealed || _bar is not null || _scene?.AlongKeys(x, y) is not { } at || _clicks.FirstOrDefault(c => at >= c.From && at <= c.To) is not { To: > 0 } hit) return false;
        _retro.Host.Later(() => { if (_play is null && _themes is null) OnNav(hit.Does); });
        return true;
    }

    private static bool Moves(Nav key) => key is Nav.Left or Nav.Right or Nav.Up or Nav.Down or Nav.PageUp or Nav.PageDown;
    /// <summary>Where somebody wants to go next, who did not wait until the box was back on the shelf.</summary>
    private Nav? _then;

    /// <summary>The boxes are heard themselves. Without them, it is the sound of any other list.</summary>
    private void Tick() { if (_retro.Settings.RoomSound == Foley.None) Sounds.Play(Cue.Move); }

    private void To(Place p)
    {
        // A menu may still show places from before the wall changed.
        if (_shelf?.Places.Contains(p) == false && _shelf.Again(p) is { } now) p = now;
        _focus = p;
        _scene?.Look(p);
        Ready();
        Tell();
    }

    private void Click(Place p)
    {
        if (_play is not null || _shelf?.Places.Contains(p) != true) return;
        if (_bar is not null) Shut(p);
        else if (p == _focus) OnNav(Nav.Select);
        else { Tick(); To(p); }
    }

    public override void OnLetter(char c)
    {
        if (_play is not null || _held is not null || _letting || _themes is not null || _focus is null || _shelf is null) return;
        if (_bar is { } bar) Shut(bar.Goal);
        var at = _focus;
        c = char.ToUpperInvariant(c);
        // On the shelf of this console, or else the next one that has it.
        if (_shelf.Places.FirstOrDefault(p => !p.Prized && p.Kit.Machine == at.Kit.Machine && p.Game.Letter == c) is { } here) To(here);
        else if (_shelf.Places.FirstOrDefault(p => !p.Prized && p.Game.Letter == c) is { } there) To(there);
    }

    /// <summary>A remote without Play/Pause has no button for the box. Then the menu does it.</summary>
    private static bool Boxless => InHand.With == Hand.Remote && GamesScreen.LookKey is null;

    private IEnumerable<MenuItem> Items()
    {
        if (_focus is not { } at || _shelf is not { } shelf) yield break;
        foreach (var i in GameMenu.For(_retro, at.Game, () => Fill(), Play, null, Boxless ? Take : null)) yield return i;
        yield return MenuItem.Heading("Game room");
        yield return new("Jump to", () => { }) { Icon = MenuIcons.Rows, Value = () => at.Section == Section.Console ? at.Game.Console.Name : shelf.Bays[at.Bay].Name, Help = "Jump to a console, a letter, favourites or recent games." + (GamesScreen.ConsolesKey is { } jump ? $" Shortcut: {jump}" : ""), Sub = () => Places(shelf, at) };
        yield return new("Theme", Looks) { Icon = MenuIcons.Screen, Value = () => _scene?.Skin.Name ?? "", Help = "Change the look of the game room or switch to list view." + (GamesScreen.ThemeKey is { } key ? $" Shortcut: {key}" : "") };
        var server = _retro.Host.Server;
        if (Together(server.Me, server.People, server.Party, _ => null).Count > 0) yield return new("Characters", () => { _retro.Settings.Walkers = !_retro.Settings.Walkers; _retro.Settings.Save(); Invite(); }, Then.Stay) { Icon = MenuIcons.Person, On = () => _retro.Settings.Walkers, Help = "Shows the characters of everyone in your party in the game room. They walk along the shelves and sit down to play." };
        yield return new("Controllers", () => _retro.Host.Open(new PadsScreen(_retro)), Then.Leave) { Icon = MenuIcons.Pad };
        yield return new("Settings", () => _retro.Host.ShowSettings(_retro.Host.Manifest.Name), Then.Leave) { Icon = MenuIcons.Settings };
    }

    /// <summary>All places to go to at once.</summary>
    private IEnumerable<MenuItem> Places(Shelf shelf, Place at)
    {
        foreach (var (section, name, icon) in new[] { (Section.Lately, "Recently played", MenuIcons.Clock), (Section.Favourites, "Favourites", GameMenu.Star) })
            if (shelf.Places.FirstOrDefault(p => p.Section == section) is { } first) yield return new(name, () => To(first), Current: at.Section == section) { Icon = icon };
        var kinds = shelf.Places.Where(p => !p.Prized).GroupBy(p => p.Kit.Machine).ToList();
        if (shelf.Letters(at) is { Count: > 1 } letters)
            yield return new("Jump to letter", () => { }) { Icon = MenuIcons.Rows, Value = () => at.Game.Letter.ToString(), Sub = () => letters.Select(l => new MenuItem(l.Key.ToString(), () => To(l.First()), Current: l.Key == at.Game.Letter) { Value = () => l.Count().ToString() }) };
        if (kinds.Count > 1) yield return MenuItem.Heading("Consoles");
        if (kinds.Count > 1)
            foreach (var k in kinds)
                yield return new(k.First().Game.Console.Name, () => To(Into(k.First())), Current: !at.Prized && k.Key == at.Kit.Machine) { Value = () => k.Count().ToString() };
    }

    // ---- The look of the room ----

    /// <summary>The strip to choose from, while it is there, and the look that the room had before.</summary>
    private Themes? _themes;
    private Skin? _before;
    /// <summary>What is seen behind the strip while it is at the list.</summary>
    private readonly ListPage _page;
    private int _tries;

    private void Looks()
    {
        if (_closed || !_revealed || _scene is not { } scene || _play is not null || _held is not null || _letting || _themes is not null) return;
        if (_bar is { } bar) Shut(bar.Goal);
        (_before, _themes) = (scene.Skin, new(Themes.Of(scene.Skin)));
        _notes++;
        scene.Say("note", null);
        scene.Whole = true;
        scene.Themes(_themes.At);
        _page.Ahead();
        Sounds.Play(Cue.Move);
        Say();
    }

    private void Choose(Nav key)
    {
        if (_themes is not { } t || _scene is null) return;
        switch (key)
        {
            case Nav.Left or Nav.Up or Nav.PageUp: t.Go(-1); Chosen(t); break;
            case Nav.Right or Nav.Down or Nav.PageDown or Nav.Forward: t.Go(1); Chosen(t); break;
            case Nav.Select or Nav.Play: Take(t.Now); break;
            case Nav.Back or Nav.Stop or Nav.Menu: Sounds.Play(Cue.Move); Done(_before!); break;
        }
    }

    /// <summary>A click on one of the strip chooses it, and a second one takes it. So does a click on the room that is seen.</summary>
    private void Point(float x, float y)
    {
        if (_themes is not { } t || _window.ActualHeight <= 0) return;
        var wide = 1080 * _window.ActualWidth / _window.ActualHeight;
        var hit = t.On((x + 1) / 2 * wide, (1 - y) / 2 * 1080, wide);
        if (hit is { } i && i != t.At) { t.To(i); Chosen(t); } else if (hit is not null) Take(t.Now);
    }

    private async void Chosen(Themes t)
    {
        Sounds.Play(Cue.Move);
        _scene?.Themes(t.At);
        if (t.Now.Skin is null) _page.Show(); else _page.Hide();
        Say();
        // The room goes along when somebody stays at one for a moment, so that running along the strip stays light.
        var mine = ++_tries;
        await Task.Delay(170);
        if (mine == _tries && !_closed && _themes == t && t.Now.Skin is { } s) Wear(s);
    }

    private void Wear(Skin s)
    {
        if (_scene is not { } scene || scene.Skin == s) return;
        scene.Skin = s;
        Fill();
        if (_sayed is { } g) Say(g);
    }

    private void Take(Themes.Choice c)
    {
        Sounds.Play(Cue.Select);
        Themes.Keep(_retro.Settings, c);
        if (c.Skin is null) { _around.Again(); (_themes, _before) = (null, null); return; } // The list takes the place of all this.
        Done(c.Skin);
    }

    private void Done(Skin s)
    {
        (_themes, _before) = (null, null);
        _tries++;
        _page.Hide();
        Wear(s);
        if (_scene is not { } scene) return;
        scene.Themes(null);
        scene.Whole = false;
        scene.Say("held", null);
        if (_want is not null) Wanted();
    }

    // ---- In the hand ----

    /// <summary>What the buttons do with the box in the hand, or with its manual.</summary>
    private Holding? _held;
    /// <summary>It is on its way back.</summary>
    private bool _letting;
    public bool Holds => _held is not null || _letting;
    private CancellationTokenSource? _fetch;

    /// <summary>Takes the box in focus from the shelf, or only wants its manual. While a game runs, <see cref="HeldOver"/> does that.</summary>
    private void Take(Wish what)
    {
        if (_closed || _held is not null || _letting || _scene is null || _focus is null || _play is not null) return;
        _notes++;
        _scene.Say("note", null);
        _held = new Holding(what, _focus.Kit.Loose) { Opens = what == Wish.Box, Manual = _retro.Papers.HasManual(_focus.Game) };
        if (_retro.Settings.RoomSound == Foley.None) Sounds.Play(Cue.Select);
        Show();
        if (what == Wish.Manual) Fetch();
    }

    private void Show()
    {
        if (_held is not { } h || _scene is not { } scene) return;
        if (_window.ActualHeight > 0) h.Aspect = _window.ActualWidth / _window.ActualHeight;
        scene.Hold(h.Now);
        Say();
        if (_sayed is { } g) Say(g);
    }

    /// <summary>What it is, and which button does what.</summary>
    private void Say()
    {
        if (_themes is { } themes && _scene is { } room)
        {
            var look = Caption.Of(themes.Now);
            room.Say("held", look.Key, look.Size, look.Draw);
            return;
        }
        if (_asks && _focus is { } at)
        {
            var ask = Caption.Of(at.Kit.HasReset);
            _scene?.Say("held", ask.Key, ask.Size, ask.Draw);
            return;
        }
        if (_held is not { } h || _focus is not { } p) return;
        // Nobody can press anything while following, and who is followed is said there.
        if (_sees is not null && Follows) { _scene?.Say("held", null); return; }
        var c = Caption.Of(h, p.Game.Title, _retro.Papers.HasManual(p.Game), p.Kit.Medium);
        _scene?.Say("held", c.Key, c.Size, c.Draw);
    }

    /// <summary>For what is only so while a button is held.</summary>
    private readonly Grasp _grasp;

    private void Push(Holding h, Nav key, Hand? by = null)
    {
        var did = h.Press(key);
        if (key == Nav.Forward && h.Slid) _grasp.Down(by);
        Handle(did);
    }

    private void Handle(Holding.Did did)
    {
        if (_held is not { } h) return;
        if (did is Holding.Did.Moved or Holding.Did.Turned or Holding.Did.Leafed) Tick();
        if (did == Holding.Did.Away) { LetGo(); return; }
        if (did == Holding.Did.Leafed && !Follows && _focus is { } at) { _retro.Settings.Of(at.Game).ManualLeaf = h.Leaf; _retro.Settings.Save(); }
        // Whoever goes on has read that there is no manual.
        if (!h.Reading && did != Holding.Did.Nothing) { _notes++; _scene?.Say("note", null); }
        if (did is Holding.Did.Shut or Holding.Did.Taken) _fetch?.Cancel();
        if (did == Holding.Did.Manual && h.Pages == 0) Fetch();
        Show();
    }

    private void LetGo()
    {
        if (_held is null) return;
        _fetch?.Cancel();
        (_held, _letting) = (null, true);
        _notes++;
        _scene?.Say("note", null);
        _scene?.Say("held", null);
        _scene?.Hold(null);
        if (_sayed is { } g) Say(g);
    }

    /// <summary>It is back where it belongs.</summary>
    private void Put()
    {
        _letting = false;
        if (_closed) return;
        Fill();
        if (_want is not null) { _then = null; Wanted(); return; }
        Unfollow();
        if (_sees is { } sees && Follows) { _then = null; Follow(sees); return; }
        var then = _then;
        _then = null;
        if (then is { } key && IsVisible) OnNav(key);
    }

    /// <summary>Gets the manual. The box is held for as long as that takes.</summary>
    private async void Fetch()
    {
        if (_held is not { } h || _focus is not { } p) return;
        void Without(string why)
        {
            h.Without();
            Show();
            if (_sees is not null && Follows) { _lacks = h; why = $"{_retro.Host.Server.People.FirstOrDefault(p => p.Id == _retro.Host.Server.Party?.Host)?.Name ?? "The host"} is reading the manual.\n{(_retro.Papers.HasManual(p.Game) ? why : "It isn't available on this PC.")}"; _notes++; _scene?.Say("note", why, NoteSize(why), unit => Note(unit, why)); return; } // For as long as they read.
            SayNote(why);
        }
        if (!_retro.Papers.HasManual(p.Game)) { Without("No manual is available for this game.\nTo add one, put a PDF with the same name next to the game file."); return; }
        var stop = _fetch = new CancellationTokenSource();
        // The box opens meanwhile, and the manual looks out of it as far as it has come in.
        void Wait(double part) { if (_closed || _held != h || stop.IsCancellationRequested || h.Pages > 0 || !h.Reading) return; (h.Slow, h.Got) = (true, Math.Max(h.Got, part)); Show(); }
        try
        {
            var got = _retro.Papers.Manual(p.Game, part => _retro.Host.Later(() => Wait(part)), stop.Token);
            // One that was read before is there at once, and nothing has to be said.
            if (await Task.WhenAny(got, Task.Delay(350)) != got) Wait(0);
            var book = await Booklet.Open(await got);
            if (_closed || _held != h || stop.IsCancellationRequested) return;
            _scene?.Read(book);
            h.Bring(book.Count, book.Shape, Follows ? 0 : _retro.Settings.Of(p.Game).ManualLeaf ?? 0);
            if (_sees is { } sees && Follows && HeldThere.Read(sees.Place) is { Reading: true } at) h.Follow(at); // They are pages ahead by now.
            Show();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is System.IO.IOException or System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            _retro.Host.Log($"the manual of {p.Game.Title}: {e.Message}");
            if (!_closed && _held == h) Without(e is System.IO.IOException ? e.Message : "Couldn't open this manual.");
        }
    }

    // ---- Playing ----

    /// <summary>It was never played, or not for a month.</summary>
    internal static bool Dusty(DateTime? played, DateTime now) => played is not { } when || now - when.ToUniversalTime() > TimeSpan.FromDays(30);

    /// <summary>Somebody here wants this game, which may first have to wait for others in a party.</summary>
    private void Chosen(Game g)
    {
        if (g.Theirs) { _retro.Theirs.Suggest(g); return; }
        void Go() => Play(HasPlace(g) ? "auto" : null);
        if (_retro.Theirs.Offer(g, Go, LibraryScreen.CardOf(_retro, g), Then.Close)) (_scene!.Under, _free) = (true, 0); else Go();
    }

    private void Play(string? slot)
    {
        if (_closed || _play is not null || _themes is not null || _scene is not { } scene || _focus is not { } at) return;
        if (!IsVisible) { _next = (slot, true); _retro.Host.CloseScreen(); return; } // From the page of the saves.
        // Nobody blows on what was played not long ago.
        var dusty = at.Kit.Blown && Dusty(_retro.Settings.Games.GetValueOrDefault(at.Game.Id)?.Played, DateTime.UtcNow);
        Run(scene, PlayScreen.ShowingOf(_retro, at.Game), dusty, lent =>
        {
            var play = new PlayScreen(_retro, at.Game, slot, (_window, lent, Leave, Reach));
            play.Failed += why => { if (_play != play) return; SayNote(why); Leave(); };
            play.Next = next => { _after = (next, true); Leave(); };
            play.Waiting += () => { if (_play == play) Tells(play); };
            return play;
        });
    }

    /// <summary>The game in focus goes into its console, and what runs it here is made.</summary>
    private void Run(Scene scene, Showing how, bool dusty, Func<Lent, Running> make)
    {
        if (scene.Go(how, dusty) is not { } lent) return;
        if (_retro.Settings.RoomSound == Foley.None) Sounds.Play(Cue.Select);
        _notes++;
        Hands();
        scene.Say("note", null);
        (_coming, _arrived) = (false, false);
        Children.Add(_play = make(lent));
    }

    // ---- What others open, or ask for ----

    /// <summary>What to go on to, as soon as nothing else is on its way.</summary>
    private PartyItem? _want;

    /// <summary>A game with this id can be put into its console.</summary>
    public static bool Knows(IEnumerable<Game> games, string id) => games.Any(g => g.Id == id && Kit.All.ContainsKey(g.Console.Id));

    /// <summary>Takes the game of an item to its console: one that the host of the party opened, or one here that somebody asked for. False when it is not on the shelf.</summary>
    public bool Want(PartyItem item)
    {
        if (_closed || !(HostGames.IdOf(item) is { } id ? Knows(_retro.Theirs.Games, id) : Knows(_retro.Library.Games, item.Key))) return false;
        _want = item;
        if (_play is null) Wanted();
        else if (_coming) _scene?.Hurry();
        else Leave();
        return true;
    }

    private async void Wanted()
    {
        if (_want is not { } item || _play is not null || _scene is not { } scene || !_revealed || !IsVisible) return;
        if (_themes is not null) { Choose(Nav.Back); return; } // It comes here again.
        if (_held is not null) LetGo();
        if (_letting) return; // It goes on when that is back.
        var far = HostGames.IdOf(item);
        bool Over() => far is not null && _retro.Host.Server.Party?.Now?.Item.Id != item.Id;
        if (Over()) { _want = null; return; }
        if (far is not null) _retro.Theirs.Show(true);
        Fill();
        if (_shelf?.Find(far ?? item.Key) is not { } at) { _want = null; if (far is not null) _retro.Host.Open(new FarScreen(_retro, item)); return; }
        if (_bar is not null || at != _focus)
        {
            // Along the shelf to it first.
            if (_bar is not null) Shut(at); else To(at);
            await Task.Delay(420);
            if (_want != item) return;
        }
        _want = null;
        if (_closed || _play is not null || Over()) return;
        if (far is null) { Play(HasPlace(at.Game) ? "auto" : null); return; }
        Run(scene, FarScreen.LookOf(_retro, at.Game.Console), false, lent => new FarScreen(_retro, item, at.Game.Console, (_window, lent, Leave)));
    }

    /// <summary>Nothing is on any more.</summary>
    private void Over()
    {
        if (_play is FarScreen f && _retro.With == f) _retro.With = null;
        _play = null;
    }

    // ---- Reset ----

    /// <summary>A finger is on the button of the console, and it is not sure yet whether it presses.</summary>
    private bool _asks;
    private long _asked;

    /// <summary>The console is seen again, with its button about to be pressed.</summary>
    private void Reach()
    {
        (_asks, _asked) = (true, Environment.TickCount64);
        _scene?.Reach();
        Say();
    }

    private void Press()
    {
        // The press that chose this in the menu may be a long one.
        if (!_asks || Environment.TickCount64 - _asked < 300) return;
        (_asks, _arrived) = (false, false);
        _scene?.Say("held", null);
        _play?.Again();
        _scene?.Press();
    }

    private void Spare()
    {
        if (!_asks) return;
        (_asks, _letting) = (false, true);
        _scene?.Say("held", null);
        _scene?.Spare();
    }

    private void Leave()
    {
        if (_play is null || _coming) return;
        if (_held is not null) LetGo();
        else
        {
            // From the console, whose button was not pressed or not yet left alone.
            if (_asks) _scene?.Say("held", null);
            (_asks, _letting) = (false, false);
        }
        (_coming, _then) = (true, null);
        // It may have become a favourite. The wall changes before anybody sees it again.
        if (_arrived) Fill(true);
        _play.Leave();
        if (_scene is not { } scene) return;
        scene.Showing = _play.Showing(); // Its filter may be another one by now.
        scene.Come();
    }

    /// <summary>The console is off.</summary>
    private void End()
    {
        if (_play is not { } play) return;
        play.Close();
        Children.Remove(play);
    }

    private void Back()
    {
        Over();
        (_coming, _arrived) = (false, false);
        Fill();
        _around.Again(); // There may be none left, when they were those of the host.
        if (_want is not null) { _then = null; Wanted(); return; }
        if (_after is { There: true } after) { (_after, _then) = (default, null); Play(after.Slot); return; }
        var then = _then;
        _then = null;
        if (then is { } key && IsVisible) OnNav(key);
    }
    /// <summary>The game goes on with another save as soon as it is out of its console.</summary>
    private (string? Slot, bool There) _after;

    public override void OnShown()
    {
        _retro.Host.Later(Settle);
        if (_held is not null || _letting || _asks) { _scene?.Touch(); return; }
        if (_play is { } play && _arrived) { play.OnShown(); return; }
        if (_scene is { } s) { s.Hdr = _retro.Host.Hdr.On; s.Touch(); if (_themes is null && s.Skin.Id != _retro.Settings.RoomSkin) { s.Skin = Skin.Of(_retro.Settings.RoomSkin); _filled = ""; } }
        if (_next is { There: true } next) { _next = default; Play(next.Slot); return; }
        Fill();
        Wanted();
        if (_scene is not null) _ = _retro.Library.Look(_retro.Settings.Folder);
    }

    public override bool OnKey(Key key, bool down, bool repeat)
    {
        if (key == Key.Tab && !down && _held is { Slid: true }) { _grasp.Up(); return true; }
        return Games(key, down, repeat);
    }
    private bool Games(Key key, bool down, bool repeat) => _held is null && !_letting && !_asks && _arrived && !_coming && _play?.OnKey(key, down, repeat) == true;
    public override bool OnEscape()
    {
        if (_held is not null || _letting || _asks || _themes is not null) return OnNav(Nav.Back);
        if (_play is null)
        {
            if (_bar is not { } bar) return false;
            Shut(bar.From);
            return true;
        }
        if (_arrived && !_coming) return _play.OnEscape();
        Leave();
        return true;
    }
    public override void OnLeaving() { if (_arrived && !_coming) _play?.OnLeaving(); }

    public override void Close()
    {
        if (_closed) return;
        _closed = true;
        _page.Hide();
        _peek.Stop();
        _fetch?.Cancel();
        InHand.Changed -= Tell;
        InHand.Changed -= Say;
        _retro.Library.Changed -= OnLibrary;
        _retro.Host.Server.Changed -= Invite;
        _retro.Host.Server.Changed -= Unfollow;
        _retro.Host.Server.BrowsingChanged -= Looks;
        _sayed = null;
        _teller.End(null);
        _retro.Theirs.Changed -= OnLibrary;
        // The game first, for it may be drawing on what belongs to the room.
        _play?.Close();
        Over();
        // It ends by itself, and its window goes after it. Home does not wait for that.
        _window.Visibility = Visibility.Hidden;
        if (_scene is { } scene)
        {
            scene.Dispose();
            _ = scene.Gone.ContinueWith(_ => _retro.Host.Later(_window.Dispose), TaskScheduler.Default);
        }
        else _window.Dispose();
        if (_hdr) _ = _retro.Host.UseHdr(false);
    }
}
