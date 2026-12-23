using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>
/// How the games of a look stand. In numbers they are always in lines on the parts of a straight bookcase, see <see cref="Shelf"/>. This says where
/// such a place really is. A shelf stands still in its room and whoever looks goes along it, or it is a tower that turns on its place before
/// somebody who stands still. Nothing else about it ever moves by itself.
/// </summary>
internal sealed record Rack
{
    /// <summary>For a tower: minus one divided by its radius. 0 is a straight shelf.</summary>
    public float Curl { get; init; }
    /// <summary>Each part of it is straight, and only the next one stands at an angle.</summary>
    public bool Sided { get; init; }
    /// <summary>It turns on its place, and neither the room nor the camera goes along.</summary>
    public bool Turns => Curl != 0;
    /// <summary>How each part of it leans, about the middle of its foot.</summary>
    public Func<int, Pose>? Leans { get; init; }

    public static readonly Rack Plain = new();

    /// <summary>The front of the shelf at x, for somebody who stands before the hub.</summary>
    public static Pose Bent(float x, float hub, float curl)
    {
        if (MathF.Abs(curl) < 1e-4f) return new(x, 0, Plan.ShelfFront);
        var a = curl * (x - hub);
        var (s, c) = MathF.SinCos(a);
        return new(new(hub + s / curl, 0, Plan.ShelfFront + (1 - c) / curl), Quaternion.CreateFromAxisAngle(Vector3.UnitY, -a));
    }

    /// <summary>A shape that lies along a bookcase, from x = 0, bent as the bookcase is. Its long pieces are cut up for that.</summary>
    public static Mesh Along(Mesh m, float curl) => MathF.Abs(curl) < 1e-4f ? m : m.Cut(0.12f).Bend(p => new Pose(0, p.Y, p.Z - Plan.ShelfFront).In(Bent(p.X, 0, curl)).At);
}
