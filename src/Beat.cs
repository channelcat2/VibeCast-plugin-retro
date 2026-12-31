namespace VibeCast.Retro;

/// <summary>
/// When the next picture of a game is due, and how many may wait for the screen. With one, a game answers at once, but every picture that takes a little
/// too long misses its refresh, although the next ones are quick: the game stutters, and its sound runs dry. So when that happens again and again, one
/// more may wait, which was made while there was time. The game then answers a picture later, until it has been quick enough for a while.
/// </summary>
internal sealed class Beat
{
    private const int Often = 3;
    private const double Within = 5, Apart = 0.25, Longest = 600;
    private readonly Queue<double> _misses = new();
    private double _due, _needed, _counted = -1, _calm = 60;

    /// <summary>One more picture may wait.</summary>
    public bool Two { get; private set; }
    /// <summary>How often that began.</summary>
    public int Times { get; private set; }

    /// <summary>From now on, whatever was before.</summary>
    public void Begin(double now) => _due = now;

    /// <summary>
    /// The picture is not begun sooner. That is the clock's pace; and with the screen a guard, for a window that isn't on it is never waited for. When two
    /// may wait, the second is made right after the first.
    /// </summary>
    public double Gate(double period, bool locked) => locked ? _due - period * (Two ? 1.25 : 0.25) : _due;

    public double Behind(double now) => now - _due;
    public bool Late(double now, double period) => Behind(now) > period * 0.9;

    /// <summary>
    /// Whether the console does one step that nobody sees after a picture that took too long, so that the music and the game never fall behind. Also while
    /// the game is still on the television of the room and goes by the clock: there the time was lost for good, and the sound ran dry.
    /// </summary>
    /// <param name="hungry">Less sound waits than should.</param>
    public bool Catches(double now, double period, bool hungry) => hungry && Late(now, period) && Behind(now) < period * 4;

    /// <summary>The console did one step that nobody saw, and it is this late then.</summary>
    public void Caught(double now, double period)
    {
        _due += period;
        if (now - _due > period * 1.5) _due = now;
        _due += period;
    }

    /// <summary>A picture is begun.</summary>
    /// <param name="behind">How late it was, as it was told before.</param>
    public void Next(double now, double behind, double period, bool locked)
    {
        if (behind > period * 0.9) _due = now;
        else if (locked) _due += Math.Max(behind, -period * 0.25) * 0.02; // Nobody knows exactly how often the screen is drawn.
        _due += period;
    }

    /// <summary>A picture came a refresh too late.</summary>
    public void Missed(double now)
    {
        var alone = now - _counted >= Apart;
        _needed = now;
        if (Two || !alone) return; // One long halt makes some pictures late, and that is not again and again.
        _counted = now;
        _misses.Enqueue(now);
        while (_misses.Peek() < now - Within) _misses.Dequeue();
        if (_misses.Count < Often) return;
        _misses.Clear();
        (Two, Times) = (true, Times + 1);
    }

    /// <summary>So long a picture took, with the graphics card. True when from now on only one may wait again.</summary>
    public bool Took(double now, double seconds, double period)
    {
        if (!Two) return false;
        if (seconds > period * 0.9) _needed = now;
        if (now - _needed < _calm) return false;
        _calm = Math.Min(_calm * 2, Longest); // Each change can be felt, so there are ever fewer.
        Two = false;
        return true;
    }
}

/// <summary>For the log: which pictures took too long, when, and what for. A game that stutters now and then can't be understood from averages.</summary>
internal sealed class Slowest
{
    /// <param name="At">In seconds since the game began.</param>
    /// <param name="Extra">For a step that nobody saw, before it.</param>
    /// <param name="Since">Since the picture before it was begun, which also has what is in none of the others. All these in ms.</param>
    internal readonly record struct One(double At, double Emulator, double Card, double Drawing, double Extra, double Since)
    {
        public double All => Emulator + Drawing + Extra;
        public override string ToString() => FormattableString.Invariant($"{At:0.0} s: {All:0} ms (emulator {Emulator:0}, graphics card {Card:0} of it, drawing {Drawing:0}, catching up {Extra:0}, {Since:0} after the one before)");
    }

    private const int Most = 8;
    private static readonly int[] Steps = [12, 17, 25, 50];
    private readonly int[] _over = new int[Steps.Length];
    private readonly List<One> _worst = [], _dry = [];
    private int _drops;

    /// <param name="drops">How often the sound ran dry until now.</param>
    public void Add(One one, int drops)
    {
        for (var i = 0; i < Steps.Length; i++) if (one.All > Steps[i]) _over[i]++;
        if (drops < _drops) _drops = 0; // The sound began anew.
        if (drops > _drops && _dry.Count < Most) _dry.Add(one);
        _drops = drops;
        if (one.All <= Steps[1] || _worst.Count == Most && one.All <= _worst[^1].All) return;
        if (_worst.Count == Most) _worst.RemoveAt(Most - 1);
        var at = _worst.FindIndex(w => w.All < one.All);
        _worst.Insert(at < 0 ? _worst.Count : at, one);
    }

    public override string ToString() => $"pictures over {string.Join(", ", Steps.Select((s, i) => $"{s} ms: {_over[i]}"))}"
        + (_worst.Count > 0 ? $"; slowest at {string.Join(", ", _worst)}" : "") + (_dry.Count > 0 ? $"; sound first late at {string.Join(", ", _dry)}" : "");
}
