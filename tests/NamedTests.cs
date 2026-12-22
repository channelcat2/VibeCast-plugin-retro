using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>Cartridge games whose contents are in no list are told by the name of their file.</summary>
public class NamedTests
{
    [Theory]
    [InlineData("Mario Party (U) [!].z64", 0xF6FD4BB2, "Mario Party (USA)")]
    [InlineData("Mario Party 2 (U) [!].z64", 0x0D3961AC, "Mario Party 2 (USA)")]
    [InlineData("Mario Party.z64", 1, "Mario Party (USA)")]
    [InlineData("Mario Party 1.n64", 1, "Mario Party (USA)")]
    [InlineData("mario_party_2.v64", 1, "Mario Party 2 (USA)")]
    [InlineData("Mario Party (J).z64", 1, "Mario Party (Japan)")]
    [InlineData("Mario Party 3 (E).z64", 1, "Mario Party 3 (Europe) (En,Fr,De,Es)")]
    [InlineData("007 - GoldenEye.v64", 1, "GoldenEye 007 (USA)")]
    [InlineData("DOOM64.V64", 1, "Doom 64 (USA)")]
    [InlineData("Charlie Blast_s Territory (U) [!].z64", 1, "Charlie Blast's Territory (USA)")]
    [InlineData("Mario Party 9 (U).z64", 1, null)]
    [InlineData("Mario Party Homebrew.z64", 1, null)]
    public void ANameIsEnough(string file, uint crc, string? expected)
    {
        var g = Game.Of(file, null, crc, 1);
        Assert.Equal(expected, g.Fact?.Name);
        Assert.Equal(expected is not null, g.ByName);
        if (expected is null) return;
        Assert.NotNull(g.Fact!.Box);
        Assert.NotNull(g.Fact.Developer);
    }

    [Xunit.Fact]
    public void ContentsAreSurerThanTheName()
    {
        var g = Game.Of("Mario Party 2 (U).z64", null, 0x4D60ABE5, 1);
        Assert.Equal(("Mario Party (USA)", false), (g.Fact!.Name, g.ByName));
    }

    [Xunit.Fact]
    public void TheFileSaysWhichVersionItIs()
    {
        var g = Game.Of("Mario Party (U) (V1.2) [!].z64", null, 1, 1);
        Assert.Equal(("Mario Party", "USA, V1.2"), (g.Title, g.Tags));
    }

    /// <summary>What a game looks like in the list of a person: every name of every list has to lead back to the same title.</summary>
    [Theory, InlineData("n64"), InlineData("snes"), InlineData("genesis"), InlineData("nes"), InlineData("gba")]
    public void EveryNameLeadsToItsOwnGame(string id)
    {
        var facts = Facts.Of(GameSystem.Of(id)!);
        foreach (var f in facts.Games.Values.DistinctBy(f => f.Name))
            Assert.Equal(Dos.Plain(Game.Split(f.Name).Title).Replace(" ", ""), Dos.Plain(Game.Split(facts.Alike(f.Name)!.Name).Title).Replace(" ", ""));
    }
}
