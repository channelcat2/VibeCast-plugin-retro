using System.IO;
using System.IO.Hashing;
using System.Net.Http;
using System.Net.WebSockets;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Retro.Tests;

[Collection("One emulator at a time")]
public sealed class SharedTests : IDisposable
{
    /// <summary>A server that is only a list and some files in memory.</summary>
    private sealed class Pretend : IServer
    {
        public void Browses(Browsing? now) { }
        public bool Can(string permission) => Allows;
        public Browsing? BrowsingOf(string person) => null;
        public event Action<string>? BrowsingChanged { add { } remove { } }
        public Dictionary<string, (byte[] Bytes, SharedFile File)> Files { get; } = [];
        public int Reads;
        /// <summary>What has come of files that are not whole yet, and what was asked for.</summary>
        public Dictionary<string, byte[]> Half { get; } = [];
        public List<(string Path, object? Body)> Asked { get; } = [];
        /// <summary>Sending breaks off after so many bytes, once.</summary>
        public int? SendsTo;
        /// <summary>It breaks off after so many bytes, once.</summary>
        public int? BreaksAt;
        public bool Joined => true;
        public bool Online { get; set; } = true;
        public string? Id => "ABCD";
        public string Title => "Attic";
        public Person? Me { get; set; }
        public bool Allows { get; set; } = true;
        public IReadOnlyList<Person> People => [];
        public Party? Party => null;
        public event Action? Changed;
        public void Change() => Changed?.Invoke();
        public event Action<Live>? Heard { add { } remove { } }
        public void Say(Live message) { }
        public void Put(string path, byte[] bytes, long day, List<SharedRom>? roms = null, string? text = null) => Files[path] = (bytes, new(path, bytes.Length, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(day).Ticks, roms, text));
        public Task<T> Ask<T>(HttpMethod how, string path, object? body, CancellationToken ct)
        {
            if (!Online) throw new HttpRequestException("away");
            Asked.Add((path, body));
            if (typeof(T) == typeof(SharedPart))
            {
                var to = Uri.UnescapeDataString(path.Split("path=")[1].Split('&')[0]);
                return Task.FromResult((T)(object)new SharedPart(Half.TryGetValue(to, out var h) ? h.Length : 0, Files.TryGetValue(to, out var f) ? f.Bytes.Length : null));
            }
            if (typeof(T) != typeof(SharedIndex)) return Task.FromResult<T>(default!);
            var rev = string.Join('|', Files.Select(f => f.Key + f.Value.File.Time));
            return Task.FromResult((T)(object)new SharedIndex(rev, path.EndsWith("have=" + rev) ? [] : [.. Files.Values.Select(f => f.File)]));
        }
        public Task<Stream> Read(string path, long from, long? count, CancellationToken ct)
        {
            if (!Online) throw new HttpRequestException("away");
            Reads++;
            var all = Files[Uri.UnescapeDataString(path.Split("path=")[1])].Bytes.AsSpan((int)from);
            if (count is { } n) all = all[..(int)n];
            if (BreaksAt is { } b) { all = all[..b]; BreaksAt = null; }
            return Task.FromResult<Stream>(new MemoryStream(all.ToArray()));
        }
        public async Task Write(string path, Stream from, CancellationToken ct)
        {
            // The real one closes what it has sent.
            await using (from)
            {
                if (!Online) throw new HttpRequestException("away");
                var to = Uri.UnescapeDataString(path.Split("path=")[1].Split('&')[0]);
                if (Files.ContainsKey(to) && !path.Contains("replace=true")) throw new ServerRefused(System.Net.HttpStatusCode.Conflict, "It is there");
                var (all, before) = (new MemoryStream(), Half.GetValueOrDefault(to) ?? []);
                Assert.Contains($"&at={before.Length}", path);
                all.Write(before);
                await from.CopyToAsync(all, ct);
                if (SendsTo is { } n) { SendsTo = null; Half[to] = all.ToArray()[..n]; throw new HttpRequestException("broken"); }
                Half.Remove(to);
                Put(to, all.ToArray(), 1000, Of(all.ToArray()));
            }
        }
        public Task<WebSocket> Open(string path, CancellationToken ct) => throw new NotSupportedException();
    }

