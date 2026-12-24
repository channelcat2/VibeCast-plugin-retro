using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace VibeCast.Retro.Tests;

/// <summary>
/// Games for the Macintosh. The real ROMs belong to Apple, so here is a tiny one of our own, for each of the two. It draws the first piece of the first
/// disk, where the mouse is, whether its button is down and which key was pressed last, as black and white points. A key is also written on the disk.
/// </summary>
public sealed class MacTests(ITestOutputHelper say) : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("retro mac ü ").FullName;
    private readonly List<string> _log = [];
    public void Dispose() => Directory.Delete(_folder, true);
    private string Games => Directory.CreateDirectory(Path.Combine(_folder, "games")).FullName;
    private string Data => Directory.CreateDirectory(Path.Combine(_folder, "data")).FullName;
    private async Task<Library> Look() { var l = new Library(Data, _log.Add); await l.Look(Games); return l; }

    /// <summary>A little of the language of the 68000.</summary>
    private sealed class Code(uint at)
    {
        private readonly List<ushort> _all = [];
        public byte[] Bytes => [.. _all.SelectMany(w => new[] { (byte)(w >> 8), (byte)w })];
        public int Here => _all.Count;
        public uint Place(int word) => at + (uint)word * 2;
        public Code W(params ushort[] words) { _all.AddRange(words); return this; }
        public Code L(uint v) => W((ushort)(v >> 16), (ushort)v);
        public Code SetB(byte v, uint to) => W(0x13FC, v).L(to);
        public Code SetW(ushort v, uint to) => W(0x33FC, v).L(to);
        public Code SetL(uint v, uint to) => W(0x23FC).L(v).L(to);
        public Code CopyB(uint from, uint to) => W(0x13F9).L(from).L(to);
        public Code CopyL(uint from, uint to) => W(0x23F9).L(from).L(to);
        /// <summary>Goes back there, when the last answer fits: always 0, not zero 6, zero 7.</summary>
        public Code Branch(int how, int word) { W((ushort)(0x6000 | how << 8)); return W((ushort)((word - _all.Count) * 2)); }
        /// <summary>Waits until a bit is there.</summary>
        public Code Wait(byte bit, uint at) { var here = Here; return W(0x0839, bit).L(at).Branch(7, here); }
        /// <summary>Jumps over what is put there next.</summary>
        public Code Skip(int how, Action inside) { W((ushort)(0x6000 | how << 8), 0); var from = _all.Count; inside(); _all[from - 1] = (ushort)((_all.Count - from + 1) * 2); return this; }
    }

    /// <param name="colour">Fills the screen with one of 256 colours instead, which it sets to orange. The first and the last colour, white and black, change places.</param>
    private static byte[] Rom(bool second, bool colour = false, Action<Code>? also = null)
    {
        var rom = new byte[second ? 256 << 10 : 128 << 10];
        var start = second ? 0x40802000u : 0x00402000u;
        BinaryPrimitives.WriteUInt32BigEndian(rom, second ? 0x9779D2C4 : 0x4D1EEAE1);
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(4), start);
        var via = second ? 0x50F00000u : 0x00EFE1FE;
        uint Reg(int n) => via + (uint)n * 0x200;
        var (screen, line, scc, extension) = second ? (0xF9900000u, 80u, 0x50F04000u, 0x50F0C000u) : (0x003FA700u, 64u, 0x00BFFFF9u, 0x00F40000u);
        const uint block = 0x4000, piece = 0x5000, key = 0x5200;

        var c = new Code(start);
        c.W(0x46FC, 0x2700).W(0x4FF9).L(0x8000);
        c.SetB(0x40, Reg(15)).SetB(0x50, Reg(3)); // The memory takes the place of the ROM.
        c.SetB(9, scc).SetB(8, scc); // Only from then on the mouse is moved.
        c.SetL(0, key).SetL(0x00640064, 0x828);
        // White everywhere, then black below.
        c.W(0x207C).L(screen).W(0x7000).W(0x323C, (ushort)(line * 80 - 1));
        var fill = c.Here; c.W(0x20C0).W(0x51C9, (ushort)((fill - c.Here - 1) * 2));
        c.W(0x70FF).W(0x323C, 999);
        fill = c.Here; c.W(0x20C0).W(0x51C9, (ushort)((fill - c.Here - 1) * 2));
        if (colour)
        {
            const uint about = 0x4100, more = 0x4200, table = 0x4300;
            void Tell(ushort code) => c.SetL(0x5B170003, block).SetL(6u << 16, block + 4).SetL(about, block + 8).SetW(code, about + 0x1A).SetL(more, about + 0x1C).SetL(block, extension);
            c.SetL(129u << 16, more).SetL(0, more + 4); Tell(2);
            c.SetL(table, more).SetL(0x00070000, more + 4).SetL(0x0000FFFF, table).SetL(0x80000000, table + 4); Tell(3);
            c.SetL(0, more + 4).SetL(0, table).SetL(0, table + 4); Tell(3);
            c.SetL(0x00FF0000, more + 4).SetL(0x0000FFFF, table).SetL(0xFFFFFFFF, table + 4); Tell(3);
            c.W(0x207C).L(screen).W(0x203C).L(0x07070707).W(0x323C, 38399);
            fill = c.Here; c.W(0x20C0).W(0x51C9, (ushort)((fill - c.Here - 1) * 2));
            fill = c.Here; c.SetL(0x070000FF, screen).Branch(0, fill);
        }
        void Disk(ushort order, uint from, uint buffer)
        {
            c.SetL(0x5B170001, block).SetL((uint)order << 16, block + 4).SetL(from, block + 8).SetL(512, block + 12).SetL(buffer, block + 16).SetL(0, block + 20);
            c.SetL(block, extension);
        }
        for (var i = 0; i < 2; i++) Disk(10, 0, piece); // The disks that were put in.
        Disk(2, 0, piece); Disk(2, 512, key);
        also?.Invoke(c);
        var loop = c.Here;
        c.CopyL(0x828, screen).CopyB(Reg(0), screen + 4).CopyL(key, screen + line * 2);
        for (uint i = 0; i < 8; i++) c.CopyL(piece + 4 * i, screen + line * 4 + 4 * i);
        if (!second)
        {
            // Asks the keyboard, and waits for its answer.
            c.SetB(0x18, Reg(11)).SetB(0, Reg(10)).SetB(0x1C, Reg(11)).SetB(0x10, Reg(10)).Wait(2, Reg(13)).SetB(0x0C, Reg(11)).CopyB(Reg(10), 0x5400).Wait(2, Reg(13)).CopyB(Reg(10), 0x5400);
            c.W(0x0C39, 0x7B).L(0x5400);
            c.Skip(7, () => { c.CopyB(0x5400, key); Disk(3, 512, key); });
        }
        c.Branch(0, loop);
        c.Bytes.CopyTo(rom, 0x2000);
        return rom;
    }

    /// <summary>An empty disk, as far as it is looked at here.</summary>
    internal static byte[] Disk(string name, int size = 800 << 10, bool starts = true, bool first = false)
    {
        var all = new byte[size];
        if (starts) "LK"u8.CopyTo(all);
        Encoding.ASCII.GetBytes(name).CopyTo(all, 16);
        (all[1024], all[1025]) = first ? ((byte)0xD2, (byte)0xD7) : ((byte)'B', (byte)'D');
        all[1024 + 36] = (byte)name.Length;
        Encoding.ASCII.GetBytes(name).CopyTo(all, 1024 + 37);
        if (starts && !first) all[1024 + 0x5F] = 5;
        return all;
    }
    private string Put(string name, byte[] bytes) { var to = Path.Combine(Games, name); Directory.CreateDirectory(Path.GetDirectoryName(to)!); File.WriteAllBytes(to, bytes); return to; }
    private string Zip(string name, params (string Name, byte[] Bytes)[] files)
    {
        using var z = ZipFile.Open(Path.Combine(Games, name), ZipArchiveMode.Create);
        foreach (var (n, b) in files) { using var s = z.CreateEntry(n).Open(); s.Write(b); }
        return Path.Combine(Games, name);
    }

    [Fact]
    public async Task DisksOfAMacAreFoundInEveryWrapping()
    {
        Put("Dark Hall (1987) Disk 1.dsk", Disk("Dark Hall"));
        Put("Dark Hall (1987) Disk 2.dsk", Disk("Dark Hall 2", starts: false));
        // Disk Copy puts a head before it.
        var head = new byte[84];
        (head[0], head[0x52]) = (4, 1);
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(0x40), 400 << 10);
        Put("First.image", [.. head, .. Disk("First", 400 << 10, first: true)]);
        // A hard disk says what is where on it.
        var hard = new byte[64 << 10];
        "ER"u8.CopyTo(hard);
        foreach (var (i, kind, from, size) in new[] { (1, "Apple_partition_map", 1, 63), (2, "Apple_HFS", 80, 40) })
        {
            "PM"u8.CopyTo(hard.AsSpan(i * 512));
            (hard[i * 512 + 7], hard[i * 512 + 11], hard[i * 512 + 15]) = (2, (byte)from, (byte)size);
            Encoding.ASCII.GetBytes(kind).CopyTo(hard, i * 512 + 48);
        }
        Disk("Big", 20 << 10).CopyTo(hard, 80 * 512);
        Put("Big One.hda", hard);
        Zip("Packed Up.zip", ("readme.txt", "hello"u8.ToArray()), ("game.img", Disk("Packed")));
        Put("Something.img", new byte[1 << 20]);
        Put("MACPLUS.ROM", Rom(false));
        Put("other name", Rom(true));

        var l = await Look();
        Assert.Equal(["Big One", "Dark Hall", "First", "Packed Up"], l.Games.Select(g => g.Title).Order());
        Assert.All(l.Games, g => Assert.Equal(Mac.Id, g.Console.Id));
        Assert.Equal(2, l.Games.Single(g => g.Title == "Dark Hall").Discs.Count);
        Assert.Equal([Mac.Plus, Mac.Second], l.Programs.Keys.Order());
        Assert.Equal(new("First", true, true, 400 << 10), Mac.Look(Path.Combine(Games, "First.image")));
        Assert.Equal(new("Big", true, false, 20 << 10), Mac.Look(Path.Combine(Games, "Big One.hda")));
        Assert.Equal("Packed", Packed.Volume(Packed.At(Path.Combine(Games, "Packed Up.zip"), "game.img"))!.Name);
        Assert.Empty(_log);
        // What was written down is the same again.
        Assert.Equal(l.Games.Select(g => (g.Id, g.Title)), (await Look()).Games.Select(g => (g.Id, g.Title)));
    }

    [Fact]
    public async Task ADosGameWithFloppiesStaysOne()
    {
        Zip("Quest.zip", ("QUEST.COM", DosTests.Program()), ("DISK1.IMG", new byte[360 << 10]));
        Put("Other Quest\\OTHER.COM", [.. DosTests.Program(), 1]);
        Put("Other Quest\\DISK1.IMG", new byte[360 << 10]);
        Assert.Equal(["dos", "dos"], (await Look()).Games.Select(g => g.Console.Id));
    }

    [Fact]
    public async Task TheRightMacStartsFromTheRightDisk()
    {
        var alone = Put("Alone (1990).dsk", Disk("Alone", 1440 << 10, starts: false));
        Put("Whole (1986).dsk", Disk("Whole"));
        Put("Late.dsk", Disk("Late", 1440 << 10, starts: false));
        var all = (await Look()).Games;
        Mac.Setup? Plan(string title, GameSettings? s = null, bool plus = true, bool second = true) => all.Single(g => g.Title == title) is var g ? Mac.Decide(g, s ?? new(), [g.Path], all.Where(o => o.Title != "Whole" || title == "Whole"), plus, second) : null;
        Assert.Null(Plan("Alone"));
        var system = Put("System 7.0.dsk", Disk("System Startup", 1440 << 10));
        var small = Put("System 6.dsk", Disk("System Tools"));
        Zip("Mac OS 7.5.zip", ("disk.img", Disk("Mac OS", 4 << 20)));
        all = (await Look()).Games;
        var plan = Plan("Alone")!;
        Assert.Equal((true, "minivmac_ii_libretro.dll", "Mac OS 7.5"), (plan.Second, plan.Library, plan.Packed!.Title));
        File.Delete(Path.Combine(Games, "Mac OS 7.5.zip"));
        plan = Plan("Alone")!;
        Assert.Equal((true, null), (plan.Second, plan.Packed));
        Assert.Equal([system, alone], plan.Disks);
        Assert.Equal([small, alone], Plan("Alone", new() { System = all.Single(g => g.Path == small).Id })!.Disks);
        Assert.False(Plan("Alone", new() { Machine = "plus" })!.Second);
        Assert.False(Plan("Alone", second: false)!.Second);
        Assert.True(Plan("Late")!.Second);
        // One on a floppy disk whose year nobody knows, without a system, could be in colour.
        Assert.True(Mac.Later(new Game("1", "Slime.dsk", null, 1, 1) { Title = "Slime" }, new("Slime", false, false, 800 << 10)));
        Assert.False(Mac.Later(new Game("1", "Slime.dsk", null, 1, 1) { Title = "Slime" }, new("Slime", true, false, 800 << 10)));
        // Its own system comes first, and a game of that time belongs on the first Mac.
        plan = Plan("Whole")!;
        Assert.False(plan.Second);
        Assert.Single(plan.Disks);
        Assert.True(Plan("Whole", plus: false)!.Second);
    }

    [Theory]
    [InlineData("Quest", 800, null, "0")]
    [InlineData("Quest", 1440, null, "1")]
    [InlineData("Quest (1986)", 1440, null, "0")]
    [InlineData("Quest (1991)", 1440, null, "1")]
    [InlineData("Quest (1994)", 1440, null, "2")]
    [InlineData("Quest (1995)", 1440, null, "3")]
    [InlineData("Quest (1995)", 1440, "0", "0")]
    [InlineData("Quest (1986)", 800, "4", "4")]
    public void TheSpeedFitsTheYear(string name, int size, string? chosen, string speed) =>
        Assert.Equal(speed, Mac.Options(new Game("1", name + ".dsk", null, 1, size << 10) { Title = Game.Split(name).Title, Tags = Game.Split(name).Tags }, new() { Speed = chosen })["mac_speed"]);

    // ---- The programs on a disk ----

    /// <summary>A disk with folders and the list of its files, which is in two pieces.</summary>
    private static byte[] Files(string name, params (uint In, string Name, string? Kind, uint Id)[] files)
    {
        var all = Disk(name, starts: false);
        void Short(int at, int v) => BinaryPrimitives.WriteUInt16BigEndian(all.AsSpan(at), (ushort)v);
        void Long(int at, uint v) => BinaryPrimitives.WriteUInt32BigEndian(all.AsSpan(at), v);
        Long(1024 + 2, 0xA1B2C3D4); Long(1024 + 20, 1024); Short(1024 + 28, 6);
        Short(1024 + 150, 4); Short(1024 + 152, 1); Short(1024 + 154, 9); Short(1024 + 156, 2);
        int Node(int n) => n < 2 ? 3072 + 4096 + n * 512 : 3072 + 9216 + (n - 2) * 512;
        Long(Node(0) + 24, 1); // The first one with files. Two in each.
        for (var n = 0; n < files.Length; n += 2)
        {
            var (node, r) = (Node(1 + n / 2), 14);
            Long(node, n + 2 < files.Length ? (uint)(2 + n / 2) : 0);
            all[node + 8] = 0xFF;
            Short(node + 10, Math.Min(2, files.Length - n));
            for (var i = 0; i < 2 && n + i < files.Length; i++)
            {
                var (parent, title, kind, id) = files[n + i];
                Short(node + 510 - i * 2, r);
                all[node + r] = (byte)(6 + title.Length); Long(node + r + 2, parent); all[node + r + 6] = (byte)title.Length;
                Encoding.Latin1.GetBytes(title).CopyTo(all, node + r + 7);
                var d = node + r + (all[node + r] + 2 & ~1);
                if (kind is null) { all[d] = 1; Long(d + 6, id); r = d - node + 70; }
                else { all[d] = 2; Encoding.ASCII.GetBytes(kind).CopyTo(all, d + 4); Long(d + 36, id); r = d - node + 102; }
                Short(node + 508 - i * 2, r);
            }
        }
        return all;
    }

    [Fact]
    public async Task TheGameOnADiskIsFound()
    {
        var disk = Files("Bolo", (2, "Read Me", "APPLttxt", 5000), (2, "System Folder", null, 20), (20, "Finder", "FNDRMACS", 9000), (20, "Bolo Helper", "APPLBOLO", 9000),
            (2, "Extras", null, 21), (21, "Bolo Setup", "APPLBSET", 700), (2, "Bolo 0.99.7", "APPLBOLO", 300), (2, "Scores", "TEXTttxt", 10));
        Put("Bolo.dsk", disk);
        Put("System 7.dsk", Disk("System Startup", 1440 << 10));
        var games = (await Look()).Games;
        var (game, system) = (games.Single(g => g.Title == "Bolo"), games.Single(g => g.Title.StartsWith("System")));
        Assert.Equal(["Bolo 0.99.7", "Extras:Bolo Setup"], Mac.Programs(game).Select(a => a.Path));
        var plan = Mac.Decide(game, new(), [game.Path], games, false, true)!;
        var app = plan.Opens(game, new())!;
        Assert.Equal(("Bolo 0.99.7", 2u, 0xA1B2C3D4u, "BOLO"), (app.Title, app.Folder, app.Made, app.Kind));
        Assert.Equal("Bolo Setup", plan.Opens(game, new() { Program = "Extras:Bolo Setup" })!.Title);
        Assert.Equal("Bolo 0.99.7", plan.Opens(game, new() { Program = "Gone" })!.Title);
        Assert.Null(plan.Opens(game, new() { Program = MacApps.Desktop }));
        // Whoever starts the disk with the system wants to see the desktop.
        Assert.Null(Mac.Decide(system, new(), [system.Path], games, false, true)!.Opens(system, new()));
        Assert.Equal("0000" + "A1B2C3D4" + "04" + "426F6C6F" + new string('0', 46) + "0000" + "00000002" + "0B" + Convert.ToHexString("Bolo 0.99.7"u8), MacApps.Wish(app, 0));
        Assert.StartsWith("0001", Mac.Options(game, new(), Data, true, app with { Kind = "GLID" })["mac_open"]);
        Assert.StartsWith("0000", Mac.Options(game, new(), Data, false, app with { Kind = "GLID" })["mac_open"]);
    }

    [Theory]
    [InlineData("Glider 4", "Glider 4.06", "Glider 4.06", "Room Editor 1.04", "Improved Art")]
    [InlineData("Solitaire", "Klondike", "Klondike", "Register Klondike")]
    [InlineData("Whole Drive", null, "Klondike", "Bolo", "Missile")]
    [InlineData("Klondike 2", "Klondike", "Bolo", "Klondike", "Missile")]
    [InlineData("Nothing", null)]
    public void ADiskWithManyProgramsShowsTheDesktop(string title, string? opens, params string[] programs) =>
        Assert.Equal(opens, MacApps.Likely(MacApps.Sort(programs.Select(p => new MacApps.App(p, 2, [], 1, "    ")), title), title)?.Title);

    [Fact]
    public void ABrokenDiskHasNoPrograms()
    {
        var disk = Files("Bolo", (2, "Bolo", "APPLBOLO", 300), (2, "More", "APPLMORE", 300), (2, "Third", "APPLTHRD", 300));
        var (chance, most) = (new Random(5), 0);
        for (var i = 0; i < 300; i++)
        {
            var bad = disk.ToArray();
            for (var n = 0; n < 40; n++) bad[chance.Next(1024, 14000)] = (byte)chance.Next(256);
            most = Math.Max(most, MacApps.On(new MemoryStream(bad)).Count);
            _ = MacApps.On(new MemoryStream(disk[..chance.Next(14000)]));
        }
        Assert.InRange(most, 1, 400);
    }

    /// <summary>Of many games only the name and the box are known, and then the file may say the year.</summary>
    [Theory, InlineData("MacWars (1994).dsk", "2", true), InlineData("MacWars (1986).dsk", "0", false), InlineData("Solarian II.dsk", "0", true)]
    public void TheFileMaySayTheYearOfAKnownGame(string file, string speed, bool later)
    {
        var g = Game.Of(file, null, 1, 2000 << 10, null, null, GameSystem.Of(Mac.Id));
        Assert.NotNull(g.Fact);
        Assert.Equal((speed, later), (Mac.Options(g, new())["mac_speed"], Mac.Later(g, null)));
    }

    // ---- With the emulators ----

    /// <summary>A disk whose system can't be told to open a game starts as it is.</summary>
    [Theory, InlineData(false), InlineData(true)]
    public void AnUnknownSystemStartsAnyway(bool second)
    {
        var disk = Path.Combine(_folder, "Any.dsk");
        File.WriteAllBytes(disk, Disk("Hello Mac"));
        var core = Start(second, Path.Combine(_folder, "saves"), disk, open: MacApps.Wish(new("Game", 2, "Game"u8.ToArray(), 1, "GAME") { Disk = "Any"u8.ToArray() }, 0));
        try
        {
            Run(core, 30);
            Assert.Equal(Encoding.ASCII.GetBytes("Hell"), BitConverter.GetBytes(BinaryPrimitives.ReverseEndianness(Read(4, 128))));
            Assert.False(core.Ended);
        }
        finally { core.Close(); }
    }

    /// <summary>The chip for numbers can write them with decimal digits, and read them again.</summary>
    [Theory]
    [InlineData(410.0, 0, 0x00020004, 0x10000000, 0x00000000, 410.0)]
    [InlineData(-0.001234, 17, 0xC0030001u, 0x23400000, 0x00000001, -0.001234)]
    [InlineData(1234.5678, -2, 0x00030001, 0x23457000, 0x00000000, 1234.57)]
    [InlineData(999.96, -1, 0x00030001, 0x00000000, 0x00000000, 1000.0)]
    [InlineData(2.5, 1, 0x00000002, 0x00000000, 0x00000000, 2.0)]
    [InlineData(1e300, 17, 0x03000001, 0x00000000, 0x00000001, 1e300)]
    [InlineData(1.7976931348623157e308, 17, 0x03080001, 0x79769313, 0x48623157, 1.7976931348623157e308)]
    [InlineData(0.0, 5, 0x00000000, 0x00000000, 0x00000000, 0.0)]
    public void TheLaterMacWritesDecimalNumbers(double number, int digits, uint first, uint second, uint third, double again)
    {
        const uint at = 0x5000;
        var disk = Path.Combine(_folder, "Any.dsk");
        File.WriteAllBytes(disk, Disk("Any"));
        var bits = BitConverter.DoubleToUInt64Bits(number);
        var core = Start(true, Path.Combine(_folder, "saves"), disk, also: x => x.SetL((uint)(bits >> 32), at + 24).SetL((uint)bits, at + 28)
            .W(0xF239, 0x5400).L(at + 24).W(0xF239, (ushort)(0x6C00 | digits & 0x7F)).L(at) // FMOVE.D to FP0, and FMOVE.P from it.
            .W(0xF239, 0x4C80).L(at).W(0xF239, 0x7480).L(at + 12) // FMOVE.P to FP1, and FMOVE.D from it.
            .W(0x7200).W(0x123C, (ushort)(digits & 0x7F)).W(0xF239, 0x7C10).L(at + 20 + 0x100)); // The digits in D1.
        try
        {
            Run(core, 60);
            Assert.Empty(_log);
            Assert.Equal((first, second, third), (Read(4), Read(4, 32), Read(4, 64)));
            Assert.Equal(again, BitConverter.UInt64BitsToDouble((ulong)Read(4, 96) << 32 | Read(4, 128)));
        }
        finally { core.Close(); }
    }

    private int _wide;
    private uint[] _top = [];
    /// <summary>32 points of a line, as the number they are in the memory of the Mac.</summary>
    private uint Read(int line, int from = 0) { uint v = 0; for (var i = 0; i < 32; i++) v = v << 1 | (_top[line * _wide + from + i] == 0 ? 1u : 0); return v; }
    private (int X, int Y) Pointer => ((short)Read(0), (short)(Read(0) >> 16));
    private bool Down => (Read(0, 32) >> 24 & 8) == 0;

    [Fact]
    public void TheLaterMacHasColours()
    {
        var disk = Path.Combine(_folder, "Any.dsk");
        File.WriteAllBytes(disk, Disk("Any"));
        var core = Start(true, Path.Combine(_folder, "saves"), disk, colour: true);
        try
        {
            Run(core, 60);
            Assert.Equal((0xFF8000u, 0xFF8000u), (_top[0], _top[153599])); // That is how far it filled it.
            Assert.Equal((0u, 0xFFFFFFu), (_top[1], _top[3])); // Solarian II makes its black sky like that. Mini vMac left the two as they were.
        }
        finally { core.Close(); }
    }

    private Core Start(bool second, string saves, string disk, bool colour = false, Action<Code>? also = null, string? open = null)
    {
        Directory.CreateDirectory(Path.Combine(Data, "console", "mac"));
        File.WriteAllBytes(Path.Combine(Data, "console", "mac", second ? "macii.rom" : "macplus.rom"), Rom(second, colour, also));
        Directory.CreateDirectory(saves);
        var options = Mac.Options(new Game("1", disk, null, 1, 1), new(), Data, second);
        if (open is not null) options["mac_open"] = open;
        var core = Core.Load(Path.Combine(AppContext.BaseDirectory, second ? "minivmac_ii_libretro.dll" : "minivmac_plus_libretro.dll"), Mac.List(saves, [disk]), saves, Data, options, Device.Controller, Device.Controller);
        Assert.NotNull(core);
        Core.OnTrouble = _log.Add;
        core.OnPicture = (data, w, h, pitch) =>
        {
            _wide = w;
            var all = new int[w * h];
            for (var y = 0; y < h; y++) System.Runtime.InteropServices.Marshal.Copy(data + y * pitch, all, y * w, w);
            _top = [.. all.Select(p => (uint)p & 0xFFFFFF)];
        };
        return core;
    }
    private static void Run(Core c, int pictures) { for (var i = 0; i < pictures; i++) c.Run(); }

    [Theory, InlineData(false), InlineData(true)]
    public void TheMacStartsReadsItsDiskAndFollowsTheMouse(bool second)
    {
        var disk = Path.Combine(_folder, "Größe.dsk");
        File.WriteAllBytes(disk, Disk("Hello Mac"));
        var core = Start(second, Path.Combine(_folder, "saves"), disk);
        try
        {
            Run(core, 30);
            Assert.Empty(_log);
            Assert.Equal((second ? 640 : 512, 60.147, 22255), (_wide, Math.Round(core.Fps, 3), core.SampleRate));
            Assert.Equal(Encoding.ASCII.GetBytes("Hell"), BitConverter.GetBytes(BinaryPrimitives.ReverseEndianness(Read(4, 128))));
            if (second) return; // There the mouse is asked for in another way, which takes more than this ROM.
            Assert.Equal((100, 100), Pointer);
            core.MouseMove = (30, -20, false, false);
            Run(core, 20);
            Assert.Equal((130, 80), Pointer);
            Assert.False(Down);
            core.MouseMove = (0, 0, true, false);
            Run(core, 20);
            Assert.True(Down);
            core.MouseMove = default;
            Run(core, 20);
            Assert.False(Down);
            // The stick of a controller, and its lowest button.
            core.Sticks[0] = (1, 0, 0, 0);
            Run(core, 20);
            core.Sticks[0] = default;
            Run(core, 20);
            Assert.InRange(Pointer.X, 250, 300);
            Assert.Equal(80, Pointer.Y);
            core.Held[0] = 1 << (int)Button.B;
            Run(core, 20);
            Assert.True(Down);
            core.Held[0] = 0;
            // The arrows of a remote: a short press goes a little way.
            Run(core, 20);
            var x = Pointer.X;
            core.Type(Mac.Of(VibeCast.Nav.Left, new())!.Value, true);
            Run(core, 8);
            core.Type(Mac.Of(VibeCast.Nav.Left, new())!.Value, false);
            Run(core, 20);
            Assert.InRange(Pointer.X, x - 20, x - 6);
            // Held until it is pressed again.
            var hold = Mac.Of(VibeCast.Nav.PlayPause, new())!.Value;
            foreach (var down in new[] { true, false }) { core.Type(hold, true); Run(core, 10); core.Type(hold, false); Run(core, 20); Assert.Equal(down, Down); }
        }
        finally { core.Close(); }
    }

    [Fact]
    public void KeysAreHeardAndWhatIsWrittenOnTheDiskStays()
    {
        var disk = Path.Combine(_folder, "Notes.dsk");
        File.WriteAllBytes(disk, Disk("Notes"));
        var before = File.ReadAllBytes(disk);
        var saves = Path.Combine(_folder, "saves");
        var core = Start(false, saves, disk);
        byte[] state;
        void Press(char c) { core.Type(c, true); Run(core, 30); }
        uint Key() => Read(2) >> 24;
        try
        {
            Run(core, 60);
            Assert.Equal(0u, Key());
            Press('g');
            Assert.Equal(5u << 1 | 1, Key() | 1); // The number of that key, and that it went down.
            state = core.Save();
            say.WriteLine($"{state.Length} bytes");
            Assert.NotEmpty(state);
            core.Type('g', false);
            Run(core, 30);
            Press('n');
            Assert.Equal(0x2Du, Key() >> 1 & 0x3F);
            core.Type('n', false);
            Run(core, 30);
            Assert.True(core.Restore(state));
            Run(core, 2);
            Assert.Equal(5u, Key() >> 1 & 0x3F);
            Run(core, 100);
        }
        finally { core.Close(); }
        Assert.Equal(before, File.ReadAllBytes(disk));
        Assert.True(File.Exists(Path.Combine(saves, "disks.mac")));
        core = Start(false, saves, disk);
        try
        {
            Run(core, 60);
            Assert.Equal(5u, Key() >> 1 & 0x3F);
            // A moment of the last time still fits.
            Assert.True(core.Restore(state));
            core.Reset();
            Run(core, 60);
            Assert.False(core.Ended);
        }
        finally { core.Close(); }
        Assert.Empty(_log);
    }
}
