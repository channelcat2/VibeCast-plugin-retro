using System.IO;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>What an emulator is told about the buttons, by one that only repeats it. See asks/asks.c.</summary>
[Collection("One emulator at a time")]
public class ControllerTests : IDisposable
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
    public unsafe void Every_button_arrives_also_when_all_are_asked_for_at_once(string name, bool apart)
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

            // How far a trigger is pressed, and all the way for what can only say that it is held.
            var far = (L: 0, R: 0);
            core.OnSound = (data, _) => far = (data[2], data[3]);
            (int, int) Asked(int held, float l, float r) { (core.Held[0], core.Triggers[0]) = (held, (l, r)); core.Run(); return far; }
            Assert.Equal((0, (int)(0.2f * 32767)), Asked(0, 0, 0.2f));
            Assert.Equal(((int)(0.5f * 32767), 32767), Asked(1 << (int)Button.L2 | 1 << (int)Button.R2, 0.5f, 1));
            Assert.Equal((32767, 0), Asked(1 << (int)Button.L2, 0, 0));
            Assert.Equal((0, 0), Asked(0, 0, 0));
        }
        finally { core.Close(); }
    }

    /// <summary>Super Mario Sunshine sprays while Mario walks when R is pressed a little, which never came through: a trigger was only held or not.</summary>
    [Fact]
    public void A_trigger_tells_how_far_it_is_pressed()
    {
        var pad = new Pads.Pretended(0) { For = "gc", Sticks = true };
        Assert.Equal((0f, false), (pad.Far(Button.R2), pad.Holds(Button.R2)));
        pad.Partly[Pad.RightTrigger] = 0.02f; // It does not rest at 0.
        Assert.Equal(0, pad.Far(Button.R2));
        pad.Partly[Pad.RightTrigger] = 0.25f;
        Assert.Equal((0.25f, false), (pad.Far(Button.R2), pad.Holds(Button.R2)));
        pad.Partly[Pad.RightTrigger] = 0.6f;
        Assert.Equal((0.6f, true), (pad.Far(Button.R2), pad.Holds(Button.R2)));
        Assert.Equal(0, pad.Far(Button.L2));

        // On another button it is all the way at once.
        pad.Bound = new() { [Button.R2] = [Pad.RightShoulder] };
        pad.Down1.Add(Pad.RightShoulder);
        Assert.Equal(1, pad.Far(Button.R2));
    }

    [Fact]
    public void Triggers_go_to_whoever_runs_the_game()
    {
        Far.Held[] all = [new(1 << (int)Button.R2 | 1, 0.5f, 0, 0, -1, 0, 0.6f), new(1 << (int)Button.L2, 0, 0, 0, 0)];
        Assert.True(Far.Msg.TryPads(Far.Msg.Pads(7, 20, all), out _, out _, out var there));
        Assert.Equal((all[0].Buttons, 0f), (there[0].Buttons, there[0].L));
        Assert.Equal(0.6f, there[0].R, 0.003f);
        // As from a version that does not tell it.
        Assert.Equal((1 << (int)Button.L2, 0f, 0f), (there[1].Buttons, there[1].L, there[1].R));
    }

    /// <summary>From the controller to the emulator, through all that lies between.</summary>
    [Fact]
    public async Task A_light_press_reaches_a_game_of_the_GameCube()
    {
        File.Copy(Path.Combine(AppContext.BaseDirectory, "asks", "asks_libretro.dll"), Path.Combine(_folder, "dolphin_libretro.dll"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "retro_player.exe"), Path.Combine(_folder, "retro_player.exe"));
        var rom = Path.Combine(_folder, "game.iso");
        File.WriteAllBytes(rom, new byte[0x8000]);
        var gc = GameSystem.Of("gc")!;
        var log = new List<string>();
        void Say(string what) { lock (log) log.Add(what); }
        var pad = new Pads.Pretended(0);
        var pads = new Pads(new(), () => false, a => a(), Say, 0);
        pads.Add(pad);
        (pads.For, pads.Sticks) = (gc.Id, gc.Sticks);
        using var window = new TakeOverTests.Unseen();
        using var runner = new Runner(new Session(gc, null, 0, Path.Combine(_folder, "dolphin_libretro.dll"), rom, Directory.CreateDirectory(Path.Combine(_folder, "saves")).FullName, _folder,
            new Dictionary<string, string>(), Device.Controller, Device.Controller, false, 0, null), window.Handle, pads, TakeOverTests.Plain, Say) { Sticks = true };
        async Task Until(int held, float r)
        {
            var (now, end) = ((Held: 0, R: 0f), Environment.TickCount64 + 60_000);
            while (Environment.TickCount64 < end)
            {
                now = await runner.Do(c => (c.Held[0], c.Triggers[0].R));
                if (now == (held, r)) return;
                await Task.Delay(5);
            }
            lock (log) Assert.Fail($"{now} and not {(held, r)}. {string.Join("\n", log)}");
        }
        pad.Partly[Pad.RightTrigger] = 0.2f;
        await Until(0, 0.2f);
        pad.Partly[Pad.RightTrigger] = 0.7f;
        await Until(1 << (int)Button.R2, 0.7f);
        pad.Partly.Clear();
        await Until(0, 0);
    }
}
