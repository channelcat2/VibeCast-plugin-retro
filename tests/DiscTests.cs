using System.IO;
using System.Text;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>Discs, and other files that are told by what is in them.</summary>
public class DiscTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("retro discs ").FullName;
    public void Dispose() => Directory.Delete(_folder, true);
    private string At(string name) => Path.Combine(_folder, name);

    /// <summary>A disc with one file in it, as only what is on it or with everything around each piece.</summary>
    private static byte[] Disc(string file, string text, bool raw)
    {
        var plain = new byte[20 * 2048];
        void Entry(int at, int sector, int size, string name)
        {
            plain[at] = (byte)(33 + name.Length + (name.Length + 1) % 2);
            BitConverter.GetBytes(sector).CopyTo(plain, at + 2);
            BitConverter.GetBytes(size).CopyTo(plain, at + 10);
            plain[at + 32] = (byte)name.Length;
            Encoding.ASCII.GetBytes(name).CopyTo(plain, at + 33);
        }
        plain[16 * 2048] = 1;
        "CD001"u8.CopyTo(plain.AsSpan(16 * 2048 + 1));
        Entry(16 * 2048 + 156, 18, 2048, "\0");
        Entry(18 * 2048, 18, 2048, "\0");
        Entry(18 * 2048 + plain[18 * 2048], 19, text.Length, file + ";1");
        Encoding.ASCII.GetBytes(text).CopyTo(plain, 19 * 2048);
        if (!raw) return plain;
        var all = new byte[20 * 2352];
        for (var i = 0; i < 20; i++)
        {
            all.AsSpan(i * 2352 + 1, 10).Fill(255);
            all[i * 2352 + 15] = 2;
            plain.AsSpan(i * 2048, 2048).CopyTo(all.AsSpan(i * 2352 + 24));
        }
        return all;
    }

    private void Cue(string name, string text, bool raw = true)
    {
        File.WriteAllBytes(At(name + ".bin"), Disc("SYSTEM.CNF", text, raw));
        File.WriteAllText(At(name + ".cue"), $"FILE \"{name}.bin\" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n");
    }

    [Theory, InlineData(true), InlineData(false)]
    public void Discs_tell_their_number(bool raw)
    {
        File.WriteAllBytes(At("a.bin"), Disc("SYSTEM.CNF", "BOOT = cdrom:\\SCUS_949.00;1\r\nTCB = 4\r\n", raw));
        Assert.Equal(("psx", "SCUS-94900"), DiscFile.Look(At("a.bin")));
        File.WriteAllBytes(At("b.bin"), Disc("SYSTEM.CNF", "BOOT2 = cdrom0:\\SLUS_200.62;1\r\nVER = 1.00\r\n", raw));
        Assert.Equal(("ps2", "SLUS-20062"), DiscFile.Look(At("b.bin")));
        File.WriteAllBytes(At("c.bin"), Disc("PSX.EXE", "", raw));
        Assert.Equal(("psx", null), DiscFile.Look(At("c.bin")));
        File.WriteAllBytes(At("d.bin"), Disc("README.TXT", "", raw));
        Assert.Null(DiscFile.Look(At("d.bin")));
        File.WriteAllBytes(At("e.bin"), new byte[100]);
        Assert.Null(DiscFile.Look(At("e.bin")));
    }

    [Fact]
    public async Task Several_discs_are_one_game()
    {
        Cue("Final Fantasy VII (USA) (Disc 2)", "BOOT = cdrom:\\SCUS_941.64;1");
        Cue("Final Fantasy VII (USA) (Disc 1)", "BOOT = cdrom:\\SCUS_941.63;1");
        Cue("my bandicoot", "BOOT = cdrom:\\SCUS_949.00;1");
        Cue("one", "BOOT = cdrom:EXE\\SLUS_000.01;1");
        Cue("two", "BOOT = cdrom:\\SLUS_000.02;1");
        Cue("not for this one", "BOOT2 = cdrom0:\\SLUS_200.62;1");
        File.WriteAllText(At("Mine.m3u"), "# mine\none.cue\r\ntwo.cue\n");
        File.WriteAllText(At("broken.cue"), "FILE \"gone.bin\" BINARY");
        var library = new Library(At("."), _ => { });
        await library.Look(_folder);
        Assert.Equal(3, library.Games.Count);
        var seven = library.Games.Single(g => g.Discs.Count > 0);
        Assert.Equal(("Final Fantasy VII", "USA", 2), (seven.Title, seven.Tags, seven.Discs.Count));
        Assert.EndsWith("(Disc 1).cue", seven.Path);
        Assert.Equal("Crash Bandicoot", library.Games.Single(g => g.Path.EndsWith("bandicoot.cue")).Title);
        // The second time only from what was written down.
        var again = new Library(At("."), _ => { });
        await again.Look(_folder);
        Assert.Equal(library.Games.Select(g => (g.Id, g.Title)), again.Games.Select(g => (g.Id, g.Title)));
        // The emulator gets a list of all discs.
        var (rom, _) = new Saves(At("data"), seven).Prepare(seven, At("data"));
        Assert.Equal(seven.Discs, File.ReadAllLines(rom));
    }

    [Fact]
    public async Task Games_in_any_order_of_bytes_and_starting_programs_are_known()
    {
        var game = new byte[0x2000];
        for (var i = 0; i < game.Length; i++) game[i] = (byte)(i * 7);
        Convert.FromHexString("80371240").CopyTo(game, 0);
        File.WriteAllBytes(At("a.z64"), game);
        File.WriteAllBytes(At("b.v64"), [.. game.Chunk(2).SelectMany(c => c.Reverse())]);
        File.WriteAllBytes(At("c.n64"), [.. game.Chunk(4).SelectMany(c => c.Reverse())]);
        var program = new byte[512 << 10];
        Convert.FromHexString("1300083C3F").CopyTo(program, 0);
        File.WriteAllBytes(At("whatever.bin"), program);
        var library = new Library(At("."), _ => { });
        await library.Look(_folder);
        Assert.Single(library.Games);
        Assert.Equal([At("whatever.bin")], library.Programs["psx"]);
    }

    [Fact]
    public void Sticks_go_by_the_game()
    {
        var of = GameSystem.Of("psx")!;
        Game With(int? sticks) => new("1", "a.cue", null, 1, 1) { Console = of, Fact = new() { Name = "x", Sticks = sticks } };
        Assert.True(Fit.Sticks(With(1), new()));
        Assert.False(Fit.Sticks(With(null), new()));
        Assert.True(Fit.Sticks(With(null), new() { Port1 = "sticks" }));
        Assert.Equal(Device.DualShock, Fit.Second(With(1), new(), 2));
        Assert.Equal(Device.Controller, Fit.First(With(null), new()));
        Assert.False(Fit.Sticks(new("1", "a.sfc", null, 1, 1), new()));
        // With them, the left one is not the cross as well.
        var pad = new Pads.Pretended(0) { Sticks = true };
        pad.Down1.Add(Pad.StickLeft);
        Assert.Equal(0, pad.Buttons);
        pad.Sticks = false;
        Assert.Equal(1 << (int)Button.Left, pad.Buttons);
    }
}
