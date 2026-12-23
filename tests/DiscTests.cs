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
    internal static byte[] Disc(string file, string text, bool raw)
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
        Assert.Equal(4, library.Games.Count);
        Assert.Equal("ps2", library.Games.Single(g => g.Path.EndsWith("this one.cue")).Console.Id);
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
    public void The_intro_needs_a_starting_program_that_takes_the_disc()
    {
        var console = Directory.CreateDirectory(At("console")).FullName;
        var settings = new RetroSettings();
        var (usa, japan) = (Game.Of(At("a (USA).cue"), null, 0, 0, of: GameSystem.Of("psx")), Game.Of(At("b (Japan).cue"), null, 0, 0, of: GameSystem.Of("psx")));
        bool Shows(Game g) => ConsoleFiles.Intro(At("."), settings, g);
        Assert.False(Shows(usa));
        File.WriteAllBytes(Path.Combine(console, "j.bin"), CoreTests.Starter('J'));
        Assert.False(Shows(usa));
        Assert.True(Shows(japan));
        File.WriteAllBytes(Path.Combine(console, "a.bin"), CoreTests.Starter('A'));
        Assert.True(Shows(usa));
        // Off for one game, and on for one game only.
        settings.Of(usa).Settings.Intro = false;
        Assert.False(Shows(usa));
        settings.Intro = false;
        Assert.False(Shows(japan));
        settings.Of(usa).Settings.Intro = true;
        Assert.True(Shows(usa));
        Assert.False(Shows(Game.Of(At("c.sfc"), null, 0, 0)));
    }

    [Fact]
    public void Starting_programs_get_names_that_the_emulator_takes()
    {
        Assert.Equal("scph1001.bin", ConsoleFiles.Named("scph1001.bin"));
        Assert.Equal("ps1 bios (usa).bin", ConsoleFiles.Named("ps1 bios (usa).bin"));
        foreach (var odd in new[] { new string('a', 70) + ".bin", ".hidden.bin", "bíos.bin" }) Assert.Matches("^psx-[0-9a-f]{8}\\.bin$", ConsoleFiles.Named(odd));
    }

    private static byte[] Cube(string id)
    {
        var disc = new byte[0x20000];
        Encoding.ASCII.GetBytes(id + "01").CopyTo(disc, 0);
        Convert.FromHexString("C2339F3D").CopyTo(disc, 0x1C);
        return disc;
    }

    [Fact]
    public void Games_of_the_Wii_are_known_in_all_their_packages()
    {
        var disc = new byte[0x20000];
        "RMCE01"u8.CopyTo(disc);
        Convert.FromHexString("5D1C9EA3").CopyTo(disc, 0x18);
        File.WriteAllBytes(At("a.iso"), disc);
        File.WriteAllBytes(At("b.rvz"), [.. "RVZ\x1"u8, .. new byte[0x44], 0, 0, 0, 2, .. new byte[12], .. disc.AsSpan(0, 0x80), .. new byte[100]]);
        File.WriteAllBytes(At("c.wia"), [.. "WIA\x1"u8, .. new byte[0x44], 0, 0, 0, 2, .. new byte[12], .. disc.AsSpan(0, 0x80), .. new byte[100]]);
        File.WriteAllBytes(At("d.wbfs"), [.. "WBFS"u8, 0, 0, 0, 0, 9, 21, .. new byte[512 - 10], .. disc.AsSpan(0, 0x200)]);
        File.WriteAllBytes(At("e.ciso"), [.. "CISO"u8, .. new byte[0x8000 - 4], .. disc]);
        foreach (var name in new[] { "a.iso", "b.rvz", "c.wia", "d.wbfs", "e.ciso" }) Assert.Equal((Remote.Id, "RMCE"), DiscFile.Look(At(name)));
        // From its shop: a head, what proves who made it, and a ticket with its letters.
        var bought = new byte[0x1000];
        Convert.FromHexString("0000002049730000" + "00000A00" + "00000000" + "000002A4").CopyTo(bought, 0);
        "WR9E"u8.CopyTo(bought.AsSpan(64 + 0xA00 + 0x1DC + 4));
        File.WriteAllBytes(At("f.wad"), bought);
        Assert.Equal((Remote.Id, "WR9E"), DiscFile.Look(At("f.wad")));
        // A program sets a register that only its processor has.
        byte[] Program(uint word)
        {
            var all = new byte[0x200];
            (all[2], all[0x92]) = (1, 1);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(all.AsSpan(0x120), word);
            return all;
        }
        File.WriteAllBytes(At("g.dol"), Program(0x7C73FBA6));
        File.WriteAllBytes(At("h.dol"), Program(0x60000000));
        Assert.Equal((Remote.Id, null), DiscFile.Look(At("g.dol")));
        Assert.Equal(("gc", null), DiscFile.Look(At("h.dol")));
        // Broken ones are nobody's.
        File.WriteAllBytes(At("i.wbfs"), "WBFS"u8.ToArray());
        File.WriteAllBytes(At("j.wad"), Convert.FromHexString("0000002049730000"));
        File.WriteAllBytes(At("k.wad"), Convert.FromHexString("0000002049730000FFFFFFFFFFFFFFFF"));
        foreach (var name in new[] { "i.wbfs", "j.wad", "k.wad" }) Assert.Null(DiscFile.Look(At(name))?.Item2);
    }

    [Fact]
    public async Task The_same_ending_can_be_of_several_consoles()
    {
        var cube = Cube("GALE");
        File.WriteAllBytes(At("melee.iso"), cube);
        File.WriteAllBytes(At("colossus.iso"), Disc("SYSTEM.CNF", "BOOT2 = cdrom0:\\SCUS_974.72;1", false));
        File.WriteAllBytes(At("other.iso"), Disc("README.TXT", "", false));
        // In the ways discs of the GameCube are packed.
        File.WriteAllBytes(At("a.ciso"), [.. "CISO"u8, .. new byte[0x8000 - 4], .. cube]);
        File.WriteAllBytes(At("b.rvz"), [.. "RVZ\x1"u8, .. new byte[0x44], 0, 0, 0, 1, .. new byte[12], .. cube.AsSpan(0, 0x80), .. new byte[100]]);
        using (var f = File.Create(At("c.gcz")))
        {
            f.Write([0x01, 0xC0, 0x0B, 0xB1, .. new byte[20], 0, 0x40, 0, 0, 2, 0, 0, 0, .. new byte[24]]);
            using var z = new System.IO.Compression.ZLibStream(f, System.IO.Compression.CompressionLevel.Fastest);
            z.Write(cube.AsSpan(0, 0x4000));
        }
        foreach (var name in new[] { "melee.iso", "a.ciso", "b.rvz", "c.gcz" }) Assert.Equal(("gc", "GALE"), DiscFile.Look(At(name)));
        Assert.Null(DiscFile.Look(At("other.iso")));
        // And one of the PlayStation 2, every sector packed for itself.
        var plain = Disc("SYSTEM.CNF", "BOOT2 = cdrom0:\\SCUS_974.72;1", false);
        using (var f = File.Create(At("d.cso")))
        {
            var pieces = plain.Chunk(2048).Select((c, i) =>
            {
                if (i % 2 == 1) return (c, true);
                using var m = new MemoryStream();
                using (var z = new System.IO.Compression.DeflateStream(m, System.IO.Compression.CompressionLevel.Fastest)) z.Write(c);
                return (m.ToArray(), false);
            }).ToList();
            f.Write([.. "CISO"u8, .. BitConverter.GetBytes(24), .. BitConverter.GetBytes((long)plain.Length), .. BitConverter.GetBytes(2048), 1, 0, 0, 0]);
            var at = 24 + 4 * (pieces.Count + 1);
            foreach (var (c, whole) in pieces) { f.Write(BitConverter.GetBytes((uint)at | (whole ? 0x80000000 : 0))); at += c.Length; }
            f.Write(BitConverter.GetBytes(at));
            foreach (var (c, _) in pieces) f.Write(c);
        }
        Assert.Equal(("ps2", "SCUS-97472"), DiscFile.Look(At("d.cso")));
        var library = new Library(At("."), _ => { });
        await library.Look(_folder);
        // The packed ones are the same games.
        Assert.Equal([("gc", "Super Smash Bros. Melee"), ("ps2", "Shadow of the Colossus")], library.Games.Select(g => (g.Console.Id, g.Title)).Order());
        var again = new Library(At("."), _ => { });
        await again.Look(_folder);
        Assert.Equal(library.Games.Select(g => (g.Console.Id, g.Title)), again.Games.Select(g => (g.Console.Id, g.Title)));
    }

    /// <summary>A disc of the Xbox: a tree with one name left of the first and the game's program right of that.</summary>
    private static byte[] Box(int from, string program, string title = "MS", ushort number = 4)
    {
        var all = new byte[from + 0x10000 + 4 * 2048];
        void Number(int at, uint n) => BitConverter.GetBytes(n).CopyTo(all, from + at);
        void Entry(int at, ushort left, ushort right, uint sector, string name)
        {
            BitConverter.GetBytes(left).CopyTo(all, from + at);
            BitConverter.GetBytes(right).CopyTo(all, from + at + 2);
            Number(at + 4, sector);
            Number(at + 8, 2048);
            all[from + at + 13] = (byte)name.Length;
            Encoding.ASCII.GetBytes(name).CopyTo(all, from + at + 14);
        }
        "MICROSOFT*XBOX*MEDIA"u8.CopyTo(all.AsSpan(from + 0x10000));
        Number(0x10014, 33);
        Number(0x10018, 2048);
        Entry(33 * 2048, 0, 8, 35, "data.bin");
        Entry(33 * 2048 + 32, 0, 0, 34, program);
        if (program.EndsWith(".xex")) { Xex((uint)title[0] << 24 | (uint)title[1] << 16 | number).CopyTo(all, from + 34 * 2048); return all; }
        "XBEH"u8.CopyTo(all.AsSpan(from + 34 * 2048));
        Number(34 * 2048 + 0x104, 0x10000);
        Number(34 * 2048 + 0x118, 0x10180);
        Number(34 * 2048 + 0x188, (uint)title[0] << 24 | (uint)title[1] << 16 | number);
        return all;
    }

    [Fact]
    public void Discs_of_the_Xbox_tell_their_number()
    {
        File.WriteAllBytes(At("halo.iso"), Box(0, "default.xbe"));
        File.WriteAllBytes(At("whole.xiso"), Box(0x2080000, "Default.xbe", "EA", 13));
        Assert.Equal(("xbox", "MS-004"), DiscFile.Look(At("halo.iso")));
        Assert.Equal(("xbox", "EA-013"), DiscFile.Look(At("whole.xiso")));
        Assert.Contains("Halo", Facts.Of(GameSystem.Of("xbox")!).Games["MS-004"].Name);
    }

    /// <summary>The start of a program for the Xbox 360, where the second thing that is said about it is its number.</summary>
    private static byte[] Xex(uint title)
    {
        var all = new byte[2048];
        "XEX2"u8.CopyTo(all);
        void Number(int at, uint n) => System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(all.AsSpan(at), n);
        Number(0x14, 2);
        Number(0x18, 0x00010100);
        Number(0x20, 0x00040006);
        Number(0x24, 0x400);
        Number(0x40C, title);
        return all;
    }

    /// <summary>A file as the shop of the Xbox 360 sent it.</summary>
    private static byte[] Sent(string magic, uint kind, uint title, string name)
    {
        var all = new byte[0x8000];
        Encoding.ASCII.GetBytes(magic).CopyTo(all, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(all.AsSpan(0x344), kind);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(all.AsSpan(0x360), title);
        Encoding.BigEndianUnicode.GetBytes(name).CopyTo(all, 0x411);
        return all;
    }

    [Fact]
    public async Task Games_of_the_Xbox_360_are_discs_folders_or_downloads()
    {
        const string arcade = "E42409217241BEFFDAE1EFBA10F7DA460283CFB3", update = "A42409217241BEFFDAE1EFBA10F7DA460283CFB358", own = "B42409217241BEFFDAE1EFBA10F7DA460283CFB3";
        Directory.CreateDirectory(At("My game/media"));
        File.WriteAllBytes(At("disc.iso"), Box(0, "default.xex", "MS", 2022));
        File.WriteAllBytes(At("whole.iso"), Box(0xFD90000, "Default.xex", "MS", 2085));
        File.WriteAllBytes(At("My game/default.xex"), Xex(0));
        File.WriteAllBytes(At("My game/other.xex"), Xex(0));
        File.WriteAllBytes(At("My game/media/film.iso"), new byte[0x9000]);
        File.WriteAllBytes(At(arcade), Sent("LIVE", 0xD0000, 0x584107D1, "Something"));
        File.WriteAllBytes(At(update), Sent("LIVE", 0xB0000, 0x584107D1, "Something"));
        File.WriteAllBytes(At(own), Sent("CON ", 0x7000, 0, "Made at home"));
        File.WriteAllBytes(At("packed.zar"), [.. new byte[5000], 0x16, 0x9F, 0x52, 0xD6]);
        File.WriteAllBytes(At("other.zar"), new byte[5000]);
        Assert.Equal(("x360", "MS-2022"), DiscFile.Look(At("disc.iso")));
        Assert.Equal(("x360", "MS-2085"), DiscFile.Look(At("whole.iso")));
        Assert.Equal(("x360", (string?)null), DiscFile.Look(At("My game/default.xex")));
        Assert.Equal(("x360", "XA-2001"), DiscFile.Look(At(arcade)));
        Assert.Null(DiscFile.Look(At(update)));
        Assert.Equal(("x360", (string?)null), DiscFile.Look(At(own)));
        Assert.Equal(("x360", (string?)null), DiscFile.Look(At("packed.zar")));
        Assert.Null(DiscFile.Look(At("other.zar")));
        Assert.Contains("Halo 3", Facts.Of(GameSystem.Of("x360")!).Games["MS-2022"].Name);

        var library = new Library(At("."), _ => { });
        await library.Look(_folder);
        Assert.All(library.Games, g => Assert.Equal("x360", g.Console.Id));
        var names = library.Games.Select(g => g.Title).Order().ToArray();
        // A folder with a game in it is one game, whatever else lies in there.
        Assert.Equal(6, names.Length);
        Assert.Contains("Halo 3", names);
        Assert.Contains("My game", names);
        Assert.Contains("Made at home", names);
        Assert.Contains("packed", names);
    }

    /// <summary>What nobody knew under older rules is looked at again, and what is no game now isn't, until there are new ones.</summary>
    [Fact]
    public void Files_that_were_no_game_are_looked_at_again_once_there_is_another_console()
    {
        var none = new Library.Known(5, 6, 0, null, 0);
        Assert.True(none.Old);
        Assert.False(none.Dated(5, 6).Old);
        Assert.False(new Library.Known(5, 6, 1, null, 5, "xbox").Old);
    }

    [Fact]
    public async Task Games_of_the_PlayStation_3_are_discs_or_folders()
    {
        var disc = new byte[0x9000];
        "PlayStation3\0\0\0\0BLUS-30443      "u8.CopyTo(disc.AsSpan(0x800));
        Directory.CreateDirectory(At("My game/PS3_GAME/USRDIR"));
        Directory.CreateDirectory(At("Small one/USRDIR"));
        Directory.CreateDirectory(At("Saved/data"));
        File.WriteAllBytes(At("locked.iso"), disc);
        File.WriteAllBytes(At("My game/PS3_DISC.SFB"), [.. ".SFB\0\x1\0\0TITLE_ID\0"u8, .. "BLES-99999\0"u8]);
        File.WriteAllBytes(At("My game/PS3_GAME/PARAM.SFO"), [.. "\0PSF"u8, .. "BLES99999\0"u8]);
        File.WriteAllBytes(At("My game/PS3_GAME/USRDIR/EBOOT.BIN"), new byte[0x8000]);
        File.WriteAllBytes(At("My game/PS3_GAME/USRDIR/music.gba"), new byte[0x8000]);
        File.WriteAllBytes(At("Small one/PARAM.SFO"), [.. "\0PSF"u8, .. "UP0001-NPUB99998_00-X\0"u8]);
        File.WriteAllBytes(At("Small one/USRDIR/EBOOT.BIN"), new byte[0x8000]);
        File.WriteAllBytes(At("Saved/PARAM.SFO"), "\0PSFBLES99999\0"u8.ToArray());
        Assert.Equal(("ps3", "BLUS-30443"), DiscFile.Look(At("locked.iso")));
        Assert.Equal(("ps3", "BLES-99999"), DiscFile.Look(At("My game/PS3_DISC.SFB")));
        Assert.Equal(("ps3", "NPUB-99998"), DiscFile.Look(At("Small one/PARAM.SFO")));
        Assert.Null(DiscFile.Look(At("Saved/PARAM.SFO")));
        var library = new Library(Directory.CreateDirectory(At("data")).FullName, _ => { });
        await library.Look(_folder);
        Assert.Equal(["Demon's Souls", "My game", "Small one"], library.Games.Select(g => g.Title));
        Assert.All(library.Games, g => Assert.Equal("ps3", g.Console.Id));
        Assert.Null(ConsoleFiles.Of(new(At("locked.iso"))));
    }

    [Fact]
    public void The_BIOS_of_the_Xbox_is_known_by_name_and_size()
    {
        string? Kind(string name, int size) { File.WriteAllBytes(At(name), new byte[size]); return ConsoleFiles.Of(new(At(name))); }
        Assert.Equal("xbox", Kind("Complex_4627.bin", 256 << 10));
        Assert.Equal("xbox", Kind("my xbox.bin", 1 << 20));
        Assert.Null(Kind("something.bin", 1 << 20));
        Assert.Null(Kind("mcpx_1.0.bin", 512)); // Only the name is right.
    }

    [Fact]
    public async Task The_starting_program_of_the_PlayStation_2_is_known()
    {
        var program = new byte[4 << 20];
        "RESET"u8.CopyTo(program.AsSpan(0x2700));
        "ROMDIR"u8.CopyTo(program.AsSpan(0x2710));
        File.WriteAllBytes(At("scph.bin"), program);
        File.WriteAllBytes(At("scph.rom0"), program);
        File.WriteAllBytes(At("nothing.bin"), new byte[4 << 20]);
        var library = new Library(At("."), _ => { });
        await library.Look(_folder);
        Assert.Equal(2, library.Programs["ps2"].Count);
        Assert.Empty(library.Games);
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
