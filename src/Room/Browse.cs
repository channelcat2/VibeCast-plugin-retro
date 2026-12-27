using System.Windows;
using System.Windows.Media;

namespace VibeCast.Retro.Room;

/// <summary>
/// The bar above the shelves: all consoles in one line, with what was played lately and the favourites, and below it the letters of the one that is
/// chosen. Knows what is where and what is chosen, in units of a page that is 1920 by 1080. <see cref="Bar"/> moves and draws it.
/// </summary>
internal sealed class Browse
{
    /// <summary>One choice, and the game it leads to. Consoles have their picture and the number of games above their name, letters have none.</summary>
    internal sealed record Choice(string Name, Place First, int Count, float X, float Wide, Badge? Badge = null)
    {
        public float IconWide => (float)(Badge?.Wide ?? 0);
        /// <summary>The middle of its picture. Together with the number beside it, that is in the middle of its place.</summary>
        public float IconAt => (Wide - (IconWide + Apart + (float)Number(Count).Width)) / 2 + IconWide / 2;
    }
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

    public const float Page = 1920, Edge = 81, TabsTop = 22, TabsHigh = 156, LettersTop = 192, LettersHigh = 50, HintTop = 26, HintHigh = 46;
    /// <summary>How far down the room is out of focus behind it, and how far the light around a choice reaches.</summary>
    public const float Under = 380, Glow = 34;
    /// <summary>The pictures are above this line of a tab and the names below. The middle of the pictures, and how much larger the chosen one is.</summary>
    public const float Row = 113, IconRow = 61, Grown = 1.18f;
    /// <summary>The room that each picture has on the sheet with all of them.</summary>
    public const float CellWide = 146, CellHigh = 106;
    private const float Gap = 6, Side = 22, Apart = 13;

    private readonly Shelf _shelf;
    private readonly Func<Place, Place?>? _been;
    /// <summary>Where they came from. That is where Back returns to.</summary>
    public Place From { get; }
    public Line Tabs { get; }
    /// <summary>Null when there is only one, or for the games that are not in the order of the alphabet.</summary>
    public Line? Letters { get; private set; }
    /// <summary>The letters are being chosen, not the consoles.</summary>
    public bool Low { get; private set; }

    /// <summary>All parts of the wall, with the one that this place belongs to chosen. Games on floppy disks and on CDs for the same console are one part.</summary>
    public static Line Consoles(Shelf shelf, Place from)
    {
        var groups = shelf.Places.GroupBy(p => (p.Section, Machine: p.Prized ? null : p.Kit.Machine)).ToList();
        return Lay(groups.Select(g => (g.Key.Section switch { Section.Lately => "Recently played", Section.Favourites => "Favourites", _ => g.First().Game.Console.Name },
                g.Key.Section switch { Section.Lately => Badge.Lately, Section.Favourites => Badge.Favourites, _ => Badge.Of(g.Key.Machine!.Id) }, g.First(), g.Count())), true,
            Math.Max(0, groups.FindIndex(g => g.Contains(from))));
    }
    /// <summary>Both are in the same part of the wall.</summary>
    public static bool Together(Place a, Place b) => a.Section == b.Section && (a.Prized || a.Kit.Machine == b.Kit.Machine);

    /// <param name="been">Where they last were in the part of the wall with this place, or null.</param>
    public Browse(Shelf shelf, Place from, Func<Place, Place?>? been = null)
    {
        (_shelf, From, _been) = (shelf, from, been);
        Tabs = Consoles(shelf, from);
        Spell();
        // It begins at the consoles. The letters are one press below, and have buttons of their own on the shelf.
        Low = Tabs.All.Count < 2 && Letters is not null;
    }

    /// <summary>Where they were in the part that is chosen: now, or the last time.</summary>
    private Place? Stay => Together(Tabs.Now.First, From) ? From : _been?.Invoke(Tabs.Now.First);

    /// <summary>The letters of the console that is chosen. Begins at the one they were at, and at a console they have not been to in the middle, so that both ends are as near.</summary>
    private void Spell()
    {
        var first = Tabs.Now.First;
        var letters = _shelf.Letters(first);
        var at = Stay is { } stay ? letters.FindIndex(l => l.Key == stay.Game.Letter) : Shelf.Middle(letters);
        Letters = letters.Count < 2 ? null : Lay(letters.Select(l => (l.Key.ToString(), (Badge?)null, l.First(), l.Count())), false, Math.Max(0, at));
    }

