using VibeCast.Core;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Retro;
using Xunit;

namespace VibeCast.Retro.Tests;

public class PapersTests
{
    private static Game Known(string system, string name) => Game.Example(GameSystem.Of(system)!, Facts.Of(GameSystem.Of(system)!).Games.First(f => f.Value.Name == name).Key);
    private static string Cut(bool folded, params double[] shapes) => string.Join(' ', Booklet.Bound(shapes, folded).Select(p => p.Scan < 0 ? "-" : $"{p.Scan}{(p.Of < 2 ? "" : "lrst"[p.Part])}"));
    private static string Cut(int[] alone, params double[] shapes) => string.Join(' ', Booklet.Bound(shapes, true, alone.Contains).Select(p => p.Scan < 0 ? "-" : $"{p.Scan}{(p.Of < 2 ? "" : "lrst"[p.Part])}"));

    [Fact]
    public void WellKnownGamesHaveScans()
    {
        var zelda = Known("snes", "Legend of Zelda, The - A Link to the Past (USA)");
        Assert.All(new[] { BoxSide.Front, BoxSide.Back }, s => Assert.StartsWith("https://images.launchbox-app.com/", Papers.Side(zelda, s)));
        Assert.All(Enum.GetValues<BoxSide>(), s => Assert.NotNull(Papers.Part(zelda, s)));
        Assert.Equal(("kirklands_manual_labor_-_super_nintendo_-_usa_-_2k_version", "Legend of Zelda, The - A Link to the Past (USA).pdf"), Papers.Scanned(zelda));
        Assert.Null(Papers.Scanned(new Game("x", "x.sfc", null, 1, 1)));
        Assert.Null(Papers.Side(new Game("x", "x.sfc", null, 1, 1), BoxSide.Back));
        foreach (var s in GameSystem.All.Where(s => !s.Computer))
        {
            var some = Facts.Of(s).Games.Keys.Select(k => Game.Example(s, k)).ToList();
            Assert.Contains(some, g => Papers.Side(g, BoxSide.Back) is not null);
            if (s.Id != Arcade.Id) Assert.Contains(some, g => Papers.Scanned(g) is not null);
        }
    }

    /// <summary>The disks this was made for, as their files are called.</summary>
    [Theory, InlineData("Angband"), InlineData("Bachman"), InlineData("Battle Tanks"), InlineData("Bert"), InlineData("Bolo"), InlineData("Cap'n Magneto"), InlineData("Classic Daleks"), InlineData("Continuum"), InlineData("Diamonds & More"), InlineData("Escape!"),
     InlineData("GNU Chess"), InlineData("Galactic Frontiers"), InlineData("Gold Digger - The Lost Mines"), InlineData("Golf"), InlineData("HeartQuest"), InlineData("Hexmines"), InlineData("Ingemar's Skiing Game"), InlineData("Invaders!"), InlineData("Klondike"),
     InlineData("Lunar Phantom"), InlineData("Mac Pong II"), InlineData("MacSokoban"), InlineData("Missile"), InlineData("Ray's Maze"), InlineData("Same Game"), InlineData("Scarab of RA"), InlineData("SideMinder!"), InlineData("Slime Invaders"),
     InlineData("Solarian II (1989)"), InlineData("Spacestation Pheta"), InlineData("System's Twilight"), InlineData("The Dungeon of Doom"), InlineData("Glider 4", true), InlineData("Rogue", true), InlineData("Marathon 2 - Durandal (1995)", true)]
    public async Task GamesOfTheMacHaveTheirBoxOrACoverMadeForThem(string name, bool real = false)
    {
        var g = Game.Of(name + ".dsk", null, 1, 1, null, null, GameSystem.Of(Mac.Id));
        var box = Papers.Cover(g)!;
        Assert.Equal((real, !real), (box.StartsWith("https://images.launchbox-app.com/"), Papers.IsMade(box)));
        if (real) { Assert.Contains(box, ArtShelf.Of(g)); return; }
        // It comes with the plugin, so nothing is asked for it, and nobody gets it from here.
        Assert.DoesNotContain(ArtShelf.Of(g), Papers.IsMade);
        var folder = Directory.CreateTempSubdirectory("retro made ").FullName;
        using (var shelf = new ArtShelf(new ArtShelfTests.Wall(), folder, () => true, () => false, _ => { }, _ => throw new InvalidOperationException("the internet was asked")))
        {
            Assert.True(shelf.Here(box) && shelf.Close(box));
            var picture = BitmapFrame.Create(new MemoryStream((await shelf.Get(box))!));
            Assert.InRange((double)picture.PixelWidth / picture.PixelHeight, 0.77, 0.81);
        }
        Directory.Delete(folder, true);
    }

