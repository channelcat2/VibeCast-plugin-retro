namespace VibeCast.Retro.Room;

/// <summary>
/// Something that sounds when it is touched: the pitches that its shape and its material ring at, how soon each of them is over, and how strong it is.
/// Plastic is over at once, wood a little later, and a thin disc rings on.
/// </summary>
internal sealed class Body
{
    private readonly (float Pitch, float Seconds, float Much)[] _rings;
    /// <summary>How much of the touch itself is heard, beside what rings.</summary>
    private readonly float _bare;

    /// <param name="seed">Whose rings they are. The same thing always has the same ones.</param>
    /// <param name="low">The lowest pitch, and how long it takes until it is a thousandth.</param>
    /// <param name="fall">How much weaker each octave is than the one below, in dB.</param>
    /// <param name="hollow">What is empty inside sounds hollow: the air in it, and its large sides. Low, and longer than the rest.</param>
    public Body(int seed, int count, (float Pitch, float Seconds) low, (float Pitch, float Seconds) high, float fall, float bare, params (float Pitch, float Seconds, float Much)[] hollow)
    {
        var chance = new Random(seed);
        _bare = bare;
        _rings = new (float, float, float)[count + hollow.Length];
        hollow.CopyTo(_rings, count);
        for (var i = 0; i < count; i++)
        {
            var u = count == 1 ? 0 : Math.Clamp((i + 0.75f * ((float)chance.NextDouble() - 0.5f)) / (count - 1), 0, 1.05f);
            var pitch = low.Pitch * MathF.Pow(high.Pitch / low.Pitch, u);
            _rings[i] = (pitch, low.Seconds * MathF.Pow(high.Seconds / low.Seconds, u) * (0.75f + 0.5f * (float)chance.NextDouble()),
                MathF.Pow(10, -fall * MathF.Log2(pitch / low.Pitch) / 20) * (0.55f + 0.9f * (float)chance.NextDouble()));
        }
    }

    /// <summary>What is heard when it is touched like this. Nobody touches a thing at the same place twice, so each take is a little different.</summary>
    public void Sound(float[] touch, float[] to, float much, Random take)
    {
        for (var i = 0; i < to.Length; i++) to[i] += touch[i] * _bare * much;
        var off = 1 + 0.03f * ((float)take.NextDouble() - 0.5f);
        foreach (var (pitch, seconds, strong) in _rings)
        {
            var w = MathF.Tau * Math.Min(pitch * off, Making.Rate * 0.45f) / Making.Rate;
            var r = MathF.Exp(-6.9f / (seconds * Making.Rate));
            var (a1, a2, b) = (2 * r * MathF.Cos(w), -r * r, MathF.Sin(w) * strong * much * (0.6f + 0.8f * (float)take.NextDouble()));
            float y1 = 0, y2 = 0;
            for (var i = 0; i < to.Length; i++)
            {
                var y = a1 * y1 + a2 * y2 + b * touch[i] + 1e-20f; // Never quite nothing, for numbers close to it are slow.
                (y2, y1) = (y1, y);
                to[i] += y;
            }
        }
    }
}

/// <summary>One sound while it is made: things touch each other, and what they are made of says how that sounds. All times are in seconds.</summary>
internal sealed class Making
{
    public const int Rate = 48000;
    private readonly Random _chance;
    public float[] Sound { get; }

    public Making(int seed, float seconds) => (_chance, Sound) = (new Random(seed), new float[(int)(seconds * Rate)]);

    private float Chance => (float)_chance.NextDouble();
    /// <summary>Between two numbers.</summary>
    private float Any(float from, float to) => from + (to - from) * Chance;

    // ---- How things touch ----

    /// <summary>The touches of one thing, before anybody knows what it is made of.</summary>
    internal sealed class Touch(Making m)
    {
        public readonly float[] Force = new float[m.Sound.Length];

