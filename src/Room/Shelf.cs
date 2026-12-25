using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>What a part of the wall is for.</summary>
internal enum Section
{
    /// <summary>All games of a console.</summary>
    Console,
    /// <summary>What was played lately, and what is liked best. Their games are out beside their boxes. Each of them has its place among the others too.</summary>
    Lately, Favourites,
}

/// <summary>The place of one game on the wall.</summary>
internal sealed class Place(Game game, Kit kit, int index, Section section)
{
    public Game Game => game;
    public Kit Kit => kit;
    /// <summary>Its number among all places, in the order of the wall.</summary>
    public int Index => index;
    public Section Section => section;
    public bool Prized => section != Section.Console;
    public int Bay, Row, Column;
    /// <summary>The middle of its box while it stands there.</summary>
    public Vector3 At;
    /// <summary>Its cover is to the front, and it leans back a little.</summary>
    public Pose Home => new(At, Pose.Turned(-Lean, 0));
    public const float Lean = 6;
    /// <summary>How much of its cartridge or disc is seen beside the box, on the shelves where that is out.</summary>
    public float Beside;
    /// <summary>It has a star.</summary>
    public bool Starred;
}

internal sealed record Bay(Section Section, float X, int Rows, float Pitch, List<Place>[] Lines)
{
    /// <summary>What the plate above it says.</summary>
    public string Name { get; init; } = "";
    public int Columns { get; init; }
    /// <summary>The middle of a place, whether a game stands there or not.</summary>
    public float Middle(int column) => X + (column + 0.5f) * Plan.BayStep / Columns;
    /// <summary>The top of the board that a line stands on.</summary>
    public float Floor(int row) => Plan.ShelfHigh - (row + 1) * Pitch;
}

/// <summary>
/// A wall of all games with their covers to the front: what was played lately and the favourites next to the table, then one part after the other
/// for each console, in the order of the alphabet, line by line within a part. Never changes, so that any thread can look at it. When games come or
/// go, there is a new one.
/// </summary>
internal sealed class Shelf
{
    public IReadOnlyList<Place> Places { get; }
    public IReadOnlyList<Bay> Bays { get; }
    /// <summary>Between two boxes, and above one: the light is there.</summary>
    private const float Gap = 0.020f, Air = 0.056f;
    /// <summary>How many games are among those that were played lately.</summary>
    public const int Recent = 9;

    /// <summary>How many boards a part has for this console, and for what was played lately.</summary>
    public static int RowsFor(Kit kit) => (int)((Plan.ShelfHigh - Plan.ShelfLow) / (kit.Box.Y + Air));
    public const int RowsLately = 5;

    /// <summary>What it is laid out for. Null for a bookcase.</summary>
    public Showcase? Showcase { get; }

    /// <param name="showcase">For a look that gives each game a place of its own, which takes more room.</param>
    public Shelf(IEnumerable<Game> games, IEnumerable<Game>? lately = null, IEnumerable<Game>? favourites = null, Showcase? showcase = null)
    {
        Showcase = showcase;
        var (places, bays) = (new List<Place>(), new List<Bay>());
        var x = Plan.ShelfX;
        var stars = (favourites ?? []).Where(g => Kit.All.ContainsKey(g.Console.Id)).ToList();
        var starred = stars.Select(g => g.Id).ToHashSet();

        // One part after the other for these games, until all have a place.
        void Fill(Section section, string name, List<Game> all, int columns, int rows)
        {
            // All parts are about as high as each other.
            var pitch = (Plan.ShelfHigh - Plan.ShelfLow) / rows;
            var step = (Plan.BayWide - 0.012f) / columns;
            for (var from = 0; from < all.Count; from += rows * columns)
            {
                var here = all.Skip(from).Take(rows * columns).ToList();
                var needed = (here.Count + columns - 1) / columns;
                // A few games stand where they are easy to see, and not up at the ceiling.
                var top = needed >= rows - 1 ? 0 : Math.Clamp((int)((Plan.ShelfHigh - 0.94f) / pitch) - (needed - 1) / 2, 0, rows - needed);
                var lines = Enumerable.Range(0, rows).Select(_ => new List<Place>()).ToArray();
                var bay = new Bay(section, x, rows, pitch, lines) { Columns = columns };
                for (var i = 0; i < here.Count; i++)
                {
                    var (row, column) = (top + i / columns, i % columns);
                    var kit = Kit.Of(here[i])!;
                    var beside = showcase is not null ? showcase.For(kit, section != Section.Console).Beside : section == Section.Console ? 0 : Math.Min(kit.MediaSize.X, step - kit.Box.X - 0.016f);
                    var lean = Place.Lean * MathF.PI / 180;
                    var p = new Place(here[i], kit, places.Count, section)
                    {
                        Bay = bays.Count, Row = row, Column = column, Beside = beside, Starred = starred.Contains(here[i].Id),
                        At = new((showcase is null ? x + Plan.BayPost + 0.006f + (column + 0.5f) * step : bay.Middle(column)) - beside / 2, bay.Floor(row) + kit.Box.Y / 2 * MathF.Cos(lean) + kit.Box.Z / 2 * MathF.Sin(lean) + 0.0004f, Plan.ShelfFront - 0.046f),
                    };
                    lines[row].Add(p);
                    places.Add(p);
                }
                var (a, b) = (here[0].Letter, here[^1].Letter);
                bays.Add(bay with { Name = name + (section != Section.Console || all.Count <= rows * columns ? "" : a == b ? $"  {a}" : $"  {a} – {b}") });
                x += Plan.BayStep;
            }
        }

        var prized = showcase?.For(Kit.All.Values.First(), true).Rows ?? RowsLately;
        Fill(Section.Lately, "Recently played", [.. (lately ?? []).Where(g => Kit.All.ContainsKey(g.Console.Id)).Take(Recent)], 3, prized);
        Fill(Section.Favourites, "Favourites", stars, 3, prized);
        foreach (var system in games.Where(g => Kit.All.ContainsKey(g.Console.Id)).GroupBy(g => g.Console).OrderBy(g => GameSystem.All.ToList().IndexOf(g.Key)))
        {
            var kit = Kit.All[system.Key.Id];
            Fill(Section.Console, system.Key.Name, system.ToList(), showcase?.For(kit, false).Columns ?? (int)((Plan.BayWide - 0.012f) / (kit.Box.X + Gap)), showcase?.For(kit, false).Rows ?? RowsFor(kit));
        }
        (Places, Bays) = (places, bays);
    }

