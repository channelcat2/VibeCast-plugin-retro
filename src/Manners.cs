namespace VibeCast.Retro;

/// <summary>
/// How fast something may be sent while a film or a game is on. It asks the server something small twice a second. When that takes longer
/// to get there, the line is full and whatever else is on it would have to wait: it sends less at once, and stays below that speed for a while.
/// A film fills the line by itself now and then, so it never goes below what it began with unless even that does not get through
/// or the line stays full.
/// </summary>
/// <param name="start">Bytes a second to begin with, a fair part of the line.</param>
internal sealed class Manners(double start, Func<long>? clock = null)
{
    internal const double Least = 64 << 10, Most = 60 << 20;
    /// <summary>So many milliseconds more than at best is late, and so many are too late to wait for a second one.</summary>
    private const int Late = 40, TooLate = 150;
    private readonly Func<long> _clock = clock ?? (() => Environment.TickCount64);
    private readonly Lock _lock = new();
    private int _best = int.MaxValue, _calm;
    private long _heard = -1, _until, _slowed, _since = -1, _sent;
    private double _top = Most;

    private double Fair => Math.Clamp(start, Least, Most);
    /// <summary>One was late, which can happen. The next is wanted soon.</summary>
    public bool Unsure { get; private set; }
    /// <summary>So many bytes a second.</summary>
    public double Rate { get; private set; } = Math.Clamp(start, Least, Most);
    /// <summary>Small enough that nothing waits long behind one.</summary>
    public int Piece => (int)Math.Clamp(Rate / 50, 8 << 10, 1 << 17);

    /// <summary>No answer came for so many milliseconds.</summary>
    public void Lost(int ms) { lock (_lock) Heard((_best == int.MaxValue ? 0 : _best) + ms); }

    /// <summary>The question took so many milliseconds to get there. Only how much that changes counts, so the clocks need not agree.</summary>
    /// <param name="both">The time is that of the answer too. It may be late only because of a film that comes, so this alone never takes the fair part away.</param>
    public void Heard(int ms, bool both = false)
    {
        lock (_lock)
        {
            var now = _clock();
            var went = _heard >= 0 && now > _heard ? _sent * 1000.0 / (now - _heard) : 0;
            _best = Math.Min(_best, ms);
            if (ms <= _best + Late)
            {
                (Unsure, _since, _heard, _sent) = (false, -1, now, 0);
                // Feels its way up again, in longer steps the longer all goes well.
                if (_top < Most && now - _slowed > 15_000) (_top, _slowed) = (Math.Min(Most, _top * (1 + Math.Min(0.5, 0.04 * ++_calm))), now);
                // Being allowed more than it can send would only make it slow to give way.
                if (went > Rate * 0.7) Rate = Math.Min(Rate * 1.15, Math.Max(Least, _top));
                return;
            }
            if (_since < 0) _since = now;
            // It hardly sends anything by now, so it is not what makes the way longer.
            if (now - _since > 10_000 && Rate <= Math.Max(Least, Fair / 4)) { (_best, _since, Unsure, _top, Rate, _heard, _sent) = (ms, -1, false, Most, Fair, now, 0); return; }
            if (!Unsure && ms <= _best + TooLate) { Unsure = true; return; }
            (Unsure, _heard, _sent) = (false, now, 0);
            var was = went > 0 ? Math.Min(Rate, went) : Rate;
            var least = went < Rate * 0.8 ? Least : !both && now - _since > 3000 ? Math.Max(Least, Fair / 4) : Fair;
            // What was sent before is still on its way for a moment. That says nothing about the speed since.
            if (_top >= Most || now - _slowed > 5000) _top = Math.Max(least, was * 0.85);
            else if (least < Fair) _top = Math.Min(_top, Math.Max(Least, was));
            (Rate, _slowed, _calm) = (Math.Max(Math.Min(least, Rate), was * (ms > _best + TooLate ? 0.35 : 0.6)), now, 0);
        }
    }

    /// <summary>How many milliseconds to wait after so many bytes.</summary>
    public int After(int bytes)
    {
        lock (_lock)
        {
            var now = _clock();
            _sent += bytes;
            // Windows wakes it a little late each time, which it may catch up on.
            _until = Math.Max(_until, now - 40) + (long)(bytes * 1000.0 / Rate);
            return (int)Math.Clamp(_until - now, 0, 5000);
        }
    }
}
