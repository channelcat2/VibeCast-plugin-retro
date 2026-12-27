namespace VibeCast.Retro;

/// <summary>
/// Goes on with a sound where the game has none yet, by repeating its last wave over and over and softer and softer. So a picture that took too long
/// is a slightly longer note and not a crackle. And joins sounds that don't belong together without a click.
/// </summary>
internal sealed class Mend(int rate, int sides = 2)
{
    /// <summary>Frames in which one sound turns into another.</summary>
    public int Soft { get; } = rate / 200;
    private readonly short[] _last = new short[rate / 16 * sides]; // What was heard last, the newest at the end.
    private int _wave, _at;

    /// <summary>Seconds that were made up since the game last had something.</summary>
    public double Made => (double)_at / rate;

    /// <summary>What goes out, as the game made it.</summary>
    public void Heard(ReadOnlySpan<short> sound)
    {
        _wave = _at = 0;
        if (sound.Length >= _last.Length) { sound[^_last.Length..].CopyTo(_last); return; }
        Array.Copy(_last, sound.Length, _last, 0, _last.Length - sound.Length);
        sound.CopyTo(_last.AsSpan(_last.Length - sound.Length));
    }

    /// <summary>Makes up more, after what was heard and made up before.</summary>
    public void Go(Span<short> to)
    {
        if (_wave == 0) _wave = Wave();
        var frames = _last.Length / sides;
        var (from, soft) = (frames - _wave, _wave / 4);
        for (var i = 0; i < to.Length / sides; i++, _at++)
        {
            // Softer from 0.03 seconds on, and silent at 0.15.
            var loud = Math.Clamp(1 - ((double)_at / rate - 0.03) / 0.12, 0, 1);
            var at = _at % _wave;
            // The end of the wave turns into what comes before its beginning, so that it joins with the next round.
            var other = Math.Clamp((at - (_wave - soft) + 1) / (double)(soft + 1), 0, 1);
            for (var side = 0; side < sides; side++)
            {
                double v = _last[(from + at) * sides + side];
                if (other > 0) v = v * (1 - other) + _last[(from + at - _wave) * sides + side] * other;
                to[i * sides + side] = (short)(v * loud);
            }
        }
    }

    /// <summary>Lets the beginning of a sound come out of what would have followed, if the game hadn't waited.</summary>
    public void Join(Span<short> sound)
    {
        Span<short> old = new short[Math.Min(sound.Length, Soft * sides)];
        Go(old);
        Blend(old, sound, sides);
    }

    /// <summary>The beginning of a sound comes out of another.</summary>
    public static void Blend(ReadOnlySpan<short> old, Span<short> sound, int sides)
    {
        var n = Math.Min(old.Length, sound.Length) / sides;
        for (var i = 0; i < n * sides; i++) sound[i] = (short)(old[i] + (sound[i] - old[i]) * ((i / sides + 1.0) / (n + 1)));
    }

    /// <summary>Frames after which the sound is most like itself, between 1/400 and 1/40 of a second.</summary>
    private int Wave()
    {
        var frames = _last.Length / sides;
        const int Step = 4;
        var (least, most) = (rate / 400, rate / 40);
        double Like(int lag)
        {
            double same = 0, one = 1, two = 1;
            for (var i = frames - most; i < frames; i += Step)
            {
                double a = _last[i * sides] + _last[i * sides + 1], b = _last[(i - lag) * sides] + _last[(i - lag) * sides + 1];
                (same, one, two) = (same + a * b, one + a * a, two + b * b);
            }
            return same / Math.Sqrt(one * two);
        }
        var like = new double[most + 1];
        var best = -1.0;
        for (var lag = least; lag <= most; lag += 2) best = Math.Max(best, like[lag] = Like(lag));
        // Two waves in a row are as much like the two before, so the shortest that is nearly as good is the wave itself.
        for (var lag = least; lag <= most; lag += 2)
            if (like[lag] > best - 0.03)
            {
                while (lag + 2 <= most && like[lag + 2] > like[lag]) lag += 2;
                return lag < most && Like(lag + 1) > like[lag] ? lag + 1 : lag > least && Like(lag - 1) > like[lag] ? lag - 1 : lag;
            }
        return most;
    }
}
