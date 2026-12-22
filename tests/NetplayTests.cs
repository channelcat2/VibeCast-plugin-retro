using System.IO;
using System.IO.Hashing;
using Xunit;
using Xunit.Abstractions;

namespace VibeCast.Retro.Tests;

/// <summary>Whether two emulators that get the same buttons stay the same, however often one of them goes back.</summary>
public unsafe class NetplayTests(ITestOutputHelper say)
{
    [Theory, MemberData(nameof(CoreTests.Roms), MemberType = typeof(CoreTests))]
    public void Going_back_again_and_again_ends_in_the_same_place(string rom)
    {
        if (rom == "") return;
        var console = Game.Of(rom, null, 0, 0).Console;
        ulong picture = 0;
        Core Load()
        {
            var folder = Directory.CreateTempSubdirectory("net ").FullName;
            var game = Game.Of(rom, null, 0, 0);
            var core = Core.Load(Path.Combine(AppContext.BaseDirectory, game.Console.Library), rom, folder, folder, Fit.Options(game, new()), Device.Controller, Device.Controller)!;
            core.OnPicture = (data, w, h, pitch) => { var x = new XxHash3(); for (var y = 0; y < h; y++) x.Append(new ReadOnlySpan<byte>((byte*)data + y * pitch, w * 4)); picture = x.GetCurrentHashAsUInt64(); };
            return core;
        }
        int Press(int player, int frame) => console.Wire(new Random(frame / 7 * 10 + player).Next(4) == 0 ? 1 << new Random(frame / 7 * 10 + player).Next(16) : 0);
        void Step(Core core, int frame, bool wrong = false)
        {
            for (var p = 0; p < 2; p++) core.Held[p] = wrong ? Press(p, frame + 7000) : Press(p, frame);
            core.Run();
        }
        const int from = 240, to = 1200;
        // One goes straight on. Another keeps every place, but never goes back. The third is given the place of the first, and goes back most of the time.
        List<(string, ulong Picture, ulong State)> Of(string name, bool keeps, bool back, byte[]? start, out byte[] first)
        {
            var core = Load();
            var seen = new List<(string, ulong, ulong)>();
            first = [];
            try
            {
                var n = 0;
                if (start is not null) { while (n++ < 60 && !core.Restore(start)) core.Run(); n = from; }
                else { for (; n < from; n++) { if (keeps) { var a = Array.Empty<byte>(); core.Save(ref a); } Step(core, n); } first = core.Save(); }
                var chance = new Random(5);
                var kept = new Dictionary<int, byte[]>();
                double cost = 0;
                for (; n < to; n++)
                {
                    if (back && n - from > 10 && chance.Next(3) == 0)
                    {
                        var deep = chance.Next(1, 9);
                        // First the wrong way, as it is guessed, and then the right one.
                        for (var i = n; i < n + deep; i++) { var b = Array.Empty<byte>(); core.Save(ref b); if (i == n) kept[n] = b; Step(core, i, true); }
                        core.Restore(kept[n], kept[n].Length);
                    }
                    if (keeps || back) { var a = Array.Empty<byte>(); var c = System.Diagnostics.Stopwatch.StartNew(); core.Save(ref a); cost += c.Elapsed.TotalMilliseconds; }
                    Step(core, n);
                    if (n % 60 == 59) seen.Add((name, picture, XxHash3.HashToUInt64(core.Save())));
                }
                if (cost > 0) say.WriteLine($"{console.Name} {name}: {cost / (to - from):0.00} ms to keep {core.StateSize >> 10} KB");
            }
            finally { core.Close(); }
            return seen;
        }
        var plain = Of("straight", false, false, null, out var place);
        var kept = Of("keeping", true, false, null, out _);
        var again = Of("back and forth", true, true, place, out _);
        var quiet = Of("from there", false, false, place, out _);
        string Tell(List<(string, ulong Picture, ulong State)> other) => $"{other[0].Item1}: pictures {plain.Zip(other).Count(p => p.First.Picture == p.Second.Picture)}, states {plain.Zip(other).Count(p => p.First.State == p.Second.State)} of {plain.Count}";
        say.WriteLine($"{Path.GetFileName(rom)}: {Tell(kept)}; {Tell(again)}; {Tell(quiet)}");
        say.WriteLine($"keeping and back and forth: states {kept.Zip(again).Count(p => p.First.State == p.Second.State)}, pictures {kept.Zip(again).Count(p => p.First.Picture == p.Second.Picture)}");
    }
}
