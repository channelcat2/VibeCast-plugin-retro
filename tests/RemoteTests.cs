using System.IO;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>The controllers of the Wii.</summary>
public class RemoteTests
{
    private static Game Named(string title) => new(title, @"C:\none.wbfs", null, 0, 1) { Title = title, Console = GameSystem.Of(Remote.Id)! };

    [Theory]
    [InlineData("Super Mario Galaxy", Remote.Nunchuk, Remote.Point), InlineData("Mario Kart Wii", Remote.Classic, Remote.Point), InlineData("New Super Mario Bros. Wii", Remote.Sideways, Remote.Point)]
    [InlineData("Wii Sports", Remote.Upright, Remote.Swing), InlineData("Super Smash Bros. Brawl", Remote.Cube, Remote.Point), InlineData("Red Steel 2", Remote.Nunchuk, Remote.Swing)]
    public void EachGameGetsTheControllerItIsBestPlayedWith(string title, string kind, string use)
    {
        var (g, s) = (Named(title), new GameSettings());
        Assert.Equal((kind, use), (Remote.KindOf(g, s), Remote.UseOf(g, s)));
        // What was chosen counts for more, and what nobody knows does not count.
        Assert.Equal(Remote.Upright, Remote.KindOf(g, new() { Port1 = Remote.Upright }));
        Assert.Equal(kind, Remote.KindOf(g, new() { Port1 = "scope" }));
        Assert.Equal(Remote.Tilt, Remote.UseOf(g, new() { Aim = Remote.Tilt }));
    }

    [Fact]
    public void TheStickMovesThePointerAndItStays()
    {
        var at = (X: 0f, Y: 0f);
        for (var i = 0; i < 30; i++) at = Remote.Aim(at, 1, 0, 0, Remote.Nunchuk, Remote.Point, 60);
        Assert.InRange(at.X, 0.8f, 1);
        Assert.Equal(at, Remote.Aim(at, 0, 0, 0, Remote.Nunchuk, Remote.Point, 60));
        // It goes no farther than the edge, tilts while the other use is held, and a controller without a pointer has none.
        for (var i = 0; i < 100; i++) at = Remote.Aim(at, 1, 1, 0, Remote.Nunchuk, Remote.Point, 60);
        Assert.Equal((1f, 1f), at);
        Assert.Equal(at, Remote.Aim(at, -1, 0, 1 << (int)Remote.Other, Remote.Nunchuk, Remote.Point, 60));
        Assert.Equal(at, Remote.Aim(at, -1, 0, 0, Remote.Classic, Remote.Point, 60));
        // When it swings by itself, it points while the button is held.
        Assert.Equal(at, Remote.Aim(at, -1, 0, 0, Remote.Upright, Remote.Swing, 60));
        Assert.True(Remote.Aim(at, -1, 0, 1 << (int)Remote.Other, Remote.Upright, Remote.Swing, 60).X < 1);
    }

    [Fact]
    public void TheEmulatorFindsAPartForEachOfTheFour()
    {
        foreach (var (kind, _) in Remote.Kinds)
            foreach (var (use, _) in Remote.Uses)
            {
                var lines = Remote.Write(kind, use).Split('\n');
                Assert.Equal(["[Wiimote1]", "[Wiimote2]", "[Wiimote3]", "[Wiimote4]"], lines.Where(l => l.StartsWith('[')));
                foreach (var part in string.Join('\n', lines).Split("[Wiimote").Skip(1).Select(p => p.Split('\n').Skip(1).Where(l => l.Length > 0).ToList()))
                {
                    Assert.Equal(part.Count, part.Select(l => l.Split(" = ")[0]).Distinct().Count());
                    Assert.All(part, l => Assert.Equal(0, l.Count(c => c == '`') % 2));
                }
            }
        Assert.Contains("Extension = Nunchuk", Remote.Write(Remote.Nunchuk, Remote.Point));
        Assert.Contains("Options/Sideways Wiimote = True", Remote.Write(Remote.Sideways, Remote.Point));
    }

    [Theory]
    [InlineData("Mario Kart: Double Dash!!", "enabled"), InlineData("Mario Kart - Double Dash!!", "enabled"), InlineData("Super Smash Bros. Melee", "disabled")]
    public void OnlyDoubleDashShowsItsPicturesAsSoonAsTheyAreDrawn(string title, string now)
    {
        var game = new Game(title, @"C:\none.rvz", null, 0, 1) { Title = title, Console = GameSystem.Of("gc")! };
        Assert.Equal(now, Fit.Options(game, new())["dolphin_immediate_xfb"]);
        // It is told for every game, for the one before may have had it.
        Assert.Equal("disabled", Fit.Options(Named("Mario Kart Wii"), new())["dolphin_immediate_xfb"]);
    }

    [Fact]
    public void AnotherControllerIsReadWhileTheGameRuns()
    {
        var o = Remote.Options(Named("Super Mario Galaxy"), new()).ToDictionary();
        Remote.Turn(o, false);
        var first = o["dolphin_wiimote_default_device"];
        Remote.Turn(o, true);
        Assert.NotEqual(first, o["dolphin_wiimote_default_device"]);
        o[Remote.Kind] = Remote.Cube;
        Remote.Turn(o, true);
        Assert.Equal("gamecube", o["dolphin_wiimote_default_device"]);
    }

    [Theory]
    [InlineData("User/Wii/title/00010000/524d4345/data/rksys.dat", true), InlineData(@"User\Wii\title\00010001\57523945\data\save.bin", true)]
    [InlineData("User/Wii/title/00000001/00000002/data/setting.txt", false), InlineData("User/Wii/shared2/sys/SYSCONF", false), InlineData("User/Wii/title/00010000/524d4345/content/title.tmd", false)]
    public void OnlyWhatGamesSavedGoesToTheServer(string file, bool saved) => Assert.Equal(saved, SaveSync.OfWii(file));
}
