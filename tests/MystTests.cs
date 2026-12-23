using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace VibeCast.Retro.Tests;

/// <summary>
/// Myst itself is sold, so here is a tiny game of our own in the same kind of files. It opens with a red picture. A click leads to the green linking book,
/// and a click there to the blue island, which hums. The pointer is a white square.
/// </summary>
[Collection("One emulator at a time")]
public sealed class MystTests(ITestOutputHelper say) : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("retro myst ü ").FullName;
    private readonly List<string> _log = [];
    public void Dispose() => Directory.Delete(_folder, true);
    private string Games => Directory.CreateDirectory(Path.Combine(_folder, "games")).FullName;
    private string Data => Directory.CreateDirectory(Path.Combine(_folder, "data")).FullName;
    private async Task<Library> Look() { var l = new Library(Data, _log.Add); await l.Look(Games); return l; }

    // ---- The game ----

    private static byte[] Little(params int[] words) => [.. words.SelectMany(w => new[] { (byte)w, (byte)(w >> 8) })];
    private static byte[] Big4(int v) { var b = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(b, v); return b; }
    private static byte[] Big2(int v) => [(byte)(v >> 8), (byte)v];

    /// <summary>One file of the engine: a list of pieces, each with a kind of four letters and a number.</summary>
    private static byte[] Archive(params (string Kind, int Id, byte[] Bytes)[] all)
    {
        var kinds = all.GroupBy(a => a.Kind).ToList();
        var head = 4 + kinds.Count * 8;
        var (tables, places, index) = (new List<byte>(), new List<byte>(), new List<byte>());
        var body = new List<byte>();
        var number = 0;
        foreach (var kind in kinds)
        {
            places.AddRange([.. Encoding.ASCII.GetBytes(kind.Key), .. Big2(head + tables.Count), .. Big2(head + tables.Count + 2 + kind.Count() * 4)]);
            tables.AddRange(Big2(kind.Count()));
            foreach (var a in kind)
            {
                tables.AddRange([.. Big2(a.Id), .. Big2(++number)]);
                index.AddRange([.. Big4(28 + body.Count), .. Big2(a.Bytes.Length & 0xFFFF), (byte)(a.Bytes.Length >> 16), 0, 0, 0]);
                body.AddRange(a.Bytes);
            }
            tables.AddRange(Big2(0)); // No names.
        }
        var map = 28 + body.Count;
        var files = head + tables.Count;
        byte[] rest = [.. Big2(files), .. Big2(kinds.Count), .. places, .. tables, .. Big4(number), .. index];
        var size = map + rest.Length;
        return [.. "MHWK"u8, .. Big4(size - 8), .. "RSRC"u8, .. Big2(0x100), .. Big2(1), .. Big4(size), .. Big4(map), .. Big2(files), .. Big2(index.Count), .. body, .. rest];
    }

    /// <summary>A picture of one colour, with 256 of them to choose from.</summary>
    private static byte[] Picture(int w, int h, byte colour, byte first)
    {
        var line = (w + 3) & ~3;
        var all = new byte[4 + 54 + 1024 + line * h];
        var b = all.AsSpan(4);
        "BM"u8.CopyTo(b);
        BinaryPrimitives.WriteInt32LittleEndian(b[2..], b.Length); BinaryPrimitives.WriteInt32LittleEndian(b[10..], 4 + 54 + 1024); // Counted with the four before it.
        BinaryPrimitives.WriteInt32LittleEndian(b[14..], 40); BinaryPrimitives.WriteInt32LittleEndian(b[18..], w); BinaryPrimitives.WriteInt32LittleEndian(b[22..], h);
        b[26] = 1; b[28] = 8; BinaryPrimitives.WriteInt32LittleEndian(b[34..], line * h); BinaryPrimitives.WriteInt32LittleEndian(b[46..], 256);
        foreach (var (at, blue, green, red) in new[] { (1, 0, 0, 255), (2, 0, 255, 0), (3, 255, 0, 0), (4, 255, 255, 255) }) { b[54 + at * 4] = (byte)blue; b[54 + at * 4 + 1] = (byte)green; b[54 + at * 4 + 2] = (byte)red; }
        b[(54 + 1024)..].Fill(colour);
        b[54 + 1024 + line * (h - 1)] = first; // The first point says what is not seen of a pointer. Pictures begin at the bottom.
        return all;
    }

    private static byte[] Sound(int length, bool loud)
    {
        var data = new byte[length];
        for (var i = 0; i < length; i++) data[i] = (byte)(!loud ? 128 : i / 25 % 2 == 0 ? 90 : 166);
        // The rate, how many, 8 bits, one channel, as they are, and for ever.
        byte[] about = [.. Big2(11025), .. Big4(length), 8, 1, .. Big2(0), .. Big2(loud ? 0xFFFF : 0), .. Big4(0), .. Big4(length)];
        return [.. "MHWK"u8, .. Big4(length + about.Length + 12), .. "WAVE"u8, .. "Data"u8, .. Big4(length + about.Length), .. about, .. data];
    }

    /// <summary>A place: its picture and what is heard there.</summary>
    private static (string, int, byte[]) View(int id, int picture, int sound = -3) => ("VIEW", id, [.. Little(0, 0, picture), .. sound > 0 ? Little(sound, 0x8000) : Little(sound), .. Little(0, id, 0, 0, 0)]);
    /// <summary>All of it leads there.</summary>
    private static (string, int, byte[]) Leads(int id, int to) => ("RLST", id, Little(1, 0, 2, 0, 0, 544, 332, to));
    /// <summary>All of it does this.</summary>
    private static (string, int, byte[]) Does(int id, int what) => ("RLST", id, Little(1, 5, 2, 0, 0, 544, 332, 0, 1, what, 0, 0));

    internal static Dictionary<string, byte[]> Game()
    {
        (string, int, byte[])[] both = [("WDIB", 1, Picture(544, 332, 1, 1)), ("WDIB", 2, Picture(544, 332, 2, 2)), ("WDIB", 3, Picture(544, 332, 3, 3)), ("WDIB", 100, Picture(12, 12, 4, 0)), ("CLRC", 100, Little(0, 0))];
        var none = Archive([.. both]);
        return new()
        {
            ["INTRO.DAT"] = Archive([.. both, View(1, 1), Leads(1, 5), View(5, 2), Does(5, 100), ("MSND", 5, Sound(400, false)), ("MSND", 5134, Sound(400, false))]),
            // A new game begins at the dock, and one from before at the library.
            ["MYST.DAT"] = Archive([.. both, View(4134, 3, 7), Leads(4134, 4134), View(4396, 3, 7), Leads(4396, 4396), ("MSND", 5134, Sound(400, false)), ("MSND", 6396, Sound(400, false)), ("MSND", 7, Sound(11025, true))]),
            ["CHANNEL.DAT"] = none, ["CREDITS.DAT"] = none, ["DUNNY.DAT"] = none, ["MECHAN.DAT"] = none, ["SELEN.DAT"] = none, ["STONE.DAT"] = none,
        };
    }

    private void Folder(string name, string inside = "", string? without = null)
    {
        foreach (var (n, b) in Game()) if (n != without) { var to = Path.Combine(Games, name, inside, n); Directory.CreateDirectory(Path.GetDirectoryName(to)!); File.WriteAllBytes(to, b); }
    }

    // ---- In the library ----

    [Fact]
    public async Task ItIsAGameFromItsFilesAlone()
    {
        Folder("Myst Masterpiece Edition", "Game");
        File.WriteAllBytes(Path.Combine(Games, "Myst Masterpiece Edition", "SETUP.EXE"), new byte[600]);
        var g = Assert.Single((await Look()).Games);
        Assert.True(Myst.Is(g));
        Assert.Equal(("dos", "Myst", 1993, false), (g.Console.Id, g.Title, g.Fact!.Year, Unpacked.Needs(g)));
        var (rom, saves) = new Saves(Data, g).Prepare(g, Data);
        Assert.Equal(Path.Combine(g.Path, "Game", "MYST.DAT"), rom);
        Assert.Null(Myst.Missing(rom));
        File.Delete(Path.Combine(g.Path, "Game", "STONE.DAT"));
        Assert.Contains("STONE.DAT", Myst.Missing(rom));
        Assert.True(Apart.Wants(Path.Combine("x", Myst.Library)));
        Assert.Equal((Device.Controller, "RETROKE_LEFT_BUTTON"), (Fit.First(g, new() { Port1 = "keys" }), Fit.Options(g, new())["scummvm_mapper_b"]));
    }

    [Fact]
    public async Task InAZipItIsTheSameGameAndIsUnpackedWhole()
    {
        Folder("Myst Masterpiece Edition"); // Longer than DOS allows.
        var folder = Assert.Single((await Look()).Games);
        var zip = Path.Combine(_folder, "Myst Masterpiece Edition.zip");
        ZipFile.CreateFromDirectory(folder.Path, zip, CompressionLevel.Fastest, true);
        Directory.Delete(folder.Path, true);
        File.Move(zip, Path.Combine(Games, "Myst Masterpiece Edition.zip"));
        var g = Assert.Single((await Look()).Games);
        Assert.Equal((folder.Id, true, true), (g.Id, Myst.Is(g), Unpacked.Needs(g)));
        var there = new Unpacked(Data, () => null, _log.Add) { Free = _ => long.MaxValue };
        var rom = Assert.Single(await there.Open(g, null, default));
        Assert.Null(Myst.Missing(rom));
        Assert.Equal(rom, new Saves(Data, g).Prepare(g, Data, [rom]).Rom);
    }

    [Fact]
    public async Task SomethingElseOfThatNameIsNotMyst()
    {
        Directory.CreateDirectory(Path.Combine(Games, "Other"));
        File.WriteAllBytes(Path.Combine(Games, "Other", "MYST.DAT"), new byte[600]);
        Assert.Empty((await Look()).Games);
    }

    // ---- Played ----

    private const uint Red = 0xFF0000, Green = 0x00FF00, Blue = 0x0000FF;
    private uint[] _points = [];
    private (int W, int H) _size;
    private int _loud, _heard;

    private Core Start(Game g, out string saves)
    {
        var (rom, folder) = new Saves(Data, g).Prepare(g, Data);
        saves = folder;
        Core.OnTrouble = t => { lock (_log) _log.Add(t); };
        var core = Core.Load(Path.Combine(AppContext.BaseDirectory, Myst.Library), rom, folder, Directory.CreateDirectory(Path.Combine(Data, "scummvm")).FullName, Fit.Options(g, new()), Device.Controller, Device.Controller)!;
        Assert.NotNull(core);
        core.OnPicture = (data, w, h, pitch) =>
        {
            _size = (w, h);
            if (_points.Length != w * h) _points = new uint[w * h];
            for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) _points[y * w + x] = (uint)System.Runtime.InteropServices.Marshal.ReadInt32(data + y * pitch + x * 4) & 0xFFFFFF;
        };
        unsafe { core.OnSound = (s, frames) => { _heard += frames; for (var i = 0; i < frames * 2; i++) if (Math.Abs((int)s[i]) > 500) _loud++; }; }
        return core;
    }

    private uint Back => _points.Length == 0 ? 0 : _points[^(_size.W / 2)];
    private (int X, int Y) Pointer { get { var at = Array.IndexOf(_points, 0xFFFFFFu); return at < 0 ? (-1, -1) : (at % _size.W, at / _size.W); } }
    private static void Run(Core c, int pictures) { for (var i = 0; i < pictures && !c.Ended; i++) { c.Run(); Thread.Sleep(16); } }
    private bool Until(Core c, Func<bool> there, int pictures = 400) { for (var i = 0; i < pictures && !c.Ended; i++) { if (there()) return true; Run(c, 1); } return there(); }
    private static void Press(Core c, Button b, int pictures = 6) { c.Held[0] = 1 << (int)b; Run(c, pictures); c.Held[0] = 0; Run(c, 6); }
    private static void Key(Core c, uint key, int pictures = 6) { c.Type(key, true); Run(c, pictures); c.Type(key, false); Run(c, 6); }

    [Fact]
    public async Task ItIsPlayedWithAControllerAndARemoteAndGoesOnAtTheBook()
    {
        Folder("Myst ゲーム");
        var g = Assert.Single((await Look()).Games);
        byte[] place;
        var core = Start(g, out var saves);
        try
        {
            Assert.True(Until(core, () => Back == Red), string.Join('\n', _log));
            say.WriteLine($"{_size} {core.Fps:0.00} {core.Aspect:0.000} {core.SampleRate}, pointer {Pointer}");
            // The stick, the pad, the mouse and the arrows of a remote all move the pointer.
            foreach (var (what, how) in new (string, Action<bool>)[]
            {
                ("stick", on => core.Sticks[0] = on ? new(1, 0, 0, 0) : default), ("pad", on => core.Held[0] = on ? 1 << (int)Button.Left : 0),
                ("mouse", on => { if (on) core.MouseMove.X = 60; }), ("remote", on => core.Type(502, on)),
            })
            {
                var before = Pointer;
                how(true); Run(core, 12); how(false); Run(core, 4);
                say.WriteLine($"{what}: {before} {Pointer}");
                Assert.NotEqual(before.X, Pointer.X);
            }
            Assert.Empty(core.Save()); // The start is no place.
            Press(core, Button.B);
            Assert.True(Until(core, () => Back == Green));
            Key(core, 504); // OK on a remote.
            Assert.True(Until(core, () => Back == Blue), string.Join('\n', _log));
            (_loud, _heard) = (0, 0);
            Run(core, 60);
            Assert.True(_loud > 2000, $"{_loud} of {_heard}");
            // Its clock stands still while it does, and then there is no more to hear than for the pictures.
            Thread.Sleep(1500);
            _heard = 0;
            var time = System.Diagnostics.Stopwatch.StartNew();
            Run(core, 20);
            say.WriteLine($"{_heard} in {time.ElapsedMilliseconds} ms");
            Assert.InRange(_heard, 12000, time.ElapsedMilliseconds * 48 + 6000);
            place = core.Save();
            say.WriteLine($"{place.Length} bytes");
            Assert.True(place.Length > 100);
            Assert.True(core.Restore(place));
            Assert.True(Until(core, () => Back == Green));
            // There the place is still the one it came from.
            Assert.Equal(place, core.Save());
            core.Reset();
            Assert.True(Until(core, () => Back == Red));
        }
        finally { core.Close(); }

        // The next day it begins at the book.
        _points = [];
        core = Start(g, out _);
        try
        {
            Assert.True(core.Restore(place));
            var red = false;
            Assert.True(Until(core, () => { red |= Back == Red; return Back == Green; }), string.Join('\n', _log));
            Assert.False(red);
            Press(core, Button.B);
            Assert.True(Until(core, () => Back == Blue));
            Assert.False(core.Ended);
        }
        finally { core.Close(); }
        Assert.DoesNotContain(Directory.GetFiles(saves), f => f.Contains("-098"));
        Assert.Equal(8, Directory.GetFiles(g.Path).Length);
        foreach (var l in _log) say.WriteLine(l);
    }

    [Fact]
    public async Task OtherFilesDontStart()
    {
        Folder("Myst");
        var g = Assert.Single((await Look()).Games);
        var other = Path.Combine(Directory.CreateDirectory(Path.Combine(_folder, "none")).FullName, "MYST.TXT");
        File.WriteAllBytes(other, new byte[8000]);
        Assert.Null(Core.Load(Path.Combine(AppContext.BaseDirectory, Myst.Library), other, Data, Data, Fit.Options(g, new()), Device.Controller, Device.Controller));
    }
}
