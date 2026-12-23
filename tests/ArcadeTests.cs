using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;
using Xunit.Abstractions;

namespace VibeCast.Retro.Tests;

[Collection("One emulator at a time")]
public sealed class ArcadeTests(ITestOutputHelper say) : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("retro arcade ").FullName;
    public void Dispose() => Directory.Delete(_folder, true);
    private string At(string name) => Path.Combine(_folder, name);

    private void Zip(string name, params string[] inside)
    {
        using var z = ZipFile.Open(At(name), ZipArchiveMode.Create);
        foreach (var f in inside) { using var s = z.CreateEntry(f).Open(); s.Write(System.Text.Encoding.ASCII.GetBytes(name + f)); }
    }

    [Fact]
    public async Task Games_are_known_by_their_files_and_boards_are_not_games()
    {
        Zip("mslug.zip", "201-p1.p1", "201-s1.s1", "201-m1.m1");
        Zip("neogeo.zip", "sp-s2.sp1", "sm1.sm1");
        Zip("namco51.zip", "51xx.bin");
        Zip("galaga.zip", "gg1_1b.3p", "gg1_2b.3m", "midway/3200a.bin");
        Zip("frogger.zip", "FROGGER.EXE", "README.TXT"); // What somebody packed for DOS.
        Zip("outrun.zip", "outrun.bin");
        Zip("tetris.zip", "Tetris (World).gb");
        Directory.CreateDirectory(At("kinst"));
        File.WriteAllBytes(At("kinst/kinst.chd"), [.. "MComprHD"u8, .. new byte[500]]);
        Zip("kinst.zip", "ki-l15d.u98", "ki-l14.u10");
        var library = new Library(At("."), _ => { });
        await library.Look(_folder);
        var games = library.Games.ToDictionary(g => Path.GetFileName(g.Path));
        foreach (var g in games.Values) say.WriteLine($"{g.Console.Id} {g.Title} [{g.Tags}] {g.Fact?.Year} {g.Fact?.Developer} {g.Fact?.Genre} {g.Players}");
        Assert.Equal(["galaga.zip", "kinst.zip", "mslug.zip"], games.Values.Where(g => g.Console.Id == "arcade").Select(g => Path.GetFileName(g.Path)).Order());
        Assert.Equal("gb", games["tetris.zip"].Console.Id);
        Assert.Equal(4, games.Count);
        Assert.Equal(("Metal Slug: Super Vehicle-001", 1996, "neogeo"), (games["mslug.zip"].Title, games["mslug.zip"].Fact!.Year, games["mslug.zip"].Fact!.Parent));
        Assert.Equal(1, games["galaga.zip"].Fact!.Upright);
        Assert.Equal([At("namco51.zip"), At("neogeo.zip")], Arcade.Beside(games["mslug.zip"]).Order());
        Assert.Contains(At("kinst\\kinst.chd"), Arcade.Beside(games["kinst.zip"]));
        Assert.Null(Arcade.Missing(games["mslug.zip"]));
        Assert.Null(Arcade.Missing(games["kinst.zip"]));
        File.Delete(At("neogeo.zip"));
        File.Delete(At("kinst/kinst.chd"));
        Assert.Contains("neogeo.zip", Arcade.Missing(games["mslug.zip"]));
        Assert.Contains("folder with the name kinst", Arcade.Missing(games["kinst.zip"]));
    }

    /// <summary>With real games: RETRO_ARCADE names a folder with them, and RETRO_SHOTS one for pictures. RETRO_ONLY picks some.</summary>
    [Fact]
    public void Real_games_run_and_keep_their_place()
    {
        if (Environment.GetEnvironmentVariable("RETRO_ARCADE") is not { } from) return;
        var (only, bad) = (Environment.GetEnvironmentVariable("RETRO_ONLY")?.Split(','), new List<string>());
        foreach (var rom in Directory.GetFiles(from, "*.zip").Where(f => Arcade.Known(Path.GetFileNameWithoutExtension(f)) is not null))
        {
            var set = Path.GetFileNameWithoutExtension(rom);
            if (only is not null && !only.Contains(set)) continue;
            var game = Game.Of(rom, null, Library.Sum(set), 1, of: GameSystem.Of("arcade"));
            if (Arcade.Missing(game) is { } missing) { say.WriteLine($"{set}: {missing}"); continue; }
            var saves = Directory.CreateDirectory(At("s " + set)).FullName;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var trouble = 0;
            Core.OnTrouble = t => { if (trouble++ < 6) say.WriteLine("  " + t); };
            Core.Patience = 60;
            var core = Core.Load(Path.Combine(AppContext.BaseDirectory, game.Console.Library), rom, saves, saves, Fit.Options(game, new()), Device.Controller, Device.Controller);
            if (core is null) { bad.Add(set); say.WriteLine($"{set}: DID NOT START"); continue; }
            Arcade.Settle(core, rom, saves);
            var start = clock.ElapsedMilliseconds;
            byte[] picture = [];
            (int W, int H) size = default;
            long loud = 0;
            unsafe
            {
                core.OnPicture = (data, w, h, pitch) => { size = (w, h); if (picture.Length != w * h * 4) picture = new byte[w * h * 4]; for (var y = 0; y < h; y++) Marshal.Copy(data + y * pitch, picture, y * w * 4, w * 4); };
                core.OnSound = (data, frames) => { for (var i = 0; i < frames * 2; i++) loud = Math.Max(loud, Math.Abs((int)data[i])); };
            }
            var many = 0;
            void Run(int n)
            {
                for (var i = 0; i < n && !core.Ended; i++, many++)
                {
                    var t = many % 240;
                    core.Held[0] = many < 600 ? 0 : t is < 8 or >= 20 and < 28 ? 1 << (int)Button.Select : t is >= 60 and < 68 ? 1 << (int)Button.Start : t % 30 is > 20 and < 26 ? 1 << (int)Button.B : 0;
                    core.Run();
                }
            }
            void Shot(string what)
            {
                if (Environment.GetEnvironmentVariable("RETRO_SHOTS") is not { } to || size.W == 0) return;
                var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(BitmapSource.Create(size.W, size.H, 96, 96, PixelFormats.Bgr32, null, picture, size.W * 4)) } };
                using var f = File.Create(Path.Combine(to, set + "_" + what + ".png"));
                png.Save(f);
            }
            clock.Restart();
            Run(1500);
            Shot("a");
            var fast = 1500 / clock.Elapsed.TotalSeconds;
            clock.Restart();
            var state = core.Save();
            var took = clock.ElapsedMilliseconds;
            Run(120);
            var back = state.Length > 0 && core.Restore(state);
            Run(30);
            Shot("b");
            say.WriteLine($"{set}: starts in {start} ms, {size.W}x{size.H} shape {core.Aspect:0.00}, {core.Fps:0.00}/s, runs {fast:0}/s, loud {loud}, place {state.Length >> 10} KB in {took} ms, back {back}, ended {core.Ended}");
            if (!back || core.Ended) bad.Add(set);
            core.Close();
            if (Directory.GetFiles(saves, "*", SearchOption.AllDirectories) is { Length: > 0 } kept) say.WriteLine("  " + string.Join(", ", kept.Select(f => Path.GetRelativePath(saves, f))));
        }
        Assert.Empty(bad);
    }
}
