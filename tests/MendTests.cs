using VibeCast.Retro;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>Sound that goes on while a game takes too long.</summary>
public class MendTests
{
    private const int Rate = 32000;
    /// <summary>A tone with two overtones, on both sides differently.</summary>
    private static short[] Tone(double from, int frames, double hz = 220)
    {
        var s = new short[frames * 2];
        for (var i = 0; i < frames; i++)
        {
            var t = from + (double)i / Rate * hz * Math.Tau;
            s[i * 2] = (short)(8000 * Math.Sin(t) + 3000 * Math.Sin(t * 2) + 1000 * Math.Sin(t * 3));
            s[i * 2 + 1] = (short)(6000 * Math.Sin(t + 0.5));
        }
        return s;
    }

    private static int Jump(ReadOnlySpan<short> s) { var most = 0; for (var i = 2; i < s.Length; i++) most = Math.Max(most, Math.Abs(s[i] - s[i - 2])); return most; }

    [Theory]
    [InlineData(65)]
    [InlineData(220)]
    [InlineData(313.7)]
    [InlineData(1000)]
    public void A_tone_goes_on_without_a_click_and_ends_softly(double hz)
    {
        var tone = Tone(0, Rate / 4, hz);
        var mend = new Mend(Rate);
        foreach (var part in tone.Chunk(533 * 2)) mend.Heard(part);
        var more = new short[Rate / 5 * 2];
        for (var i = 0; i < more.Length; i += 640) mend.Go(more.AsSpan(i, Math.Min(640, more.Length - i)));
        short[] all = [.. tone, .. more];
        Assert.InRange(Jump(all), 1, Jump(tone) * 1.5);
        Assert.True(more[..(Rate / 50 * 2)].Max() > tone.Max() * 0.8);
        Assert.All(more[^(Rate / 25 * 2)..], v => Assert.Equal(0, v));
        Assert.InRange(mend.Made, 0.199, 0.201);
    }

    [Fact]
    public void What_comes_after_joins_without_a_click()
    {
        var before = Tone(0, Rate / 10);
        var after = Tone(2.1, Rate / 10); // It goes on somewhere else in the wave.
        var mend = new Mend(Rate);
        mend.Heard(before);
        var made = new short[Rate / 100 * 2];
        mend.Go(made);
        var usual = Jump(after);
        Assert.True(Jump([.. before, .. made, .. after]) > usual * 1.5);
        mend.Join(after);
        Assert.InRange(Jump([.. before, .. made, .. after]), 1, usual * 1.5);
        mend.Heard(after);
        Assert.Equal(0, mend.Made);
    }

    [Fact]
    public void Silence_stays_silent_and_noise_stays_in_bounds()
    {
        var mend = new Mend(Rate);
        var made = new short[3200];
        mend.Go(made);
        Assert.All(made, v => Assert.Equal(0, v));
        var luck = new Random(1);
        var noise = new short[6400];
        for (var i = 0; i < noise.Length; i++) noise[i] = (short)luck.Next(-32768, 32768);
        mend.Heard(noise);
        mend.Go(made);
        Assert.Contains(made, v => v != 0);
    }
}
