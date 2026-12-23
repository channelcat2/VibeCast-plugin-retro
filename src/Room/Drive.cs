namespace VibeCast.Retro.Room;

/// <summary>
/// What turns inside a console: a disc with its motor, a floppy, a fan or a hard disk. It is heard starting, for as long as the console is on, and
/// stopping, always so softly that nobody notices it before it is gone. It has no clicks and no creaks: what looks for its place only hums for a moment.
/// </summary>
/// <param name="Turn">The motor when it is at its speed, in Hz.</param>
/// <param name="Rush">The middle of the air that the disc takes along.</param>
/// <param name="Air">How much of that there is.</param>
/// <param name="Up">Seconds until it is at its speed.</param>
/// <param name="Fan">How much a fan is heard. The first ones had none.</param>
/// <param name="Whine">A hard disk sings at this pitch. 0 for none.</param>
/// <param name="Seek">The pitch at which the laser or the head moves, and how often it does in ten seconds.</param>
internal sealed record Drive(float Turn, float Rush, float Air, float Up, float Fan, float Whine, (float Pitch, int Often) Seek)
{
    public static readonly Dictionary<string, Drive> All = new()
    {
        ["cd"] = new(142, 760, 0.30f, 0.9f, 0, 0, (310, 5)),
        ["mini"] = new(196, 1150, 0.26f, 0.6f, 0.10f, 0, (420, 4)),
        ["giga"] = new(178, 900, 0.36f, 0.8f, 0.20f, 0, (400, 7)), // It was known for being loud.
        ["dvd"] = new(172, 940, 0.34f, 0.8f, 0.12f, 0, (360, 5)),
        ["disk"] = new(150, 820, 0.26f, 0.8f, 0.24f, 890, (270, 6)), // A disc and a hard disk.
        ["slot"] = new(128, 700, 0.24f, 1.0f, 0.30f, 0, (290, 3)),
        ["pc"] = new(60, 420, 0.10f, 1.2f, 0.34f, 720, (190, 7)),
        ["floppy"] = new(88, 520, 0.16f, 0.4f, 0.03f, 0, (150, 8)),
    };

    public const float Seconds = 9, Over = 0.6f;
    private const float Tau = MathF.Tau;

    /// <summary>All of it, as strong as said at each time, and as fast.</summary>
    private void Into(Making m, Func<float, float> fast, Func<float, float> on, IEnumerable<(float At, float Long, float Up)> seeks)
    {
        // It is never quite round, so it comes and goes a little with each turn.
        m.Air(t => Rush * (0.30f + 0.70f * fast(t)), 1.6f, t => Air * on(t) * fast(t) * (0.92f + 0.08f * MathF.Sin(Tau * t * 7.3f * fast(t))));
        m.Hum(t => Turn * (0.18f + 0.82f * fast(t)), t => 0.020f * on(t) * (0.3f + 0.7f * fast(t)) * (0.90f + 0.10f * MathF.Sin(Tau * t * 3.1f)), 1, 0.45f, 0.22f, 0.10f);
        if (Fan > 0) { m.Air(t => 240 + 120 * fast(t), 0.8f, t => Fan * on(t) * fast(t)); m.Hum(t => 47 + 70 * fast(t), t => 0.030f * Fan * on(t), 1, 0.3f, 0.12f); }
        if (Whine > 0) m.Hum(t => Whine * (0.1f + 0.9f * fast(t)), t => 0.0016f * on(t) * fast(t), 1, 0.4f);
        foreach (var (at, wide, up) in seeks)
        {
            m.Hum(t => Seek.Pitch * (1 + up * Ease.Soft(t, at, at + wide)), t => 0.016f * Making.Swell(t, at, at + wide), 1, 0.5f, 0.3f, 0.12f);
            m.Air(Seek.Pitch * 4, 1.8f, t => 0.05f * Making.Swell(t, at, at + wide));
        }
    }

    /// <summary>It gets up to its speed, looks for its beginning, and leaves the rest to what is heard after it.</summary>
    public float[] Start(Making m, float size) { Into(m, t => 1 - MathF.Exp(-t * 3 / Up), t => Ease.Soft(t, 0, 0.25f) * (1 - Ease.Soft(t, 1.5f, 2.6f)), [(Up * 0.8f, 0.10f, 0.5f), (Up * 0.8f + 0.17f, 0.13f, -0.3f), (Up + 0.55f, 0.16f, 0.4f)]); return m.Dull(Deep(size)).At(-33, 0); }
    public float[] Stop(Making m, float size) { Into(m, t => MathF.Exp(-t * 2.4f / Up), t => MathF.Exp(-t * 2.6f) * Ease.Soft(t, 0, 0.05f), []); return m.Dull(Deep(size) * 0.9f).At(-33.5f, 0); }

    /// <summary>One piece of it that goes on from its end to its beginning. For one ear, before the room answers.</summary>
    public float[] On(string name, float size)
    {
        var seed = 17;
        foreach (var c in name) seed = unchecked(seed * 31 + c);
        var (m, chance) = (new Making(seed, Seconds + Over), new Random(seed));
        var count = Math.Max(1, Seek.Often);
        // They come in small groups, with rests between them, and none where the end meets the beginning.
        Into(m, _ => 1, _ => 1, Enumerable.Range(0, count).SelectMany(i =>
        {
            var at = Over + 0.2f + (i + 0.15f + 0.6f * (float)chance.NextDouble()) * (Seconds - 1.2f) / count;
            return Enumerable.Range(0, chance.Next(1, 4)).Select(k => (at + k * 0.15f, 0.08f + 0.07f * (float)chance.NextDouble(), chance.Next(2) == 0 ? 0.4f : -0.25f));
        }));
        var all = m.Dull(Deep(size)).At(-37, 0);
        var (length, over) = ((int)(Seconds * Making.Rate), (int)(Over * Making.Rate));
        var to = all[..length];
        // Noise adds up by its strength, so the two are as loud together as each is alone.
        for (var i = 0; i < over; i++) { var u = (i + 0.5f) / over * MathF.PI / 2; to[i] = all[i] * MathF.Sin(u) + all[length + i] * MathF.Cos(u); }
        return to;
    }

    /// <summary>It is inside of a shell of plastic. A large one keeps more of it to itself.</summary>
    private static float Deep(float size) => 3000 / MathF.Sqrt(size);
}
