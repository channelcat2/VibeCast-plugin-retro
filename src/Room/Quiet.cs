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

        // A tone that never ends. It fits into the piece a whole number of times, like everything here.
        void Hum(float hz, float much, float side, int breathes = 0, float at = 0)
        {
            var times = MathF.Round(hz * Seconds);
            for (var i = 0; i < n; i++)
            {
                var v = much * (float)Math.Sin(Math.Tau * ((double)times * i / n + at)) * (breathes == 0 ? 1 : 0.25f + 0.75f * Wave((float)i / Rate, breathes, at));
                l[i] += v * (1 - side);
                r[i] += v * side;
            }
        }
        // Something small breaks or falls: a drop, or wood in a fire.
        void Crack(float at, float much, float side, float seconds, float dull)
        {
            var (count, a) = ((int)(seconds * Rate * 5), 0f);
            for (var i = 0; i < count; i++)
            {
                a += (Any(-1, 1) - a) * dull;
                var v = a * much * MathF.Min(1, i / 12f) * MathF.Exp(-i / (seconds * Rate));
                var k = (int)(at * Rate + i) % n;
                l[k] += v * (1 - side);
                r[k] += v * side;
            }
        }

        // The air of any room.
        Wind(70, 260, 0.45f, t => 0.8f + 0.2f * Wave(t, 1, 0.3f), 0.6f);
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
            case "drive": // Warm wind on a road, and a chord that swells like the sea.
                Wind(200, 1500, 0.10f, t => 0.4f + 0.6f * Wave(t, 3, 0.2f), 0.6f);
                foreach (var (hz, much, side, times, at) in new[] { (110f, 0.012f, 0.5f, 2, 0f), (110.4f, 0.012f, 0.3f, 3, 0.4f), (164.8f, 0.007f, 0.7f, 3, 0.2f), (220.3f, 0.005f, 0.35f, 4, 0.6f), (277.2f, 0.0035f, 0.65f, 2, 0.5f), (329.6f, 0.003f, 0.5f, 5, 0.1f) }) Hum(hz, much, side, times, at);
                break;
            case "arcade": // Many machines at once, some rooms away.
                Hum(100, 0.006f, 0.5f);
                Hum(200, 0.003f, 0.4f);
                for (var k = 0; k < 26; k++)
                {
                    var (hz, side) = (130.8f * MathF.Pow(2, chance.Next(0, 5) * 0.4166f + 1), Any(0.1f, 0.9f));
                    var step = chance.Next(2) == 0 ? 1.26f : 0.84f;
                    Call((k + Any(0, 0.6f)) * Seconds / 26, Any(0.0025f, 0.006f), side, [.. Enumerable.Range(0, chance.Next(3, 8)).Select(i => { var p = hz * MathF.Pow(step, i % 4); return (p, p, 0.06f, 0.02f); })]);
                }
                Wind(180, 900, 0.06f, t => 0.5f + 0.5f * Wave(t, 2, 0.3f), 0.5f);
                break;
            case "orbit": // The station breathes, and something far away reports.
                Hum(55, 0.030f, 0.5f, 2);
                Hum(82.5f, 0.015f, 0.35f, 3, 0.3f);
                Hum(110.2f, 0.010f, 0.65f, 1, 0.5f);
                Wind(300, 1200, 0.07f, t => 0.6f + 0.4f * Wave(t, 1, 0.7f), 0.7f);
                for (var k = 0; k < 5; k++) Call(k * 5.6f + Any(0.4f, 2.4f), 0.0035f, Any(0.2f, 0.8f), (1318, 1318, 0.09f, 0.10f), (1760, 1760, 0.16f, 0));
                break;
            case "sea": // Deep water, bubbles, and a whale far off.
                Wind(40, 200, 0.9f, t => 0.5f + 0.5f * Wave(t, 2, 0), 0.4f);
                for (var k = 0; k < 40; k++) { var p = Any(260, 700); Call((k + Any(0, 0.9f)) * Seconds / 40, Any(0.002f, 0.007f), Any(0.15f, 0.85f), [.. Enumerable.Range(0, chance.Next(1, 5)).Select(i => (p * (1 + i * 0.13f), p * (1.7f + i * 0.13f), 0.05f, 0.04f))]); }
                Call(7, 0.016f, 0.3f, (155, 205, 1.6f, 0.1f), (205, 128, 2.2f, 0.4f), (140, 175, 1.2f, 0));
                Call(20, 0.010f, 0.7f, (120, 190, 1.9f, 0.2f), (190, 170, 1.4f, 0));
                break;
            case "city": // Rain on the glass, cars that fly past, thunder.
                Wind(1400, 7000, 0.16f, t => 0.75f + 0.25f * Wave(t, 3, 0.4f), 0.85f);
                for (var k = 0; k < 170; k++) Crack(Any(0, Seconds), Any(0.02f, 0.10f), Any(0.05f, 0.95f), 0.0022f, 0.7f);
                Car(5, 0.55f);
                Car(14, 0.4f);
                Car(23, 0.6f);
                Wind(40, 150, 1.6f, t => { var d = t - 16.5f; return d < 0 ? 0 : MathF.Min(1, d * 5) * MathF.Exp(-d / 1.7f); }, 0.4f);
                break;
            case "machine": // The fan, and numbers.
                Wind(220, 1300, 0.20f, t => 0.9f + 0.1f * Wave(t, 7, 0), 0.6f);
                Hum(118, 0.014f, 0.45f);
                Hum(236, 0.006f, 0.6f);
                for (var k = 0; k < 34; k++) { var side = Any(0.1f, 0.9f); Call((k + Any(0, 0.8f)) * Seconds / 34, Any(0.001f, 0.0026f), side, [.. Enumerable.Range(0, chance.Next(4, 13)).Select(_ => { var p = 900 * MathF.Pow(2, chance.Next(0, 12) / 6f); return (p, p, 0.022f, 0.012f); })]); }
                break;
            case "keep": // Fire, and wind around the towers.
                Wind(90, 480, 0.40f, t => 0.35f + 0.65f * Wave(t, 9, 0.1f) * Wave(t, 5, 0.6f), 0.5f);
                Wind(420, 760, 0.12f, t => Wave(t, 2, 0.2f) * Wave(t, 3, 0.7f), 0.3f);
                for (var k = 0; k < 130; k++) Crack(Any(0, Seconds), 0.22f * MathF.Pow(Any(0.1f, 1), 3), Any(0.2f, 0.8f), Any(0.0012f, 0.005f), 0.55f);
                break;
            case "pixels": // A morning in spring.
                Wind(900, 3200, 0.035f, t => 0.25f + Wave(t, 2, 0) * Wave(t, 5, 0.4f), 0.5f);
                Birds(13, 0.011f);
                for (var k = 0; k < 4; k++) Call(k * 7 + 3.2f, 0.0045f, 0.3f + 0.13f * k, (784, 784, 0.07f, 0.02f), (988, 988, 0.07f, 0.02f), (1175, 1175, 0.07f, 0.02f), (1568, 1568, 0.20f, 0));
                break;
            case "haunted": // Wind that sings in the trees, and an owl.
                Wind(260, 520, 0.30f, t => 0.15f + 0.85f * Wave(t, 3, 0) * Wave(t, 2, 0.4f), 0.35f);
                Wind(700, 2400, 0.05f, t => 0.2f + Wave(t, 5, 0.3f) * Wave(t, 3, 0.8f), 0.6f);
                foreach (var (at, side, much) in new[] { (4.5f, 0.75f, 0.014f), (17.5f, 0.25f, 0.009f) }) Call(at, much, side, (392, 380, 0.28f, 0.22f), (400, 370, 0.16f, 0.09f), (396, 388, 0.16f, 0.09f), (392, 352, 0.75f, 0));
                for (var k = 0; k < 9; k++) Crack(Any(0, Seconds), 0.03f, Any(0.1f, 0.9f), 0.004f, 0.3f);
                break;
            default: // An evening in town.
                Wind(110, 700, 0.35f, t => 0.55f + 0.45f * Wave(t, 2, 0.6f) * Wave(t, 3, 0.1f), 0.45f);
                Car(6, 0.45f);
                Car(19, 0.6f);
                break;
        }
        double sum = 0;
        for (var i = 0; i < n; i++) sum += l[i] * l[i] + r[i] * r[i];
        // All rooms are as quiet as each other.
        var by = MathF.Pow(10, Loud / 20) / (float)Math.Sqrt(sum / (2 * n));
        var both2 = new short[n * 2];
        // Such quiet sound has few steps, so what is lost by rounding is hidden in a little noise.
        for (var i = 0; i < n * 2; i++) both2[i] = (short)Math.Clamp(MathF.Round((i % 2 == 0 ? l : r)[i / 2] * by * 32767 + Any(-0.5f, 0.5f) + Any(-0.5f, 0.5f)), -32768, 32767);
        return both2;
    }
}
