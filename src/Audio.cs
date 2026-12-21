using SDL;
using static SDL.SDL3;

namespace VibeCast.Retro;

/// <summary>
/// The sound of a game. The game runs with the screen, whose clock is never quite that of the sound card. So the sound is played a hair faster
/// or slower, far less than anybody can hear, to keep the same little amount waiting: it never crackles and never falls behind.
/// </summary>
internal sealed unsafe class Audio : IDisposable
{
    private const double Wanted = 0.045, Most = 0.004;
    private readonly SDL_AudioStream* _stream;
    private readonly int _second;
    private double _level = Wanted, _ratio = 1;

    public Audio(int rate, Action<string> log)
    {
        _second = rate * 4;
        if (Environment.GetEnvironmentVariable("VIBECAST_RETRO_QUIET") == "1") SDL_SetHint(SDL_HINT_AUDIO_DRIVER, "dummy"); // For checks.
        SDL_SetHint(SDL_HINT_AUDIO_DEVICE_STREAM_NAME, "VibeCast");
        if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO)) { log($"no sound: {SDL_GetError()}"); return; }
        var spec = new SDL_AudioSpec { format = SDL_AudioFormat.SDL_AUDIO_S16LE, channels = 2, freq = rate };
        _stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &spec, null, 0);
        if (_stream is null) { log($"no sound: {SDL_GetError()}"); return; }
    }

    /// <summary>Seconds of sound that wait, and how much faster than usual it plays.</summary>
    public (double Waiting, double Ratio) State => (_level, _ratio);

    public void Add(short* data, int frames)
    {
        if (_stream is null) return;
        var waiting = (double)SDL_GetAudioStreamQueued(_stream) / _second;
        if (waiting > Wanted * 3) return; // Fast forward, or a long wait.
        if (waiting < 0.002)
        {
            // It ran dry. A little silence first, so that it doesn't at once again.
            var quiet = stackalloc byte[4096];
            new Span<byte>(quiet, 4096).Clear();
            for (var left = (int)(Wanted * _second) & ~3; left > 0; left -= 4096) SDL_PutAudioStreamData(_stream, (nint)quiet, Math.Min(left, 4096));
            _level = Wanted;
        }
        SDL_PutAudioStreamData(_stream, (nint)data, frames * 4);
    }

    /// <summary>Once for each picture.</summary>
    /// <param name="speed">How fast the game runs, where 1 is as on the console.</param>
    public void Steer(double speed)
    {
        if (_stream is null) return;
        _level += ((double)SDL_GetAudioStreamQueued(_stream) / _second - _level) * 0.05;
        _ratio = speed + Math.Clamp((_level - Wanted) / Wanted, -1, 1) * Most;
        SDL_SetAudioStreamFrequencyRatio(_stream, (float)_ratio);
    }

    public void Play(bool on)
    {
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
