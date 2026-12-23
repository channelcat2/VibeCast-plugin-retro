using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;
using Xunit.Abstractions;

namespace VibeCast.Retro.Tests;

[Collection("One emulator at a time")]
public sealed class DreamcastTests(ITestOutputHelper say) : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("retro dream ").FullName;
    public void Dispose() => Directory.Delete(_folder, true);
    private string At(string name) => Path.Combine(_folder, name);

    /// <summary>The first piece of a game, as it is read or with everything around it.</summary>
    private static byte[] Track(string number, bool raw)
    {
        var head = new byte[4096];
        Encoding.ASCII.GetBytes("SEGA SEGAKATANA SEGA ENTERPRISES").CopyTo(head, 0);
        Encoding.ASCII.GetBytes(number.PadRight(10)).CopyTo(head, 0x40);
        return raw ? [0, .. Enumerable.Repeat((byte)255, 10), 0, 0, 0, 0, 1, .. head] : head;
    }

    /// <summary>A packed disc that has nothing but what is said about it.</summary>
    private static byte[] Chd(string kind, long size = 600L << 20)
    {
        var file = new byte[512];
        "MComprHD"u8.CopyTo(file);
        file[11] = 124; file[15] = 5;
        void Long(int at, long n) { var b = BitConverter.GetBytes(n); Array.Reverse(b); b.CopyTo(file, at); }
        Long(32, size); Long(48, 200);
        "GDDD"u8.CopyTo(file.AsSpan(200)); Long(208, 300);
        Encoding.ASCII.GetBytes(kind).CopyTo(file, 300);
        return file;
    }

    [Fact]
    public async Task Discs_are_told_from_those_of_other_consoles()
    {
        foreach (var (name, raw) in new[] { ("a", true), ("b", false) })
        {
            File.WriteAllBytes(At(name + "3.bin"), Track(name == "a" ? "MK-51000" : "HDR-0078", raw));
            File.WriteAllBytes(At(name + "1.bin"), new byte[4000]);
            File.WriteAllText(At(name + ".gdi"), $"3\r\n1 0 4 2352 {name}1.bin 0\r\n2 756 0 2352 \"{name} two.raw\" 0\r\n3 45000 4 {(raw ? 2352 : 2048)} {name}3.bin 0\r\n");
        }
        Assert.Equal(("dc", "51000"), DiscFile.Look(At("a.gdi")));
        Assert.Equal(("dc", "HDR0078"), DiscFile.Look(At("b.gdi")));
        Assert.Equal([At("b1.bin"), At("b two.raw"), At("b3.bin")], DiscFile.Tracks(At("b.gdi")));
        File.WriteAllText(At("c.cue"), "FILE \"a1.bin\" BINARY\nFILE \"b two.raw\" BINARY\nFILE \"a3.bin\" BINARY\n");
        Assert.Equal(("dc", "51000"), DiscFile.Look(At("c.cue")));
        File.WriteAllText(At("gone.gdi"), "3\n1 0 4 2352 x1.bin 0\n2 756 0 2352 x2.raw 0\n3 45000 4 2352 x3.bin 0\n");
        Assert.Null(DiscFile.Look(At("gone.gdi")));
        File.WriteAllBytes(At("d.cdi"), [.. new byte[100], 6, 0, 0, 0x80, 1, 0, 0, 0]);
        File.WriteAllBytes(At("e.cdi"), new byte[100]);
        Assert.Equal(("dc", null), DiscFile.Look(At("d.cdi")));
        Assert.Null(DiscFile.Look(At("e.cdi")));
        // The size says nothing here: both hold a gigabyte.
        File.WriteAllBytes(At("Crazy Taxi.chd"), Chd("CHGD", 3L << 29));
        File.WriteAllBytes(At("Sonic Adventure (USA) (Disc 1).chd"), Chd("CHGT"));
        File.WriteAllBytes(At("Crash Bandicoot.chd"), Chd("CHT2"));
        var library = new Library(At("."), _ => { });
        await library.Look(_folder);
        foreach (var f in Directory.GetFiles(_folder)) say.WriteLine(Path.GetFileName(f));
        Assert.Equal(["Crash Bandicoot psx", "Crazy Taxi dc", "Sonic Adventure dc"], library.Games.Where(g => g.Path.EndsWith(".chd")).Select(g => $"{g.Title} {g.Console.Id}").Order());
        Assert.All(library.Games.Where(g => g.Path.EndsWith(".chd")), g => Assert.NotNull(g.Fact));
        var taxi = library.Games.Single(g => g.Title == "Crazy Taxi");
        Assert.Contains("USA", taxi.Fact!.Name);
        Assert.Equal(1999, library.Games.Single(g => g.Title == "Sonic Adventure" && g.Path.EndsWith(".chd")).Fact!.Year / 1 is 1998 or 1999 ? 1999 : 0);
    }

    [Fact]
    public void Its_games_have_facts_and_art()
    {
        var facts = Facts.Of(GameSystem.Of("dc")!);
        Assert.True(facts.Games.Count > 1000);
        foreach (var name in new[] { "ChuChu Rocket!", "Crazy Taxi 2", "Crazy Taxi", "Jet Grind Radio", "Jet Set Radio", "Puyo Puyo Fever", "Sonic Adventure 2", "Sonic Adventure", "Soulcalibur" })
        {
            var g = Game.Of(At(name + ".chd"), null, 0, 1, of: GameSystem.Of("dc"));
            say.WriteLine($"{name}: {g.Title} [{g.Tags}] {g.Fact?.Developer} {g.Fact?.Year} {g.Fact?.Genre} {g.Fact?.Players} {g.Fact?.Box}");
            Assert.NotNull(g.Fact?.Box);
        }
    }

    /// <summary>With real games: RETRO_DREAM names a folder with them, and RETRO_SHOTS one for pictures.</summary>
    [Fact]
    public void Real_games_run_and_keep_their_place()
    {
        if (Environment.GetEnvironmentVariable("RETRO_DREAM") is not { } from) return;
        foreach (var rom in Directory.GetFiles(from).Where(f => DiscFile.Look(f) is ("dc", _)))
        {
            var game = Game.Of(rom, null, 0, 0, of: GameSystem.Of("dc"));
            var saves = Directory.CreateDirectory(At("s" + Path.GetFileNameWithoutExtension(rom).GetHashCode())).FullName;
            Core.Patience = 60;
            var core = Core.Load(Path.Combine(AppContext.BaseDirectory, game.Console.Library), rom, saves, saves, Fit.Options(game, new()), Device.Controller, Device.Controller);
            Assert.NotNull(core);
            byte[] picture = [];
            (int W, int H) size = default;
            long sound = 0, loud = 0;
            var pictures = 0;
            unsafe
            {
                Core.OnTrouble = t => say.WriteLine(t);
                core.OnPicture = (data, w, h, pitch) => { pictures++; size = (w, h); if (picture.Length != w * h * 4) picture = new byte[w * h * 4]; for (var y = 0; y < h; y++) Marshal.Copy(data + y * pitch, picture, y * w * 4, w * 4); };
                core.OnSound = (data, frames) => { sound += frames; for (var i = 0; i < frames * 2; i++) loud = Math.Max(loud, Math.Abs((int)data[i])); };
            }
            void Run(int n) { for (var i = 0; i < n && !core.Ended; i++) { core.Held[0] = i % 120 < 6 ? 1 << (int)(i % 240 < 120 ? Button.Start : Button.B) : 0; core.Run(); } }
            void Shot(string what)
            {
                if (Environment.GetEnvironmentVariable("RETRO_SHOTS") is not { } to || size.W == 0) return;
                var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(BitmapSource.Create(size.W, size.H, 96, 96, PixelFormats.Bgr32, null, picture, size.W * 4)) } };
                using var f = File.Create(Path.Combine(to, Path.GetFileNameWithoutExtension(rom) + " " + what + ".png"));
                png.Save(f);
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (var part = 1; part <= 4; part++) { Run(900); Shot(part.ToString()); }
            say.WriteLine($"{game.Title}: {size.W}x{size.H}, {core.Fps:0.00} pictures and {core.SampleRate} a second, {pictures} pictures, {sound} of sound up to {loud}, {3600 / clock.Elapsed.TotalSeconds:0} a second");
            Assert.False(core.Ended);
            clock.Restart();
            var state = core.Save();
            say.WriteLine($"a place has {state.Length >> 20} MB and takes {clock.ElapsedMilliseconds} ms");
            Run(300);
            Assert.True(core.Restore(state));
            Run(60);
            Shot("restored");
            core.Close();
            foreach (var f in Directory.GetFiles(saves, "*", SearchOption.AllDirectories)) say.WriteLine($"{Path.GetRelativePath(saves, f)} {new FileInfo(f).Length}");
            Assert.True(loud > 500);
        }
    }
}
