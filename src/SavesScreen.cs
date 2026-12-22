using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace VibeCast.Retro;

/// <summary>
/// The saves of a game, each with a picture of its moment. The page does one thing: it saves, with every slot to choose from,
/// or it loads, with only the slots that hold something.
/// </summary>
internal sealed class SavesScreen : Screen
{
    private const int Columns = 4;
    private const double W = 400, H = 300;
    private readonly Retro _retro;
    private readonly Saves _saves;
    private readonly Game _game;
    private readonly Func<string, Task<bool>>? _save;
    private readonly Action<string>? _load;
    private readonly Action? _saved;
    private readonly bool _running;
    private readonly WrapPanel _grid = new() { Width = Columns * (W + 30), HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _hint = Ui.Label("", 23, Ui.Dim);
    private readonly List<(string Slot, Border Ring, TextBlock Name)> _all = [];
    private int _at;
    private bool _busy;

    /// <summary>To save the game that runs.</summary>
    /// <param name="saved">After it was saved, and that could be read.</param>
    public SavesScreen(Retro retro, Game game, Saves saves, Func<string, Task<bool>> save, Action saved) : this(retro, game, saves)
    {
        (_save, _saved) = (save, saved);
        Build(game, "Save your game", "Choose a slot. The game goes on right after.");
    }

    /// <summary>To go to a save.</summary>
    /// <param name="running">A game runs, and what was done in it since would be lost.</param>
    public SavesScreen(Retro retro, Game game, Saves saves, Action<string> load, bool running = false) : this(retro, game, saves)
    {
        (_load, _running) = (load, running);
        Build(game, "Load a save", "Choose where you want to play on. The newest is first.");
    }

    private SavesScreen(Retro retro, Game game, Saves saves) => (_retro, _game, _saves) = (retro, game, saves);

    private void Build(Game game, string title, string what)
    {
        Background = Ui.Background;
        var back = new Backdrop();
        back.Show(_retro.Art.Scene(game));
        Children.Add(back);
        var all = Ui.Stack(Ui.Label(title + (_retro.Saves.Together(game) ? $"  ·  everybody's on {_retro.Saves.Title}" : ""), 46, bold: true).Margin(8, 0, 0, 4), Ui.Label(what, 23, Ui.Dim).Margin(8, 0, 0, 26), _grid, _hint.Margin(8, 4, 0, 0));
        (all.VerticalAlignment, all.HorizontalAlignment) = (VerticalAlignment.Center, HorizontalAlignment.Center);
        Children.Add(new Viewbox { Child = all, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(60, 40, 60, 40) });
        InHand.While(this, () => { if (!_busy) Paint(); });
        Fill();
        // An empty slot, so that pressing OK twice never costs a save.
        if (_save is not null) _at = Math.Max(0, _all.FindIndex(a => _saves.When(a.Slot) is null));
        Paint();
    }

    private static string Called(string slot) => slot == "auto" ? "Automatic save" : $"Slot {slot}";

    private void Fill()
    {
        _grid.Children.Clear();
        _all.Clear();
        var filled = new List<(string Slot, Border Ring)>();
        var slots = Enumerable.Range(1, Saves.Slots).Select(n => n.ToString());
        if (_load is not null) slots = slots.Prepend("auto").Where(s => _saves.When(s) is not null).OrderByDescending(s => _saves.When(s));
        foreach (var slot in slots)
        {
            var when = _saves.When(slot);
            var icon = MenuIcons.Draw(when is null ? MenuIcons.Plus : MenuIcons.Save, 70, Ui.Dim, 1.4);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            var face = new Border { Width = W - 20, Height = H - 15, CornerRadius = new CornerRadius(16), Background = Ui.Panel, Child = icon };
            var ring = new Border { BorderThickness = new Thickness(4), CornerRadius = new CornerRadius(21), Padding = new Thickness(5), Child = face, BorderBrush = Brushes.Transparent };
            var name = Pieces.OneLine(Called(slot), 22, bold: true);
            var box = Ui.Stack(ring, name.Margin(10, 8, 0, 0), Pieces.OneLine(when is { } w ? $"Saved {Pieces.Ago(w)}" + (_retro.Saves.Together(_game) && _saves.By(slot) is { } by ? $" by {(by == _retro.Host.Server.Me?.Name ? "you" : by)}" : "") : "Empty", 18, Ui.Dim).Margin(10, 0, 0, 22));
            (box.Width, box.Margin, box.Cursor) = (W, new Thickness(0, 0, 30, 0), Cursors.Hand);
            var at = _all.Count;
            box.MouseLeftButtonUp += (_, e) => { e.Handled = true; _at = at; Paint(); Choose(); };
            _all.Add((slot, ring, name));
            if (when is not null) filled.Add((slot, ring));
            _grid.Children.Add(box);
        }
        if (_all.Count == 0) _grid.Children.Add(Ui.Label("There are no saves of this game yet. While you play, open the menu and choose Save.", 26).Margin(8, 30, 0, 30));
        _at = Math.Clamp(_at, 0, Math.Max(0, _all.Count - 1));
        Paint();
        Draw(filled);
    }

    /// <summary>The pictures, through the filter that the game has now. They are kept as the game made them, so another filter counts for old saves as well.</summary>
    private void Draw(List<(string Slot, Border Ring)> filled)
    {
        if (filled.Count == 0) return;
        var how = PlayScreen.ShowingOf(_retro, _game);
        var finer = Fit.Finer(_game, _retro.Settings.Of(_game).Settings);
        var round = ++_round;
        Task.Run(() =>
        {
            Stills? stills = null;
            try
            {
                foreach (var (slot, ring) in filled)
                {
                    if (_closed || round != _round) return;
                    if (_saves.Picture(slot) is not { } p) continue;
                    try { p = (stills ??= new(how, _game.Console.Handheld, finer)).Draw(p); }
                    catch (Exception e) { _retro.Host.Log($"The picture of a save is shown without its filter: {e.Message}"); }
                    Dispatcher.BeginInvoke(() => { if (round == _round) ring.Child = LibraryScreen.Frame(p, W - 20, H - 15); });
                }
            }
            finally { stills?.Dispose(); }
        });
    }
    private volatile int _round;

    private bool Filled => _at < _all.Count && _saves.When(_all[_at].Slot) is not null;

    private void Paint()
    {
        for (var i = 0; i < _all.Count; i++) _all[i].Ring.BorderBrush = i == _at ? Ui.Accent : Brushes.Transparent;
        if (_all.Count == 0) { _hint.Text = InHand.Say("Back: return"); return; }
        var name = Called(_all[_at].Slot);
        _hint.Text = InHand.Say((_save is null ? $"OK: load {name}" : Filled ? $"OK: replace {name}" : $"OK: save in {name}") + (!Filled ? "" : _load is not null && _retro.Saves.Offers(_game) ? "     Menu: copy or delete it" : _all[_at].Slot != "auto" ? "     Menu: delete it" : "") + "     Back: return");
    }

    private void Choose()
    {
        if (_busy) return;
        if (_at >= _all.Count) { _retro.Host.CloseScreen(); return; }
        var slot = _all[_at].Slot;
        if (_save is not null && !Filled) { Save(slot); return; }
        if (_save is not null)
            _retro.Host.ShowMenu(() =>
            [
                new("Replace it", () => Save(slot)) { Icon = MenuIcons.Save, Help = $"What was saved in {Called(slot)} is gone then." },
                new("Keep it", () => { }) { Icon = MenuIcons.Leave, Help = "Choose another slot." },
            ], $"{Called(slot)} is already used");
        else if (_running)
            _retro.Host.ShowMenu(() =>
            [
                new("Load it", () => _load!(slot), Then.Leave) { Icon = MenuIcons.Update, Help = "What you did since your last save is lost." },
                new("Don't load", () => { }) { Icon = MenuIcons.Leave },
            ], $"Load {Called(slot)}?");
        else _load!(slot);
    }

    private async void Save(string slot)
    {
        if (_busy) return;
        _busy = true;
        var done = await _save!(slot);
        Fill();
        _hint.Text = done ? $"✓ Saved in {Called(slot)}" : "It could not be saved. Is the disk full?";
        (_hint.Foreground, _hint.FontWeight) = (done ? Ui.Accent : Ui.Danger, FontWeights.SemiBold);
        if (done && _all.Find(a => a.Slot == slot).Name is { } name) (name.Text, name.Foreground) = ("✓ Saved", Ui.Accent);
        await Task.Delay(done ? 1100 : 3000);
        if (_closed) return;
        if (done) { _ = _retro.Saves.Sync(_game); _saved!(); return; }
        (_hint.Foreground, _hint.FontWeight, _busy) = (Ui.Dim, FontWeights.Normal, false);
        Paint();
    }
    private volatile bool _closed;
    public override void Close() => _closed = true;

    /// <summary>What else can be done with a save.</summary>
    private void More(string slot)
    {
        if (_load is null || !_retro.Saves.Offers(_game)) { if (slot != "auto") Delete(slot); return; }
        var to = _retro.Saves.Together(_game) ? "your own saves" : "everybody's saves";
        _retro.Host.ShowMenu(() => new MenuItem[]
        {
            new($"Copy it to {to}", () => Give(slot, to)) { Icon = MenuIcons.Folder, Help = _retro.Saves.Together(_game) ? "You can play on from here by yourself then." : $"Everybody on {_retro.Saves.Title} can play on from here then. Yours stays as it is." },
            new("Delete it", () => Delete(slot)) { Icon = MenuIcons.Trash },
            new("Nothing", () => { }) { Icon = MenuIcons.Leave },
        }.Where(i => slot != "auto" || i.Label != "Delete it"), Called(slot));
    }

    private async void Give(string slot, string to)
    {
        _busy = true;
        _hint.Text = "Copying…";
        var free = await _retro.Saves.Give(_game, slot);
        if (_closed) return;
        _hint.Text = free is null ? $"It could not be copied. Is there an empty slot in {to}?" : $"✓ It is in {Called(free)} of {to}";
        (_hint.Foreground, _hint.FontWeight) = (free is null ? Ui.Danger : Ui.Accent, FontWeights.SemiBold);
        await Task.Delay(2200);
        (_hint.Foreground, _hint.FontWeight, _busy) = (Ui.Dim, FontWeights.Normal, false);
        if (!_closed) Paint();
    }

    private void Delete(string slot) => _retro.Host.ShowMenu(() =>
    [
        new("Delete it", () => { _saves.Delete(slot); Fill(); _ = _retro.Saves.Sync(_game); }) { Icon = MenuIcons.Trash, Help = "It can't be brought back." },
        new("Keep it", () => { }) { Icon = MenuIcons.Leave },
    ], $"Delete {Called(slot)}?");

    public override bool OnNav(Nav key)
    {
        if (_busy) return true;
        if (key == Nav.Select) { Choose(); return true; }
        if (key == Nav.Menu && Filled) { More(_all[_at].Slot); return true; }
        var to = key switch { Nav.Left => _at - 1, Nav.Right => _at + 1, Nav.Up => _at - Columns, Nav.Down => _at + Columns, _ => _at };
        if (key is not (Nav.Left or Nav.Right or Nav.Up or Nav.Down)) return false;
        // Down from a full row to a shorter one goes to its last.
        if (key == Nav.Down && to >= _all.Count && _at / Columns < (_all.Count - 1) / Columns) to = _all.Count - 1;
        if (to >= 0 && to < _all.Count && to != _at) { _at = to; Sounds.Play(Cue.Move); Paint(); }
        return true;
    }
}
