using VibeCast.Core;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>The mouse of a computer with the buttons of a remote.</summary>
public sealed class RemotePointerTests
{
    private readonly RemotePointer _p = new();
    private long _now = 10000;
    private double _at;

    /// <summary>So many milliseconds of pictures, 70 a second.</summary>
    private List<(int X, int Y, bool Left, bool Right)> Run(int ms, double fps = 70)
    {
        List<(int, int, bool, bool)> all = [];
        for (var end = _now + ms; _now < end;)
        {
            _at += 1000 / fps;
            if (_at < 1) continue;
            _now += (long)_at; _at -= (long)_at;
            all.Add(_p.Step(1 / fps, _now));
        }
        return all;
    }
    private static (int X, int Y) Sum(IEnumerable<(int X, int Y, bool, bool)> all) => (all.Sum(a => a.X), all.Sum(a => a.Y));

    [Theory]
    [InlineData(0)] [InlineData(15)] [InlineData(40)] [InlineData(80)]
    public void ATapIsAlwaysTheSameSmallStep(int held)
    {
        for (var i = 0; i < 5; i++)
        {
            _p.Hold(Nav.Right, true, _now);
            var first = Run(held);
            _p.Hold(Nav.Right, false, _now);
            Assert.Equal((4, 0), Sum([.. first, .. Run(250)]));
        }
    }

    [Theory]
    [InlineData(60)] [InlineData(70)] [InlineData(50)]
    public void HeldItStartsAtOnceGetsFasterWithoutAPauseAndStopsAtOnce(double fps)
    {
        _p.Hold(Nav.Left, true, _now);
        var all = Run(1500, fps).Select(a => -a.X).ToList();
        Assert.True(all.Take(3).Sum() >= 1);
        for (var i = 3; i < all.Count; i++) { Assert.True(all[i] >= all[i - 1] - 1); if (i > 5) Assert.True(all.Skip(i - 5).Take(5).Sum() > 0); }
        Assert.InRange(all.Sum(), 550, 900); // Once across the screen.
        _p.Hold(Nav.Left, false, _now);
        Assert.Equal((0, 0), Sum(Run(300)));
        Assert.All(Run(50), a => Assert.Equal((0, 0, false, false), a));
    }

    [Theory]
    [InlineData(0)] [InlineData(40)]
    public void FromOneDirectionToTheNextItGoesInACurve(int between)
    {
        _p.Hold(Nav.Right, true, _now);
        Run(700);
        _p.Hold(Nav.Right, false, _now);
        Run(between);
        _p.Hold(Nav.Down, true, _now);
        var curve = Run(120);
        Assert.Contains(curve, a => a.X > 0 && a.Y > 0);
        Assert.True(Sum(curve).Y > 8);
        Run(300);
        Assert.Equal(0, Sum(Run(100)).X);
    }

    [Fact]
    public void AfterALongWayATapIsSmallAgain()
    {
        _p.Hold(Nav.Right, true, _now); Run(900); _p.Hold(Nav.Right, false, _now); Run(200);
        _p.Hold(Nav.Down, true, _now); var first = Run(60); _p.Hold(Nav.Down, false, _now);
        Assert.Equal((0, 4), Sum([.. first, .. Run(300)]));
        _p.Hold(Nav.Right, true, _now); Run(500); _p.Hold(Nav.Left, true, _now); _p.Hold(Nav.Right, false, _now); // And back at once.
        Assert.InRange(Sum(Run(100)).X, -8, 1);
    }

    [Fact]
    public void TwoDirectionsAtOnceAreDiagonal()
    {
        _p.Hold(Nav.Right, true, _now); _p.Hold(Nav.Down, true, _now);
        Run(400);
        var (x, y) = Sum(Run(400));
        Assert.True(x > 50);
        Assert.InRange(x - y, -2, 2);
    }

    [Fact]
    public void OkClicksAndAShortOneIsStillSeen()
    {
        _p.Hold(Nav.Select, true, _now);
        Assert.True(Run(15)[0].Left);
        Assert.False(_p.Hold(Nav.Select, false, _now));
        var after = Run(300);
        Assert.InRange(after.Count(a => a.Left), 4, 7);
        Assert.False(after[^1].Left);
    }

