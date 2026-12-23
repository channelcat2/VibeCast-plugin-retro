using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>Cartridge games whose contents are in no list are told by the name of their file.</summary>
public class NamedTests
{
    [Theory]
    [InlineData("Metal Gear Solid (Disc 1)", "Metal Gear Solid (USA) (Disc 1)")]
    [InlineData("Tony Hawk's Pro Skater 2", "Tony Hawk's Pro Skater 2 (USA)")]
    [InlineData("Star Ocean - The Second Story (Disc 1)", "Star Ocean - The Second Story (USA) (Disc 1)")]
    [InlineData("Silent Hill", "Silent Hill (USA)")]
    [InlineData("Silent Hill 9", null)]
    public void SoIsThatOfADisc(string name, string? expected)
    {
        var g = Game.Of(name + ".chd", null, 1, 1, null, null, GameSystem.Of("psx"));
        Assert.Equal(expected, g.Fact?.Name);
        if (expected is null) return;
        Assert.NotEmpty(Art.Boxes(g));
        Assert.NotNull(Room.Stickers.Address(g));
        Assert.Equal("psx", DiscFile.ByName(name, "psx", "ps2"));
        Assert.DoesNotContain("Disc", Game.Of(name + ".chd", null, 1, 1, null, ["a", "b"], GameSystem.Of("psx")).Tags);
    }

    [Fact]
    public void AGameForDosIsKnownWithoutItsSmallWords() =>
        Assert.StartsWith("Leisure Suit Larry 1", Facts.Of(GameSystem.Of("dos")!).Like("Leisure Suit Larry 1: Land of the Lounge Lizards")?.Name);

    [Theory]
    [InlineData("genesis", "76F2BED8")] // Davis Cup II, a prototype.
    [InlineData("genesis", "A33EB522")]
    [InlineData("genesis", "5DF93F11")]
    [InlineData("snes", "240442EA")]
    [InlineData("snes", "126E876F")]
    [InlineData("snes", "366D9177")]
    public void APrototypeHasABoxFromTheSecondPlace(string console, string crc) =>
        Assert.Contains("launchbox", Assert.Single(Art.Boxes(Game.Example(GameSystem.Of(console)!, crc))));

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
