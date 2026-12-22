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
    private readonly double _wanted;
    private const int Piece = 26880; // Whole samples with any number of speakers.
    private static readonly byte[] Quiet = new byte[Piece]; // Not on the stack: some emulators call from one of their own, which is far too small for it.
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

    /// <param name="wanted">Seconds of sound that should wait. More for what comes from far, which does not come evenly.</param>
    public Audio(int rate, Action<string> log, double wanted = 0.045)
    {
        _wanted = _level = wanted;
        (_rate, _second, _last) = (rate, rate * 4, new short[rate * 2 * 3]);
        if (Environment.GetEnvironmentVariable("VIBECAST_RETRO_QUIET") == "1") SDL_SetHint(SDL_HINT_AUDIO_DRIVER, "dummy"); // For checks.
        SDL_SetHint(SDL_HINT_AUDIO_DEVICE_STREAM_NAME, "VibeCast");
        if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO)) { log($"no sound: {SDL_GetError()}"); return; }
        var spec = new SDL_AudioSpec { format = SDL_AudioFormat.SDL_AUDIO_S16LE, channels = 2, freq = rate };
        _stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &spec, null, 0);
        if (_stream is null) { log($"no sound: {SDL_GetError()}"); return; }
        Look();
    }

    /// <summary>How many speakers Windows has for this sound. 2 also when that isn't known.</summary>
    public int Speakers { get; private set; } = 2;

    /// <summary>Seconds of sound that wait, and how much faster than usual it plays.</summary>
    public (double Waiting, double Ratio) State => (_level, _ratio);

    public void Add(short* data, int frames)
    {
        if (_stream is null) return;
        if (_trying) { _trying = false; SDL_ClearAudioStream(_stream); }
        var waiting = (double)SDL_GetAudioStreamQueued(_stream) / _second;
        if (waiting > _wanted * 3) return; // Fast forward, or a long wait.
        if (waiting < 0.002)
        {
            // It ran dry. A little silence first, so that it doesn't at once again.
            var one = _second / _rate;
            fixed (byte* quiet = Quiet)
                for (var left = (int)(_wanted * _rate) * one; left > 0; left -= Piece) SDL_PutAudioStreamData(_stream, (nint)quiet, Math.Min(left, Piece));
            _level = _wanted;
        }
        var sound = new ReadOnlySpan<short>(data, frames * 2);
        foreach (var v in sound) _last[_heard++ % _last.Length] = v;
        if (_run is not null)
        {
            if (_work.Length < sound.Length) _work = new short[sound.Length];
            sound.CopyTo(_work);
            _run.Work(_work.AsSpan(0, sound.Length));
            sound = _work.AsSpan(0, sound.Length);
        }
        Put(sound, _spread);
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
        if (SDL_GetAudioDeviceFormat(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &there, &samples)) Speakers = there.channels;
    }

    /// <summary>Another sound mode. With none, the sound goes out in stereo as the game made it.</summary>
    public void Mode(SoundChoice mode)
    {
        if (mode == _mode) return;
        _mode = mode;
        if (_stream is null) return;
        Look(); // Another output may have been chosen in Windows since.
        if (!mode.Active || _spread?.Channels != Spread.Usable(Speakers))
        {
            _spread = mode.Active ? new(_rate, Speakers, mode) : null;
            var spec = new SDL_AudioSpec { format = _spread is null ? SDL_AudioFormat.SDL_AUDIO_S16LE : SDL_AudioFormat.SDL_AUDIO_F32LE, channels = _spread?.Channels ?? 2, freq = _rate };
            // What waits was counted in the old way, so it goes.
            SDL_ClearAudioStream(_stream);
            SDL_SetAudioStreamFormat(_stream, &spec, null);
            _second = _rate * (_spread is null ? 4 : 4 * _spread.Channels);
        }
        else _spread.Choice = mode;
        Again();
    }

    /// <summary>Another filter, or null for none. While the game stands still, its last seconds are played again with it, so that it can be heard at once.</summary>
    public void Filter(SoundFilter? filter)
    {
        if (filter == _filter) return;
        _filter = filter;
        _run = filter is null ? null : new(filter, _rate);
        Again();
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
        _level += ((double)SDL_GetAudioStreamQueued(_stream) / _second - _level) * 0.05;
        _ratio = speed + Math.Clamp((_level - _wanted) / _wanted, -1, 1) * Most;
        SDL_SetAudioStreamFrequencyRatio(_stream, (float)_ratio);
    }

    public void Play(bool on)
    {
        _playing = on;
        if (_stream is null) return;
        if (on) SDL_ResumeAudioStreamDevice(_stream);
        else SDL_PauseAudioStreamDevice(_stream);
    }

    public void Volume(int percent) { if (_stream is not null) SDL_SetAudioStreamGain(_stream, Math.Clamp(percent, 0, 200) / 100f); }

    public void Dispose()
    {
        if (_stream is not null) SDL_DestroyAudioStream(_stream);
        SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO);
    }
}