    [Fact]
    public void EveryCoverBelongsToAGame()
    {
        var made = Facts.Of(GameSystem.Of(Mac.Id)!).Games.Values.Where(f => f.Made is not null).ToList();
        Assert.All(made, f => Assert.NotNull(Papers.ReadMade("vibecast:cover/mac/" + f.Made)));
        Assert.Equal(typeof(Papers).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("covers.mac/")).Order(), made.Select(f => "covers.mac/" + f.Made).Distinct().Order());
    }

    [Fact]
    public void NarrowSidesAreCutOutOfUnfoldedBoxes()
    {
        var metroid = Known("snes", "Super Metroid (Japan, USA) (En,Ja)");
        var (top, bottom, other) = (Papers.Part(metroid, BoxSide.Top)!, Papers.Part(metroid, BoxSide.Bottom)!, Papers.Part(metroid, BoxSide.Other)!);
        Assert.Equal("https://archive.org/download/near-snes-scans-jpg/Near_snes_scans_jpg.zip/preservation/snes_box_cart_jpg/Super%20Metroid/box/back.jpg", top.Address);
        Assert.EndsWith("/box/front.jpg", bottom.Address);
        Assert.Equal((top.Address, true, 2), (other.Address, top.Slow, top.Turn));
        Assert.NotEqual(top.Key, other.Key);
        Assert.Equal([top.Address, bottom.Address], ArtShelf.Slow(metroid).OrderBy(a => a));
        Assert.DoesNotContain(ArtShelf.Of(metroid), a => a.StartsWith(Archive.Host));

        // Of this picture, the right half of its lower row, upside down.
        var scan = System.Windows.Media.Imaging.BitmapSource.Create(4, 2, 96, 96, PixelFormats.Gray8, null, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, 4);
        var cut = Art.Taken(scan, new("x", 0.5, 0.5, 0.5, 0.5, 2));
        var two = new byte[2];
        cut.CopyPixels(two, 2, 0);
        Assert.Equal(((2, 1), "8 7"), ((cut.PixelWidth, cut.PixelHeight), string.Join(' ', two)));
        Assert.Same(scan, Art.Taken(scan, new("x")));

        // Every place lies in its scan, and what is upright is upright.
        foreach (var s in GameSystem.All)
            foreach (var g in Facts.Of(s).Games.Keys.Select(k => Game.Example(s, k)).Where(g => g.Fact is not null).DistinctBy(g => g.Fact!.Name))
                foreach (var p in Enum.GetValues<BoxSide>().Select(b => Papers.Part(g, b)).OfType<Cut>().Where(p => p.Slow))
                    Assert.True(p is { X: >= 0, Y: >= 0, W: > 0.05, H: > 0.05 } && p.X + p.W <= 1.0002 && p.Y + p.H <= 1.0002, $"{g.Title}: {p}");
    }

    [Fact]
    public void ScansOfOpenBookletsAreCutIntoPages()
    {
        Assert.Equal("0 1 2 3", Cut(false, 0.7, 0.7, 0.7, 0.7));
        // The cover lay open too: its back is on the left, and comes last.
        Assert.Equal("0r 1l 1r 2l 2r 0l", Cut(true, 1.36, 1.36, 1.36));
        // Pages that lie on their side are whole.
        Assert.Equal("0 1 2", Cut(false, 1.36, 1.36, 1.36));
        Assert.Equal("0r 1l 1r 0l", Cut(false, 2.7, 2.7));
        // A cover by itself, then two and two, and the back.
        Assert.Equal("0 1l 1r 2l 2r 3", Cut(true, 1.36, 2.7, 2.7, 1.34));
        Assert.Equal("0 1l 1r 2l 2r 3", Cut(false, 0.7, 1.4, 1.4, 0.7));
        // One that folds out in between, as in A Link to the Past.
        Assert.Equal("0r 1l 1r 2l 2r 2s 2t 3l 3r 4l 4r 0l", Cut(true, 1.37, 1.37, 2.64, 1.37, 1.5));
    }

    [Fact]
    public void PagesSideBySideStayTogether()
    {
        // One page by itself after the front is a right one: nobody scanned what is behind the front.
        Assert.Equal("0 - 1 2l 2r 3l 3r 4", Cut(false, 0.7, 0.7, 1.4, 1.4, 0.7));
        // Two at the end: the back is on the left when all is turned.
        Assert.Equal("0 1l 1r 2 - 3", Cut(false, 0.7, 1.4, 0.7, 0.7));
        // As in Ocarina of Time: the front, the last page and the back are by themselves in the middle of wide scans.
        Assert.Equal("0 1l 1r 2l 2r 3 - 4", Cut([0, 3, 4], 1.38, 1.38, 1.38, 1.38, 1.38));
        Assert.Equal("0 1l 1r 2", Cut([0, 2], 1.38, 1.38, 1.38));
    }

    [Fact]
    public void ThePageInTheMiddleOfAWideScanIsFound()
    {
        static byte[] Scan(Func<int, int, bool> on, byte ground = 0, byte page = 220) => [.. Enumerable.Range(0, 480 * 350).Select(i => on(i % 480, i / 480) ? page : ground)];
        var at = Booklet.Alone(Scan((x, _) => x is >= 120 and < 360), 480)!.Value;
        Assert.InRange(at.Left, 0.248, 0.256);
        Assert.InRange(at.Width, 0.49, 0.502);
        Assert.Equal((0, 1), (at.Top, Math.Round(at.Height, 2)));
        at = Booklet.Alone(Scan((x, y) => x is >= 120 and < 360 && y is >= 20 and < 330), 480)!.Value;
        Assert.InRange(at.Top, 0.055, 0.065);
        Assert.InRange(at.Height, 0.87, 0.89);
        // A dark blue cover on black, as those of Donkey Kong 64 and Mario Tennis.
        at = Booklet.Alone(Scan((x, _) => x is >= 120 and < 360, 0, 17), 480)!.Value;
        Assert.InRange(at.Width, 0.49, 0.502);
        // Two pages, one on the left, words in the middle of two empty pages, and nothing at all.
        Assert.Null(Booklet.Alone(Scan((x, _) => x is >= 5 and < 475), 480));
        Assert.Null(Booklet.Alone(Scan((x, _) => x < 240), 480));
        Assert.Null(Booklet.Alone(Scan((x, y) => x is >= 130 and < 350 && y % 12 < 4 && (x / 7 + y / 12) % 3 > 0, 255, 0), 480));
        Assert.Null(Booklet.Alone(Scan((_, _) => false), 480));
    }

    /// <summary>Every page has a green frame and a colour of its own, so a page that is zoomed in or cut at the wrong place shows it at its edges.</summary>
    [Fact]
    public async Task PagesOfAnOpenBookletAreWhole()
    {
        static string Framed(int left, string colour) => $"0 1 0 rg {left} 0 70 100 re f {colour} rg {left + 10} 10 50 80 re f ";
        var path = Path.Combine(Path.GetTempPath(), $"vibecast-{Guid.NewGuid():N}.pdf");
        try
        {
            File.WriteAllBytes(path, Scans((70, Framed(0, "1 0 0")), (140, Framed(0, "0 0 1") + Framed(70, "1 0 0")), (70, Framed(0, "0 0 1"))));
            var book = await Booklet.Open(path);
            Assert.Equal((4, 0.7), (book.Count, Math.Round(book.Shape, 2)));
            foreach (var ahead in new[] { false, true })
            {
                if (ahead) book.Ahead(280, 400);
                for (var n = 0; n < 4; n++)
                {
                    var page = new FormatConvertedBitmap(await book.Page(n, 280, 400), PixelFormats.Bgr24, null, 0);
                    string At(int x, int y)
                    {
                        var c = new byte[3];
                        page.CopyPixels(new Int32Rect(x, y, 1, 1), c, 3, 0);
                        return c[0] > 150 ? "blue" : c[1] > 150 ? "green" : c[2] > 150 ? "red" : "none";
                    }
                    Assert.All(new[] { (15, 200), (265, 200), (140, 15), (140, 385) }, p => Assert.Equal("green", At(p.Item1, p.Item2)));
                    Assert.All(new[] { (60, 60), (220, 60), (60, 340), (220, 340), (140, 200) }, p => Assert.Equal(n % 2 == 0 ? "red" : "blue", At(p.Item1, p.Item2)));
                }
            }
            book.Close();
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task APageInTheMiddleOfAWideScanIsDrawnWhole()
    {
        // As in Ocarina of Time: all scans are 140 wide, and the front and the back lie in the middle of black ones.
        static string One(string colour) => $"0 0 0 rg 0 0 140 100 re f 0 1 0 rg 35 0 70 100 re f {colour} rg 45 10 50 80 re f ";
        const string two = "0 0 1 rg 0 0 70 100 re f 1 0 0 rg 70 0 70 100 re f ";
        var path = Path.Combine(Path.GetTempPath(), $"vibecast-{Guid.NewGuid():N}.pdf");
        try
        {
            File.WriteAllBytes(path, Scans([(140, One("1 0 0")), .. Enumerable.Repeat((140, two), 6), (140, One("0 0 1"))]));
            var book = await Booklet.Open(path);
            Assert.Equal((14, 0.7), (book.Count, Math.Round(book.Shape, 1)));
            foreach (var (n, colour) in new[] { (0, 2), (13, 0) })
            {
                var page = new FormatConvertedBitmap(await book.Page(n, 280, 400), PixelFormats.Bgr24, null, 0);
                int At(int x, int y) { var c = new byte[3]; page.CopyPixels(new Int32Rect(x, y, 1, 1), c, 3, 0); return Array.IndexOf(c, c.Max()); }
                Assert.All(new[] { (15, 200), (265, 200), (140, 15), (140, 385) }, p => Assert.Equal(1, At(p.Item1, p.Item2)));
                Assert.All(new[] { (60, 60), (220, 340), (140, 200) }, p => Assert.Equal(colour, At(p.Item1, p.Item2)));
            }
            book.Close();
        }
        finally { File.Delete(path); }
    }

    /// <summary>A small PDF file with these scans, 100 high.</summary>
    private static byte[] Scans(params (int Wide, string Drawn)[] scans)
    {
        var parts = new List<string> { "<</Type/Catalog/Pages 2 0 R>>", $"<</Type/Pages/Count {scans.Length}/Kids[{string.Join(' ', scans.Select((_, i) => $"{3 + i * 2} 0 R"))}]>>" };
        foreach (var (wide, drawn) in scans)
        {
            parts.Add($"<</Type/Page/Parent 2 0 R/MediaBox[0 0 {wide} 100]/Resources<<>>/Contents {parts.Count + 2} 0 R>>");
            parts.Add($"<</Length {drawn.Length}>>stream\n{drawn}\nendstream");
        }
        var (all, places) = (new System.Text.StringBuilder("%PDF-1.4\n"), new List<int>());
        for (var i = 0; i < parts.Count; i++) { places.Add(all.Length); all.Append($"{i + 1} 0 obj{parts[i]}\nendobj\n"); }
        var table = all.Length;
        all.Append($"xref\n0 {parts.Count + 1}\n0000000000 65535 f \n").Append(string.Concat(places.Select(p => $"{p:0000000000} 00000 n \n")));
        all.Append($"trailer<</Size {parts.Count + 1}/Root 1 0 R>>\nstartxref\n{table}\n%%EOF");
        return System.Text.Encoding.ASCII.GetBytes(all.ToString());
    }

    [Fact]
    public void WhatCrossesTheMiddleTellsPagesFromSpreads()
    {
        byte[] Lines(Func<int, bool> on) => [.. Enumerable.Range(0, 300 * 200).Select(i => (byte)(on(i % 300) && i / 300 % 10 < 5 && i % 300 % 4 < 2 ? 0 : 255))];
        Assert.InRange(Booklet.Crossed(Lines(x => x is > 20 and < 280), 300)!.Value, 0.8, 1.2);
        Assert.InRange(Booklet.Crossed(Lines(x => x is > 20 and < 135 or > 165 and < 280), 300)!.Value, 0, 0.1);
        Assert.Null(Booklet.Crossed(Lines(_ => false), 300));
    }

    [Fact]
    public void TheBestFileOfAnItemIsTaken()
    {
        Assert.Equal("GTA.pdf", Papers.Best([("GTA HQ.pdf", 80_000_000), ("GTA.pdf", 9_900_000), ("GTA_text.pdf", 470_000), ("thumb.jpg", 6000)]));
        Assert.Equal("a_text.pdf", Papers.Best([("a.pdf", 102_000_000), ("a_text.pdf", 10_000_000)]));
        Assert.Equal("Manual.pdf", Papers.Best([("Map.pdf", 9_000_000), ("Manual.pdf", 3_000_000)]));
        Assert.Null(Papers.Best([("a.pdf", 200)]));
    }

    [Fact]
    public void OnlyWhatWasUsedLatelyIsKept()
    {
        var folder = Directory.CreateTempSubdirectory("papers").FullName;
        try
        {
            for (var i = 0; i < 4; i++) { Papers.Keep(Path.Combine(folder, $"{i}.pdf"), new byte[100], 1000); File.SetLastWriteTimeUtc(Path.Combine(folder, $"{i}.pdf"), DateTime.UtcNow.AddHours(i - 9)); }
            Assert.True(Papers.Used(Path.Combine(folder, "0.pdf")));
            Papers.Keep(Path.Combine(folder, "4.pdf"), new byte[100], 300);
            Assert.Equal(["0.pdf", "3.pdf", "4.pdf"], Directory.GetFiles(folder).Select(Path.GetFileName).Order());
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void AManualBesideTheGameIsTaken()
    {
        var folder = Directory.CreateTempSubdirectory("papers").FullName;
        try
        {
            var game = new Game("x", Path.Combine(folder, "Some Game.sfc"), null, 1, 1);
            Assert.Null(Papers.Own(game));
            File.WriteAllText(Path.Combine(folder, "Some Game.pdf"), "");
            Assert.Equal(Path.Combine(folder, "Some Game.pdf"), Papers.Own(game));
        }
        finally { Directory.Delete(folder, true); }
    }
}

public class HoldingTests
{
    [Fact]
    public void ABoxHasRoomAroundItAndComesAsNearAsWithout()
    {
        var (tight, held) = (Sight.Of(0.13, 0.18, 0.13, 16 / 9.0), Sight.Of(0.13, 0.18, 0.13, 16 / 9.0, Sight.Air));
        Assert.Equal(tight.Near, held.Near);
        Assert.Equal(tight.Far * Sight.Air, held.Far, 4);
    }

    /// <summary>Whoever follows holds the same after any press, also when some of what was told never came, and the manual here is shorter or came later.</summary>
    [Theory, InlineData(0), InlineData(1), InlineData(2)]
    public void WhoeverFollowsHoldsTheSame(int what)
    {
        var kind = new Medium(false, true, true);
        Holding Made(int pages) { var h = new Holding((Wish)what, kind) { Opens = true, Manual = true }; h.Bring(pages, 0.7); return h; }
        var (host, guest, random) = (Made(40), Made(40), new Random(what));
        Nav[] keys = [Nav.Left, Nav.Right, Nav.Up, Nav.Down, Nav.Select, Nav.Back, Nav.Menu, Nav.PlayPause, Nav.Forward, Nav.PageDown];
        for (var i = 0; i < 3000; i++)
        {
            if (host.Press(keys[random.Next(keys.Length)]) == Holding.Did.Away) host.Follow(HeldThere.Of(Made(40)));
            if (random.Next(3) == 0) continue;
            guest.Follow(HeldThere.Read(HeldThere.Place("snes", HeldThere.Of(host), "years"))!);
            Assert.Equal(host.Now, guest.Now);
            Assert.Equal(Holding.Did.Nothing, guest.Follow(HeldThere.Of(host)));
        }
        var short_ = Made(0);
        var far = new HeldThere((Wish)what, true, false, false, false, true, 0, 0, 0, 1, -1, 15);
        short_.Follow(far);
        Assert.True(short_.Now is { Reading: true, Leaf: 0, Near: false });
        short_.Bring(20, 0.7);
        short_.Follow(far);
        Assert.True(short_.Now is { Leaf: 10, Near: true });
    }

    [Fact]
    public void WhatIsHeldIsReadWithCare()
    {
        var held = new HeldThere(Wish.Box, false, false, false, false, true, -5, 0, 0, 1, 0, 0);
        var place = HeldThere.Place("snes", held, "arcade");
        Assert.Equal((held, "snes", "arcade"), (HeldThere.Read(place), HeldThere.Console(place), HeldThere.LookOf(place)));
        Assert.Equal(("snes", null, null), (HeldThere.Place("snes", null), HeldThere.Read("snes"), HeldThere.LookOf("snes")));
        foreach (var bad in new[] { "snes held=", "snes held=1,2", "snes held=9,0,0,0,0,0,0,0,0,0,0,0", "snes held=0,0,0,0,0,0,999999,0,0,0,0,0", "snes held=0,0,0,0,0,0,0,0,0,0,0,-1", "snes held=0,x,0,0,0,0,0,0,0,0,0,0", "" }) Assert.Null(HeldThere.Read(bad));
        Assert.Null(HeldThere.Read(null));
    }

    /// <summary>However fast one turns the pages, few messages go out, and the last one always does.</summary>
    [Fact]
    public async Task TheLastWordAlwaysGoesOut()
    {
        var said = new List<string?>();
        var last = new TaskCompletionSource();
        var teller = new Teller(b => { lock (said) said.Add(b?.Item); if (b?.Item == "29") last.TrySetResult(); });
        for (var i = 0; i < 30; i++) teller.Say(new("retro") { Item = i.ToString() });
        await last.Task.WaitAsync(TimeSpan.FromMinutes(2));
        Assert.Equal(["0", "29"], said);
        teller.End(null);
        teller.Say(new("retro") { Item = "late" });
        Assert.Equal(["0", "29", null], said);
    }

    /// <summary>One button opens and closes the box, and what is in it can be taken out of the open one.</summary>
    [Fact]
    public void TheBoxOpensAndCloses()
    {
        var h = new Holding(Wish.Box) { Opens = true };
        h.Press(Nav.Right);
        Assert.Equal(Holding.Did.Lid, h.Press(Nav.Forward));
        Assert.True(h.Now is { Open: true, Quarter: 0 });
        h.Press(Nav.Menu);
        Assert.True(h.Now is { Open: true, Reading: true });
        h.Press(Nav.Back);
        h.Press(Nav.PlayPause);
        Assert.True(h.Now is { Open: true, Loose: true });
        h.Press(Nav.Back);
        // From near by, both halves can be looked at and nothing turns.
        h.Press(Nav.Select);
        for (var i = 0; i < 4; i++) h.Press(Nav.Right);
        Assert.True(h.Now is { Open: true, Quarter: 0, X: 1 });
        Assert.Equal(Holding.Did.Lid, h.Press(Nav.Forward));
        Assert.False(h.Open);
        // To be turned, it is closed.
        h.Press(Nav.Forward);
        h.Press(Nav.Right);
        Assert.True(h.Now is { Open: false, Quarter: 1 });
        Assert.Equal(Holding.Did.Nothing, new Holding(Wish.Box).Press(Nav.Forward));
    }

    /// <summary>From the manual straight to the game and back, also while the manual is still being loaded. Over a running game there is only the manual.</summary>
    [Fact]
    public void TheManualAndTheGameChangePlaces()
    {
        var h = new Holding(Wish.Box) { Opens = true };
        h.Press(Nav.Menu);
        Assert.Equal(Holding.Did.Taken, h.Press(Nav.PlayPause));
        Assert.True(h.Now is { Reading: false, Loose: true });
        Assert.Equal(Holding.Did.Manual, h.Press(Nav.Menu));
        h.Bring(20, 0.7);
        h.Press(Nav.Right);
        h.Press(Nav.Select);
        Assert.Equal(Holding.Did.Taken, h.Press(Nav.PlayPause));
        Assert.True(h.Now is { Reading: false, Loose: true, Near: false, Spin: 0 });
        // The page is kept.
        h.Press(Nav.Menu);
        Assert.Equal(1, h.Leaf);
        var alone = Book(20);
        alone.Press(Nav.PlayPause);
        Assert.Equal(alone.Alone, alone.Reading);
    }

    private static Holding Book(int pages, double shape = 0.7) { var h = new Holding(Wish.Manual); h.Bring(pages, shape); return h; }

    [Fact]
    public void ABoxTurnsRoundAndOnlyItsWideSidesAreLookedOver()
    {
        var h = new Holding(Wish.Box);
        Assert.Equal(Holding.Did.Turned, h.Press(Nav.Right));
        Assert.Equal(1, h.Quarter);
        h.Press(Nav.Left); h.Press(Nav.Left);
        Assert.Equal(-1, h.Quarter);
        h.Press(Nav.Right);
        h.Press(Nav.Select);
        Assert.True(h.Now.Near);
        Assert.Equal(Holding.Did.Moved, h.Press(Nav.Right));
        Assert.Equal(Holding.Did.Turned, h.Press(Nav.Right));
        // On the narrow side the next press goes on to the back, at its nearer edge.
        Assert.Equal(Holding.Did.Turned, h.Press(Nav.Right));
        Assert.Equal((2, -1), (h.Quarter, h.X));
        Assert.Equal(Holding.Did.Moved, h.Press(Nav.Back));
        Assert.Equal(Holding.Did.Away, h.Press(Nav.Back));
    }

    [Fact]
    public void TheManualComesOutOfTheFrontAndGoesBackIntoTheBox()
    {
        var h = new Holding(Wish.Box);
        for (var i = 0; i < 6; i++) h.Press(Nav.Right);
        Assert.Equal(Holding.Did.Manual, h.Press(Nav.Menu));
        Assert.Equal(0, h.Quarter % 4);
        Assert.Equal(Holding.Did.Nothing, h.Press(Nav.Right));
        h.Bring(20, 0.7);
        Assert.Equal(Holding.Did.Leafed, h.Press(Nav.Right));
        Assert.Equal(Holding.Did.Shut, h.Press(Nav.Back));
        Assert.False(h.Reading);
        // Asked for alone, there is nothing to go back to.
        Assert.Equal(Holding.Did.Away, Book(20).Press(Nav.Back));
        // But when there is none, its box is there.
        var none = new Holding(Wish.Manual);
        none.Without();
        Assert.Equal(Holding.Did.Turned, none.Press(Nav.Right));
    }

    [Fact]
    public void TheCartridgeComesOutAndIsTurnedAndGoesBack()
    {
        var h = new Holding(Wish.Box, new(false, true));
        for (var i = 0; i < 2; i++) h.Press(Nav.Right);
        Assert.Equal(Holding.Did.Taken, h.Press(Nav.PlayPause));
        Assert.True(h.Loose && h.Quarter % 4 == 0);
        Assert.Equal(Holding.Did.Turned, h.Press(Nav.Right));
        Assert.Equal((1, 0), (h.Spin, h.Quarter % 4));
        // Its contacts are seen from right below.
        h.Press(Nav.Up); h.Press(Nav.Up);
        Assert.Equal((-2, Holding.Did.Nothing), (h.Tilt, h.Press(Nav.Up)));
        h.Press(Nav.Select);
        Assert.True(h.Near);
        Assert.Equal((Holding.Did.Moved, true), (h.Press(Nav.Back), h.Loose));
        Assert.Equal((Holding.Did.Shut, false), (h.Press(Nav.Back), h.Loose));
        // From the one to the other without the box between them.
        h.Press(Nav.PlayPause);
        Assert.Equal(Holding.Did.Manual, h.Press(Nav.Menu));
        Assert.True(h.Reading && !h.Loose);
        // A disc has no narrow sides, and what was asked for by itself goes back at once.
        var disc = new Holding(Wish.Game, new(true, false));
        disc.Press(Nav.Right);
        Assert.Equal(2, disc.Spin);
        Assert.Equal(Holding.Did.Away, disc.Press(Nav.Back));
    }

    /// <summary>The shutter of a disk is open for as long as the button is held, and never of anything else.</summary>
    [Fact]
    public void TheShutterIsHeldOpen()
    {
        var h = new Holding(Wish.Box, new(true, false, true)) { Opens = true };
        Assert.Equal((Holding.Did.Lid, Holding.Did.Lid), (h.Press(Nav.Forward), h.Press(Nav.Forward)));
        h.Press(Nav.PlayPause);
        Assert.Equal(Holding.Did.Slid, h.Press(Nav.Forward));
        Assert.True(h.Now.Slid);
        // A remote says it again while it is held. The disk can be turned and looked at from near by meanwhile.
        Assert.Equal(Holding.Did.Nothing, h.Press(Nav.Forward));
        h.Press(Nav.Right); h.Press(Nav.Select);
        Assert.True(h.Slid);
        Assert.Equal((Holding.Did.Slid, Holding.Did.Nothing), (h.Let(), h.Let()));
        h.Press(Nav.Back);
        h.Press(Nav.Forward);
        h.Press(Nav.Back);
        Assert.False(h.Slid);
        var other = new Holding(Wish.Game, new(false, true));
        Assert.Equal(Holding.Did.Nothing, other.Press(Nav.Forward));
    }

    /// <summary>A controller is asked, a remote goes quiet, and a key says so itself unless another program is in front.</summary>
    [Fact]
    public void AButtonIsHeldUntilItIsLetGo()
    {
        Assert.False(Grasp.Over(Hand.Controller, 9000, true, false));
        Assert.True(Grasp.Over(Hand.Controller, 5, false, false));
        Assert.False(Grasp.Over(Hand.Remote, 450, false, false));
        Assert.True(Grasp.Over(Hand.Remote, Grasp.Silence + 1, false, false));
        Assert.False(Grasp.Over(Hand.Keyboard, 9000, false, false));
        Assert.True(Grasp.Over(Hand.Keyboard, 9000, false, true));
    }

    /// <summary>With only one button every page is read, from the top to the bottom, and back again.</summary>
    [Theory]
    [InlineData(28, 0.65), InlineData(27, 0.65), InlineData(16, 1.35), InlineData(16, 1.9), InlineData(1, 0.7), InlineData(2, 0.7)]
    public void ReadingOnPassesEveryPage(int pages, double shape)
    {
        var h = Book(pages, shape);
        h.Press(Nav.Select);
        List<string> Read(Nav key)
        {
            var seen = new List<string>();
            do seen.Add($"{(h.X > 0 || h.Seen.Left is null ? h.Seen.Right : h.Seen.Left)} {h.Y}"); while (h.Press(key) != Holding.Did.Nothing);
            return seen;
        }
        var on = Read(Nav.Down);
        Assert.Equal(Enumerable.Range(0, pages).Select(n => n.ToString()), on.Select(s => s.Split(' ')[0]).Distinct());
        Assert.Equal(on.Count, on.Distinct().Count());
        var tall = on.Count > pages;
        Assert.Equal(shape < 1.8, tall); // One that is very wide is seen whole.
        Assert.Equal(on.AsEnumerable().Reverse().Count(), Read(Nav.Up).Count);
        Assert.Equal(0, h.Leaf);
    }

    [Fact]
    public void ItIsSaidWhichPagesAreOpen()
    {
        var h = Book(4);
        Assert.Equal("Front", h.Said);
        h.Press(Nav.Right);
        Assert.Equal("Page 2 and 3 of 4", h.Said);
        h.Press(Nav.PageDown);
        Assert.Equal("Back", h.Said);
        Assert.Equal(Holding.Did.Nothing, h.Press(Nav.Right));
    }
}
