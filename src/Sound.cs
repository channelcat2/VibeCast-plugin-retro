namespace VibeCast.Retro;

/// <summary>How a loudspeaker, a tape or a film changes sound. Frequencies are in Hz, and what is not given changes nothing.</summary>
internal sealed record SoundFilter(string Id, string Name, string Help)
{
    /// <summary>Below Low and above High there is hardly any sound.</summary>
    public double Low { get; init; } = 30;
    public double High { get; init; } = 16000;
    /// <summary>1 is stereo, 0 one loudspeaker.</summary>
    public double Width { get; init; } = 1;
    /// <summary>How soon loud sound is rounded off.</summary>
    public double Drive { get; init; }
    /// <summary>What the case makes louder: where, how narrowly and by how many dB.</summary>
    public (double Hz, double Q, double Db)[] Rings { get; init; } = [];
    /// <summary>What comes back from its walls: after how many ms, and how loud.</summary>
    public (double Ms, double Much)[] Walls { get; init; } = [];
    /// <summary>How unevenly a tape or a film runs. 1 is a worn one.</summary>
    public double Wow { get; init; }
    public double Hiss { get; init; }
    /// <summary>How far loud and quiet are brought together, from 0 to 1.</summary>
    public double Level { get; init; }

    public static IReadOnlyList<SoundFilter> All { get; } =
    [
        new("stereo", "Stereo television", "The two loudspeakers of a good television, close together.") { Low = 85, High = 12500, Width = 0.55, Drive = 0.4, Rings = [(150, 1, 4), (3000, 0.8, 2.5)], Walls = [(1.7, 0.12)] },
        new("tv", "Living room television", "One loudspeaker in a plastic case.") { Low = 130, High = 9000, Width = 0, Drive = 0.8, Rings = [(210, 1.4, 5), (2600, 0.9, 4)], Walls = [(2.3, 0.2), (4.1, 0.1)] },
        new("portable", "Old portable television", "A tiny loudspeaker that rattles a little.") { Low = 300, High = 4800, Width = 0, Drive = 2.2, Rings = [(950, 1.2, 7), (3100, 2, 4)], Walls = [(1.3, 0.25)], Hiss = 0.0015 },
        new("arcade", "Arcade cabinet", "A big loudspeaker in a wooden box: deep, loud and a little hollow.") { Low = 60, High = 7500, Width = 0, Drive = 1.6, Rings = [(115, 1.1, 6), (1900, 1, 3)], Walls = [(3.1, 0.3), (6.7, 0.2), (11.3, 0.12)] },
        new("computer", "Computer speakers", "Small boxes beside a monitor, clear but without depth.") { Low = 170, High = 13000, Drive = 0.4, Rings = [(320, 1, 3), (4200, 1, 3)] },
        new("handheld", "Handheld", "The little loudspeaker of a handheld.") { Low = 480, High = 7500, Width = 0, Drive = 1.8, Rings = [(1500, 1, 5), (4000, 2, 4)] },
        new("tape", "Video tape", "The sound of a tape: dull, with some hiss, and never quite at the same speed.") { Low = 70, High = 8000, Width = 0.7, Drive = 0.9, Rings = [(110, 1, 2)], Wow = 0.6, Hiss = 0.003 },
        new("film", "Old film", "The narrow sound of an old film in the cinema.") { Low = 150, High = 5200, Width = 0, Drive = 1.3, Rings = [(1400, 0.8, 4)], Walls = [(17, 0.14), (31, 0.09)], Wow = 0.35, Hiss = 0.003 },
        new("night", "Late night", "Loud parts are quieter and quiet ones louder, with less bass for the neighbours.") { Low = 110, High = 16000, Level = 0.7 },
    ];

    public const string Off = "off", Match = "match";

    /// <summary>The sound that belongs to a picture. Null when none does.</summary>
    public static SoundFilter? For(FilterChoice picture)
    {
        var id = (picture.Filter, picture.Preset) switch
        {
            ("crt", "trinitron") => "stereo", ("crt", "arcade") => "arcade", ("crt", "old") => "portable", ("crt", "computer") => "computer",
            ("crt", "studio") => null, // Straight from the console, as its picture.
            ("crt", _) => "tv", ("handheld", _) => "handheld", ("vhs", _) => "tape", ("grain" or "mono", _) => "film", ("evening", _) => "night", _ => null,
        };
        return All.FirstOrDefault(f => f.Id == id);
    }

    /// <param name="chosen">"off", "match" or the name of one.</param>
    public static SoundFilter? Of(string? chosen, FilterChoice picture) => chosen == Match ? For(picture) : All.FirstOrDefault(f => f.Id == chosen);
}

/// <summary>A filter at work on the sound of one game. Used by one thread.</summary>
internal sealed class SoundRun
{
    private const int Most = 4096; // Samples that walls and tapes look back. A power of two.
    private readonly SoundFilter _f;
    private readonly double _rate, _attack, _release;
    private readonly Step[] _steps;
    private readonly double[] _state; // Two for each step and side.
    private readonly (int Back, double Much)[] _walls;
    private readonly double[][] _past = [new double[Most], new double[Most]], _tape = [new double[Most], new double[Most]];
    private readonly Random _random = new(1);
    private double _gain = 1, _loud, _time, _hiss;
    private int _at;

