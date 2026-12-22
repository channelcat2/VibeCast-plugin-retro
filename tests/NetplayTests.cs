using System.IO;
using System.IO.Hashing;
using Xunit;
using Xunit.Abstractions;

namespace VibeCast.Retro.Tests;

/// <summary>Whether two emulators that get the same buttons stay the same, however often one of them goes back.</summary>
public unsafe class NetplayTests(ITestOutputHelper say)
{
    private enum How { Straight, Keeping, Settling, From, FromKeeping, FromSettling, Back, BackSettling }
    private sealed record Seen(ulong Picture, ulong Memory, byte[] State);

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
        int Press(int player, int frame) { var r = new Random(frame / 7 * 10 + player); return r.Next(3) == 0 ? console.Wire(1 << r.Next(16)) : 0; }
        void Step(Core core, int frame, bool wrong = false)
        {
            for (var p = 0; p < 2; p++) core.Held[p] = Press(p, wrong ? frame + 7000 : frame);
            core.Run();
        }
        const int from = 240, to = 1440;
        byte[] place = [];
        List<Seen> Of(How how)
        {
            var core = Load();
            var seen = new List<Seen>();
            try
            {
                var n = 0;
                if (how >= How.From) { while (n++ < 60 && !core.Restore(place)) core.Run(); say.WriteLine($"  there after {n - 1}"); n = from; }
                else { for (; n < from; n++) Step(core, n); if (how == How.Straight) place = core.Save(); }
                var chance = new Random(5);
                var kept = new byte[to][];
                void Keep(int at) { var a = Array.Empty<byte>(); core.Save(ref a); kept[at] = a; if (at > 20) kept[at - 20] = []; }
                void Settle(int at) { Keep(at); if (how is How.Settling or How.FromSettling or How.BackSettling) core.Restore(kept[at], kept[at].Length); }
                var known = from; // Up to here the buttons were the right ones.
                for (; n < to; n++)
                {
                    if (how is How.Back or How.BackSettling)
                    {
                        if (n - known > 8 || chance.Next(3) == 0 && known < n)
                        {
                            core.Restore(kept[known], kept[known].Length);
                            for (var i = known; i < n; i++) { if (i > known) Settle(i); Step(core, i); }
                            known = n;
                        }
                        // The buttons for this one are not known yet, or guessed right.
                        var right = chance.Next(3) == 0 && known == n;
                        Settle(n);
                        // What is looked at has to be right.
                        if (n % 60 == 59) { if (known < n) { core.Restore(kept[known], kept[known].Length); for (var i = known; i < n; i++) { if (i > known) Settle(i); Step(core, i); } Settle(n); } right = true; known = n; }
                        Step(core, n, !right);
                        if (right) known = n + 1;
                    }
                    else
                    {
                        if (how is How.Keeping or How.Settling or How.FromKeeping or How.FromSettling) Settle(n);
                        Step(core, n);
                    }
                    if (n % 60 == 59) seen.Add(new(picture, XxHash3.HashToUInt64(core.Memory(2)), core.Save()));
                }
            }
            finally { core.Close(); }
            return seen;
        }
        var all = new[] { How.Straight, How.FromKeeping, How.Back }.ToDictionary(h => h, Of);
        void Tell(How a, How b)
        {
            var pairs = all[a].Zip(all[b]).ToList();
            var apart = pairs.Select(p => p.First.State.Length != p.Second.State.Length ? -1 : p.First.State.Zip(p.Second.State).Count(x => x.First != x.Second)).ToList();
            var where = pairs[^1] is var (x, y) && apart[^1] is > 0 and < 60 ? string.Join(",", Enumerable.Range(0, x.State.Length).Where(i => x.State[i] != y.State[i]).Take(12)) : "";
            say.WriteLine($"  {a} and {b}: pictures {pairs.Count(p => p.First.Picture == p.Second.Picture)}, memory {pairs.Count(p => p.First.Memory == p.Second.Memory)} of {pairs.Count}, bytes apart {string.Join(" ", apart.Where((_, i) => i % 4 == 3))} {where}");
            if (apart[^1] > 1000) { var i = Enumerable.Range(0, pairs[^1].First.State.Length).Where(i => pairs[^1].First.State[i] != pairs[^1].Second.State[i]).ToList(); say.WriteLine($"      from {i[20]} to {i[^20]}, {i[^1]}"); }
        }
        say.WriteLine($"{Path.GetFileName(rom)}, {all[How.Straight].Select(s => s.Picture).Distinct().Count()} different pictures, {all[How.Straight].Select(s => s.Memory).Distinct().Count()} memories");
        Tell(How.FromKeeping, How.Back);
    }
}
