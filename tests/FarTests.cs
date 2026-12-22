using System.Diagnostics;
using VibeCast.Retro.Far;
using Xunit;
using Xunit.Abstractions;

namespace VibeCast.Retro.Tests;

public sealed class FarTests(ITestOutputHelper output)
{
    /// <summary>Something like a game: blocks of plain colours, and one that moves.</summary>
    private static byte[] Picture(int w, int h, int n)
    {
        var p = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var (i, k) = ((y * w + x) * 4, (x + n * 2) / 16 * 7 + y / 16 * 13);
                var hero = x - n * 2 % w is >= 0 and < 24 && y > h / 2 && y < h / 2 + 24;
                (p[i], p[i + 1], p[i + 2]) = hero ? ((byte)20, (byte)40, (byte)230) : ((byte)(k * 5), (byte)(k * 11), (byte)(k * 3));
            }
        return p;
    }

    [Theory]
    [InlineData(256, 224)]
    [InlineData(160, 144)]
    [InlineData(293, 239)]
    [InlineData(640, 480)]
    [InlineData(1280, 960)]
    [InlineData(2560, 1920)]
    public void Pictures_come_out_as_they_went_in(int w, int h)
    {
        var fit = VideoSize.Of(w, h);
        using var encoder = new Encoder(fit, 60, fit.Rate);
        using var decoder = new Decoder(fit);
        var (sw, sh) = fit.Shown;
        var got = new byte[sw * sh * 4];
        var (made, seen, bytes) = (0L, 0L, 0);
        const int count = 40;
        for (var n = 0; n < count; n++)
        {
            var p = Picture(w, h, n);
            var t = Stopwatch.GetTimestamp();
            var video = encoder.Encode(p, n == 20);
            made += Stopwatch.GetElapsedTime(t).Ticks;
            Assert.NotNull(video); // Nothing waits for a later one.
            bytes += video.Length;
            t = Stopwatch.GetTimestamp();
            Assert.True(decoder.Decode(video, got));
            seen += Stopwatch.GetElapsedTime(t).Ticks;
            if (fit.Scale == -2) continue;
            var off = 0L;
            for (var i = 0; i < got.Length; i++) if (i % 4 != 3) off += Math.Abs(got[i] - p[i]);
            Assert.True(off / (got.Length * 0.75) < 9, $"picture {n} is off by {off / (got.Length * 0.75):0.0}");
        }
        output.WriteLine($"{w}x{h} as {fit.VideoW}x{fit.VideoH}: {made / 1e4 / count:0.0} ms in, {seen / 1e4 / count:0.0} ms out, {bytes * 8 * 60 / count / 1e6:0.0} Mbit/s");
    }

    [Fact]
    public void Somebody_can_join_at_a_whole_picture()
    {
        var fit = VideoSize.Of(256, 224);
        using var encoder = new Encoder(fit, 60, fit.Rate);
        for (var n = 0; n < 10; n++) encoder.Encode(Picture(256, 224, n), false);
        using var decoder = new Decoder(fit);
        var got = new byte[256 * 224 * 4];
        Assert.True(decoder.Decode(encoder.Encode(Picture(256, 224, 10), true)!, got));
        Assert.True(decoder.Decode(encoder.Encode(Picture(256, 224, 11), false)!, got));
    }
}
