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

    private readonly SoundWork? _work;
    private readonly Unmatrix? _matrix;
    private readonly float[]? _ways; // How much of each of the six goes to each speaker, when no mode has its own idea of that.
    private readonly int _from;
    private float[] _in = [], _wide = [], _out = [];
    public int Channels { get; }
    /// <summary>The surround that a game hides in its stereo is taken out.</summary>
    public bool Decodes => _matrix is not null;

    /// <param name="from">2, or the 6 of a game that has real surround.</param>
    /// <param name="hidden">Its stereo has surround hidden inside, see <see cref="Unmatrix"/>.</param>
    public Spread(int rate, int channels, SoundChoice choice, int from = 2, bool hidden = false)
    {
        (Channels, _from) = (Usable(channels), from);
        if (hidden && from == 2 && Channels > 2) _matrix = new(rate);
        var wide = _matrix is null ? from : Unmatrix.Speakers;
        if (choice.Active) _work = new(rate, Orders[wide], Orders[Channels], choice, quick: true);
        else if (wide == 6) _ways = Ways(Orders[Channels]);
    }

    public SoundChoice Choice { set { if (_work is not null) _work.Choice = value; } }

    /// <summary>The result holds until the next call.</summary>
    public ReadOnlySpan<float> Work(ReadOnlySpan<short> sound)
    {
        var frames = sound.Length / _from;
        if (_in.Length < sound.Length) (_in, _wide, _out) = (new float[sound.Length], new float[_matrix is null ? 0 : frames * Unmatrix.Speakers], new float[frames * Channels]);
        for (var i = 0; i < sound.Length; i++) _in[i] = sound[i] / 32768f;
        var made = _out.AsSpan(0, frames * Channels);
        var now = _in.AsSpan(0, sound.Length);
        if (_matrix is not null) { _matrix.Work(now, _wide); now = _wide.AsSpan(0, frames * Unmatrix.Speakers); }
        if (_work is not null) _work.Work(now, made);
        else if (_ways is not null)
            for (var i = 0; i < frames; i++)
                for (var c = 0; c < Channels; c++)
                {
                    float v = 0;
                    for (var s = 0; s < 6; s++) v += now[i * 6 + s] * _ways[c * 6 + s];
                    made[i * Channels + c] = Math.Clamp(v, -1, 1);
                }
        else now.CopyTo(made);
        return made;
    }

    /// <summary>From the six of a 5.1 game to the speakers there are. In a 7.1 set, its two rear speakers are the two pairs beside and behind.</summary>
    private static float[] Ways(Speaker[] to)
    {
        const float half = 0.70710678f;
        var ways = new float[to.Length * 6];
        void Put(int from, Speaker s, float much) { if (Array.IndexOf(to, s) is >= 0 and var at) ways[at * 6 + from] += much; }
        bool Has(Speaker s) => Array.IndexOf(to, s) >= 0;
        Put(0, Speaker.FrontLeft, 1);
        Put(1, Speaker.FrontRight, 1);
        if (Has(Speaker.Centre)) Put(2, Speaker.Centre, 1); else { Put(2, Speaker.FrontLeft, half); Put(2, Speaker.FrontRight, half); }
        if (Has(Speaker.Bass)) Put(3, Speaker.Bass, 1); else { Put(3, Speaker.FrontLeft, half); Put(3, Speaker.FrontRight, half); }
        foreach (var (from, side, back, front) in new[] { (4, Speaker.SideLeft, Speaker.BackLeft, Speaker.FrontLeft), (5, Speaker.SideRight, Speaker.BackRight, Speaker.FrontRight) })
        {
            if (!Has(side) && !Has(back)) { Put(from, front, half); continue; }
            var both = Has(side) && Has(back);
            Put(from, side, both ? half : 1);
            Put(from, back, both ? half : 1);
        }
        return ways;
    }

    /// <summary>For those who can only have stereo: 5.1 mixed down as receivers do it.</summary>
    public static void Down(ReadOnlySpan<short> wide, Span<short> to)
    {
        for (int i = 0, o = 0; i + 5 < wide.Length; i += 6, o += 2)
        {
            var middle = (wide[i + 2] + wide[i + 3]) * 0.7071;
            to[o] = (short)Math.Clamp(wide[i] + middle + wide[i + 4] * 0.7071, short.MinValue, short.MaxValue);
            to[o + 1] = (short)Math.Clamp(wide[i + 1] + middle + wide[i + 5] * 0.7071, short.MinValue, short.MaxValue);
        }
    }
}
