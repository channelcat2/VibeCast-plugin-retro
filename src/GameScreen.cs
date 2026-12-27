using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace VibeCast.Retro;

/// <summary>Everything about one game, and the ways into it.</summary>
internal sealed class GameScreen : Screen
{
    private readonly Retro _retro;
    private readonly Game _game;
    private Saves _saves;
    private readonly Backdrop _back = new();
    /// <summary>What each of them is, so that the same one stays in focus when others come or go.</summary>
    private readonly List<string> _names = [];
    private readonly ChipRow _chips = new() { Active = true, Margin = new Thickness(0, 34, 0, 0) };
    private readonly TextBlock _note = Ui.Label("", 21, Ui.Dim);
    private readonly Border _pads = new() { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 26, 0, 0) };
    private readonly Border _box = new() { Width = 620, Height = 450, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(20) };

    public GameScreen(Retro retro, Game game)
    {
        (_retro, _game, _saves) = (retro, game, retro.Saves.Of(game));
        Background = Ui.Background;
        Children.Add(_back);
        var wide = retro.Wide;
        var name = new Border { HorizontalAlignment = HorizontalAlignment.Left, Child = Ui.Label(game.Title, game.Title.Length > 34 ? 50 : 66, bold: true) };
        var about = Ui.Label(game.About.Text, 25, Pieces.Solid(Color.FromRgb(0xD6, 0xDA, 0xE1)));
        about.LineHeight = 37;
        var words = Ui.Stack(name, Pieces.FactsOf(game, true, 21).Margin(0, 20, 0, 14), about);
        if (game.About.Article is { } article) words.Children.Add(Ui.Label($"From the article “{article}” on Wikipedia, CC BY-SA 4.0", 16, Ui.Dim).Margin(0, 10, 0, 0));
        words.Children.Add(_chips);
        words.Children.Add(_note.Margin(0, 26, 0, 0));
        words.Children.Add(_pads);
        words.VerticalAlignment = VerticalAlignment.Center;
        var columns = new Grid { Margin = new Thickness(90, 40, 90, 40), ColumnDefinitions = { new() { Width = new GridLength(Math.Min(700, wide * 0.4)) }, new() } };
        SetColumn(words, 1);
        columns.Children.Add(new Viewbox { Child = _box, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(0, 0, 60, 0) });
        columns.Children.Add(words);
        Children.Add(columns);

        // The box comes in with a small turn, and the words follow line by line.
        var (size, move) = (new ScaleTransform(0.8, 0.8), new TranslateTransform());
        _box.RenderTransform = new TransformGroup { Children = { size, move } };
        _box.RenderTransformOrigin = new Point(0.5, 0.5);
        _box.Background = new VisualBrush(Pieces.PlainBox(game, 620, 450)) { Stretch = Stretch.Fill };
        _box.Effect = new DropShadowEffect { BlurRadius = 50, ShadowDepth = 18, Opacity = 0.55, Direction = 270 };
        var ease = new BackEase { Amplitude = 0.3, EasingMode = EasingMode.EaseOut };
        Ui.Move(size, ScaleTransform.ScaleXProperty, 1, 520, from: 0.72, ease: ease);
        Ui.Move(size, ScaleTransform.ScaleYProperty, 1, 520, from: 0.72, ease: ease);
        Ui.Move(move, TranslateTransform.YProperty, 0, 520, from: 90);
        for (var i = 0; i < words.Children.Count; i++)
        {
            var up = new TranslateTransform();
            words.Children[i].RenderTransform = up;
            Ui.Move(up, TranslateTransform.YProperty, 0, 460, 60 + i * 55, 44);
            Ui.Animate(words.Children[i], OpacityProperty, 1, 360, 0, 60 + i * 55);
        }
        _chips.Clicked += () => _chips.Active = true;
        _retro.Pads.Changed += Paint;
        InHand.While(this, Paint);
        _retro.Shared.Changed += Paint;
        _retro.Saves.Changed += Paint;
        Paint();
        if (!game.Theirs) { _ = _retro.Saves.Sync(_game); _ = _retro.Saves.Shares.Look(_game); }
        Load(name);
    }

    private async void Load(Border name)
    {
        var (scene, cover, logo) = (_retro.Art.Scene(_game), _retro.Art.Cover(_game, 1000), _retro.Art.Logo(_game));
        _back.Show(scene);
        if (await cover is { } c)
        {
            // In its own shape, as large as the place allows.
            var shape = c.Width / c.Height;
            _box.Width = Math.Min(620, 640 * shape);
            _box.Height = _box.Width / shape;
            var b = new ImageBrush(c) { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality);
            _box.Background = b;
        }
        if (await logo is not { } l) return;
        var picture = new Image { Source = l, MaxHeight = 190, MaxWidth = 700, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        // Many logos have black letters, which need light behind them here.
        picture.Effect = new DropShadowEffect { Color = Colors.White, BlurRadius = 26, ShadowDepth = 0, Opacity = 0.75 };
        name.Child = picture;
        Ui.Animate(picture, OpacityProperty, 1, 300, 0);
    }

    public override void OnShown() => Paint();
    public override void Close() { _retro.Pads.Changed -= Paint; _retro.Shared.Changed -= Paint; _retro.Saves.Changed -= Paint; }

    private void Paint()
    {
        var was = _names.ElementAtOrDefault(_chips.Index);
        _saves = _retro.Saves.Of(_game);
        var record = _retro.Settings.Games.GetValueOrDefault(_game.Id);
        _chips.Clear();
        _names.Clear();
        void Chip(string name, string label, Action then) { _names.Add(name); _chips.Add(label, then, 26); }
        void Papers()
        {
            if (Room.Kit.All.ContainsKey(_game.Console.Id)) Chip("box", "Box", () => _retro.Host.Open(new BoxScreen(_retro, _game, Wish.Box)));
            if (Room.Kit.Of(_game) is { } kit) Chip("medium", char.ToUpperInvariant(kit.Medium[0]) + kit.Medium[1..], () => _retro.Host.Open(new BoxScreen(_retro, _game, Wish.Game)));
            if (_retro.Papers.HasManual(_game)) Chip("manual", "Manual", () => _retro.Host.Open(new BoxScreen(_retro, _game, Wish.Manual)));
        }
        if (_game.Theirs)
        {
            Chip("play", "Add to queue", () => _retro.Theirs.Suggest(_game));
            Papers();
            _chips.Focus(0);
            _note.Text = $"{_retro.Theirs.Host} hosts the party and starts games for everyone.";
            _note.LineHeight = 31;
            _pads.Child = Pieces.PadsLine(_retro.Pads, 34);
            return;
        }
        var left = _saves.When("auto");
        var on = left is not null || _saves.Shared;
        if (on) Chip("play", "Continue", () => Play("auto"));
        Chip(on ? "again" : "play", on ? "Start over" : "Play", () => { void Begin() { GameMenu.Anew(_retro, _game); Play(null, true); } if (on || !Offer(Begin)) Begin(); });
        if (GameMenu.HasSaves(_retro, _game)) Chip("load", "Saves", () => _retro.Host.Open(SavesScreen.Before(_retro, _game, Open)));
        Papers();
        if (GameMenu.Whose(_retro, _game, Paint) is { Value: { } whose, Sub: { } choose }) Chip("saves", $"Saves: {whose().ToLowerInvariant()}", () => _retro.Host.ShowMenu(choose, "Saves", LibraryScreen.CardOf(_retro, _game)));
        Chip("filters", "Filters", () => _retro.Host.ShowMenu(() => [GameMenu.Filter(_retro, _game, Paint), GameMenu.Sound(_retro, _game, null)], "Filters", LibraryScreen.CardOf(_retro, _game)));
        var card = _game.Console.Id == Dos.Id && !Myst.Is(_game) ? GameMenu.Card(_retro, _game) : null;
        if (card is { Sub: { } cards }) Chip("card", "Sound card", () => _retro.Host.ShowMenu(cards, "Sound card", LibraryScreen.CardOf(_retro, _game)));
        Chip("settings", "Settings", () => _retro.Host.ShowMenu(() => GameMenu.Settings(_retro, _game, null, card), "Game settings", LibraryScreen.CardOf(_retro, _game)));
        Chip("star", record?.Favourite == true ? "★" : "☆", () => { var r = _retro.Settings.Of(_game); r.Favourite = !r.Favourite; _retro.Settings.Save(); Paint(); });
        if (GameMenu.FromServer(_retro, _game, Paint) is { Icon: MenuIcons.Update } fetch) Chip("fetch", fetch.Label, fetch.Do);
        _chips.Focus(Math.Max(0, was is null ? 0 : _names.IndexOf(was)));
        var said = new List<string>();
        if (_retro.Saves.News(_game) is { } news) said.Add(news);
        if (left is { } then && _retro.Saves.Together(_game) && _saves.By("auto") is { } by) said.Add($"{(by == _retro.Host.Server.Me?.Name ? "You" : by)} last played {Pieces.Ago(then)}.");
        if (_retro.Saves.Shares.Line(_game) is { } line && _retro.Saves.Shares.NameOf(_game, line) is { } called)
            said.Add($"Shared save: “{called}”" + (_retro.Saves.Shares.Known(_game).Find(s => s.Id == line) is { Last: { } play } ? $", last played by {(play.People.FirstOrDefault() == _retro.Host.Server.Me?.Id ? "you" : play.Names.FirstOrDefault() ?? "someone")} {Pieces.Ago(play.When)}" : ""));
        if (record?.Played is { } played) said.Add($"Last played {Pieces.Ago(played.ToLocalTime())}" + (Pieces.Played(record.Seconds) is { Length: > 0 } t ? $", {t} total" : ""));
        said.Add($"Filter: {GameMenu.FilterName(_retro.Filters, GameMenu.FilterOf(_retro, _game), "off")}" + (GameMenu.SoundNow(_retro, _game) is { } sound ? $"  ·  Sound: {sound.Name}" : ""));
        var input = InHand.With == VibeCast.Core.Hand.Remote && PlayScreen.Holds && RemotePointer.Rights(_game, _retro.Settings.Of(_game).Settings); // There Back is a button of the mouse.
        said.Add($"{(input ? "Press Input for the menu" : MenuButton.Say(_retro.Settings.MenuWith, _game.Console, _retro.Pads.Used))} while you play.");
        if (_retro.Shared.Owns(_game)) said.Add(_retro.Shared.Working is { } now ? now + "…" : $"From {_retro.Shared.Title}, " + (_retro.Shared.Here(_game) ? "and on this PC." : $"{SharedScreen.Bytes(_retro.Shared.Size(_game))}. Downloads when you play."));
        _note.Text = string.Join("\n", said);
        _note.LineHeight = 31;
        _pads.Child = Pieces.PadsLine(_retro.Pads, 34);
    }

    private void Play(string? slot) => Play(slot, false);
    /// <param name="sure">Nobody needs to be asked whether it goes into the queue of the party.</param>
    private void Play(string? slot, bool sure)
    {
        if (_game.Theirs) _retro.Theirs.Suggest(_game);
        else if (sure || !Offer(() => Open(slot))) Open(slot);
    }
    private bool Offer(Action play) => _retro.Theirs.Offer(_game, play, LibraryScreen.CardOf(_retro, _game));
    private void Open(string? slot) => _retro.Host.Open(new PlayScreen(_retro, _game, slot));

    public override bool OnNav(Nav key)
    {
        if (_chips.OnNav(key)) return true;
        if (key is Nav.Play or Nav.PlayPause) { Play(_saves.When("auto") is null && !_saves.Shared ? null : "auto"); return true; }
        if (key == Nav.Menu) { _retro.Host.ShowMenu(() => GameMenu.For(_retro, _game, Paint), _game.Title, LibraryScreen.CardOf(_retro, _game)); return true; }
        return key is Nav.Up or Nav.Down or Nav.Left or Nav.Right;
    }
}