        private void Knock(float at, float ms, float much)
        {
            var (from, wide) = ((int)(at * Rate), Math.Max(2, (int)(ms * Rate / 1000)));
            // The same push, whether it is short and hard or long and soft.
            var high = much * 2 / wide;
            for (var i = 0; i < wide; i++) if (from + i is >= 0 and var k && k < Force.Length) Force[k] += high * (0.5f - 0.5f * MathF.Cos(MathF.Tau * (i + 0.5f) / wide));
        }

        /// <summary>It is hit. A short touch is hard and bright, a long one soft and dull.</summary>
        public Touch Hit(float at, float ms, float much) { Knock(at + m.Any(-0.0008f, 0.0008f), ms * 0.6f * m.Any(0.85f, 1.2f), much * m.Any(0.85f, 1.15f)); return this; }

        /// <summary>It is hit and bounces a few times, sooner and weaker each time.</summary>
        public Touch Bounce(float at, float ms, float much, int times, float gap)
        {
            for (var i = 0; i < times; i++) { Hit(at, ms, much); at += gap * m.Any(0.75f, 1.25f); gap *= 0.62f; much *= m.Any(0.32f, 0.5f); }
            return this;
        }

        /// <summary>
        /// One surface goes along another, fastest in the middle. It is one smooth sound: when the many small touches can be told apart, it creaks.
        /// </summary>
        /// <param name="often">How many touches there are in a second when it is fastest.</param>
        /// <param name="ms">How long each one is. Long ones are dull.</param>
        public Touch Rub(float from, float to, float often, float ms, float much, float peak = 0.5f)
        {
            float a = 0, b = 0, grip = m.Any(0.5f, 1.2f), next = grip, part = 1, step = 0;
            var bright = MathF.Tau * Math.Min(1500 / ms, 15000) / Rate;
            var strong = much * 0.75f * MathF.Sqrt(often / Rate);
            for (var i = (int)(from * Rate); i < Math.Min(Force.Length, (int)(to * Rate)); i++)
            {
                var fast = Math.Max(0, MathF.Sin(MathF.PI * MathF.Pow((i / (float)Rate - from) / (to - from), MathF.Log(0.5f) / MathF.Log(peak))));
                // No hand is steady: every few hundredths of a second it presses a little more or less, and goes over from one to the other without a jump.
                if ((part += step) >= 1) (grip, next, part, step) = (next, m.Any(0.35f, 1.35f), 0, 1 / (m.Any(0.020f, 0.050f) * Rate));
                var press = grip + (next - grip) * part * part * (3 - 2 * part);
                // What goes slowly is duller.
                var x = bright * (0.35f + 0.65f * fast);
                var k = x / (1 + x);
                a += k * (m.Any(-1, 1) - a);
                b += k * (a - b);
                Force[i] += b * strong * press * MathF.Pow(fast, 1.5f);
            }
            return this;
        }

        /// <summary>It comes to rest: not with one touch, but with a few that nobody can count, for no two things are quite even. Most and the strongest come first.</summary>
        public Touch Settle(float at, float seconds, int times, float ms, float much)
        {
            for (var i = 0; i < times; i++)
            {
                var u = i == 0 ? 0 : MathF.Pow(m.Chance, 1.5f);
                Knock(at + seconds * u, ms * 0.4f * m.Any(0.6f, 1.3f), much * (i == 0 ? 1 : 0.7f * MathF.Pow(1 - u, 1.4f) * m.Any(0.25f, 1)));
            }
            return this;
        }

        /// <summary>A great many tiny touches, most of them weak, that are heard one by one.</summary>
        public Touch Crackle(float from, float to, float often, float ms, float much, float peak = 0.5f)
        {
            var t = from;
            while (t < to)
            {
                var u = (t - from) / (to - from);
                var fast = MathF.Sin(MathF.PI * MathF.Pow(u, MathF.Log(0.5f) / MathF.Log(peak)));
                t += -MathF.Log(1 - 0.999f * m.Chance) / (often * Math.Max(0.05f, fast));
                if (t < to) Knock(t, ms * m.Any(0.35f, 0.9f), much * fast * MathF.Pow(m.Chance, 2.2f) * (m.Chance < 0.5f ? -1 : 1));
            }
            return this;
        }

