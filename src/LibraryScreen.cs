using VibeCast.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace VibeCast.Retro;

/// <summary>
/// All games, as their boxes. The game in focus tells about itself above, and its colours fill the page. Only the boxes in view exist, so
/// a thousand games move as lightly as ten. Pictures are made ready elsewhere, see <see cref="Boxes"/>.
/// </summary>
internal sealed class LibraryScreen : Screen
{
    internal const double Edge = 90, CardW = 292, CardH = 206, Gap = 26, LineH = CardH + 62, HeadH = 52, Top = 548;

    private sealed class Line(string? heading, List<Game> games)
    {
        public string? Heading => heading;
        public List<Game> Games => games;
        public double Y;
        public double High => LineH + (heading is null ? 0 : HeadH);
        public int At;
        /// <summary>Where the box in focus had it moved to, once it was shown.</summary>
        public double Scrolled;
        public bool Placed;
        public readonly Follow Slide = new();
        public Canvas? Box, Strip;
        public readonly TranslateTransform Move = new(Edge, 0);
        public readonly Dictionary<int, Card> Cards = [];
    }

    private readonly Retro _retro;
    private readonly Backdrop _back = new();
    private readonly Grid _content = new(), _hero = new() { Margin = new Thickness(Edge, 118, Edge, 0), VerticalAlignment = VerticalAlignment.Top, Height = 400 };
    private readonly Canvas _view = new() { Margin = new Thickness(0, Top - 40, 0, 0) }, _lines = new();
    private readonly TranslateTransform _scroll = new();
    private readonly ChipRow _chips = new() { Margin = new Thickness(40, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _pads = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _message = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    private ChipRow? _messageChips;
    private readonly GamesScreen _around;
    private string? _from;
    private readonly Chip _swap;
    /// <summary>What opens the themes, as it looks on what is used now.</summary>
    private void ShowSwap()
    {
        FrameworkElement sign;
        if (InHand.With == Hand.Controller) sign = PadGlyph.Draw(InHand.Pad, 34, PadButton.RightTrigger);
        else if (GamesScreen.ThemeKey is { } key)
            sign = new Border { BorderBrush = Pieces.Solid(Colors.White, 0.6), BorderThickness = new Thickness(1.5), Background = Ui.Background, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 3, 10, 5), Child = Ui.Label(key, 17, Ui.Text, bold: true) };
        else sign = MenuIcons.Draw(MenuIcons.Screen, 26, Ui.Dim, 2);
        sign.VerticalAlignment = VerticalAlignment.Center;
        _swap.Show(sign);
    }
    private Chip? _padChip, _consoles;
    private readonly TextBlock _name;
    private List<Game> _games = []; // Those that are shown: of all consoles or of one.
    private bool _several;
    private List<Line> _all = [];
    private int _line, _turn;
    private bool _onChips, _arrived;
    private readonly Follow _down = new();
    private readonly Stack<Card> _spare = [];
    private readonly Dictionary<string, List<Card>> _cards = []; // By game. One can be in several lines.
    private Card? _lit;
    private TimeSpan _drawn;
    private bool _moves;
    private long _pressed;
    private string _filled = "";
    private Game? _shown;

    /// <param name="around">What holds this list, and can show the games in another way.</param>
    /// <param name="at">The game that was looked at there.</param>
    public LibraryScreen(Retro retro, GamesScreen around, string? at = null)
    {
        (_around, _from) = (around, at);
        InHand.Changed += ShowSwap;
        _retro = retro;
        Background = Ui.Background;
        Children.Add(_back);
        var name = _name = Ui.Label("Retro games", 34, bold: true);
        name.VerticalAlignment = VerticalAlignment.Center;
        _consoles = _chips.Add("All consoles", Consoles, 21);
        _swap = _chips.Add("Theme", around.Themes, 21);
        ShowSwap();
        _chips.Add("Jump to letter", Letters, 21);
        _padChip = _chips.Add("Controllers", () => _retro.Host.Open(new PadsScreen(_retro)), 21);
        _chips.Add("Settings", () => _retro.Host.ShowSettings(_retro.Host.Manifest.Name), 21);
        var left = new StackPanel { Orientation = Orientation.Horizontal, Children = { name, _chips } };
        _content.Children.Add(new Grid { Height = 60, Margin = new Thickness(Edge, 38, Edge, 0), VerticalAlignment = VerticalAlignment.Top, Children = { left, _pads } });
        _content.Children.Add(_hero);
        _lines.RenderTransform = _scroll;
        _view.Children.Add(_lines);
        // Nothing shows right under the words. Lines that go there fade away on their way, see Show.
        _view.Clip = new RectangleGeometry(new Rect(0, 22, 20000, 20000));
        _view.Clip.Freeze();
        _content.Children.Add(_view);
        _content.Children.Add(_message);
        Children.Add(_content);
        _chips.Clicked += () => ToChips(true);
        SizeChanged += (_, e) => { if (e.WidthChanged) Fill(); };
        MouseWheel += (_, e) => OnNav(e.Delta > 0 ? Nav.Up : Nav.Down);
        _retro.Library.Changed += OnLibrary;
        _retro.Theirs.Changed += Fill;
        _retro.Pads.Changed += ShowPads;
        _retro.Boxes.Ready += OnBox;
        _retro.Boxes.Opened();
        IsVisibleChanged += (_, _) => { if (!IsVisible) Rest(); };
        ShowPads();
        if (!_retro.Library.Looked) _ = _retro.Library.Look(_retro.Settings.Folder);
        else Fill();
    }

    public override void Close()
    {
        InHand.Changed -= ShowSwap;
        _retro.Library.Changed -= OnLibrary;
        _retro.Theirs.Changed -= Fill;
        _retro.Pads.Changed -= ShowPads;
        _retro.Boxes.Ready -= OnBox;
        Tells(null);
        _turn++;
        Rest();
    }

    private void OnLibrary() => _retro.Host.Later(Fill);
    private void ShowPads()
    {
        _pads.Child = Pieces.PadsLine(_retro.Pads);
        if (_padChip is not null) _padChip.Label = "Controllers";
    }

    public override void OnShown()
    {
        // A game was played, so it comes first now. New files are found too.
        Fill();
        _ = _retro.Library.Look(_retro.Settings.Folder);
    }

    // ---- What there is ----

    private void Fill()
    {
        var lib = _retro.Library;
        var (shown, theirs) = (_retro.Games, _retro.Theirs.Shown);
        _name.Text = theirs ? $"{_retro.Theirs.Host}'s games" : "Retro games";
        _several = shown.Select(g => g.Console).Distinct().Skip(1).Any();
        var of = !_follows && _several && shown.Any(g => g.Console.Id == _retro.Settings.Shown) ? GameSystem.Of(_retro.Settings.Shown!) : null;
        var games = _games = of is null ? shown : [.. shown.Where(g => g.Console == of)];
        _consoles!.Label = of?.Name ?? "All consoles";
        if (games.Count == 0)
        {
            (_hero.Visibility, _view.Visibility) = (Visibility.Hidden, Visibility.Hidden);
            (_shown, _filled) = (null, "");
            Empty();
            _back.Show(Task.FromResult<BitmapSource?>(null));
            _all = [];
            if (lib.Looking || !lib.Looked) Say("Searching for games…", null);
            else if (_retro.Settings.Folder is null) Say("Choose your games folder", $"Choose one folder for all consoles. VibeCast also searches its subfolders and .zip files. Supported files: {GameSystem.Files}.", _retro.Shared.Joined ? ["Choose folder"] : ["Choose folder", "Connect to a server"]);
            else Say(lib.Problem is null ? "No games found" : "Couldn't open the folder", lib.Problem ?? $"No supported games were found in {_retro.Settings.Folder} or its subfolders. Supported files: {GameSystem.Files}.", "Change folder", "Refresh");
            return;
        }
        _message.Child = null;
        _messageChips = null;
        (_hero.Visibility, _view.Visibility) = (Visibility.Visible, Visibility.Visible);
        var was = Current ?? games.FirstOrDefault(g => g.Id == _from);
        _from = null;
        var heading = _line < _all.Count ? Section(_line) : null;

        GameRecord? Of(Game g) => theirs ? null : _retro.Settings.Games.GetValueOrDefault(g.Id);
        var lines = Lines(_retro, games, of, _several, ActualWidth > 0 ? ActualWidth : _retro.Wide).Select(l => new Line(l.Heading, l.Games)).ToList();
        // Mostly nothing has changed, and then everything stays as it is.
        var filled = $"{ActualWidth}x{ActualHeight} {_retro.Settings.Covers} {theirs} " + string.Join('|', lines.Select(l => $"{l.Heading}:{string.Join(',', l.Games.Select(g => g.Id + (Of(g)?.Favourite == true ? "*" : "")))}"));
        if (filled == _filled) return;
        _filled = filled;
        _retro.Boxes.All(games);
        var y = 40.0;
        foreach (var l in lines) { l.Y = y; y += l.High; }
        Empty();
        (_all, _line) = (lines, 0);
        // The same game stays in focus, in the same part of the page when it is still there.
        if (was is not null)
        {
            var at = Enumerable.Range(0, lines.Count).Where(i => lines[i].Games.Any(g => g.Id == was.Id)).ToList();
            if (at.Count > 0)
            {
                _line = at.FirstOrDefault(i => Section(i) == heading, at[0]);
                _all[_line].At = _all[_line].Games.FindIndex(g => g.Id == was.Id);
            }
        }
        Focus(false);
        if (_arrived) return;
        _arrived = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, Prepare);
        // The lines come up one after the other.
        for (var i = 0; i < Math.Min(3, _all.Count); i++)
            if (_all[i].Box is { } box)
            {
                var up = new TranslateTransform();
                box.RenderTransform = up;
                Ui.Move(up, TranslateTransform.YProperty, 0, 620, 80 + i * 90, 130, new QuinticEase { EasingMode = EasingMode.EaseOut });
                Ui.Animate(box, OpacityProperty, 1, 420, 0, 80 + i * 90);
            }
    }

