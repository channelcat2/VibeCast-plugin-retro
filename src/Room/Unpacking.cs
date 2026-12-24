using System.Numerics;

namespace VibeCast.Retro.Room;

// The game out of its box, on its way into the console. As somebody would do it: the box is turned around on its way and laid on the table beside the
// console, so that what it opens at looks there. The game slides straight out of it, is picked up and goes on in the same direction. The box stays as it is,
// open, until the game comes back.
internal sealed partial class World
{
    /// <summary>The far end of the box touches the table first, and then the end that opens falls down on it.</summary>
    internal const float Touches = 0.62f, Lies = 0.76f;
    /// <summary>What floated beside the box is behind it now, where nobody sees it, and goes on inside.</summary>
    internal const float Tucked = 0.20f;

    /// <summary>A case that is opened before a machine without a table is held in the hands.</summary>
    private static bool InHands(Kit k) => k.Stands;

    /// <summary>How its box lies there: the cover up, and what it opens at to the console. A case has its hinge at the back, so that nothing of it is in the way.</summary>
    internal static Pose Laid(Kit k)
    {
        if (InHands(k)) return new(0.300f, 0.800f, 0.330f, -38, -14);
        var (yaw, wide) = k.Style switch { BoxStyle.End => (-166f, k.Box.X), BoxStyle.Top => (104f, k.Box.Y), _ => (-80f, k.Box.Y) };
        // Farther to the right than the controllers, whatever comes out of it.
        return new((k.Kind == BoxKind.Case ? 0.415f : 0.500f) + wide / 2, Plan.TableY + k.Box.Z / 2 + 0.0004f, k.Kind == BoxKind.Case ? -0.035f : -0.060f, -90, yaw);
    }

    /// <summary>How the game lies in it: as it can be read by whoever stands before the table.</summary>
    internal static Pose Lying(Kit k)
    {
        if (InHands(k)) return k.Kept;
        var turned = k.Style switch { BoxStyle.End => 180, BoxStyle.Top => k.Handy ? -90 : 0, _ => k.Sideways ? 0 : 90 };
        var at = k.Kept.At;
        if (k.Style == BoxStyle.Top && k.Handy) at.Y = -k.Box.Y / 2 + k.MediaSize.X / 2 + 0.004f;
        return new(at, Quaternion.Normalize(k.Kept.Turn * Pose.Turned(0, 0, turned)));
    }

    /// <summary>The same when it has just left the box, still straight before it.</summary>
    internal static Pose Freely(Kit k)
    {
        var p = Lying(k);
        const float air = 0.006f;
        return k.Style switch
        {
            BoxStyle.End => p with { At = p.At with { X = (k.Box.X + k.MediaSize.X) / 2 + air } },
            BoxStyle.Top => p with { At = p.At with { Y = (k.Box.Y + (k.Handy ? k.MediaSize.X : k.MediaSize.Y)) / 2 + air } },
            _ => p with { At = p.At + new Vector3(0, 0, k.Box.Z + (InHands(k) ? 0.075f : 0.020f)) },
        };
    }

    /// <summary>On its way it is lifted over the edge of the table, also from the lowest line of the shelf. The camera comes along.</summary>
    private const float Across = 0.40f;
    private static Pose Above(Kit k) => InHands(k) ? new(0.56f, 0.86f, 0.36f) : new(0.80f, 0.80f, 0.16f);

    /// <summary>From one turn to another by way of a third, evenly bent.</summary>
    private static Quaternion Round(Quaternion a, Quaternion by, Quaternion b, float u) => Quaternion.Normalize(Quaternion.Slerp(Quaternion.Slerp(a, by, u), Quaternion.Slerp(by, b, u), u));

