using VibeCast.Retro.Room;
using Xunit;

namespace VibeCast.Retro.Tests;

public sealed class RoomTests
{
    private static List<Game> Games(int each) =>
        [.. GameSystem.All.Where(s => Kit.All.ContainsKey(s.Id)).SelectMany(s => Facts.Of(s).Games.Keys.Take(each).Select(crc => Game.Of("x" + s.Endings[0], null, Convert.ToUInt32(crc, 16), 1)))];

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(150)]
    public void EveryGameHasItsPlaceAndCanBeReached(int each)
    {
        var games = Games(each);
        var shelf = new Shelf(games);
        Assert.Equal(games.Select(g => g.Id).Distinct().Order(), shelf.Places.Select(p => p.Game.Id).Distinct().Order());
        Assert.Equal(shelf.Places.Count, shelf.Places.Select(p => (p.Bay, p.Row, p.Column)).Distinct().Count());
        var seen = new HashSet<Place> { shelf.Places[0] };
        var next = new Queue<Place>(seen);
        while (next.TryDequeue(out var p))
            foreach (var way in new[] { Nav.Left, Nav.Right, Nav.Up, Nav.Down, Nav.PageUp, Nav.PageDown })
                if (shelf.Next(p, way) is var n && seen.Add(n)) next.Enqueue(n);
        Assert.Equal(shelf.Places.Count, seen.Count);
    }

    [Fact]
    public void TheRoomAndTheGameTakeTurns()
    {
        var lent = new Lent(null!);
        var woken = 0;
        lent.Bind(() => woken++);
        Assert.True(lent.Look());
        lent.ToGame();
        Assert.False(lent.Room);
        Assert.False(lent.Look());
        // The room asks, but only gets the screen when the game has looked: it may be drawing.
        lent.Ask();
        Assert.False(lent.Room);
        Assert.True(lent.Look());
        Assert.True(lent.Room);
        Assert.Equal(2, woken);
        // A game that stops gives it back in any case.
        lent.ToGame();
        lent.End();
        Assert.True(lent.Room);
    }

    [Fact]
    public void OnlyOldGamesAreDusty()
    {
        var now = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(Room.RoomScreen.Dusty(null, now));
        Assert.True(Room.RoomScreen.Dusty(now.AddDays(-31), now));
        Assert.False(Room.RoomScreen.Dusty(now.AddDays(-29), now));
        Assert.False(Room.RoomScreen.Dusty(now, now));
    }

    [Fact]
    public void ThereIsAlwaysAWayToShowTheGames()
    {
        Assert.Contains(GamesScreen.Views, v => v.Id == new RetroSettings().View);
        Assert.Equal(GamesScreen.Views.Length, GamesScreen.Views.Select(v => v.Id).Distinct().Count());
    }
}
