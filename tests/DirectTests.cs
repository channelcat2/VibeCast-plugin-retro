using System.IO;
using System.IO.Pipes;
using System.Net;
using System.Net.WebSockets;
using VibeCast.Core;
using VibeCast.Retro.Far;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>The direct way between two on the same network, with a server in between that takes its time.</summary>
[Collection("Direct")]
public sealed class DirectTests
{
    [CollectionDefinition("Direct", DisableParallelization = true)] public sealed class Alone;

    /// <summary>The server's part: passes on what both say, some milliseconds later.</summary>
    internal sealed class Middle : IDisposable
    {
        private readonly FarTests.Near _host = new() { Me = new("a", "Ann", "", 0) }, _guest = new() { Me = new("b", "Bo", "", 1) };
        private readonly CancellationTokenSource _stop = new();
        public int FromHost, FromGuest;
        /// <summary>Nothing comes from the guest any more.</summary>
        public volatile bool Silent;
        public IServer Host => _host;
        public IServer Guest => _guest;

        /// <summary>The guest is another program, which opens this.</summary>
        public string? Pipe { get; init; }
        private async Task<WebSocket> Outside()
        {
            var pipe = new NamedPipeServerStream(Pipe!, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            await pipe.WaitForConnectionAsync(_stop.Token);
            return WebSocket.CreateFromStream(pipe, new() { IsServer = true });
        }

        public async Task Run(int ms)
        {
            var there = Pipe is null ? null : await Outside();
            while (_host.Other is null || there is null && _guest.Other is null) await Task.Delay(2);
            there ??= _guest.Other!;
            var one = new SemaphoreSlim(1);
            await Say(_host.Other!, [Msg.Server, Msg.Came, 3, (byte)'b'], one);
            _ = Pass(_host.Other!, there, ms, m =>
            {
                Interlocked.Increment(ref FromHost);
                return m[0] != Msg.Lends || (m[1] >> 3 & 1) != 0 ? m : null;
            }, new(1));
            _ = Pass(there, _host.Other!, ms, m => { Interlocked.Increment(ref FromGuest); return Silent ? null : [3, .. m]; }, one);
        }

        public Task Leave() => Say(_host.Other!, [Msg.Server, Msg.Left, 3], new(1));
        private async Task Say(WebSocket to, byte[] m, SemaphoreSlim one)
        {
            await one.WaitAsync(_stop.Token);
            try { await to.SendAsync(m, WebSocketMessageType.Binary, true, _stop.Token); } finally { one.Release(); }
        }

        private async Task Pass(WebSocket from, WebSocket to, int ms, Func<byte[], byte[]?> how, SemaphoreSlim one)
        {
            var waits = System.Threading.Channels.Channel.CreateUnbounded<(long At, byte[] M)>();
            _ = Task.Run(async () =>
            {
                await foreach (var (at, m) in waits.Reader.ReadAllAsync(_stop.Token))
                {
                    if (at - Environment.TickCount64 is > 0 and var left) await Task.Delay((int)left, _stop.Token);
                    await Say(to, m, one);
                }
            });
            var (buffer, n) = (new byte[2 << 20], 0);
            while (!_stop.IsCancellationRequested)
            {
                var got = await from.ReceiveAsync(buffer.AsMemory(n), _stop.Token);
                n += got.Count;
                if (!got.EndOfMessage) continue;
                if (how(buffer[..n]) is { } m) waits.Writer.TryWrite((Environment.TickCount64 + ms, m));
                n = 0;
            }
        }

        public void Dispose() => _stop.Cancel();
    }

