namespace VibeCast.Retro;

/// <summary>
/// How long the game may rest before it works out its next picture. The controllers are read right before that, so a picture that is ready just in time
/// shows what was pressed sooner than one that is ready early and waits. Whatever was needed at most in the last seconds is kept free, and some more.
/// </summary>
internal sealed class Rest
{
    /// <summary>For the graphics card, which goes on with the filter after the processor is done, and for whatever else comes up. For where nobody knows how long the card needs.</summary>
    internal const double Spare = 0.005;
    /// <summary>For whatever else comes up, when the time of the graphics card is known and kept free as well. It grows with every picture that was late for it.</summary>
    internal const double Least = 0.0025;
    private const double Step = 0.0008;
    private double _spare = Least;
    private readonly double[] _card = new double[Seen];
    private int _cardAt, _cards;
    private double _last;
    private const int Seen = 240;
    private readonly double[] _took = new double[Seen];
    private static readonly bool Off = Environment.GetEnvironmentVariable("VIBECAST_RETRO_REST") == "0"; // To compare.
    private int _at, _count, _wait, _again = 600;
    private double _now, _period;

    /// <summary>In seconds, for a picture that has this long.</summary>
    public double Before(double period)
    {
        _period = period;
        if (_wait > 0 || Off) { _wait--; return _now = 0; }
        if (_count < Seen) return _now = 0;
        var left = Math.Clamp(period - _took.Max() - (_cards < Seen ? Spare : _card.Max() + _spare), 0, period * 0.6);
        return _now = Math.Min(left, _now + 0.00005); // More only little by little, and less at once.
    }

    /// <summary>So long the last picture took, without the rest.</summary>
    public void Took(double seconds)
    {
        _took[_at] = seconds;
        _at = (_at + 1) % Seen;
        if (_count < Seen) _count++;
        _last = seconds;
        if (_now + seconds > _period) Missed(); // Not every screen says when it showed a picture.
    }

    /// <summary>So long the graphics card went on with the last picture after that. Told before the next one begins, if at all.</summary>
    public void Carded(double seconds)
    {
        _card[_cardAt] = seconds;
        _cardAt = (_cardAt + 1) % Seen;
        if (_cards < Seen) _cards++;
        _last += seconds;
        if (_now + _last > _period) Missed();
    }

    /// <summary>A picture came too late for its refresh. If it was for resting, there is none for a while, and each time for longer.</summary>
    public void Missed()
    {
        if (_now <= 0) return;
        // It took too long by itself, and would have been late without any rest. The next ones have less, as it counts among those of the last seconds.
        if (_last > _period) { _now = 0; return; }
        _spare = Math.Min(_spare + Step, Spare);
        (_now, _wait) = (0, _again);
        _again = Math.Min(_again * 2, 36000);
    }
}
