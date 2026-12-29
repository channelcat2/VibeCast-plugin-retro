using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Retro.Tests;

public sealed class ArtShelfTests : IDisposable
{
    /// <summary>A server that only keeps pictures.</summary>
    internal sealed class Wall : IServer
    {
        public void Browses(Browsing? now) { }
        public bool Can(string permission) => true;
        public Browsing? BrowsingOf(string person) => null;
        public event Action<string>? BrowsingChanged { add { } remove { } }
        public Dictionary<string, byte[]> Art { get; } = [];
        public bool Old, Full, May = true, Online_ = true, Manuals;
        public int Asked, Read_;
        public bool Joined => true;
        public bool Online => Online_;
        public string? Id => "WALL";
        public string Title => "Wall";
        public Person? Me => null;
        public IReadOnlyList<Person> People => [];
        public Party? Party => null;
        public event Action? Changed;
        public event Action<Live>? Heard { add { } remove { } }
        public void Tell() => Changed?.Invoke();
        public void Say(Live message) { }
        public Task<T> Ask<T>(HttpMethod how, string path, object? body, CancellationToken ct)
        {
            Asked++;
            if (Old) throw new ServerRefused(HttpStatusCode.NotFound, "The server answered 404.");
            lock (Art) return Task.FromResult((T)(object)new ArtShelf.Index("r" + Art.Count, [.. Art.Keys], May, Manuals));
        }
        public Task<Stream> Read(string path, long from, long? count, CancellationToken ct)
        {
            Read_++;
            lock (Art) return Task.FromResult<Stream>(new MemoryStream(Art[path["v1/art/".Length..]]));
        }
        public async Task Write(string path, Stream from, CancellationToken ct)
        {
            if (Full) throw new ServerRefused(HttpStatusCode.InsufficientStorage, "No room");
            var all = new MemoryStream();
            await from.CopyToAsync(all, ct);
            lock (Art) Art.Add(path["v1/art/".Length..], all.ToArray());
        }
        public Task<WebSocket> Open(string path, CancellationToken ct) => throw new NotSupportedException();
    }

    private readonly string _folder = Directory.CreateTempSubdirectory("retro-art").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    private static byte[] Picture(byte shade)
    {
        var e = new PngBitmapEncoder { Frames = { BitmapFrame.Create(BitmapSource.Create(4, 4, 96, 96, PixelFormats.Gray8, null, Enumerable.Repeat(shade, 16).ToArray(), 4)) } };
        var to = new MemoryStream();
        e.Save(to);
        return to.ToArray();
    }

    private ArtShelf Shelf(Wall wall, string pc, Func<string, Task<byte[]?>> web, params Game[] games) =>
        new(wall, Path.Combine(_folder, pc), () => true, () => false, _ => { }, web) { Gap = 0, Space = 0, Games = () => games };

    private static Game Zelda => Facts.Of(GameSystem.Of("snes")!).Games.Keys.Select(k => Game.Example(GameSystem.Of("snes")!, k)).First(g => g.Title.Contains("Link to the Past") && ArtShelf.Of(g).Count == 5 && Papers.Scanned(g) is { File: not null });