    [Fact]
    public void HeldOkDragsUntilTheNextOk()
    {
        _p.Hold(Nav.Select, true, _now); Run(600);
        Assert.True(_p.Hold(Nav.Select, false, _now));
        _p.Hold(Nav.Right, true, _now); Assert.All(Run(500), a => Assert.True(a.Left)); _p.Hold(Nav.Right, false, _now);
        Assert.All(Run(500), a => Assert.True(a.Left));
        _p.Hold(Nav.Select, true, _now);
        Assert.All(Run(600), a => Assert.False(a.Left)); // Also when that one is held long.
        Assert.False(_p.Hold(Nav.Select, false, _now));
        Assert.All(Run(100), a => Assert.False(a.Left));
        // A remote that knows two buttons: OK is held all the way, and letting go of it drops.
        _p.Hold(Nav.Select, true, _now); Run(100); _p.Hold(Nav.Down, true, _now); Run(600); _p.Hold(Nav.Down, false, _now); Assert.True(Run(100)[^1].Left);
        Assert.False(_p.Hold(Nav.Select, false, _now));
        Assert.False(Run(100)[^1].Left);
    }

    [Fact]
    public void RightClicksComeOneAfterTheOther()
    {
        _p.RightClick(_now); _p.RightClick(_now);
        var all = Run(500).Select(a => a.Right).ToList();
        Assert.Equal(2, all.Where((r, i) => r && (i == 0 || !all[i - 1])).Count());
        Assert.False(all[^1]);
    }

    [Fact]
    public void ARemoteThatOnlyTellsOfPressesGlidesTooAndStops()
    {
        _p.Press(Nav.Right, _now);
        Assert.Equal((8, 0), Sum(Run(400)));
        for (var i = 0; i < 10; i++) { _p.Press(Nav.Right, _now); Assert.True(Sum(Run(90)).X > 0); }
        Run(200);
        Assert.Equal((0, 0), Sum(Run(300)));
        Assert.True(_p.Toggle()); Assert.True(Run(30)[0].Left);
        _p.Press(Nav.Select, _now); Assert.False(Run(30)[0].Left);
        _p.Press(Nav.Select, _now); Assert.True(Run(30)[0].Left);
    }

    [Fact]
    public void AMenuLetsGoOfEverything()
    {
        _p.Hold(Nav.Select, true, _now); Run(600); _p.Hold(Nav.Select, false, _now); _p.Hold(Nav.Up, true, _now); Run(100);
        _p.Clear();
        Assert.All(Run(300), a => Assert.Equal((0, 0, false, false), a));
        Assert.False(_p.Hold(Nav.Up, false, _now)); // What was held is let go of later.
        Assert.All(Run(100), a => Assert.Equal((0, 0, false, false), a));
    }

    private static Game Dos(string name, string? genre, int? year) => Game.Of("x.zip", null, 1, 1, null, null, GameSystem.Of("dos"), name) with { Fact = new Fact { Name = name, Genre = genre, Year = year } };

    [Theory]
    [InlineData("King's Quest V: Absence Makes the Heart Go Yonder!", "Adventure", 1990, true)]
    [InlineData("King's Quest IV: The Perils of Rosella", "Adventure", 1988, false)]
    [InlineData("King's Quest VII: The Princeless Bride", null, 1994, true)]
    [InlineData("7th Guest, The", null, 1993, true)]
    [InlineData("Putt-Putt's Fun Pack", "Action", 1994, true)]
    [InlineData("SimCity", "Simulation", 1989, true)]
    [InlineData("Dune", "Adventure", 1992, true)]
    [InlineData("Doom II", null, null, false)]
    [InlineData("Duke Nukem 3D", "Action", 1996, false)]
    [InlineData("Lost Vikings, The", "Action", 1993, false)]
    [InlineData("MechWarrior", "Action", 1989, false)]
    [InlineData("Gloom", "Action", 1995, false)]
    public void GamesWithAMouseAreKnown(string name, string? genre, int? year, bool mouse)
    {
        var g = Dos(name, genre, year);
        Assert.Equal(mouse, RemotePointer.For(g, new()));
        Assert.Equal(mouse, RemotePointer.Rights(g, new()));
        Assert.True(RemotePointer.For(g, new() { Remote = RemotePointer.MouseOnly }));
        Assert.False(RemotePointer.Rights(g, new() { Remote = RemotePointer.MouseOnly }));
        Assert.False(RemotePointer.For(g, new() { Remote = RemotePointer.Keys }));
    }
}
