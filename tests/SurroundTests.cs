using System.IO;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>The surround that games have themselves: which of them get it, and the way of six channels out of an emulator. See asks/asks.c.</summary>
[Collection("One emulator at a time")]
public class SurroundTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("retro surround ").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    private static readonly SoundChoice Plain = new();
    private static Game On(string console) => new("Some game", @"C:\none.bin", null, 0, 1) { Title = "Some game", Console = GameSystem.Of(console)! };

    [Theory]
    [InlineData("xbox", "xemu_audio_channels", "5.1"), InlineData("x360", "xenia_audio_channels", "5.1"), InlineData("ps3", "rpcs3_audio_format", "surround_5_1"), InlineData("wiiu", "cemu_audio_channels", "surround")]
    public void Consoles_with_real_surround_are_asked_for_it(string console, string option, string value)
    {
        var (s, g) = (new RetroSettings(), On(console));
        Assert.Equal(new Around.Plan(true, true, Audio.Hidden.No), Around.For(s, g, Plain, false));
        Assert.Equal(value, Around.Asked([], g, true)[option]);
        Assert.Equal("stereo", Around.Asked([], g, false)[option]);
        s.Surround = Around.Off;
        Assert.Equal(new Around.Plan(false, false, Audio.Hidden.No), Around.For(s, g, Plain, false));
    }

    [Theory]
    [InlineData("snes"), InlineData("genesis"), InlineData("n64"), InlineData("psx"), InlineData("ps2"), InlineData("gc"), InlineData("wii"), InlineData("dc")]
    public void The_others_play_as_they_are_until_surround_is_heard(string console)
    {
        var (s, g) = (new RetroSettings(), On(console));
        var six = console == "wii"; // Its games go by the setting of the console.
        Assert.Equal(new Around.Plan(false, six, Audio.Hidden.Look), Around.For(s, g, Plain, false));
        s.Of(g).Surround = true;
        Assert.Equal(new Around.Plan(true, six, Audio.Hidden.Yes), Around.For(s, g, Plain, false));
        // An old speaker had nothing around it, and what was chosen for the game counts for more than what was chosen for all.
        Assert.Equal(new Around.Plan(false, false, Audio.Hidden.No), Around.For(s, g, Plain, true));
        s.Of(g).Settings.Surround = Around.Off;
        Assert.Equal(new Around.Plan(false, false, Audio.Hidden.No), Around.For(s, g, Plain, false));
        (s.Of(g).Surround, s.Surround, s.Of(g).Settings.Surround) = (null, Around.Off, Around.On);
        Assert.Equal(new Around.Plan(true, six, Audio.Hidden.Yes), Around.For(s, g, Plain, false));
        Assert.Equal(six, Around.Asked([], g, true).Count == 1);
    }

    [Fact]
    public void Consoles_with_one_speaker_have_nothing_to_choose() => Assert.All(new[] { "nes", "gb", "gba", "sms" }, c => Assert.False(Around.Possible(GameSystem.Of(c)!)));

    [Theory]
    [InlineData("6", 1000, 2000, 3000, 4000, 5000, 6000)]
    [InlineData("8", 1000, 2000, 3000, 4000, 8400, 9800)] // The two at the sides and the two at the rear become one pair, each a little softer.
    public unsafe void All_channels_arrive_at_their_speakers(string channels, params int[] expected)
    {
        // It goes by the name whether an emulator runs in a program of its own.
        var library = Path.Combine(_folder, "xemu_libretro.dll");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "asks", "asks_libretro.dll"), library);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "retro_player.exe"), Path.Combine(_folder, "retro_player.exe"));
        var rom = Path.Combine(_folder, "game.asks");
        File.WriteAllBytes(rom, new byte[0x8000]);
        var core = Core.Load(library, rom, _folder, _folder, new Dictionary<string, string> { ["asks_channels"] = channels }, Device.Controller, Device.Controller);
        Assert.NotNull(core);
        try
        {
            var (heard, frames, stereo) = (new int[6], 0, 0);
            core.OnWide = (data, n) => { frames = n; for (var i = 0; i < 6; i++) heard[i] = data[(n - 1) * 6 + i]; };
            core.OnSound = (_, n) => stereo += n;
            core.Run();
            Assert.Equal((800, 800), (frames, stereo)); // Beside them there is stereo, for whoever listens from far.
            for (var i = 0; i < 6; i++) Assert.InRange(heard[i], expected[i] - 3, expected[i] + 3);
        }
        finally { core.Close(); }
    }

    [Fact]
    public void The_Wii_is_set_to_surround_and_back()
    {
        var file = Path.Combine(_folder, "sys", "SYSCONF");
        Remote.Speak(file, true);
        var made = File.ReadAllBytes(file);
        Assert.Equal(0x4000, made.Length);
        Assert.Equal("SCv0"u8, made.AsSpan(0, 4));
        Assert.Equal("SCed"u8, made.AsSpan(0x3FFC));
        // Each part is where the list at the beginning says, and the next one follows it.
        int Two(int at) => made[at] << 8 | made[at + 1];
        var sound = 0;
        for (var i = 0; i < Two(4); i++)
        {
            var at = Two(6 + 2 * i);
            var (kind, length) = (made[at] >> 5, (made[at] & 31) + 1);
            var name = System.Text.Encoding.ASCII.GetString(made, at + 1, length);
            at += 1 + length;
            if (name == "IPL.SND") sound = at;
            at += kind switch { 1 => 2 + Two(at) + 1, 2 => 1 + made[at] + 1, 3 or 7 => 1, 5 => 4, _ => throw new InvalidDataException(name) };
            Assert.Equal(Two(8 + 2 * i), at);
        }
        Assert.Equal(2, made[sound]);
        // Whatever else the console keeps there stays.
        made[0x30] = 77;
        File.WriteAllBytes(file, made);
        Remote.Speak(file, false);
        made[sound] = 1;
        Assert.Equal(made, File.ReadAllBytes(file));
    }
}
