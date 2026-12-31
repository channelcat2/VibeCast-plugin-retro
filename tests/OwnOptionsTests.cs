using System.IO;
using Xunit;
using VibeCast.Retro;

namespace VibeCast.Retro.Tests;

public class OwnOptionsTests
{
    private static Dictionary<string, string> Options(string name, GameSettings? settings = null) =>
        Fit.Options(Game.Of(Path.Combine("PlayStation 2", name + ".chd"), null, 0, 0, of: GameSystem.Of("ps2")), settings ?? new());

    [Theory]
    [InlineData("Grand Theft Auto - San Andreas", true)]
    [InlineData("Grand Theft Auto - San Andreas (USA) (v3.00)", true)]
    [InlineData("GTA San Andreas", true)]
    [InlineData("Grand Theft Auto - Vice City", false)]
    [InlineData("TimeSplitters 2", false)]
    [InlineData("Gran Turismo 4", false, true)]
    public void San_Andreas_gets_what_its_sky_needs_and_no_other_game_does(string name, bool own, bool offset = false)
    {
        var options = Options(name);
        Assert.Equal(own, options.GetValueOrDefault("pcsx2_vu_accurate_addsub") == "enabled");
        Assert.Equal(own || offset, options.ContainsKey("pcsx2_half_pixel_offset"));
        Assert.Contains("pcsx2_upscale_multiplier", options.Keys);
    }

    [Theory]
    [InlineData("Katamari Damacy (USA)", true)]
    [InlineData("Grand Theft Auto - San Andreas", true)]
    [InlineData("We Love Katamari", false)]
    public void The_second_processor_has_a_thread_of_its_own_where_that_is_wanted(string name, bool own) =>
        Assert.Equal(own, Options(name).GetValueOrDefault("pcsx2_mtvu") == "enabled");

    [Fact]
    public void Katamari_keeps_the_fixes_of_the_emulators_list() => Assert.DoesNotContain("pcsx2_enable_hw_hacks", Options("Katamari Damacy").Keys);
}
