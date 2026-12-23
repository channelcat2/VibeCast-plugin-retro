using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>Where something is and how it is turned.</summary>
internal readonly record struct Pose(Vector3 At, Quaternion Turn)
{
    public Pose(float x, float y, float z, float pitch = 0, float yaw = 0, float roll = 0) : this(new(x, y, z), Turned(pitch, yaw, roll)) { }
    /// <summary>In degrees: first rolled, then tilted about x, then turned about y.</summary>
    public static Quaternion Turned(float pitch, float yaw, float roll = 0) => Quaternion.CreateFromYawPitchRoll(yaw * MathF.PI / 180, pitch * MathF.PI / 180, roll * MathF.PI / 180);

    public Matrix4x4 Matrix => Matrix4x4.CreateFromQuaternion(Turn) * Matrix4x4.CreateTranslation(At);
    /// <summary>This, seen from inside of something that is itself somewhere.</summary>
    public Pose In(Pose outer) => new(outer.At + Vector3.Transform(At, outer.Turn), Quaternion.Normalize(outer.Turn * Turn));
    public static Pose Between(Pose a, Pose b, float t) => new(Vector3.Lerp(a.At, b.At, t), Quaternion.Slerp(a.Turn, b.Turn, t));
}

internal static class Ease
{
    public static float Clamp(float t) => Math.Clamp(t, 0, 1);
    /// <summary>0 before the first time and 1 after the second.</summary>
    public static float Part(float t, float from, float to) => Clamp((t - from) / (to - from));
    public static float Soft(float t) { t = Clamp(t); return t * t * t * (t * (t * 6 - 15) + 10); }
    public static float Soft(float t, float from, float to) => Soft(Part(t, from, to));
    public static float Out(float t) { t = 1 - Clamp(t); return 1 - t * t * t; }
    public static float Mix(float a, float b, float t) => a + (b - a) * t;
}

/// <summary>
/// A way through poses, each at its time. It goes through them without stopping, except where a pose is held. A value for any time, so that it can
/// be run backwards as well.
/// </summary>
internal sealed class Way
{
    private readonly List<(float Time, Pose Pose, bool Held)> _keys = [];
    public Way Key(float time, Pose p, bool held = false) { _keys.Add((time, p, held)); return this; }

    public Pose this[float t]
    {
        get
        {
            var last = _keys.Count - 1;
            if (t <= _keys[0].Time) return _keys[0].Pose;
            if (t >= _keys[last].Time) return _keys[last].Pose;
            var i = 0;
            while (_keys[i + 1].Time < t) i++;
            var (a, b) = (_keys[i], _keys[i + 1]);
            var span = b.Time - a.Time;
            var u = (t - a.Time) / span;
            // The speed at a pose: along the line from the one before to the one after, but never where it stands still.
            Vector3 Speed(int k) => k == 0 || k == last || _keys[k].Held ? Vector3.Zero : (_keys[k + 1].Pose.At - _keys[k - 1].Pose.At) / (_keys[k + 1].Time - _keys[k - 1].Time);
            var (u2, u3) = (u * u, u * u * u);
            var at = a.Pose.At * (2 * u3 - 3 * u2 + 1) + Speed(i) * span * (u3 - 2 * u2 + u) + b.Pose.At * (3 * u2 - 2 * u3) + Speed(i + 1) * span * (u3 - u2);
            // Turning starts and ends softly where it is held, and goes on evenly in between.
            var (s0, s1) = (i == 0 || a.Held ? 0f : 1f, i + 1 == last || b.Held ? 0f : 1f);
            var turn = s0 * (u3 - 2 * u2 + u) + (3 * u2 - 2 * u3) + s1 * (u3 - u2);
            return new(at, Quaternion.Normalize(Quaternion.Slerp(a.Pose.Turn, b.Pose.Turn, turn)));
        }
    }
}

/// <summary>Follows a value as a weight on a spring that just doesn't swing.</summary>
internal struct Spring
{
    public float Now, Speed;
    public void Step(float to, float soft, float seconds)
    {
        var (w, off) = (1 / soft, Now - to);
        var (k, fall) = (Speed + w * off, MathF.Exp(-w * seconds));
        Now = to + (off + k * seconds) * fall;
        Speed = (Speed - w * k * seconds) * fall;
        // Large numbers such as 180 degrees have coarser steps, and would never get there.
        var size = Math.Max(1, Math.Abs(to) / 40);
        if (Math.Abs(Now - to) < 1e-5f * size && Math.Abs(Speed) < 1e-4f * size) (Now, Speed) = (to, 0);
    }
    public void Jump(float to) => (Now, Speed) = (to, 0);
    public readonly bool Rests(float to) => Now == to && Speed == 0;
}
