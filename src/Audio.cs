using SDL;
using static SDL.SDL3;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>
/// The sound of a game. The game runs with the screen, whose clock is never quite that of the sound card. So the sound is played a hair faster
/// or slower, far less than anybody can hear, to keep the same little amount waiting: it never crackles and never falls behind.
/// </summary>
internal sealed unsafe class Audio : IDisposable
{
    private const double Most = 0.004;
    /// <summary>Seconds of sound that should wait.</summary>
    private double _wanted;
    private const double Safe = 0.085;
    private long _troubled = long.MinValue / 2; // When it last had too little.
    private readonly SDL_AudioStream* _stream;
    private int _second; // Bytes in one, as they go into the stream.
    private double _level, _ratio = 1;
    private readonly int _rate;
    private SoundFilter? _filter;
    private SoundRun? _run;
    private SoundChoice _mode = new();
    private Spread? _spread;
    private short[] _work = [];
    private readonly short[] _last; // The last seconds as the game made them, to try a filter on.
    private long _heard;
    private bool _playing, _trying;
    private readonly Mend _mend;
    private readonly Lock _gate = new();
    private readonly Thread? _guard;
    private volatile bool _over;
    private double _least = 0.02; // Seconds that have to wait, so that the sound card always finds some.
    private short[]? _cut; // The beginning of what was left out.
    private int _dry, _left;
    private long _came; // When the game was last done with a picture.

