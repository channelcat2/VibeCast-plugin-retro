using Xunit;

namespace VibeCast.Retro.Tests;

public class EffortsTests
{
    private static Effort One(double at, double took) => new(at, 5, 5, took, 59.9, 40, [97, 3], 12, 30, 105, 750, 39, 5, 0, 0, 4000);

    [Fact]
    public void The_log_tells_the_usual_and_the_three_slowest()
    {
        var told = Efforts.Told([One(5, 8), One(10, 21), One(15, 9), One(20, 30), One(25, 10)]);
        Assert.StartsWith("looked 5 times, usual at 25 s, running 5.0 of 5.0 s: 10.0 ms a picture", told);
        Assert.Contains("slowest at 20 s, running 5.0 of 5.0 s: 30.0 ms", told);
        Assert.True(told.IndexOf("at 20 s") < told.IndexOf("at 10 s"));
        Assert.DoesNotContain("at 5 s", told);
    }

    [Fact]
    public void One_look_tells_who_worked_and_who_waited() => Assert.Equal(
        "5 s, running 5.0 of 5.0 s: 19.4 ms a picture, 59.9 steps a second, emulator's first thread 40 % and others 97, 3 %, VibeCast 12 %, processor 30 % at 105 % of its clock, graphics card 39 % at 750 MHz in state 5, 0 pages a second from the disk, 4000 MB left",
        One(5, 19.41).ToString());

    [Fact]
    public void What_nobody_can_tell_is_no_number()
    {
        var told = (One(5, 8) with { Clock = -1, Busy = -1, State = -1, Held = -1, Speed = -1, Others = [] }).ToString();
        Assert.Contains("others ? %", told);
        Assert.Contains("graphics card ? % at ? MHz in state ?,", told);
        Assert.Contains("processor 30 % at ? % of its clock", told);
    }

    [Fact]
    public void A_short_game_tells_nothing() => Assert.Equal("too short to tell what it needed", Efforts.Told([]));

    [Fact]
    public void The_log_tells_which_file_the_emulator_was()
    {
        var path = System.IO.Path.GetTempFileName();
        try
        {
            System.IO.File.WriteAllText(path, "abc");
            Assert.Equal($"{System.IO.Path.GetFileName(path)} BA7816BF8F01", Efforts.File(path));
        }
        finally { System.IO.File.Delete(path); }
    }

    /// <summary>A game that began late or was paused is not slow: only the time in which it ran counts.</summary>
    [Fact]
    public async Task Steps_are_counted_for_the_time_the_game_ran()
    {
        var asked = 0;
        // Between two looks it runs for two seconds, with 60 steps in each.
        using var efforts = new Efforts("no such file", () => { var n = Interlocked.Increment(ref asked) / 2; return (0, n * 100L, n * 120L, n * 1_000_000L, n * 2_000_000L); });
        for (var i = 0; i < 400 && efforts.ToString().StartsWith("too short"); i++) await Task.Delay(20);
        Assert.Contains("running 2.0 of 5.", efforts.ToString());
        Assert.Contains("60.0 steps a second", efforts.ToString());
    }

    [Fact]
    public async Task A_game_that_cant_be_asked_harms_nothing_and_ends_at_once()
    {
        var efforts = new Efforts("no such file", () => throw new InvalidOperationException("gone"));
        for (var i = 0; i < 100 && !efforts.ToString().Contains("gone"); i++) await Task.Delay(20);
        Assert.Contains("not everything could be told: gone", efforts.ToString());
        var watch = System.Diagnostics.Stopwatch.StartNew();
        efforts.Dispose();
        Assert.True(watch.ElapsedMilliseconds < 100);
    }
}
