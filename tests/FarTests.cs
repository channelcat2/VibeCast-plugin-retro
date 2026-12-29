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

[Collection("One emulator at a time")]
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
    public void Netplay_messages_come_through_and_wrong_ones_do_not()
    {
        Held[] held = [new(0x81, 1, -1, 0, 0.5f), default, default, new(0x8000, 0, 0, -0.3f, 0), default];
        held = [.. held.Select(Msg.Round)];
        Assert.Equal(held, held.Select(Msg.Round)); // The same however often it went over the line.
        var m = Msg.Turn(300_000_000, true, false, [(7, 3), (9, -200)], held);
        Assert.True(Msg.TryTurn(m, out var frame, out var begins, out var everybody, out var leads, out var got));
        Assert.Equal((300_000_000, true, false), (frame, begins, everybody));
        Assert.Equal([((byte)7, 3), ((byte)9, -127)], leads);
        Assert.Equal(held, got);
        for (var n = 0; n < m.Length; n++) Assert.False(Msg.TryTurn(m[..n], out _, out _, out _, out _, out _));

        var state = new byte[200_000];
        new Random(2).NextBytes(state);
        var packed = Netplay.Pack(new(new() { ["a"] = "b" }, Device.Controller, Device.Multitap, 1, 0, 0, 0), state, [1, 2], []);
        var parts = Msg.Place(7, 5, packed).ToList();
        Assert.True(parts.Count > 3);
        var all = new List<byte>();
        for (var n = 0; n < parts.Count; n++)
        {
            Assert.True(Msg.TryPlace(parts[n], out var to, out frame, out var i, out var count, out var data));
            Assert.Equal((7, 5, n, parts.Count), (to, frame, i, count));
            all.AddRange(data);
        }
        var place = Netplay.Unpack([.. all])!.Value;
        Assert.Equal(("b", Device.Multitap, 1), (place.About.Options["a"], place.About.Two, place.About.Disc));
        Assert.Equal((state.Length, 2, 0), (place.State.Length, place.Cartridge.Length, place.Clock.Length));
        Assert.Equal(state, place.State);
        Assert.Null(Netplay.Unpack([.. all.Take(500)]));
        Assert.True(Msg.TryTruth(Msg.Truth(4, ulong.MaxValue), out frame, out var truth));
        Assert.Equal((4, ulong.MaxValue), (frame, truth));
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
    internal sealed class Near : IServer
    {
        public void Browses(Browsing? now) { }
        public bool Can(string permission) => true;
        public Browsing? BrowsingOf(string person) => null;
        public event Action<string>? BrowsingChanged { add { } remove { } }
        public WebSocket? Other { get; private set; }
        /// <summary>Another program has the other end.</summary>
        public string? Pipe { get; init; }
        public Task<WebSocket> Open(string path, CancellationToken ct = default)
        {
            if (Pipe is not null)
            {
                var there = new NamedPipeClientStream(".", Pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
                there.Connect(3000);
                return Task.FromResult(WebSocket.CreateFromStream(there, new()));
            }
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
        public Person? Me { get; init; }
        /// <summary>What the party was asked for.</summary>
        public System.Collections.Concurrent.ConcurrentQueue<PartyAsk> Asked { get; } = [];
        public IReadOnlyList<Person> People => [];
        public Party? Party { get; set { field = value; Changed?.Invoke(); } }
        public event Action? Changed;
        public event Action<Live>? Heard { add { } remove { } }
        public void Say(Live message) { }
        public Task<T> Ask<T>(HttpMethod how, string path, object? body = null, CancellationToken ct = default) { if (body is not PartyAsk ask) throw new NotSupportedException(); Asked.Enqueue(ask); return Task.FromResult<T>(default!); }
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

        // With netplay their buttons are for a picture, and a short press that came too late still counts.
        sharing.Net = new("a", "mark");
        while (Msg.Read<Info>(await Hear(Msg.About))!.Net?.Mark != "mark") { }
        Assert.Null(sharing.Lead);
        await Say([7, .. Msg.Say(Msg.Joins, new Hello("ben1", ["A pad", "Another"], true))]);
        while (sharing.Lead is null) await Task.Delay(5, stop.Token);
        await Say([7, .. Msg.Mine(100, [new(0x1, 0, 0, 0, 0)])]);
        await Say([7, .. Msg.Mine(101, [default])]);
        await Say([7, .. Msg.Mine(103, [new(0x4, 0, 0, 0, 0)])]);
        int[] At(int frame) { Array.Clear(held); sharing.Read(held, sticks, frame); return held; }
        while (At(99) is var _ && sharing.Leads.Single().Lead != 4) await Task.Delay(5, stop.Token);
        Assert.Equal(0, At(99)[1]);
        Assert.Equal(1, At(102)[1]);
        Assert.Equal(4, At(103)[1]);
        Assert.Equal(4, At(104)[1]);
        Assert.Equal(-1, sharing.Leads.Single().Lead);
        // One that can't goes back to the stream.
        await Say([7, .. Msg.Say(Msg.Joins, new Hello("ben1", ["A pad", "Another"], false, "it is slow"))]);
        while (sharing.Lead is not null) await Task.Delay(5, stop.Token);
        Assert.Equal((false, "it is slow"), sharing.HowOf("ben1"));
        sharing.Net = null;
        Assert.Null(sharing.HowOf("ben1"));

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

    /// <summary>A program for the Super Nintendo that writes down what each of five controllers holds, and shows the first two as a colour.</summary>
    private static readonly byte[] Mark = [.. "Two pads"u8];
    internal static byte[] PadRom()
    {
        byte[] code =
        [
            0x78, 0x18, 0xFB, 0xE2, 0x30, 0xA9, 0x0F, 0x8D, 0x00, 0x21, 0xA9, 0xFF, 0x8D, 0x01, 0x42, 0xA9, 0x01, 0x8D, 0x00, 0x42, // Screen on, controllers are read by themselves.
            .. Mark.SelectMany((m, i) => new byte[] { 0xA9, m, 0x85, (byte)i }), // By which the place is found.
            0xAD, 0x12, 0x42, 0x30, 0xFB, 0xAD, 0x12, 0x42, 0x10, 0xFB, 0xA2, 0x00, 0xCA, 0xD0, 0xFD, 0xAD, 0x12, 0x42, 0x4A, 0xB0, 0xFA, // Until that is done in the next pause between two pictures.
            0xAD, 0x18, 0x42, 0x85, 0x08, 0xAD, 0x19, 0x42, 0x85, 0x09, 0xAD, 0x1A, 0x42, 0x85, 0x0A, 0xAD, 0x1B, 0x42, 0x85, 0x0B, 0xAD, 0x1E, 0x42, 0x85, 0x0C, 0xAD, 0x1F, 0x42, 0x85, 0x0D,
            0x9C, 0x01, 0x42, 0xA9, 0x01, 0x8D, 0x16, 0x40, 0x9C, 0x16, 0x40, 0xA2, 0x10, // The other half of the adapter, bit by bit.
            0xAD, 0x17, 0x40, 0x4A, 0x26, 0x0E, 0x26, 0x0F, 0x4A, 0x26, 0x10, 0x26, 0x11, 0xCA, 0xD0, 0xF0, 0xA9, 0xFF, 0x8D, 0x01, 0x42,
            0x9C, 0x21, 0x21, 0xA5, 0x08, 0x05, 0x0A, 0x8D, 0x22, 0x21, 0xA5, 0x09, 0x05, 0x0B, 0x8D, 0x22, 0x21, 0x4C, 0x34, 0x80,
        ];
        var rom = new byte[0x8000];
        code.CopyTo(rom, 0);
        rom[0x7F00] = 0x40;
        System.Text.Encoding.ASCII.GetBytes("TWO PADS             ").CopyTo(rom, 0x7FC0);
        (rom[0x7FD5], rom[0x7FD7], rom[0x7FD9], rom[0x7FDC], rom[0x7FDD]) = (0x20, 0x05, 0x01, 0xFF, 0xFF);
        for (var v = 0x7FE4; v < 0x8000; v += 2) (rom[v], rom[v + 1]) = (0x00, 0xFF);
        (rom[0x7FFC], rom[0x7FFD]) = (0x00, 0x80);
        var sum = rom.Sum(b => b);
        (rom[0x7FDE], rom[0x7FDF], rom[0x7FDC], rom[0x7FDD]) = ((byte)sum, (byte)(sum >> 8), (byte)~sum, (byte)(~sum >> 8));
        return rom;
    }

    /// <summary>A shared game, and somebody far away with so many controllers.</summary>
    private static (Sharing Sharing, Action<byte[]> Say) With(GameSystem console, int others, CancellationToken stop)
    {
        var near = new Near();
        var sharing = new Sharing(near, new Game("a", "", null, 0, 0) { Title = "A game", Console = console }, "key", console.Sticks, id => id, () => [0], _ => { });
        while (near.Other is null) Thread.Sleep(5);
        void Say(byte[] m) => near.Other!.SendAsync(m, WebSocketMessageType.Binary, true, stop).GetAwaiter().GetResult();
        _ = Task.Run(async () => { var b = new byte[1 << 20]; while (!stop.IsCancellationRequested) await near.Other!.ReceiveAsync(b.AsMemory(), stop); });
        Say([Msg.Server, Msg.Came, 7, (byte)'b']);
        Say([7, .. Msg.Say(Msg.Joins, new Hello("ben1", [.. Enumerable.Repeat("A pad", others)]))]);
        while (sharing.Pads.Count < others) Thread.Sleep(5);
        return (sharing, Say);
    }

    /// <summary>A program for the Nintendo 64 that asks all four controllers again and again, and shows the first two as a colour on either half.</summary>
    internal static byte[] PadRom64()
    {
        const int zero = 0, t0 = 8, t1 = 9, t2 = 10, t3 = 11, t4 = 12, t5 = 13, t6 = 14, t7 = 15, s0 = 16;
        var code = new List<uint>();
        void Lui(int to, uint high) => code.Add(0x3C000000 | (uint)to << 16 | high);
        void Imm(uint op, int to, int from, int n) => code.Add(op << 26 | (uint)from << 21 | (uint)to << 16 | (uint)n & 0xFFFF);
        void Set(int to, uint what) { Lui(to, what >> 16); Imm(0x0D, to, to, (int)(what & 0xFFFF)); }
        void Store(int what, int at, int off) => Imm(0x2B, what, at, off);
        void Load(int to, int at, int off) { Imm(0x23, to, at, off); code.Add(0); }
        void Unless(int a, int b, int to) { Imm(0x05, b, a, to - code.Count - 1); code.Add(0); } // Goes there when they are not the same.
        Lui(t0, 0xA440);
        foreach (var (at, what) in new (int, uint)[] { (0, 0x3202), (4, 0x200000), (8, 320), (12, 2), (20, 0x03E52239), (24, 0x20D), (28, 0xC15), (32, 0x0C150C15), (36, 0x006C02EC), (40, 0x002501FF), (44, 0x000E0204), (48, 0x200), (52, 0x400) })
        { Set(t1, what); Store(t1, t0, at); }
        Lui(t0, 0xA480);
        Lui(t1, 0xA030);
        var again = code.Count;
        for (var i = 0; i < 16; i++) { Set(t2, i < 8 ? i % 2 == 0 ? 0xFF010401 : 0xFFFFFFFF : i == 8 ? 0xFE000000 : i == 15 ? 1u : 0); Store(t2, t1, i * 4); }
        foreach (var way in new[] { 0x10, 4 }) // Asks, and gets the answer.
        {
            Set(t2, 0x300000); Store(t2, t0, 0);
            Set(t2, 0x1FC007C0); Store(t2, t0, way);
            var wait = code.Count;
            Load(t3, t0, 0x18); Imm(0x0C, t3, t3, 3); Unless(t3, zero, wait);
            Store(zero, t0, 0x18);
        }
        Lui(s0, 0xA038);
        for (var i = 0; i < 4; i++) { Load(t2, t1, 4 + i * 8); Store(t2, s0, i * 4); }
        void Colour(int to) { Load(to, t1, to == t4 ? 4 : 12); Lui(t3, 0xFFFF); code.Add(0x00000024 | (uint)to << 21 | (uint)t3 << 16 | (uint)to << 11); code.Add(0x00000002 | (uint)to << 16 | (uint)t3 << 11 | 16 << 6); code.Add(0x00000025 | (uint)to << 21 | (uint)t3 << 16 | (uint)to << 11); Set(t3, 0x00010001); code.Add(0x00000025 | (uint)to << 21 | (uint)t3 << 16 | (uint)to << 11); }
        Colour(t4);
        Colour(t5);
        Lui(t6, 0xA020);
        Set(t7, 0xA0200000 + 320 * 240 * 2);
        var line = code.Count;
        foreach (var half in new[] { t4, t5 })
        {
            Imm(0x09, t3, zero, 80);
            var dot = code.Count;
            Store(half, t6, 0); Imm(0x09, t6, t6, 4); Imm(0x09, t3, t3, -1); Unless(t3, zero, dot);
        }
        Unless(t6, t7, line);
        Imm(0x04, zero, zero, again - code.Count - 1); code.Add(0);
        var rom = new byte[0x101000];
        foreach (var (w, i) in new uint[] { 0x80371240, 0xF, 0x80000400, 0x1444 }.Select((w, i) => (w, i))) System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(i * 4), w);
        System.Text.Encoding.ASCII.GetBytes("FOUR PADS           ").CopyTo(rom, 0x20);
        rom[0x3E] = (byte)'E';
        for (var i = 0; i < code.Count; i++) System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(0x40 + i * 4), code[i]);
        return rom;
    }

    [Fact]
    public void Every_button_of_every_player_reaches_a_Nintendo_64()
    {
        using var stop = new CancellationTokenSource(60_000);
        var folder = Directory.CreateTempSubdirectory("pads ").FullName;
        var console = GameSystem.Of("n64")!;
        var (sharing, say) = With(console, 3, stop.Token);
        using var _ = sharing;
        var rom = Path.Combine(folder, "pads.z64");
        File.WriteAllBytes(rom, PadRom64());
        if (Environment.GetEnvironmentVariable("VIBECAST_SHOTS") is { } to) File.WriteAllBytes(Path.Combine(to, "Four Pads.z64"), PadRom64());
        var core = Core.Load(Path.Combine(AppContext.BaseDirectory, console.Library), rom, folder, folder, Fit.Options(Game.Of(rom, null, 0, 0), new()), Device.Controller, Device.Controller)!;
        try
        {
            var stamp = 1u;
            var held = new int[5];
            void Run()
            {
                Array.Clear(held);
                held[0] = _own;
                Array.Clear(core.Sticks);
                sharing.Read(held, core.Sticks);
                for (var i = 0; i < 5; i++) core.Held[i] = console.Wire(held[i]);
                core.Run();
            }
            uint[] Seen() => System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(core.Memory(2).Slice(0x380000, 16)).ToArray();
            for (var i = 0; i < 30; i++) Run();
            Assert.Equal(new uint[4], Seen());
            var wires = new Dictionary<Button, uint>();
            for (var player = 0; player < 4; player++)
                foreach (var b in console.Buttons.Keys)
                {
                    _own = player == 0 ? 1 << (int)b : 0;
                    var pads = new Held[3];
                    if (player > 0) pads[player - 1] = new(1 << (int)b, 0, 0, 0, 0);
                    say([7, .. Msg.Pads(++stamp, 0, pads)]);
                    bool Right() => Seen() is var s && s[player] != 0 && s.Where((_, i) => i != player).All(v => v == 0) && (wires.TryGetValue(b, out var w) ? s[player] == w : !wires.ContainsValue(s[player]));
                    for (var i = 0; i < 400 && !Right(); i++) { Run(); Thread.Sleep(1); }
                    for (var i = 0; i < 4; i++) { Run(); Assert.True(Right(), $"{b} of player {player + 1}: {string.Join(" ", Seen().Select(v => v.ToString("X8")))}"); }
                    wires.TryAdd(b, Seen()[player]);
                }
            Assert.Equal(console.Buttons.Count, wires.Values.Distinct().Count());
            // The stick of somebody far away, all the way to the right.
            _own = 0;
            say([7, .. Msg.Pads(++stamp, 0, [new(0, 1, 0, 0, 0), default, default])]);
            for (var i = 0; i < 400 && (sbyte)(Seen()[1] >> 8) < 60; i++) { Run(); Thread.Sleep(1); }
            Assert.InRange((sbyte)(Seen()[1] >> 8), 60, 127);
            Assert.Equal(0u, Seen()[0] | Seen()[2] | Seen()[3]);
        }
        finally { core.Close(); Directory.Delete(folder, true); }
    }

    /// <summary>
    /// On another stack than its own, .NET must not clean up memory: that ended the whole program now and then. So the emulators that switch between stacks
    /// go back before they call, also when a saved place is loaded first, and while the game runs ahead.
    /// </summary>
    [Theory, InlineData("snes", 0), InlineData("snes", 1), InlineData("n64", 0)]
    public unsafe void An_emulator_calls_on_the_stack_of_its_thread(string id, int ahead)
    {
        var console = GameSystem.Of(id)!;
        var folder = Directory.CreateTempSubdirectory("stack ").FullName;
        var rom = Path.Combine(folder, id == "n64" ? "pads.z64" : "pads.sfc");
        File.WriteAllBytes(rom, id == "n64" ? PadRom64() : PadRom());
        var before = Core.Strays;
        var calls = Core.Strays = [];
        try
        {
            byte[] state = [];
            for (var round = 0; round < 2; round++)
            {
                var core = Core.Load(Path.Combine(AppContext.BaseDirectory, console.Library), rom, folder, folder, Fit.Options(Game.Of(rom, null, 0, 0), new() { Ahead = ahead }), Device.Controller, Device.Controller)!;
                try
                {
                    var (sound, pictures, heard) = (0, 0, new List<short>());
                    core.OnPicture = (_, _, _, _) => pictures++;
                    core.OnSound = (data, frames) =>
                    {
                        sound += frames;
                        for (var i = 0; i < frames * 2; i++) heard.Add(data[i]);
                        GC.Collect(0);
                    };
                    if (round == 1) for (var i = 0; i < 60 && !core.Restore(state); i++) core.Run();
                    for (var i = 0; i < 120; i++) core.Run();
                    Assert.False(core.Ended);
                    Assert.True(pictures > 60);
                    if (id == "snes") Assert.True(sound > 60 * 700);
                    if (round == 0) state = core.Save();
                    Assert.NotEmpty(state);
                }
                finally { core.Close(); }
            }
            Assert.Empty(calls);
        }
        finally { Core.Strays = before; Directory.Delete(folder, true); }
    }

    [Theory, InlineData(false), InlineData(true)]
    public void Every_button_of_every_player_reaches_a_Super_Nintendo(bool five)
    {
        using var stop = new CancellationTokenSource(60_000);
        var folder = Directory.CreateTempSubdirectory("pads ").FullName;
        var others = five ? 4 : 1;
        var (sharing, Say) = With(GameSystem.Snes, others, stop.Token);
        using var _ = sharing;

        var rom = Path.Combine(folder, "pads.sfc");
        File.WriteAllBytes(rom, PadRom());
        var core = Core.Load(Path.Combine(AppContext.BaseDirectory, GameSystem.Snes.Library), rom, folder, folder, Fit.Options(Game.Of(rom, null, 0, 0), new()), Device.Controller, five ? Device.Multitap : Device.Controller)!;
        try
        {
            var stamp = 1u;
            var held = new int[5];
            // The game's thread, for one picture.
            void Run()
            {
                Array.Clear(held);
                held[0] = _own;
                sharing.Read(held, core.Sticks);
                for (var i = 0; i < 5; i++) core.Held[i] = GameSystem.Snes.Wire(held[i]);
                core.Run();
            }
            int[] Seen() { var all = core.Save(); var at = all.AsSpan().IndexOf(Mark); Assert.True(at > 0); var m = all[(at + 8)..(at + 18)]; return [.. Enumerable.Range(0, 5).Select(i => (m[i * 2] | m[i * 2 + 1] << 8) >> 4)]; }
            for (var i = 0; i < 30; i++) Run();
            for (var player = 0; player <= others; player++)
                for (var b = Button.B; b <= Button.R; b++)
                {
                    _own = player == 0 ? 1 << (int)b : 0;
                    var pads = new Held[others];
                    if (player > 0) pads[player - 1] = new(1 << (int)b, 0, 0, 0, 0);
                    Say([7, .. Msg.Pads(++stamp, 0, pads)]);
                    var want = new int[5];
                    want[player] = 1 << 11 - (int)b;
                    if (!five && player == 1) want[3] = want[1]; // Without the adapter its other half is the same controller once more.
                    // Until they are here, and then for as long as somebody holds a button.
                    for (var i = 0; i < 400 && !(Seen() is var s && s.SequenceEqual(want)); i++) { Run(); Thread.Sleep(1); }
                    for (var i = 0; i < 4; i++) { Run(); Assert.Equal(want, Seen()); }
                }
        }
        finally { core.Close(); Directory.Delete(folder, true); }
    }
    private int _own;

    [Fact]
    public void What_everybody_holds_comes_back_as_it_was()
    {
        var m = Msg.Holding([new(1, 0, 0, 0, 0), new(0x8000, 1, -1, 0, 0)]);
        Assert.Equal(Msg.Holds, m[0]);
        Assert.True(Msg.TryPads(m, out _, out _, out var held));
        Assert.Equal([1, 0x8000], held.Select(h => h.Buttons));
        Assert.Equal((1f, -1f), (held[1].X, held[1].Y));
    }

    /// <summary>Each console has all of its buttons in the drawing beside the picture, inside of it and none over another.</summary>
    [Fact]
    public void Every_console_has_its_controller_drawn()
    {
        foreach (var c in GameSystem.All.Where(c => !PadSketch.Drawn.Contains(c.Id)))
        {
            var parts = PadSketch.Of(c);
            var drawn = parts.Select(p => p.Button).ToHashSet();
            Assert.All(c.Buttons.Keys, b => Assert.Contains(b, drawn));
            Assert.All(parts, p => Assert.True(new System.Windows.Rect(0, 0, 208, 118).Contains(p.Shape.Bounds), $"{c.Name} {p.Button}"));
            foreach (var (a, b) in parts.SelectMany((a, i) => parts.Skip(i + 1).Select(b => (a, b))).Where(p => !p.a.Knob && !p.b.Knob))
                Assert.True(System.Windows.Media.Geometry.Combine(a.Shape, b.Shape, System.Windows.Media.GeometryCombineMode.Intersect, null).GetArea() < 0.5, $"{c.Name}: {a.Button} over {b.Button}");
        }
    }

    /// <summary>The controls page has every button of a console, inside of the picture and none over another.</summary>
    [Fact]
    public void Every_console_has_its_own_controller_on_the_controls_page()
    {
        foreach (var c in GameSystem.All)
        {
            var plan = PadPlan.Of(c);
            Assert.Equal(c.Buttons.Keys.Order(), plan.Parts.Select(p => p.Button).Concat(plan.Sticks.Where(s => s.Button is not null).Select(s => s.Button!.Value)).Order());
            Assert.Equal(c.Sticks, plan.Sticks.Count > 0);
            // The pointer finds each one, also those that the body covers a part of, where their name is written.
            Assert.All(plan.Parts, p => Assert.Equal(p.Button, plan.At(p.Behind ? p.At : new(p.Shape.Bounds.X + p.Shape.Bounds.Width / 2, p.Shape.Bounds.Y + p.Shape.Bounds.Height / 2))));
            Assert.All(plan.Parts, p => Assert.True(plan.Frame.Contains(p.Shape.Bounds) && plan.Frame.Contains(p.At), $"{c.Name} {p.Button}"));
            var front = plan.Parts.Where(p => !p.Behind).ToList();
            foreach (var (a, b) in front.SelectMany((a, i) => front.Skip(i + 1).Select(b => (a, b))))
                Assert.True(System.Windows.Media.Geometry.Combine(a.Shape, b.Shape, System.Windows.Media.GeometryCombineMode.Intersect, null).GetArea() < 1, $"{c.Name}: {a.Button} over {b.Button}");
        }
        if (Environment.GetEnvironmentVariable("VIBECAST_SHOTS") is not { } to) return;
        var thread = new Thread(() =>
        {
            foreach (var (part, n) in new GameSystem?[] { null }.Concat(GameSystem.All).Select((c, i) => (c, i)).Chunk(9).Select((part, n) => (part, n)))
            {
                var sheet = new System.Windows.Controls.WrapPanel { Width = 1950, Background = VibeCast.Ui.Background };
                foreach (var (c, i) in part)
                {
                    var drawing = new PadDrawing(c);
                    if (i % 2 == 1) drawing.Light(1 << (int)(c ?? GameSystem.Snes).Buttons.Keys.ElementAt(4) | 1 << (int)Button.Up, Button.A, false, (1, 0, 0, -1));
                    sheet.Children.Add(new System.Windows.Controls.Viewbox { Width = 630, Height = 470, Margin = new(10), Child = drawing });
                }
                sheet.Measure(new(1950, 1480));
                sheet.Arrange(new(0, 0, 1950, 1480));
                sheet.UpdateLayout();
                var picture = new System.Windows.Media.Imaging.RenderTargetBitmap(1950, 1480, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                picture.Render(sheet);
                using var f = File.Create(Path.Combine(to, $"plans{n}.png"));
                var png = new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(picture) } };
                png.Save(f);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }

    /// <summary>A guest sees the same games as the host: with their facts and boxes, but nothing about where they lie.</summary>
    [Fact]
    public void The_games_of_the_host_arrive_as_they_are()
    {
        var games = GameSystem.All.SelectMany(s => Facts.Of(s).Games.Keys.Take(5).Select(key => Game.Example(s, key))).DistinctBy(g => g.Id).ToList();
        games.Add(Game.Of(@"C:\Somewhere\Homemade, The (Beta).sfc", null, 0x1234, 77));
        games.Add(Game.Of(@"C:\Somewhere\Two Discs (USA) (Disc 1).cue", null, 0x1235, 78, null, ["1", "2"]));
        var packed = HostGames.Pack(games);
        var there = HostGames.Unpack(new MemoryStream(packed)).ToDictionary(g => g.Id);
        Assert.Equal(games.Count, there.Count);
        foreach (var g in games)
        {
            var t = there[g.Id];
            Assert.Equal((g.Console.Id, g.Title, g.Tags, g.Fact?.Name, g.Fact?.Box, g.Discs.Count, true), (t.Console.Id, t.Title, t.Tags, t.Fact?.Name, t.Fact?.Box, t.Discs.Count, t.Theirs));
        }
        using var open = new StreamReader(new System.IO.Compression.GZipStream(new MemoryStream(packed), System.IO.Compression.CompressionMode.Decompress));
        Assert.DoesNotContain("Somewhere", open.ReadToEnd());
        Assert.Equal("00001234", HostGames.IdOf(new("", "retro", HostGames.KeyOf(there["00001234"]), "x", null, "")));
        Assert.Null(HostGames.IdOf(new("", "retro", "0123456789abcdef0123456789abcdef", "x", null, ""))); // From an older version.
    }

    [Theory]
    [InlineData("[null,{\"C\":\"nothing\",\"X\":1,\"N\":\"a\",\"S\":1},{\"C\":\"snes\",\"X\":1,\"N\":\"\",\"S\":1},{\"C\":\"snes\",\"X\":2,\"N\":\"Good\",\"S\":-5,\"D\":999999}]")]
    public void Nonsense_in_the_list_of_a_host_is_left_out(string text)
    {
        var to = new MemoryStream();
        using (var zip = new System.IO.Compression.GZipStream(to, System.IO.Compression.CompressionLevel.Fastest, true)) zip.Write(System.Text.Encoding.UTF8.GetBytes(text));
        to.Position = 0;
        var g = Assert.Single(HostGames.Unpack(to));
        Assert.Equal(("Good", 0L), (g.Title, g.Size));
    }
}