        /// <summary>Teeth of gears that turn: as many as said in a second at each time.</summary>
        public Touch Teeth(float from, float to, Func<float, float> often, float ms, Func<float, float> much)
        {
            for (var t = from; t < to; t += m.Any(0.985f, 1.015f) / Math.Max(1, often(t))) Knock(t, ms, much(t) * m.Any(0.8f, 1.2f));
            return this;
        }
    }

    /// <summary>A thing of this kind is touched.</summary>
    public Making Of(Body body, Action<Touch> how, float much = 1)
    {
        var t = new Touch(this);
        how(t);
        body.Sound(t.Force, Sound, much, _chance);
        return this;
    }

    // ---- What does not ring ----

    /// <summary>Air that moves: noise around a pitch, which may change, as strong as said at each time.</summary>
    public Making Air(Func<float, float> pitch, float narrow, Func<float, float> much)
    {
        float low = 0, band = 0;
        for (var i = 0; i < Sound.Length; i++)
        {
            var t = (float)i / Rate;
            var f = 2 * MathF.Sin(MathF.PI * Math.Min(pitch(t), 9000) / Rate);
            low += f * band;
            var high = Chance * 2 - 1 - low - band / narrow;
            band += f * high;
            Sound[i] += band * much(t) / MathF.Sqrt(narrow);
        }
        return this;
    }
    public Making Air(float pitch, float narrow, Func<float, float> much) => Air(_ => pitch, narrow, much);

    /// <summary>A pitch with some of its overtones, for motors, transformers and small loudspeakers.</summary>
    public Making Hum(Func<float, float> pitch, Func<float, float> much, params float[] overtones)
    {
        var at = 0.0;
        for (var i = 0; i < Sound.Length; i++)
        {
            var t = (float)i / Rate;
            var p = pitch(t);
            at += p / Rate;
            var v = much(t);
            if (v == 0) continue;
            for (var k = 0; k < overtones.Length; k++) if (p * (k + 1) < Rate * 0.45f) Sound[i] += v * overtones[k] * (float)Math.Sin(Math.Tau * at * (k + 1));
        }
        return this;
    }

    /// <summary>Nothing above this pitch: it is soft, or behind something.</summary>
    public Making Dull(float pitch)
    {
        float a = 0, b = 0;
        var k = 1 - MathF.Exp(-MathF.Tau * pitch / Rate);
        for (var i = 0; i < Sound.Length; i++) { a += k * (Sound[i] - a); b += k * (a - b); Sound[i] = b; }
        return this;
    }

    /// <summary>From nothing to all and back to nothing.</summary>
    public static float Swell(float t, float from, float to, float peak = 0.5f) => t <= from || t >= to ? 0 : MathF.Pow(MathF.Sin(MathF.PI * MathF.Pow((t - from) / (to - from), MathF.Log(0.5f) / MathF.Log(peak))), 1.5f);

    // ---- As loud as it should be ----

    /// <summary>Its loudest moment as an ear hears it, in dB below the most there is.</summary>
    public static float Loudness(ReadOnlySpan<float> s)
    {
        // Ears hear little of what is very low, and more of what is around 3000 Hz.
        float low = 0, low2 = 0, bright = 0, sum = 0, most = 0;
        const int window = Rate * 45 / 1000;
        var (kl, kb) = (1 - MathF.Exp(-MathF.Tau * 170 / Rate), 1 - MathF.Exp(-MathF.Tau * 1500 / Rate));
        var past = new float[window];
        for (var i = 0; i < s.Length; i++)
        {
            low += kl * (s[i] - low);
            var v = s[i] - low;
            low2 += kl * (v - low2);
            v -= low2;
            bright += kb * (v - bright);
            v += 0.45f * (v - bright);
            sum += v * v - past[i % window];
            past[i % window] = v * v;
            most = Math.Max(most, sum);
        }
        return 10 * MathF.Log10(most / window + 1e-12f);
    }

