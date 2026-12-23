using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>
/// How the games of a look stand, and how one goes along them. In numbers they are always in lines on the parts of a straight bookcase, see
/// <see cref="Shelf"/>. This says where such a place really is, seen by whoever stands before a point of it: the shelf may bend around them, turn
/// like a tower, roll like a wheel, or lie open like a row of records.
/// </summary>
internal sealed record Rack
{
    /// <summary>One divided by the radius of the bend. More than 0 bends it around whoever looks, less than 0 away from them, as a tower does.</summary>
    public float Curl { get; init; }
    /// <summary>Each part of it is straight, and only the next one stands at an angle.</summary>
    public bool Sided { get; init; }
    /// <summary>One divided by the radius of a wheel that lies across, with a line of games on each of its boards. It turns, and the eyes stay where they are.</summary>
    public float Roll { get; init; }
    /// <summary>One long line, of which the game in the middle is seen from the front and all others from the side.</summary>
    public bool Flow { get; init; }
    /// <summary>What each part of it does at a time, about a point in its middle.</summary>
    public Func<int, float, Pose>? Sways { get; init; }
    /// <summary>What each game does by itself at a time.</summary>
    public Func<int, float, Pose>? Hovers { get; init; }
    /// <summary>How high the point is about which a part of it sways.</summary>
    public float Hangs { get; init; } = Plan.ShelfHigh;

    public static readonly Rack Plain = new();
    /// <summary>How many games there are on a part, and between their middles.</summary>
    public const int Many = 4;
    public const float Step = (Plan.BayWide - 0.012f) / Many;

    /// <summary>The front of the shelf at x, for somebody who stands before the hub.</summary>
    public static Pose Bent(float x, float hub, float curl)
    {
        if (MathF.Abs(curl) < 1e-4f) return new(x, 0, Plan.ShelfFront);
        var a = curl * (x - hub);
        var (s, c) = MathF.SinCos(a);
        return new(new(hub + s / curl, 0, Plan.ShelfFront + (1 - c) / curl), Quaternion.CreateFromAxisAngle(Vector3.UnitY, -a));
    }

    /// <summary>A place in the open row that is this many games to the right of the one in the middle, seen from where it would be in a plain line.</summary>
    /// <param name="hub">How far away the middle is.</param>
    public static Pose Laid(float many, float hub)
    {
        var (first, side, rest) = (Ease.Soft(MathF.Min(1, MathF.Abs(many))), MathF.Sign(many), MathF.Max(0, MathF.Abs(many) - 1));
        return new(hub + side * (0.225f * MathF.Min(1, MathF.Abs(many)) + 0.080f * rest), 0, -0.13f * first, 0, -side * 63 * first);
    }

    /// <summary>A shape that lies along a bookcase, from x = 0, bent as the bookcase is. Its long pieces are cut up for that.</summary>
    public static Mesh Along(Mesh m, float curl) => MathF.Abs(curl) < 1e-4f ? m : m.Cut(0.12f).Bend(p => new Pose(0, p.Y, p.Z - Plan.ShelfFront).In(Bent(p.X, 0, curl)).At);
}
