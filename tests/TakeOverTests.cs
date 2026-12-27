using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using VibeCast.Retro.Far;
using Xunit;
using Xunit.Abstractions;

namespace VibeCast.Retro.Tests;

/// <summary>Somebody else in the party runs the game from now on, and gives it back.</summary>
[Collection("One emulator at a time")]
public sealed class TakeOverTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("retro over ").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void Only_what_changed_travels()
    {
        var random = new Random(3);
        var one = new byte[1_000_003];
        random.NextBytes(one);
        var two = one.ToArray();
        for (var i = 0; i < 40; i++) two[random.Next(two.Length)] ^= 0x55;
        two[^1]++;
        Assert.Equal(one, Moment.Unpack(null, Moment.Pack(null, one)));
        var small = Moment.Pack(one, two);
        Assert.True(small.Length < 20_000, $"{small.Length}");
        Assert.Equal(two, Moment.Unpack(one, small));
        // It may have become longer or shorter.
        foreach (var length in new[] { 1, 4096, 900_001, 1_300_000 })
        {
            var other = new byte[length];
            one.AsSpan(0, Math.Min(length, one.Length)).CopyTo(other);
            Assert.Equal(other, Moment.Unpack(one, Moment.Pack(one, other)));
        }
        Assert.Null(Moment.Unpack(null, small));
        Assert.Null(Moment.Unpack(one, small[..(small.Length / 2)]));
        Assert.Null(Moment.Unpack(one, [1, 2, 3]));
    }

    [Fact]
    public async Task Moments_go_both_ways_and_get_smaller()
    {
        var (toGuest, toHost) = (new BlockingCollection<byte[]>(), new BlockingCollection<byte[]>());
        var (atGuest, atHost) = (new ConcurrentQueue<(int, byte[])>(), new ConcurrentQueue<(int, byte[])>());
        var host = new Carrier(true, toGuest.Add, (n, all) => atHost.Enqueue((n, all)));
        var guest = new Carrier(false, toHost.Add, (n, all) => atGuest.Enqueue((n, all)));
        _ = Task.Run(() => { foreach (var m in toGuest.GetConsumingEnumerable()) guest.Take(m); });
        _ = Task.Run(() => { foreach (var m in toHost.GetConsumingEnumerable()) host.Take(m); });
        var all = new byte[3 << 20];
        new Random(1).NextBytes(all);
        Assert.True(await host.Send(all).There.WaitAsync(TimeSpan.FromSeconds(20)));
        var first = host.Bytes;
        for (var i = 0; i < 6; i++)
        {
            all = all.ToArray();
            all[i * 100_000]++;
            var (from, there) = i % 2 == 0 ? (guest, atHost) : (host, atGuest);
            var (number, done) = from.Send(all, true);
            Assert.True(await done.WaitAsync(TimeSpan.FromSeconds(20)));
            for (var w = 0; w < 1000 && !there.Any(t => t.Item1 == number); w++) await Task.Delay(5);
            Assert.Equal(all, there.Last().Item2);
        }
        Assert.True(host.Bytes - first < 20_000 && guest.Bytes < 20_000, $"{first}, then {host.Bytes - first} and {guest.Bytes}");
        // One that is not needed any more gives way to the next.
        var slow = host.Send([.. Enumerable.Repeat((byte)7, 100)]);
        Assert.True(await host.Send(all).There.WaitAsync(TimeSpan.FromSeconds(20)));
        await slow.There;
        toGuest.CompleteAdding();
        toHost.CompleteAdding();
    }

    public static TheoryData<string> Games()
    {
        var all = new TheoryData<string> { "sfc", "z64" };
        if (Environment.GetEnvironmentVariable("RETRO_ROMS") is { } f) foreach (var r in Directory.GetFiles(f).Where(f => Library.IsGame(f) && Netplay.Knows(Game.Of(f, null, 0, 0).Console))) all.Add(r);
        return all;
    }

    private string Rom(string which)
    {
        if (which.Length > 3) return which;
        var rom = Path.Combine(_folder, "pads." + which);
        File.WriteAllBytes(rom, which == "sfc" ? FarTests.PadRom() : FarTests.PadRom64());
        return rom;
    }

    /// <summary>A window that nobody sees.</summary>
    internal sealed class Unseen : IDisposable
    {
        private readonly Thread _thread;
        private uint _id;
        public nint Handle { get; private set; }
        public Unseen(int w = 640, int h = 480)
        {
            using var made = new ManualResetEventSlim();
            _thread = new(() =>
            {
                Handle = CreateWindowExW(0x08000080, "STATIC", "", 0x80000000, 0, 0, w, h, 0, 0, 0, 0); // Never in front, and not in the taskbar.
                _id = GetCurrentThreadId();
                made.Set();
                while (GetMessageW(out var m, 0, 0, 0) > 0) DispatchMessageW(m);
                DestroyWindow(Handle);
            }) { IsBackground = true };
            _thread.Start();
            made.Wait();
        }
        public void Dispose() { PostThreadMessageW(_id, 0x12, 0, 0); _thread.Join(2000); }
        [StructLayout(LayoutKind.Sequential)] private struct Message { public nint Window; public uint What; public nint A, B; public uint Time; public int X, Y; }
        [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint CreateWindowExW(uint more, string kind, string title, uint style, int x, int y, int w, int h, nint owner, nint menu, nint program, nint arg);
        [DllImport("user32")] private static extern int GetMessageW(out Message m, nint window, uint from, uint to);
        [DllImport("user32")] private static extern nint DispatchMessageW(in Message m);
        [DllImport("user32")] private static extern bool DestroyWindow(nint window);
        [DllImport("user32")] private static extern bool PostThreadMessageW(uint thread, uint what, nint a, nint b);
        [DllImport("kernel32")] private static extern uint GetCurrentThreadId();
    }

    private sealed class Clear : VideoFilter
    {
        public override string Id => "clear";
        public override string Name => "Clear";
        public override string Help => "";
        public override IFilterPass Create(nint device) => new Pass();
        private sealed class Pass : IFilterPass { public void Draw(in FilterFrame frame, IReadOnlyDictionary<string, double> values) { } public void Dispose() { } }
    }

    /// <summary>What the other PC says of itself.</summary>
    internal sealed record Told(bool Ready, bool Runs, bool Afar, long Pictures, bool Plays, string? Refused, uint One, uint Two, uint Own, string[] Log);

    private static Pads PadsOf(Pad pad, GameSystem console, Action<string> say) { var p = new Pads(new(), () => false, a => a(), say, 0); p.Add(pad); p.For = console.Id; p.Sticks = console.Sticks; return p; }
    internal static Showing Plain => new(new Clear(), new Dictionary<string, double>(), "tv", 200);
    private static Session SessionOf(Game game, string rom, string folder) => new(game.Console, null, 0, Path.Combine(AppContext.BaseDirectory, game.Console.Library), rom, Directory.CreateDirectory(folder).FullName, AppContext.BaseDirectory, Fit.Options(game, new()), Device.Controller, Device.Controller, false, 0, null);
    /// <summary>What the console itself read of its first two controllers, and a number that only this test writes.</summary>
    private static Task<(uint One, uint Two, uint Own)> Look(Runner r) => r.Do(c => { var m = MemoryMarshal.Cast<byte, uint>(c.Memory(2)); return m.Length == 0 ? default : (m[0x380000 / 4], m[0x380004 / 4], m[0x3A0000 / 4]); });
    private static Task<bool> Set(Runner r, uint own) => r.Do(c => { MemoryMarshal.Cast<byte, uint>(c.Memory(2))[0x3A0000 / 4] = own; return true; });

    /// <summary>The PC of the guest, as a program of its own, for there is one emulator in each. Does what it reads, line by line, and says how it is.</summary>
    internal static class Guest
    {
        public static int Run(string pipe, string rom, string folder)
        {
            var log = new List<string>();
            void Say(string s) { lock (log) log.Add($"{Environment.TickCount64 % 100_000} guest: {s}"); }
            Way.Wish = "never";
            var game = Game.Of(rom, null, 0, 0);
            var pad = new Pads.Pretended(1);
            using var window = new Unseen();
            var pads = PadsOf(pad, game.Console, Say);
            using var far = new Joining(new FarTests.Near { Me = new("b", "Bo", "", 1), Pipe = pipe }, "key", window.Handle, false, pads, Plain, Say);
            far.Stream(true);
            string? refused = null;
            using var side = new GuestSide(far, Say) { Step = r => { r.Step(far.HandOver()); return Task.CompletedTask; } };
            side.Refused += w => refused = w;
            using var runner = new Runner(SessionOf(game, rom, folder) with { Standby = true }, window.Handle, pads, Plain, Say);
            var ready = false;
            runner.Warmed += () => { side.Runner = runner; ready = true; };
            while (Console.ReadLine() is { } line && line != "end")
            {
                var (what, more) = (line.Split(' ')[0], line.Contains(' ') ? line[(line.IndexOf(' ') + 1)..] : "");
                if (what == "ask") { refused = null; side.Ask(new("a", more)); }
                else if (what == "back") side.Back();
                else if (what == "broken") side.Broken();
                else if (what == "press") pad.Down1.Add(Pad.South);
                else if (what == "let") pad.Down1.Remove(Pad.South);
                else if (what == "set") Set(runner, uint.Parse(more)).Wait();
                var look = what == "look" ? Look(runner).Result : default;
                lock (log) { Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new Told(ready, side.Runs, runner.Afar, far.Distant.Pictures, far.Mine.Any(s => s.Player == 1), refused, look.One, look.Two, look.Own, [.. log]))); log.Clear(); }
            }
            return 0;
        }
    }

    /// <summary>Two PCs of a party with a line between them that takes its time each way. The host is here.</summary>
    private sealed class Two : IDisposable
    {
        public readonly DirectTests.Middle Middle = new() { Pipe = "vibecast-over-" + Guid.NewGuid().ToString("N") };
        public readonly Sharing Sharing;
        public readonly HostSide Host;
        public readonly Runner AtHost;
        public readonly Pads.Pretended HostPad = new(0);
        public readonly List<string> Log = [];
        private readonly Unseen _window = new();
        private readonly Process _guest;

        public Two(string rom, string folder, int ms)
        {
            Way.Wish = "never";
            var game = Game.Of(rom, null, 0, 0);
            _ = Middle.Run(ms);
            _guest = Process.Start(new ProcessStartInfo("dotnet", [typeof(TakeOverTests).Assembly.Location, "guest", Middle.Pipe!, rom, Path.Combine(folder, "guest")]) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true })!;
            _guest.ErrorDataReceived += (_, e) => { if (e.Data is { } s) Say("guest's error: " + s); };
            _guest.BeginErrorReadLine();
            Sharing = new(Middle.Host, game, "key", game.Console.Sticks, id => id, () => [0], Say);
            AtHost = new(SessionOf(game, rom, Path.Combine(folder, "host")), _window.Handle, PadsOf(HostPad, game.Console, Say), Plain, Say) { Shares = Sharing };
            Host = new(Sharing, game.Console, () => AtHost, Say) { Patience = 3000 };
            Sharing.Takes = new("a", "mark");
        }
        public Told Ask(string line = "state")
        {
            _guest.StandardInput.WriteLine(line);
            while (true)
            {
                var s = _guest.StandardOutput.ReadLine();
                if (s is null) { lock (Log) throw new InvalidOperationException("The guest ended. " + string.Join("\n", Log)); }
                if (!s.StartsWith("{\"Ready")) continue; // The emulator says something too.
                var told = System.Text.Json.JsonSerializer.Deserialize<Told>(s)!;
                lock (Log) Log.AddRange(told.Log);
                return told;
            }
        }
        public void Say(string s) { lock (Log) Log.Add($"{Environment.TickCount64 % 100_000} {s}"); }
        public string All { get { lock (Log) return string.Join("\n", Log); } }
        public void Dispose()
        {
            try { _guest.StandardInput.WriteLine("end"); if (!_guest.WaitForExit(5000)) _guest.Kill(); } catch (Exception e) when (e is IOException or InvalidOperationException) { }
            AtHost.Dispose(); Sharing.Dispose(); Middle.Dispose(); _window.Dispose(); Way.Wish = null;
        }
    }

    private static async Task Until(Two t, Func<bool> what, string name, int seconds = 30)
    {
        for (var end = Environment.TickCount64 + seconds * 1000; !what(); await Task.Delay(5))
            if (Environment.TickCount64 > end) { var (told, ran) = (t.Ask(), t.AtHost.Do(c => c.Ran)); Assert.Fail($"{name} never came, at {t.Host.Stand}, the host made {(ran.Wait(3000) ? ran.Result : "no")} pictures, {told with { Log = [] }}. {t.All}"); }
    }

    [Fact]
    public async Task A_guest_takes_the_game_over_and_gives_it_back()
    {
        const int ms = 40; // With the server so far away it matters who runs the game.
        using var t = new Two(Rom("z64"), _folder, ms);
        await Until(t, () => t.Ask() is { Ready: true, Plays: true, Pictures: > 60 }, "the stream");
        await Set(t.AtHost, 1234);
        var before = await Press(t, true, false);
        for (var round = 0u; round < 2; round++) // The host takes it back, and then the guest gives it back.
        {
            t.Ask("ask mark");
            await Until(t, () => t.Ask().Runs && t.Host.Stand == Stand.Away, "the change");
            Assert.Equal(1234 + round, t.Ask("look").Own);
            Assert.True(t.AtHost.Afar && !t.Ask().Afar);
            Assert.Equal(t.Sharing.Others.Single().Person, t.Sharing.RunsAt); // The console stands beside them.
            var still = t.Host.Took.Still;
            // Both controllers reach the game where it runs now, one's own at once.
            var own = await Press(t, true, true);
            var other = await Press(t, false, true);
            await Until(t, () => t.Host.Delay > 0, "a picture at the host");
            var delay = t.Host.Delay;
            t.Ask($"set {1235 + round}");
            // The host can save meanwhile.
            await t.Host.Fresh(3000);
            Assert.Equal(1235 + round, (await Look(t.AtHost)).Own);
            if (round == 1) t.Ask("back"); else t.Host.Back();
            await Until(t, () => t.Host.Stand == Stand.Here && !t.AtHost.Afar && t.Ask().Afar, "the way back");
            Assert.Equal(t.Middle.Host.Me!.Id, t.Sharing.RunsAt);
            Assert.Equal(1235 + round, (await Look(t.AtHost)).Own);
            var pictures = t.Ask().Pictures;
            await Until(t, () => t.Ask().Pictures > pictures + 30, "the stream afterwards");
            var again = await Press(t, true, false);
            output.WriteLine($"{ms} ms each way: the guest's button reached the game after {before:0} ms, after {own:0} ms once taken over, and after {again:0} ms when given back. The host's after {other:0} ms, with the picture after {delay} ms. The game stood still for {still:0} ms, and {t.Host.Took.Still:0} ms on the way back.");
            Assert.True(own < before, $"{own} and {before}");
        }
        output.WriteLine(t.All);
    }

    /// <summary>How long a button takes until the console has read it, in milliseconds.</summary>
    private static async Task<double> Press(Two t, bool guests, bool atGuest)
    {
        async Task<bool> Held() { if (atGuest) return t.Ask("look") is var g && (guests ? g.Two : g.One) != 0; var h = await Look(t.AtHost); return (guests ? h.Two : h.One) != 0; }
        async Task Hold(bool on)
        {
            if (guests) t.Ask(on ? "press" : "let"); else if (on) t.HostPad.Down1.Add(Pad.South); else t.HostPad.Down1.Remove(Pad.South);
            for (var end = Environment.TickCount64 + 10_000; await Held() != on;) if (Environment.TickCount64 > end) { t.Ask(); Assert.Fail($"the button never {(on ? "came" : "went")}. {t.All}"); }
        }
        var all = new List<double>();
        for (var i = 0; i < 5; i++)
        {
            var from = Stopwatch.GetTimestamp();
            await Hold(true);
            all.Add(Stopwatch.GetElapsedTime(from).TotalMilliseconds);
            await Hold(false);
            await Task.Delay(20 + i * 7);
        }
        return all.Order().ElementAt(2);
    }

    /// <summary>Whatever happens to the one who runs it, the host goes on with the game.</summary>
    [Fact] public Task The_host_goes_on_when_the_other_side_leaves() => Goes_on("left");
    [Fact] public Task The_host_goes_on_when_the_other_side_is_silent() => Goes_on("silent");
    [Fact] public Task The_host_goes_on_when_the_other_side_breaks() => Goes_on("broken");
    private async Task Goes_on(string how)
    {
        using var t = new Two(Rom("z64"), _folder, 5);
        string? lost = null;
        t.Host.Lost += w => lost = w;
        await Until(t, () => t.Ask() is { Ready: true, Pictures: > 60 }, "the stream", 120);
        await Set(t.AtHost, 7);
        t.Ask("ask mark");
        await Until(t, () => t.Host.Stand == Stand.Away, "the change");
        t.Ask("set 8");
        await t.Host.Fresh(3000);
        if (how == "left") await t.Middle.Leave();
        else if (how == "silent") t.Middle.Silent = true;
        else t.Ask("broken");
        await Until(t, () => t.Host.Stand == Stand.Here && !t.AtHost.Afar && lost is not null, "the game at the host");
        Assert.Equal(8u, (await Look(t.AtHost)).Own);
        var was = await t.AtHost.Do(c => c.Ran);
        await Until(t, () => t.AtHost.Do(c => c.Ran).Result > was + 30, "the next pictures");
    }

    [Fact]
    public async Task Nobody_takes_what_they_may_not_have()
    {
        using var t = new Two(Rom("z64"), _folder, 0);
        await Until(t, () => t.Ask() is { Ready: true, Pictures: > 60 }, "the stream", 120);
        t.Ask("ask another emulator");
        await Until(t, () => t.Ask().Refused is not null, "the answer");
        Assert.Contains("different", t.Ask().Refused);
        t.Sharing.Takes = null;
        t.Ask("ask mark");
        await Until(t, () => t.Ask().Refused is not null, "the answer");
        Assert.Contains("allow", t.Ask().Refused);
        Assert.Equal(Stand.Here, t.Host.Stand);
        Assert.False(t.Ask().Runs);
    }

    /// <summary>One emulator goes on where the other one stopped, and they stay the same game.</summary>
    [Theory, MemberData(nameof(Games))]
    public void A_game_goes_on_in_another_emulator(string which)
    {
        var rom = Rom(which);
        var game = Game.Of(rom, null, 0, 0);
        var console = game.Console;
        var options = Fit.Options(game, new());
        Core Load(string name) { var saves = Directory.CreateDirectory(Path.Combine(_folder, name)).FullName; return Core.Load(Path.Combine(AppContext.BaseDirectory, console.Library), rom, saves, AppContext.BaseDirectory, options, Device.Controller, Device.Controller)!; }
        var one = Load("one");
        byte[] all, later;
        try
        {
            for (var i = 0; i < Netplay.Warm - 1; i++) one.Run();
            Assert.Null(Moment.Of(one, options, Device.Controller, Device.Controller)); // Some break when that comes too early.
            for (var i = 0; i < 100; i++) one.Run();
            var t = Stopwatch.GetTimestamp();
            all = Moment.Of(one, options, Device.Controller, Device.Controller)!;
            var saved = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
            for (var i = 0; i < 60; i++) { one.Held[0] = i % 20 < 10 ? 1 : 0; one.Run(); }
            later = Moment.Of(one, options, Device.Controller, Device.Controller)!;
            t = Stopwatch.GetTimestamp();
            var (whole, part) = (Moment.Pack(null, all), Moment.Pack(all, later));
            output.WriteLine($"{Path.GetFileName(rom)}: {all.Length / 1024} KB in {saved:0.0} ms, {whole.Length / 1024} KB at first and {part.Length / 1024} KB a second later, packed in {Stopwatch.GetElapsedTime(t).TotalMilliseconds:0.0} ms together");
            Assert.Equal(later, Moment.Unpack(all, part));
        }
        finally { one.Close(); }
        var two = Load("two");
        try
        {
            var t = Stopwatch.GetTimestamp();
            Assert.True(Moment.Enter(two, console, later, out var about));
            Assert.Equal(options, about!.Options);
            output.WriteLine($"  gone to from a cold start in {Stopwatch.GetElapsedTime(t).TotalMilliseconds:0} ms");
            t = Stopwatch.GetTimestamp();
            Assert.True(Moment.Enter(two, console, later, out _));
            output.WriteLine($"  and when it ran already in {Stopwatch.GetElapsedTime(t).TotalMilliseconds:0.0} ms");
            Assert.True(Moment.Read(Moment.Of(two, options, Device.Controller, Device.Controller)!)!.Value.State.Length > 0);
            for (var i = 0; i < 60; i++) two.Run();
            Assert.False(two.Ended);
        }
        finally { two.Close(); }
    }
}

/// <summary>The tests start this program again as the PC of somebody else.</summary>
internal static class Program
{
    private static int Main(string[] args) => args is ["guest", var pipe, var rom, var folder] ? TakeOverTests.Guest.Run(pipe, rom, folder) : 0;
}
