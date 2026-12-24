using Xunit;

namespace VibeCast.Retro.Tests;

public class RestTests
{
    private const double Period = 1 / 60.0;

    private static double Run(Rest r, int pictures, double took)
    {
        var last = 0.0;
        for (var i = 0; i < pictures; i++) { last = r.Before(Period); r.Took(took); }
        return last;
    }

    [Fact]
    public void AGameRestsForWhatIsLeft()
    {
        var r = new Rest();
        Assert.Equal(0, Run(r, 200, 0.004)); // First it looks.
        Assert.InRange(Run(r, 600, 0.004), 0.0076, 0.0077);
        Assert.Equal(0, Run(new Rest(), 2000, 0.014)); // One that needs all the time never does.
        Assert.InRange(Run(new Rest(), 2000, 0.0001), 0.0099, Period * 0.6);
    }

    [Fact]
    public void OneLongPictureShortensItForSomeSeconds()
    {
        var r = new Rest();
        Run(r, 1000, 0.004);
        r.Took(0.008);
        Assert.InRange(r.Before(Period), 0, 0.0037);
        Assert.InRange(Run(r, 200, 0.004), 0, 0.0037);
        Assert.InRange(Run(r, 600, 0.004), 0.0076, 0.0077);
    }

    [Fact]
    public void AfterAMissedRefreshThereIsNoneForAWhile()
    {
        var r = new Rest();
        r.Missed(); // Nothing to do with it.
        Assert.True(Run(r, 1000, 0.004) > 0.007);
        r.Missed();
        Assert.Equal(0, Run(r, 600, 0.004));
        Assert.True(Run(r, 1000, 0.004) > 0.007);
        r.Missed();
        Assert.Equal(0, Run(r, 1200, 0.004));
    }

    private static double Run(Rest r, int pictures, double took, double card)
    {
        var last = 0.0;
        for (var i = 0; i < pictures; i++) { last = r.Before(Period); r.Took(took); r.Carded(card); }
        return last;
    }

    [Fact]
    public void AKnownTimeOfTheGraphicsCardTakesThePlaceOfAGuess()
    {
        Assert.InRange(Run(new Rest(), 1000, 0.004, 0.0002), Period - 0.0042 - Rest.Least - 0.0001, Period - 0.0042 - Rest.Least); // Over 2 ms sooner than with the guess.
        Assert.InRange(Run(new Rest(), 1000, 0.004, 0.005), Period - 0.009 - Rest.Least - 0.0001, Period - 0.009 - Rest.Least); // A slow one gets more than the guess.
        var r = new Rest();
        Run(r, 1000, 0.004, 0.0005);
        r.Before(Period); r.Took(0.004); r.Carded(0.003); // One slow moment of the card is kept free for some seconds, and was in time.
        Assert.InRange(Run(r, 200, 0.004, 0.0005), 0.004, Period - 0.007 - Rest.Least);
        Assert.True(Run(r, 600, 0.004, 0.0005) > 0.009);
    }

    [Fact]
    public void EveryLatePictureLeavesMoreRoom()
    {
        var r = new Rest();
        var before = Run(r, 1000, 0.004, 0.001);
        var pause = 600;
        for (var i = 0; i < 6; i++, pause *= 2)
        {
            r.Missed();
            Assert.Equal(0, Run(r, pause, 0.004, 0.001));
            var now = Run(r, 1000, 0.004, 0.001);
            Assert.InRange(now, Period - 0.005 - Rest.Spare - 0.0001, before);
            before = now;
        }
        Assert.InRange(before, Period - 0.005 - Rest.Spare - 0.0001, Period - 0.005 - Rest.Spare + 0.0001); // Never more than it was as a guess.
    }

    [Fact]
    public void APictureThatIsTooSlowByItselfIsNotTheFaultOfTheRest()
    {
        var r = new Rest();
        Run(r, 1000, 0.004, 0.001);
        r.Before(Period); r.Took(0.02);
        r.Missed(); // The screen says so too.
        Assert.Equal(0, Run(r, 200, 0.004, 0.001)); // As long as it counts.
        Assert.True(Run(r, 400, 0.004, 0.001) > 0.008); // Not for ten seconds and more.
    }

    [Fact]
    public void APictureThatTookTooLongWithTheRestCountsAsMissed()
    {
        var r = new Rest();
        Run(r, 1000, 0.004);
        r.Took(0.012); // Alone it would have been in time.
        Assert.Equal(0, Run(r, 600, 0.004));
        Assert.True(Run(r, 1000, 0.004) > 0.007);
    }
}