    private readonly string _folder = Directory.CreateTempSubdirectory("retro-shared").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    private static byte[] Rom(byte mark) { var b = new byte[0x8000]; b[7] = mark; return b; }
    private static List<SharedRom> Of(byte[] rom, string? name = null) => [new(name, rom.Length, Crc32.HashToUInt32(rom))];

    [Fact]
    public async Task TheKeyOfALockedDiscGoesWhereverTheDiscGoes()
    {
        var (server, settings, library) = (new Pretend(), new RetroSettings(), new Library(_folder, _ => { }));
        var disc = new byte[0x9000];
        "PlayStation3\0\0\0\0BLUS-30443      "u8.CopyTo(disc.AsSpan(0x800));
        var usb = Directory.CreateDirectory(Path.Combine(_folder, "usb")).FullName;
        File.WriteAllBytes(Path.Combine(usb, "Locked.iso"), disc);
        File.WriteAllText(Path.Combine(usb, "Locked.dkey"), new string('A', 32));
        File.WriteAllText(Path.Combine(usb, "Other.dkey"), new string('B', 32));
        using var shared = new Shared(server, settings, library, _folder, _ => { });
        var elsewhere = new Library(Directory.CreateDirectory(Path.Combine(_folder, "elsewhere")).FullName, _ => { }) { Only = [usb] };
        await elsewhere.Look(null);
        await shared.Send([Shared.Pack(Assert.Single(elsewhere.Games))]);
        Assert.Equal(["PlayStation 3/Locked/Locked.dkey", "PlayStation 3/Locked/Locked.iso"], server.Files.Keys.Order(StringComparer.Ordinal));

        await shared.Sync();
        await library.Look(null);
        var game = Assert.Single(shared.Theirs);
        Assert.Empty(shared.Others());
        Assert.Equal([new("PlayStation 3/Locked/Locked.iso", "PlayStation 3/Locked/New.iso"), new("PlayStation 3/Locked/Locked.dkey", "PlayStation 3/Locked/New.dkey")], shared.Moves(game, "New"));
        await shared.Fetch(game, null, default);
        Assert.Equal(new string('A', 32), File.ReadAllText(Path.ChangeExtension(game.Path, ".dkey")));
        File.Delete(Path.ChangeExtension(game.Path, ".dkey"));
        Assert.False(shared.Here(game));
    }

    [Fact]
    public async Task WithoutThePermissionItsGamesAreGoneButStayOnTheDisk()
    {
        var (server, settings, library) = (new Pretend { Me = new("1", "Ana", "cat", 1) }, new RetroSettings(), new Library(_folder, _ => { }));
        server.Put("Some game.sfc", Rom(1), 1000, Of(Rom(1)));
        using var shared = new Shared(server, settings, library, _folder, _ => { });
        await shared.Sync();
        await library.Look(null);
        var game = Assert.Single(shared.Theirs);
        await shared.Fetch(game, null, default);

        server.Allows = false;
        server.Change();
        await shared.Sync();
        Assert.Empty(library.Games);
        Assert.True(File.Exists(game.Path));
        // Not even while the server is away.
        server.Online = false;
        server.Change();
        await shared.Sync();
        Assert.Empty(library.Games);

        (server.Online, server.Allows) = (true, true);
        server.Change();
        await shared.Sync();
        Assert.True(shared.Here(Assert.Single(library.Games)));
    }

