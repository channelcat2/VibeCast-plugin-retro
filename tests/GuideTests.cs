using System.IO;
using System.Text.Json;
using VibeCast.Retro;
using Xunit;

/// <summary>Game guides, and the pages one was last at.</summary>
public class GuideTests
{
    [Theory]
    [InlineData("https://strategywiki.org/wiki/Metroid", true), InlineData("https://www.strategywiki.org/", true)]
    [InlineData("http://strategywiki.org/wiki/Metroid", false), InlineData("https://strategywiki.org.example.com/", false), InlineData("https://notstrategywiki.org/", false)]
    [InlineData("https://strategywiki.org@example.com/", false), InlineData("https://someone@strategywiki.org/", false), InlineData("file:///C:/Games/Metroid%20guide.txt", false)]
    [InlineData("javascript:alert(1)", false), InlineData("about:blank", false), InlineData("", false)]
    public void OnlyTheSiteIsShown(string address, bool fits) => Assert.Equal(fits, GuideScreen.Fits(address, null));

    [Fact]
    public void OfFilesOnlyTheGuideIsShown()
    {
        var file = "file:///C:/Games/Metroid%20guide.html";
        Assert.True(GuideScreen.Fits(file, file));
        Assert.True(GuideScreen.Fits(file + "#boss", file));
        Assert.False(GuideScreen.Fits("file:///C:/Games/Other.html", file));
        Assert.False(GuideScreen.Fits("https://strategywiki.org/", file));
    }

    [Fact]
    public void AddressesOfTheSite()
    {
        Assert.Equal("https://strategywiki.org/wiki/Special:Search?search=Q%2Abert%20%26%20more&go=Go", GuideScreen.Search("Q*bert & more"));
        Assert.Equal("https://strategywiki.org/wiki/Metroid/Table_of_Contents", GuideScreen.Contents("https://strategywiki.org/wiki/Metroid/Walkthrough/Brinstar?x=1#y"));
        Assert.Null(GuideScreen.Contents("https://strategywiki.org/wiki/Special:Search?search=x"));
        Assert.Null(GuideScreen.Contents("https://strategywiki.org/"));
    }

    [Theory]
    [InlineData("""{"at":7,"part":0.25}""", 7, 0.25), InlineData("""{"at":0,"part":0}""", 0, 0.0)]
    [InlineData("""{"at":-1,"part":0}""", -1, 0.0), InlineData("""{"at":1,"part":2}""", -1, 0.0), InlineData("""{"at":"1","part":0}""", -1, 0.0), InlineData("""{"at":1.5,"part":0}""", -1, 0.0)]
    [InlineData("""{"at":1}""", -1, 0.0), InlineData("[1]", -1, 0.0), InlineData("null", -1, 0.0), InlineData("nonsense", -1, 0.0)]
    public void WhatAPageSaysIsChecked(string said, int at, double part) => Assert.Equal(at < 0 ? null : new GuidePlace("a", at, part), GuideScreen.Read("a", said));

    [Fact]
    public void PlacesAreKept()
    {
        var was = new GameRecord { ManualLeaf = 3, GuideLeaf = 5, Guide = new("https://strategywiki.org/wiki/Metroid", 12, 0.5), OwnGuide = new("file:///C:/a.txt", 0, 0.75) };
        var now = JsonSerializer.Deserialize<GameRecord>(JsonSerializer.Serialize(was))!;
        Assert.Equal((was.ManualLeaf, was.GuideLeaf, was.Guide, was.OwnGuide), (now.ManualLeaf, now.GuideLeaf, now.Guide, now.OwnGuide));
    }

    [Theory, InlineData(0, 0), InlineData(3, 3), InlineData(99, 8), InlineData(-4, 0)]
    public void AManualOpensAtItsPage(int from, int at)
    {
        var held = new Holding(Wish.Manual, default);
        held.Bring(16, 0.7, from);
        Assert.Equal(at, held.Leaf);
    }

    [Fact]
    public void AGuideOfOnesOwn()
    {
        var folder = Directory.CreateTempSubdirectory("vibecast-guide");
        try
        {
            var game = Path.Combine(folder.FullName, "Metroid (USA).nes");
            var g = Game.Of(game, null, 1, 1, null, null, GameSystem.Of("nes"));
            File.WriteAllText(game, "");
            File.WriteAllText(Path.Combine(folder.FullName, "Metroid (USA).pdf"), "");
            Assert.Null(Papers.OwnGuide(g));
            foreach (var kind in new[] { ".html", ".txt", ".pdf" })
            {
                var file = Path.Combine(folder.FullName, "Metroid (USA) guide" + kind);
                File.WriteAllText(file, "");
                Assert.Equal(file, Papers.OwnGuide(g));
            }
        }
        finally { folder.Delete(true); }
    }
}
