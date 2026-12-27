using System.IO;
using System.IO.Compression;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace VibeCast.Retro.Tests;

/// <summary>Games for DOS, with a program of our own that is put together here byte by byte.</summary>
[Collection("One emulator at a time")]
public sealed class DosTests(ITestOutputHelper say) : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("retro dos ü ").FullName;
    private readonly List<string> _log = [];
    public void Dispose() => Directory.Delete(_folder, true);
    private string Games => Directory.CreateDirectory(Path.Combine(_folder, "games")).FullName;
    private string Data => Directory.CreateDirectory(Path.Combine(_folder, "data")).FullName;
    private async Task<Library> Look() { var l = new Library(Data, _log.Add); await l.Look(Games); return l; }

    /// <summary>Fills the screen with the number of the key that is pressed, and writes it into SAVE.DAT. Esc ends it.</summary>
    internal static byte[] Program()
    {
        const int at = 0x100, loop = 0x0A;
        byte[] code =
        [
            0xB8, 0x13, 0x00, 0xCD, 0x10, 0xB8, 0x00, 0xA0, 0x8E, 0xC0,       // 320 by 200 points
            0xB4, 0x00, 0xCD, 0x16, 0x3C, 0x1B, 0x74, 0, 0xA2, 0, 0,          // a key; Esc goes to the end
            0x31, 0xFF, 0xB9, 0x00, 0xFA, 0xF3, 0xAA,                         // all points in that colour
            0xB4, 0x3C, 0x31, 0xC9, 0xBA, 0, 0, 0xCD, 0x21, 0x89, 0xC3,       // a new file
            0xB4, 0x40, 0xB9, 0x01, 0x00, 0xBA, 0, 0, 0xCD, 0x21, 0xB4, 0x3E, 0xCD, 0x21, 0xEB, 0,
            0xB8, 0x03, 0x00, 0xCD, 0x10, 0xC3,
        ];
        var (end, name) = (code.Length - 6, at + code.Length);
        var key = name + 9;
        code[17] = (byte)(end - 18);
        (code[19], code[20]) = ((byte)key, (byte)(key >> 8));
        (code[33], code[34]) = ((byte)name, (byte)(name >> 8));
        (code[45], code[46]) = ((byte)key, (byte)(key >> 8));
        code[end - 1] = (byte)(loop - end);
        return [.. code, .. "SAVE.DAT\0"u8, 0];
    }

    private static byte[] Exe(string kind)
    {
        var all = new byte[600];
        (all[0], all[1]) = ((byte)'M', (byte)'Z');
        BitConverter.GetBytes(0x80).CopyTo(all, 0x3C);
        Encoding.ASCII.GetBytes(kind).CopyTo(all, 0x80);
        return all;
    }

    private string Folder(string name, params (string Name, byte[] Bytes)[] files)
    {
        foreach (var (n, b) in files) { var to = Path.Combine(Games, name, n); Directory.CreateDirectory(Path.GetDirectoryName(to)!); File.WriteAllBytes(to, b); }
        return Path.Combine(Games, name);
    }
    private string Zip(string name, params (string Name, byte[] Bytes)[] files)
    {
        using var z = ZipFile.Open(Path.Combine(Games, name), ZipArchiveMode.Create);
        foreach (var (n, b) in files) { using var s = z.CreateEntry(n).Open(); s.Write(b); }
        return Path.Combine(Games, name);
    }

    [Fact]
    public async Task AFolderAndAZipAreTheSameGame()
    {
        (string, byte[])[] files = [("SETUP.EXE", Exe("")), ("BALL.COM", Program()), ("README.MD", new byte[9000]), ("DATA.BIN", new byte[20000])];
        var folder = Folder("Bouncing Ball (1991)", files);
        var g = Assert.Single((await Look()).Games);
        Assert.Equal(("dos", "Bouncing Ball", folder), (g.Console.Id, g.Title, g.Path));
        Assert.Equal(["BALL.COM", "SETUP.EXE"], g.Programs);
        Assert.Equal(1991, Dos.Year(g));
        Assert.True(g.Stays);
        // From what was written down.
        Assert.Equal((g.Id, 2), (Assert.Single((await Look()).Games) is var again ? (again.Id, again.Programs.Count) : default));

        Zip("Ball.zip", [.. files.Select(f => ("BALL/" + f.Item1, f.Item2))]);
        Directory.Delete(folder, true);
        var z = Assert.Single((await Look()).Games);
        Assert.Equal((g.Id, false), (z.Id, z.Stays));
        Assert.Equal(@"BALL\BALL.COM", z.Programs[0]);
        Assert.Empty(_log);
    }

    [Fact]
    public async Task WhatIsNoGameForDosIsNone()
    {
        Folder("For Windows", ("game.exe", Exe("PE\0\0")), ("run.bat", "game.exe"u8.ToArray()));
        Folder("Old Windows", ("game.exe", Exe("NE")));
        Folder("Cartridges", ("patch.exe", Exe("")), ("Game.sfc", new byte[0x8000]));
        Zip("Windows.zip", ("game.exe", Exe("PE\0\0")));
        File.WriteAllBytes(Path.Combine(Games, "LOOSE.EXE"), Exe(""));
        Assert.DoesNotContain((await Look()).Games, g => g.Console.Id == "dos");
    }

    [Fact]
    public async Task TheFolderOfTheGameIsTheOneNearestToTheTop()
    {
        Folder("Adventures", ("Cave/CAVE.EXE", Exe("")), ("Cave/TOOLS/EDIT.COM", Program()), ("Hill/HILL.EXE", [.. Exe(""), 1]));
        Assert.Equal(["Cave", "Hill"], (await Look()).Games.Select(g => Path.GetFileName(g.Path)).Order());
        // One alone in there is still not called after the shelf it is on, unless that is the game's own.
        Folder("Shelf", ("Keep/KEEP.EXE", [.. Exe(""), 2]));
        Folder("Tower (1990)", ("TW/TOWER.EXE", [.. Exe(""), 3]));
        Assert.Equal(["Cave", "Hill", "Keep", "Tower (1990)"], (await Look()).Games.Select(g => Path.GetFileName(g.Path)).Order());
    }

    [Fact]
    public async Task AFolderWithANameThatDosCantHaveIsLeftOut()
    {
        Zip("Legend.zip", ("Legend of a Cave/CAVE.COM", Program()), ("Legend of a Cave/DATA/A.DAT", [1]));
        var g = Assert.Single((await Look()).Games);
        var core = Start(g, out var saves);
        try { Run(core, 400); Press(core, 'b'); Run(core, 60); Assert.NotEqual(0u, _middle); }
        finally { core.Close(); }
        var kept = Directory.GetFiles(saves, "*", SearchOption.AllDirectories).Where(f => f.EndsWith(".zip")).SelectMany(f => { using var z = ZipFile.OpenRead(f); return z.Entries.Select(e => e.FullName).ToList(); });
        Assert.Contains("SAVE.DAT", kept);
    }

    [Theory, InlineData("The Secret of Monkey Island", "Secret of Monkey Island, The", true), InlineData("Doom II", "Doom 2", true), InlineData("Doom", "Doom 2", false)]
    public void NamesAreComparedWithoutWhatDiffers(string one, string two, bool same) => Assert.Equal(same, Dos.Plain(Game.Split(one).Title) == Dos.Plain(Game.Split(two).Title));

    private Core Start(Game g, out string saves, GameSettings? s = null)
    {
        var (rom, folder) = new Saves(Data, g).Prepare(g, Data, null, s);
        saves = folder;
        var core = Core.Load(Path.Combine(AppContext.BaseDirectory, g.Console.Library), rom, folder, Data, Fit.Options(g, s ?? new()), Device.Controller, Device.Controller)!;
        Assert.NotNull(core);
        core.OnPicture = (data, w, h, pitch) => { _size = (w, h); _middle = (uint)System.Runtime.InteropServices.Marshal.ReadInt32(data + h / 2 * pitch + w / 2 * 4) & 0xFFFFFF; };
        return core;
    }
    private (int W, int H) _size;
    private uint _middle;
    private static void Run(Core c, int pictures) { for (var i = 0; i < pictures && !c.Ended; i++) { c.Run(); Thread.Sleep(2); } }
    private static void Press(Core c, uint key) { c.Type(key, true); Run(c, 8); c.Type(key, false); Run(c, 8); }

    [Theory, InlineData(false), InlineData(true)]
    public async Task AGameHearsKeysSavesAndGoesOnTheNextDay(bool zip)
    {
        (string, byte[])[] files = [("BALL.COM", Program()), ("SETUP.EXE", Exe(""))];
        var place = zip ? Zip("Ball ゲーム (1991).zip", files) : Folder("Ball ゲーム (1991)", files);
        var g = Assert.Single((await Look()).Games);
        var core = Start(g, out var saves);
        byte[] state;
        uint colour;
        try
        {
            Run(core, 400);
            say.WriteLine($"{_size} {core.Fps:0.00} {core.Aspect:0.000} {core.SampleRate}");
            Press(core, 'c');
            Assert.NotEqual(0u, colour = _middle);
            state = core.Save();
            say.WriteLine($"{colour:x6}, {state.Length} bytes");
            Press(core, 'n');
            Assert.NotEqual(colour, _middle);
            Assert.True(core.Restore(state));
            Run(core, 10);
            Assert.Equal(colour, _middle);
            Press(core, 'n');
        }
        finally { core.Close(); }
        // What it wrote is with the saves, and nothing in the game changed.
        using (var written = ZipFile.OpenRead(Path.Combine(saves, "game.pure.zip")))
        using (var s = written.Entries.Single(e => e.Name.Equals("SAVE.DAT", StringComparison.OrdinalIgnoreCase)).Open()) Assert.Equal('n', s.ReadByte());
        if (!zip) Assert.Equal(2, Directory.GetFiles(place).Length);

        core = Start(g, out _);
        try
        {
            var there = false;
            var tries = 0;
            for (; tries < 2000 && !(there = core.Restore(state)); tries++) core.Run();
            say.WriteLine($"there after {tries}");
            Assert.True(there);
            Run(core, 10);
            Assert.Equal(colour, _middle);
            // At its end the list of programs comes, and nothing breaks.
            Press(core, DosKeys.Escape);
            Run(core, 100);
            Assert.False(core.Ended);
        }
        finally { core.Close(); }
    }

    [Theory, InlineData("Duke Nukem 3D - Atomic Edition", "run.bat", null, "2.0"), InlineData("Duke", "Duke3D\\DUKE3D.EXE", "gm", "2.0"), InlineData("Duke Nukem 3D", "run.bat", "sbpro", "1.2"), InlineData("Duke Nukem II", "NUKEM2.EXE", null, "1.0")]
    public void TheMusicOfDukeNukem3DIsHeardOverItsShots(string name, string program, string? card, string loud)
    {
        var g = Game.Of(name + ".zip", null, 1, 1, null, null, GameSystem.Of(Dos.Id), name) with { Programs = [program] };
        Assert.Equal(loud, Fit.Options(g, new() { Card = card })["dosbox_pure_volume_adlib"]);
        // It freezes or ends with the others, so they aren't offered.
        Assert.Equal(loud == "1.0", SoundCard.Works(g, "gus"));
        Assert.True(SoundCard.Works(g, "sb") && SoundCard.Works(g, "gm"));
    }

    /// <summary>The 7th Guest draws each picture of its videos where it is seen. Only finished ones are shown then, but in no other game, which could count on it.</summary>
    [Theory, InlineData("7th Guest, The (1993)", true), InlineData("Slow Painter (1993)", false)]
    public async Task ThePicturesOfTheSeventhGuestAreShownWhenTheyAreDone(string name, bool whole)
    {
        byte[] code =
        [
            0xB8, 0x02, 0x4F, 0xBB, 0x01, 0x01, 0xCD, 0x10, 0x31, 0xC0, 0x8E, 0xD8, 0xB8, 0x00, 0xA0, 0x8E, 0xC0, 0xB2, 0x01, // 640 by 480 points in 256 colours
            0x80, 0xF2, 0x05, 0x88, 0xD0, 0x31, 0xFF, 0xB9, 0x00, 0xFA, 0xAA, 0x90, 0x90, 0x90, 0x90, 0xE2, 0xF9,             // the upper 100 lines in another colour, slowly
            0xA1, 0x6C, 0x04, 0x3B, 0x06, 0x6C, 0x04, 0x74, 0xFA, 0xEB, 0xE4,                                                 // and again with the next beat of the clock
        ];
        Zip(name + ".zip", ("PAINT.COM", code));
        var core = Start(Assert.Single((await Look()).Games), out _);
        Assert.Equal(whole, File.ReadAllText(Directory.GetFiles(Path.Combine(Data, "dos"), "*.m3u", SearchOption.AllDirectories).Single()).Contains("#EXT-VIBECAST-WHOLE"));
        var (done, half, colours) = (0, 0, new HashSet<int>());
        core.OnPicture = (data, w, h, pitch) =>
        {
            if ((w, h) != (640, 480)) return;
            var points = Enumerable.Range(0, 100).Select(y => System.Runtime.InteropServices.Marshal.ReadInt32(data + y * pitch + 400) & 0xFFFFFF).ToHashSet();
            if (points.Count > 1) half++; else { done++; colours.UnionWith(points); }
        };
        try { Run(core, 700); }
        finally { core.Close(); }
        say.WriteLine($"{done} done, {half} half, {colours.Count} colours");
        Assert.True(done > 200 && colours.Count is 2 or 3, $"{done} done, {half} half, {colours.Count} colours");
        Assert.Equal(whole, half == 0);
    }

    /// <summary>A CD with one file, T7G\HERE.TXT, in blocks as a copier writes them.</summary>
    private static byte[] Cd(string text)
    {
        var all = new byte[2352 * 200];
        Span<byte> At(int block) => all.AsSpan(block * 2352 + 16, 2048);
        for (var b = 0; b < 200; b++) { all.AsSpan(b * 2352 + 1, 10).Fill(0xFF); all[b * 2352 + 15] = 1; }
        static void Both(Span<byte> to, int n) { BitConverter.TryWriteBytes(to, n); System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(to[4..], n); }
        static int Entry(Span<byte> to, string name, int block, int size, bool folder)
        {
            var length = 33 + name.Length + (name.Length % 2 == 0 ? 1 : 0);
            to[0] = (byte)length;
            Both(to[2..], block); Both(to[10..], size);
            (to[18], to[19], to[20], to[25], to[28], to[31]) = (93, 4, 1, (byte)(folder ? 2 : 0), 1, 1);
            to[32] = (byte)name.Length;
            Encoding.Latin1.GetBytes(name, to[33..]);
            return length;
        }
        var head = At(16);
        head[0] = 1; "CD001"u8.CopyTo(head[1..]); head[6] = 1;
        head[8..72].Fill((byte)' '); "TEST"u8.CopyTo(head[40..]);
        Both(head[80..], 200); (head[120], head[123], head[124], head[127], head[129], head[130]) = (1, 1, 1, 1, 8, 8);
        Entry(head[156..], "\0", 18, 2048, true);
        head[881] = 1;
        var end = At(17);
        end[0] = 255; "CD001"u8.CopyTo(end[1..]); end[6] = 1;
        foreach (var (block, name, to, size) in new[] { (18, "T7G", 19, 2048), (19, "HERE.TXT;1", 20, text.Length) })
        {
            var at = Entry(At(block), "\0", block, 2048, true);
            at += Entry(At(block)[at..], "\u0001", 18, 2048, true);
            Entry(At(block)[at..], name, to, size, block == 18);
        }
        Encoding.ASCII.GetBytes(text, At(20));
        return all;
    }

    /// <summary>As collections pack it: all in one folder that was the drive, with the CDs beside the game, and a text that asks for the sound first.</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task AGameOnTwoCdsStartsFromAFolderInside(bool zip)
    {
        const string run = "@echo off\r\ncls\r\necho.\r\necho Press 1 for SoundBlaster\r\necho Press 2 for Roland MT32\r\necho Press 3 to Quit\r\nchoice /C:123 /N Please choose:\r\n"
            + "if errorlevel = 3 goto quit\r\nif errorlevel = 2 goto quit\r\nif errorlevel = 1 goto SB\r\n:SB\r\ncopy D:\\T7G\\HERE.TXT ONE.TXT\r\ncall T7G\r\ncopy D:\\T7G\\HERE.TXT TWO.TXT\r\n:quit\r\n";
        static byte[] Cue(string of) => Encoding.ASCII.GetBytes($"FILE \"{of}\" BINARY\r\n  TRACK 01 MODE1/2352\r\n    INDEX 01 00:00:00\r\n");
        (string, byte[])[] files = [("7thguest/T7G/run.bat", Encoding.ASCII.GetBytes(run)), ("7thguest/T7G/T7G.BAT", "@v !"u8.ToArray()), ("7thguest/T7G/V.COM", Program()), ("7thguest/T7G/GROOVIE.INI", "ProgDir=C:\\t7g\\"u8.ToArray()),
            ("7thguest/cd/T7G1.cue", Cue("T7G1.img")), ("7thguest/cd/T7G1.img", Cd("the first")), ("7thguest/cd/T7G2.cue", Cue("T7G2.img")), ("7thguest/cd/T7G2.img", Cd("the second")), ("7th Guest, The (1993).exo", "x"u8.ToArray())];
        if (zip) Zip("7th Guest The (1993).zip", files); else Folder("7th Guest The (1993)", files);
        var g = Assert.Single((await Look()).Games);
        Assert.Equal(("The 7th Guest", "Trilobyte", 1993), (g.Title, g.Fact?.Developer, g.Fact?.Year));
        Assert.NotNull(g.Fact!.Box);
        Assert.Contains("Trilobyte", g.About.Text);
        Assert.EndsWith("run.bat", g.Programs[0]);

        var core = Start(g, out var saves);
        try
        {
            Run(core, 600);
            Assert.Equal((2, 0), (core.Discs, core.Disc));
            Press(core, 'c');
            Assert.NotEqual(0u, _middle);
            core.Disc = 1;
            Run(core, 30);
            Assert.Equal(1, core.Disc);
            Press(core, DosKeys.Escape);
            Run(core, 100);
        }
        finally { core.Close(); }
        using var written = ZipFile.OpenRead(Path.Combine(saves, "game.pure.zip"));
        string Said(string name) { using var r = new StreamReader(written.Entries.Single(e => e.FullName.Equals("T7G/" + name, StringComparison.OrdinalIgnoreCase)).Open()); return r.ReadToEnd(); }
        Assert.Equal(("the first", "the second"), (Said("ONE.TXT"), Said("TWO.TXT")));
        Assert.Empty(_log);
    }

    /// <summary>A CD as a file of 2048 byte blocks, with these files in one folder or in none.</summary>
    private static byte[] Iso(string label, string folder, params (string Name, byte[] What)[] files)
    {
        var blocks = 20 + files.Sum(f => f.What.Length / 2048 + 1);
        var all = new byte[blocks * 2048];
        Span<byte> At(int block) => all.AsSpan(block * 2048);
        static void Both(Span<byte> to, int n) { BitConverter.TryWriteBytes(to, n); System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(to[4..], n); }
        static int Entry(Span<byte> to, string name, int block, int size, bool folder)
        {
            var length = 33 + name.Length + (name.Length % 2 == 0 ? 1 : 0);
            (to[0], to[18], to[19], to[20], to[25], to[28], to[31], to[32]) = ((byte)length, 93, 4, 1, (byte)(folder ? 2 : 0), 1, 1, (byte)name.Length);
            Both(to[2..], block); Both(to[10..], size);
            Encoding.Latin1.GetBytes(name, to[33..]);
            return length;
        }
        var head = At(16);
        head[0] = 1; "CD001"u8.CopyTo(head[1..]); head[6] = 1;
        head[8..72].Fill((byte)' '); Encoding.ASCII.GetBytes(label, head[40..]);
        Both(head[80..], blocks); (head[120], head[123], head[124], head[127], head[129], head[130]) = (1, 1, 1, 1, 8, 8);
        Entry(head[156..], "\0", 18, 2048, true);
        head[881] = 1;
        var end = At(17);
        end[0] = 255; "CD001"u8.CopyTo(end[1..]); end[6] = 1;
        foreach (var block in new[] { 18, 19 }) { var i = Entry(At(block), "\0", block, 2048, true); Entry(At(block)[i..], "\u0001", 18, 2048, true); }
        if (folder.Length > 0) Entry(At(18)[68..], folder, 19, 2048, true);
        var (into, next) = (68, 20);
        foreach (var (name, what) in files)
        {
            into += Entry(At(folder.Length > 0 ? 19 : 18)[into..], name + ";1", next, what.Length, false);
            what.CopyTo(At(next));
            next += what.Length / 2048 + 1;
        }
        return all;
    }
    private void Put(string name, byte[] what) { Directory.CreateDirectory(Games); File.WriteAllBytes(Path.Combine(Games, name), what); }

    /// <summary>Two discs with the same folder are one game. Both are in drives of their own at once, and what the folder holds is on drive C.</summary>
    private static readonly Dictionary<(uint, uint, uint), string> Unknown = new() { [(5, 1, 0)] = "Keyboard Home/End", [(5, 1, 1)] = "Keyboard Page-Up/Page-Down", [(1, 0, 12)] = "Keyboard 3", [(1, 0, 13)] = "Keyboard 4", [(1, 0, 10)] = "Keyboard 1", [(1, 0, 11)] = "Keyboard 2" };

    [Fact]
    public void TheRightStickIsTheMouseUnlessTheGameNeedsIt()
    {
        Assert.Equal((true, Button.R2, Button.L2), DosMouse.Of(null, Unknown));
        Assert.Equal((true, Button.R2, Button.L2), DosMouse.Of(null, new Dictionary<(uint, uint, uint), string>()));
        Assert.Equal((true, Button.R, Button.L2), DosMouse.Of(null, new Dictionary<(uint, uint, uint), string>(Unknown) { [(1, 0, 13)] = "Fire (Keyboard Left-Ctrl)" }));
        var turns = new Dictionary<(uint, uint, uint), string>(Unknown) { [(5, 1, 0)] = "Turn (Keyboard Left/Right)" };
        Assert.Equal((false, null, null), DosMouse.Of(null, turns));
        Assert.True(DosMouse.Of(DosMouse.Mouse, turns).Moves);
        Assert.False(DosMouse.Of(DosMouse.Keys, Unknown).Moves);
        Assert.False(new GameSettings { Aim = DosMouse.Mouse }.Empty);
    }

    [Fact]
    public void TheMouseGoesAsFarAsTheStickIsPushed()
    {
        int Second(float push, double fps)
        {
            var (mouse, all) = (new DosMouse(), 0);
            for (var i = 0; i < fps; i++) { var (held, stick) = (0, (0f, 0f, push, 0f)); all += mouse.Look(ref held, ref stick, null, Unknown, fps).X; Assert.Equal((0f, 0f, 0f, 0f), stick); }
            return all;
        }
        Assert.InRange(Second(1, 60), 790, 800);
        Assert.InRange(Second(1, 70), 790, 800);
        Assert.InRange(Second(0.5f, 70), 195, 200);
        Assert.InRange(Second(-0.2f, 70), -32, -30);

        var (buttons, none) = (1 << (int)Button.R2 | 1 << (int)Button.B, (0f, 0f, 0f, 0f));
        Assert.Equal((0, 0, true, false), new DosMouse().Look(ref buttons, ref none, null, Unknown, 70));
        Assert.Equal(1 << (int)Button.B, buttons);
    }

    internal static Game RedAlert => Game.Of("redalert_allied.iso", null, 0x0f9a4efe, 652050675, "13113BBC", ["redalert_allied.iso", "redalert_soviets.iso"], GameSystem.Of(Dos.Id), "redalert_allied");

    [Theory]
    [InlineData("7th Guest The (1993).zip", 2255411691, true)]
    [InlineData("Command & Conquer.zip", 30000000, true)]
    [InlineData("Command & Conquer - Red Alert (1996).zip", 30000000, true)]
    [InlineData("SimCity 2000 - CD Collection.zip", 9000000, true)]
    [InlineData("Duke Nukem 3D.zip", 45031523, true)]
    [InlineData("King's Quest VI - Heir Today Gone Tomorrow.zip", 1111518148, true)]
    [InlineData("Warcraft II - Tides of Darkness.zip", 60000000, true)]
    [InlineData("Monkey Island 2 - LeChuck's Revenge.zip", 930056177, false)]
    [InlineData("DOOM II.zip", 57228618, false)]
    [InlineData("Descent.zip", 34045544, false)]
    [InlineData("Lost Vikings, The.zip", 6459076, false)]
    [InlineData("Legend_Of_Kyrandia.zip", 7416770, false)]
    public void AGameLiesOnWhatItCameOn(string file, long size, bool cd)
    {
        var g = Game.Of(file, null, 1, size, null, null, GameSystem.Of(Dos.Id), Path.GetFileNameWithoutExtension(file));
        Assert.Equal((cd, cd ? "disc" : "disk", cd ? "disc" : ""), (g.Cd, Room.Kit.Of(g)!.Medium, Room.Shells.Of(g).Form));
        // It is among the others of the same console, whatever it is on.
        Assert.Same(Room.Kit.All[Dos.Id], Room.Kit.Of(g)!.Machine);
    }

    [Fact]
    public void RedAlertLiesOnACdAndTheCartridgeDoesNot()
    {
        Assert.Equal("disc", Room.Kit.Of(RedAlert)!.Medium);
        Assert.Equal("cartridge", Room.Kit.Of(Game.Of("Command & Conquer (USA).z64", null, 1, 200 << 20))!.Medium);
        var there = Far.HostGames.Unpack(new MemoryStream(Far.HostGames.Pack([RedAlert with { Discs = [], Size = 1 }])));
        Assert.True(Assert.Single(there).Cd);
    }

    [Fact]
    public void ACdIsFoundAmongTheFiles()
    {
        static bool Has(params (string Name, int Megabytes)[] files) => Dos.HasCd([.. files.Select(f => new Dos.Piece(f.Name, (long)f.Megabytes << 20, () => Stream.Null))]);
        Assert.True(Has(("GAME.EXE", 1), ("cd\\game.cue", 0), ("cd\\game.bin", 40)));
        Assert.True(Has(("GAME.EXE", 1), ("cd\\game.iso", 12)));
        Assert.False(Has(("GAME.EXE", 1), ("DISK1.IMG", 1), ("DISK2.IMG", 1), ("SOUND.BIN", 2)));
    }

    /// <summary>One that is spelled otherwise than in the list of known games would never be found.</summary>
    [Fact]
    public void ThoseThatCameOnlyOnACdAreKnown()
    {
        var facts = Facts.Of(GameSystem.Of(Dos.Id)!);
        var known = facts.Games.Values.Concat(facts.More).Select(f => Dos.Plain(Game.Split(f.Name).Title)).ToHashSet();
        Assert.All(Dos.CdOnly, n => Assert.Contains(Dos.Plain(n), known));
    }

    [Theory, InlineData("INSTALL"), InlineData("")]
    public async Task DiscsAreOneGameWithoutChangingThem(string folder)
    {
        var run = Encoding.ASCII.GetBytes("@echo off\r\ntype D:\\WHICH.TXT > C:\\ONE.TXT\r\ntype E:\\WHICH.TXT > C:\\TWO.TXT\r\nD:\\BALL.COM\r\n".Replace("D:\\W", folder.Length > 0 ? $"D:\\{folder}\\W" : "D:\\W").Replace("E:\\W", folder.Length > 0 ? $"E:\\{folder}\\W" : "E:\\W").Replace("D:\\B", folder.Length > 0 ? $"D:\\{folder}\\B" : "D:\\B"));
        byte[] Disc(string label, string which) => Iso(label, folder, ("BALL.COM", Program()), ("RUN.BAT", run), ("WHICH.TXT", Encoding.ASCII.GetBytes(which)));
        // The names are the other way round, as the first is the one that says so.
        Put("ball_b.iso", Disc("CD1", "the first")); Put("ball_a.iso", Disc("CD2", "the second"));
        Put("notes.iso", Iso("NOTES", "", ("README.TXT", [65])));
        var g = Assert.Single((await Look()).Games);
        Assert.Equal((Dos.Id, 2, "ball_b.iso", true), (g.Console.Id, g.Discs.Count, Path.GetFileName(g.Path), g.Cd));
        Assert.Single((await Look()).Games); // From what was written down.
        var core = Start(g, out var saves, new GameSettings { Program = g.Programs.Single(p => p.EndsWith("RUN.BAT")) });
        try { Run(core, 500); Press(core, 'c'); Assert.NotEqual(0u, _middle); Press(core, DosKeys.Escape); Run(core, 100); }
        finally { core.Close(); }
        using var written = ZipFile.OpenRead(Path.Combine(saves, "game.pure.zip"));
        string Said(string name) { using var r = new StreamReader(written.Entries.Single(e => e.FullName.Equals(name, StringComparison.OrdinalIgnoreCase)).Open()); return r.ReadToEnd(); }
        Assert.Equal(("the first", "the second"), (Said("ONE.TXT"), Said("TWO.TXT")));
        Assert.Empty(_log);
    }

    [Theory, InlineData(null, "e018"), InlineData("sbpro", "e000")]
    public async Task RedAlertGetsASoundCard(string? card, string number)
    {
        Put("redalert_allied.iso", Iso("CD1", "INSTALL", ("RA.EXE", Exe("")), ("REDALERT.INI", "[Sound]\r\nCard=0\r\nPort=3F8h\r\nIRQ=4\r\nDMA=-1\r\n\r\n[Options]\r\nHardwareFills=no\r\n"u8.ToArray())));
        var g = Assert.Single((await Look()).Games);
        var (list, program, _) = Dos.Listed(g, Data, new() { Card = card });
        Assert.Equal("RA.EXE", program);
        using var zip = ZipFile.OpenRead(File.ReadAllLines(list)[1]);
        using var r = new StreamReader(zip.GetEntry("REDALERT.INI")!.Open());
        var text = r.ReadToEnd();
        Assert.Contains($"Card={number}\r\nPort=220h", text);
        Assert.DoesNotContain("3F8h", text);
        Assert.Contains("\r\n[Options]\r\nHardwareFills=no", text);
    }

    private static Dos.Piece File_(string path, string text) => new(path, text.Length, () => new MemoryStream(Encoding.Latin1.GetBytes(text)));

    [Fact]
    public void TheFolderThatWasTheDriveIsFound()
    {
        string? In(params Dos.Piece[] files) => Dos.Within(files);
        Assert.Null(In(File_("GAME.EXE", "x"), File_(@"DATA\A.COM", "x")));
        Assert.Null(In(File_(@"BALL\BALL.COM", "x"), File_(@"BALL\DATA\A.DAT", "x")));
        Assert.Null(In(File_(@"BALL\BALL.COM", "x"), File_(@"BALL\DATA\A.DAT", "x"), File_(@"BALL\B.CFG", @"C:\BALL C:\DATA")));
        Assert.Equal("ball", In(File_(@"ball\BALL.COM", "x"), File_(@"ball\DATA\A.DAT", "x"), File_(@"ball\B.CFG", @"path=c:\data\")));
        Assert.Equal("pack", In(File_(@"pack\BALL\BALL.COM", "x"), File_(@"pack\cd\A.cue", "x"), File_("a.txt", "x")));
        Assert.Null(In(File_(@"ONE\A.COM", "x"), File_(@"TWO\B.COM", "x")));
    }

    /// <summary>As King's Quest V came: it lies on the drive itself, and its settings say that the voices are in a folder with its name.</summary>
    [Theory, InlineData("audio = C:\\Ball", false, true), InlineData("audio = C:\\OTHER", false, false), InlineData("audio = C:\\BALL", true, false)]
    public void AGameThatLooksForItsOwnFolderHasItToo(string says, bool same, bool twice)
    {
        var folder = Directory.CreateTempSubdirectory("dos").FullName;
        try
        {
            var path = Path.Combine(folder, "Ball (1990).zip");
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
                foreach (var (name, text) in new[] { ("BALL/run.bat", "CONFIG -set \"mididevice=default\"\r\n@ball\r\n"), ("BALL/BALL.COM", "x"), ("BALL/BALL.CFG", says), (same ? "BALL/BALL/A.DAT" : "BALL/A.DAT", "x") })
                    using (var to = new StreamWriter(zip.CreateEntry(name).Open())) to.Write(text);
            var g = Game.Of(path, null, 1, 1, null, null, GameSystem.Of(Dos.Id), "Ball") with { Programs = [@"BALL\run.bat"] };
            var (list, program, within) = Dos.Listed(g, folder, new());
            Assert.Equal(("run.bat", "BALL"), (program, within));
            var lines = File.ReadAllLines(list);
            Assert.Contains("#EXT-VIBECAST-INSIDE", lines);
            Assert.Equal(twice ? 2 : 1, lines.Count(l => l == path));
            Assert.All(Enumerable.Range(0, lines.Length).Where(i => lines[i] == path), i => Assert.Equal("#EXT-DOSBOX-PURE-OVERLAY", lines[i - 1]));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Theory]
    [InlineData("echo 1. SoundBlaster\nchoice /c:12\n", null, "1")]
    [InlineData("echo (1) Roland with Sound Blaster\necho (2) Sound Blaster 16\nchoice /n /c12 >nul\n", null, "2")]
    [InlineData("echo Press 1 for MT-32\necho Press 2 for Tandy\necho Press 3 to Quit\nchoice /C:123 /N Which:\n", null, "2")]
    [InlineData("echo Press 1 for MT-32\necho Press 2 for Tandy\necho Press 3 to Quit\nchoice /C:123 /N Which:\n", "mt32", "1")]
    [InlineData("echo Press 1 Floppy w/ SB\necho Press 2 CD w/ SB\necho Press 3 CD w/ Gravis Ultrasound\nchoice /C:123\n", null, "2")]
    [InlineData("echo Press 1 Floppy w/ SB\necho Press 2 CD w/ SB\necho Press 3 CD w/ Gravis Ultrasound\nchoice /C:123\n", "gus", "3")]
    [InlineData("echo Press 1 for Network\necho Press 2 to play\necho Press 3 for Setup\nchoice /C:123\n", null, "2")]
    [InlineData("echo Sound Blaster\nchoice /c:12\n", null, "")]
    [InlineData("choice\n", null, "")]
    public void AQuestionIsAnswered(string text, string? card, string keys) => Assert.Equal(keys, DosText.Follow([File_("RUN.BAT", text)], File_("RUN.BAT", text), null, card).Keys);

    /// <summary>Two questions, a folder, and a second text with one of its own.</summary>
    [Fact]
    public void TheWayToTheGameIsFollowed()
    {
        Dos.Piece[] files =
        [
            File_(@"Pack\run.bat", ":menu\r\n@echo off\r\ncls\r\necho Press 1 for Hills w/ Sound Canvas\r\necho Press 2 for Hills w/ SoundBlaster\r\necho Press 3 to Quit\r\nchoice /C:123 /N Please Choose:\r\nif errorlevel = 3 goto quit\r\n"
                + "if errorlevel = 2 goto SB\r\nif errorlevel = 1 goto SC\r\n:SB\r\nCONFIG -set \"mididevice=default\"\r\ncd hills\r\ncopy .\\sb16\\*.*\r\n@call pick\r\ngoto quit\r\n:SC\r\nother\r\n:quit\r\nexit\r\n"),
            File_(@"Pack\HILLS\PICK.BAT", "cls\r\necho Press 1 to change settings\r\necho Press 2 to play Hills\r\nchoice /c:12\r\nif errorlevel 2 goto go\r\nsetup\r\n:go\r\nhills -x\r\n"),
            File_(@"Pack\HILLS\HILLS.EXE", "x"), File_(@"Pack\HILLS\SETUP.EXE", "x"), File_(@"Pack\OTHER.EXE", "x"), File_(@"Pack\Hills (1990).ba1", ""),
        ];
        Assert.Equal("Pack", Dos.Within(files));
        var way = DosText.Follow(files, files[0], "Pack");
        Assert.Equal(("22", @"Pack\HILLS\HILLS.EXE", true, true), (way.Keys, way.Program, way.Asked, way.Sure));
        Assert.Equal(["gm", "sb"], way.Cards);
        Assert.Equal(@"Pack\OTHER.EXE", DosText.Follow(files, files[0], "Pack", "gm").Program);
        // One that goes around in circles comes to an end.
        Assert.False(DosText.Follow([File_("A.BAT", ":a\ngoto a\n")], File_("A.BAT", ":a\ngoto a\n"), null).Sure);
        Assert.False(DosText.Follow([File_("A.BAT", "call a\n")], File_("A.BAT", "call a\n"), null).Sure);
    }

    /// <summary>As The Lost Vikings came: small letters in the name of the folder, and a text that asks beside the program.</summary>
    [Theory, InlineData(null), InlineData(@"TheBall\BALL.COM")]
    public async Task AFolderWithSmallLettersStarts(string? program)
    {
        const string run = ":menu\r\n@echo off\r\ncls\r\necho Press 1 for Ball w/ MT-32\r\necho Press 2 for Ball w/ SoundBlaster\r\necho Press 3 to Quit\r\nchoice /C:123 /N Please Choose:\r\nif errorlevel = 3 goto quit\r\nif errorlevel = 2 goto SB16\r\nif errorlevel = 1 goto quit\r\n"
            + ":SB16\r\nCONFIG -set \"mididevice=default\"\r\ncopy .\\sb16\\*.* .\\\r\n@BALL\r\n:quit\r\nexit\r\n";
        Zip("Ball, The.zip", ("TheBall/BALL.COM", Program()), ("TheBall/SETUP.EXE", Exe("")), ("TheBall/run.bat", Encoding.ASCII.GetBytes(run)), ("TheBall/sb16/CARD.CFG", "blaster"u8.ToArray()), ("TheBall/The Ball (1993).ba1", []));
        var g = Assert.Single((await Look()).Games);
        Assert.Equal(@"TheBall\run.bat", g.Programs[0]);
        // What a version before had written lies one folder higher now.
        var folder = new Saves(Data, g).Prepare(g, Data, null, null).Item2;
        using (var z = ZipFile.Open(Path.Combine(folder, "game.pure.zip"), ZipArchiveMode.Create)) using (var o = z.CreateEntry("THEBALL/OLD.SAV").Open()) o.Write("mine"u8);
        var core = Start(g, out var saves, new() { Program = program });
        try
        {
            Run(core, 600);
            Press(core, 'c');
            Assert.NotEqual(0u, _middle);
            Run(core, 60);
        }
        finally { core.Close(); }
        Assert.EndsWith(Path.Combine("1993", "game.m3u"), Directory.GetFiles(Path.Combine(Data, "dos"), "*.m3u", SearchOption.AllDirectories).Single());
        using var written = ZipFile.OpenRead(Path.Combine(saves, "game.pure.zip"));
        var names = written.Entries.Select(e => e.FullName.ToUpperInvariant()).ToList();
        Assert.Contains("OLD.SAV", names);
        Assert.Contains("SAVE.DAT", names);
        if (program is null) Assert.Contains("CARD.CFG", names);
        Assert.Empty(_log);
    }

    [Fact]
    public void AGameWithItsLevelsInAWadIsNoneOfTheWii() =>
        Assert.NotNull(Dos.Look("Doom", [new("DOOM.COM", 9, () => new MemoryStream(new byte[9])), File_("DOOM1.WAD", "IWAD")]));

    [Fact]
    public void ATextForAnotherEmulatorIsNotTheGame()
    {
        var found = Dos.Look("Cave", [File_("RUN.BAT", "@echo off\nimgmount d c:\\my\\cave.iso -t iso\ncave"), new("CV.COM", 9, () => new MemoryStream(new byte[9]))])!;
        Assert.Equal(["CV.COM", "RUN.BAT"], found.Programs);
    }

    /// <summary>The text writes down which card was answered.</summary>
    [Fact]
    public async Task AnotherSoundCardIsAskedForWhenThePcStartsAgain()
    {
        const string run = "@echo off\r\ncls\r\necho Press 1 for Ball w/ Sound Canvas\r\necho Press 2 for Ball w/ SoundBlaster\r\nchoice /C:12 /N Please Choose:\r\nif errorlevel = 2 goto SB\r\n"
            + "echo x > CANVAS.TXT\r\ngoto go\r\n:SB\r\necho x > BLASTER.TXT\r\n:go\r\nBALL\r\n";
        Zip("Ball (1993).zip", ("BALL.COM", Program()), ("run.bat", Encoding.ASCII.GetBytes(run)));
        var g = Assert.Single((await Look()).Games);
        Assert.Equal(["gm", "sb"], g.Cards);
        var core = Start(g, out var saves);
        try
        {
            Run(core, 600);
            Press(core, 'c');
            Assert.NotEqual(0u, _middle);
            var s = new GameSettings { Card = "gm" };
            Dos.Listed(g, Data, s);
            core.Options(Fit.Options(g, s));
            core.Reset();
            Run(core, 600);
            Press(core, 'c');
            Assert.NotEqual(0u, _middle);
            Run(core, 60);
        }
        finally { core.Close(); }
        using var written = ZipFile.OpenRead(Path.Combine(saves, "game.pure.zip"));
        var names = written.Entries.Select(e => e.FullName.ToUpperInvariant()).ToList();
        Assert.Contains("BLASTER.TXT", names);
        Assert.Contains("CANVAS.TXT", names);
    }

    [Fact]
    public void ASavedPlaceKnowsItsSoundCard()
    {
        byte[] state = [.. Enumerable.Range(0, 500).Select(i => (byte)i)];
        Assert.Same(state, SoundCard.Mark(state, null));
        Assert.Equal((null, true), (SoundCard.Unmark(state).Card, SoundCard.Unmark(state).State.SequenceEqual(state)));
        foreach (var c in SoundCard.All)
        {
            var (back, card) = SoundCard.Unmark(SoundCard.Mark(state, c.Id));
            Assert.Equal(c.Id, card);
            Assert.Equal(state, back);
        }
        Assert.Empty(SoundCard.Mark([], "gm"));
    }

    [Fact]
    public void EveryCardTellsTheEmulatorAboutAll()
    {
        foreach (var id in SoundCard.All.Select(c => c.Id).Append(null)) Assert.Equal(5, SoundCard.For(id).DistinctBy(o => o.Key).Count());
        Assert.Contains(("dosbox_pure_tandysound", "on"), SoundCard.For("tandy"));
        Assert.Contains(("dosbox_pure_sblaster_type", "none"), SoundCard.For("adlib"));
        Assert.Contains(("dosbox_pure_sblaster_type", "sb16"), SoundCard.For("adlib", true));
        Assert.Contains(("dosbox_pure_sblaster_type", "sb16"), SoundCard.For(null));
    }

    [Theory, InlineData(false), InlineData(true)]
    public void TheFilesOfTheMt32AreFoundAmongTheGames(bool zip)
    {
        var (control, sounds) = (new byte[0x10000], new byte[0x80000]);
        control[5] = 7;
        (string, byte[])[] files = [("Isle/MT32_CONTROL.ROM", control), ("Isle/MT32_PCM.ROM", sounds), ("Isle/A.COM", Program())];
        var place = zip ? Zip("Isle.zip", files) : Folder("Roland", files);
        var to = Directory.CreateDirectory(Path.Combine(Data, "found")).FullName;
        Assert.False(SoundCard.Find(to, null, [], _log.Add));
        Assert.True(SoundCard.Find(to, zip ? null : Path.GetDirectoryName(place), zip ? [place] : [], _log.Add));
        Assert.Equal(control, File.ReadAllBytes(Path.Combine(to, "MT32_CONTROL.ROM")));
        Assert.True(SoundCard.Ready("mt32", to));
        Assert.Empty(_log);
    }

    /// <summary>The instruments of Windows become a sound font that has them all.</summary>
    [Fact]
    public void TheInstrumentsOfWindowsAreRead()
    {
        if (!File.Exists(Instruments.Windows)) return;
        var font = Instruments.Make(File.ReadAllBytes(Instruments.Windows));
        Assert.Equal("RIFF", Encoding.ASCII.GetString(font, 0, 4));
        Assert.Equal(font.Length - 8, BitConverter.ToInt32(font, 4));
        var at = font.AsSpan().LastIndexOf("phdr"u8);
        // Each has 38 bytes, and one ends the list.
        Assert.True(BitConverter.ToInt32(font, at + 4) / 38 - 1 >= 129);
        Assert.Contains("Piano", Encoding.ASCII.GetString(font, at + 8, 20));
        Assert.Throws<InvalidDataException>(() => Instruments.Make(new byte[20]));
    }
}
