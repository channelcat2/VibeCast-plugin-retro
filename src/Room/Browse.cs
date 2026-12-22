using System.Windows;
using System.Windows.Media;

namespace VibeCast.Retro.Room;

/// <summary>
/// The bar above the shelves: all consoles in one line, with what was played lately and the favourites, and below it the letters of the one that is
/// chosen. Knows what is where and what is chosen, in units of a page that is 1920 by 1080. Drawn by <see cref="Scene"/>.
/// </summary>
internal sealed class Browse
{
    /// <summary>One choice, and the game it leads to. Consoles have a small drawing and the number of games above their name, letters have none.</summary>
    internal sealed record Choice(string Name, Place First, int Count, float X, float Wide, Badge? Badge = null);
    /// <summary>One line of choices.</summary>
    internal sealed class Line(IReadOnlyList<Choice> all, int at)
    {
        public IReadOnlyList<Choice> All => all;
        public int At = at;
        public Choice Now => all[At];
        public float Wide => all[^1].X + all[^1].Wide;
        /// <summary>Where the line begins, so that it is in the middle, or what is chosen can be seen when it is longer than the page.</summary>
        public float Start => Wide <= Page - 2 * Edge ? (Page - Wide) / 2 : Math.Clamp(Page / 2 - Now.X - Now.Wide / 2, Page - Edge - Wide, Edge);
        public string Key => string.Join('|', all.Select(c => $"{c.Name} {c.Count}"));
    }

    public const float Page = 1920, Edge = 81, TabsTop = 26, TabsHigh = 108, LettersTop = 146, LettersHigh = 54, HintTop = 26, HintHigh = 46;
    private const float Gap = 8, Side = 20, Larger = 1.25f, Apart = 12;

    private readonly Shelf _shelf;
    /// <summary>Where they came from. That is where Back returns to.</summary>
    public Place From { get; }
    public Line Tabs { get; }
    /// <summary>Null when there is only one, or for the games that are not in the order of the alphabet.</summary>
    public Line? Letters { get; private set; }
    /// <summary>The letters are being chosen, not the consoles.</summary>
    public bool Low { get; private set; }

    public Browse(Shelf shelf, Place from)
    {
        (_shelf, From) = (shelf, from);
        var groups = shelf.Places.GroupBy(p => (p.Section, Kit: p.Prized ? null : p.Kit)).ToList();
        Tabs = Lay(groups.Select(g => (g.Key.Section switch { Section.Lately => "Played lately", Section.Favourites => "Favourites", _ => g.First().Game.Console.Name },
                g.Key.Section switch { Section.Lately => Badge.Lately, Section.Favourites => Badge.Favourites, _ => Badge.Of(g.First().Kit.Id) }, g.First(), g.Count())), true,
            Math.Max(0, groups.FindIndex(g => g.Contains(from))));
        Spell();
        Low = Letters is not null;
    }

    /// <summary>The letters of the console that is chosen. Begins at the one they came from, and at another console in the middle, so that both ends are as near.</summary>
    private void Spell()
    {
        var first = Tabs.Now.First;
        var letters = _shelf.Letters(first);
        var at = Home(first) ? letters.FindIndex(l => l.Key == From.Game.Letter) : Shelf.Middle(letters);
        Letters = letters.Count < 2 ? null : Lay(letters.Select(l => (l.Key.ToString(), (Badge?)null, l.First(), l.Count())), false, Math.Max(0, at));
    }

    /// <summary>It is in the part of the wall that they came from.</summary>
    private bool Home(Place p) => p.Section == From.Section && (From.Prized || p.Kit == From.Kit);

    private static Line Lay(IEnumerable<(string Name, Badge? Badge, Place First, int Count)> all, bool counted, int at)
    {
        var (line, x) = (new List<Choice>(), 0f);
        foreach (var (name, badge, first, count) in all)
        {
            var wide = counted ? (float)Math.Ceiling(Math.Max(Word(name).Width, Above(badge, count))) + 2 * Side : 54;
            line.Add(new(name, first, count, x, wide, badge));
            x += wide + Gap;
        }
        return new(line, at);
    }

    /// <summary>The game that the choice leads to: the first one, or the one they came from when it is among those.</summary>
    public Place Goal
    {
        get
        {
            var first = (Letters ?? Tabs).Now.First;
            return Home(first) && (Letters is null || first.Game.Letter == From.Game.Letter) ? From : first;
        }
    }

