using System.IO;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>What an emulator is told about the buttons, by one that only repeats it. See asks/asks.c.</summary>
[Collection("One emulator at a time")]
public unsafe class ControllerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("retro asks ").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    /// <summary>
    /// The emulator of the PlayStation 2 asks for all buttons at once, and heard that none was held. The others came anyway, as it also asks how far each is
    /// pressed, but Start, Select, L3 and R3 did nothing in any of its games.
    /// </summary>
    [Theory]
    [InlineData("asks_libretro.dll", false)] // Inside of VibeCast.
    [InlineData("pcsx2_libretro.dll", true)] // In a program of its own, which goes by the name.
    public void Every_button_arrives_also_when_all_are_asked_for_at_once(string name, bool apart)
    {
        // One that runs inside stays loaded, so it can't be in a folder that goes away.
        var library = Path.Combine(AppContext.BaseDirectory, "asks", "asks_libretro.dll");
        if (apart)
        {
            File.Copy(library, library = Path.Combine(_folder, name));
            File.Copy(Path.Combine(AppContext.BaseDirectory, "retro_player.exe"), Path.Combine(_folder, "retro_player.exe"));
        }
        var rom = Path.Combine(_folder, "game.asks");
        File.WriteAllBytes(rom, new byte[0x8000]);
        var core = Core.Load(library, rom, _folder, _folder, new Dictionary<string, string>(), Device.Controller, Device.Controller);
        Assert.NotNull(core);
        try
        {
            Assert.Equal(apart, core is Apart);
            var (all, each) = (0, 0);
            core.OnSound = (data, _) => (all, each) = ((ushort)data[0], (ushort)data[1]);
            for (var b = 0; b < 16; b++)
            {
                core.Held[0] = 1 << b;
                core.Run();
                Assert.Equal(((Button)b, 1 << b, 1 << b), ((Button)b, all, each));
            }
            core.Held[0] = 0;
            core.Run();
            Assert.Equal((0, 0), (all, each));
        }
        finally { core.Close(); }
    }
}
