using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>The loop of <see cref="Runner"/> with a screen of 120 Hz and a sound card, without waiting for either.</summary>
public class BeatTests
{
    private const double Refresh = 1 / 120.0, Period = 2 * Refresh;

    private sealed record Seen(double Missed, int Dry, double Answer, Beat Beat);

    /// <param name="took">Seconds the emulator needs for each picture.</param>
    /// <param name="stubborn">Never more than one may wait, as it was before.</param>
    private static Seen Play(IReadOnlyList<double> took, bool stubborn = false, double card = 0.0026)
    {
        var beat = new Beat();
        var (now, before, last, sound, heard, wanted, answer) = (0.0, 0.0, 0.0, 0.045, 0.0, 0.045, 0.0);
        var (missed, dry) = (0, 0);
        void Hear()
        {
            sound -= now - heard;
            heard = now;
            if (sound < 0.016) { dry++; sound = Math.Max(0, sound) + wanted * 0.8; wanted = Math.Min(0.085, wanted + 0.01); }
            sound = Math.Min(sound + Period, wanted * 3);
        }
        foreach (var t in took)
        {
            now = Math.Max(now, beat.Two ? before : last); // The turn.
            now = Math.Max(now, beat.Gate(Period, true));
            var (behind, late) = (beat.Behind(now), beat.Late(now, Period));
            if (late && !stubborn) beat.Missed(now);
            if (late && behind < Period * 4 && sound - (now - heard) < wanted) { now += t; Hear(); beat.Caught(now, Period); }
            else beat.Next(now, behind, Period, true);
            var began = now;
            now += t;
            Hear();
            var shown = Math.Ceiling(Math.Max(now + card, last + Period - 1e-6) / Refresh - 1e-6) * Refresh;
            if (shown - last > Period * 1.25) { missed++; if (!stubborn) beat.Missed(now); }
            beat.Took(now, t + card, Period);
            answer += shown - began;
            (before, last) = (last, shown);
        }
        return new((double)missed / took.Count, dry, answer / took.Count, beat);
    }

    /// <summary>Quick enough on average, but not always, as Katamari Damacy was on a TV: 10 ms each, and more than the period now and then.</summary>
    private static double[] Uneven(int pictures)
    {
        var random = new Random(1);
        return [.. Enumerable.Range(0, pictures).Select(_ => Math.Max(3.5, 9.9 + 3.5 * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble())) / 1000)];
    }

    [Fact]
    public void AGameThatIsLateNowAndThenIsSmoothAndItsSoundGoesOn()
    {
        var game = Uneven(18000); // Five minutes.
        var before = Play(game, stubborn: true);
        Assert.True(before is { Missed: > 0.1, Dry: > 10 }, $"{before}"); // So it was.
        var now = Play(game);
        Assert.True(now is { Missed: < 0.005, Dry: <= 3 }, $"{now}");
        Assert.True(now.Beat.Two);
    }

    /// <summary>19 pictures a second came late in that game, so hardly any was a quarter of a second after the last late one.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(10)]
    public void PicturesThatAreLateOneAfterTheOtherCountToo(int every)
    {
        var beat = new Beat();
        for (var i = 0; i < 120; i += every) beat.Missed(1 + i * Period);
        Assert.Equal((true, 1), (beat.Two, beat.Times));
    }

    [Fact]
    public void AQuickGameAnswersAtOnce()
    {
        var quick = Play([.. Enumerable.Repeat(0.005, 18000)]);
        Assert.Equal((0.0, 0, false, 0), (quick.Missed, quick.Dry, quick.Beat.Two, quick.Beat.Times));
        // One long halt, such as a disc that has to start, changes nothing.
        var once = Play([.. Enumerable.Range(0, 18000).Select(i => i % 3600 == 1800 ? 0.06 : 0.005)]);
        Assert.Equal(0, once.Beat.Times);
        Assert.InRange(once.Answer, 0, quick.Answer + 0.0005);
    }

    [Fact]
    public void AfterACalmMinuteItAnswersAtOnceAgainAndChangesEverMoreSeldom()
    {
        double[] slow = [.. Uneven(1200)], calm = [.. Enumerable.Repeat(0.005, 60 * 61)];
        var once = Play([.. slow, .. calm]);
        Assert.Equal((false, 1), (once.Beat.Two, once.Beat.Times));
        var twice = Play([.. slow, .. calm, .. slow, .. calm]);
        Assert.Equal((true, 2), (twice.Beat.Two, twice.Beat.Times)); // Now it takes two minutes.
    }

    [Fact]
    public void TheLogTellsWhenPicturesWereSlowAndWhy()
    {
        var s = new Slowest();
        for (var i = 0; i < 600; i++) s.Add(new(i / 60.0, 5, 1, 1, 0, 17), 0);
        s.Add(new(10, 60, 2, 1, 0, 33), 1);
        s.Add(new(11, 20, 15, 1, 0, 62), 1);
        var said = s.ToString();
        Assert.Contains("12 ms: 2, 17 ms: 2, 25 ms: 1, 50 ms: 1", said);
        Assert.Contains("slowest at 10.0 s: 61 ms (emulator 60, graphics card 2 of it, drawing 1, catching up 0, 33 after the one before), 11.0 s: 21 ms", said);
        Assert.EndsWith("sound first late at 10.0 s: 61 ms (emulator 60, graphics card 2 of it, drawing 1, catching up 0, 33 after the one before)", said);
        for (var i = 0; i < 1000; i++) s.Add(new(i, 30 + i, 1, 1, 0, 40), i);
        Assert.InRange(s.ToString().Length, 100, 2000); // However bad it was.
    }
}
