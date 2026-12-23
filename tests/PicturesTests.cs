using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Retro;
using VibeCast.Retro.Room;
using Xunit;

namespace VibeCast.Retro.Tests;

public class PicturesTests
{
    /// <summary>Instead of a graphics card: it knows which places have a picture.</summary>
    private sealed class Places : IPlaces
    {
        public readonly HashSet<int> Covers = [], Fronts = [], Spines = [];
        public void Cover(int slot, byte[][] sizes) => Covers.Add(slot);
        public void Front(int slot, byte[][] sizes) => Fronts.Add(slot);
        public void Spine(int slot, byte[][] sizes) => Spines.Add(slot);
    }

    private static BitmapSource Red()
    {
        var b = BitmapSource.Create(8, 6, 96, 96, PixelFormats.Bgra32, null, Enumerable.Repeat(new byte[] { 20, 20, 230, 255 }, 48).SelectMany(x => x).ToArray(), 32);
        b.Freeze();
        return b;
    }

    private static List<Game> Games(int n) => [.. Enumerable.Range(0, n).Select(i => new Game($"g{i}", $"g{i}.sfc", null, (uint)(i * 7919), 1) { Title = $"Game {i}", Sort = $"GAME {i:000}" })];

    /// <summary>The boxes that stay without their picture when all is said to be there.</summary>
    /// <param name="real">All get their real covers in the end. Otherwise it is enough when each has something.</param>
    private static string Missing(Func<Game, Task<BitmapSource?>> load, int forget, bool real = true)
    {
        var games = Games(20);
        var shelf = new Shelf(games, games[..3], []);
        var said = new List<string>();
        using var p = new Pictures(Directory.CreateTempSubdirectory("boxes").FullName, load, () => false, s => { lock (said) said.Add(s); }) { Pause = 200 };
        var to = new Places();
        p.Around(shelf, shelf.Places[0]);
        if (forget >= 0) { Thread.Sleep(forget); p.Forget(); to = new Places(); }
        // The time is only for when it never comes: other work on the PC can hold up the threads that paint.
        var until = Environment.TickCount64 + 120000;
        for (var calm = 0; calm < 30; Thread.Sleep(5))
        {
            if (Environment.TickCount64 > until) return "it is never done";
            p.Take(to, 1, 40);
            calm = (real ? p.Real : p.Settled) ? calm + 1 : 0;
        }
        var gone = shelf.Places.DistinctBy(q => q.Game.Id).Where(q => { var t = new Thing(0, default); p.Dress(ref t, q, false); return t.Front < 0 || !to.Fronts.Contains(t.Front) || t.FrontIn < 1; }).Select(q => q.Game.Id).ToList();
        return string.Join(' ', gone);
    }

    [Fact]
    public async Task NoBoxStaysPlainWhenTheGraphicsCardStartsAnew()
    {
        var chance = new Random(4);
        // All at once, because they mostly wait.
        var bad = (await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => (At: chance.Next(0, 260), Slow: chance.Next(0, 2) * 170)).ToList().Select(c => Task.Factory.StartNew(
            () => Missing(async g => { await Task.Delay(c.Slow); return Red(); }, c.At) is { Length: > 0 } m ? $"{c.At} ms: {m}" : null, TaskCreationOptions.LongRunning)))).OfType<string>().ToList();
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    /// <summary>A leap needs many boxes at once, so what was made of a cover or of words is only read the next time. Another cover is another picture.</summary>
    [Fact]
    public void ABoxIsMadeOnlyOnce()
    {
        var games = Games(6);
        var shelf = new Shelf(games);
        var folder = Directory.CreateTempSubdirectory("boxes").FullName;
        List<(string Name, DateTime At)> Go(Func<Game, BitmapSource?> load)
        {
            using var p = new Pictures(folder, g => Task.FromResult(load(g)), () => false, _ => { }) { Gap = -1 };
            var to = new Places();
            p.Around(shelf, shelf.Places[0]);
            Assert.True(SpinWait.SpinUntil(() => { p.Take(to, 1, 40); Thread.Sleep(5); return p.Settled && to.Fronts.Count >= 6; }, 60000));
            return [.. new DirectoryInfo(Path.Combine(folder, "room")).GetFiles("*.front").Select(f => (f.Name, f.LastWriteTimeUtc)).Order()];
        }
        var first = Go(g => g.Id == "g0" ? null : Red());
        Assert.NotEmpty(first);
        Assert.Equal(first, Go(g => g.Id == "g0" ? null : Red()));
        Assert.True(Go(_ => null).Count > first.Count);
    }

    [Fact]
    public void ABoxWhoseCoverCanNeverBeReadHasItsNameOnIt()
        => Assert.Equal("", Missing(g => g.Id == "g0" ? Task.FromException<BitmapSource?>(new IOException("no")) : Task.FromResult<BitmapSource?>(Red()), -1, false));

    [Fact]
    public void AMakerThatIsNotKnownIsNotNamed()
    {
        foreach (var system in new[] { "gb", "gba", "genesis", "n64", "ps2" })
            foreach (var f in Facts.Of(GameSystem.Of(system)!).Games.Values) Assert.False($"{f.Developer}{f.Publisher}{f.Genre}{f.Name}".Contains("???") && !f.Name.Contains("???"), f.Name);
        var rage = Facts.Of(GameSystem.Of("genesis")!).Games.Values.First(f => f.Name.StartsWith("Streets of Rage 2"));
        Assert.Equal((null, "Sega"), (rage.Developer, rage.Publisher));
    }

    [Fact]
    public void ABoxThatCouldNotBePaintedOnceIsTriedAgain()
    {
        var first = 0;
        Assert.Equal("", Missing(g => g.Id == "g0" && Interlocked.Increment(ref first) <= 2 ? Task.FromException<BitmapSource?>(new IOException("no")) : Task.FromResult<BitmapSource?>(Red()), -1));
    }
}
