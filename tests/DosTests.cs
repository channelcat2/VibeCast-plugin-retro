using System.IO;
using System.IO.Compression;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace VibeCast.Retro.Tests;

/// <summary>Games for DOS, with a program of our own that is put together here byte by byte.</summary>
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
}
