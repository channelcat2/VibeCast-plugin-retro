using System.IO;
using System.Net.WebSockets;
using VibeCast.Core;
using VibeCast.Retro.Far;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>A game goes to those in the party who don't have it.</summary>
public sealed class LendingTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "vibecast-lend-" + Guid.NewGuid().ToString("N"))).FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    private string Put(string name, byte[] what) { var p = Path.GetFullPath(Path.Combine(_folder, "mine", name)); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllBytes(p, what); return p; }
    private static byte[] Noise(int length, int seed) { var b = new byte[length]; new Random(seed).NextBytes(b); return b; }
    private static async Task<List<Game>> Look(string folder, string data) { var l = new Library(Directory.CreateDirectory(data).FullName, _ => { }) { Only = [folder] }; await l.Look(null); return l.Games; }

    [Fact]
    public async Task A_game_arrives_as_it_is_also_when_the_line_breaks_in_between()
    {
        var bin = Noise(3_000_000, 1);
        Put("Disc/a.bin", bin);
        Put("Disc/b.bin", Noise(70_001, 2));
        var cue = Put("Disc/A game.cue", "FILE \"a.bin\" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\nFILE \"b.bin\" BINARY\r\n  TRACK 02 AUDIO\r\n    INDEX 01 00:00:00\r\n"u8.ToArray());
        var game = new Game("a", cue, null, 1, bin.Length) { Title = "A game", Console = GameSystem.Of("psx")! };
        using var stop = new CancellationTokenSource(25_000);
        var near = new FarTests.Near();
        using var sharing = new Sharing(near, game, "key", true, id => id, () => [0], _ => { });
        sharing.Lend();
        while (near.Other is null) await Task.Delay(5, stop.Token);
        var line = near.Other;
        var turn = new SemaphoreSlim(1);
        async Task Say(byte[] m) { await turn.WaitAsync(stop.Token); try { await line.SendAsync(m, WebSocketMessageType.Binary, true, stop.Token); } finally { turn.Release(); } }
        await Say([Msg.Server, Msg.Came, 7, (byte)'b']);
        await Say([7, .. Msg.Say(Msg.Joins, new Hello("ben1", ["A pad"]))]);

        List<Loan>? files = null;
        Borrowing? to = null;
        var (deaf, seen, wrong) = (0, 0, 0);
        _ = Task.Run(async () =>
        {
            var buffer = new byte[1 << 20];
            while (true)
            {
                var n = 0;
                ValueWebSocketReceiveResult got;
                do { got = await line.ReceiveAsync(buffer.AsMemory(n), stop.Token); n += got.Count; } while (!got.EndOfMessage);
                var m = buffer[..n];
                if (m[0] == Msg.About && Msg.Read<Info>(m) is { Net: not null, Lends: { } l }) files ??= l;
                if (m[0] != Msg.Lends) continue;
                if ((m[1] | m[2] << 8) != 1 << 7) wrong++;
                if (Interlocked.Increment(ref seen) % 20 == 0 && deaf == 0) continue; // Lost on the way.
                to?.Take(m);
            }
        }, stop.Token);
        // Nobody gets anything while it is streamed.
        await Say([7, .. Msg.Wants(0, [0])]);
        await Task.Delay(100, stop.Token);
        Assert.Equal((0, null), (seen, files));
        sharing.Net = new("a", "mark");
        while (files is null) await Task.Delay(5, stop.Token);
        Assert.Equal(["A game.cue", "a.bin", "b.bin"], files.Select(f => f.Name).Order(StringComparer.Ordinal));

        var borrowed = new Borrowing(files, Path.Combine(_folder, "theirs"));
        to = borrowed;
        void Send(byte[] m) => _ = Say([7, .. m]);
        using (var first = CancellationTokenSource.CreateLinkedTokenSource(stop.Token))
        {
            var run = borrowed.Run(Send, first.Token);
            while (borrowed.Part < 0.3) await Task.Delay(1, stop.Token);
            first.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        }
        Assert.InRange(borrowed.Part, 0.3, 0.99);
        deaf = 1;
        await borrowed.Run(Send, stop.Token);
        Assert.Equal((1.0, 0), (borrowed.Part, wrong));
        foreach (var f in files) Assert.Equal(File.ReadAllBytes(Path.Combine(_folder, "mine", "Disc", f.Name)), File.ReadAllBytes(Path.Combine(_folder, "theirs", f.Name)));
    }

    [Fact]
    public async Task A_cartridge_is_the_same_game_there_also_out_of_an_archive()
    {
        var rom = FarTests.PadRom();
        var zip = Path.Combine(Directory.CreateDirectory(Path.Combine(_folder, "mine")).FullName, "Some games.zip");
        using (var z = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
        {
            using (var other = z.CreateEntry("private notes.txt").Open()) other.Write([1, 2, 3]);
            using var s = z.CreateEntry("folder/Two Pads.sfc").Open();
            s.Write(rom);
        }
        var game = Assert.Single(await Look(Path.Combine(_folder, "mine"), Path.Combine(_folder, "one")));
        var (loan, open) = Assert.Single(Lending.Pieces(game));
        Assert.Equal(new("Two Pads.sfc", rom.Length), loan); // The game alone.
        var there = Directory.CreateDirectory(Path.Combine(_folder, "theirs")).FullName;
        using (var from = open()) using (var to = File.Create(Path.Combine(there, loan.Name))) from.CopyTo(to);
        Assert.Equal((game.Id, game.Console), Assert.Single(await Look(there, Path.Combine(_folder, "two"))) is var g ? (g.Id, g.Console) : default);
    }

    [Fact]
    public async Task What_was_lent_goes_when_the_party_is_over()
    {
        var near = new FarTests.Near { Party = new("p1", "a", ["a", "b"], [], [], null, false) };
        var gone = new List<string>();
        using var borrowed = new Borrowed(near, _folder, gone.Add, _ => { }) { Wait = TimeSpan.FromMilliseconds(50) };
        var rom = FarTests.PadRom();
        var zip = new MemoryStream();
        using (var z = new System.IO.Compression.ZipArchive(zip, System.IO.Compression.ZipArchiveMode.Create, true)) using (var s = z.CreateEntry("Two Pads.sfc").Open()) s.Write(rom);
        Action<byte[]>? take = null;
        var asked = 0;
        Task<Game> Get(string id, byte[] what, string name) => borrowed.Get(new(id, "m"), GameSystem.Snes, [new(name, what.Length)], m =>
        {
            Assert.True(Msg.TryWants(m, out _, out var pieces));
            asked += pieces.Length;
            foreach (var p in pieces) { var part = what.AsSpan(p * Msg.Piece); take!(Msg.Lend(1, 0, p, part[..Math.Min(part.Length, Msg.Piece)])); }
        }, t => take = t, _ => { }, default);

        var id = System.IO.Hashing.Crc32.HashToUInt32(rom).ToString("x8");
        var game = await Get(id, zip.ToArray(), "Two Pads.zip");
        Assert.True(File.Exists(game.Path));
        var before = asked;
        Assert.Equal(game, await Get(id, zip.ToArray(), "Two Pads.zip")); // It is there already.
        Assert.Equal(before, asked);
        // Another game than it says is not taken.
        await Assert.ThrowsAsync<InvalidDataException>(() => Get("00000001", rom, "Two Pads.sfc"));
        Assert.Single(Directory.GetDirectories(Path.Combine(_folder, "borrowed")));

        near.Party = new("p1", "a", ["a", "b", "c"], [], [], null, false);
        await Task.Delay(300);
        Assert.True(File.Exists(game.Path)); // Only somebody came.
        // The host ends the game, but the party goes on.
        var one = new PartyItem("i1", PartyItem.Game, "k1", "Two Pads", null, "a");
        near.Party = near.Party with { Now = new(one, false, 0, 0) };
        game = await Get(id, zip.ToArray(), "Two Pads.zip");
        near.Party = near.Party with { Now = new(one, true, 5, 0) };
        await Task.Delay(300);
        Assert.True(File.Exists(game.Path)); // It is only paused.
        near.Party = near.Party with { Now = null };
        for (var i = 0; i < 200 && File.Exists(game.Path); i++) await Task.Delay(50);
        Assert.False(File.Exists(game.Path));
        game = await Get(id, zip.ToArray(), "Two Pads.zip");
        using (File.OpenRead(game.Path)) { near.Party = null; await Task.Delay(300); }
        for (var i = 0; i < 40 && File.Exists(game.Path); i++) await Task.Delay(50);
        Assert.False(File.Exists(game.Path));
        Assert.Contains(game.Path, gone);
    }

    [Theory]
    [InlineData("../out.sfc")] [InlineData("C:/Windows/a.sfc")] [InlineData("/a.sfc")] [InlineData("a.exe")] [InlineData("a.dll")] [InlineData("a.sfc:b.sfc")] [InlineData("a\nb.sfc")] [InlineData("")] [InlineData("a.sfc.lnk")]
    public void Nothing_else_is_taken_than_a_game(string name)
    {
        Assert.Null(Borrowing.Refuses([new("folder/A game.sfc", 5)], _folder));
        Assert.NotNull(Borrowing.Refuses([new(name, 5)], _folder));
        Assert.NotNull(Borrowing.Refuses([new("a.sfc", 5), new("A.sfc", 5)], _folder));
        Assert.NotNull(Borrowing.Refuses([new("a.sfc", Lending.Most + 1)], _folder));
        Assert.NotNull(Borrowing.Refuses([new("a.sfc", -1)], _folder));
        Assert.NotNull(Borrowing.Refuses([], _folder));
    }

    [Fact]
    public void Wrong_messages_are_left_out()
    {
        Assert.True(Msg.TryLend(Msg.Lend(0x8001, 3, 70_000, [1, 2]), out var file, out var piece, out var data));
        Assert.Equal((3, 70_000, 2), (file, piece, data.Length));
        Assert.False(Msg.TryLend(Msg.Lend(1, 0, -1, [1]), out _, out _, out _));
        Assert.False(Msg.TryLend(Msg.Lend(1, 0, 1, []), out _, out _, out _));
        Assert.True(Msg.TryWants(Msg.Wants(2, [5, 6]), out file, out var pieces));
        Assert.Equal((2, 5, 6), (file, pieces[0], pieces[1]));
        Assert.False(Msg.TryWants(Msg.Wants(2, [-5]), out _, out _));
        Assert.False(Msg.TryWants(Msg.Wants(2, [5])[..5], out _, out _));
        // What nobody asked for changes nothing.
        var b = new Borrowing([new("a.sfc", 5)], _folder);
        b.Take(Msg.Lend(1, 9, 0, [1])); b.Take(Msg.Lend(1, 0, 9, [1])); b.Take(Msg.Lend(1, 0, 0, [1, 2])); b.Take(Msg.Lend(1, 0, 0, [1, 2, 3, 4, 5]));
        Assert.Equal(0, b.Part);
    }
}
