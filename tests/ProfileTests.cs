using System.IO;
using Xunit;

namespace VibeCast.Retro.Tests;

public sealed class ProfileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("retro-profiles").FullName;
    private string Theirs(string id) => Directory.CreateDirectory(Path.Combine(_folder, id)).FullName;
    private static void Quiet(string line) => throw new InvalidOperationException(line);
    public void Dispose() => Directory.Delete(_folder, true);

    /// <summary>What was there stays that of the first profile. Another one begins anew, but on the same PC.</summary>
    [Fact]
    public void EachProfileHasItsOwn()
    {
        var game = Game.Of("x.sfc", null, 7, 1);
        var s = RetroSettings.Load(_folder, Quiet);
        (s.Folder, s.RoomSkin, s.View, s.SavesOf) = (@"D:\Games", "arcade", GamesScreen.List, "ann");
        s.Of(game).Seconds = 90;
        s.Save();

        s.Use(Theirs("b"), Quiet);
        Assert.Equal((@"D:\Games", new RetroSettings().RoomSkin, GamesScreen.Room, "ann"), (s.Folder, s.RoomSkin, s.View, s.SavesOf));
        Assert.Empty(s.Games);
        (s.Folder, s.RoomSkin) = (@"E:\Games", "cabin");
        s.Of(game).Seconds = 5;
        s.Save();

        // The plugin starts while the other one is in use.
        s = RetroSettings.Load(_folder, Quiet);
        Assert.Equal((@"E:\Games", "arcade", 90L), (s.Folder, s.RoomSkin, s.Of(game).Seconds));
        s.Use(Theirs("b"), Quiet);
        Assert.Equal((@"E:\Games", "cabin", 5L), (s.Folder, s.RoomSkin, s.Of(game).Seconds));

        s.Use(Theirs("c"), Quiet);
        Assert.Empty(s.Games);
        s.Use(null, Quiet);
        Assert.Equal((@"E:\Games", "arcade", GamesScreen.List, 90L), (s.Folder, s.RoomSkin, s.View, s.Of(game).Seconds));
        s.RoomSkin = "space";
        s.Save();
        s.Use(Theirs("b"), Quiet);
        Assert.Equal("cabin", s.RoomSkin);
        Assert.Equal("space", RetroSettings.Load(_folder, Quiet).RoomSkin);
    }

    /// <summary>Settings that can't be read are those of one profile only.</summary>
    [Fact]
    public void ADamagedFileHarmsNobodyElse()
    {
        var s = RetroSettings.Load(_folder, Quiet);
        s.RoomSkin = "arcade";
        s.Save();
        File.WriteAllText(Path.Combine(Theirs("b"), "settings.json"), "{ \"RoomSkin\":");
        s.Use(Theirs("b"), _ => { });
        s.RoomSkin = "cabin";
        s.Save();
        s.Use(null, Quiet);
        Assert.Equal("arcade", s.RoomSkin);
        Assert.True(File.Exists(Path.Combine(Theirs("b"), "settings.json.bad")));
    }
}
