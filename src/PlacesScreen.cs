using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace VibeCast.Retro;

/// <summary>The saved places of a game, each with a picture of what was on the screen.</summary>
internal sealed class PlacesScreen : Screen
{
    private const int Columns = 4;
    private const double W = 400, H = 300;
    private readonly Retro _retro;
    private readonly Saves _saves;
    private readonly Action<string>? _save;
    private readonly Action<string> _load;
    private readonly WrapPanel _grid = new() { Width = Columns * (W + 30), HorizontalAlignment = HorizontalAlignment.Center };
    private readonly List<(string Slot, Border Ring)> _all = [];
    private int _at;

    /// <param name="save">Saves to a place. Null when no game runs.</param>
    public PlacesScreen(Retro retro, Game game, Saves saves, Action<string>? save, Action<string> load)
    {
        (_retro, _saves, _save, _load) = (retro, saves, save, load);
        Background = Ui.Background;
        var back = new Backdrop();
        back.Show(retro.Art.Scene(game));
        Children.Add(back);
        var all = Ui.Stack(Ui.Label("Saved places", 46, bold: true).Margin(8, 0, 0, 4), Ui.Label(save is null ? "Choose where to go on." : "Choose a place to save here, or to go there.", 23, Ui.Dim).Margin(8, 0, 0, 26), _grid);
        (all.VerticalAlignment, all.HorizontalAlignment) = (VerticalAlignment.Center, HorizontalAlignment.Center);
        Children.Add(new Viewbox { Child = all, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(60, 40, 60, 40) });
        Fill();
    }

    private void Fill()
    {
        _grid.Children.Clear();
        _all.Clear();
        foreach (var slot in Enumerable.Range(1, Saves.Slots).Select(n => n.ToString()).Prepend("auto"))
        {
            var when = _saves.When(slot);
            if (when is null && (_save is null || slot == "auto") || slot == "auto" && _save is not null) continue;
            var picture = when is null ? null : _saves.Picture(slot);
            var face = picture is null ? new Border { Width = W - 20, Height = H - 15, CornerRadius = new CornerRadius(16), Background = Ui.Panel, Child = MenuIcons.Draw(when is null ? MenuIcons.Plus : MenuIcons.Save, 70, Ui.Dim, 1.4) } : LibraryScreen.Frame(picture, W - 20, H - 15);
            if (face.Child is FrameworkElement icon) icon.HorizontalAlignment = HorizontalAlignment.Center;
            var ring = new Border { BorderThickness = new Thickness(4), CornerRadius = new CornerRadius(21), Padding = new Thickness(5), Child = face, BorderBrush = Brushes.Transparent };
            var name = Pieces.OneLine(slot == "auto" ? "Where you left it" : $"Place {slot}", 22, bold: true).Margin(10, 8, 0, 0);
            var box = Ui.Stack(ring, name, Pieces.OneLine(when is { } w ? Pieces.Ago(w) : "Empty", 18, Ui.Dim).Margin(10, 0, 0, 22));
            (box.Width, box.Margin, box.Cursor) = (W, new Thickness(0, 0, 30, 0), Cursors.Hand);
            var at = _all.Count;
            box.MouseLeftButtonUp += (_, e) => { e.Handled = true; _at = at; Paint(); Choose(); };
            _all.Add((slot, ring));
            _grid.Children.Add(box);
        }
        _at = Math.Clamp(_at, 0, Math.Max(0, _all.Count - 1));
        Paint();
    }

    private void Paint() { for (var i = 0; i < _all.Count; i++) _all[i].Ring.BorderBrush = i == _at ? Ui.Accent : Brushes.Transparent; }

    private void Choose()
    {
        if (_at >= _all.Count) { _retro.Host.CloseScreen(); return; }
        var slot = _all[_at].Slot;
        var there = _saves.When(slot) is not null;
        if (!there) { _save!(slot); return; }
        if (_save is null) { _load(slot); return; }
        _retro.Host.ShowMenu(() =>
        [
            new("Go there", () => _load(slot), Then.Leave) { Icon = MenuIcons.Play, Help = "What happened since the last save is lost." },
            new("Save here", () => _save(slot), Then.Leave) { Icon = MenuIcons.Save, Help = "Takes the place of what was saved here before." },
            Delete(slot),
        ], $"Place {slot}");
    }

    private MenuItem Delete(string slot) => new("Delete", () => { }) { Icon = MenuIcons.Trash, Sub = () => [new("Yes, delete it", () => { _saves.Delete(slot); Fill(); })] };

    public override bool OnNav(Nav key)
    {
        var to = key switch { Nav.Left => _at - 1, Nav.Right => _at + 1, Nav.Up => _at - Columns, Nav.Down => _at + Columns, _ => _at };
        if (key == Nav.Select) { Choose(); return true; }
        if (key == Nav.Menu && _at < _all.Count && _all[_at].Slot != "auto" && _saves.When(_all[_at].Slot) is not null) { var s = _all[_at].Slot; _retro.Host.ShowMenu(() => [Delete(s)], $"Place {s}"); return true; }
        if (key is not (Nav.Left or Nav.Right or Nav.Up or Nav.Down)) return false;
        if (to >= 0 && to < _all.Count && to != _at) { _at = to; Sounds.Play(Cue.Move); Paint(); }
        return true;
    }
}
