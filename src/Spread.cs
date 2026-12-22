global using SoundChoice = VibeCast.Core.SoundChoice;
global using SoundMode = VibeCast.Core.SoundMode;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>A sound mode at work on a game: stereo goes in as the emulator makes it, and sound for every speaker comes out.</summary>
internal sealed class Spread
{
    /// <summary>How SDL orders the speakers, by their number.</summary>
    private static readonly Speaker[][] Orders =
    [
        [], [],
        [Speaker.FrontLeft, Speaker.FrontRight],
        [Speaker.FrontLeft, Speaker.FrontRight, Speaker.Bass],
        [Speaker.FrontLeft, Speaker.FrontRight, Speaker.BackLeft, Speaker.BackRight],
        [Speaker.FrontLeft, Speaker.FrontRight, Speaker.Bass, Speaker.BackLeft, Speaker.BackRight],
        [Speaker.FrontLeft, Speaker.FrontRight, Speaker.Centre, Speaker.Bass, Speaker.BackLeft, Speaker.BackRight],
        [Speaker.FrontLeft, Speaker.FrontRight, Speaker.Centre, Speaker.Bass, Speaker.BackCentre, Speaker.SideLeft, Speaker.SideRight],
        [Speaker.FrontLeft, Speaker.FrontRight, Speaker.Centre, Speaker.Bass, Speaker.BackLeft, Speaker.BackRight, Speaker.SideLeft, Speaker.SideRight],
    ];

    /// <summary>How many of the device's speakers a mode can use. The device itself mixes stereo down for a single one.</summary>
    public static int Usable(int channels) => channels is > 2 and <= 8 ? channels : 2;

    private readonly SoundWork _work;
    private float[] _in = [], _out = [];
    public int Channels { get; }

    public Spread(int rate, int channels, SoundChoice choice) => _work = new(rate, Orders[2], Orders[Channels = Usable(channels)], choice, quick: true);

    public SoundChoice Choice { set => _work.Choice = value; }

    /// <summary>The result holds until the next call.</summary>
    public ReadOnlySpan<float> Work(ReadOnlySpan<short> sound)
    {
        var frames = sound.Length / 2;
        if (_in.Length < sound.Length) (_in, _out) = (new float[sound.Length], new float[frames * Channels]);
        for (var i = 0; i < sound.Length; i++) _in[i] = sound[i] / 32768f;
        var made = _out.AsSpan(0, frames * Channels);
        _work.Work(_in.AsSpan(0, sound.Length), made);
        return made;
    }
}
