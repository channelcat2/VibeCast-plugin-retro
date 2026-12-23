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
