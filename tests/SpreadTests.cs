using Xunit;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Retro.Tests;

public sealed class SpreadTests
{
    /// <summary>How loud each speaker is, in dB.</summary>
    private static double[] Loud(int channels, SoundChoice choice, Func<int, (double L, double R)> game, int rate = 32040)
    {
        var spread = new Spread(rate, channels, choice);
        var (sum, count) = (new double[spread.Channels], 0);
        for (int at = 0, turn = 0; at < rate * 2; turn++)
        {
            var frames = 530 + turn % 7; // About one picture, and never the same.
            var sound = new short[frames * 2];
            for (var i = 0; i < frames; i++) (sound[i * 2], sound[i * 2 + 1]) = ((short)(game(at + i).L * 32767), (short)(game(at + i).R * 32767));
            var made = spread.Work(sound);
            Assert.Equal(frames * spread.Channels, made.Length);
            at += frames;
            if (at < rate) continue;
            for (var i = 0; i < made.Length; i++) { Assert.InRange(made[i], -1.001f, 1.001f); sum[i % spread.Channels] += made[i] * made[i]; }
            count += frames;
        }
        return [.. sum.Select(s => 10 * Math.Log10(s / count + 1e-12))];
    }

    /// <param name="wide">Another noise on each side, or the same.</param>
    /// <param name="tune">A melody in the middle, as almost every game has it.</param>
    private static Func<int, (double, double)> Noise(bool wide, bool tune = false)
    {
        var (a, b) = (new Random(1), new Random(2));
        return i => { var (l, m) = ((a.NextDouble() - 0.5) * 0.2, tune ? 0.15 * Math.Sin(i * 0.13) : 0); return (l + m, (wide ? (b.NextDouble() - 0.5) * 0.2 : l) + m); };
    }

    [Theory]
    [InlineData(4), InlineData(5), InlineData(6), InlineData(7), InlineData(8)]
    public void WideGamesReachEverySpeaker(int channels)
    {
        var loud = Loud(channels, new() { Mode = "game" }, Noise(true, true));
        var bass = channels is 4 ? -1 : channels is 5 ? 2 : 3;
        for (var c = 0; c < channels; c++) if (c != bass) Assert.True(loud[c] > -50, $"speaker {c} of {channels}: {loud[c]:0.0} dB");
    }

    [Fact]
    public void SideLeftAndRightAreWhereSdlHasThem()
    {
        var one = Noise(false);
        var loud = Loud(8, new() { Mode = "game" }, i => (one(i).Item1, 0));
        Assert.True(loud[0] > loud[1] + 6 && loud[4] > loud[5] && loud[6] > loud[7] + 3, string.Join(" ", loud.Select(v => v.ToString("0.0"))));
    }

    [Fact]
    public void StereoStaysPossible()
    {
        Assert.Equal(2, new Spread(48000, 1, new() { Night = true }).Channels);
        Assert.All(Loud(2, new() { Mode = "game" }, Noise(true)), v => Assert.InRange(v, -40, -10));
    }

    [Theory]
    [InlineData(32040), InlineData(44100), InlineData(53267), InlineData(65536)]
    public void SoundWorksAtTheRateOfEveryConsole(int rate)
    {
        foreach (var f in SoundFilter.All) new SoundRun(f, rate).Work(new short[1600]);
        foreach (var m in SoundMode.All) Assert.All(Loud(8, new() { Mode = m.Id, Night = true }, Noise(true), rate), v => Assert.True(double.IsFinite(v)));
    }

    [Fact]
    public void AGameKeepsItsMode()
    {
        var s = new GameSettings { Mode = new() { Mode = "game", Night = true, Behind = 1 } };
        Assert.False(s.Empty);
        Assert.Equal(s.Mode, JsonSerializer.Deserialize<GameSettings>(JsonSerializer.Serialize(s))!.Mode);
        Assert.Equal("Standard", new RetroSettings().Mode.Name);
    }
}
