using System.IO;
using VibeCast.Retro;
using Xunit;

namespace VibeCast.Retro.Tests;

public class PapersTests
{
    private static Game Known(string system, string name) => Game.Example(GameSystem.Of(system)!, Facts.Of(GameSystem.Of(system)!).Games.First(f => f.Value.Name == name).Key);
    private static string Cut(bool folded, params double[] shapes) => string.Join(' ', Booklet.Bound(shapes, folded).Select(p => $"{p.Scan}{(p.Of == 1 ? "" : "lrst"[p.Part])}"));

    [Fact]
    public void WellKnownGamesHaveScans()
    {
        var zelda = Known("snes", "Legend of Zelda, The - A Link to the Past (USA)");
        Assert.All(Enum.GetValues<BoxSide>(), s => Assert.StartsWith("https://images.launchbox-app.com/", Papers.Side(zelda, s)));
        Assert.Equal(("SNESManuals", "Legend of Zelda, The - A Link to the Past (USA).pdf"), Papers.Scanned(zelda));
        Assert.Null(Papers.Scanned(new Game("x", "x.sfc", null, 1, 1)));
        Assert.Null(Papers.Side(new Game("x", "x.sfc", null, 1, 1), BoxSide.Back));
        foreach (var s in GameSystem.All.Where(s => !s.Computer))
        {
            var some = Facts.Of(s).Games.Keys.Select(k => Game.Example(s, k)).ToList();
            Assert.Contains(some, g => Papers.Side(g, BoxSide.Back) is not null);
            Assert.Contains(some, g => Papers.Scanned(g) is not null);
        }
    }

    [Fact]
    public void ScansOfOpenBookletsAreCutIntoPages()
    {
        Assert.Equal("0 1 2 3", Cut(false, 0.7, 0.7, 0.7, 0.7));
        // The cover lay open too: its back is on the left, and comes last.
        Assert.Equal("0r 1l 1r 2l 2r 0l", Cut(true, 1.36, 1.36, 1.36));
        // Pages that lie on their side are whole.
        Assert.Equal("0 1 2", Cut(false, 1.36, 1.36, 1.36));
        Assert.Equal("0r 1l 1r 0l", Cut(false, 2.7, 2.7));
        // A cover by itself, then two and two, and the back.
        Assert.Equal("0 1l 1r 2l 2r 3", Cut(true, 1.36, 2.7, 2.7, 1.34));
        Assert.Equal("0 1l 1r 2l 2r 3", Cut(false, 0.7, 1.4, 1.4, 0.7));
        // One that folds out in between, as in A Link to the Past.
        Assert.Equal("0r 1l 1r 2l 2r 2s 2t 3l 3r 4l 4r 0l", Cut(true, 1.37, 1.37, 2.64, 1.37, 1.5));
    }

    [Fact]
    public void WhatCrossesTheMiddleTellsPagesFromSpreads()
    {
        byte[] Lines(Func<int, bool> on) => [.. Enumerable.Range(0, 300 * 200).Select(i => (byte)(on(i % 300) && i / 300 % 10 < 5 && i % 300 % 4 < 2 ? 0 : 255))];
        Assert.InRange(Booklet.Crossed(Lines(x => x is > 20 and < 280), 300)!.Value, 0.8, 1.2);
        Assert.InRange(Booklet.Crossed(Lines(x => x is > 20 and < 135 or > 165 and < 280), 300)!.Value, 0, 0.1);
        Assert.Null(Booklet.Crossed(Lines(_ => false), 300));
    }

    [Fact]
    public void TheBestFileOfAnItemIsTaken()
    {
        Assert.Equal("GTA.pdf", Papers.Best([("GTA HQ.pdf", 80_000_000), ("GTA.pdf", 9_900_000), ("GTA_text.pdf", 470_000), ("thumb.jpg", 6000)]));
        Assert.Equal("a_text.pdf", Papers.Best([("a.pdf", 102_000_000), ("a_text.pdf", 10_000_000)]));
        Assert.Equal("Manual.pdf", Papers.Best([("Map.pdf", 9_000_000), ("Manual.pdf", 3_000_000)]));
        Assert.Null(Papers.Best([("a.pdf", 200)]));
    }

    [Fact]
    public void OnlyWhatWasUsedLatelyIsKept()
    {
        var folder = Directory.CreateTempSubdirectory("papers").FullName;
        try
        {
            for (var i = 0; i < 4; i++) { Papers.Keep(Path.Combine(folder, $"{i}.pdf"), new byte[100], 1000); File.SetLastWriteTimeUtc(Path.Combine(folder, $"{i}.pdf"), DateTime.UtcNow.AddHours(i - 9)); }
            Assert.True(Papers.Used(Path.Combine(folder, "0.pdf")));
            Papers.Keep(Path.Combine(folder, "4.pdf"), new byte[100], 300);
            Assert.Equal(["0.pdf", "3.pdf", "4.pdf"], Directory.GetFiles(folder).Select(Path.GetFileName).Order());
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void AManualBesideTheGameIsTaken()
    {
        var folder = Directory.CreateTempSubdirectory("papers").FullName;
        try
        {
            var game = new Game("x", Path.Combine(folder, "Some Game.sfc"), null, 1, 1);
            Assert.Null(Papers.Own(game));
            File.WriteAllText(Path.Combine(folder, "Some Game.pdf"), "");
            Assert.Equal(Path.Combine(folder, "Some Game.pdf"), Papers.Own(game));
        }
        finally { Directory.Delete(folder, true); }
    }
}