    /// <summary>The box on its way from the shelf onto the table.</summary>
    private Pose BoxWay(Place p, float t)
    {
        var (k, from) = (p.Kit, Leaned(p, _out.TryGetValue(p, out var s) ? Math.Min(1, s.Now) : 1));
        var to = Laid(k);
        var at = new Way().Key(0, from).Key(Across, Above(k)).Key(Lies - 0.06f, to)[t].At;
        var by = k.Style switch { BoxStyle.End => Pose.Turned(-34, -88), BoxStyle.Top => Pose.Turned(-38, 48), _ => Pose.Turned(-40, InHands(k) ? -10 : -34) };
        var pose = new Pose(at, Round(from.Turn, by, to.Turn, Ease.Soft(t, 0.12f, Lies - 0.06f)));
        // Out of the way when it is empty, for there is nothing to lay it on.
        if (InHands(k)) return pose with { At = pose.At - new Vector3(0, 0.55f, 0) * Ease.Soft(t, Out + 0.06f, Out + 0.60f) };
        // It is laid down with one end first. The other one falls, and is there with all its speed.
        var fall = Ease.Part(t, Touches, Lies);
        var tilt = 0.13f * Ease.Soft(t, 0.30f, 0.58f) * (1 - fall * fall);
        var end = new Vector3(k.Kind == BoxKind.Case ? k.Box.Y / 2 : (k.Style == BoxStyle.End ? k.Box.X : k.Box.Y) / 2, -k.Box.Z / 2, 0);
        var up = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -tilt);
        pose = pose with { At = pose.At + new Vector3(0, 0.0012f * (1 - fall * fall), 0) };
        return new(pose.At + end - Vector3.Transform(end, up), Quaternion.Normalize(up * pose.Turn));
    }

    /// <summary>How far it is open. The flap of cardboard lies on the table then, and no lower.</summary>
    internal static float Lid(Kit k, float t) => Ease.Soft(t, OpenBox, TakeOut + 0.02f) * (k.Kind == BoxKind.Carton ? 0.80f : 1);

    /// <summary>Where a box is opened: the flap of cardboard, or the middle of the cover, wherever that is by now.</summary>
    internal Vector3 Opening(Place p)
    {
        var (k, box) = (p.Kit, Box(p));
        var (s, c) = MathF.SinCos(2.30f * (T > 0 ? Lid(k, T) : 0));
        var at = k.Style switch
        {
            BoxStyle.End => new Vector3(k.Box.X / 2, 0, 0), BoxStyle.Top => new(0, k.Box.Y / 2, 0),
            _ => new((c - 1) * k.Box.X / 2, 0, s * k.Box.X / 2),
        };
        return box.At + Vector3.Transform(at, box.Turn);
    }

    /// <summary>The game from its place in the box to where it is right before the console, or before the mouth.</summary>
    private Pose Unpacked(Place p, float t, Pose to, float till)
    {
        var k = p.Kit;
        var (kept, free) = (Lying(k), Freely(k));
        if (t <= TakeOut) return kept.In(BoxWay(p, t));
        var box = Laid(k);
        // Slowly at first, for it sticks a little, and then it keeps the speed it has.
        static float Slid(float u) => u * u * (1.6f - 0.6f * u);
        if (t <= Out) return (kept with { At = Vector3.Lerp(kept.At, free.At, Slid(Ease.Part(t, TakeOut, Out))) }).In(box);
        var from = free.In(box);
        var span = till - Out;
        var speed = (from.At - kept.In(box).At) * (1.4f / (Out - TakeOut)) * span;
        var u = Ease.Part(t, Out, till);
        var (u2, u3) = (u * u, u * u * u);
        var at = from.At * (2 * u3 - 3 * u2 + 1) + speed * (u3 - 2 * u2 + u) + to.At * (3 * u2 - 2 * u3);
        // Lifted over the edge of the console, and not along through it.
        at += (Blow ? new(0, 0.050f, 0) : k.Lift) * (16 * u2 * (1 - u) * (1 - u));
        // Those that go in with their label away are turned in the hand, and it is seen before.
        var by = k.Handy ? Pose.Turned(-12, 24) : Quaternion.Slerp(from.Turn, to.Turn, 0.5f);
        return new(at, Round(from.Turn, by, to.Turn, Ease.Soft(u)));
    }

    /// <summary>Where the camera is and looks while that happens: the table from above, with the box, the console and the way between them.</summary>
    private static (Vector3 At, Vector3 To) Seen(Kit k) => InHands(k) ? (new(0.215f, 0.985f, 1.02f), new(0.115f, 0.745f, -0.05f)) : (new(0.440f, 0.970f, 0.480f), new(0.430f, 0.545f, -0.060f));
}