    /// <summary>The finished sound. All sounds are measured alike, so that none is too loud beside the others.</summary>
    /// <param name="crisp">How much more there is of what is above 1000 Hz: near the ear, plastic and cardboard are crisp, and wood is not.</param>
    public float[] At(float loud, float crisp = 1.8f)
    {
        var s = Sound;
        var (soft, slow) = (0f, 1 - MathF.Exp(-MathF.Tau * 1000 / Rate));
        for (var i = 0; i < s.Length; i++) { soft += slow * (s[i] - soft); s[i] += crisp * (s[i] - soft); }
        // Without what only moves the loudspeakers.
        float x = 0, y = 0;
        var k = MathF.Exp(-MathF.Tau * 38 / Rate);
        for (var i = 0; i < s.Length; i++) { y = k * (y + s[i] - x); x = s[i]; s[i] = y; }
        var by = MathF.Pow(10, (loud - Loudness(s)) / 20);
        for (var i = 0; i < s.Length; i++)
        {
            var v = s[i] * by * Math.Min(1, Math.Min(i / 24f, (s.Length - 1 - i) / 720f));
            // The very tips of hard clicks are rounded off.
            var a = Math.Abs(v);
            s[i] = a > 0.35f ? MathF.Sign(v) * (0.35f + 0.25f * MathF.Tanh((a - 0.35f) / 0.25f)) : v;
        }
        return s;
    }
}

/// <summary>What comes back from the walls of a small room with a carpet and a couch: a few single ones first, and then many that soon are over.</summary>
internal static class Echo
{
    private static readonly int[] Lines = [887, 1013, 1151, 1307, 1471, 1637, 1801, 1993];
    private static readonly (int Back, float Much)[] Left = [(331, 0.50f), (587, 0.36f), (911, 0.30f), (1283, 0.20f)], Right = [(397, 0.46f), (641, 0.38f), (829, 0.26f), (1409, 0.20f)];
    public const float Seconds = 0.42f;

    /// <summary>Left and right take turns.</summary>
    public static float[] Of(float[] s)
    {
        const int rate = Making.Rate;
        var to = new float[(s.Length + (int)(Seconds * rate)) * 2];
        var (lines, soft) = (Lines.Select(l => new float[l]).ToArray(), new float[8]);
        // After this many seconds it is a thousandth.
        var falls = Lines.Select(l => MathF.Pow(10, -3f * l / rate / 0.34f)).ToArray();
        Span<float> v = stackalloc float[8];
        float before = 0;
        const float damp = 0.36f;
        for (var i = 0; i < to.Length / 2; i++)
        {
            // Walls and curtains take away the high ones.
            var now = i < s.Length ? s[i] : 0;
            before += 0.45f * (now - before);
            float l = 0, r = 0, sum = 0;
            foreach (var (back, much) in Left) if (i - back is >= 0 and var k && k < s.Length) l += s[k] * much;
            foreach (var (back, much) in Right) if (i - back is >= 0 and var k && k < s.Length) r += s[k] * much;
            for (var n = 0; n < 8; n++) { soft[n] += damp * (lines[n][i % Lines[n]] - soft[n]); v[n] = soft[n] * falls[n]; sum += v[n]; }
            for (var n = 0; n < 8; n++) lines[n][i % Lines[n]] = v[n] - sum / 4 + before * 0.35f;
            for (var n = 0; n < 8; n += 2) { l += v[n] * (n % 4 == 0 ? 1 : -1); r += v[n + 1] * (n % 4 == 0 ? 1 : -1); }
            var end = Math.Min(1, (to.Length / 2 - 1 - i) / 2400f);
            (to[i * 2], to[i * 2 + 1]) = (l * end, r * end);
        }
        return to;
    }
}
