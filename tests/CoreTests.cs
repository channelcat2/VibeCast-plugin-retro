using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;
using Xunit.Abstractions;

namespace VibeCast.Retro.Tests;

/// <summary>
/// Runs the real emulator with a game that may be shared freely, such as the 240p Test Suite: RETRO_ROM names its file.
/// Without one, these only check what needs no game.
/// </summary>
public unsafe class CoreTests(ITestOutputHelper say) : IDisposable
{
    private static readonly string? Rom = Environment.GetEnvironmentVariable("RETRO_ROM");
    private static readonly string Library = Path.Combine(AppContext.BaseDirectory, "bsnes_libretro.dll");
    private readonly string _folder = Directory.CreateTempSubdirectory("retro ü ").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    private byte[] _picture = [];
    private (int W, int H) _size;
    private long _sound, _loud;

    private Core? Load(string rom, Device two = Device.Controller, string? ahead = null)
    {
        var game = Game.Of(rom, null, 0, 0);
        var options = Fit.Options(game, new GameSettings { Ahead = ahead is null ? null : int.Parse(ahead) });
        var core = Core.Load(Library, rom, _folder, _folder, options, Device.Controller, two);
        if (core is null) return null;
        core.OnPicture = (data, w, h, pitch) =>
        {
            _size = (w, h);
            if (_picture.Length != w * h * 4) _picture = new byte[w * h * 4];
            for (var y = 0; y < h; y++) Marshal.Copy(data + y * pitch, _picture, y * w * 4, w * 4);
        };
        core.OnSound = (data, frames) => { _sound += frames; for (var i = 0; i < frames * 2; i++) _loud = Math.Max(_loud, Math.Abs((int)data[i])); };
        return core;
    }

    private void Shot(string name)
    {
        if (Environment.GetEnvironmentVariable("VIBECAST_SHOTS") is not { } to) return;
        using var f = File.Create(Path.Combine(to, name));
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(BitmapSource.Create(_size.W, _size.H, 96, 96, PixelFormats.Bgr32, null, _picture, _size.W * 4)) } };
        png.Save(f);
    }

    [Fact]
    public void A_file_that_is_no_game_is_refused()
    {
        var file = Path.Combine(_folder, "no game.sfc");
        File.WriteAllBytes(file, new byte[100]);
        Assert.Null(Load(file));
        Assert.Null(Load(Path.Combine(_folder, "missing.sfc")));
    }

    [Fact]
    public void A_game_runs_saves_and_goes_back_and_another_one_can_follow()
    {
        if (Rom is null) return;
        var rom = Path.Combine(_folder, "Spiel – ゲーム.sfc"); // Names are not only English.
        File.Copy(Rom, rom);
        for (var round = 0; round < 2; round++)
        {
            _sound = 0;
            var core = Load(rom, round == 0 ? Device.Controller : Device.Multitap, round == 0 ? null : "1")!;
            Assert.NotNull(core);
            Assert.InRange(core.Fps, 60.09, 60.11);
            Assert.Equal(48000, core.SampleRate);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < 300; i++) core.Run();
            say.WriteLine($"300 pictures in {clock.ElapsedMilliseconds} ms, {_size.W}x{_size.H}, aspect {core.Aspect:0.000}, {_sound} samples");
            Assert.Equal((256, 224), _size);
            Assert.InRange(core.Aspect, 1.30, 1.31);
            Assert.True(_picture.Distinct().Count() > 4, "The picture is empty.");
            Shot($"core{round}.png");
            Assert.InRange(_sound, 300 * 780, 300 * 820);

            var state = core.Save();
            var before = _picture.ToArray();
            say.WriteLine($"a state has {state.Length >> 10} KB");
            // Down and then A opens something in its menu.
            for (var i = 0; i < 120; i++) { core.Held[0] = i is > 10 and < 14 ? 1 << (int)Button.Down : i is > 40 and < 44 ? 1 << (int)Button.A : 0; core.Run(); }
            Shot($"core{round}b.png");
            Assert.NotEqual(before, _picture);
            Assert.True(core.Restore(state));
            for (var i = 0; i < 2; i++) core.Run();
            Assert.Equal(before, _picture);
            Assert.False(core.Restore(state[..^5]));
            core.Close();
        }
    }
}