    private sealed class Sites(HttpStatusCode first, HttpStatusCode second) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage m, CancellationToken ct) => Task.FromResult(new HttpResponseMessage(m.RequestUri!.Host.StartsWith("images.") ? first : second) { Content = new ByteArrayContent([1]) });
    }

    [Theory]
    [InlineData(200, 404, "one")]
    [InlineData(404, 200, "one")]
    [InlineData(503, 200, "one")]
    [InlineData(404, 404, "none")]
    [InlineData(503, 404, "later")]
    [InlineData(404, 503, "later")]
    [InlineData(503, 503, "later")]
    public async Task AScanIsOnlyMissingWhenBothAddressesSaySo(int first, int second, string expected)
    {
        var sites = new ArtSites(_ => { }, new HttpClient(new Sites((HttpStatusCode)first, (HttpStatusCode)second)));
        string got;
        try { got = await sites.Fetch("https://images.launchbox-app.com/x.png") is null ? "none" : "one"; }
        catch (IOException) { got = "later"; }
        Assert.Equal(expected, got);
    }

    [Fact]
    public void TheListAsksTheSecondPlaceAndAsksAgain()
    {
        var game = Facts.Of(GameSystem.Of("snes")!).Games.Keys.Select(k => Game.Example(GameSystem.Of("snes")!, k)).First(g => Art.Boxes(g).Count == 2);
        var tries = 0;
        using var shelf = Shelf(new Wall(), "list", a => a == Art.Boxes(game)[0] ? Task.FromResult<byte[]?>(null) : Interlocked.Increment(ref tries) < 3 ? Task.FromException<byte[]?>(new HttpRequestException("away")) : Task.FromResult<byte[]?>(Picture(9)));
        using var boxes = new Boxes(_folder, new RetroSettings(), shelf, () => false, _ => { }) { Pause = 50 };
        boxes.Want([game], 300);
        for (var i = 0; i < 1000 && boxes.Get(game) is null; i++) Thread.Sleep(10);
        Assert.NotNull(boxes.Get(game));
        Assert.Equal(3, tries);
    }

    [Fact]
    public async Task ItComesOverTheInternetOnlyOnceForAllPcs()
    {
        var (wall, asked) = (new Wall(), 0);
        async Task<byte[]?> Web(string a) { Interlocked.Increment(ref asked); await Task.Delay(50); return Picture(1); }
        using var one = Shelf(wall, "one", Web);
        var both = await Task.WhenAll(one.Get("https://a/x.png"), one.Get("https://a/x.png"));
        Assert.Equal(Picture(1), both[1]);
        Assert.Equal(1, asked);
        await one.Fill();
        Assert.Equal([ArtShelf.Key("https://a/x.png")], wall.Art.Keys);
        await one.Get("https://a/x.png");
        Assert.Equal((1, 0), (asked, wall.Read_)); // It lies here.

        using (var two = Shelf(wall, "two", Web)) Assert.Equal(Picture(1), await two.Get("https://a/x.png"));
        Assert.Equal((1, 1), (asked, wall.Read_));
        wall.Online_ = false;
        using var later = Shelf(wall, "two", _ => throw new HttpRequestException("no internet"));
        Assert.Equal(Picture(1), await later.Get("https://a/x.png"));
    }

    [Fact]
    public async Task GamesOfTheServerGetTheirBoxAndLabelAndAllSides()
    {
        var wall = new Wall();
        Assert.All(Enum.GetValues<BoxSide>(), s => Assert.Contains(Papers.Side(Zelda, s), ArtShelf.Of(Zelda).Concat(ArtShelf.Slow(Zelda))));
        using var shelf = Shelf(wall, "one", _ => Task.FromResult<byte[]?>(Picture(2)), Zelda);
        shelf.Bring(["https://a/just copied.png"]);
        await shelf.Fill();
        Assert.Equal(ArtShelf.Of(Zelda).Concat(ArtShelf.Slow(Zelda)).Append("https://a/just copied.png").Select(ArtShelf.Key).Order(), wall.Art.Keys.Order());
        Assert.Equal((7, 7), shelf.Count());
    }

    [Fact]
    public async Task ManualsComeFromTheServerAndGoThere()
    {
        var wall = new Wall { Manuals = true };
        byte[] manual = [.. "%PDF-1.4 "u8, .. new byte[100_000]];
        var key = ArtShelf.Key(Papers.Address(Zelda)!);
        using (var one = Shelf(wall, "one", _ => Task.FromResult<byte[]?>(Picture(2)), Zelda))
        {
            var asked = 0;
            one.Pause = 0;
            one.Manual = (_, _) => ++asked == 1 ? throw new IOException("Later") : Task.FromResult<(Stream, bool)?>((new MemoryStream(manual), true));
            await one.Fill();
            Assert.DoesNotContain(key, wall.Art.Keys);
            Assert.Equal((7, 8), one.Count());
            await one.Fill();
            Assert.Equal(manual, wall.Art[key]);
            Assert.Equal((8, 8), one.Count());
            await one.Fill();
            Assert.Equal(2, asked);
        }

        // Another PC has no internet at all.
        string Pc(string name) => Path.Combine(_folder, name);
        var settings = RetroSettings.Load(Pc("two"), _ => { });
        using (var two = Shelf(wall, "two", _ => throw new HttpRequestException("no internet")))
        {
            var read = wall.Read_;
            var papers = new Papers(Pc("two"), settings, two, _ => { });
            var file = await papers.Manual(Zelda, null, default);
            Assert.Equal(manual, File.ReadAllBytes(file));
            Assert.Equal(file, await papers.Manual(Zelda, null, default));
            Assert.Equal(read + 1, wall.Read_); // It lies here now.
            var own = await papers.ForServer(Zelda, default);
            using (own!.Value.All) Assert.Equal((manual.Length, false), (own.Value.All.Length, own.Value.Far));
            // What lies here goes to a server that has lost it, although it is of no game there.
            wall.Art.Clear();
            wall.Online_ = false; wall.Tell(); wall.Online_ = true; wall.Tell();
            await two.Fill();
            Assert.Equal([key], wall.Art.Keys);
            Assert.Single(Directory.GetFiles(Path.GetDirectoryName(file)!));
        }

        // What is no manual is not taken for one, and an older server is not asked for any.
        wall.Art[key] = Picture(1);
        using var three = Shelf(wall, "three", _ => Task.FromResult<byte[]?>(null), Zelda);
        Assert.False(await three.Paper(Papers.Address(Zelda)!, Path.Combine(Pc("three"), "manuals", "a.pdf"), default));
        Assert.Empty(Directory.GetFiles(Path.Combine(Pc("three"), "manuals")));
        var older = new Wall();
        using var four = Shelf(older, "four", _ => Task.FromResult<byte[]?>(Picture(1)), Zelda);
        four.Manual = (_, _) => throw new InvalidOperationException("Nobody asks for it");
        await four.Fill();
        Assert.Equal((7, 7), four.Count());
    }

    /// <summary>Manuals are large, so none is fetched beside a film, a game or a view in 3D, nor while somebody is pressing buttons. Covers don't wait for that.</summary>
    [Fact]
    public async Task ManualsWaitUntilNothingRuns()
    {
        var wall = new Wall { Manuals = true };
        byte[] manual = [.. "%PDF-1.4 "u8, .. new byte[1000]];
        var key = ArtShelf.Key(Papers.Address(Zelda)!);
        using var one = Shelf(wall, "one", _ => Task.FromResult<byte[]?>(Picture(2)), Zelda);
        var (quiet, idle, asked, stopped) = (false, TimeSpan.FromMinutes(1), 0, false);
        var began = new TaskCompletionSource();
        (one.Pause, one.Look, one.Quiet, one.Idle) = (0, 10, () => quiet, () => idle);
        one.Manual = async (_, stop) =>
        {
            if (++asked > 1) return (new MemoryStream(manual), true);
            began.SetResult();
            try { await Task.Delay(20_000, stop); } catch (OperationCanceledException) { stopped = true; throw; }
            return null;
        };
        var fill = one.Fill();
        for (var i = 0; i < 2000 && wall.Art.Count < ArtShelf.Of(Zelda).Count; i++) await Task.Delay(10);
        await Task.Delay(100);
        Assert.Equal((0, ArtShelf.Of(Zelda).Count), (asked, wall.Art.Count)); // A film plays.
        (quiet, idle) = (true, TimeSpan.FromSeconds(1));
        await Task.Delay(200);
        Assert.Equal(0, asked); // Somebody presses buttons on the home page.
        idle = TimeSpan.FromMinutes(1);
        await began.Task.WaitAsync(TimeSpan.FromSeconds(10));
        idle = TimeSpan.Zero;
        await Task.Delay(200);
        Assert.False(stopped); // They may do that while one comes.
        quiet = false;
        for (var i = 0; i < 500 && !stopped; i++) await Task.Delay(10);
        Assert.True(stopped);
        (quiet, idle) = (true, TimeSpan.FromMinutes(1));
        await fill.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.DoesNotContain(key, wall.Art.Keys);
        await one.Fill(); // It was not given up.
        Assert.Equal(manual, wall.Art[key]);
    }

    /// <summary>The scans of unfolded boxes are large and many, so all pictures and manuals go before them, and one that does not come holds up nothing.</summary>
    [Fact]
    public async Task ManualsGoOutWhileUnfoldedBoxesAreMissing()
    {
        var (wall, order, away) = (new Wall { Manuals = true }, new List<string>(), true);
        byte[] manual = [.. "%PDF-1.4 "u8, .. new byte[1000]];
        using var one = Shelf(wall, "one", a =>
        {
            order.Add(a.StartsWith(Archive.Host) ? "unfolded" : "picture");
            return away && a.StartsWith(Archive.Host) ? throw new IOException("Later") : Task.FromResult<byte[]?>(Picture(2));
        }, Zelda);
        one.Pause = 0;
        one.Manual = (_, _) => { order.Add("manual"); return Task.FromResult<(Stream, bool)?>((new MemoryStream(manual), true)); };
        var (quick, slow) = (ArtShelf.Of(Zelda).Count, ArtShelf.Slow(Zelda).Count);
        Assert.Equal(2, slow);
        await one.Fill();
        Assert.Equal([.. Enumerable.Repeat("picture", quick), "manual", "unfolded"], order); // It is left alone after the first.
        Assert.Equal((quick + 1, quick + 1 + slow), one.Count());
        away = false;
        await one.Fill();
        Assert.Equal((quick + 1 + slow, quick + 1 + slow), one.Count());
    }

    /// <summary>Manuals and boxes take turns at the archive, and when it does not answer both leave it alone.</summary>
    [Fact]
    public async Task TheArchiveIsAskedForOneThingAtATime()
    {
        var (now, most, fails) = (0, 0, false);
        var archive = new Archive(new HttpClient(new Slow_(async () =>
        {
            most = Math.Max(most, Interlocked.Increment(ref now));
            await Task.Delay(20);
            Interlocked.Decrement(ref now);
            return fails ? new(HttpStatusCode.TooManyRequests) : new(HttpStatusCode.OK) { Content = new ByteArrayContent(Picture(1)) };
        })));
        var sites = new ArtSites(_ => { }, null, archive);
        await Task.WhenAll(Enumerable.Range(0, 5).Select(i => sites.Fetch($"{Archive.Host}download/{i}.jpg")));
        Assert.Equal(1, most);
        fails = true;
        await Assert.ThrowsAsync<IOException>(() => sites.Fetch(Archive.Host + "download/x.jpg"));
        Assert.True(archive.Rests);
        var papers = new Papers(Path.Combine(_folder, "p"), RetroSettings.Load(Path.Combine(_folder, "p"), _ => { }), Shelf(new Wall { Old = true }, "p", _ => Task.FromResult<byte[]?>(null)), _ => { }, archive);
        await Assert.ThrowsAsync<IOException>(() => papers.ForServer(Zelda, default));
    }

    private sealed class Slow_(Func<Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage m, CancellationToken ct) => answer();
    }

    [Fact]
    public async Task WithoutAServerThatTakesThemAllIsAsBefore()
    {
        var (wall, asked) = (new Wall { Old = true }, 0);
        Task<byte[]?> Web(string a) { asked++; return Task.FromResult<byte[]?>(a.EndsWith("none") ? null : Picture(3)); }
        using (var old = Shelf(wall, "old", Web, Zelda))
        {
            Assert.NotNull(await old.Get("https://a/1"));
            Assert.Null(await old.Get("https://a/none"));
            await old.Fill();
            Assert.Equal((2, 1), (asked, wall.Asked)); // It is not asked for each picture, and nothing is fetched for it.
            Assert.Null(old.Count());
            // It gets the new version, and what lies here goes there.
            (wall.Old, wall.Online_) = (false, false);
            wall.Tell();
            wall.Online_ = true;
            wall.Tell();
            await old.Fill();
            Assert.Equal(8, wall.Art.Count); // The one above, and the box, the label and the sides of the game in their scans.
        }
        var guests = new Wall { May = false };
        using (var guest = Shelf(guests, "guest", Web, Zelda)) { await guest.Get("https://a/1"); await guest.Fill(); }
        Assert.Empty(guests.Art);
        var full = new Wall { Full = true };
        asked = 0;
        using (var pc = Shelf(full, "full", Web, Zelda)) await pc.Fill();
        Assert.Equal(1, asked); // It stops at the first one.
    }

    /// <summary>Pictures of a size that is no whole number of strips, and what is none.</summary>
    [Fact]
    public async Task OnlyWhatCanBeShownIsKept()
    {
        var noise = new byte[500 * 700 * 3];
        new Random(1).NextBytes(noise);
        foreach (var png in (bool[])[true, false])
        {
            BitmapEncoder e = png ? new PngBitmapEncoder() : new JpegBitmapEncoder();
            e.Frames.Add(BitmapFrame.Create(BitmapSource.Create(500, 700, 96, 96, PixelFormats.Bgr24, null, noise, 1500)));
            var to = new MemoryStream();
            e.Save(to);
            var whole = to.ToArray();
            using var pc = Shelf(new Wall { Old = true }, png ? "png" : "jpeg", a => Task.FromResult<byte[]?>(a.EndsWith("whole") ? whole : a.EndsWith("page") ? "<html>Not found</html>"u8.ToArray() : whole[..20]));
            await pc.Get("https://a/whole");
            await pc.Get("https://a/torn");
            await pc.Get("https://a/page");
            Assert.True(pc.Here("https://a/whole"));
            Assert.False(pc.Here("https://a/torn") || pc.Here("https://a/page"));
        }
    }

    [Fact]
    public async Task ABrokenPictureOnTheServerIsPassedBy()
    {
        var wall = new Wall();
        wall.Art[ArtShelf.Key("https://a/x")] = Picture(4)[..40];
        using var shelf = Shelf(wall, "one", _ => Task.FromResult<byte[]?>(Picture(5)));
        Assert.Equal(Picture(5), await shelf.Get("https://a/x"));
        await shelf.Fill();
        Assert.Single(wall.Art);
        // What can't be shown is neither kept nor sent.
        using var odd = Shelf(wall, "odd", _ => Task.FromResult<byte[]?>([1, 2, 3]));
        Assert.Equal(3, (await odd.Get("https://a/y"))!.Length);
        await odd.Fill();
        Assert.Single(wall.Art);
    }
}
