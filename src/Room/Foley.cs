using SDL;
using static SDL.SDL3;

namespace VibeCast.Retro.Room;

internal enum Noise { Slide, Open, Lift, Blow, Down, Insert, Push, Switch, TubeOn, TubeOff, Button }

/// <summary>The small sounds of things in the room. They are worked out here, and not recorded anywhere.</summary>
internal sealed unsafe class Foley : IDisposable
{
    private const int Rate = 48000;
    private readonly Dictionary<Noise, float[]> _all = [];
    private readonly SDL_AudioStream*[] _streams = new SDL_AudioStream*[3];
    private readonly bool _there;
    private int _next;

    public Foley(Action<string> log)
    {
        if (Environment.GetEnvironmentVariable("VIBECAST_RETRO_QUIET") == "1") SDL_SetHint(SDL_HINT_AUDIO_DRIVER, "dummy");
        SDL_SetHint(SDL_HINT_AUDIO_DEVICE_STREAM_NAME, "VibeCast");
        _there = SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO);
        if (!_there) { log($"no sound in the room: {SDL_GetError()}"); return; }
        var spec = new SDL_AudioSpec { format = SDL_AudioFormat.SDL_AUDIO_F32LE, channels = 1, freq = Rate };
        for (var i = 0; i < _streams.Length; i++)
        {
            _streams[i] = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &spec, null, 0);
            if (_streams[i] is not null) SDL_ResumeAudioStreamDevice(_streams[i]);
        }
        foreach (var n in Enum.GetValues<Noise>()) _all[n] = Make(n);
    }

    public void Play(Noise n, float loud = 1)
    {
        if (!_there) return;
        var s = _streams[_next = (_next + 1) % _streams.Length];
        if (s is null) return;
        SDL_ClearAudioStream(s);
        SDL_SetAudioStreamGain(s, loud * 0.5f);
        var a = _all[n];
        fixed (float* p = a) SDL_PutAudioStreamData(s, (nint)p, a.Length * 4);
        SDL_FlushAudioStream(s);
    }

    /// <summary>Noise between two pitches, as strong as said at each time.</summary>
    private static void Air(float[] to, int seed, float low, float high, float amount, Func<float, float> strength)
    {
        var chance = new Random(seed);
        float a = 0, b = 0, c = 0;
        var (ka, kb) = (1 - MathF.Exp(-MathF.Tau * high / Rate), 1 - MathF.Exp(-MathF.Tau * low / Rate));
        for (var i = 0; i < to.Length; i++)
        {
            a += ka * ((float)chance.NextDouble() * 2 - 1 - a);
            c += ka * (a - c);
            b += kb * (c - b);
            to[i] += (c - b) * amount * strength((float)i / Rate);
        }
    }

    /// <summary>Something hard is hit at a time: a tick, and the ring of its shell.</summary>
    private static void Hit(float[] to, int seed, float at, float amount, params (float Pitch, float Fall, float Strength)[] rings)
    {
        var chance = new Random(seed);
        var from = (int)(at * Rate);
        for (var i = from; i < to.Length; i++)
        {
            var t = (float)(i - from) / Rate;
            var v = ((float)chance.NextDouble() * 2 - 1) * MathF.Exp(-t * 900) * 0.7f;
            foreach (var (pitch, fall, strength) in rings) v += MathF.Sin(MathF.Tau * pitch * t) * MathF.Exp(-t * fall) * strength;
            to[i] += v * amount * Math.Min(1, t * 6000);
        }
    }

    private static float Bump(float t, float from, float to) => t <= from || t >= to ? 0 : MathF.Pow(MathF.Sin(MathF.PI * (t - from) / (to - from)), 1.4f);

    private static float[] Make(Noise n)
    {
        float[] New(float seconds) => new float[(int)(seconds * Rate)];
        float[] s;
        switch (n)
        {
            case Noise.Slide: s = New(0.34f); Air(s, 1, 500, 3800, 0.55f, t => Bump(t, 0, 0.34f)); Hit(s, 2, 0.02f, 0.05f, (310, 60, 1)); break;
            case Noise.Open: s = New(0.42f); Air(s, 3, 900, 6500, 0.7f, t => Bump(t, 0, 0.16f) + 0.7f * Bump(t, 0.17f, 0.42f)); Hit(s, 4, 0.05f, 0.16f, (420, 90, 1), (900, 140, 0.5f)); Hit(s, 5, 0.20f, 0.10f, (520, 110, 1)); break;
            case Noise.Lift: s = New(0.50f); Air(s, 6, 700, 3000, 0.42f, t => Bump(t, 0, 0.50f)); Hit(s, 7, 0.38f, 0.10f, (680, 90, 1), (1500, 150, 0.4f)); break;
            case Noise.Blow:
                // Two breaths, as they are in the play.
                var length = World.BlowTo - World.BlowFrom;
                s = New(length + 0.1f);
                Air(s, 8, 260, 1500, 1.5f, t => World.Breath(World.BlowFrom + t));
                Air(s, 9, 1500, 6000, 0.7f, t => { var b = World.Breath(World.BlowFrom + t); return b * b * (0.8f + 0.2f * MathF.Sin(t * 41)); });
                break;
            case Noise.Down: s = New(0.30f); Hit(s, 10, 0, 0.30f, (105, 38, 1), (240, 55, 0.6f), (610, 110, 0.25f)); Air(s, 11, 300, 2000, 0.3f, t => MathF.Exp(-t * 45)); break;
            case Noise.Insert: s = New(0.45f); Air(s, 12, 900, 4200, 0.45f, t => Bump(t, 0, 0.18f)); Hit(s, 13, 0.16f, 0.42f, (155, 42, 1), (420, 60, 0.6f), (1240, 120, 0.5f), (2650, 190, 0.3f)); Hit(s, 14, 0.19f, 0.22f, (260, 70, 1), (1750, 150, 0.6f)); break;
            case Noise.Push: s = New(0.40f); Hit(s, 15, 0.02f, 0.28f, (190, 55, 1), (820, 100, 0.6f)); Hit(s, 16, 0.12f, 0.36f, (170, 45, 1), (640, 80, 0.6f), (2100, 170, 0.4f)); break;
            case Noise.Switch: s = New(0.20f); Hit(s, 17, 0, 0.26f, (380, 90, 0.8f), (1900, 210, 0.7f), (3300, 300, 0.4f)); Hit(s, 18, 0.045f, 0.34f, (320, 80, 1), (1500, 190, 0.7f), (4100, 320, 0.3f)); break;
            case Noise.Button: s = New(0.16f); Hit(s, 23, 0, 0.32f, (290, 85, 1), (1150, 170, 0.6f), (2700, 260, 0.3f)); break;
            case Noise.TubeOn: s = New(0.9f); Hit(s, 19, 0, 0.42f, (58, 9, 1), (116, 14, 0.4f)); Air(s, 20, 3000, 11000, 0.34f, t => MathF.Exp(-t * 7) * Math.Min(1, t * 60)); break;
            default: s = New(0.6f); Hit(s, 21, 0, 0.30f, (72, 14, 1), (420, 60, 0.4f)); Air(s, 22, 3500, 12000, 0.30f, t => MathF.Exp(-t * 10) * Math.Min(1, t * 90)); break;
        }
        for (var i = 0; i < s.Length; i++) s[i] = MathF.Tanh(s[i] * Math.Min(1, (s.Length - i) / 480f));
        return s;
    }

    public void Dispose()
    {
        if (!_there) return;
        foreach (var s in _streams) if (s is not null) SDL_DestroyAudioStream(s);
        SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO);
    }
}
