using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Retro;
using VibeCast.Retro.Room;
using Xunit;
using static VibeCast.Retro.Tests.PicturesTests;

namespace VibeCast.Retro.Tests;

public class PicturesTests
{
    /// <summary>Instead of a graphics card: it knows which places have a picture.</summary>
    internal sealed class Places : IPlaces
    {
        public readonly HashSet<int> Covers = [], Fronts = [], Spines = [];
        public void Cover(int slot, byte[][] sizes) => Covers.Add(slot);
        public void Front(int slot, byte[][] sizes) => Fronts.Add(slot);
        public void Spine(int slot, byte[][] sizes) => Spines.Add(slot);
    }

    internal static BitmapSource Red()
    {
        var b = BitmapSource.Create(8, 6, 96, 96, PixelFormats.Bgra32, null, Enumerable.Repeat(new byte[] { 20, 20, 230, 255 }, 48).SelectMany(x => x).ToArray(), 32);
        b.Freeze();
        return b;
    }

    internal static List<Game> Games(int n) => [.. Enumerable.Range(0, n).Select(i => new Game($"g{i}", $"g{i}.sfc", null, (uint)(i * 7919), 1) { Title = $"Game {i}", Sort = $"GAME {i:000}" })];

    /// <summary>The boxes that stay without their picture when all is said to be there.</summary>
    /// <param name="real">All get their real covers in the end. Otherwise it is enough when each has something.</param>
    internal static string Missing(Func<Game, Task<BitmapSource?>> load, int forget, bool real = true)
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

    /// <summary>What an older version kept while Windows painted nothing is black. It is never shown, and made again, also for games nobody comes by.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABoxThatWasKeptBlackIsMadeAgain(bool sweeps)
    {
        var games = Games(6);
        var shelf = new Shelf(games);
        var folder = Directory.CreateTempSubdirectory("boxes").FullName;
        var room = Path.Combine(folder, "room");
        FileInfo[] Kept() => [.. new DirectoryInfo(room).GetFiles().Where(f => f.Extension is ".front" or ".spine")];
        bool Black(FileInfo f) => File.ReadAllBytes(f.FullName).Skip(12).All(b => b == 0);
        void Go()
        {
            using var p = new Pictures(folder, _ => Task.FromResult<BitmapSource?>(Red()), () => false, _ => { }) { Gap = -1 };
            var to = new Colours();
            p.Around(shelf, shelf.Places[0]);
            Assert.True(SpinWait.SpinUntil(() => { p.Take(to, 1, 40); Thread.Sleep(5); return p.Settled && to.Fronts >= 6 && File.Exists(Path.Combine(room, "swept")); }, 60000));
            Assert.Equal(0, to.Black);
        }
        Go();
        var (all, one) = (Kept().Length, Kept().First(f => f.Extension == ".front").FullName);
        Assert.DoesNotContain(Kept(), Black);
        foreach (var f in Kept()) File.WriteAllBytes(f.FullName, [.. BitConverter.GetBytes(0.000175f), .. BitConverter.GetBytes(0.000175f), .. BitConverter.GetBytes(0.000175f), .. new byte[f.Length - 12]]);
        // One that nobody comes by, and one that says that a scan has nothing in it.
        var (far, none) = (Path.Combine(room, "FAR.label"), Path.Combine(room, "NONE.label"));
        File.WriteAllBytes(far, new byte[new FileInfo(one).Length]);
        File.WriteAllBytes(none, []);
        if (sweeps) File.Delete(Path.Combine(room, "swept"));
        Go();
        Assert.Equal(all, Kept().Length);
        Assert.DoesNotContain(Kept(), Black);
        Assert.Equal(!sweeps, File.Exists(far));
        Assert.True(File.Exists(none));
    }

