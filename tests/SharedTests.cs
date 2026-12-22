using System.IO;
using System.IO.Hashing;
using System.Net.Http;
using System.Net.WebSockets;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Retro.Tests;

public sealed class SharedTests : IDisposable
{
    /// <summary>A server that is only a list and some files in memory.</summary>
    private sealed class Pretend : IServer
    {
        public Dictionary<string, (byte[] Bytes, SharedFile File)> Files { get; } = [];
        public int Reads;
        /// <summary>It breaks off after so many bytes, once.</summary>
        public int? BreaksAt;
        public bool Joined => true;
        public bool Online { get; set; } = true;
        public string? Id => "ABCD";
        public string Title => "Attic";
        public Person? Me => null;
        public IReadOnlyList<Person> People => [];
        public Party? Party => null;
        public event Action? Changed { add { } remove { } }
        public event Action<Live>? Heard { add { } remove { } }
        public void Say(Live message) { }
        public void Put(string path, byte[] bytes, long day, List<SharedRom>? roms = null, string? text = null) => Files[path] = (bytes, new(path, bytes.Length, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(day).Ticks, roms, text));
        public Task<T> Ask<T>(HttpMethod how, string path, object? body, CancellationToken ct)
        {
            if (!Online) throw new HttpRequestException("away");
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
                if (Files.ContainsKey(to)) throw new ServerRefused(System.Net.HttpStatusCode.Conflict, "It is there");
                var all = new MemoryStream();
                await from.CopyToAsync(all, ct);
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
        await shared.Send(shared.Mine());
        Assert.Contains("does not answer", shared.Problem);
        Assert.Null(shared.Working);

        // One of them got there the last time.
        server.Online = true;
        server.Put("Super Nintendo/One.sfc", Rom(1), 1000, Of(Rom(1)));
        await shared.Send(shared.Mine());
        Assert.Null(shared.Problem);
        Assert.Null(shared.Working);
        Assert.Equal(["Super Nintendo/One.sfc", "Super Nintendo/Three.sfc", "Super Nintendo/b/Two.sfc"], server.Files.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(Rom(2), server.Files["Super Nintendo/b/Two.sfc"].Bytes);
        await shared.Sync();
        await library.Look(settings.Folder);
        Assert.Empty(shared.Mine());
        Assert.Equal(3, library.Games.Count);
    }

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
}
