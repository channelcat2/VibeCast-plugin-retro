using System.IO;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>Discs of the PlayStation inside archives. The .7z files are made by tools/archives.py.</summary>
public sealed class ArchiveTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("retro archives ").FullName;
    private readonly string _games, _data;
    private readonly List<string> _log = [];
    public ArchiveTests() => (_games, _data) = (Directory.CreateDirectory(Path.Combine(_folder, "games")).FullName, Directory.CreateDirectory(Path.Combine(_folder, "data")).FullName);
    public void Dispose() => Directory.Delete(_folder, true);

    private static string Made(string name) => Path.Combine(AppContext.BaseDirectory, "archives", name);
    private string Take(string name, string to) { File.Copy(Made(name), Path.Combine(_games, to)); return Path.Combine(_games, to); }
    private async Task<Library> Look() { var l = new Library(_data, _log.Add); await l.Look(_games); return l; }
    private Unpacked Cache(long? room = null) => new(_data, () => room, _log.Add);
    private string[] Kept => Directory.Exists(Path.Combine(_data, "discs")) ? Directory.GetDirectories(Path.Combine(_data, "discs")) : [];

    private string Zip(string name, params (string Name, byte[] Bytes)[] files)
    {
        var path = Path.Combine(_games, name);
        using var z = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (n, b) in files) { using var s = z.CreateEntry(n).Open(); s.Write(b); }
        return path;
    }
    private static byte[] Disc(string number) => DiscTests.Disc("SYSTEM.CNF", $"BOOT = cdrom:\\{number};1", true);
    private static byte[] Cue(string bin) => Encoding.UTF8.GetBytes($"FILE \"{bin}\" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n");

    [Theory, InlineData("Ball.7z"), InlineData("Ball.zip")]
    public async Task ASevenZipIsToldByItsFirstBytes(string name)
    {
        Take("tracks.7z", name);
        var game = Assert.Single((await Look()).Games);
        Assert.Equal(("psx", "Ball/Ball.cue"), (game.Console.Id, game.Inside));
        Assert.Equal(Library.Sum("SLUS-00001").ToString("x8"), game.Id);
        Assert.Empty(Kept); // Nothing was unpacked for that.
        Assert.Equal(game.Id, Assert.Single((await Look()).Games).Id); // From what was written down.
        Assert.Empty(_log);

        var parts = new List<double>();
        var cache = Cache();
        var disc = Assert.Single(await cache.Open(game, parts.Add, default));
        Assert.Equal(12, DiscFile.Tracks(disc).Count(File.Exists));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(disc)!, "read me.txt")));
        Assert.Equal(("psx", "SLUS-00001"), DiscFile.Look(disc));
        Assert.Equal(parts.Order(), parts);
        Assert.Equal(1, parts[^1]);
        // The next time it is there, and saves are with the game.
        parts.Clear();
        Assert.Equal([disc], await cache.Open(game, parts.Add, default));
        Assert.Empty(parts);
        var (rom, saves) = new Saves(_data, game).Prepare(game, _data, [disc]);
        Assert.Equal((disc, Path.Combine(_data, "games", game.Id)), (rom, saves));
    }

    [Fact]
    public async Task ThePackedGameHasTheSavesOfTheOneThatIsNot()
    {
        Zip("My ball.zip", ("Some folder/game.cue", Cue("game.bin")), ("Some folder/game.bin", Disc("SCUS_949.00")));
        var packed = Assert.Single((await Look()).Games);
        Assert.Equal("Crash Bandicoot", packed.Title);
        File.Delete(packed.Path);
        File.WriteAllBytes(Path.Combine(_games, "game.cue"), Cue("game.bin"));
        File.WriteAllBytes(Path.Combine(_games, "game.bin"), Disc("SCUS_949.00"));
        Assert.Equal(packed.Id, Assert.Single((await Look()).Games).Id);
    }

    [Fact]
    public async Task DiscsInOneArchiveOrInSeveralAreOneGame()
    {
        Take("discs.7z", "Whatever.zip");
        Zip("Far (USA) (Disc 2).zip", ("b.cue", Cue("b.bin")), ("b.bin", Disc("SLUS_000.05")));
        Zip("Far (USA) (Disc 1).zip", ("a.cue", Cue("a.bin")), ("a.bin", Disc("SLUS_000.04")));
        Zip("Listed.zip", ("x.cue", Cue("x.bin")), ("x.bin", Disc("SLUS_000.06")), ("y.cue", Cue("y.bin")), ("y.bin", Disc("SLUS_000.07")), ("all.m3u", "x.cue\ny.cue"u8.ToArray()));
        var games = (await Look()).Games;
        Assert.Equal(3, games.Count);
        Assert.All(games, g => Assert.Equal(2, g.Discs.Count));
        foreach (var (g, first, second) in new[] { (Of("SLUS-00002"), "SLUS-00002", "SLUS-00003"), (Of("SLUS-00004"), "SLUS-00004", "SLUS-00005"), (Of("SLUS-00006"), "SLUS-00006", "SLUS-00007") })
        {
            var discs = await Cache().Open(g, null, default);
            Assert.Equal([first, second], discs.Select(d => DiscFile.Look(d)!.Value.Serial));
            var (rom, _) = new Saves(_data, g).Prepare(g, _data, discs);
            Assert.Equal(discs, File.ReadAllLines(rom));
        }
        Assert.Equal(4, Kept.Length);
        Game Of(string number) => games.Single(g => g.Id == Library.Sum(number).ToString("x8"));
    }

    [Fact]
    public async Task ArchivesOfOtherThingsAreAsBefore()
    {
        var rom = new byte[0x8000];
        rom[3] = 9;
        Zip("cartridge.zip", ("a.sfc", rom));
        Zip("photos.zip", ("a.jpg", [1]));
        Zip("later.zip", ("a.cue", Cue("a.bin")), ("a.bin", DiscTests.Disc("SYSTEM.CNF", "BOOT2 = cdrom0:\\SLUS_200.62;1", true)));
        // From a version that did not look for discs: nothing found, and that is not the last word.
        var disc = new FileInfo(Zip("disc.zip", ("a.cue", Cue("a.bin")), ("a.bin", Disc("SLUS_000.01"))));
        File.WriteAllText(Path.Combine(_data, "library5.json"), System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object> { [disc.FullName] = new { Size = disc.Length, Time = disc.LastWriteTimeUtc.Ticks, Crc = 0, Length = 0 } }));
        Assert.Equal(["psx", "snes"], (await Look()).Games.Select(g => g.Console.Id).Order());
        Assert.Empty(_log);
    }

    [Fact]
    public async Task ADamagedArchiveLeavesNothing()
    {
        var path = Take("tracks.7z", "bad.zip");
        var game = Assert.Single((await Look()).Games);
        // Somewhere in the packed tracks, after the first one, and with the same size and time as before.
        var (all, time) = (File.ReadAllBytes(path), File.GetLastWriteTimeUtc(path));
        for (var i = all.Length * 2 / 3; i < all.Length * 2 / 3 + 40; i++) all[i] ^= 0x5A;
        File.WriteAllBytes(path, all);
        File.SetLastWriteTimeUtc(path, time);
        Assert.Contains("damaged", (await Assert.ThrowsAsync<CantUnpack>(() => Cache().Open(game, null, default))).Message);
        Assert.Empty(Kept);
        // Cut off, it is not even in the list, and the search goes on.
        File.WriteAllBytes(path, all[..(all.Length / 2)]);
        Zip("good.zip", ("a.cue", Cue("a.bin")), ("a.bin", Disc("SLUS_000.08")));
        Assert.EndsWith("good.zip", Assert.Single((await Look()).Games).Path);
        Assert.Contains(_log, l => l.Contains("bad.zip"));
    }

    [Fact]
    public async Task ADamagedZipIsNoticedByItsChecksum()
    {
        var path = Path.Combine(_games, "plain.zip");
        using (var z = ZipFile.Open(path, ZipArchiveMode.Create))
            foreach (var (n, b) in new[] { ("a.cue", Cue("a.bin")), ("a.bin", Disc("SLUS_000.01")) }) { using var s = z.CreateEntry(n, CompressionLevel.NoCompression).Open(); s.Write(b); }
        var game = Assert.Single((await Look()).Games);
        var (all, time) = (File.ReadAllBytes(path), File.GetLastWriteTimeUtc(path));
        all[all.Length - 3000] ^= 1;
        File.WriteAllBytes(path, all);
        File.SetLastWriteTimeUtc(path, time);
        await Assert.ThrowsAsync<CantUnpack>(() => Cache().Open(game, null, default));
        Assert.Empty(Kept);
    }

    [Theory, InlineData("../../out.bin"), InlineData("..\\..\\out.bin"), InlineData("/out.bin"), InlineData("C:/out.bin"), InlineData("a.bin:other.bin")]
    public async Task NothingIsPutOutsideOfItsFolder(string name)
    {
        Zip("bad.zip", ("a.cue", Cue("a.bin")), ("a.bin", Disc("SLUS_000.01")), (name, [1, 2, 3]));
        var game = Assert.Single((await Look()).Games);
        Assert.Contains("unsafe file paths", (await Assert.ThrowsAsync<CantUnpack>(() => Cache().Open(game, null, default))).Message);
        Assert.Empty(Kept);
        Assert.Empty(Directory.EnumerateFiles(_folder, "*out.bin*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task StoppedInTheMiddleItLeavesNothingAndTheNextTimeWorks()
    {
        Take("tracks.7z", "Ball.7z");
        var game = Assert.Single((await Look()).Games);
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Cache().Open(game, p => { if (p > 0.3) stop.Cancel(); }, stop.Token));
        Assert.Empty(Kept);
        // The PC went off while it was unpacking, and another time a file got lost afterwards.
        Directory.CreateDirectory(Path.Combine(_data, "discs", "0123.part"));
        var disc = Assert.Single(await Cache().Open(game, null, default));
        Assert.Single(Kept);
        File.Delete(DiscFile.Tracks(disc).Last());
        Assert.Equal([disc], await Cache().Open(game, null, default));
        Assert.True(File.Exists(DiscFile.Tracks(disc).Last()));
    }

    [Fact]
    public async Task OldOnesMakeRoomForNewOnes()
    {
        foreach (var n in new[] { 1, 2, 3 }) Zip($"{n}.zip", ("a.cue", Cue("a.bin")), ("a.bin", Disc($"SLUS_000.0{n}")));
        var games = (await Look()).Games;
        var cache = Cache(20 * 2352 * 2 + 5000);
        foreach (var i in new[] { 0, 1, 0, 2 }) { await cache.Open(games[i], null, default); await Task.Delay(30); }
        Assert.Equal(2, Kept.Length);
        var parts = 0;
        await cache.Open(games[0], _ => parts++, default);
        Assert.Equal(0, parts); // The one in the middle went, since it was not played for the longest time.
        // The drive is full: what is there goes first, and then it says how much it needs.
        cache.Free = _ => 1L << 30;
        Assert.Contains("Not enough free space", (await Assert.ThrowsAsync<CantUnpack>(() => cache.Open(games[1], null, default))).Message);
        Assert.Empty(Kept);
        // The archive goes, and so does what was unpacked from it.
        cache.Free = _ => 1L << 40;
        await cache.Open(games[1], null, default);
        cache.Forget(games[1].Path);
        Assert.Empty(Kept);
    }

    [Fact]
    public async Task WhatCantBeUsedSaysWhy()
    {
        Zip("lost.zip", ("a.cue", Cue("other.bin")), ("a.bin", Disc("SLUS_000.01")));
        var game = Assert.Single((await Look()).Games);
        Assert.Contains("other.bin", (await Assert.ThrowsAsync<CantUnpack>(() => Cache().Open(game, null, default))).Message);
        Assert.Empty(Kept);
        var locked = Game.Of(Take("locked.7z", "locked.7z"), "Ball/Ball.cue", 1, 1, null, null, GameSystem.Of("psx"));
        Assert.Contains("password", (await Assert.ThrowsAsync<CantUnpack>(() => Cache().Open(locked, null, default))).Message);
        File.Delete(game.Path);
        Assert.Contains("wasn't found", (await Assert.ThrowsAsync<CantUnpack>(() => Cache().Open(game, null, default))).Message);
    }
}
