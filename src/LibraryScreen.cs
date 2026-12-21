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
/// a thousand games move as lightly as ten.
/// </summary>
internal sealed class LibraryScreen : Screen
{
    private const double Edge = 90, CardW = 292, CardH = 206, Gap = 26, LineH = CardH + 62, HeadH = 52, Top = 548;

    private sealed class Line(string? heading, List<Game> games)
    {
        public string? Heading => heading;
        public List<Game> Games => games;
        public double Y;
        public double High => LineH + (heading is null ? 0 : HeadH);
        public int At;
        public double Scrolled;
        public Canvas? Box;
        public readonly TranslateTransform Move = new();
        public readonly Dictionary<int, Card> Cards = [];
    }

    private readonly Retro _retro;
    private readonly Backdrop _back = new();
    private readonly Grid _content = new(), _hero = new() { Margin = new Thickness(Edge, 118, Edge, 0), VerticalAlignment = VerticalAlignment.Top, Height = 400 };
    private readonly Canvas _view = new() { ClipToBounds = true, Margin = new Thickness(0, Top - 40, 0, 0) }, _lines = new();
    private readonly TranslateTransform _scroll = new();
    private readonly ChipRow _chips = new() { Margin = new Thickness(40, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _pads = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _message = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    private ChipRow? _messageChips;
    private Chip? _padChip;
    private List<Line> _all = [];
    private int _line, _turn;
    private bool _onChips, _arrived;
    private double _scrolled;
    private Game? _shown;

    public LibraryScreen(Retro retro)
    {
        _retro = retro;
        Background = Ui.Background;
        Children.Add(_back);
        var name = Ui.Label("Retro games", 34, bold: true);
        name.VerticalAlignment = VerticalAlignment.Center;
        _chips.Add("Go to a letter", Letters, 21);
        _padChip = _chips.Add("Controllers", () => _retro.Host.Open(new PadsScreen(_retro)), 21);
        _chips.Add("Settings", () => _retro.Host.ShowSettings(_retro.Host.Manifest.Name), 21);
        var left = new StackPanel { Orientation = Orientation.Horizontal, Children = { name, _chips } };
        _content.Children.Add(new Grid { Height = 60, Margin = new Thickness(Edge, 38, Edge, 0), VerticalAlignment = VerticalAlignment.Top, Children = { left, _pads } });
        _content.Children.Add(_hero);
        _lines.RenderTransform = _scroll;
        _view.Children.Add(_lines);
        // Lines that leave at the top fade away under the words, instead of being cut.
        _view.OpacityMask = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new(0, 20), EndPoint = new(0, 40), GradientStops = { new(Color.FromArgb(0, 0, 0, 0), 0), new(Colors.Black, 1) } };
        _content.Children.Add(_view);
        _content.Children.Add(_message);
        Children.Add(_content);
        _chips.Clicked += () => ToChips(true);
        SizeChanged += (_, e) => { if (e.WidthChanged) Fill(); };
        MouseWheel += (_, e) => OnNav(e.Delta > 0 ? Nav.Up : Nav.Down);
        _retro.Library.Changed += OnLibrary;
        _retro.Pads.Changed += ShowPads;
        ShowPads();
        if (!_retro.Library.Looked) _ = _retro.Library.Look(_retro.Settings.Folder);
        else Fill();
    }

    public override void Close()
    {
        _retro.Library.Changed -= OnLibrary;
        _retro.Pads.Changed -= ShowPads;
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
        var games = lib.Games;
        if (games.Count == 0)
        {
            (_hero.Visibility, _view.Visibility) = (Visibility.Hidden, Visibility.Hidden);
            _shown = null;
            _back.Show(Task.FromResult<BitmapSource?>(null));
            _all = [];
            if (lib.Looking || !lib.Looked) Say("Looking for games…", null);
            else if (_retro.Settings.Folder is null) Say("Where are your games?", "Choose the folder with your Super Nintendo games. Files that end in .sfc or .smc are found, also in folders inside it and in .zip files.", "Choose the folder");
            else Say(lib.Problem is null ? "No games in this folder" : "The folder can't be opened", lib.Problem ?? $"There is no Super Nintendo game in {_retro.Settings.Folder}, nor in the folders inside it.", "Choose another folder", "Look again");
            return;
        }
        _message.Child = null;
        _messageChips = null;
        (_hero.Visibility, _view.Visibility) = (Visibility.Visible, Visibility.Visible);
        var was = Current;
        var heading = _line < _all.Count ? Section(_line) : null;

        var wide = ActualWidth > 0 ? ActualWidth : _retro.Wide;
        var columns = Math.Max(2, (int)((wide - 2 * Edge + Gap) / (CardW + Gap)));
        var records = _retro.Settings.Games;
        GameRecord? Of(Game g) => records.GetValueOrDefault(g.Id);
        var lines = new List<Line>();
        void Shelf(string name, IEnumerable<Game> of) { if (of.ToList() is { Count: > 0 } l) lines.Add(new(name, l)); }
        Shelf("Carry on", games.Where(g => Of(g)?.Played is not null).OrderByDescending(g => Of(g)!.Played).Take(20));
        Shelf("Favourites", games.Where(g => Of(g)?.Favourite == true));
        if (games.Count > columns * 2)
        {
            Shelf("For three or more", games.Where(g => g.Players > 2));
            foreach (var genre in games.Where(g => g.Fact?.Genre is not null).GroupBy(g => g.Fact!.Genre!).Where(g => g.Count() >= 4).OrderByDescending(g => g.Count()).Take(8)) Shelf(genre.Key, genre);
        }
        for (var i = 0; i < games.Count; i += columns) lines.Add(new(i == 0 ? $"All games, {games.Count} in all" : null, games.GetRange(i, Math.Min(columns, games.Count - i))));
        var y = 40.0;
        foreach (var l in lines) { l.Y = y; y += l.High; }
        _lines.Children.Clear();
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

    private string? Section(int line) { while (line > 0 && _all[line].Heading is null) line--; return _all[line].Heading?.Split(',')[0]; }

    private void Say(string title, string? detail, params string[] actions)
    {
        var chips = new ChipRow { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 34, 0, 0), Active = !_onChips };
        foreach (var a in actions) chips.Add(a, () => { if (a == "Look again") _ = _retro.Library.Look(_retro.Settings.Folder); else _retro.Host.Open(new FolderScreen(_retro)); });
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
            case Nav.Menu when Current is { } g: _retro.Host.ShowMenu(() => GameMenu.For(_retro, g, () => Fill()), g.Title, CardOf(g)); return true;
            case Nav.PlayPause or Nav.Play when Current is { } g: _retro.Host.Open(new PlayScreen(_retro, g, "auto")); return true;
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
        var first = _all.FindIndex(l => l.Heading?.StartsWith("All games") == true);
        if (_line < first || (way < 0 && _line == first && _all[_line].At == 0)) { Go(Math.Clamp(_line + way, 0, _all.Count - 1)); return; }
        var games = _retro.Library.Games;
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
        var first = _all.FindIndex(l => l.Heading?.StartsWith("All games") == true);
        var columns = _all[first].Games.Count;
        (_line, _all[Math.Min(_all.Count - 1, first + at / columns)].At) = (Math.Min(_all.Count - 1, first + at / columns), at % columns);
    }

    private void ToLetter(char letter)
    {
        var at = _retro.Library.Games.FindIndex(g => g.Letter == letter);
        if (at < 0) return;
        ToChips(false);
        ToGame(at);
        Focus(true);
    }

    public override void OnLetter(char c) => ToLetter(char.ToUpperInvariant(c));

    private void Letters() => _retro.Host.ShowMenu(() => _retro.Library.Games.GroupBy(g => g.Letter).Select(l => new MenuItem(l.Key.ToString(), () => ToLetter(l.Key), Current: Current?.Letter == l.Key) { Value = () => l.Count().ToString() }), "Go to a letter");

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

    private void Focus(bool moving)
    {
        if (_all.Count == 0) return;
        var line = _all[_line];
        var room = (ActualHeight > 0 ? ActualHeight : _retro.High) - Top + 40;
        // The line in focus is the first one in view, unless the end of the page comes before that.
        var last = _all[^1].Y + _all[^1].High + 30;
        _scrolled = Math.Clamp(line.Y - 40, 0, Math.Max(0, last - room));
        Slide(_scroll, TranslateTransform.YProperty, -_scrolled, moving);

        var wide = (ActualWidth > 0 ? ActualWidth : _retro.Wide) - 2 * Edge;
        for (var i = 0; i < _all.Count; i++)
        {
            var l = _all[i];
            var near = l.Y + l.High > _scrolled - LineH && l.Y < _scrolled + room + LineH;
            if (!near) { if (l.Box is not null) { _lines.Children.Remove(l.Box); l.Box = null; l.Cards.Clear(); } continue; }
            var fresh = l.Box is null;
            if (l.Box is null)
            {
                l.Box = new Canvas();
                SetTop(l.Box, l.Y);
                if (l.Heading is not null)
                {
                    var h = Pieces.OneLine(l.Heading, 25, bold: true);
                    Canvas.SetLeft(h, Edge);
                    l.Box.Children.Add(h);
                }
                var strip = new Canvas { RenderTransform = l.Move };
                Canvas.SetTop(strip, l.Heading is null ? 0 : HeadH);
                l.Box.Children.Add(strip);
                _lines.Children.Add(l.Box);
            }
            var full = l.Games.Count * (CardW + Gap) - Gap;
            var x = l.At * (CardW + Gap);
            if (i == _line || fresh)
            {
                l.Scrolled = Math.Clamp(l.Scrolled, x - Math.Max(0, wide - CardW - (CardW + Gap)), Math.Max(0, x - (l.At > 0 ? CardW + Gap : 0)));
                l.Scrolled = Math.Clamp(l.Scrolled, 0, Math.Max(0, full - wide));
                Slide(l.Move, TranslateTransform.XProperty, Edge - l.Scrolled, moving && !fresh);
            }
            var (from, to) = ((int)((l.Scrolled - Edge) / (CardW + Gap)) - 2, (int)((l.Scrolled + wide + Edge) / (CardW + Gap)) + 2);
            var holder = (Canvas)l.Box.Children[^1];
            foreach (var gone in l.Cards.Keys.Where(k => k < from || k > to).ToList()) { holder.Children.Remove(l.Cards[gone]); l.Cards.Remove(gone); }
            for (var c = Math.Max(0, from); c <= to && c < l.Games.Count; c++)
            {
                if (!l.Cards.TryGetValue(c, out var card))
                {
                    var (lineOf, index) = (i, c);
                    l.Cards[c] = card = new Card(_retro, l.Games[c], CardW, CardH);
                    Canvas.SetLeft(card, c * (CardW + Gap));
                    card.MouseLeftButtonUp += (_, e) =>
                    {
                        e.Handled = true;
                        var was = (_line, _all[_line].At, _onChips);
                        ToChips(false);
                        (_line, l.At) = (lineOf, index);
                        if (was == (_line, l.At, false)) { Sounds.Play(Cue.Select); Open(); }
                        else Focus(true);
                    };
                    holder.Children.Add(card);
                }
                card.Lit(i == _line && c == l.At && !_onChips, moving);
            }
        }
        if (Current is { } g && g != _shown) _ = Tell(g, moving);
    }

    private static void SetTop(UIElement e, double y) => Canvas.SetTop(e, y);

    private static void Slide(TranslateTransform t, DependencyProperty p, double to, bool moving)
    {
        if (moving) Ui.Animate(t, p, to, 340);
        else { t.BeginAnimation(p, null); t.SetValue(p, to); }
    }

    /// <summary>Tells about the game above the boxes. While somebody runs through them, only the words follow at once.</summary>
    private async Task Tell(Game g, bool moving)
    {
        _shown = g;
        var turn = ++_turn;
        var wide = (ActualWidth > 0 ? ActualWidth : _retro.Wide) - 2 * Edge;
        var words = new StackPanel { MaxWidth = Math.Min(1060, wide - 540), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var title = Ui.Label(g.Title, g.Title.Length > 42 ? 42 : 54, bold: true);
        title.MaxHeight = 132;
        words.Children.Add(title);
        words.Children.Add(Pieces.FactsOf(g).Margin(0, 14, 0, 6));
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
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
        return new Border { Width = width, Height = height, CornerRadius = new CornerRadius(18), Background = brush, BorderBrush = Pieces.Solid(Colors.White, 0.16), BorderThickness = new Thickness(1.5) };
    }

    private static async Task Later(int ms, Action act) { await Task.Delay(ms); act(); }

    /// <summary>One box. In focus it comes forward and shines.</summary>
    private sealed class Card : Grid
    {
        private readonly ScaleTransform _size = new(1, 1);
        private readonly Border _ring;
        private readonly TextBlock _name;
        private bool _lit;

        public Card(Retro retro, Game g, double width, double height)
        {
            (Width, Height, Cursor) = (width, height + 40, Cursors.Hand);
            var box = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(14), VerticalAlignment = VerticalAlignment.Top, Background = Fill(Pieces.PlainBox(g, width, height), width, height) };
            _ring = new Border { Width = width + 12, Height = height + 12, Margin = new Thickness(-6), CornerRadius = new CornerRadius(19), BorderThickness = new Thickness(4), BorderBrush = Ui.Accent, Opacity = 0, VerticalAlignment = VerticalAlignment.Top };
            _name = Pieces.OneLine(g.Title, 18, Ui.Dim);
            (_name.VerticalAlignment, _name.HorizontalAlignment, _name.Margin) = (VerticalAlignment.Bottom, HorizontalAlignment.Left, new Thickness(2, 0, 2, 4));
            var front = new Grid { Width = width, Height = height, VerticalAlignment = VerticalAlignment.Top, RenderTransform = _size, RenderTransformOrigin = new Point(0.5, 0.5), Children = { box, _ring } };
            Children.Add(front);
            Children.Add(_name);
            if (retro.Settings.Games.GetValueOrDefault(g.Id)?.Favourite == true)
                front.Children.Add(new Border
                {
                    Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = Ui.Glass, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 10, 0),
                    Child = new System.Windows.Shapes.Path { Data = Geometry.Parse(GameMenu.Star), Fill = Ui.Accent, Stretch = Stretch.Uniform, Margin = new Thickness(8) },
                });
            Load(retro, g, box, width, height);
        }

        private static async void Load(Retro retro, Game g, Border box, double width, double height)
        {
            var picture = await retro.Art.Cover(g, 420);
            if (picture is null) return;
            box.Background = Picture(picture, width, height);
            if (box.IsLoaded) Ui.Animate(box, OpacityProperty, 1, 260, 0.4);
        }

        /// <summary>The box as it is, on its own colours: American ones lie, Japanese and European ones may stand.</summary>
        internal static Brush Picture(BitmapSource picture, double width, double height)
        {
            var drawing = new DrawingGroup();
            using (var d = drawing.Open())
            {
                var shape = picture.Width / picture.Height;
                if (Math.Abs(shape - width / height) > 0.12)
                {
                    d.DrawImage(Art.Mist(picture), new Rect(0, 0, width, height));
                    d.DrawRectangle(Pieces.Solid(Colors.Black, 0.35), null, new Rect(0, 0, width, height));
                    var (w, h) = shape > width / height ? (width, width / shape) : (height * shape, height);
                    d.DrawImage(picture, new Rect((width - w) / 2, (height - h) / 2, w, h));
                }
                else d.DrawImage(picture, new Rect(0, 0, width, height));
            }
            RenderOptions.SetBitmapScalingMode(drawing, BitmapScalingMode.HighQuality);
            var b = new DrawingBrush(drawing) { Stretch = Stretch.Fill };
            b.Freeze();
            return b;
        }

        private static Brush Fill(Grid from, double width, double height)
        {
            from.Measure(new Size(width, height));
            from.Arrange(new Rect(0, 0, width, height));
            return new VisualBrush(from) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, width, height) };
        }

        public void Lit(bool on, bool moving)
        {
            if (on == _lit) return;
            _lit = on;
            Panel.SetZIndex(this, on ? 1 : 0);
            _name.Foreground = on ? Ui.Text : Ui.Dim;
            var ms = moving ? 260 : 1;
            var ease = on ? (IEasingFunction)new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut } : new CubicEase { EasingMode = EasingMode.EaseOut };
            Ui.Move(_size, ScaleTransform.ScaleXProperty, on ? 1.07 : 1, ms, ease: ease);
            Ui.Move(_size, ScaleTransform.ScaleYProperty, on ? 1.07 : 1, ms, ease: ease);
            Ui.Animate(_ring, OpacityProperty, on ? 1 : 0, moving ? 160 : 1);
        }
    }

    internal static Brush BoxBrush(BitmapSource p, double w, double h) => Card.Picture(p, w, h);
}
