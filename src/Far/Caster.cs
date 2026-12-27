using VibeCast.Core;

namespace VibeCast.Retro.Far;

/// <summary>What a game that runs here needs to know of a party: where its picture and sound go, and what the others hold.</summary>
internal interface IShares
{
    /// <summary>Which player of the game a controller here is, by its own number, or -1 while it only watches.</summary>
    int Mine(int player);
    /// <summary>Which player the keyboard and the remote here are.</summary>
    int Keys { get; }
    /// <summary>Adds what the others hold to what is held here.</summary>
    void Read(Span<int> held, (float X, float Y, float OtherX, float OtherY)[] sticks, int? frame = null, (float L, float R)[]? triggers = null);
    /// <summary>Tells the others what each player holds.</summary>
    void Show(ReadOnlySpan<Held> players);
    void Heard(ReadOnlySpan<short> sound, int rate);
    void Seen(byte[] picture, int w, int h, float aspect, double fps);
    void Shake(int player, float strong, float weak);
    /// <summary>For the game's thread, when somebody else runs the game at the same time.</summary>
    Leading? Lead => null;
    IReadOnlyCollection<(byte Guest, int Lead)> Leads => [];
    List<Side> Sides => [];
}

/// <summary>Makes the video of a game that runs here and sends it with its sound. The game's own thread only copies; the work is done on another.</summary>
/// <param name="open">Somebody can get it.</param>
/// <param name="waiting">Pictures that wait to be sent.</param>
/// <param name="answers">Which buttons of each VibeCast the game has taken.</param>
internal sealed class Caster : IDisposable
{
    /// <summary>Pictures that may wait before some are left out.</summary>
    private const int Waiting = 6;
    private readonly Func<bool> _open;
    private readonly Func<int> _waiting;
    private readonly Func<List<(byte, uint)>> _answers;
    private readonly Action<byte[]> _send;
    private readonly Action<string> _log;
    private readonly AutoResetEvent _wake = new(false);
    private readonly Lock _gate = new();
    private readonly Thread _thread;
    private volatile bool _end, _whole;
    private byte[] _next = [], _now = [];
    private (int W, int H, float Aspect, double Fps) _size;
    private List<(byte Number, uint Stamp)> _stamps = [];
    private bool _fresh;
    private short[] _sound = new short[1 << 16];
    private int _heard, _rate;
    private Pace? _pace;

    public Caster(Func<bool> open, Func<int> waiting, Func<List<(byte, uint)>> answers, Action<byte[]> send, Action<string> log)
    {
        (_open, _waiting, _answers, _send, _log) = (open, waiting, answers, send, log);
        _thread = new(Run) { IsBackground = true, Name = "Shared game" };
        _thread.Start();
    }

    /// <summary>The next picture stands on its own.</summary>
    public void Whole() { _whole = true; _wake.Set(); }
    /// <summary>Somebody said how late a picture came.</summary>
    public void Late(byte who, int ms) { lock (_gate) _pace?.Late(who, ms); }
    public void Gone(byte who) { lock (_gate) _pace?.Gone(who); }

    public void Heard(ReadOnlySpan<short> sound, int rate)
    {
        lock (_wake)
        {
            if (_rate != rate) (_rate, _heard) = (rate, 0);
            if (_heard + sound.Length > _sound.Length) _heard = 0; // Nobody has taken it for long.
            sound[..Math.Min(sound.Length, _sound.Length)].CopyTo(_sound.AsSpan(_heard));
            _heard += Math.Min(sound.Length, _sound.Length);
        }
        _wake.Set();
    }

    public void Seen(byte[] picture, int w, int h, float aspect, double fps)
    {
        if (w <= 0 || h <= 0 || w > 4096 || h > 4096 || picture.Length < w * h * 4) return;
        var answers = _answers();
        lock (_wake)
        {
            _stamps = answers;
            if (_next.Length != w * h * 4) _next = new byte[w * h * 4];
            Buffer.BlockCopy(picture, 0, _next, 0, _next.Length);
            (_size, _fresh) = ((w, h, aspect, fps), true);
        }
        _wake.Set();
    }

    /// <summary>What was seen and heard before counts no more, for the game was somewhere else since.</summary>
    public void Clear() { lock (_wake) (_heard, _fresh, _size) = (0, false, default); _whole = true; }

    private void Run()
    {
        Encoder? encoder = null;
        var sound = new short[_sound.Length];
        var skips = false;
        try
        {
            while (!_end)
            {
                _wake.WaitOne(200);
                if (_end) return;
                int heard, rate;
                (int W, int H, float Aspect, double Fps) size;
                bool fresh;
                List<(byte, uint)> answers;
                lock (_wake)
                {
                    answers = _stamps;
                    (heard, rate, _heard) = (_heard, _rate, 0);
                    _sound.AsSpan(0, heard).CopyTo(sound);
                    (size, fresh, _fresh) = (_size, _fresh, false);
                    if (fresh) (_now, _next) = (_next, _now);
                }
                if (!_open()) { skips = true; continue; }
                if (heard > 0) _send(Msg.Heard(sound.AsSpan(0, heard), rate));
                if (size.W == 0 || !fresh && !_whole) continue;
                if (_waiting() > Waiting) { skips = true; lock (_gate) _pace?.Lost(); }
                if (skips && _waiting() > 1) continue; // It has to catch up first.
                var fit = VideoSize.Of(size.W, size.H);
                if (encoder?.Fit != fit)
                {
                    encoder?.Dispose();
                    encoder = null;
                    lock (_gate) _pace = new(fit.Rate);
                    encoder = new(fit, size.Fps is > 10 and < 200 ? size.Fps : 60, fit.Rate);
                    skips = true;
                }
                int most;
                lock (_gate) most = _pace!.Next(Environment.TickCount64);
                encoder.Take(most);
                var whole = skips || _whole;
                (_whole, skips) = (false, false);
                if (encoder.Encode(_now, whole) is { } video) _send(Msg.Picture(whole, size.W, size.H, size.Aspect, answers, video));
            }
        }
        catch (Exception e) { _log($"the game can't be shared: {e.Message}"); }
        finally { encoder?.Dispose(); }
    }

    public void Dispose()
    {
        _end = true;
        _wake.Set();
        _thread.Join(2000);
    }
}
