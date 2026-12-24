using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Retro;
using VibeCast.Retro.Room;
using Xunit;
using static VibeCast.Retro.Tests.StickerTests;

namespace VibeCast.Retro.Tests;

public class StickerTests
{
    internal static Game Known(string system, string name) => Facts.Of(GameSystem.Of(system)!).Games.First(f => f.Value.Name == name) is var f ? Game.Example(GameSystem.Of(system)!, f.Key) : null!;

    /// <summary>A grey cartridge on nothing, with a red sticker at this place.</summary>
    internal static BitmapSource Scan(int w, int h, double left, double top, double right, double bottom, int empty = 0)
    {
        var p = new byte[w * h * 4];
        for (var y = empty; y < h - empty; y++)
            for (var x = empty; x < w - empty; x++)
            {
                double u = (x - empty + 0.5) / (w - 2 * empty), v = (y - empty + 0.5) / (h - 2 * empty);
                var on = u > left && u < right && v > top && v < bottom;
                (p[(y * w + x) * 4], p[(y * w + x) * 4 + 1], p[(y * w + x) * 4 + 2], p[(y * w + x) * 4 + 3]) = on ? ((byte)20, (byte)20, (byte)230, (byte)255) : ((byte)120, (byte)120, (byte)120, (byte)255);
            }
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, p, w * 4);
        b.Freeze();
        return b;
    }

    /// <summary>Steps until it is so. The time is only for when it never comes: other work on the PC can hold up the threads that paint, which run last.</summary>
    internal static void Until(Func<bool> so, Action step)
    {
        for (var clock = System.Diagnostics.Stopwatch.StartNew(); !so(); Thread.Sleep(5)) { Assert.True(clock.Elapsed.TotalSeconds < 120, "It never came."); step(); }
    }

    internal static double Red(byte[] p) => Enumerable.Range(0, p.Length / 4).Count(i => p[i * 4 + 2] > 180 && p[i * 4] < 80) / (p.Length / 4.0);

    [Fact]
    public void WellKnownGamesHaveAScan()
    {
        foreach (var (system, name) in new[] { ("snes", "Super Metroid (Japan, USA) (En,Ja)"), ("n64", "Super Mario 64 (USA)"), ("genesis", "Sonic The Hedgehog (USA, Europe)"), ("nes", "Metroid (USA)") })
            Assert.StartsWith("https://images.launchbox-app.com/", Stickers.Address(Known(system, name)));
        Assert.Null(Stickers.Address(new Game("x", "x.sfc", null, 1, 1)));
        // Every console has its list. That for DOS has none: nobody scanned floppy disks.
        foreach (var s in GameSystem.All.Where(s => !s.Computer)) Assert.Contains(Facts.Of(s).Games.Keys.Take(400), k => Stickers.Address(Game.Example(s, k)) is not null);
    }

    [Theory]
    [InlineData("snes", 811, 518, 0.193, 0, 0.810, 0.440)]
    [InlineData("genesis", 800, 518, 0.145, 0, 0.862, 0.888)]
    [InlineData("n64", 950, 636, 0.254, 0.086, 0.746, 0.912)]
    [InlineData("nes", 700, 785, 0.402, 0, 0.866, 0.674)]
    [InlineData("nes", 700, 785, 0.412, 0, 0.876, 0.664)] // A photograph that is not quite straight.
    [InlineData("genesis", 749, 696, 0.214, 0, 0.922, 0.816)] // The tall one of Electronic Arts.
    [InlineData("gb", 682, 748, 0.133, 0.258, 0.868, 0.852)] // Photographs of a Game Boy's: higher up, and more to the side.
    [InlineData("gb", 646, 746, 0.137, 0.263, 0.905, 0.852)]
    [InlineData("gbc", 800, 916, 0.130, 0.290, 0.866, 0.862)]
    public void OnlyTheStickerIsCutOut(string system, int w, int h, double left, double top, double right, double bottom)
    {
        Assert.InRange(Red(Stickers.Cut(Scan(w, h, left, top, right, bottom), Kit.All[system], false)!), 0.97, 1);
        // What is empty around it does not matter.
        Assert.InRange(Red(Stickers.Cut(Scan(w + 60, h + 60, left, top, right, bottom, 30), Kit.All[system], false)!), 0.97, 1);
    }

    [Fact]
    public void TheOtherAddressHasTheSamePicture() =>
        Assert.Equal("https://gamesdb-images.launchbox.gg/a.png", Stickers.Other("https://images.launchbox-app.com/a.png"));

    [Fact]
    public void AnotherShapeIsNotCutUp()
    {
        Assert.Null(Stickers.Cut(Scan(500, 500, 0.2, 0.2, 0.8, 0.8), Kit.All["snes"], false));
        Assert.Null(Stickers.Cut(Scan(700, 500, 0.2, 0.2, 0.8, 0.8), Kit.All["psx"], true));
        Assert.NotNull(Stickers.Cut(Scan(500, 500, 0, 0, 1, 1, 10), Kit.All["psx"], true));
    }

    internal sealed class Places : IPlaces
    {
        public readonly Dictionary<int, byte[]> Fronts = [], Spines = [];
        public void Cover(int slot, byte[][] sizes) { }
        public void Front(int slot, byte[][] sizes) => Fronts[slot] = sizes[0];
        public void Spine(int slot, byte[][] sizes) => Spines[slot] = sizes[0];
    }

    /// <summary>Whether the sticker of the game in focus is the red one of the scan in the end. The cover is blue.</summary>
    internal static bool Real(string folder, Func<Game, Task<BitmapSource?>> scan)
    {
        var shelf = new Shelf([Known("n64", "Super Mario 64 (USA)")], [], []);
        var blue = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgr32, null, new byte[] { 230, 20, 20, 0 }, 4);
        blue.Freeze();
        using var p = new Pictures(folder, _ => Task.FromResult<BitmapSource?>(blue), () => false, _ => { }, scan) { Pause = 50 };
        var to = new Places();
        p.Around(shelf, shelf.Places[0]);
        Until(() => p.Real, () => p.Take(to, 1, 40));
        p.Take(to, 1, 40);
        var t = new Thing(0, default);
        p.Label(ref t, shelf.Places[0]);
        Assert.InRange(t.Front, Renderer.FrontSlots, Renderer.FrontSlots + Renderer.LabelSlots - 1);
        Assert.Equal(1, t.FrontIn);
        // The first colour of a block in the middle: five bits of red, six of green, five of blue.
        var at = (64 * 128 + 64) * 8;
        var c = to.Fronts[t.Front][at] | to.Fronts[t.Front][at + 1] << 8;
        return c >> 11 > 20 && (c & 31) < 10;
    }

    internal static BitmapSource Plain(int w, int h, byte red, byte blue)
    {
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, Enumerable.Repeat(new byte[] { blue, 20, red, 0 }, w * h).SelectMany(x => x).ToArray(), w * 4);
        b.Freeze();
        return b;
    }

    /// <summary>Whether the front and the spine of the box in focus are those of the red scans in the end. The cover is blue.</summary>
    internal static (bool Front, bool Spine) Box(string folder, Game game, Func<BoxSide, Task<BitmapSource?>> side)
    {
        var shelf = new Shelf([game], [], []);
        var blue = Plain(1, 1, 20, 230);
        using var p = new Pictures(folder, _ => Task.FromResult<BitmapSource?>(blue), () => false, _ => { }, null, (_, s) => side(s)) { Pause = 50, Gap = -1 };
        var to = new Places();
        var t = new Thing(0, default);
        p.Around(shelf, shelf.Places[0]);
        var there = false;
        Until(() => there && p.Real, () =>
        {
            p.Take(to, 1, 40);
            p.Dress(ref t, shelf.Places[0], false);
            Assert.False(there && t.FrontIn < 1); // It never goes back to a plain box.
            there |= t.FrontIn >= 1;
        });
        p.Take(to, 1, 40);
        p.Dress(ref t, shelf.Places[0], false);
        Assert.Equal((1, 1), (t.FrontIn, t.SpineIn));
        bool Red(byte[] all, int at) => (all[at] | all[at + 1] << 8) is var c && c >> 11 > 20 && (c & 31) < 10;
        return (Red(to.Fronts[t.Front], (64 * 128 + 64) * 8), Red(to.Spines[t.Spine], (100 * 32 + 16) * 8));
    }

    [Fact]
    public void ABoxWearsTheScansOfTheRealOne()
    {
        string Folder() => Directory.CreateTempSubdirectory("boxes").FullName;
        var game = Known("n64", "Super Mario 64 (USA)");
        var kit = Kit.All["n64"];
        // The spine lies on its side, as many do.
        var (front, spine) = (Plain(350, 250, 230, 20), Plain(500, (int)(500 * kit.Box.Z / kit.Box.Y), 230, 20));
        BitmapSource Of(BoxSide s) => s == BoxSide.Front ? front : spine;
        var folder = Folder();
        Assert.Equal((true, true), Box(folder, game, async s => { await Task.Delay(400); return Of(s); }));
        // Now they are kept, and only the large picture of the nearest boxes is made of the scan once more.
        Assert.Equal((true, true), Box(folder, game, s => s == BoxSide.Front ? Task.FromResult<BitmapSource?>(front) : throw new InvalidOperationException("It is kept.")));
        var asked = 0;
        Assert.Equal((true, true), Box(Folder(), game, s => Interlocked.Increment(ref asked) < 6 ? Task.FromException<BitmapSource?>(new IOException("away")) : Task.FromResult<BitmapSource?>(Of(s))));
        // Without scans, with one that shows something else, and with a picture of somebody's own beside the game.
        Assert.Equal((false, false), Box(Folder(), game, _ => Task.FromResult<BitmapSource?>(null)));
        Assert.Equal((true, false), Box(Folder(), game, _ => Task.FromResult<BitmapSource?>(front)));
        var own = Path.Combine(Folder(), "Mario.z64");
        File.WriteAllBytes(Path.ChangeExtension(own, ".png"), [1]);
        Assert.Equal((false, true), Box(Folder(), game with { Path = own }, s => Task.FromResult<BitmapSource?>(Of(s))));
    }

    [Fact]
    public void TheBoxesOfAllAreFetchedAhead()
    {
        var shelf = new Shelf([.. Facts.Of(GameSystem.Of("n64")!).Games.Keys.Select(k => Game.Example(GameSystem.Of("n64")!, k)).Take(300)], [], []);
        var (got, away, never) = (new System.Collections.Concurrent.ConcurrentDictionary<string, bool>(), 5, shelf.Places[4].Game.Id);
        // The first two that can't be had are left out until the time for asking again has come.
        var later = false;
        using var p = new Pictures(Directory.CreateTempSubdirectory("stickers").FullName, _ => Task.FromResult<BitmapSource?>(null), () => false, _ => { }) { Gap = 1, Pause = 50, Reach = 5 };
        p.Box = g =>
        {
            if (later) p.Again = 1_800_000; // Once is enough.
            if (g.Id == never || Interlocked.Decrement(ref away) >= 0) throw new IOException("away");
            return Task.FromResult(got.TryAdd(g.Id, true));
        };
        p.Around(shelf, shelf.Places[0]);
        var to = new Places();
        Until(() => got.Count >= 297, () => p.Take(to, 1, 40));
        Assert.Equal(297, got.Count);
        later = true;
        p.Again = 0;
        Until(() => got.Count >= 299, () => p.Take(to, 1, 40));
        Assert.Equal(shelf.Places.Select(q => q.Game.Id).Distinct().Where(id => id != never).Order(), got.Keys.Order());
    }

    [Fact]
    public void TheBoxesOfTheOthersAreFetchedAheadToo()
    {
        var shelf = new Shelf([.. Facts.Of(GameSystem.Of("ps2")!).Games.Keys.Select(k => Game.Example(GameSystem.Of("ps2")!, k)).Where(g => Papers.Side(g, BoxSide.Front) is not null && Papers.Side(g, BoxSide.Spine) is not null).DistinctBy(g => Papers.Side(g, BoxSide.Front)).DistinctBy(g => Papers.Side(g, BoxSide.Spine)).DistinctBy(g => g.Id).Take(40)], [], []);
        var folder = Directory.CreateTempSubdirectory("boxes").FullName;
        var kit = Kit.All["ps2"];
        var (front, spine) = (Plain(70, 100, 230, 20), Plain((int)(500 * kit.Box.Z / kit.Box.Y), 500, 230, 20));
        // What stands in for a front until its scan is there is kept as well, and does not count.
        var (fronts, spines) = (0, 0);
        using (var p = new Pictures(folder, _ => Task.FromResult<BitmapSource?>(null), () => false, _ => { }, null, (_, s) => Task.FromResult<BitmapSource?>(s == BoxSide.Front ? front : spine)) { Gap = 1, Pause = 50, Reach = 5 })
        {
            p.Around(shelf, shelf.Places[0]);
            var to = new Places();
            Until(() => (fronts, spines) == (40, 40), () =>
            {
                p.Take(to, 1, 40);
                (fronts, spines) = (shelf.Places.Count(q => p.Keeps(q, BoxSide.Front)), shelf.Places.Count(q => p.Keeps(q, BoxSide.Spine)));
            });
        }
        Assert.Equal((40, 40, 40, 40), (shelf.Places.Count, fronts, spines, Directory.GetFiles(Path.Combine(folder, "room"), "*.spine").Length));
    }

    [Fact]
    public void ALateLabelIsLaidOverTheFirstOne()
    {
        var scan = Scan(950, 636, 0.254, 0.086, 0.746, 0.912);
        var blue = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgr32, null, new byte[] { 230, 20, 20, 0 }, 4);
        blue.Freeze();
        var come = new TaskCompletionSource<BitmapSource?>();
        var shelf = new Shelf([Known("n64", "Super Mario 64 (USA)")], [], []);
        using var p = new Pictures(Directory.CreateTempSubdirectory("stickers").FullName, _ => Task.FromResult<BitmapSource?>(blue), () => false, _ => { }, _ => come.Task) { Gap = -1 };
        var to = new Places();
        var t = new Thing(0, default);
        p.Around(shelf, shelf.Places[0]);
        Until(() => t.FrontIn >= 1, () => { p.Take(to, 0.1f, 40); p.Label(ref t, shelf.Places[0]); });
        Assert.Equal((-1, 1f), (t.Was, t.FrontIn));
        var first = t.Front;
        come.SetResult(scan);
        Until(() => t.Was >= 0, () => { p.Take(to, 0.1f, 40); p.Label(ref t, shelf.Places[0]); });
        Assert.Equal(first, t.Was);
        Assert.NotEqual(first, t.Front);
        Assert.InRange(t.FrontIn, 0.01f, 0.5f);
        for (var i = 0; i < 12; i++) p.Take(to, 0.1f, 40);
        p.Label(ref t, shelf.Places[0]);
        Assert.Equal((-1, 1f), (t.Was, t.FrontIn));
    }

    [Fact]
    public void TheRealStickerComesWhenItsScanIsThereAndIsKept()
    {
        string Folder() => Directory.CreateTempSubdirectory("stickers").FullName;
        var scan = Scan(950, 636, 0.254, 0.086, 0.746, 0.912);
        var folder = Folder();
        Assert.True(Real(folder, async _ => { await Task.Delay(600); return scan; }));
        Assert.True(Real(folder, _ => throw new InvalidOperationException("It is kept, so nobody asks for it.")));
        // When the site was away, it is asked again, until it comes.
        var asked = 0;
        Assert.True(Real(Folder(), _ => Interlocked.Increment(ref asked) < 5 ? Task.FromException<BitmapSource?>(new IOException("away")) : Task.FromResult<BitmapSource?>(scan)));
        Assert.True(asked >= 5);
        // Without one, or with one that shows something else, the cover stands in for it.
        Assert.False(Real(Folder(), _ => Task.FromResult<BitmapSource?>(null)));
        Assert.False(Real(Folder(), _ => Task.FromResult<BitmapSource?>(Scan(500, 500, 0, 0, 1, 1))));
    }

    /// <summary>The first who asks for a scan is told that the site is away. Meanwhile somebody else, who fetches ahead, puts it on the disk. Then it is there, and nobody asks on and on.</summary>
    [Fact]
    public void AScanThatCameAnotherWayIsTheRealOne()
    {
        var scan = Scan(950, 636, 0.254, 0.086, 0.746, 0.912);
        var (full, folder) = (Directory.CreateTempSubdirectory("stickers").FullName, Directory.CreateTempSubdirectory("stickers").FullName);
        Assert.True(Real(full, _ => Task.FromResult<BitmapSource?>(scan)));
        var label = Directory.GetFiles(Path.Combine(full, "room"), "*.label").Single();
        Assert.True(Real(folder, _ =>
        {
            File.Copy(label, Path.Combine(folder, "room", Path.GetFileName(label)), true);
            return Task.FromException<BitmapSource?>(new IOException("away"));
        }));
    }
}