    private readonly record struct Step(double B0, double B1, double B2, double A1, double A2)
    {
        /// <summary>The usual formulas of R. Bristow-Johnson. Kind 0 lets high sound through, 1 low sound, 2 rings.</summary>
        public static Step Of(int kind, double hz, double q, double db, double rate)
        {
            var w = 2 * Math.PI * Math.Min(hz, rate * 0.45) / rate;
            var (c, a) = (Math.Cos(w), Math.Sin(w) / (2 * q));
            var g = Math.Pow(10, db / 40);
            var (b0, b1, b2, a0, a1, a2) = kind switch
            {
                0 => ((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + a, -2 * c, 1 - a),
                1 => ((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + a, -2 * c, 1 - a),
                _ => (1 + a * g, -2 * c, 1 - a * g, 1 + a / g, -2 * c, 1 - a / g),
            };
            return new(b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0);
        }
    }

    public SoundRun(SoundFilter filter, int rate) : this(filter, rate, true) { }

    private SoundRun(SoundFilter f, int rate, bool even)
    {
        (_f, _rate) = (f, rate);
        // Two steps in a row fall off quickly without a bump before.
        _steps = [Step.Of(0, f.Low, 0.541, 0, rate), Step.Of(0, f.Low, 1.307, 0, rate), .. f.Rings.Select(r => Step.Of(2, r.Hz, r.Q, r.Db, rate)), Step.Of(1, f.High, 0.541, 0, rate), Step.Of(1, f.High, 1.307, 0, rate)];
        _state = new double[_steps.Length * 4];
        _walls = [.. f.Walls.Select(w => (Math.Clamp((int)(w.Ms * rate / 1000), 1, Most - 1), w.Much))];
        (_attack, _release) = (1 - Math.Exp(-1 / (0.004 * rate)), 1 - Math.Exp(-1 / (0.25 * rate)));
        if (even) _gain = Even(f, rate);
    }

    /// <summary>Makes a filter as loud as no filter, tried with noise that has about as much of each pitch as music.</summary>
    private static double Even(SoundFilter f, int rate)
    {
        var random = new Random(3);
        var sound = new short[rate & ~1]; // Half a second of both sides. The Genesis has an odd rate.
        double a = 0, b = 0, c = 0, before = 0, after = 0;
        for (var i = 0; i < sound.Length; i += 2)
        {
            var w = random.NextDouble() * 2 - 1;
            (a, b, c) = (0.99765 * a + w * 0.0990460, 0.96300 * b + w * 0.2965164, 0.57000 * c + w * 1.0526913);
            sound[i] = sound[i + 1] = (short)Math.Clamp((a + b + c + w * 0.1848) * 1600, -32000, 32000);
        }
        for (var i = sound.Length / 4; i < sound.Length; i++) before += (double)sound[i] * sound[i];
        new SoundRun(f, rate, false).Work(sound);
        for (var i = sound.Length / 4; i < sound.Length; i++) after += (double)sound[i] * sound[i];
        return Math.Clamp(Math.Sqrt(before / Math.Max(after, 1)), 0.4, 3);
    }

    /// <summary>Changes sound in its place. Left and right take turns.</summary>
    public void Work(Span<short> sound)
    {
        for (var i = 0; i + 1 < sound.Length; i += 2)
        {
            double l = sound[i] / 32768.0, r = sound[i + 1] / 32768.0;
            if (_f.Level > 0)
            {
                var now = Math.Max(Math.Abs(l), Math.Abs(r));
                _loud += (now - _loud) * (now > _loud ? _attack : _release);
                var much = Math.Pow(Math.Max(_loud, 0.02) / 0.15, -_f.Level * 0.7);
                (l, r) = (l * much, r * much);
            }
            var (mid, side) = ((l + r) / 2, (l - r) / 2 * _f.Width);
            (l, r) = (Side(mid + side, 0), Side(mid - side, 1));
            if (_f.Hiss > 0)
            {
                var white = _random.NextDouble() * 2 - 1;
                _hiss += (white - _hiss) * 0.55;
                (l, r) = (l + _hiss * _f.Hiss, r + _hiss * _f.Hiss);
            }
            sound[i] = Whole(l * _gain);
            sound[i + 1] = Whole(r * _gain);
            _at = (_at + 1) & (Most - 1);
            _time += 1 / _rate;
        }
    }

    private double Side(double v, int side)
    {
        var s = side * 2;
        for (var n = 0; n < _steps.Length; n++, s += 4)
        {
            ref readonly var p = ref _steps[n];
            var y = p.B0 * v + _state[s];
            _state[s] = p.B1 * v - p.A1 * y + _state[s + 1] + 1e-20; // Never quite nothing, for numbers close to it are slow.
            _state[s + 1] = p.B2 * v - p.A2 * y;
            v = y;
        }
        if (_f.Drive > 0) v = Math.Tanh(v * _f.Drive) / _f.Drive;
        if (_walls.Length > 0)
        {
            var past = _past[side];
            past[_at] = v;
            foreach (var (back, much) in _walls) v += past[(_at - back) & (Most - 1)] * much;
        }
        if (_f.Wow > 0)
        {
            var tape = _tape[side];
            tape[_at] = v;
            var back = 60 + _f.Wow * _rate / 48000 * (32 * Math.Sin(_time * 2 * Math.PI * 0.63) + 9 * Math.Sin(_time * 2 * Math.PI * 1.9 + 1) + 1.1 * Math.Sin(_time * 2 * Math.PI * 7.3));
            var whole = (int)back;
            v = tape[(_at - whole) & (Most - 1)] + (tape[(_at - whole - 1) & (Most - 1)] - tape[(_at - whole) & (Most - 1)]) * (back - whole);
        }
        return v;
    }

    /// <summary>Rounds off what is too loud instead of cutting it.</summary>
    private static short Whole(double v)
    {
        var a = Math.Abs(v);
        if (a > 0.8) v = Math.Sign(v) * (0.8 + 0.2 * Math.Tanh((a - 0.8) / 0.2));
        return (short)Math.Clamp(Math.Round(v * 32767), -32768, 32767);
    }
}
