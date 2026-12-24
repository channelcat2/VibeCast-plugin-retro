using System.IO;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>A save to go on with: a shared one with its id, or one's own with null. Without a slot there is only what the game itself has saved.</summary>
internal sealed record SavePick(string? Share, string? Slot);

/// <summary>
/// The saves of a game, one large in the middle and the others beside it. One's own and the shared ones of the server are two parts of the same page.
/// The buttons below are what can be done with the one in the middle. To save the game that runs, the page has only one's own.
/// </summary>
internal sealed class SavesScreen : Screen
{
    private const string Mine = "mine", All = "shared", Fresh = "new", Memory = "memory", Auto = "auto";
    public const string ShareIcon = "M12 15.5V3.5M7.500 8L12 3.500 16.500 8M5 12.500V20.500H19V12.500";
    private const string Pencil = "M4 20L5 15.500 15.500 5 19 8.500 8.500 19ZM13 7.500L16.500 11", Copies = "M8.500 8.500H20.500V20.500H8.500ZM15.500 8.500V3.500H3.500V15.500H8.500";
    private const string Cartridge = "M4 3H20V17H18V21H6V17H4Z M7.5 6.5H16.5V12.5H7.5Z";

    /// <summary>One card. Its picture is another one when Look is.</summary>
    private sealed record Item(string Key, string Icon, string Name, object Look)
    {
        public string? Slot { get; init; }
        public DateTime? When { get; init; }
        public Share? Share { get; init; }
        public bool Empty { get; init; }
    }
    private enum Part { Tabs, Cards, Buttons }

    private readonly Retro _retro;
    private readonly Game _game;
    private readonly Saves _own;
    private readonly Func<string, Task<bool>>? _save;
    private readonly Action? _saved;
    private readonly Action<SavePick>? _load;
    private readonly bool _running;
    private readonly PillRow _tabs = new(62, true), _buttons = new(70);
    private readonly Grid _stage = new() { Height = SaveCard.H + 40, Margin = new Thickness(0, 176, 0, 0), VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _name = Pieces.OneLine("", 44, bold: true, maxWidth: 1300), _more = Pieces.OneLine("", 23, Ui.Dim, maxWidth: 1500), _hint = Ui.Label("", 22, Ui.Dim);
    private readonly StackPanel _who = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Height = 46 };
    private readonly StackPanel _words, _nothing = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly Grid _page = new() { Width = 1920, Height = 1080 };
    private readonly SaveHistory _history;
    private readonly Dictionary<string, SaveCard> _cards = [];
    private readonly Dictionary<string, string> _spots = [];
    /// <summary>What makes room for the history.</summary>
    private readonly Grid _front = new();
    private readonly TranslateTransform _aside = new();
    private readonly Backdrop _back = new();
    private BitmapSource? _behind;
    private int _mine;
    private Grid _layer = new();
    private List<Item> _items = [];
    private string _tab = Mine;
    private string? _said, _mark;
    private bool _bad, _busy, _loading, _looked;
    private int _at;
    private Part _part = Part.Cards;
    private volatile bool _closed;

    /// <summary>To save the game that runs.</summary>
    /// <param name="saved">After it was saved, and that could be read.</param>
    public SavesScreen(Retro retro, Game game, Func<string, Task<bool>> save, Action saved) : this(retro, game, save, saved, null, true) { }

    /// <summary>To go to a save.</summary>
    /// <param name="running">A game runs, and what was done in it since would be lost.</param>
    public SavesScreen(Retro retro, Game game, Action<SavePick> load, bool running = false, bool shared = false) : this(retro, game, null, null, load, running)
    {
        if (shared) To(All, false);
    }

    /// <summary>For a game that doesn't run: it starts with the save that is chosen.</summary>
    public static SavesScreen Before(Retro r, Game g, Action<string?> play, bool shared = false) => new(r, g, p => { r.Saves.Shares.Use(g, p.Share); play(p.Slot); }, false, shared);

    private SavesScreen(Retro retro, Game game, Func<string, Task<bool>>? save, Action? saved, Action<SavePick>? load, bool running)
    {
        (_retro, _game, _own, _save, _saved, _load, _running) = (retro, game, retro.Saves.Own(game), save, saved, load, running);
        Background = Ui.Background;
        _back.Show(_retro.Art.Scene(game));
        Children.Add(_back);

        var title = Pieces.OneLine(_save is null ? game.Title : $"Save  ·  {game.Title}", 25, Ui.Dim, true, 1200);
        (title.HorizontalAlignment, title.VerticalAlignment, title.Margin) = (HorizontalAlignment.Center, VerticalAlignment.Top, new Thickness(0, _save is null ? 34 : 96, 0, 0));
        _tabs.Margin = new Thickness(0, 86, 0, 0);
        _buttons.Margin = new Thickness(16, 884, 0, 0);
        foreach (var t in new[] { _name, _more, _hint }) (t.HorizontalAlignment, t.TextAlignment) = (HorizontalAlignment.Center, TextAlignment.Center);
        _words = Ui.Stack(_name, _who.Margin(0, 8, 0, 4), _more);
        (_words.VerticalAlignment, _words.Margin) = (VerticalAlignment.Top, new Thickness(0, 694, 0, 0));
        (_hint.VerticalAlignment, _hint.Margin) = (VerticalAlignment.Bottom, new Thickness(0, 0, 0, 44));
        _stage.Children.Add(_layer);
        _stage.Children.Add(_nothing);
        foreach (var e in new FrameworkElement[] { _stage, _words, _buttons, _hint }) _front.Children.Add(e);
        _front.RenderTransform = _aside;
        _history = new SaveHistory(this);
        foreach (var c in new UIElement[] { title, _front, _history }) _page.Children.Add(c);
        if (_save is null) _page.Children.Add(_tabs);
        Children.Add(new Viewbox { Child = _page });

        _tabs.Pointed += () => _part = Part.Tabs;
        _buttons.Pointed += () => { if (_busy) return; _part = Part.Buttons; Paint(); };
        MouseWheel += (_, e) => { if (_busy) return; e.Handled = true; if (_history.Shown) _history.Go(e.Delta > 0 ? -1 : 1); else { _part = Part.Cards; Go(e.Delta > 0 ? -1 : 1); } };
        InHand.While(this, () => { if (!_busy) Paint(); });
        _retro.Saves.Changed += OnChanged;
        if (_save is null && _retro.Saves.Shares.Line(_game) is { } line) { _tab = All; _spots[All] = line; }
        Fill();
        Mark();
        Look();
    }