    /// <param name="wanted">Seconds of sound that should wait. More for what comes from far, which does not come evenly.</param>
    public Audio(int rate, Action<string> log, double wanted = 0.045)
    {
        _wanted = _level = wanted;
        (_rate, _second, _last, _mend) = (rate, rate * 4, new short[rate * 2 * 3], new(rate));
        if (Environment.GetEnvironmentVariable("VIBECAST_RETRO_QUIET") == "1") SDL_SetHint(SDL_HINT_AUDIO_DRIVER, "dummy"); // For checks.
        SDL_SetHint(SDL_HINT_AUDIO_DEVICE_STREAM_NAME, "VibeCast");
        if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO)) { log($"no sound: {SDL_GetError()}"); return; }
        var spec = new SDL_AudioSpec { format = SDL_AudioFormat.SDL_AUDIO_S16LE, channels = 2, freq = rate };
        _stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &spec, null, 0);
        if (_stream is null) { log($"no sound: {SDL_GetError()}"); return; }
        Look();
        _guard = new Thread(Guard) { IsBackground = true, Name = "Retro sound", Priority = ThreadPriority.Highest };
        _guard.Start();
    }

    /// <summary>How many speakers Windows has for this sound. 2 also when that isn't known.</summary>
    public int Speakers { get; private set; } = 2;

    /// <summary>Seconds of sound that wait, and how much faster than usual it plays.</summary>
    public (double Waiting, double Ratio) State => (_level, _ratio);
    /// <summary>How often the game had no sound in time, and how often some had to be left out because there was too much.</summary>
    public (int Dry, int Left) Trouble => (_dry, _left);

    /// <summary>Less sound waits than should, so some more is welcome.</summary>
    public bool Short => _stream is not null && Waiting < _wanted;

    private double Waiting => (double)SDL_GetAudioStreamQueued(_stream) / _second;

    public void Add(short* data, int frames)
    {
        _came = Environment.TickCount64;
        if (_stream is null || frames == 0) return;
        lock (_gate)
        {
            if (_trying) { _trying = false; SDL_ClearAudioStream(_stream); _mend.Heard(new short[_rate]); }
            var sound = new ReadOnlySpan<short>(data, frames * 2);
            var waiting = Waiting;
            if (waiting > _wanted * 3)
            {
                // Fast forward, or a long wait. What comes next begins as this does, so that nobody hears where something is missing.
                if (_cut is null) { _cut = sound[..Math.Min(sound.Length, _mend.Soft * 2)].ToArray(); _left++; }
                return;
            }
            // Once some is left out, enough of it is that it doesn't happen again at once.
            if (_cut is not null && waiting > _wanted * 1.3) return;
            foreach (var v in sound) _last[_heard++ % _last.Length] = v;
            if (_work.Length < sound.Length) _work = new short[sound.Length];
            var work = _work.AsSpan(0, sound.Length);
            sound.CopyTo(work);
            if (_cut is not null) { Mend.Blend(_cut, work); _cut = null; }
            _run?.Work(work);
            if (_mend.Made > 0 || waiting < 0.002)
            {
                // It ran dry, or nearly. A little more is made up first, so that it doesn't at once again.
                var more = (int)((_wanted * 0.8 - waiting) * _rate);
                if (more > 0) Fill(more);
                _mend.Join(work);
                _level = Waiting;
            }
            _mend.Heard(work);
            Put(work, _spread);
        }
    }

    private void Fill(int frames)
    {
        var made = new short[frames * 2]; // Not on the stack: some emulators call from one of their own, which is far too small for it.
        _mend.Go(made);
        Put(made, _spread);
    }

    /// <summary>Makes up some sound whenever the game takes too long. After a while that is silence, and the sound card gets no more.</summary>
    private void Guard()
    {
        var looked = Environment.TickCount64;
        while (!_over)
        {
            Thread.Sleep(4);
            lock (_gate)
            {
                if (!_over && Environment.TickCount64 - looked > 250)
                {
                    looked = Environment.TickCount64;
                    Look();
                    // Windows was set to another number of speakers while the game runs.
                    if (_spread is not null && _spread.Channels != Spread.Usable(Speakers)) Spreads();
                }
                if (_over || !_playing || _trying || _heard == 0 || _mend.Made > 0.15) continue;
                // Between two pictures little may wait. Only when the next is overdue, the sound card must not come too near to the end.
                if (Waiting >= (Environment.TickCount64 - Volatile.Read(ref _came) > 28 ? _least : 0.004)) continue;
                if (_mend.Made == 0)
                {
                    _dry++;
                    // A game that is late again and again gets more in reserve, so that the next time nobody hears it.
                    var now = Environment.TickCount64;
                    if (now - _troubled < 10_000 && _wanted < Safe) _wanted = Math.Min(Safe, _wanted + 0.01);
                    _troubled = now;
                }
                Fill(_rate / 100);
            }
        }
    }

    private void Put(ReadOnlySpan<short> sound, Spread? spread)
    {
        if (spread is null) fixed (short* s = sound) SDL_PutAudioStreamData(_stream, (nint)s, sound.Length * 2);
        else
        {
            var made = spread.Work(sound);
            fixed (float* m = made) SDL_PutAudioStreamData(_stream, (nint)m, made.Length * 4);
        }
    }

    private void Look()
    {
        SDL_AudioSpec there;
        int samples;
        if (SDL_GetAudioDeviceFormat(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &there, &samples))
        {
            Speakers = there.channels;
            if (there.freq > 0) _least = Math.Clamp((double)samples / there.freq + 0.006, 0.014, _wanted * 0.6);
        }
    }

    /// <summary>Another sound mode. With none, the sound goes out in stereo as the game made it.</summary>
    public void Mode(SoundChoice mode)
    {
        lock (_gate) Change(mode);
    }

    private void Change(SoundChoice mode)
    {
        if (mode == _mode) return;
        _mode = mode;
        if (_stream is null) return;
        Look(); // Another output may have been chosen in Windows since.
        if (!mode.Active || _spread?.Channels != Spread.Usable(Speakers)) Spreads();
        else _spread.Choice = mode;
        Again();
    }

    /// <summary>Begins anew with the mode, for the speakers there are.</summary>
    private void Spreads()
    {
        var mode = _mode;
        _spread = mode.Active ? new(_rate, Speakers, mode) : null;
        var spec = new SDL_AudioSpec { format = _spread is null ? SDL_AudioFormat.SDL_AUDIO_S16LE : SDL_AudioFormat.SDL_AUDIO_F32LE, channels = _spread?.Channels ?? 2, freq = _rate };
        // What waits was counted in the old way, so it goes.
        SDL_ClearAudioStream(_stream);
        SDL_SetAudioStreamFormat(_stream, &spec, null);
        _second = _rate * (_spread is null ? 4 : 4 * _spread.Channels);
    }

    /// <summary>Another filter, or null for none. While the game stands still, its last seconds are played again with it, so that it can be heard at once.</summary>
    public void Filter(SoundFilter? filter)
    {
        if (filter == _filter) return;
        lock (_gate)
        {
            _filter = filter;
            _run = filter is null ? null : new(filter, _rate);
            Again();
        }
    }

    /// <summary>Plays the last seconds again as they sound now, while the game stands still.</summary>
    private void Again()
    {
        if (_stream is null || _playing) return;
        var count = (int)Math.Min(_heard, _last.Length);
        if (count < _rate) return;
        var again = new short[count];
        for (var i = 0; i < count; i++) again[i] = _last[(_heard - count + i) % _last.Length];
        if (_filter is not null) new SoundRun(_filter, _rate).Work(again);
        // In and out softly, for it begins and ends in the middle of something.
        var soft = _rate / 20 * 2;
        for (var i = 0; i < soft; i++) { again[i] = (short)(again[i] * (long)i / soft); again[^(i + 1)] = (short)(again[^(i + 1)] * (long)i / soft); }
        SDL_ClearAudioStream(_stream);
        SDL_SetAudioStreamFrequencyRatio(_stream, 1);
        Put(again, _spread is null ? null : new(_rate, _spread.Channels, _mode));
        _trying = true;
        SDL_ResumeAudioStreamDevice(_stream);
    }

    /// <summary>Once for each picture.</summary>
    /// <param name="speed">How fast the game runs, where 1 is as on the console.</param>
    public void Steer(double speed)
    {
        if (_stream is null) return;
        _level += (Waiting - _level) * 0.05;
        _ratio = speed + Math.Clamp((_level - _wanted) / _wanted, -1, 1) * Most;
        SDL_SetAudioStreamFrequencyRatio(_stream, (float)_ratio);
    }

    public void Play(bool on)
    {
        if (_stream is null) { _playing = on; return; }
        lock (_gate) _playing = on;
        if (on) SDL_ResumeAudioStreamDevice(_stream);
        else SDL_PauseAudioStreamDevice(_stream);
    }

    public void Volume(int percent) { if (_stream is not null) SDL_SetAudioStreamGain(_stream, Math.Clamp(percent, 0, 200) / 100f); }

    public void Dispose()
    {
        _over = true;
        _guard?.Join();
        if (_stream is not null) SDL_DestroyAudioStream(_stream);
        SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO);
    }
}
