using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>The place of one game on the shelf.</summary>
internal sealed class Place(Game game, Kit kit, int index)
{
    public Game Game => game;
    public Kit Kit => kit;
    /// <summary>Its number among all places, in the order of the shelf.</summary>
    public int Index => index;
    public int Bay, Row, Column;
    /// <summary>The middle of its box while it stands there.</summary>
    public Vector3 At;
    /// <summary>In its place its spine is to the front.</summary>
    public Pose Home => new(At, Pose.Turned(0, 90));
}

internal sealed record Bay(Kit Kit, float X, int Rows, float Pitch, List<Place>[] Lines)
{
    /// <summary>What the plate above it says.</summary>
    public string Name { get; init; } = "";
    public bool First { get; init; }
}

/// <summary>
/// All games side by side: one part after the other for each console, in the order of the alphabet, line by line within a part. Never changes, so
/// that any thread can look at it. When games come or go, there is a new one.
/// </summary>
internal sealed class Shelf
{
    public IReadOnlyList<Place> Places { get; }
    public IReadOnlyList<Bay> Bays { get; }

    public Shelf(IEnumerable<Game> games)
    {
        var (places, bays) = (new List<Place>(), new List<Bay>());
        var x = Plan.ShelfX;
        foreach (var system in games.Where(g => Kit.All.ContainsKey(g.Console.Id)).GroupBy(g => g.Console).OrderBy(g => GameSystem.All.ToList().IndexOf(g.Key)))
        {
            var kit = Kit.All[system.Key.Id];
            var all = system.ToList();
            var rows = (int)((Plan.ShelfHigh - Plan.ShelfLow) / kit.Pitch);
            var step = kit.Box.Z + 0.0014f;
            var columns = (int)((Plan.BayWide - 0.008f) / step);
            // Pitch so that all parts are about as high as each other.
            var pitch = (Plan.ShelfHigh - Plan.ShelfLow) / rows;
            for (var from = 0; from < all.Count; from += rows * columns)
            {
                var here = all.Skip(from).Take(rows * columns).ToList();
                var needed = (here.Count + columns - 1) / columns;
                // A few games stand where they are easy to see, and not up at the ceiling.
                var top = needed >= rows - 1 ? 0 : Math.Clamp((int)((Plan.ShelfHigh - 0.94f) / pitch) - (needed - 1) / 2, 0, rows - needed);
                var lines = Enumerable.Range(0, rows).Select(_ => new List<Place>()).ToArray();
                for (var i = 0; i < here.Count; i++)
                {
                    var (row, column) = (top + i / columns, i % columns);
                    var p = new Place(here[i], kit, places.Count)
                    {
                        Bay = bays.Count, Row = row, Column = column,
                        At = new(x + Plan.BayPost + 0.005f + (column + 0.5f) * step, Plan.ShelfHigh - (row + 1) * pitch + kit.Box.Y / 2 + 0.0004f, Plan.ShelfFront - kit.Box.X / 2 - 0.006f),
                    };
                    lines[row].Add(p);
                    places.Add(p);
                }
                var (a, b) = (here[0].Letter, here[^1].Letter);
                bays.Add(new(kit, x, rows, pitch, lines) { Name = system.Key.Name + (from == 0 && all.Count <= rows * columns ? "" : a == b ? $"  {a}" : $"  {a} – {b}"), First = from == 0 });
                x += Plan.BayStep;
            }
        }
        (Places, Bays) = (places, bays);
    }

    public float End => Bays.Count == 0 ? Plan.ShelfX : Bays[^1].X + Plan.BayStep;

    /// <summary>The game next to this one in some direction, or the same when there is none.</summary>
    public Place Next(Place from, Nav way)
    {
        var bay = Bays[from.Bay];
        var line = bay.Lines[from.Row];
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
                for (var i = from.Index + 1; i < Places.Count; i++) if (Places[i].Kit != from.Kit || Places[i].Game.Letter != from.Game.Letter) return Places[i];
                return Places[^1];
            case Nav.PageUp:
                var at = from.Index;
                bool Same(int a, int b) => Places[a].Kit == Places[b].Kit && Places[a].Game.Letter == Places[b].Game.Letter;
                if (at > 0 && !Same(at, at - 1)) at--;
                while (at > 0 && Same(at, at - 1)) at--;
                return Places[at];
            default: return from;
        }
    }
}