/// <summary>More of the same, in a class of its own so that it runs beside the others.</summary>
public class StickersAheadTests
{
    [Fact]
    public void TheLabelsOfTheOthersAreFetchedAhead()
    {
        var shelf = new Shelf([.. Facts.Of(GameSystem.Of("n64")!).Games.Keys.Select(k => Game.Example(GameSystem.Of("n64")!, k)).Where(g => Stickers.Address(g) is not null).DistinctBy(Stickers.Address).Take(130)], [], []);
        var folder = Directory.CreateTempSubdirectory("stickers").FullName;
        var scan = Scan(950, 636, 0.254, 0.086, 0.746, 0.912);
        var asked = new System.Collections.Concurrent.ConcurrentBag<string>();
        using (var p = new Pictures(folder, _ => Task.FromResult<BitmapSource?>(null), () => false, _ => { }, g => { asked.Add(g.Id); return Task.FromResult<BitmapSource?>(scan); }) { Gap = 1, Pause = 50, Reach = 5 })
        {
            p.Around(shelf, shelf.Places[0]);
            var to = new Places();
            Until(() => Directory.GetFiles(Path.Combine(folder, "room"), "*.label").Length >= 130, () => p.Take(to, 1, 40));
        }
        Assert.Equal(130, Directory.GetFiles(Path.Combine(folder, "room"), "*.label").Length);
        // Nothing is asked for twice.
        Assert.Equal(asked.Distinct().Count(), asked.Count);
    }

    [Fact]
    public void ABoxThatDidNotComeIsAskedForAgain()
    {
        var blue = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgr32, null, new byte[] { 230, 20, 20, 0 }, 4);
        blue.Freeze();
        var asked = 0;
        var shelf = new Shelf([Known("n64", "Super Mario 64 (USA)")], [], []);
        using var p = new Pictures(Directory.CreateTempSubdirectory("stickers").FullName, async _ => { await Task.Delay(1); return Interlocked.Increment(ref asked) < 12 ? throw new IOException("away") : blue; }, () => false, _ => { }) { Gap = -1, Pause = 50 };
        var to = new Places();
        p.Around(shelf, shelf.Places[0]);
        Until(() => p.Real && asked >= 12, () => p.Take(to, 1, 40));
        Assert.True(p.Real);
        // From then on it is left alone.
        var then = asked;
        Thread.Sleep(600);
        Assert.InRange(asked, then, then + 4);
    }
}
