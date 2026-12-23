using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast.Retro.Room;

/// <summary>
/// The list, painted for the room: while the strip of themes is at "List view", this lies over everything, so that nobody has to guess what
/// that is. It shows the same games in the same places as <see cref="LibraryScreen"/> does right after.
/// </summary>
internal sealed class ListPage(Retro retro, Func<Scene?> scene, Func<double> scale)
{
    private const double W = 1920, H = 1080;
    private bool _on, _waits;
    private List<(string? Heading, List<Game> Games, int First)> _rows = [];
    private Game? _at;

    /// <summary>The strip is there, and the list may be chosen soon: its boxes are made ready.</summary>
    public void Ahead()
    {
        var all = retro.Games;
        var several = all.Select(g => g.Console).Distinct().Skip(1).Any();
        var of = several && all.Any(g => g.Console.Id == retro.Settings.Shown) ? GameSystem.Of(retro.Settings.Shown!) : null;
        var games = of is null ? all : [.. all.Where(g => g.Console == of)];
        if (games.Count == 0) { _rows = []; return; }
        _at = games.Find(g => g.Id == retro.At) ?? games[0];
        var lines = LibraryScreen.Lines(retro, games, of, several, W);
        var from = Math.Max(0, lines.FindIndex(l => l.Games.Contains(_at)));
        // Where the list puts the row when it opens at this game.
        const double step = LibraryScreen.CardW + LibraryScreen.Gap;
        _rows = [.. lines.Skip(from).Take(3).Select((l, n) => (l.Heading, l.Games, n > 0 ? 0 : Math.Max(0, (int)Math.Ceiling((l.Games.IndexOf(_at) * step - Math.Max(0, W - 2 * LibraryScreen.Edge - 2 * step + LibraryScreen.Gap)) / step))))];
        retro.Boxes.Want([.. _rows.SelectMany(r => r.Games.Skip(r.First).Take(7))], (int)Math.Ceiling(LibraryScreen.CardW * scale()));
    }

    public void Show()
    {
        if (_on) return;
        _on = true;
        retro.Boxes.Ready += More;
        Paint();
    }
    public void Hide()
    {
        if (!_on) return;
        _on = false;
        retro.Boxes.Ready -= More;
        scene()?.Say("list", null);
    }

    /// <summary>Boxes come one by one, and are painted a few at a time.</summary>
    private void More(Game g, BitmapSource picture) => retro.Host.Later(async () =>
    {
        if (_waits || !_on) return;
        _waits = true;
        await Task.Delay(120);
        _waits = false;
        if (_on) Paint();
    });

    private void Paint()
    {
        var rows = _rows.Select(r => (r.Heading, Games: r.Games.Skip(r.First).Take(7).Select(g => (Game: g, Box: retro.Boxes.Get(g))).ToList())).ToList();
        var (at, title) = (_at, retro.Theirs.Shown ? $"{retro.Theirs.Host}'s games" : "Retro games");
        scene()?.Say("list", $"{at?.Id} {rows.Sum(r => r.Games.Count(g => g.Box is not null))}", new Size(W, H), unit => Draw(unit, title, at, rows));
    }

    private static readonly Pen Ring = Frozen(new Pen(Ui.Accent, 4));
    private static Pen Frozen(Pen p) { p.Freeze(); return p; }

    private static DrawingVisual Draw(double unit, string title, Game? at, List<(string? Heading, List<(Game Game, BitmapSource? Box)> Games)> rows)
    {
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using var d = v.RenderOpen();
        d.PushTransform(new ScaleTransform(unit, unit));
        d.DrawRectangle(Ui.Background, null, new Rect(0, 0, W, H));
        void Line(string s, double x, double y, double size, Brush colour, bool bold, double wide, int lines = 1)
        {
            var t = Ink.Text(s, size, colour, bold);
            (t.MaxTextWidth, t.MaxLineCount, t.Trimming) = (wide, lines, TextTrimming.CharacterEllipsis);
            d.DrawText(t, new Point(x, y));
        }
        const double edge = LibraryScreen.Edge, wide = LibraryScreen.CardW, high = LibraryScreen.CardH;
        Line(title, edge, 45, 34, Ui.Text, true, 900);
        if (at is not null)
        {
            Line(at.Title, edge, 212, at.Title.Length > 42 ? 42 : 54, Ui.Text, true, 1060);
            Line(string.Join("   ·   ", new[] { at.Console.Name, at.Fact?.Year?.ToString(), at.Fact?.Genre }.Where(s => !string.IsNullOrEmpty(s))), edge, 296, 21, Ui.Dim, true, 1060);
            if (at.About.Text is { Length: > 0 } about) Line(about, edge, 340, 23, Ui.Text, false, 1060, 4);
        }
        var y = LibraryScreen.Top;
        foreach (var (heading, games) in rows)
        {
            if (heading is not null) { Line(heading, edge, y, 25, Ui.Text, true, 900); y += LibraryScreen.HeadH; }
            for (var i = 0; i < games.Count; i++)
            {
                var (g, box) = games[i];
                var r = new Rect(edge + i * (wide + LibraryScreen.Gap), y, wide, high);
                var lit = g == at && y < 700;
                if (lit) r.Inflate(wide * 0.035, high * 0.035);
                d.DrawRoundedRectangle(box is null ? Pieces.PlainColours(g) : new ImageBrush(box) { Stretch = Stretch.Fill }, null, r, 14, 14);
                if (box is null) Line(g.Title, r.X + 18, r.Y + 18, 25, Ui.Text, true, r.Width - 36, 3);
                if (lit) d.DrawRoundedRectangle(null, Ring, Rect.Inflate(r, 4, 4), 18, 18);
                Line(g.Title, edge + i * (wide + LibraryScreen.Gap) + 2, y + high + 10, 18, lit ? Ui.Text : Ui.Dim, false, wide - 4);
            }
            y += LibraryScreen.LineH;
        }
        return v;
    }
}
