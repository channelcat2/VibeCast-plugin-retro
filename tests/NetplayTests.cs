using System.Diagnostics;
using System.IO;
using System.IO.Hashing;
using VibeCast.Retro.Far;
using Xunit;
using Xunit.Abstractions;

namespace VibeCast.Retro.Tests;

/// <summary>Netplay, with the emulators themselves and a line that takes its time. Only runs with games, see <see cref="CoreTests.Roms"/>.</summary>
[Collection("One emulator at a time")]
public unsafe class NetplayTests(ITestOutputHelper say)
{
    [Theory, InlineData("n64", "2e4999ad2b1064b4"), InlineData("snes", "bdf7561fba7f0ae7")]
    public void Saves_from_before_the_last_change_of_an_emulator_are_known_to_load(string id, string before)
    {
        var now = Netplay.Mark(Path.Combine(AppContext.BaseDirectory, GameSystem.Of(id)!.Library));
        Assert.True(Netplay.Reads(now, now.ToLowerInvariant()));
        Assert.True(Netplay.Reads(now, before), $"The emulator was built anew. Try whether it reads older saved places, and then add {now} to Netplay.Alike.");
        Assert.False(Netplay.Reads(now, "0000000000000000"));
    }

    [Theory, MemberData(nameof(CoreTests.Roms), MemberType = typeof(CoreTests))]
    public void Whoever_joins_has_the_same_game(string rom)
    {
        if (rom == "") return;
        var game = Game.Of(rom, null, 0, 0);
        var console = game.Console;
        if (!Netplay.Knows(console)) return;
        var folder = Directory.CreateTempSubdirectory("net ").FullName;
        string Folder(string name) => Directory.CreateDirectory(Path.Combine(folder, name)).FullName;
        var library = Path.Combine(AppContext.BaseDirectory, console.Library);
        var options = Netplay.Options(console, Fit.Options(game, new()));
        const Device pad = Device.Controller;
        var host = Core.Load(library, rom, Folder("host"), folder, options, pad, pad)!;
        Core? sure = null, twin = null;
        try
        {
            sure = host.Twin(library, rom, Folder("sure"), folder, options, pad, pad)!;
            if (Netplay.Guesses(console)) twin = host.Twin(library, rom, Folder("twin"), folder, options, pad, pad)!;
            var shown = twin ?? sure;
            var follows = twin is null ? null : sure;

            // What each picture was, by its number.
            Dictionary<int, ulong> there = [], here = [];
            var seen = 0ul;
            Core.Picture See() => (data, w, h, pitch) => { var x = new XxHash3(); for (var y = 0; y < h; y++) x.Append(new ReadOnlySpan<byte>((byte*)data + y * pitch, w * 4)); seen = x.GetCurrentHashAsUInt64(); };
            host.OnPicture = See();
            var eye = See();

            // The line: everything takes some pictures long, and not always as many.
            var (tick, chance) = (0, new Random(3));
            Queue<(int At, byte[] What)> down = new(), slow = new(), up = new();
            void Put(Queue<(int, byte[])> q, byte[] m, int least, int most) => q.Enqueue((Math.Max(q.Count > 0 ? q.Last().Item1 : 0, tick + chance.Next(least, most + 1)), m));
            var lead = new Leading(console, new("x", "x"), m => Put(down, m, 2, 5), m => Put(slow, m, 4, 9));
            Held Press(int player, int frame) { var r = new Random(frame / 9 * 10 + player); return new(r.Next(3) == 0 ? 1 << r.Next(16) : 0, console.Sticks ? r.Next(-9, 10) / 9f : 0, 0, 0, 0); }
            var pads = new Queue<(int Frame, Held Held)>();
            var (newest, held) = (0, default(Held));
            var lost = "";
            var log = new List<string>();
            var follow = new Following(console, () => [Press(1, tick)], () => [1], () => 7, () => false, () => console.Sticks, m => Put(up, m, 2, 5), log.Add) { Lost = why => lost = why };
            int asked = 0, first = -1;
            double most = 0, all = 0;
            byte[] place = [];
            for (; tick < 1500; tick++)
            {
                host.Use();
                if (tick == 700) { place = host.Save(); host.Touch(); }
                if (tick == 900) Assert.True(host.Restore(place));
                if (tick == 1300) host.Reset();
                if (tick == 1100) lead.Ask(9); // Somebody else joins.
                while (up.TryPeek(out var u) && u.At <= tick)
                {
                    up.Dequeue();
                    if (u.What[0] == Msg.Asks) { lead.Ask(7); asked++; }
                    else if (Msg.TryPads(u.What, out var f, out _, out var p)) { pads.Enqueue(((int)f, p[0])); newest = (int)f; }
                }
                while (pads.TryPeek(out var q) && q.Frame <= lead.Frame) { held = q.Held; pads.Dequeue(); }
                Held[] now = [Msg.Round(Press(0, tick)), held, default, default, default];
                var frame = lead.Frame;
                if (first < 0) first = frame;
                lead.Step(host, now, [((byte)7, newest - frame)], (options, pad, pad));
                Netplay.Put(host, console, now);
                host.Run();
                there[frame] = seen;

                while (down.TryPeek(out var d) && d.At <= tick) { down.Dequeue(); follow.Take(d.What); }
                while (slow.TryPeek(out var d) && d.At <= tick) { slow.Dequeue(); follow.Take(d.What); }
                shown.Use();
                var t = Stopwatch.GetTimestamp();
                if (follow.Step(shown, follows, on => shown.OnPicture = on ? eye : null)) here[follow.At] = seen;
                var took = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
                (most, all) = (Math.Max(most, tick > 100 ? took : 0), all + took);
                shown.OnPicture = eye;
            }
            // Those that were guessed can be wrong, but most of them are not, and nothing is wrong for long.
            var same = here.Count(h => there.TryGetValue(h.Key, out var x) && x == h.Value);
            say.WriteLine($"{Path.GetFileName(rom)}: {same} of {here.Count} pictures the same, {there.Values.Distinct().Count()} different ones. {all / tick:0.0} ms each and at most {most:0}. {follow.Describe()}. {lost} {string.Join("; ", log)}");
            Assert.Equal("", lost);
            Assert.Equal(0, follow.Done.Misses);
            Assert.Equal(1, asked);
            Assert.True(here.Count > 1200);
            Assert.True(same > here.Count * 0.5);
        }
        finally
        {
            foreach (var c in new[] { twin, sure }) if (c is not null) { c.Use(); c.Close(); }
            host.Use();
            host.Close();
        }
    }
}