    /// <summary>The games of the console that a place belongs to, letter by letter. None for the parts that are not in the order of the alphabet.</summary>
    public List<IGrouping<char, Place>> Letters(Place at) => at.Prized ? [] : [.. Places.Where(p => !p.Prized && p.Kit.Machine == at.Kit.Machine).GroupBy(p => p.Game.Letter)];
    /// <summary>Which of these letters is in the middle: M when there are all.</summary>
    public static int Middle(List<IGrouping<char, Place>> letters) => (letters.Count - 1) / 2;

    /// <summary>The place of a game: in the same section as it was, or else among those of its console.</summary>
    public Place? Find(string? id, Section section = Section.Console) => id is null ? null
        : Places.FirstOrDefault(p => p.Game.Id == id && p.Section == section) ?? Places.LastOrDefault(p => p.Game.Id == id);

    /// <summary>Where to look after something changed: at the same game, or at what stands in its place when it is no favourite any more.</summary>
    public Place? Again(Place was)
    {
        var same = Find(was.Game.Id, was.Section);
        if (same?.Section == was.Section || !was.Prized) return same;
        return Places.Where(p => p.Section == was.Section).MinBy(p => Math.Abs(p.Index - was.Index)) ?? same;
    }

    /// <summary>The game next to this one in some direction, or the same when there is none.</summary>
    public Place Next(Place from, Nav way)
    {
        var bay = Bays[from.Bay];
        var line = bay.Lines[from.Row];
        bool Same(int a, int b) => Places[a].Section == Places[b].Section && (Places[a].Prized || Places[a].Kit.Machine == Places[b].Kit.Machine && Places[a].Game.Letter == Places[b].Game.Letter);
        switch (way)
        {
            case Nav.Left when from.Column > 0: return line[from.Column - 1];
            case Nav.Right when from.Column < line.Count - 1: return line[from.Column + 1];
            case Nav.Left or Nav.Right:
                var next = from.Bay + (way == Nav.Left ? -1 : 1);
                if (next < 0 || next >= Bays.Count) return from;
                var near = Bays[next].Lines.Where(l => l.Count > 0).MinBy(l => Math.Abs(l[0].At.Y - from.At.Y))!;
                return way == Nav.Left ? near[^1] : near[0];
            case Nav.Up or Nav.Down:
                for (var r = from.Row + (way == Nav.Up ? -1 : 1); r >= 0 && r < bay.Rows; r += way == Nav.Up ? -1 : 1)
                    if (bay.Lines[r].Count > 0) return bay.Lines[r].MinBy(p => Math.Abs(p.At.X - from.At.X))!;
                return from;
            // To the next letter, and from the last one to the next console.
            case Nav.PageDown:
                for (var i = from.Index + 1; i < Places.Count; i++) if (!Same(i, from.Index)) return Places[i];
                return Places[^1];
            case Nav.PageUp:
                var at = from.Index;
                if (at > 0 && !Same(at, at - 1)) at--;
                while (at > 0 && Same(at, at - 1)) at--;
                return Places[at];
            default: return from;
        }
    }
}