    [Fact]
    public async Task Everything_arrives_once_and_in_order_while_the_way_changes()
    {
        const int lost = 10; // Of a hundred.
        Way.Wish = null;
        GuestLine.Pause = 1500; // Longer than it takes both to notice, and no longer than that.
        var (random, cut) = (new Random(5), false);
        Link.Drops = () => { lock (random) return cut || random.Next(100) < lost; };
        var (atGuest, atHost, log) = (new List<int>(), new List<int>(), new List<string>());
        using var middle = new Middle();
        void Log(string s) { lock (log) log.Add(s); }
        static int Number(ReadOnlySpan<byte> m) => BitConverter.ToInt32(m[1..]);
        using var host = new HostLine(middle.Host, "show", m => { if (m[0] != Msg.Server && m[1] == Msg.Plays) lock (atHost) atHost.Add(Number(m.AsSpan(1))); }, _ => { }, () => { }, Log);
        using var guest = new GuestLine(middle.Guest, "watch", m => { if (m[0] is Msg.Turns or Msg.Lends) lock (atGuest) atGuest.Add(m[0] == Msg.Lends ? BitConverter.ToInt32(m, 5) : Number(m)); }, _ => { }, Log);
        using var stop = new CancellationTokenSource(60_000);
        // The way over the server is so much longer that the direct one is found to be better also while the PC has a lot to do.
        const int ms = 60;
        await middle.Run(ms);
        while (!host.Open) await Task.Delay(2, stop.Token);
        host.Send([Msg.About, 1]);

        var (down, up) = (0, 0);
        async Task Play(Func<bool> until)
        {
            while (!until())
            {
                // Mostly short ones, some for one guest alone, and now and then a large one.
                down++;
                host.Send(down % 7 == 0 ? Msg.Lend(1 << 3, 1, down, new byte[9]) : [Msg.Turns, .. BitConverter.GetBytes(down), .. new byte[down % 50 == 0 ? 60_000 : 20]]);
                guest.Send([Msg.Plays, .. BitConverter.GetBytes(++up), 1, 2, 3]);
                await Task.Delay(2, stop.Token);
            }
        }
        async Task Same(int times)
        {
            var end = Environment.TickCount64 + times;
            await Play(() => Environment.TickCount64 > end);
        }
        await Play(() => guest.Direct is not null && host.Direct(3));
        Assert.InRange(guest.Direct!.Value, 0, ms - 1);
        await Same(1000);
        // Nothing goes over the server now.
        var (fromHost, fromGuest) = (middle.FromHost, middle.FromGuest);
        await Same(500);
        Assert.InRange(middle.FromHost - fromHost, 0, 2);
        Assert.InRange(middle.FromGuest - fromGuest, 0, 2);
        cut = true;
        await Play(() => guest.Direct is null && !host.Direct(3));
        await Same(400);
        cut = false;
        var give = Environment.TickCount64 + 60_000;
        while (true)
        {
            if (Environment.TickCount64 > give) lock (atGuest) lock (atHost) Assert.Fail($"down {down}: {string.Join(',', Enumerable.Range(1, down).Except(atGuest))}  up {up}: {string.Join(',', Enumerable.Range(1, up).Except(atHost))} twice {atGuest.Count - atGuest.Distinct().Count()} {atHost.Count - atHost.Distinct().Count()}");
            lock (atGuest) lock (atHost) if (atGuest.Count >= down && atHost.Count >= up) break;
            await Task.Delay(10, stop.Token);
        }
        Assert.Equal(Enumerable.Range(1, down), atGuest);
        Assert.Equal(Enumerable.Range(1, up), atHost);
        // It comes back some time later, and ends when the server says that they left.
        await Play(() => guest.Direct is not null && host.Direct(3));
        await middle.Leave();
        while (host.Direct(3)) await Task.Delay(5, stop.Token);
        Link.Drops = null;
    }

    [Fact]
    public async Task It_stays_with_the_server_when_that_is_as_fast()
    {
        Way.Wish = null;
        // The direct way takes its time, or a PC with a lot to do can make the server the slower one.
        Link.Drops = () => { Thread.Sleep(20); return false; };
        using var stop = new CancellationTokenSource(60_000);
        var said = new List<string>();
        using var middle = new Middle();
        using var host = new HostLine(middle.Host, "show", _ => { }, _ => { }, () => { }, _ => { });
        using var guest = new GuestLine(middle.Guest, "watch", _ => { }, _ => { }, s => { lock (said) said.Add(s); });
        await middle.Run(0);
        while (!host.Open) await Task.Delay(2, stop.Token);
        host.Send([Msg.About, 1]);
        while (true) { lock (said) if (said.Count > 0) break; await Task.Delay(10, stop.Token); }
        lock (said) Assert.Contains("ms directly", Assert.Single(said)); // There was one, and it was not better.
        Assert.Null(guest.Direct);
        Assert.False(host.Direct(3));
        Link.Drops = null;
    }

    [Fact]
    public void Only_addresses_of_the_same_own_network_are_tried()
    {
        static Place At(string a, int prefix = 24, int port = 5) => new(IPAddress.Parse(a), prefix, port);
        Assert.True(At("192.168.1.4").Near(At("192.168.1.9")));
        Assert.False(At("192.168.1.4").Near(At("192.168.2.9")));
        Assert.True(At("10.1.4.4", 8).Near(At("10.200.1.1", 8)));
        Assert.False(At("8.8.8.8").Near(At("8.8.8.9")));
        Assert.True(At("172.16.0.3", 32).Near(At("172.16.0.3", 32)));
        Assert.False(At("172.16.0.3", 32).Near(At("172.16.0.4", 32)));
        Assert.Equal([At("192.168.1.4", 24, 60_123)], Place.Read(Place.Pack([At("192.168.1.4", 24, 60_123), At("8.8.8.8"), At("10.0.0.1", 8, 0)])));
        Assert.Empty(Place.Read([1, 2, 3]));
    }

    [Fact]
    public async Task Whoever_does_not_have_the_key_is_not_heard()
    {
        Link.Drops = null;
        var heard = 0;
        var over = new TaskCompletionSource<string>();
        using var one = new Link((_, _) => heard++, (_, why) => over.TrySetResult(why));
        using var two = new Link((_, _) => heard++, (_, _) => { });
        one.Begin(new byte[32], true, two.Places);
        two.Begin([.. Enumerable.Repeat((byte)1, 32)], false, one.Places);
        two.Send([Msg.Turns, 1]);
        Assert.Equal("the two can't reach each other", await over.Task.WaitAsync(TimeSpan.FromSeconds(60)));
        Assert.Equal(0, heard);
    }
}
