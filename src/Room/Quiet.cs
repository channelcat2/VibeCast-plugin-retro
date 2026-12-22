namespace VibeCast.Retro.Room;

/// <summary>What is heard in a room when nothing happens: hardly anything, but not nothing. A piece that goes on from its end to its beginning.</summary>
internal static class Quiet
{
    /// <summary>Nothing in it is higher than this can hold.</summary>
    public const int Rate = 24000, Seconds = 28;
    /// <summary>How loud it is, in dB below the most there is. About as far below the click of a switch as a quiet room is.</summary>
    public const float Loud = -53;

    /// <summary>Left and right take turns.</summary>
    public static short[] Of(string era)
    {
        const int n = Rate * Seconds;
        var (l, r) = (new float[n], new float[n]);
        var chance = new Random(era.Length * 31 + era[0]);
        float Any(float a, float b) => a + (b - a) * (float)chance.NextDouble();

        // Noise that nothing says where it begins: the filter goes around twice, and only the second time counts.
        void Wind(float low, float high, float much, Func<float, float> strong, float apart)
        {
            var both = new float[n];
            for (var i = 0; i < n; i++) both[i] = Any(-1, 1);
            foreach (var to in new[] { l, r })
            {
                float a = 0, b = 0, c = 0;
                var (ka, kc) = (1 - MathF.Exp(-MathF.Tau * high / Rate), 1 - MathF.Exp(-MathF.Tau * low / Rate));
                var own = new float[n];
                for (var i = 0; i < n; i++) own[i] = both[i] * (1 - apart) + Any(-1, 1) * apart;
                for (var turn = 0; turn < 2; turn++)
                    for (var i = 0; i < n; i++)
                    {
                        a += ka * (own[i] - a);
                        b += ka * (a - b);
                        c += kc * (b - c);
                        if (turn == 1) to[i] += (b - c) * much * strong((float)i / Rate);
                    }
            }
        }
        // Slow waves that fit into the piece a whole number of times.
        float Wave(float t, int times, float at) => 0.5f + 0.5f * MathF.Sin(MathF.Tau * (t * times / Seconds + at));

        // A call outside of the window, which is on the left: one pitch after the other, softly, with what comes back from the houses.
        void Call(float at, float much, float side, params (float From, float To, float Seconds, float Pause)[] notes)
        {
            foreach (var (from, to, seconds, pause) in notes)
            {
                var phase = 0.0;
                var count = (int)(seconds * Rate);
                for (var i = 0; i < count; i++)
                {
                    var u = (float)i / count;
                    phase += (from + (to - from) * u) / Rate;
                    var v = much * MathF.Pow(MathF.Sin(MathF.PI * u), 1.2f) * (float)Math.Sin(Math.Tau * phase);
                    foreach (var (back, left) in new[] { (0f, 1f), (0.043f, 0.28f), (0.097f, 0.2f), (0.171f, 0.12f) })
                    {
                        var k = (int)((at + back) * Rate + i) % n;
                        l[k] += v * left * (1 - side);
                        r[k] += v * left * side;
                    }
                }
                at += seconds + pause;
            }
        }
        // Birds, now and then, and never two at once.
        void Birds(int count, float much)
        {
            for (var i = 0; i < count; i++)
            {
                var (at, side, pitch, strong) = ((i + Any(0.1f, 0.7f)) * Seconds / count, Any(0.18f, 0.42f), Any(2700, 4300), much * Any(0.35f, 1));
                var notes = chance.Next(3) switch
                {
                    0 => Enumerable.Range(0, chance.Next(3, 6)).Select(_ => (pitch * 1.18f, pitch * 0.92f, 0.075f, 0.085f)),
                    1 => [(pitch, pitch * 1.03f, 0.16f, 0.05f), (pitch * 0.79f, pitch * 0.77f, 0.24f, 0.04f)],
                    _ => Enumerable.Range(0, chance.Next(2, 4)).SelectMany(_ => new[] { (pitch * 0.9f, pitch * 1.25f, 0.05f, 0.012f), (pitch * 1.2f, pitch * 0.85f, 0.07f, 0.11f) }),
                };
                Call(at, strong, side, [.. notes]);
            }
        }
        // Somebody drives by, far away.
        void Car(float at, float much)
        {
            Wind(90, 520, much, t => { var d = Math.Abs(t - at); d = Math.Min(d, Seconds - d) / 2.6f; return MathF.Exp(-d * d); }, 0.35f);
        }

        // The air of any room.
        Wind(35, 210, 1.2f, t => 0.8f + 0.2f * Wave(t, 1, 0.3f), 0.6f);
        switch (era)
        {
            case "80s": // A warm afternoon: leaves in the wind, and birds.
                Wind(900, 3600, 0.045f, t => 0.25f + Wave(t, 2, 0) * Wave(t, 5, 0.4f), 0.5f);
                Birds(9, 0.010f);
                break;
            case "early90s": // After school: a few birds, a car, some wind.
                Wind(700, 2800, 0.035f, t => 0.3f + Wave(t, 3, 0.2f) * Wave(t, 4, 0.7f), 0.5f);
                Birds(5, 0.009f);
                Car(16, 0.5f);
                break;
            case "late90s": // A summer night: crickets.
                foreach (var (pitch, every, side, much, off) in new[] { (4180f, 0.875f, 0.22f, 0.0042f, 0.1f), (4520f, 1.12f, 0.36f, 0.0026f, 0.5f), (3890f, 1.4f, 0.30f, 0.0018f, 0.9f) })
                    for (var k = 0; k < (int)MathF.Round(Seconds / every); k++)
                        Call(off + k * every, much * Any(0.8f, 1.1f), side, [.. Enumerable.Repeat((pitch, pitch * 0.985f, 0.024f, 0.014f), 4)]);
                Wind(500, 2000, 0.03f, t => 0.3f + 0.7f * Wave(t, 2, 0.1f), 0.5f);
                break;
            default: // An evening in town.
                Wind(110, 700, 0.35f, t => 0.55f + 0.45f * Wave(t, 2, 0.6f) * Wave(t, 3, 0.1f), 0.45f);
                Car(6, 0.45f);
                Car(19, 0.6f);
                break;
        }
        double sum = 0;
        for (var i = 0; i < n; i++) sum += l[i] * l[i] + r[i] * r[i];
        // Without what is lowest it would be measured far too loud, so the quiet hum counts for little.
        var by = MathF.Pow(10, Loud / 20) / (float)Math.Sqrt(sum / (2 * n));
        var both2 = new short[n * 2];
        // Such quiet sound has few steps, so what is lost by rounding is hidden in a little noise.
        for (var i = 0; i < n * 2; i++) both2[i] = (short)Math.Clamp(MathF.Round((i % 2 == 0 ? l : r)[i / 2] * by * 32767 + Any(-0.5f, 0.5f) + Any(-0.5f, 0.5f)), -32768, 32767);
        return both2;
    }
}