    [Fact]
    public async Task ComesWhenItIsPlayedAndFollowsTheServer()
    {
        var (server, settings, library) = (new Pretend(), new RetroSettings(), new Library(_folder, _ => { }));
        server.Put("Super Nintendo/Some game (USA).sfc", Rom(1), 1000, Of(Rom(1)));
        server.Put("Other.sfc", Rom(2), 1000, Of(Rom(2)));
        server.Put("../../out.sfc", Rom(3), 1000, Of(Rom(3)));
        server.Put("photo.bin", Rom(4), 1000, Of(Rom(4)));
        // The second one is in the person's own folder too, which comes first.
        var own = Directory.CreateDirectory(Path.Combine(_folder, "own")).FullName;
        File.WriteAllBytes(Path.Combine(own, "Mine.sfc"), Rom(2));
        settings.Folder = own;
        using var shared = new Shared(server, settings, library, _folder, _ => { });
        await shared.Sync();
        await library.Look(own);
        Assert.Equal(["Mine", "Some game"], library.Games.Select(g => g.Title));
        var (mine, game) = (library.Games[0], library.Games[1]);
        Assert.False(shared.Owns(mine));
        Assert.True(shared.Owns(game) && !shared.Here(game) && !File.Exists(game.Path));
        Assert.Empty(shared.Mine());

        // A connection that breaks goes on where it was.
        server.BreaksAt = 1000;
        var last = 0.0;
        await shared.Fetch(game, p => last = p, default);
        Assert.Equal(2, server.Reads);
        Assert.Equal((Rom(1).Length, 1.0), (File.ReadAllBytes(game.Path).Length, last));
        Assert.True(shared.Here(game));
        await shared.Fetch(game, null, default);
        Assert.Equal(2, server.Reads);

        // Another version of the file: what is here is no longer it.
        server.Put("Super Nintendo/Some game (USA).sfc", Rom(1), 2000, Of(Rom(1)));
        await shared.Sync();
        Assert.False(File.Exists(game.Path));
        await shared.Fetch(game, null, default);
        Assert.True(shared.Here(game));

        // Without the server, what is here can still be played, and the rest says why not.
        server.Online = false;
        var again = new Library(_folder, _ => { });
        using (var later = new Shared(server, settings, again, _folder, _ => { }))
        {
            for (var tries = 0; tries < 100 && !again.Games.Any(g => g.Title == "Some game"); tries++) { await later.Sync(); await again.Look(own); await Task.Delay(20); }
            Assert.True(later.Here(again.Games.Single(g => g.Title == "Some game")));
        }
        server.Online = true;

        // Gone there, gone here.
        server.Files.Remove("Super Nintendo/Some game (USA).sfc");
        await shared.Sync();
        await library.Look(own);
        Assert.Equal(["Mine"], library.Games.Select(g => g.Title));
        Assert.False(File.Exists(game.Path));
    }

