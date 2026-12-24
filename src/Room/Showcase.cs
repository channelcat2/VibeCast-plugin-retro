using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>Something of the place that a game has, seen from the middle of its foot.</summary>
/// <param name="Always">Also where no game stands: a piece of a wall.</param>
/// <param name="Only">Not at all of them, but at every third, so that they are not all the same. -1 is at all.</param>
/// <param name="Soft">Only light or air: a game may go through it.</param>
internal sealed record Holder(Mesh Shape, Matrix4x4 At, Vector3 Tint = default, bool Always = false, int Only = -1, bool Soft = false);

/// <summary>
/// How a look shows its games when they don't stand on boards: each in a place of its own, such as a bubble or a niche. The place stays where it is
/// when its game comes out. None of it ever moves.
/// </summary>
internal sealed class Showcase
{
    /// <summary>How much of the wall one game takes with all that is around it, for the size of its box.</summary>
    public required Func<Vector3, Vector2> Takes { get; init; }
    /// <summary>What is around a game: for its size, together with what is seen beside it, and how far it is to the next one, across and down. The same mesh for several is made only once.</summary>
    public required Func<Vector3, Vector2, List<Holder>> Around { get; init; }
    /// <summary>How one stands other than straight in its line: for its number, its row and column, and how many rows there are.</summary>
    public Func<int, int, int, int, Pose>? Stands { get; init; }
    /// <summary>Where the star of a favourite is, and how far the sign of a part is from where it is on a bookcase.</summary>
    public required Func<Vector3, Vector3> Star { get; init; }
    public Vector3 Sign { get; init; }

    private const float High = Plan.ShelfHigh - Plan.ShelfLow;
    private int? _least;
    /// <summary>How many there are side by side and in a column for this console, and how much is seen of the cartridge beside the box.</summary>
    public (int Columns, int Rows, float Beside) For(Kit kit, bool prized)
    {
        var t = Takes(kit.Box);
        if (!prized) return ((int)(Plan.BayStep / t.X), (int)(High / t.Y), 0);
        // Boxes of all sizes come together there.
        return (3, _least ??= Kit.All.Values.Min(k => (int)(High / Takes(k.Box).Y)), Math.Max(0, Math.Min(kit.MediaSize.X, Plan.BayStep / 3 - t.X)));
    }
    public Vector3 Size(Kit kit, bool prized) => kit.Box with { X = kit.Box.X + For(kit, prized).Beside };
    public List<Holder> Of(Kit kit, bool prized)
    {
        var (columns, rows, _) = For(kit, prized);
        return Around(Size(kit, prized), new(Plan.BayStep / columns, High / rows));
    }
}