    private static Line Lay(IEnumerable<(string Name, Badge? Badge, Place First, int Count)> all, bool counted, int at)
    {
        var (line, x) = (new List<Choice>(), 0f);
        foreach (var (name, badge, first, count) in all)
        {
            var wide = counted ? (float)Math.Ceiling(Math.Max(Word(name).Width, (badge?.Wide ?? 0) * Grown + Apart + Number(count).Width)) + 2 * Side : 54;
            line.Add(new(name, first, count, x, wide, badge));
            x += wide + Gap;
        }
        return new(line, at);
    }

    /// <summary>The game that the choice leads to: the first one, or the one they were at when it is among those.</summary>
    public Place Goal
    {
        get
        {
            var first = (Letters ?? Tabs).Now.First;
            return Stay is { } stay && (Letters is null || first.Game.Letter == stay.Game.Letter) ? stay : first;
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

    /// <summary>To the next console, or to the one before, and from the last one to the first.</summary>
    public bool Step(int by) => Choose(false, (Tabs.At + by + Tabs.All.Count) % Tabs.All.Count);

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

    /// <summary>The words of a line. The pictures of the consoles are on a sheet of their own, see <see cref="Icons"/>.</summary>
    public static Visual Paint(Line line, float high, bool counted, double unit) => Draw(unit, d =>
    {
        foreach (var c in line.All)
        {
            var t = Word(c.Name);
            if (!counted) { d.DrawText(t, new Point(c.X + (c.Wide - t.Width) / 2, (high - t.Height) / 2)); continue; }
            var n = Number(c.Count);
            d.DrawText(n, new Point(c.X + c.IconAt + c.IconWide / 2 + Apart, IconRow - n.Height / 2));
            d.DrawText(t, new Point(c.X + (c.Wide - t.Width) / 2, Row - 1));
        }
    });

    /// <summary>All pictures beside each other, as large as the chosen one is seen.</summary>
    public static Visual Icons(Line line, double unit)
    {
        var v = Draw(unit * Grown, d =>
        {
            for (var i = 0; i < line.All.Count; i++)
                if (line.All[i].Badge is { } b)
                {
                    var (x, y) = ((i + 0.5) * CellWide, CellHigh / 2.0);
                    // A soft shadow, so that it stands on something.
                    var dark = new RadialGradientBrush(Color.FromArgb(150, 0, 0, 0), Color.FromArgb(0, 0, 0, 0));
                    d.DrawEllipse(dark, null, new Point(x, y + b.High / 2 - 2), b.Wide * 0.56, 9);
                    d.DrawImage(b.Picture, new Rect(x - b.Wide / 2, y - b.High / 2, b.Wide, b.High));
                }
        });
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        return v;
    }
    public static Size IconsSize(Line line) => new(line.All.Count * CellWide * Grown, CellHigh * Grown);

    private const string HintText = "Jump to";
    public static readonly float HintWide = (float)Math.Ceiling(Ink.Text(HintText, 20, Bright).Width) + 76;
    /// <summary>Says that there is something above the shelves.</summary>
    public static Visual Hint(double unit) => Draw(unit, d =>
    {
        d.DrawRoundedRectangle(Pieces.Solid(Color.FromRgb(0x0A, 0x0B, 0x10), 0.74), new Pen(Pieces.Solid(Colors.White, 0.20), 1.5), new Rect(1, 1, HintWide - 2, HintHigh - 2), HintHigh / 2 - 1, HintHigh / 2 - 1);
        var pen = new Pen(Bright, 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        d.DrawLine(pen, new Point(24, 28), new Point(32, 20));
        d.DrawLine(pen, new Point(32, 20), new Point(40, 28));
        var t = Ink.Text(HintText, 20, Bright);
        d.DrawText(t, new Point(54, (HintHigh - t.Height) / 2));
    });

    internal static DrawingVisual Draw(double unit, Action<DrawingContext> draw)
    {
        var v = new DrawingVisual();
        using var d = v.RenderOpen();
        d.PushTransform(new ScaleTransform(unit, unit));
        draw(d);
        return v;
    }
}