    [Fact]
    public async Task OnesOwnGamesAreCopiedThere()
    {
        var (server, settings, library) = (new Pretend(), new RetroSettings(), new Library(_folder, _ => { }));
        var own = Directory.CreateDirectory(Path.Combine(_folder, "own", "b")).Parent!.FullName;
        File.WriteAllBytes(Path.Combine(own, "One.sfc"), Rom(1));
        File.WriteAllBytes(Path.Combine(own, "b", "Two.sfc"), Rom(2));
        File.WriteAllBytes(Path.Combine(own, "Three.sfc"), Rom(3));
        settings.Folder = own.Replace('\\', '/');
        using var shared = new Shared(server, settings, library, _folder, _ => { });
        await library.Look(settings.Folder);
        Assert.Equal(3, shared.Mine().Count);

        server.Online = false;
        await shared.Send([.. shared.Mine().Select(Shared.Pack)]);
        Assert.Contains("isn't responding", shared.Copy.Problem);
        Assert.False(shared.Copy.Running);

        // One of them got there the last time.
        server.Online = true;
        server.Put("Super Nintendo/One.sfc", Rom(1), 1000, Of(Rom(1)));
        server.SendsTo = 20_000; // Two goes on from there.
        await shared.Send([.. shared.Mine().Select(Shared.Pack)]);
        Assert.Null(shared.Copy.Problem);
        Assert.True(shared.Copy.Over);
        Assert.Equal((1.0, 3), (shared.Copy.Share, shared.Copy.All.Count(c => c.Done)));
        Assert.Equal(["Super Nintendo/One.sfc", "Super Nintendo/Three.sfc", "Super Nintendo/Two.sfc"], server.Files.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(Rom(2), server.Files["Super Nintendo/Two.sfc"].Bytes);
        await shared.Sync();
        await library.Look(settings.Folder);
        Assert.Empty(shared.Mine());
        Assert.Equal(3, library.Games.Count);
    }

    [Fact]
    public async Task CopyingWaitsWhenToldToAndGoesOnAfterTheNextStart()
    {
        var (server, settings, library) = (new Pretend(), new RetroSettings(), new Library(_folder, _ => { }));
        var own = Directory.CreateDirectory(Path.Combine(_folder, "own")).FullName;
        foreach (var n in new[] { 1, 2, 3 }) File.WriteAllBytes(Path.Combine(own, $"Game {n}.sfc"), Rom((byte)n));
        settings.Folder = own;
        var kept = Path.Combine(_folder, "copying.json");
        using (var shared = new Shared(server, settings, library, _folder, _ => { }))
        {
            await library.Look(own);
            var copy = shared.Copy;
            // The connection breaks in the first one, and it is told to wait before that comes back.
            server.SendsTo = 9000;
            var run = shared.Send([.. shared.Mine().Select(Shared.Pack)]);
            while (!copy.Away) await Task.Delay(5); // It tries again after half a second.
            copy.Pause();
            await run.WaitAsync(TimeSpan.FromSeconds(20));
            Assert.True(copy is { Paused: true, Running: false, Over: false, Problem: null });
            Assert.Empty(server.Files);
        }
        Assert.True(File.Exists(kept));
        using (var shared = new Shared(server, settings, library, _folder, _ => { }))
        {
            Assert.True(shared.Copy is { Paused: true, Running: false });
            Assert.Equal(3, shared.Copy.All.Count);
            // The same again is not copied twice, and what is gone by now is left out.
            File.Delete(Path.Combine(own, "Game 3.sfc"));
            await shared.Send([.. shared.Copy.All.Select(c => c.What)]).WaitAsync(TimeSpan.FromSeconds(20));
            Assert.Equal((3, 2), (shared.Copy.All.Count, shared.Copy.All.Count(c => c.Done)));
            Assert.Contains("no longer exists", shared.Copy.All.Single(c => c.Why is not null).Why);
            Assert.Equal(Rom(1), server.Files["Super Nintendo/Game 1.sfc"].Bytes);
        }
        Assert.False(File.Exists(kept));
    }

    [Theory]
    [InlineData(20, "less than a minute")]
    [InlineData(70, "about a minute")]
    [InlineData(600, "about 10 minutes")]
    [InlineData(4000, "about an hour")]
    [InlineData(9000, "about 2.5 hours")]
    public void TimesAreSaidInWords(int seconds, string said) => Assert.Equal(said, Copying.Say(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public async Task GamesOfSeveralDiscsAreCopiedWholeAndLookedAfter()
    {
        var (server, settings, library) = (new Pretend(), new RetroSettings(), new Library(_folder, _ => { }));
        var usb = Directory.CreateDirectory(Path.Combine(_folder, "usb", "deep", "Long game")).FullName;
        // Two discs of the PlayStation, each a list and a track, and a picture beside the first.
        var track = DiscTests.Disc("PSX.EXE", "none", true);
        foreach (var n in new[] { 1, 2 })
        {
            File.WriteAllBytes(Path.Combine(usb, $"track{n}.bin"), track);
            File.WriteAllText(Path.Combine(usb, $"Long game (Disc {n}).cue"), $"FILE \"track{n}.bin\" BINARY\n  TRACK 01 MODE2/2352\n    INDEX 01 00:00:00\n");
        }
        File.WriteAllBytes(Path.Combine(usb, "Long game (Disc 1).png"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(_folder, "usb", "One.sfc"), Rom(1));
        using var shared = new Shared(server, settings, library, _folder, _ => { });

        var elsewhere = new Library(Directory.CreateDirectory(Path.Combine(_folder, "elsewhere")).FullName, _ => { }) { Only = [Path.Combine(_folder, "usb")] };
        await elsewhere.Look(null);
        Assert.Equal(["Long game", "One"], elsewhere.Games.Select(g => g.Title));
        var pack = Shared.Pack(elsewhere.Games[0]);
        Assert.Equal(5, pack.Files.Count);
        await shared.Send([.. elsewhere.Games.Select(Shared.Pack)]);
        Assert.True(shared.Copy.All.All(c => c.Done));
        Assert.Equal(["PlayStation/Long game/Long game (Disc 1).cue", "PlayStation/Long game/Long game (Disc 1).png", "PlayStation/Long game/Long game (Disc 2).cue", "PlayStation/Long game/track1.bin", "PlayStation/Long game/track2.bin", "Super Nintendo/One.sfc"],
            server.Files.Keys.Order(StringComparer.Ordinal));
        // The real server says what is in the lists.
        foreach (var (path, f) in server.Files.Where(f => f.Key.EndsWith(".cue")).ToList()) server.Files[path] = (f.Bytes, f.File with { Text = System.Text.Encoding.UTF8.GetString(f.Bytes) });
        server.Put("PlayStation/readme.txt", [1], 1000);
        await shared.Sync();
        await library.Look(null);
        Assert.Equal(["Long game", "One"], shared.Theirs.Select(g => g.Title));
        var game = shared.Theirs[0];
        Assert.Equal(2, game.Discs.Count);
        Assert.Equal("PlayStation/readme.txt", Assert.Single(shared.Others()).Path);

        // The tracks keep their names, since the lists name them.
        Assert.Equal([new("PlayStation/Long game/Long game (Disc 1).cue", "PlayStation/Long game/New (Disc 1).cue"), new("PlayStation/Long game/Long game (Disc 1).png", "PlayStation/Long game/New (Disc 1).png"),
            new("PlayStation/Long game/Long game (Disc 2).cue", "PlayStation/Long game/New (Disc 2).cue")], shared.Moves(game, "New"));
        Assert.True(Shared.ByName(game));
        await shared.Discard([game]);
        Assert.Equal(5, Assert.IsType<RemoveAsk>(server.Asked.Last(a => a.Path == "v1/games/remove").Body).Files.Count);

        // Another copy: the old files go once it is there.
        File.WriteAllBytes(Path.Combine(_folder, "usb", "One better.sfc"), Rom(9));
        await elsewhere.Look(null);
        await shared.Replace(shared.Theirs[1], elsewhere.Games.Single(g => g.Title == "One better"));
        Assert.Equal(Rom(9), server.Files["Super Nintendo/One better.sfc"].Bytes);
        Assert.Equal(["Super Nintendo/One.sfc"], Assert.IsType<RemoveAsk>(server.Asked.Last(a => a.Path == "v1/games/remove").Body).Files);

        // Another file has the name: that one is left out, and the rest arrives.
        server.Put("Super Nintendo/One.sfc", new byte[9], 1000);
        File.WriteAllBytes(Path.Combine(_folder, "usb", "Zed.sfc"), Rom(12));
        await elsewhere.Look(null);
        await shared.Send([.. elsewhere.Games.Where(g => g.Title is "One" or "Zed").Select(Shared.Pack)]);
        Assert.Equal("One", Assert.Single(shared.Copy.All, c => c.Why is not null).What.Title);
        Assert.Equal("1 of 2 games copied", CopyScreen.Result(shared.Copy));
        Assert.Equal(9, server.Files["Super Nintendo/One.sfc"].Bytes.Length);
        Assert.True(server.Files.ContainsKey("Super Nintendo/Zed.sfc"));
    }

    [Fact]
    public async Task ConsolesGetTheirProgramsFromTheServer()
    {
        var (server, settings, library) = (new Pretend(), new RetroSettings(), new Library(_folder, _ => { }));
        var program = new byte[512 << 10];
        ((ReadOnlySpan<byte>)[0, 8, 0x3C, 0x3F]).CopyTo(program.AsSpan(1));
        server.Put("System files/PlayStation/mine.bin", program, 1000);
        server.Put("System files/PlayStation/other.bin", new byte[512 << 10], 1000);
        using var shared = new Shared(server, settings, library, _folder, _ => { });
        await shared.Sync();
        await library.Look(null);
        Assert.Empty(library.Games);
        Assert.Empty(shared.Others());
        Assert.Equal(2, shared.SystemFiles().Count);
        await shared.Programs(GameSystem.Of("ps2")!, default);
        Assert.Equal(0, server.Reads);
        await shared.Programs(GameSystem.Of("psx")!, default);
        Assert.EndsWith("mine.bin", Assert.Single(library.Programs["psx"]));
        Assert.Equal("System files/PlayStation/a.bin", Shared.Pack(File.Exists(Put("a.bin", program)) ? Path.Combine(_folder, "a.bin") : "", "psx").Files[0].To);
    }

    [Theory]
    [InlineData("System 7.dsk", true)] // Its name says it, or else what is on it.
    [InlineData("Attic.dsk", true)]
    [InlineData("Attic.dsk", false)]
    public async Task AMacStartsFromADiskOnTheServer(string name, bool starts)
    {
        var (server, settings, library) = (new Pretend(), new RetroSettings(), new Library(_folder, _ => { }));
        server.Put("Macintosh/Zorbulon.dsk", MacTests.Disk("Zorbulon", 1440 << 10, starts: false), 1000);
        server.Put("Macintosh/" + name, MacTests.Disk("Disk of " + name.Length + starts, 1440 << 10, starts), 1000);
        using var shared = new Shared(server, settings, library, _folder, _ => { });
        await shared.Sync();
        await library.Look(null);
        var quest = library.Games.Single(g => g.Title == "Zorbulon");
        var plan = Mac.Decide(quest, new(), [quest.Path], library.Games, false, true);
        if (!starts) { Assert.Null(plan); return; }
        Assert.False(shared.Here(plan!.From!));
        await shared.Fetch(plan.From!, null, default);
        Assert.True(File.Exists(plan.Disks[0]));
        Assert.Equal(name, Path.GetFileName(plan.Disks[0]));
        Assert.Equal(quest.Path, plan.Disks[1]);
    }
    private string Put(string name, byte[] all) { var f = Path.Combine(_folder, name); File.WriteAllBytes(f, all); return f; }

    [Fact]
    public async Task ADiscComesWithItsTracks()
    {
        var (server, settings, library) = (new Pretend(), new RetroSettings(), new Library(_folder, _ => { }));
        // A program for the GameCube is told by its first bytes, and a list of two brings both.
        byte[] dol = [0, 0, 1, 0, .. new byte[200_000]];
        server.Put("a (Disc 1).dol", dol, 1000);
        server.Put("a (Disc 2).dol", dol, 1000);
        var list = "a (Disc 1).dol\na (Disc 2).dol\n"u8.ToArray();
        server.Put("a.m3u", list, 1000, null, "a (Disc 1).dol\na (Disc 2).dol\n");
        using var shared = new Shared(server, settings, library, _folder, _ => { });
        await shared.Sync();
        await library.Look(null);
        var game = Assert.Single(library.Games);
        Assert.Equal("gc", game.Console.Id);
        Assert.Equal(dol.Length * 2 + list.Length, shared.Size(game));
        await shared.Fetch(game, null, default);
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(game.Path)!, "a (Disc 2).dol")));
        shared.Remove(game);
        Assert.Equal(0, shared.Used());
    }

    [Fact]
    public async Task ADiscInAnArchiveIsKnownFromAfarAndUnpackedWhenItIsHere()
    {
        var (server, settings, library) = (new Pretend(), new RetroSettings(), new Library(_folder, _ => { }));
        var packed = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "archives", "tracks.7z"));
        // The server took one of its tracks for a cartridge, as it does with small ones in a .zip.
        server.Put("PlayStation/Ball.zip", packed, 1000, [new("Ball/Ball (Track 02).bin", 1000, 5)]);
        server.Put("photos.zip", [1, 2, 3], 1000);
        using var shared = new Shared(server, settings, library, _folder, _ => { });
        var cache = new Unpacked(_folder, () => null, _ => { });
        shared.Leaving = cache.Forget;
        await shared.Sync();
        await library.Look(null);
        var game = Assert.Single(library.Games);
        Assert.Equal(Library.Sum("SLUS-00001").ToString("x8"), game.Id);
        Assert.True(shared.Owns(game));
        Assert.False(shared.Here(game));
        Assert.Equal(packed.Length, shared.Size(game));
        await shared.Fetch(game, null, default);
        Assert.True(shared.Here(game));
        var disc = Assert.Single(await cache.Open(game, null, default));
        Assert.True(File.Exists(disc));
        shared.Remove(game);
        Assert.False(File.Exists(disc));
        Assert.False(shared.Here(game));
        Assert.Equal(0, cache.Used());
    }

    [Fact]
    public async Task ArchivesAreCopiedRenamedAndRemovedAsOneFile()
    {
        var (server, library) = (new Pretend(), new Library(_folder, _ => { }));
        var usb = Directory.CreateDirectory(Path.Combine(_folder, "usb")).FullName;
        File.Copy(Path.Combine(AppContext.BaseDirectory, "archives", "discs.7z"), Path.Combine(usb, "Long.7z"));
        // Two games that have nothing to do with each other.
        var track = DiscTests.Disc("PSX.EXE", "none", true);
        using (var zip = System.IO.Compression.ZipFile.Open(Path.Combine(usb, "Two.zip"), System.IO.Compression.ZipArchiveMode.Create))
            foreach (var name in new[] { "Apple", "Pear" })
            {
                using (var s = zip.CreateEntry($"{name}.bin").Open()) s.Write(track);
                using (var s = zip.CreateEntry($"{name}.cue").Open()) s.Write(System.Text.Encoding.UTF8.GetBytes($"FILE \"{name}.bin\" BINARY\n  TRACK 01 MODE2/2352\n    INDEX 01 00:00:00\n"));
            }
        using var shared = new Shared(server, new RetroSettings(), library, _folder, _ => { });
        var elsewhere = new Library(Directory.CreateDirectory(Path.Combine(_folder, "elsewhere")).FullName, _ => { }) { Only = [usb] };
        await elsewhere.Look(null);
        Assert.Equal(3, elsewhere.Games.Count);
        await shared.Send([.. elsewhere.Games.Select(Shared.Pack)]);
        Assert.True(shared.Copy.All.All(c => c.Done));
        Assert.Equal(["PlayStation/Long.7z", "PlayStation/Two.zip"], server.Files.Keys.Order(StringComparer.Ordinal));
        await shared.Sync();
        await library.Look(null);
        Assert.Equal(3, shared.Theirs.Count);
        Assert.Empty(shared.Others());
        var game = shared.Theirs.Single(g => g.Discs.Count > 1);
        Assert.Equal([new("PlayStation/Long.7z", "PlayStation/New.7z")], shared.Moves(game, "New"));
        Assert.Empty(shared.Beside([game]));
        var apple = shared.Theirs.Single(g => g.Title == "Apple");
        Assert.Equal("Pear", Assert.Single(shared.Beside([apple])).Title);
        Assert.False(Shared.ByName(apple));
        await shared.Discard([game]);
        Assert.Equal(["PlayStation/Long.7z"], Assert.IsType<RemoveAsk>(server.Asked.Last(a => a.Path == "v1/games/remove").Body).Files);
    }

    [Fact]
    public void AFetchGivesWayToAGameThatIsStreamed()
    {
        var (now, late) = (1000L, 40);
        var gentle = new Shared.Gentle(() => late, () => now);
        void Go(int seconds) { for (var end = now + seconds * 1000; now < end;) now += Math.Max(1, gentle.After(1 << 17)); }
        Go(30);
        var free = gentle.Rate;
        Assert.True(free > 40 << 20); // Nothing suffers, so it goes ever faster.
        late = 300;
        Go(10);
        Assert.True(gentle.Rate < free / 50);
        Assert.True(gentle.Rate >= 256 << 10); // It never stops.
        late = 45;
        Go(20);
        Assert.True(gentle.Rate > 10 << 20);
        // It keeps to its rate.
        (var bytes, late, var from) = (0L, 300, now);
        Go(10);
        from = now;
        while (now < from + 4000) { now += Math.Max(1, gentle.After(1 << 17)); bytes += 1 << 17; }
        Assert.InRange(bytes / ((now - from) / 1000.0), 200 << 10, 320 << 10);
    }
}
