using Xunit;
using VibeCast.Core;

namespace VibeCast.Retro.Tests;

/// <summary>Surround that games hide in stereo comes out of the speakers it was meant for.</summary>
public sealed class UnmatrixTests
{
    private const int Rate = 48000;

    /// <summary>Hides five speakers in two, by the formula of Pro Logic II. The quarter turn is one of the noise's own pitches, so it is exact.</summary>
    private static float[] Hidden(int frames, params (int Speaker, int Seed, double From, double To)[] sources)
    {
        var sound = new float[frames * 2];
        foreach (var (speaker, seed, low, high) in sources)
        {
            var random = new Random(seed);
            for (var n = 0; n < 60; n++)
            {
                var (hz, from) = (low + random.NextDouble() * (high - low), random.NextDouble() * Math.PI * 2);
                for (var i = 0; i < frames; i++)
                {
                    var w = 2 * Math.PI * hz * i / Rate + from;
                    var (plain, turned) = (0.02 * Math.Sin(w), 0.02 * Math.Cos(w));
                    var (l, r) = speaker switch
                    {
                        0 => (plain, 0), 1 => (0, plain), 2 => (plain * 0.7071, plain * 0.7071),
                        4 => (-turned * 0.8165, turned * 0.5774), 5 => (-turned * 0.5774, turned * 0.8165), _ => (0.0, 0.0),
                    };
                    (sound[i * 2], sound[i * 2 + 1]) = ((float)(sound[i * 2] + l), (float)(sound[i * 2 + 1] + r));
                }
            }
        }
        return sound;
    }

    /// <summary>How loud each of six speakers is, in dB, once it has settled.</summary>
    private static double[] Loud(ReadOnlySpan<float> made, int channels = 6)
    {
        var sum = new double[channels];
        var from = made.Length / channels / 4;
        for (var i = from * channels; i < made.Length; i++) sum[i % channels] += made[i] * made[i];
        var frames = made.Length / channels - from;
        return [.. sum.Select(s => 10 * Math.Log10(s / frames + 1e-12))];
    }

    private static double[] Through(float[] sound)
    {
        var made = new float[sound.Length * 3];
        var matrix = new Unmatrix(Rate);
        // In portions that never fit, as consoles make them.
        for (var at = 0; at < sound.Length / 2;)
        {
            var now = Math.Min(sound.Length / 2 - at, 533 + at % 7);
            matrix.Work(sound.AsSpan(at * 2, now * 2), made.AsSpan(at * 6, now * 6));
            at += now;
        }
        return Loud(made);
    }

    private static string Say(double[] loud) => string.Join(" ", loud.Select(v => v.ToString("0.0")));

    [Theory]
    [InlineData(0), InlineData(1), InlineData(2), InlineData(4), InlineData(5)]
    public void OneSpeakerAloneStaysAlone(int speaker)
    {
        var sound = Hidden(Rate, (speaker, 1, 300, 5300));
        var loud = Through(sound);
        var before = 10 * Math.Log10(Math.Pow(10, Loud(sound, 2)[0] / 10) + Math.Pow(10, Loud(sound, 2)[1] / 10));
        Assert.InRange(loud[speaker] - before, -1, 1);
        for (var c = 0; c < 6; c++) if (c != speaker) Assert.True(loud[c] < loud[speaker] - 20, $"only {speaker}, but {Say(loud)}");
    }

    /// <summary>At the same time, each with pitches of its own.</summary>
    [Fact]
    public void AVoiceInFrontAndACarBehindStayApart()
    {
        var loud = Through(Hidden(Rate, (2, 1, 1500, 5000), (4, 2, 200, 1000)));
        Assert.True(loud[2] > loud[0] + 5 && loud[4] > loud[5] + 5 && Math.Abs(loud[2] - loud[4]) < 4, Say(loud));
    }

    [Fact]
    public void NothingGetsLostOfWhatHasNoDirection()
    {
        var (a, b) = (new Random(1), new Random(2));
        var sound = new float[Rate * 2];
        for (var i = 0; i < Rate; i++) (sound[i * 2], sound[i * 2 + 1]) = ((float)(a.NextDouble() - 0.5) * 0.4f, (float)(b.NextDouble() - 0.5) * 0.4f);
        var loud = Through(sound);
        double Sum(IEnumerable<double> v) => 10 * Math.Log10(v.Sum(x => Math.Pow(10, x / 10)));
        Assert.InRange(Sum(loud) - Sum(Loud(sound, 2)), -1.5, 1.5);
        Assert.True(loud[4] > loud[0] - 12 && Math.Abs(loud[4] - loud[5]) < 1, Say(loud));
    }

    [Fact]
    public void ALoudVoiceIsNotCut()
    {
        var sound = new float[Rate * 2];
        for (var i = 0; i < Rate; i++) sound[i * 2] = sound[i * 2 + 1] = (float)(0.98 * Math.Sin(i * 0.05));
        var made = new float[Rate * 6];
        new Unmatrix(Rate).Work(sound, made);
        // Cut flat, it would stay at its largest value for a while.
        var flat = 0;
        for (var i = Rate / 2 * 6 + 2; i < made.Length - 6; i += 6) if (Math.Abs(made[i]) > 0.94 && made[i] == made[i + 6]) flat++;
        Assert.Equal(0, flat);
        Assert.InRange(made.Max(), 0.8f, 1);
    }

    [Fact]
    public void SurroundIsNoticedAndPlainStereoIsNot()
    {
        double Behind(float[] sound) { var ear = new Unmatrix(Rate); ear.Listen(sound); Assert.True(ear.Loud); return ear.Behind / ear.All; }
        Assert.True(Behind(Hidden(Rate, (4, 1, 300, 5300), (0, 2, 300, 5300))) > 0.3);
        Assert.True(Behind(Hidden(Rate, (0, 1, 300, 5300), (1, 2, 300, 5300), (2, 3, 300, 5300))) < 0.01);
    }

    [Theory]
    [InlineData(8), InlineData(6), InlineData(4), InlineData(2)]
    public void RealSurroundReachesTheSpeakersThereAre(int channels)
    {
        // A different sound for each of the six.
        var random = new Random(1);
        for (var source = 0; source < 6; source++)
        {
            var sound = new short[4800 * 6];
            for (var i = 0; i < 4800; i++) sound[i * 6 + source] = (short)random.Next(-8000, 8000);
            var loud = Loud(new Spread(Rate, channels, new(), 6).Work(sound), channels);
            var most = Array.IndexOf(loud, loud.Max());
            if (channels == 8) Assert.Equal(source, most);
            if (channels == 8 && source == 4) Assert.True(Math.Abs(loud[4] - loud[6]) < 0.1 && loud[5] < -100, Say(loud));
            if (channels == 6) Assert.True(most == source && loud.Count(v => v > -100) == 1, Say(loud));
            Assert.True(loud.Max() > -25, Say(loud));
        }
    }

    [Fact]
    public void ASoundModeTakesRealSurroundToo()
    {
        var sound = new short[48000 * 6];
        var random = new Random(1);
        for (var i = 0; i < 48000; i++) sound[i * 6 + 5] = (short)random.Next(-8000, 8000);
        var loud = Loud(new Spread(Rate, 8, new() { Mode = "cinema", Night = true }, 6).Work(sound), 8);
        Assert.True(Math.Max(loud[5], loud[7]) > loud[0] + 15, Say(loud));
    }
}