    /// <summary>While Windows paints nothing, all that is painted comes out without any colour, some of it perhaps opaque. Neither is kept, and the boxes get their pictures as soon as it paints again.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(255)]
    public void NothingBlackIsKept(byte alpha)
    {
        var nothing = BitmapSource.Create(8, 6, 96, 96, PixelFormats.Bgra32, null, Enumerable.Repeat(new byte[] { 0, 0, 0, alpha }, 48).SelectMany(x => x).ToArray(), 32);
        nothing.Freeze();
        var shelf = new Shelf(Games(6));
        var folder = Directory.CreateTempSubdirectory("boxes").FullName;
        FileInfo[] Fronts() => new DirectoryInfo(Path.Combine(folder, "room")).GetFiles("*.front");
        var asked = 0;
        using (var p = new Pictures(folder, _ => { Interlocked.Increment(ref asked); return Task.FromResult<BitmapSource?>(nothing); }, () => false, _ => { }) { Gap = -1 })
        {
            p.Around(shelf, shelf.Places[0]);
            Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref asked) > 24 || p.Through, 60000));
        }
        Assert.Empty(Fronts());
        using var again = new Pictures(folder, _ => Task.FromResult<BitmapSource?>(Red()), () => false, _ => { }) { Gap = -1 };
        var to = new Colours();
        again.Around(shelf, shelf.Places[0]);
        Assert.True(SpinWait.SpinUntil(() => { again.Take(to, 1, 40); Thread.Sleep(5); return again.Settled && to.Fronts >= 6; }, 60000));
        Assert.Equal(0, to.Black);
        Assert.NotEmpty(Fronts());
    }

    [Fact]
    public void ABoxWithoutItsPictureIsNeverDark()
    {
        static float Light(System.Numerics.Vector3 c) => System.Numerics.Vector3.Dot(c, new(0.2126f, 0.7152f, 0.0722f));
        foreach (var c in Enumerable.Range(0, 360).Select(i => Pictures.Plain((uint)i)).Append(default).Append(new(0.000175f)).Append(new(0.4f, 0, 0)))
        {
            Assert.InRange(Light(Pictures.Bare(c, 0)), 0.12f, 1);
            Assert.Equal(c, Pictures.Bare(c, 1));
        }
    }

    /// <summary>Somebody runs along the shelf, and the graphics card takes only a few pictures at a time: the fronts do not wait behind what is seen from near by.</summary>
    [Fact]
    public void TheFrontsComeFirst()
    {
        var shelf = new Shelf(Games(300));
        using var p = new Pictures(Directory.CreateTempSubdirectory("boxes").FullName, _ => Task.FromResult<BitmapSource?>(Red()), () => false, _ => { }) { Gap = -1 };
        var to = new Colours();
        foreach (var at in shelf.Places.Take(12)) p.Around(shelf, at);
        // Nothing is taken until all is painted, as when the card falls behind.
        Assert.True(SpinWait.SpinUntil(() => p.Through, 120000));
        while (to.Fronts < 200) { p.Take(to, 1 / 60f, 1); Assert.True(to.Others * 4 <= to.Fronts, $"{to.Others} others before {to.Fronts} fronts"); }
        // All the rest comes when the run is over.
        Assert.True(SpinWait.SpinUntil(() => { p.Take(to, 1, 40); Thread.Sleep(5); return p.Through && p.Settled && to.Others > 150; }, 120000));
        var t = new Thing(0, default);
        p.Dress(ref t, shelf.Places[11], true);
        Assert.True(t.Front >= 0 && t.Cover >= 0 && t.Spine >= 0);
    }

    /// <summary>Instead of a graphics card: it counts what is black.</summary>
    internal sealed class Colours : IPlaces
    {
        public int Fronts, Others, Black;
        private void See(byte[][] sizes) { if (sizes.All(s => s.All(b => b == 0))) Black++; }
        public void Cover(int slot, byte[][] sizes) { Others++; See(sizes); }
        public void Front(int slot, byte[][] sizes) { if (slot < Renderer.FrontSlots) Fronts++; else Others++; See(sizes); }
        public void Spine(int slot, byte[][] sizes) { Others++; See(sizes); }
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

/// <summary>More of the same, in a class of its own so that it runs beside the others.</summary>
public class PicturesAnewTests
{
    [Fact]
    public async Task NoBoxStaysPlainWhenTheGraphicsCardStartsAnew()
    {
        var chance = new Random(4);
        // All at once, because they mostly wait.
        var bad = (await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => (At: chance.Next(0, 260), Slow: chance.Next(0, 2) * 170)).ToList().Select(c => Task.Factory.StartNew(
            () => Missing(async g => { await Task.Delay(c.Slow); return Red(); }, c.At) is { Length: > 0 } m ? $"{c.At} ms: {m}" : null, TaskCreationOptions.LongRunning)))).OfType<string>().ToList();
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }
}
