using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Net.Http;
using System.Net.WebSockets;
using VibeCast.Core;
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

    [Fact]
    public void Sound_comes_out_as_it_went_in()
    {
        var random = new Random(4);
        for (var n = 0; n < 30; n++)
        {
            var sound = new short[random.Next(0, 900) * 2];
            for (var i = 0; i < sound.Length; i++)
                sound[i] = (n % 3) switch { 0 => (short)random.Next(short.MinValue, short.MaxValue + 1), 1 => (short)(Math.Sin(i / 40.0) * 9000 + random.Next(-40, 40)), _ => (short)(i / 50 % 2 == 0 ? short.MinValue : short.MaxValue) };
            var got = new short[sound.Length];
            var packed = Wave.Pack(sound);
            Assert.True(Wave.Unpack(packed, got));
            Assert.Equal(sound, got);
            if (n % 3 == 1 && sound.Length > 100) Assert.True(packed.Length < sound.Length * 1.3, $"{packed.Length} for {sound.Length * 2}");
            if (packed.Length > 4) Assert.False(Wave.Unpack(packed.AsSpan(0, packed.Length / 2), got));
        }
    }

    [Fact]
    public void Messages_come_through_and_wrong_ones_do_not()
    {
        var m = Msg.Picture(true, 256, 224, 1.3f, [(3, 77u), (4, 88u)], [9, 8, 7]);
        Assert.True(Msg.TryPicture(m, 4, out var size, out var aspect, out var answer, out var at));
        Assert.Equal((256, 224, 1.3f, 88u, 9), (size.W, size.H, aspect, answer!.Value, m[at]));
        Assert.True(Msg.TryPicture(m, null, out _, out _, out answer, out _));
        Assert.Null(answer);
        for (var n = 0; n < at + 1; n++) Assert.False(Msg.TryPicture(m[..n], 4, out _, out _, out _, out _));

        var pads = Msg.Pads(5, 60, [new(0x81, 1, -1, 0, 0.5f), default]);
        Assert.True(Msg.TryPads(pads, out var stamp, out var delay, out var held));
        Assert.Equal((5u, 60, 2, 0x81, 1f, -1f), (stamp, delay, held.Length, held[0].Buttons, held[0].X, held[0].Y));
        for (var n = 0; n < pads.Length; n++) Assert.False(Msg.TryPads(pads.AsSpan(0, n), out _, out _, out _));
        Assert.Null(Msg.Read<Info>([4, 1, 2, 3]));
    }

    [Fact]
    public void The_video_gives_way_to_a_full_line_and_comes_back()
    {
        var pace = new Pace(8_000_000);
        for (var t = 1000; t < 6000; t += 100) { pace.Late(0, 90); pace.Next(t); }
        Assert.Equal(8_000_000, pace.Rate); // A long way is no full line.
        for (var t = 6000; t < 9000; t += 100) { pace.Late(0, 400); pace.Next(t); }
        Assert.True(pace.Rate < 4_000_000);
        for (var t = 9000; t < 60_000; t += 100) { pace.Late(0, 95); pace.Next(t); }
        Assert.Equal(8_000_000, pace.Rate);
    }

    /// <summary>A server without a network: what is opened ends in this program.</summary>
    private sealed class Near : IServer
    {
        public WebSocket? Other { get; private set; }
        public Task<WebSocket> Open(string path, CancellationToken ct = default)
        {
            if (Other is not null) throw new WebSocketException("Only once");
            var name = "vibecast-test-" + Guid.NewGuid().ToString("N");
            var one = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            var two = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            var waits = one.WaitForConnectionAsync(ct);
            two.Connect(3000);
            waits.Wait(ct);
            Other = WebSocket.CreateFromStream(one, new() { IsServer = true });
            return Task.FromResult(WebSocket.CreateFromStream(two, new()));
        }
        public bool Joined => true;
        public bool Online => true;
        public string? Id => "near";
        public string Title => "Near";
        public Person? Me => null;
        public IReadOnlyList<Person> People => [];
        public Party? Party => null;
        public event Action? Changed { add { } remove { } }
        public event Action<Live>? Heard { add { } remove { } }
        public void Say(Live message) { }
        public Task<T> Ask<T>(HttpMethod how, string path, object? body = null, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<Stream> Read(string path, long from = 0, long? count = null, CancellationToken ct = default) => throw new NotSupportedException();
        public Task Write(string path, Stream from, CancellationToken ct = default) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Somebody_joins_sees_the_game_and_plays_along()
    {
        using var stop = new CancellationTokenSource(15_000);
        var near = new Near();
        var game = new Game("a", "", null, 0, 0) { Title = "A game", Console = GameSystem.Snes };
        using var sharing = new Sharing(near, game, "key", true, id => "Ben of " + id, () => [0], _ => { });
        while (near.Other is null) await Task.Delay(5, stop.Token);
        var line = near.Other;
        async Task Say(byte[] m) => await line.SendAsync(m, WebSocketMessageType.Binary, true, stop.Token);
        var buffer = new byte[1 << 20];
        async Task<byte[]> Hear(byte kind)
        {
            while (true)
            {
                var n = 0;
                ValueWebSocketReceiveResult got;
                do { got = await line.ReceiveAsync(buffer.AsMemory(n), stop.Token); n += got.Count; } while (!got.EndOfMessage);
                if (buffer[0] == kind) return buffer[..n];
            }
        }

        await Say([Msg.Server, Msg.Came, 7, (byte)'b']);
        await Say([Msg.Server, Msg.WantsWhole]);
        await Say([7, .. Msg.Say(Msg.Joins, new Hello("ben1", ["A pad", "Another"]))]);
        Info info;
        do info = Msg.Read<Info>(await Hear(Msg.About))!; while (info.Seats.Count < 2);
        Assert.Equal([("Ben of b", 1), ("Ben of b", 2)], info.Seats.Select(s => (s.Person, s.Player)));
        Assert.Equal(7, info.Numbers["ben1"]);

        // Their buttons are those of player 2 and 3, beside what is held here.
        await Say([7, .. Msg.Pads(1234, 50, [new(0x10, 0.5f, 0, 0, 0), new(0x20, 0, 0, 0, 0)])]);
        var (held, sticks) = (new int[5], new (float X, float, float, float)[5]);
        while (held[1] == 0) { Array.Clear(held); held[0] = 3; sharing.Read(held, sticks); await Task.Delay(5, stop.Token); }
        Assert.Equal([3, 0x10, 0x20, 0, 0], held);
        Assert.Equal(0.5f, sticks[1].X, 0.01f);

        sharing.Heard(new short[1068], 32040);
        sharing.Seen(Picture(256, 224, 0), 256, 224, 1.3f, 60);
        Assert.True(Msg.TrySound(await Hear(Msg.Sound), out var sound, out var rate));
        Assert.Equal((1068, 32040), (sound.Length, rate));
        await Say([Msg.Server, Msg.WantsWhole]);
        sharing.Seen(Picture(256, 224, 1), 256, 224, 1.3f, 60);
        var picture = await Hear(Msg.Whole);
        Assert.True(Msg.TryPicture(picture, 7, out var size, out _, out var answer, out var at));
        Assert.Equal(1234u, answer);
        using var decoder = new Decoder(size);
        // On a busy computer the first one may only come out together with the next.
        var got = new byte[256 * 224 * 4];
        var seen = decoder.Decode(picture.AsSpan(at), got);
        for (var n = 2; n < 6 && !seen; n++)
        {
            sharing.Seen(Picture(256, 224, n), 256, 224, 1.3f, 60);
            picture = await Hear(Msg.Part);
            Assert.True(Msg.TryPicture(picture, 7, out _, out _, out _, out at));
            seen = decoder.Decode(picture.AsSpan(at), got);
        }
        Assert.True(seen);

        // Whoever runs the game decides who plays, and somebody who leaves presses nothing.
        sharing.Seat(sharing.Pads[0], -1);
        Array.Clear(held);
        sharing.Read(held, sticks);
        Assert.Equal(0, held[1]);
        await Say([Msg.Server, Msg.Left, 7]);
        while (sharing.Pads.Count > 0) await Task.Delay(5, stop.Token);
        Array.Clear(held);
        sharing.Read(held, sticks);
        Assert.Equal([0, 0, 0, 0, 0], held);
    }
}