    /// <summary>What stands in which row.</summary>
    internal static List<(string? Heading, List<Game> Games)> Lines(Retro retro, List<Game> games, GameSystem? of, bool several, double wide)
    {
        var (theirs, records) = (retro.Theirs.Shown, retro.Settings.Games);
        GameRecord? Of(Game g) => theirs ? null : records.GetValueOrDefault(g.Id);
        var columns = Math.Max(2, (int)((wide - 2 * Edge + Gap) / (CardW + Gap)));
        var lines = new List<(string? Heading, List<Game> Games)>();
        void Shelf(string name, IEnumerable<Game> of) { if (of.ToList() is { Count: > 0 } l) lines.Add((name, l)); }
        Shelf("Continue", games.Where(g => Of(g)?.Played is not null).OrderByDescending(g => Of(g)!.Played).Take(20));
        Shelf("Favourites", games.Where(g => Of(g)?.Favourite == true));
        if (several && of is null)
            foreach (var s in GameSystem.All) Shelf(s.Name, games.Where(g => g.Console == s).OrderByDescending(g => g.Fact?.Text is not null).ThenByDescending(g => g.Fact?.Box is not null).Take(40));
        else if (games.Count > columns * 2)
        {
            Shelf("Multiplayer (3+ players)", games.Where(g => g.Players > 2));
            foreach (var genre in games.Where(g => g.Fact?.Genre is not null).GroupBy(g => g.Fact!.Genre!).Where(g => g.Count() >= 4).OrderByDescending(g => g.Count()).Take(8)) Shelf(genre.Key, genre);
        }
        for (var i = 0; i < games.Count; i += columns) lines.Add((i == 0 ? $"All {(of is null ? "" : of.Name + " ")}games, {games.Count} total" : null, games.GetRange(i, Math.Min(columns, games.Count - i))));
        return lines;
    }

