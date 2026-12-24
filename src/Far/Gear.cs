using VibeCast.Retro.Room;

namespace VibeCast.Retro.Far;

/// <summary>Where a console stands on the screen, in pixels.</summary>
/// <param name="X">Its middle, from the left edge.</param>
/// <param name="Up">Its foot, from the lower edge.</param>
/// <param name="Size">How wide it is at most.</param>
internal readonly record struct Spot(float X, float Up, float Size);

/// <summary>A console as it is at one moment.</summary>
/// <param name="Yaw">How far it has turned around itself, and <paramref name="Roll"/> how far it has tumbled, in radians.</param>
/// <param name="Tall">1 as it is, less when it is squeezed, more when it is stretched. Its width does the opposite.</param>
/// <param name="Lands">It has come down, or was never up, so it goes along with whoever it stands beside.</param>
internal readonly record struct GearPose(string Console, float X, float Up, float Size, float Yaw = 0, float Roll = 0, float Tall = 1, bool Lands = false);

/// <summary>
/// The console of a shared game, which stands beside the character of whoever runs the game, and how it got there. Made by the page and read by the
/// thread that draws. It never changes: another way is another one of these.
/// </summary>
/// <param name="Owner">The person it stands beside.</param>
/// <param name="From">Where it was before. Null when it falls from above.</param>
/// <param name="Before">The console that was there before, which jumps away first. Null when it is the same.</param>
/// <param name="Since">When that began, by <see cref="Entrance.Now"/>.</param>
internal sealed record Gear(string Console, string Owner, Spot At, Spot? From, string? Before, double Since)
{
    /// <summary>When it began, for one that has been there all along.</summary>
    public const double Long = -1e6;
    private const double Crouch = 0.24, Fly = 0.66, Fall = 0.34, Settle = 0.8, Off = 0.62;
    private double Takes => (Before is not null ? Off : 0) + (From is not null && Before is null ? Crouch + Fly : Fall) + Settle;
    public bool Moving(double now) => now - Since < Takes;

    /// <summary>It has come down where it belongs, and hops no more.</summary>
    public bool Stands(double now) => now - Since >= Takes - Settle + 0.4;

    public GearPose Now(double now)
    {
        var t = Math.Max(0, now - Since);
        if (Before is { } old)
        {
            if (t < Off) return Leaves(old, From ?? At, t);
            return Falls(t - Off);
        }
        return From is { } from ? Thrown(from, t) : Falls(t);
    }

    /// <summary>The old one jumps up and is gone below the edge.</summary>
    private static GearPose Leaves(string old, Spot at, double t)
    {
        const double low = 0.16;
        if (t < low) return new(old, at.X, at.Up, at.Size, Tall: Squeezed(t / low), Lands: true);
        var u = (float)((t - low) / (Off - low));
        var gone = at.Up + 1.6f * at.Size; // So far it has to go to be out of sight.
        return new(old, at.X, at.Up + 2.6f * at.Size * u - (gone + 2.6f * at.Size) * u * u, at.Size, 0, 1.6f * u, 1.06f);
    }

    private GearPose Falls(double t)
    {
        if (t >= Fall) return Landed(Console, At, t - Fall);
        var u = (float)(t / Fall);
        return new(Console, At.X, At.Up + (1 - u * u) * (At.Up + 5 * At.Size), At.Size, 0, 0.35f * (1 - u), 1.10f);
    }

    private GearPose Thrown(Spot from, double t)
    {
        if (t < Crouch) return new(Console, from.X, from.Up, from.Size, Tall: Squeezed(t / Crouch), Lands: true);
        if (t >= Crouch + Fly) return Landed(Console, At, t - Crouch - Fly);
        var u = (float)((t - Crouch) / Fly);
        var far = At.X - from.X;
        // Only as high as the way is long, so that a step to the side stays one.
        var high = Math.Min(3.2f * At.Size, 0.4f * At.Size + 0.25f * Math.Abs(far));
        var turns = Math.Abs(far) > 3 * At.Size ? -Math.Sign(far) * MathF.Tau : 0;
        return new(Console, from.X + far * u, from.Up + (At.Up - from.Up) * u + 4 * u * (1 - u) * high, from.Size + (At.Size - from.Size) * u, 0, turns * Soft(u), 1.06f);
    }

    /// <summary>Goes down before it jumps, and stretches as it does.</summary>
    internal static float Squeezed(double u) => (float)(1 - 0.30 * Math.Sin(Math.PI * Math.Min(1, u * 1.25)) + (u > 0.8 ? 0.10 * (u - 0.8) / 0.2 : 0));
    internal static float Soft(float u) { u = Math.Clamp(u, 0, 1); return u * u * (3 - 2 * u); }

    /// <summary>It comes down with a bump, hops once more, and wobbles until it stands.</summary>
    internal static GearPose Landed(string console, Spot at, double t)
    {
        const double first = 0.13, hop = 0.24;
        var up = t > first && t < first + hop ? (float)(4 * (t - first) / hop * (1 - (t - first) / hop)) * 0.16f * at.Size : 0;
        double Bump(double since, double much) => since < 0 ? 0 : much * Math.Exp(-9 * since) * Math.Cos(24 * since);
        var roll = t < first ? 0 : 0.10 * Math.Exp(-6 * (t - first)) * Math.Sin(22 * (t - first));
        return new(console, at.X, at.Up + up, at.Size, 0, (float)roll, (float)(1 - (t < first + hop ? Bump(t, 0.34) : 0) - Bump(t - first - hop, 0.14)), true);
    }

    /// <summary>
    /// How it goes over in the large picture of a <see cref="Passing"/>: it is thrown, tumbles in the air for as long as the game is on its way, and
    /// comes down when that is there.
    /// </summary>
    /// <param name="high">How high it goes.</param>
    public static GearPose Over(Passing p, Spot from, Spot to, float high, double now)
    {
        const double leaves = Passing.Away, catching = Passing.Catch;
        var t = now - p.Since;
        if (t < leaves) return new(p.Console, from.X, from.Up, from.Size, Tall: t < leaves - Crouch ? 1 : Squeezed((t - leaves + Crouch) / Crouch), Lands: true);
        static double Way(double v) => 0.60 * (1 - Math.Exp(-3.4 * v));
        const double speed = 5.4; // Radians each second.
        var side = to.X > from.X ? -1 : 1;
        double u, roll, floats;
        var fall = now - p.Landing;
        if (fall < 0) (u, roll, floats) = (Way(t - leaves), speed * (t - leaves), 1);
        else
        {
            if (fall >= catching) return Landed(p.Console, to, fall - catching);
            var (w, v) = (fall / catching, p.Landing - p.Since - leaves);
            var (before, turned) = (Way(v), speed * v);
            // It is the right way up again when it comes down, and never turns back for that.
            var whole = Math.Ceiling((turned + 0.6) / Math.Tau) * Math.Tau;
            (u, roll, floats) = (before + (1 - before) * Math.Pow(w, 1.5), turned + (whole - turned) * w, 1 - w);
        }
        var x = from.X + (to.X - from.X) * (float)u;
        var bob = (float)(Math.Sin((t - leaves) * 3.1) * 0.06 * floats * Math.Min(1, (t - leaves) / 0.5));
        return new(p.Console, x, from.Up + (to.Up - from.Up) * (float)u + 4 * (float)(u * (1 - u)) * high + bob * to.Size, to.Size * (1 + 1.4f * (float)(u * (1 - u))), (float)(0.5 * Math.Sin((t - leaves) * 2.3) * floats), side * (float)roll, 1.04f);
    }
}