    public override void Close() { _closed = true; _retro.Saves.Changed -= OnChanged; }
    public override void OnShown() { if (_busy) return; Fill(); Look(); }
    private void OnChanged() { if (!_closed && !_busy) Fill(); }

    private async void Look()
    {
        await _retro.Saves.Meet();
        await _retro.Saves.Shares.Look(_game);
        _looked = true;
        if (!_closed && !_busy) Fill();
    }

    private async void Mark()
    {
        var file = Path.Combine(_retro.Host.Folder, Myst.Is(_game) ? Myst.Library : _game.Console.Library);
        try { _mark = await Task.Run(() => Far.Netplay.Mark(file)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        if (!_closed && !_busy) Paint();
    }

    // ---- What there is ----

    private Shares Shared => _retro.Saves.Shares;
    private string? Me => _retro.Host.Server.Me?.Id ?? _retro.Settings.Person; // Also while the server is away.
    private Item? Now => _at < _items.Count ? _items[_at] : null;
    private static string Called(string slot) => slot == Auto ? "Automatic save" : $"Slot {slot}";
    /// <summary>It is the one that the game goes on with.</summary>
    private bool InUse(Item i) => i.Share is { } s && Shared.Line(_game) == s.Id;

    private List<Item> Gather(string tab)
    {
        if (tab == All) return [.. Shared.Known(_game).Select(s => new Item(s.Id, s.Last.State ? MenuIcons.People : Cartridge, s.Name, s.Last.Rev) { Share = s, Slot = s.Last.State ? Auto : null, When = s.Last.When })];
        var all = Enumerable.Range(1, Saves.Slots).Select(n => n.ToString()).Where(s => _own.When(s) is not null);
        if (_save is null && _own.When(Auto) is not null) all = all.Prepend(Auto);
        var mine = all.Select(s => (Slot: s, When: _own.When(s)!.Value)).OrderByDescending(s => s.When)
            .Select(s => new Item(s.Slot, s.Slot == Auto ? MenuIcons.Clock : MenuIcons.Save, Called(s.Slot), (s.Slot, s.When)) { Slot = s.Slot, When = s.When }).ToList();
        if (_save is not null) { if (_own.Free() is { } free) mine.Insert(0, new(Fresh, MenuIcons.Plus, "New save", Fresh) { Slot = free, Empty = true }); return mine; }
        // What the game itself has saved, on its cartridge or a memory card.
        var memory = SaveSync.MemoryOf(_own.Folder);
        if (memory.Count > 0 || SaveSync.Backups(_own).Count > 0) mine.Add(new(Memory, Cartridge, "In-game save", Memory) { When = memory.Count > 0 ? memory.Max(File.GetLastWriteTime) : null, Empty = memory.Count == 0 });
        return mine;
    }

    private void Fill(string? to = null)
    {
        var was = to ?? Now?.Key ?? _spots.GetValueOrDefault(_tab);
        var first = _items.Count == 0;
        _items = Gather(_tab);
        _mine = _tab == Mine ? _items.Count : Gather(Mine).Count;
        // The one after it takes the place of a save that is gone.
        _at = _items.FindIndex(i => i.Key == was) is >= 0 and var at ? at : first ? 0 : Math.Clamp(_at, 0, Math.Max(0, _items.Count - 1));
        foreach (var (key, card) in _cards.Where(c => !_items.Exists(i => i.Key == c.Key)).ToList())
        {
            _cards.Remove(key);
            card.Fall();
            var layer = _layer;
            _ = Later(300, () => layer.Children.Remove(card));
        }
        foreach (var i in _items)
        {
            if (!_cards.TryGetValue(i.Key, out var card))
            {
                var key = i.Key;
                _cards[key] = card = new SaveCard(i.Icon, () => Press(key)) { Margin = new Thickness((1920 - SaveCard.W) / 2, 20, 0, 0) };
                _layer.Children.Add(card);
            }
            var live = i.Share is null ? null : Playing(i.Share);
            card.Mark(live is not null ? $"{live} is playing" : InUse(i) ? "Current" : null, live is not null);
        }
        if (_save is null)
            _tabs.Set([new(Mine, MenuIcons.Person, Counted("My saves", _tab == Mine ? _items.Count : _mine > 0 ? _mine : null), () => Tab(Mine)), new(All, MenuIcons.People, Counted("Shared", Shared.Known(_game).Count), () => Tab(All))], _tab);
        Empty();
        Paint();
        Pictures();
        if (_history.Shown) _history.Fill();

        static string Counted(string name, int? n) => n is > 0 ? $"{name}  {n}" : name;
    }

    private async Task Later(int ms, Action what) { await Task.Delay(ms); if (!_closed) what(); }

    /// <summary>Who else plays it now, as far as they are still there.</summary>
    private string? Playing(Share s) => s.Now.Where(p => p != Me).Select(p => _retro.Host.Server.People.FirstOrDefault(o => o.Id == p && o.Online)?.Name).FirstOrDefault(n => n is not null);

    /// <summary>What is said in the place of the cards, with a way on when there is one.</summary>
    private void Empty()
    {
        _nothing.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_items.Count > 0) return;
        var server = _retro.Host.Server;
        var (icon, title, help) = _tab == Mine ? (MenuIcons.Save, "No saves yet", "Open the menu while you play to save. VibeCast also saves when you leave the game.")
            : server.Id is null ? (MenuIcons.People, "Share saves with others", "Connect to a VibeCast server to share your saves with everyone on it.")
            : Shared.Closed ? (MenuIcons.People, "Members only", "Only members of the VibeCast server can use shared saves.")
            : _game.Console.Id == Mac.Id ? (MenuIcons.People, "Not available", "Macintosh saves can't be shared.")
            : !server.Online ? (MenuIcons.Wifi, $"{server.Title} is offline", "Shared saves will appear here when the server is back.")
            : !Shared.Supported ? _looked ? (MenuIcons.Update, "Server update needed", $"{server.Title} needs a newer version for shared saves. It updates itself within a few hours.") : (MenuIcons.People, "Loading…", "")
            : !_looked ? (MenuIcons.People, "Loading…", "")
            : (MenuIcons.People, "No shared saves yet", $"Choose one of your saves and select Share. Everyone on {server.Title} can then play it.");
        _nothing.Children.Clear();
        var sign = MenuIcons.Draw(icon, 100, Ui.Dim, 1.3);
        sign.HorizontalAlignment = HorizontalAlignment.Center;
        var words = Pieces.OneLine(title, 40, bold: true).Margin(0, 26, 0, 8);
        var more = Ui.Label(help, 24, Ui.Dim, maxWidth: 820);
        foreach (var t in new[] { words, more }) (t.HorizontalAlignment, t.TextAlignment) = (HorizontalAlignment.Center, TextAlignment.Center);
        foreach (var c in new UIElement[] { sign, words, more }) _nothing.Children.Add(c);
    }

    // ---- Pictures ----

    private Stills? _stills;
    private bool _plain;
    /// <summary>Those near the middle, one after the other, through the filter that the game has now. They are kept as the game made them, so another filter counts for old saves as well.</summary>
    private async void Pictures()
    {
        if (_loading) return;
        _loading = true;
        var (how, finer) = (PlayScreen.ShowingOf(_retro, _game), Fit.Finer(_game, _retro.Settings.Of(_game).Settings));
        try
        {
            while (!_closed && _items.Select((i, n) => (Item: i, Far: Math.Abs(n - _at))).Where(i => i.Far <= 3 && _cards.TryGetValue(i.Item.Key, out var c) && !Equals(c.Shown, i.Item.Look)).OrderBy(i => i.Far).FirstOrDefault().Item is { } next)
            {
                var p = next.Share is { } s ? await Shared.Picture(_game, s, s.Last) : next.Slot is { } slot && !next.Empty ? await Task.Run(() => _own.Picture(slot)) : null;
                if (p is not null) p = await Drawn(p, how, finer);
                if (_cards.TryGetValue(next.Key, out var card)) card.Show(p, next.Look);
                Tint();
            }
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException) { _retro.Host.Log($"the picture of a save can't be read: {e.Message}"); }
        finally { _loading = false; if (_closed) { _stills?.Dispose(); _stills = null; } }
    }

    /// <summary>The page has the colours of the save in the middle.</summary>
    private void Tint()
    {
        if (Now is not { } now || CardOf(now.Key)?.Image is not { } p || p == _behind) return;
        _back.Show(Task.FromResult<BitmapSource?>(_behind = p));
    }

    private Task<BitmapSource> Drawn(BitmapSource p, Showing how, int finer) => _plain ? Task.FromResult(p) : Task.Run(() =>
    {
        try { return (_stills ??= new(how, _game.Console.Handheld, finer, _game.Console.Id == Remote.Id)).Draw(p); }
        catch (Exception e) { _plain = true; _retro.Host.Log($"The picture of a save is shown without its filter: {e.Message}"); return p; }
    });

    // ---- What is seen ----

    private void Paint(bool words = true)
    {
        var now = Now;
        if (now is null && _part != Part.Tabs) _part = _save is null ? Part.Tabs : Part.Cards;
        for (var i = 0; i < _items.Count; i++) _cards[_items[i].Key].Place(i - _at, _part == Part.Cards && !_history.Shown, IsLoaded);
        (_tabs.Active, _buttons.Active) = (_part == Part.Tabs && !_history.Shown, _part == Part.Buttons && !_history.Shown);
        var aside = _history.Shown ? -330 : 0;
        if (aside != _moved) Ui.Move(_aside, TranslateTransform.XProperty, _moved = aside, 320);
        _words.Visibility = now is null ? Visibility.Hidden : Visibility.Visible;
        _buttons.Set(now is null ? [] : Actions(now));
        if (_part != Part.Buttons) _buttons.To(Actions(now).FirstOrDefault()?.Id ?? "");
        if (now is not null && words) Words(now);
        Tint();
        Hint();
    }

    private void Hint()
    {
        _hint.Text = _said ?? (_history.Shown ? InHand.Say("OK: choose     Back: close") : _part switch
        {
            Part.Tabs => InHand.Say("Back: return"),
            Part.Buttons => InHand.Say("Back: return"),
            _ => InHand.Say(Actions(Now).FirstOrDefault() is { } first ? $"OK: {first.Label.ToLowerInvariant()}     Down: more     Back: return" : "Back: return"),
        });
        (_hint.Foreground, _hint.FontWeight) = _said is null ? (Ui.Dim, FontWeights.Normal) : (_bad ? Ui.Danger : Ui.Accent, FontWeights.SemiBold);
    }

    private int _saying;
    private async void Say(string text, bool bad = false)
    {
        var turn = ++_saying;
        (_said, _bad) = (text, bad);
        Hint();
        await Task.Delay(bad ? 5000 : 3200);
        if (_closed || turn != _saying) return;
        _said = null;
        Hint();
    }

    private int _moved;
    private object? _shown;
    private void Words(Item i)
    {
        var look = (i, _mark, InUse(i), _retro.Host.Server.Online);
        if (Equals(_shown, look)) return;
        var other = _name.Text != i.Name;
        _shown = look;
        _name.Text = i.Name;
        _who.Children.Clear();
        var line = new List<string>();
        if (i.Share is { } s)
        {
            Faces(_who, s.Last, 42);
            var plays = s.Plays.Count - 1;
            line.Add((plays > 0 ? "Played by " : "Shared by ") + (Names(s.Last) is var who && who.StartsWith("You") ? "y" + who[1..] : who));
            line.Add(Pieces.Ago(s.Last.When));
            if (Pieces.Played(s.Last.Seconds) is { Length: > 0 } t) line.Add(t);
            _more.Text = (plays == 0 ? "Not played yet" : (s.By == Me ? "Shared by you" : $"Shared by {s.ByName}") + $"  ·  Played {(plays == 1 ? "once" : $"{plays} times")}")
                + (s.Last is { State: true, Core: { } core } && _mark is { } mark && !core.Equals(mark, StringComparison.OrdinalIgnoreCase) ? "  ·  From another version of the emulator, may not load" : "")
                + (_retro.Host.Server.Online ? "" : $"  ·  {_retro.Host.Server.Title} is offline" + (Shared.Here(_game, s.Id) ? ", changes sync later" : ""));
        }
        else
        {
            line.Add(i.Key == Fresh ? $"Saves in slot {i.Slot}" : i.When is { } w ? $"Saved {Pieces.Ago(w)}" : "Only backups");
            if (_retro.Saves.Together(_game) && i.Slot is { } slot && _own.By(slot) is { } by) line.Add($"by {(by == _retro.Host.Server.Me?.Name ? "you" : by)}");
            _more.Text = i.Key == Memory ? "What the game saved on its cartridge, disc or memory card" : i.Key == Auto ? "Saved when you last left the game" : "";
        }
        var said = Pieces.OneLine(string.Join("  ·  ", line), 26);
        said.VerticalAlignment = VerticalAlignment.Center;
        _who.Children.Add(said);
        if (other) { Ui.Animate(_words, OpacityProperty, 1, 260, 0); var up = new TranslateTransform(); _words.RenderTransform = up; Ui.Move(up, TranslateTransform.YProperty, 0, 280, from: 14); }
    }

    /// <summary>Who played, one's own name as "You".</summary>
    internal string Names(SharePlay p)
    {
        var all = p.Names.Select((n, i) => p.People.ElementAtOrDefault(i) == Me ? "You" : n).ToList();
        return all.Count switch { 0 => "Someone", 1 => all[0], <= 3 => string.Join(", ", all[..^1]) + " and " + all[^1], _ => $"{all[0]}, {all[1]} and {all.Count - 2} others" };
    }

    internal void Faces(StackPanel line, SharePlay p, double size)
    {
        for (var i = 0; i < Math.Min(4, p.Names.Count); i++)
        {
            var face = _retro.Host.Server.People.FirstOrDefault(o => o.Id == p.People.ElementAtOrDefault(i)) is { } who ? VibeCast.Faces.Draw(who.Face, who.Colour, size, who.Name) : VibeCast.Faces.Draw("", 11, size, p.Names[i]);
            (face.VerticalAlignment, face.Margin) = (VerticalAlignment.Center, new Thickness(i == 0 ? 0 : -size * 0.28, 0, i == Math.Min(4, p.Names.Count) - 1 ? 14 : 0, 0));
            line.Children.Add(face);
        }
    }

    // ---- What can be done ----

    private List<Pill> Actions(Item? i)
    {
        var all = new List<Pill>();
        if (i is null) return all;
        if (_save is not null)
        {
            all.Add(new("save", i.Empty ? MenuIcons.Save : MenuIcons.Update, i.Empty ? "Save" : "Replace", () => Save(i, false)));
            if (_retro.Saves.Shareable(_game)) all.Add(new("share", ShareIcon, i.Empty ? "Save and share" : "Replace and share", () => Save(i, true)));
            return all;
        }
        if (i.Share is { } s)
        {
            var online = _retro.Host.Server.Online;
            if (online || Shared.Here(_game, s.Id)) all.Add(new("play", MenuIcons.Play, "Play", () => Play(i)));
            if (!online) return all;
            all.Add(new("copy", Copies, "Copy to my saves", () => Copy(s, s.Last)));
            all.Add(new("history", MenuIcons.Clock, "History", () => { _history.Open(s.Id); Paint(); }));
            all.Add(new("rename", Pencil, "Rename", () => Rename(s)));
            if (s.May && !(_running && InUse(i))) all.Add(new("delete", MenuIcons.Trash, "Delete", () => Delete(i)));
            return all;
        }
        if (!i.Empty) all.Add(new("play", MenuIcons.Play, _running && i.Slot is not null ? "Load" : "Play", () => Play(i)));
        if (!i.Empty && _retro.Saves.Shareable(_game)) all.Add(new("share", ShareIcon, "Share", () => Share(i)));
        else if (i.Slot is { } old && _retro.Saves.Offers(_game) && !Shared.Supported) all.Add(new("share", Copies, _retro.Saves.Together(_game) ? "Copy to my personal saves" : "Copy to shared saves", () => Give(old)));
        if (i.Key == Memory) { if (!_running && SaveSync.Backups(_own).Count > 0) all.Add(new("history", MenuIcons.Clock, "Backups", () => { _history.Open(null); Paint(); })); }
        else if (!_running || i.Slot != Auto) all.Add(new("delete", MenuIcons.Trash, "Delete", () => Delete(i)));
        return all;
    }

    private void Play(Item i)
    {
        var to = new SavePick(i.Share?.Id, i.Slot);
        // Another save has a place of its own, where the game stays as it is now.
        var lost = _running && to.Share == Shared.Line(_game);
        if (i.Share is { } s && Playing(s) is { } who)
            _retro.Host.ShowMenu(() =>
            [
                new("Play anyway", () => _load!(to), Then.Leave) { Icon = MenuIcons.Play, Help = "If you both play, the second one becomes a separate save. Nothing is lost." },
                new("Cancel", () => { }) { Icon = MenuIcons.Leave },
            ], $"{who} is playing this save");
        else if (lost)
            _retro.Host.ShowMenu(() =>
            [
                new("Load", () => _load!(to), Then.Leave) { Icon = MenuIcons.Update, Help = "Unsaved progress will be lost." },
                new("Cancel", () => { }) { Icon = MenuIcons.Leave },
            ], $"Load {i.Name}?");
        else _load!(to);
    }

    /// <summary>Does something that takes a moment, with a ring over the card. False when it did not work, which has been said.</summary>
    private async Task<bool> Work(SaveCard? card, string words, string wrong, Func<Action<double>, Task> what)
    {
        if (_busy) return false;
        _busy = true;
        double? part = null;
        var going = what(p => part = p);
        try
        {
            // Mostly it is over before anybody could read about it.
            for (var wait = 250; await Task.WhenAny(going, Task.Delay(wait)) != going && !_closed; wait = 40) card?.Busy(words, part);
            await going;
            return !_closed;
        }
        catch (Exception e) when (Retro.Trouble(e) || e is InvalidDataException or UnauthorizedAccessException)
        {
            _retro.Host.Log($"{_game.Title}, {words} {e.Message}");
            if (!_closed) { card?.Rest(); Say(e is ServerRefused or InvalidDataException ? $"{wrong} {e.Message}" : e is IOException { InnerException: null } && _retro.Host.Server.Online ? wrong : $"{wrong} Check your connection to the VibeCast server.", true); }
            return false;
        }
        finally { _busy = false; }
    }
    private SaveCard? CardOf(string key) => _cards.GetValueOrDefault(key);

    private async void Share(Item i, Action? then = null)
    {
        string? id = null;
        var card = CardOf(i.Key);
        if (!await Work(card, "Sharing…", "Couldn't share this save.", async p => id = await Shared.Give(_game, _own, i.Slot, p))) return;
        card?.Rest();
        Sounds.Play(Cue.Select);
        if (_save is not null) { card?.Done("Saved and shared"); await Task.Delay(1100); if (!_closed) then?.Invoke(); return; }
        // A copy flies to the shared ones, and the page goes there with it.
        var copy = new SaveCard(i.Icon, () => { }) { Margin = new Thickness((1920 - SaveCard.W) / 2, 20, 0, 0) };
        _busy = true;
        if (await Task.Run(() => i.Slot is { } slot ? _own.Picture(slot) : null) is { } p) copy.Show(_plain ? p : await Drawn(p, PlayScreen.ShowingOf(_retro, _game), Fit.Finer(_game, _retro.Settings.Of(_game).Settings)), id!);
        if (_closed) return;
        _stage.Children.Add(copy);
        copy.Place(0, false, false);
        await Task.Delay(30);
        var to = _tabs.Middle(All, _page);
        copy.Fly(to.X - 960, to.Y - 176 - 20 - SaveCard.H / 2);
        await Task.Delay(480);
        _busy = false;
        if (_closed) return;
        _stage.Children.Remove(copy);
        _tabs.Bump(All);
        To(All, true, id);
        // Its name can be changed right away.
        _part = Part.Buttons;
        Paint();
        _buttons.To("rename");
        Say($"✓ Everyone on {_retro.Saves.Title} can now play this save");
    }

    /// <summary>With an older server there are two sets of saves, and no names.</summary>
    private async void Give(string slot)
    {
        string? free = null;
        if (await Work(CardOf(slot), "Copying…", "Couldn't copy this save.", async _ => free = await _retro.Saves.Give(_game, slot))) { CardOf(slot)?.Rest(); if (free is null) Say("Couldn't copy this save. All slots are full.", true); else Say($"✓ Copied to slot {free}"); }
    }

    internal async void Copy(Share s, SharePlay p)
    {
        string? to = null;
        var card = CardOf(s.Id);
        if (!await Work(card, "Copying…", "Couldn't copy this save.", async part => to = await Shared.Copy(_game, s, p, part))) return;
        if (to is null) { card?.Rest(); Say("Couldn't copy this save. All slots are full.", true); return; }
        _ = _retro.Saves.Sync(_game);
        card?.Done(p.State ? $"Copied to slot {to}" : "Copied to your backups");
        _tabs.Bump(Mine);
        await Task.Delay(1300);
        if (!_closed) card?.Rest();
    }

    private void Rename(Share s) => _retro.Host.Write("Rename save", $"Everyone on {_retro.Saves.Title} sees this name.", s.Name.StartsWith($"{s.ByName}'s save") ? "" : s.Name, Shares.MostName, async name =>
    {
        if (name.Trim() is not { Length: > 0 } to) return "Enter a name.";
        try { await Shared.Rename(_game, s.Id, to); return null; }
        catch (Exception e) when (Retro.Trouble(e)) { return e is ServerRefused ? e.Message : "Couldn't rename this save. Check your connection to the VibeCast server."; }
    });

    private void Delete(Item i) => _retro.Host.ShowMenu(() =>
    [
        new("Delete", async () =>
        {
            if (i.Share is { } s) { if (!await Work(CardOf(i.Key), "Deleting…", "Couldn't delete this save.", _ => Shared.Delete(_game, s.Id))) return; }
            else { _own.Delete(i.Slot!); _ = _retro.Saves.Sync(_game); }
            if (_part == Part.Buttons) _part = Part.Cards;
            Fill();
            Say("✓ Deleted");
        }) { Icon = MenuIcons.Trash, Help = i.Share is null ? "This can't be undone." : $"It will be deleted for everyone on {_retro.Saves.Title}. This can't be undone." },
        new("Cancel", () => { }) { Icon = MenuIcons.Leave },
    ], $"Delete {(i.Share is null ? i.Name : $"“{i.Name}”")}?");

    private void Save(Item i, bool share)
    {
        if (i.Empty) { Go(); return; }
        _retro.Host.ShowMenu(() =>
        [
            new("Replace", Go) { Icon = MenuIcons.Save, Help = $"The save in slot {i.Slot} will be overwritten." },
            new("Cancel", () => { }) { Icon = MenuIcons.Leave },
        ], $"Replace {i.Name}?");

        async void Go()
        {
            var done = false;
            var card = CardOf(i.Key);
            if (!await Work(card, "Saving…", "Couldn't save.", async _ => done = await _save!(i.Slot!))) return;
            if (!done) { card?.Rest(); Say("Couldn't save. Check that the drive isn't full.", true); return; }
            Sounds.Play(Cue.Select);
            // It is on this PC now, whatever becomes of the rest.
            _ = _retro.Saves.Sync(_game);
            // The new one takes the middle, with its picture.
            Fill(i.Slot);
            if (share && Now is { } now) { Share(now, _saved); return; }
            _busy = true;
            CardOf(i.Slot!)?.Done("Saved");
            await Task.Delay(950);
            _busy = false;
            if (!_closed) _saved!();
        }
    }

    /// <summary>What can be done with a version of a shared save.</summary>
    internal void Version(Share s, SharePlay p)
    {
        if (!p.Kept) { Say("This version is no longer on the server", true); return; }
        var latest = p == s.Last;
        _retro.Host.ShowMenu(() => new MenuItem[]
        {
            new("Restore this version", async () =>
            {
                if (await Work(null, "Restoring…", "Couldn't restore this version.", _ => Shared.Restore(_game, s.Id, p.Rev))) { _history.Fill(); Fill(); Say("✓ Restored"); }
            }) { Icon = MenuIcons.Restart, Help = "Everyone continues from here. The current version stays in the history." },
            new("Copy to my saves", () => { _history.Shut(); Paint(); Copy(s, p); }) { Icon = Copies, Help = "The shared save doesn't change." },
            new("Cancel", () => { }) { Icon = MenuIcons.Leave },
        }.Where(i => i.Icon != MenuIcons.Restart || !latest && !(_running && Shared.Line(_game) == s.Id)), $"{Names(p)}, {Pieces.Ago(p.When)}");
    }

    /// <summary>What can be done with a backup of what the game itself has saved.</summary>
    internal void Backup(string name, DateTime when) => _retro.Host.ShowMenu(() =>
    [
        new("Restore this backup", () => Do(() => SaveSync.BringBack(_own, name), "✓ Restored")) { Icon = MenuIcons.Restart, Help = "Your current in-game save becomes a backup." },
        new("Delete", () => Do(() => SaveSync.DropBackup(_own, name), "✓ Deleted")) { Icon = MenuIcons.Trash, Help = "This can't be undone." },
        new("Cancel", () => { }) { Icon = MenuIcons.Leave },
    ], $"Backup, {Pieces.Ago(when)}");
    private void Do(Action what, string done)
    {
        try { what(); Say(done); _ = _retro.Saves.Sync(_game); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { _retro.Host.Log($"a backup: {e.Message}"); Say("Couldn't change this backup.", true); }
        if (SaveSync.Backups(_own).Count == 0) _history.Shut();
        Fill();
    }
    internal Share? Find(string id) => Shared.Known(_game).Find(s => s.Id == id);
    internal List<(string Name, DateTime When)> Backups => SaveSync.Backups(_own);
    internal async Task<BitmapSource?> Look(Share s, SharePlay p) => p.State ? await Shared.Picture(_game, s, p) : null;
    internal void Repaint() => Paint();

    // ---- Getting around ----

    private void Tab(string tab) { if (_busy) return; if (_history.Shown) _history.Shut(); To(tab, true); }

    /// <summary>The other part of the page comes in from its side.</summary>
    private void To(string tab, bool moving, string? key = null)
    {
        if (_tab == tab) { Fill(key); return; }
        if (Now is { } was) _spots[_tab] = was.Key;
        var side = tab == All ? 1 : -1;
        var old = _layer;
        _layer = new Grid();
        _stage.Children.Insert(0, _layer);
        if (moving)
        {
            old.IsHitTestVisible = false;
            Ui.Move(Slid(old), TranslateTransform.XProperty, -side * 420, 300);
            Ui.Animate(old, OpacityProperty, 0, 220);
            Ui.Move(Slid(_layer), TranslateTransform.XProperty, 0, 380, from: side * 420);
            _ = Later(320, () => _stage.Children.Remove(old));
        }
        else _stage.Children.Remove(old);
        _cards.Clear();
        _items = [];
        (_tab, _shown) = (tab, null);
        Fill(key ?? _spots.GetValueOrDefault(tab));

        static TranslateTransform Slid(Grid g) { var t = new TranslateTransform(); g.RenderTransform = t; return t; }
    }

    private void Press(string key)
    {
        if (_busy || _history.Shown) return;
        var at = _items.FindIndex(i => i.Key == key);
        if (at < 0) return;
        _part = Part.Cards;
        if (at != _at) { Go(at - _at); return; }
        Paint();
        Actions(Now).FirstOrDefault()?.Do();
    }

    private void Go(int by)
    {
        var to = Math.Clamp(_at + by, 0, Math.Max(0, _items.Count - 1));
        if (to != _at) { _at = to; Sounds.Play(Cue.Move); }
        Paint();
        Pictures();
    }

    public override bool OnEscape() { if (!OnNav(Nav.Back)) _retro.Host.CloseScreen(); return true; }

    public override bool OnNav(Nav key)
    {
        if (_busy) return true;
        if (_history.Shown)
        {
            if (key is Nav.Back or Nav.Left) { _history.Shut(); Paint(); }
            else if (key == Nav.Up) _history.Go(-1);
            else if (key == Nav.Down) _history.Go(1);
            else if (key == Nav.Select) _history.Choose();
            return true;
        }
        switch (key)
        {
            case Nav.Left or Nav.Right:
                var by = key == Nav.Left ? -1 : 1;
                if (_part == Part.Cards) Go(by);
                else if (_part == Part.Buttons) { if (_buttons.Go(by)) Sounds.Play(Cue.Move); }
                else if (_save is null && (by > 0) == (_tab == Mine)) { Sounds.Play(Cue.Move); Tab(by > 0 ? All : Mine); }
                return true;
            case Nav.Up or Nav.Down:
                var to = (Part)Math.Clamp((int)_part + (key == Nav.Up ? -1 : 1), _save is null ? 0 : 1, 2);
                if (to == _part || to != Part.Tabs && Now is null || to == Part.Buttons && _buttons.Count == 0) return true;
                _part = to;
                Sounds.Play(Cue.Move);
                Paint();
                return true;
            case Nav.Select or Nav.Play or Nav.PlayPause:
                if (_part == Part.Tabs) { if (Now is not null) { _part = Part.Cards; Paint(); } }
                else if (_part == Part.Buttons && key == Nav.Select) _buttons.Now?.Do();
                else if (Now is { } now) Actions(now).FirstOrDefault()?.Do();
                return true;
            case Nav.Menu when Now is { } on:
                _retro.Host.ShowMenu(() => Actions(on).Select(a => new MenuItem(a.Label, a.Do) { Icon = a.Icon }), on.Name);
                return true;
        }
        return false;
    }
}

/// <summary>Everybody who played a shared save, with the newest first, or the backups of what a game itself has saved. It comes in from the right.</summary>
internal sealed class SaveHistory : Grid
{
    private const double Wide = 700, Row = 118, Tall = 7 * Row;
    private readonly SavesScreen _page;
    private readonly TranslateTransform _in = new(Wide, 0), _scroll = new();
    private readonly StackPanel _rows = new();
    private readonly Border _light = new() { Height = Row - 10, CornerRadius = new CornerRadius(18), Background = Pieces.Solid(Colors.White, 0.13), BorderBrush = Ui.Accent, BorderThickness = new Thickness(3), VerticalAlignment = VerticalAlignment.Top };
    private readonly TranslateTransform _lit = new();
    private readonly TextBlock _title = Pieces.OneLine("", 34, bold: true, maxWidth: Wide - 90);
    private readonly List<Action> _do = [];
    private string? _id;
    private int _at;
    private double _top;
    public bool Shown { get; private set; }

    public SaveHistory(SavesScreen page)
    {
        _page = page;
        (Width, HorizontalAlignment, RenderTransform, Visibility) = (Wide, HorizontalAlignment.Right, _in, Visibility.Collapsed);
        Background = Pieces.Solid(Color.FromArgb(0xF4, 0x15, 0x18, 0x1E));
        _light.RenderTransform = _lit;
        var list = new Grid { VerticalAlignment = VerticalAlignment.Top, RenderTransform = _scroll, Children = { _light, _rows } };
        var frame = new Canvas { Width = Wide - 60, Height = Tall, ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        list.Width = Wide - 60;
        frame.Children.Add(list);
        Children.Add(Ui.Stack(_title.Margin(46, 62, 0, 26), frame));
    }

    /// <param name="id">The shared save, or null for the backups.</param>
    public void Open(string? id)
    {
        (_id, _at, _top, Shown, Visibility) = (id, 0, 0, true, Visibility.Visible);
        Fill();
        Ui.Move(_in, TranslateTransform.XProperty, 0, 320, from: Wide);
        Sounds.Play(Cue.Open);
    }

    public async void Shut()
    {
        if (!Shown) return;
        Shown = false;
        Ui.Move(_in, TranslateTransform.XProperty, Wide, 220, ease: new CubicEase { EasingMode = EasingMode.EaseIn });
        await Task.Delay(230);
        if (!Shown) Visibility = Visibility.Collapsed;
    }

    public void Fill()
    {
        _rows.Children.Clear();
        _do.Clear();
        if (_id is null)
        {
            _title.Text = "Backups";
            foreach (var (name, when) in _page.Backups) Add(MenuIcons.Draw(MenuIcons.Save, 40, Ui.Dim, 1.8), "In-game save", $"Backed up {Pieces.Ago(when)}", null, () => _page.Backup(name, when));
        }
        else if (_page.Find(_id) is not { } s) { Shut(); _page.Repaint(); return; }
        else
        {
            _title.Text = "History";
            for (var i = s.Plays.Count - 1; i >= 0; i--)
            {
                var p = s.Plays[i];
                var face = new StackPanel { Orientation = Orientation.Horizontal };
                _page.Faces(face, p with { People = [.. p.People.Take(1)], Names = [.. p.Names.Take(1)] }, 58);
                var picture = p.Kept && p.State ? new Border { Width = 116, Height = 87, CornerRadius = new CornerRadius(10), Background = Pieces.Solid(Colors.White, 0.08) } : null;
                if (picture is not null) Load(picture, s, p);
                Add(face, _page.Names(p), (i == 0 ? "Shared " + Pieces.Ago(p.When) : char.ToUpper(Pieces.Ago(p.When)[0]) + Pieces.Ago(p.When)[1..]) + (Pieces.Played(p.Seconds) is { Length: > 0 } t ? $"  ·  {t}" : ""), picture, () => _page.Version(s, p));
            }
        }
        _at = Math.Clamp(_at, 0, Math.Max(0, _do.Count - 1));
        Paint(false);
    }

    private async void Load(Border to, Share s, SharePlay p)
    {
        if (await _page.Look(s, p) is { } b) to.Background = new ImageBrush(b) { Stretch = Stretch.UniformToFill };
    }

    private void Add(FrameworkElement sign, string name, string when, FrameworkElement? picture, Action then)
    {
        var row = new Grid { Height = Row, Background = Brushes.Transparent, Cursor = Cursors.Hand, ColumnDefinitions = { new() { Width = new GridLength(100) }, new(), new() { Width = GridLength.Auto } } };
        (sign.HorizontalAlignment, sign.VerticalAlignment, sign.Margin) = (HorizontalAlignment.Center, VerticalAlignment.Center, new Thickness(8, 0, 0, 10));
        var words = Ui.Stack(Pieces.OneLine(name, 26, bold: true, maxWidth: 390), Pieces.OneLine(when, 21, Ui.Dim).Margin(0, 3, 0, 0));
        (words.VerticalAlignment, words.Margin) = (VerticalAlignment.Center, new Thickness(0, 0, 0, 10));
        SetColumn(words, 1);
        row.Children.Add(sign);
        row.Children.Add(words);
        if (picture is not null) { SetColumn(picture, 2); picture.Margin = new Thickness(0, 0, 14, 10); picture.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(picture); }
        var at = _do.Count;
        row.MouseEnter += (_, _) => { if (at < _do.Count) { _at = at; Paint(true); } };
        row.MouseLeftButtonUp += (_, e) => { e.Handled = true; _at = at; Paint(true); Choose(); };
        _do.Add(then);
        _rows.Children.Add(row);
    }

    public void Go(int by)
    {
        var to = Math.Clamp(_at + by, 0, Math.Max(0, _do.Count - 1));
        if (to == _at) return;
        _at = to;
        Sounds.Play(Cue.Move);
        Paint(true);
    }
    public void Choose() => _do.ElementAtOrDefault(_at)?.Invoke();

    private void Paint(bool moving)
    {
        _light.Visibility = _do.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _top = Math.Clamp(_top, Math.Max(0, (_at + 1) * Row - Tall), _at * Row);
        Ui.Move(_lit, TranslateTransform.YProperty, _at * Row, moving ? 180 : 0);
        Ui.Move(_scroll, TranslateTransform.YProperty, -_top, moving ? 220 : 0);
    }
}