    /// <summary>What a press does. False when it leads down to the shelf.</summary>
    /// <param name="moved">Something else is chosen now.</param>
    public bool Go(Nav way, out bool moved)
    {
        moved = false;
        var line = Low ? Letters! : Tabs;
        switch (way)
        {
            case Nav.Up: Low = false; return true;
            case Nav.Down when !Low && Letters is not null: Low = true; return true;
            case Nav.Down: return false;
            case Nav.Left or Nav.Right:
                var to = Math.Clamp(line.At + (way == Nav.Left ? -1 : 1), 0, line.All.Count - 1);
                moved = Choose(Low, to);
                return true;
            default: return true;
        }
    }

    public bool Choose(bool low, int index)
    {
        Low = low && Letters is not null;
        var line = Low ? Letters! : Tabs;
        if (line.At == index) return false;
        line.At = index;
        if (Low) return true;
        Spell();
        return true;
    }

    /// <summary>What lies at a point of the page.</summary>
    public (bool Low, int Index)? At(double x, double y)
    {
        int In(Line line) { for (var i = 0; i < line.All.Count; i++) if (x - line.Start - line.All[i].X is >= 0 and var at && at < line.All[i].Wide) return i; return -1; }
        if (y >= TabsTop && y < TabsTop + TabsHigh && In(Tabs) is >= 0 and var t) return (false, t);
        if (Letters is { } l && y >= LettersTop && y < LettersTop + LettersHigh && In(l) is >= 0 and var i2) return (true, i2);
        return null;
    }

    // ---- Painting ----

    private static readonly Brush Bright = Pieces.Solid(Color.FromRgb(0xF4, 0xF5, 0xF7)), Dim = Pieces.Solid(Color.FromRgb(0xC4, 0xC8, 0xD0), 0.85);
    private static FormattedText Word(string text) => Ink.Text(text, 25, Bright, true);
    private static FormattedText Number(int count) => Ink.Text(count.ToString("N0"), 22, Dim);

    /// <summary>How wide the drawing is with the number of games beside it.</summary>
    private static double Above(Badge? badge, int count) => (badge is null ? 0 : badge.Wide * Larger + Apart) + Number(count).Width;

    public static Visual Paint(Line line, float high, bool counted, double unit) => Draw(unit, d =>
    {
        foreach (var c in line.All)
        {
            var t = Word(c.Name);
            if (!counted) { d.DrawText(t, new Point(c.X + (c.Wide - t.Width) / 2, (high - t.Height) / 2)); continue; }
            // The drawing with the number of games beside it, and the name below. Both lines in the middle.
            var (n, x) = (Number(c.Count), c.X + (c.Wide - Above(c.Badge, c.Count)) / 2);
            if (c.Badge is { } badge)
            {
                d.PushTransform(new MatrixTransform(Larger, 0, 0, Larger, x, 10));
                badge.Draw(new(d));
                d.Pop();
                x += badge.Wide * Larger + Apart;
            }
            d.DrawText(n, new Point(x, 10 + (Badge.High * Larger - n.Height) / 2));
            d.DrawText(t, new Point(c.X + (c.Wide - t.Width) / 2, high - t.Height - 6));
        }
    });

    /// <summary>What lies behind the choice. Dark enough for white words on it.</summary>
    /// <param name="on">It is in the line that the arrows move in.</param>
    public static Visual Mark(float wide, float high, bool on, double unit) => Draw(unit, d => d.DrawRoundedRectangle(
        on ? Pieces.Solid(Color.FromRgb(0x8F, 0x5E, 0x00), 0.95) : Pieces.Solid(Colors.White, 0.13), new Pen(on ? Pieces.Solid(Color.FromRgb(0xF5, 0xB0, 0x2A)) : Pieces.Solid(Colors.White, 0.30), on ? 3 : 1.5),
        new Rect(2, 2, wide - 4, high - 4), 16, 16));

    private const string HintText = "Consoles and letters";
    public static readonly float HintWide = (float)Math.Ceiling(Ink.Text(HintText, 20, Bright).Width) + 76;
    /// <summary>Says that there is something above the shelves.</summary>
    public static Visual Hint(double unit) => Draw(unit, d =>
    {
        d.DrawRoundedRectangle(Pieces.Solid(Colors.Black, 0.72), null, new Rect(0, 0, HintWide, HintHigh), HintHigh / 2, HintHigh / 2);
        var pen = new Pen(Bright, 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        d.DrawLine(pen, new Point(24, 28), new Point(32, 20));
        d.DrawLine(pen, new Point(32, 20), new Point(40, 28));
        var t = Ink.Text(HintText, 20, Bright);
        d.DrawText(t, new Point(54, (HintHigh - t.Height) / 2));
    });

    private static DrawingVisual Draw(double unit, Action<DrawingContext> draw)
    {
        var v = new DrawingVisual();
        using var d = v.RenderOpen();
        d.PushTransform(new ScaleTransform(unit, unit));
        draw(d);
        return v;
    }
}
