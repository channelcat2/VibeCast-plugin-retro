using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace VibeCast.Retro.Far;

/// <summary>The picture and the sound of a game that runs somewhere else, made of what comes over the line. <see cref="Put"/> may be called on any thread, the rest on the one that draws.</summary>
/// <param name="number">What stands for this VibeCast in the pictures.</param>
/// <param name="whole">The next picture has to stand on its own, or nothing can be seen.</param>
internal sealed class Distant(Func<byte?> number, Action whole, Action<string> log) : IDisposable
{
    private readonly ConcurrentQueue<byte[]> _came = new();
    private Decoder? _decoder;
    private Audio? _audio;
    private int _rate;
    private SoundFilter? _filter;
    private SoundChoice? _mode;
    private Audio.Hidden _hidden;
    /// <summary>Whether surround is looked for in the stereo that comes, and what happens when some is found.</summary>
    public Audio.Hidden Hidden { get; set; }
    public event Action? Surrounds;
    private long _wished;
    private volatile Held[] _holds = [];
    private volatile Action? _wake;
    private uint _answered;
    private int _volume = 100;

    /// <summary>Called when something has come.</summary>
    public Action? Wake { set => _wake = value; }
    public byte[] Picture { get; private set; } = [];
    public (int W, int H) Size { get; private set; }
    public float Aspect { get; private set; } = 1;
    public bool Empty => _came.IsEmpty;
    /// <summary>What each player holds there.</summary>
    public Held[] Holds => _holds;
    public long Pictures { get; private set; }
    public long Behind { get; private set; }
    /// <summary>From a button here to the picture that answers it, in milliseconds. 0 while that is not known.</summary>
    public int Delay => _delay;
    private volatile int _delay;

    /// <summary>A picture, a sound, or what the players hold.</summary>
    public void Put(byte[] m)
    {
        if (m.Length == 0) return;
        if (m[0] == Msg.Holds) { if (Msg.TryPads(m, out _, out _, out var held)) _holds = held; return; } // It comes just before the picture it belongs to.
        if (m[0] is not (Msg.Whole or Msg.Part or Msg.Sound)) return;
        if (_came.Count > 600) _came.Clear(); // Nobody looks.
        _came.Enqueue(m);
        _wake?.Invoke();
    }

    /// <summary>Another game, or the same one from another place: what is still here belongs to the one before.</summary>
    public void Clear() { _came.Clear(); _again = true; }
    private volatile bool _again;

    /// <summary>Works out what has come and plays its sound. How many pictures there were; the last one is in <see cref="Picture"/>.</summary>
    public int Next(bool silent, SoundFilter? filter, SoundChoice mode, int volume = 100)
    {
        var fresh = 0;
        if (_again) { _again = false; _decoder?.Dispose(); _decoder = null; }
        while (_came.TryDequeue(out var m))
        {
            if (m[0] == Msg.Sound)
            {
                if (!Msg.TrySound(m, out var sound, out var of) || silent) continue;
                if (of != _rate || _audio is null)
                {
                    _audio?.Dispose();
                    _audio = new Audio(_rate = of, log, 0.07);
                    (_filter, _mode, _volume, _hidden) = (null, null, 100, Audio.Hidden.No);
                    _audio.Found = () => { Hidden = _hidden = Audio.Hidden.Yes; Surrounds?.Invoke(); };
                    _audio.Play(true);
                }
                if (filter != _filter) _audio.Filter(_filter = filter);
                if (mode != _mode) _audio.Mode(_mode = mode);
                if (Hidden is var hidden && hidden != _hidden) _audio.Hide(_hidden = hidden);
                if (volume != _volume) _audio.Volume(_volume = volume);
                unsafe { fixed (short* s = sound) _audio.Add(s, sound.Length / 2); }
                _audio.Steer(1);
                continue;
            }
            if (!Msg.TryPicture(m, number(), out var fit, out var shape, out var answer, out var at)) continue;
            if (_decoder is null || _decoder.Fit != fit)
            {
                if (m[0] != Msg.Whole)
                {
                    if (Environment.TickCount64 - _wished > 300) { _wished = Environment.TickCount64; whole(); }
                    continue;
                }
                _decoder?.Dispose();
                _decoder = null;
                _decoder = new Decoder(fit);
                Size = fit.Shown;
                Picture = new byte[Size.W * Size.H * 4];
            }
            try { if (!_decoder.Decode(m.AsSpan(at), Picture)) continue; }
            catch (COMException e)
            {
                // The next one that stands on its own begins anew.
                log($"a picture from afar can't be read: {e.HResult:X8}");
                _decoder.Dispose();
                _decoder = null;
                continue;
            }
            Aspect = shape;
            fresh++;
            Pictures++;
            if (answer is { } a) Answered(a);
        }
        if (fresh > 1) Behind += fresh - 1;
        return fresh;
    }

    /// <summary>The sound stops at once, and begins again with the next that comes.</summary>
    public void Quiet() { _audio?.Dispose(); _audio = null; }

    /// <summary>The first picture that knows of these buttons tells how long the whole way takes.</summary>
    private void Answered(uint stamp)
    {
        if (stamp == _answered || stamp == 0) return;
        _answered = stamp;
        var took = (int)(Now - stamp);
        if (took is < 0 or > 60_000) return;
        _delay = _delay == 0 ? took : (_delay * 7 + took) / 8;
    }
    public static uint Now => (uint)(System.Diagnostics.Stopwatch.GetTimestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency) | 1;

    public void Dispose() { _decoder?.Dispose(); _decoder = null; Quiet(); }
}