    private string? Section(int line) { while (line > 0 && _all[line].Heading is null) line--; return _all[line].Heading?.Split(',')[0]; }

    private void Say(string title, string? detail, params string[] actions)
    {
        var chips = new ChipRow { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 34, 0, 0), Active = !_onChips };
        foreach (var a in actions) chips.Add(a, () => { if (a == "Connect to a server") _retro.Host.ShowSettings("Server"); else if (a == "Refresh") _ = _retro.Library.Look(_retro.Settings.Folder); else _retro.Host.Open(new FolderScreen(_retro)); });
        chips.Clicked += () => ToChips(false);
        var icon = MenuIcons.Draw(MenuIcons.Pad, 150, Ui.PanelHigh, 1.1);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var t = Ui.Label(title, 42, bold: true).Margin(0, 22, 0, 0);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        var all = Ui.Stack(icon, t);
        if (detail is not null)
        {
            var d = Ui.Label(detail, 24, Ui.Dim, maxWidth: 940).Margin(0, 14, 0, 0);
            (d.HorizontalAlignment, d.TextAlignment) = (HorizontalAlignment.Center, TextAlignment.Center);
            all.Children.Add(d);
        }
        all.Children.Add(chips);
        _message.Child = all;
        _messageChips = actions.Length > 0 ? chips : null;
    }

    private Game? Current => _line < _all.Count && _all[_line] is { } l && l.At < l.Games.Count ? l.Games[l.At] : null;

    // ---- Moving ----

    public override bool OnNav(Nav key)
    {
        if (_follows) { _follows = false; Fill(); }
        if (_onChips)
        {
            if (_chips.OnNav(key)) return true;
            if (key == Nav.Down) { ToChips(false); return true; }
            return key is Nav.Up or Nav.Left or Nav.Right;
        }
        if (_all.Count == 0)
        {
            if (_messageChips?.OnNav(key) == true) return true;
            if (key == Nav.Up) { ToChips(true); return true; }
            return key is Nav.Down or Nav.Left or Nav.Right;
        }
        var l = _all[_line];
        switch (key)
        {
            case Nav.Left when l.At > 0: l.At--; break;
            case Nav.Right when l.At < l.Games.Count - 1: l.At++; break;
            case Nav.Up when _line == 0: ToChips(true); return true;
            case Nav.Up: Go(_line - 1); break;
            case Nav.Down when _line < _all.Count - 1: Go(_line + 1); break;
            case Nav.PageDown or Nav.PageUp: Leap(key == Nav.PageDown ? 1 : -1); break;
            case Nav.Select: Open(); return true;
            case Nav.Menu when Current is { } g: _retro.Host.ShowMenu(() => GameMenu.For(_retro, g, () => Fill(), swap: _around.ThemeItem), g.Title, CardOf(g)); return true;
            case Nav.PlayPause when Current is { } g && VibeCast.Retro.Room.Kit.All.ContainsKey(g.Console.Id): _retro.Host.Open(new BoxScreen(_retro, g, Wish.Box)); return true;
            case Nav.PlayPause or Nav.Play when Current is { Theirs: true } g: _retro.Theirs.Suggest(g); return true;
            case Nav.PlayPause or Nav.Play when Current is { } g:
                void Play() => _retro.Host.Open(new PlayScreen(_retro, g, "auto"));
                if (!_retro.Theirs.Offer(g, Play, CardOf(g))) Play();
                return true;
            case Nav.Left or Nav.Right or Nav.Down: return true;
            default: return false;
        }
        Sounds.Play(Cue.Move);
        Focus(true);
        return true;
    }

    /// <summary>To another line, to the box that is nearest to the one in focus.</summary>
    private void Go(int line)
    {
        var x = _all[_line].At * (CardW + Gap) - _all[_line].Scrolled;
        var next = _all[_line = line];
        next.At = Math.Clamp((int)Math.Round((x + next.Scrolled) / (CardW + Gap)), 0, next.Games.Count - 1);
    }

    /// <summary>To the next part of the page, and among all games to the next letter.</summary>
    private void Leap(int way)
    {
        var first = _all.FindIndex(l => l.Heading?.EndsWith(" total") == true);
        if (_line < first || (way < 0 && _line == first && _all[_line].At == 0)) { Go(Math.Clamp(_line + way, 0, _all.Count - 1)); return; }
        var games = _games;
        if (Current is not { } now) return;
        var at = games.FindIndex(g => g.Id == now.Id);
        var letter = games[at].Letter;
        if (way > 0) { while (at < games.Count - 1 && games[at].Letter == letter) at++; }
        else
        {
            if (at > 0 && games[at - 1].Letter != letter) letter = games[--at].Letter;
            while (at > 0 && games[at - 1].Letter == letter) at--;
        }
        ToGame(at);
    }

    private void ToGame(int at)
    {
        var first = _all.FindIndex(l => l.Heading?.EndsWith(" total") == true);
        var columns = _all[first].Games.Count;
        (_line, _all[Math.Min(_all.Count - 1, first + at / columns)].At) = (Math.Min(_all.Count - 1, first + at / columns), at % columns);
    }

    /// <summary>This page follows the host of the party, so it shows every console.</summary>
    private bool _follows;

    /// <summary>Goes to a game as a press would. False when it isn't in the list.</summary>
    public bool Follow(string id)
    {
        if (_retro.Games.All(g => g.Id != id)) return false;
        if (!_follows) { _follows = true; Fill(); }
        ToChips(false);
        if (Current?.Id == id) return true;
        var at = _games.FindIndex(g => g.Id == id);
        if (at < 0 || _all.Count == 0) return false;
        // In the row where the last one was if it is there too, so that the page moves as little as it does for the host.
        if (_all[_line].Games.FindIndex(g => g.Id == id) is >= 0 and var beside) _all[_line].At = beside;
        else ToGame(at);
        Focus(true);
        return true;
    }

    /// <summary>Tells those who follow along what is in focus.</summary>
    private void Tells(Game? g) => _retro.Host.Server.Browses(g is null ? null : new("retro") { Place = g.Console.Id, Item = g.Id, Title = g.Title, Detail = g.Console.Name, Picture = Art.Boxes(g).Find(a => a.StartsWith("https://", StringComparison.Ordinal)) });

    private void ToLetter(char letter)
    {
        var at = _games.FindIndex(g => g.Letter == letter);
        if (at < 0) return;
        ToChips(false);
        ToGame(at);
        Focus(true);
    }

    public override void OnLetter(char c) => ToLetter(char.ToUpperInvariant(c));

    private void Letters() => _retro.Host.ShowMenu(() => _games.GroupBy(g => g.Letter).Select(l => new MenuItem(l.Key.ToString(), () => ToLetter(l.Key), Current: Current?.Letter == l.Key) { Value = () => l.Count().ToString() }), "Jump to letter");

    private void Consoles() => _retro.Host.ShowMenu(() =>
    {
        var games = _retro.Games;
        void Turn(string? to) { _retro.Settings.Shown = to; _retro.Settings.Save(); Fill(); ToChips(false); }
        return GameSystem.All.Select(s => (System: s, Count: games.Count(g => g.Console == s))).Where(s => s.Count > 0)
            .Select(s => new MenuItem(s.System.Name, () => Turn(s.System.Id), Current: _several && _retro.Settings.Shown == s.System.Id) { Icon = MenuIcons.Pad, Value = () => s.Count.ToString() })
            .Prepend(new("All consoles", () => Turn(null), Current: !_several || _retro.Settings.Shown is null) { Icon = MenuIcons.Rows, Value = () => games.Count.ToString() }).Concat(_retro.Theirs.Turn is { } turn ? [turn] : []);
    }, "Console");

    private void ToChips(bool on)
    {
        if (_onChips == on) return;
        _onChips = on;
        _chips.Active = on;
        if (_messageChips is not null) _messageChips.Active = !on;
        Focus(true);
    }

    private void Open()
    {
        if (Current is not { } g) return;
        _retro.Host.Open(new GameScreen(_retro, g));
    }

    internal static MenuCard CardOf(Retro retro, Game g) => new(g.Title, string.Join(" · ", new[] { g.Fact?.Year?.ToString(), Pieces.PlayersText(g) }.Where(s => !string.IsNullOrEmpty(s))), retro.Art.Cover(g, 300));
    private MenuCard CardOf(Game g) => CardOf(_retro, g);

    // ---- Showing ----

    private double Room => (ActualHeight > 0 ? ActualHeight : _retro.High) - Top + 40;
    private double Across => (ActualWidth > 0 ? ActualWidth : _retro.Wide) - 2 * Edge;

    /// <summary>Goes to the game in focus: at once, or in the next frames.</summary>
    private void Focus(bool moving)
    {
        if (_all.Count == 0) return;
        var line = _all[_line];
        var room = Room;
        // The line in focus is the first one in view, unless the end of the page comes before that.
        var last = _all[^1].Y + _all[^1].High + 30;
        _down.To = Math.Clamp(line.Y - 40, 0, Math.Max(0, last - room));
        Place(line);
        if (!moving) { _down.Jump(_down.To); line.Slide.Jump(line.Scrolled); }
        // A long way is not travelled: only its end is seen.
        else if (Math.Abs(_down.To - _down.Now) is var far && far > room * 3) _down.From(_down.To - Math.Sign(_down.To - _down.Now) * room * 1.5);
        Show();
        var card = _onChips ? null : line.Cards.GetValueOrDefault(line.At);
        if (card != _lit) { _lit?.Lit(false, moving); card?.Lit(true, moving); _lit = card; }
        Ahead();
        if (moving) Move();
        if (Current is { } g && g != _shown) _ = Tell(g, moving);
    }

    /// <summary>Moves a line so far that its box in focus is in view, with the next one beside it.</summary>
    private void Place(Line l)
    {
        var (x, wide) = (l.At * (CardW + Gap), Across);
        var full = l.Games.Count * (CardW + Gap) - Gap;
        l.Scrolled = Math.Clamp(l.Scrolled, x - Math.Max(0, wide - CardW - (CardW + Gap)), Math.Max(0, x - (l.At > 0 ? CardW + Gap : 0)));
        l.Scrolled = l.Slide.To = Math.Clamp(l.Scrolled, 0, Math.Max(0, full - wide));
        if (l.Placed) return;
        l.Placed = true;
        l.Slide.Jump(l.Scrolled);
    }

    private void Move()
    {
        if (_moves || !IsVisible) return;
        _moves = true;
        _drawn = default;
        CompositionTarget.Rendering += Frame;
    }

    /// <summary>Stands still at the end of the way.</summary>
    private void Rest()
    {
        if (_moves) CompositionTarget.Rendering -= Frame;
        _moves = false;
        _down.Jump(_down.To);
        foreach (var l in _all) l.Slide.Jump(l.Slide.To);
    }

    private void Frame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _drawn) return; // Asked twice for the same picture.
        var passed = _drawn == default ? 1 / 120.0 : Math.Min((now - _drawn).TotalSeconds, 0.05);
        _drawn = now;
        _down.Step(passed);
        var rests = _down.Rests;
        foreach (var l in _all) if (!l.Slide.Rests) { l.Slide.Step(passed); rests &= l.Slide.Rests; }
        Show();
        if (rests) Rest();
    }

    /// <summary>Puts everything where it is now. Lines and boxes that come near are made, and those that left are used again.</summary>
    private void Show()
    {
        _scroll.Y = -_down.Now;
        var (top, low, wide) = (_down.Now - LineH, _down.Now + Room + LineH, Across);
        for (var i = 0; i < _all.Count; i++)
        {
            var l = _all[i];
            if (l.Y + l.High <= top || l.Y >= low) { if (l.Box is not null) PutAway(l); continue; }
            if (l.Box is null)
            {
                Place(l);
                l.Box = new Canvas();
                Canvas.SetTop(l.Box, l.Y);
                if (l.Heading is not null)
                {
                    var h = Pieces.OneLine(l.Heading, 25, bold: true);
                    Canvas.SetLeft(h, Edge);
                    l.Box.Children.Add(h);
                }
                l.Strip = new Canvas { RenderTransform = l.Move };
                Canvas.SetTop(l.Strip, l.Heading is null ? 0 : HeadH);
                l.Box.Children.Add(l.Strip);
                _lines.Children.Add(l.Box);
            }
            l.Move.X = Edge - l.Slide.Now;
            var left = Math.Clamp((l.Y + l.High - _down.Now - 40) / (LineH * 0.7), 0, 1); // How much of it is still in view.
            if (_arrived && l.Box.Opacity != left) l.Box.Opacity = left;
            var (from, to) = (Math.Max(0, (int)((l.Slide.Now - Edge) / (CardW + Gap)) - 1), Math.Min(l.Games.Count - 1, (int)((l.Slide.Now + wide + Edge) / (CardW + Gap)) + 1));
            if (l.Cards.Count > to - from + 1 || l.Cards.Count > 0 && (!l.Cards.ContainsKey(from) || !l.Cards.ContainsKey(to)))
                foreach (var gone in l.Cards.Keys.Where(k => k < from || k > to).ToList()) PutAway(l, gone);
            for (var c = from; c <= to; c++)
            {
                if (l.Cards.ContainsKey(c)) continue;
                if (!_spare.TryPop(out var card)) card = Fresh();
                var g = l.Games[c];
                card.Show(g, _retro.Boxes.Get(g), !g.Theirs && _retro.Settings.Games.GetValueOrDefault(g.Id)?.Favourite == true);
                (card.Line, card.Index) = (l, c);
                Canvas.SetLeft(card, c * (CardW + Gap));
                l.Cards[c] = card;
                if (!_cards.TryGetValue(g.Id, out var same)) _cards[g.Id] = same = [];
                same.Add(card);
                l.Strip!.Children.Add(card);
                if (i == _line && c == l.At && !_onChips && _lit is null) { card.Lit(true, false); _lit = card; }
            }
        }
    }

    private Card Fresh()
    {
        var card = new Card(CardW, CardH);
        card.MouseLeftButtonUp += (s, e) => { e.Handled = true; Click((Card)s); };
        return card;
    }

    /// <summary>Makes some cards while nothing else happens, for the first time somebody runs down the list.</summary>
    private void Prepare()
    {
        if (_spare.Count >= 30 || !IsLoaded) return;
        _spare.Push(Fresh());
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, Prepare);
    }

    private void PutAway(Line l, int index)
    {
        if (!l.Cards.Remove(index, out var card)) return;
        l.Strip!.Children.Remove(card);
        if (_cards.TryGetValue(card.Game!.Id, out var same)) { same.Remove(card); if (same.Count == 0) _cards.Remove(card.Game.Id); }
        card.Lit(false, false);
        if (card == _lit) _lit = null;
        if (_spare.Count < 60) _spare.Push(card);
    }

    private void PutAway(Line l)
    {
        foreach (var c in l.Cards.Keys.ToList()) PutAway(l, c);
        _lines.Children.Remove(l.Box);
        (l.Box, l.Strip) = (null, null);
    }

    private void Empty() { foreach (var l in _all) if (l.Box is not null) PutAway(l); }

    private void Click(Card card)
    {
        var (line, was) = (_all.IndexOf(card.Line!), (_line, _onChips));
        if (line < 0) return;
        var there = was == (line, false) && card.Line!.At == card.Index;
        ToChips(false);
        (_line, card.Line!.At) = (line, card.Index);
        if (there) { Sounds.Play(Cue.Select); Open(); }
        else Focus(true);
    }

    // ---- Boxes ----

    /// <summary>Asks for the boxes in view and for those far around them, the nearest first, so that they are there before anybody gets to them.</summary>
    private void Ahead()
    {
        var near = new List<Game>();
        var seen = new HashSet<string>();
        var (columns, focus) = ((int)(Across / (CardW + Gap)) + 2, _all[_line]);
        void Take(Line l, int from, int to) { for (var c = Math.Max(0, from); c < Math.Min(l.Games.Count, to); c++) if (seen.Add(l.Games[c].Id)) near.Add(l.Games[c]); }
        Take(focus, focus.At - columns, focus.At + columns * 2);
        var lines = (int)(Room / LineH) + 14;
        for (var d = 1; d <= lines; d++)
            foreach (var i in new[] { _line + d, _line - d })
                if (i >= 0 && i < _all.Count)
                {
                    var at = (int)(_all[i].Scrolled / (CardW + Gap));
                    Take(_all[i], at - 1, at + columns);
                }
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _retro.Boxes.Want(near, (int)Math.Ceiling(CardW * _retro.Host.UiScale * dpi));
    }

    private void OnBox(Game g, BitmapSource picture) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => { if (_cards.TryGetValue(g.Id, out var cards)) foreach (var c in cards) c.Take(picture); });

    /// <summary>Tells about the game above the boxes. While somebody runs through them, nothing here changes.</summary>
    private async Task Tell(Game g, bool moving)
    {
        _shown = g;
        _retro.At = g.Id;
        Tells(g);
        var turn = ++_turn;
        var quick = moving && Environment.TickCount64 - _pressed < 170;
        _pressed = Environment.TickCount64;
        if (quick)
        {
            // Somebody runs through the list. The words wait until they stop.
            foreach (var old in _hero.Children.OfType<Grid>()) if (old.Tag is null) { old.Tag = this; Ui.Animate(old, OpacityProperty, 0.25, 160); }
            await Task.Delay(150);
            if (turn != _turn) return;
        }
        var wide = Across;
        var words = new StackPanel { MaxWidth = Math.Min(1060, wide - 540), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var title = Ui.Label(g.Title, g.Title.Length > 42 ? 42 : 54, bold: true);
        title.MaxHeight = 132;
        words.Children.Add(title);
        words.Children.Add(Pieces.FactsOf(g, _several).Margin(0, 14, 0, 6));
        var about = Ui.Label(g.About.Text, 23, Pieces.Solid(Color.FromRgb(0xD2, 0xD6, 0xDD)));
        (about.LineHeight, about.MaxHeight) = (33, 33 * 5);
        words.Children.Add(about);
        var side = new Grid { Width = 480, Height = 360, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        foreach (var old in _hero.Children.OfType<Grid>().ToList()) { Ui.Animate(old, OpacityProperty, 0, 160); _ = Later(180, () => _hero.Children.Remove(old)); }
        var page = new Grid { Children = { words, side } };
        _hero.Children.Add(page);
        if (moving)
        {
            var slide = new TranslateTransform();
            words.RenderTransform = slide;
            Ui.Animate(slide, TranslateTransform.XProperty, 0, 420, 34);
            Ui.Animate(page, OpacityProperty, 1, 260, 0);
        }
        if (moving) await Task.Delay(220);
        if (turn != _turn) return;
        var scene = _retro.Art.Scene(g);
        _back.Show(Colours(g, scene));
        var pictures = new List<BitmapSource>();
        foreach (var p in new[] { await scene, await _retro.Art.Opening(g) }) if (p is not null) pictures.Add(p);
        if (turn != _turn || pictures.Count == 0) return;
        // Its two pictures take turns, for as long as the game stays in focus.
        Border? shows = null;
        for (var i = 0; turn == _turn; i = (i + 1) % pictures.Count)
        {
            if (IsVisible || shows is null)
            {
                var next = Frame(pictures[i], 480, 360);
                side.Children.Add(next);
                Ui.Animate(next, OpacityProperty, 1, 600, 0);
                if (shows is { } before) _ = Later(650, () => side.Children.Remove(before));
                shows = next;
            }
            if (pictures.Count < 2) return;
            await Task.Delay(5200);
        }
    }

    private async Task<BitmapSource?> Colours(Game g, Task<BitmapSource?> scene) => await scene ?? await _retro.Art.Cover(g, 400);

    /// <summary>A picture of a game in the shape of a television, with round corners.</summary>
    internal static Border Frame(BitmapSource picture, double width, double height)
    {
        var brush = new ImageBrush(picture) { Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.Linear);
        return new Border { Width = width, Height = height, CornerRadius = new CornerRadius(18), Background = brush, BorderBrush = Pieces.Solid(Colors.White, 0.16), BorderThickness = new Thickness(1.5) };
    }

    private static async Task Later(int ms, Action act) { await Task.Delay(ms); act(); }

    /// <summary>One box. In focus it comes forward and shines. Shows one game after the other, for making a new one takes longer.</summary>
    private sealed class Card : Grid
    {
        private readonly ScaleTransform _size = new(1, 1);
        private readonly Border _box, _ring, _star;
        private readonly TextBlock _name, _title;
        private readonly FrameworkElement _pad;
        private bool _lit;

        public Game? Game { get; private set; }
        public Line? Line;
        public int Index;

        public Card(double width, double height)
        {
            (Width, Height, Cursor) = (width, height + 40, Cursors.Hand);
            _title = Ui.Label("", height * 0.12, bold: true);
            (_title.Margin, _title.VerticalAlignment, _title.MaxHeight) = (new Thickness(height * 0.09), VerticalAlignment.Top, height * 0.66);
            _pad = MenuIcons.Draw(MenuIcons.Pad, height * 0.42, Pieces.Solid(Colors.White, 0.14), 1.2);
            (_pad.HorizontalAlignment, _pad.VerticalAlignment, _pad.Margin) = (HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0, 0, height * 0.08, height * 0.04));
            _box = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(14), VerticalAlignment = VerticalAlignment.Top };
            _ring = new Border { Width = width + 12, Height = height + 12, Margin = new Thickness(-6), CornerRadius = new CornerRadius(19), BorderThickness = new Thickness(4), BorderBrush = Ui.Accent, Visibility = Visibility.Hidden, VerticalAlignment = VerticalAlignment.Top };
            _name = Pieces.OneLine("", 18, Ui.Dim);
            (_name.VerticalAlignment, _name.HorizontalAlignment, _name.Margin) = (VerticalAlignment.Bottom, HorizontalAlignment.Left, new Thickness(2, 0, 2, 4));
            _star = new Border
            {
                Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = Ui.Glass, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 10, 0),
                Child = new System.Windows.Shapes.Path { Data = Geometry.Parse(GameMenu.Star), Fill = Ui.Accent, Stretch = Stretch.Uniform, Margin = new Thickness(8) },
            };
            Children.Add(new Grid { Width = width, Height = height, VerticalAlignment = VerticalAlignment.Top, RenderTransform = _size, RenderTransformOrigin = new Point(0.5, 0.5), Children = { _box, _title, _pad, _ring, _star } });
            Children.Add(_name);
        }

        public void Show(Game g, BitmapSource? picture, bool favourite)
        {
            Game = g;
            _name.Text = g.Title;
            _star.Visibility = favourite ? Visibility.Visible : Visibility.Collapsed;
            if (picture is not null) { Fill(picture); return; }
            _title.Text = g.Title;
            (_title.Visibility, _pad.Visibility) = (Visibility.Visible, Visibility.Visible);
            _box.Background = Pieces.PlainColours(g);
        }

        /// <summary>Its picture came after it was shown.</summary>
        public void Take(BitmapSource picture)
        {
            if (_title.Visibility != Visibility.Visible) return;
            Fill(picture);
            Ui.Animate(_box, OpacityProperty, 1, 200, 0.4);
        }

        private void Fill(BitmapSource picture)
        {
            (_title.Visibility, _pad.Visibility) = (Visibility.Collapsed, Visibility.Collapsed);
            // It has the size of the card already.
            var b = new ImageBrush(picture) { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.Linear);
            b.Freeze();
            _box.Background = b;
        }

        public void Lit(bool on, bool moving)
        {
            if (on == _lit) return;
            _lit = on;
            Panel.SetZIndex(this, on ? 1 : 0);
            _name.Foreground = on ? Ui.Text : Ui.Dim;
            _ring.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                if (moving) Ui.Move(_size, p, on ? 1.07 : 1, 240, ease: on ? Forward : null);
                else { _size.BeginAnimation(p, null); _size.SetValue(p, on ? 1.07 : 1.0); }
        }
        private static readonly IEasingFunction Forward = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut };
    }
}
