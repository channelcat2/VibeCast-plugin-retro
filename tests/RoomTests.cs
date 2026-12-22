using System.Numerics;
using VibeCast.Retro.Room;
using Xunit;

namespace VibeCast.Retro.Tests;

public sealed class RoomTests
{
    private static List<Game> Games(int each) =>
        [.. GameSystem.All.Where(s => Kit.All.ContainsKey(s.Id)).SelectMany(s => Facts.Of(s).Games.Keys.Take(each).Select(crc => Game.Example(s, crc)))];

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

    /// <summary>From every line of the shelf, down to the lowest: the box is above the words, and never behind the table on its way.</summary>
    [Fact]
    public void TheBoxIsAlwaysInSight()
    {
        var shelf = new Shelf(Games(230));
        var world = new World(null!, shelf, null!) { Wide = 0, Life = 0 };
        var bad = new List<string>();
        foreach (var place in shelf.Places.GroupBy(p => (p.Kit, p.Bay, p.Row)).Select(g => g.Skip(g.Count() / 2).First()))
        {
            world.T = 0;
            world.Look(place);
            for (var i = 0; i < 400; i++) world.Step(0.02f);
            for (var t = 0f; t <= World.Arrive; t += 0.05f)
            {
                world.T = t;
                world.Step(0.0001f);
                var eye = world.Camera();
                var box = world.Box(place).At;
                var z = Vector3.Normalize(eye.To - eye.At);
                var right = Vector3.Normalize(Vector3.Cross(z, Vector3.UnitY));
                var to = box - eye.At;
                var deep = Vector3.Dot(to, z);
                var (x, y) = (Vector3.Dot(to, right) / deep / eye.Lens / (16f / 9), Vector3.Dot(to, Vector3.Cross(right, z)) / deep / eye.Lens);
                if (Math.Abs(x) > 0.8f || y > 0.75f || y < (t < 0.3f ? -0.05f : -0.5f)) bad.Add($"{place.Kit.Id} line {place.Row} at {t:0.00}: {x:0.00} {y:0.00}");
                for (var u = 0f; u <= 1; u += 0.02f)
                    if (eye.At + to * u is var p && p.X is > -1.06f and < 0.76f && p.Y < Plan.TableY && p.Z is > -0.78f and < Plan.TableFront) { bad.Add($"{place.Kit.Id} line {place.Row} at {t:0.00}: behind the table"); break; }
            }
        }
        Assert.True(bad.Count == 0, $"{bad.Count}\n" + string.Join('\n', bad.Take(40)));
    }

    /// <summary>
    /// Along the whole row, by steps and by leaps: the games move only while neither end of the bookcase is in the picture, the one in focus always
    /// ends up in the middle of it, and the way to the television is never longer than the bookcase.
    /// </summary>
    [Theory]
    [InlineData(16f / 9)]
    [InlineData(32f / 9)]
    public async Task TheBookcaseIsShortAndNobodySeesItMove(float aspect)
    {
        var shelf = new Shelf(Games(230));
        var world = new World(null!, shelf, null!) { Wide = 0, Life = 0, Aspect = aspect };
        world.Look(shelf.Places[0]);
        world.Step(0.01f);
        var chance = new Random(3);
        var at = shelf.Places[0];
        var end = Plan.ShelfX + World.Slots(aspect) * Plan.BayStep;
        for (var i = 0; i < 4000; i++)
        {
            at = i % 40 == 0 ? shelf.Places[chance.Next(4) switch { 0 => 0, 1 => shelf.Places.Count - 1, _ => chance.Next(shelf.Places.Count) }] : shelf.Next(at, new[] { Nav.Right, Nav.Right, Nav.Left, Nav.Down, Nav.PageDown }[chance.Next(i % 400 < 200 ? 3 : 5)]);
            world.Look(at);
            for (var k = chance.Next(3, 40); k > 0; k--)
            {
                var (slid, x) = (world.Slid, world.LooksAt);
                world.Step(1 / 120f);
                Assert.InRange(world.LooksAt, Plan.ShelfX, end);
                if (Math.Abs(world.Slid - slid) < 0.0008f) continue;
                var eye = world.Camera();
                var reach = (eye.At.Z - Plan.ShelfFront) * eye.Lens * aspect;
                Assert.True(eye.At.X - reach > Plan.ShelfX && eye.At.X + reach < end, $"it moved from {slid} to {world.Slid} while looking at {eye.At.X}");
            }
        }
        foreach (var e in Era.All) await Baker.For(e, world.Room.End); // A room is only changed for one whose light is known.
        for (var i = 0; i < 400; i++) world.Step(1 / 60f);
        var box = world.Box(at).At;
        Assert.InRange(box.X, Plan.ShelfX, end);
        Assert.True(Math.Abs(box.X - world.Camera().At.X) < 0.55f);
        Assert.True(world.Still);
    }

    [Fact]
    public void StartingAgainShowsTheButtonAndNeverJumps()
    {
        var shelf = new Shelf(Games(3));
        foreach (var place in shelf.Places.GroupBy(p => p.Kit).Select(g => g.First()))
            foreach (var aspect in new[] { 16f / 9, 32f / 9 })
            {
                var world = new World(null!, shelf, null!) { Wide = 0, Life = 0, Aspect = aspect };
                world.Look(place);
                for (var i = 0; i < 400; i++) world.Step(0.02f);
                (world.T, world.Z, world.Warm) = (World.End, 1, 1);
                var game = world.Camera();
                var before = game;
                for (var r = 0f; r < World.Done; r += 1 / 120f)
                {
                    world.Restart(r);
                    var eye = world.Camera();
                    Assert.True(Vector3.Distance(eye.At, before.At) < 0.04f, $"{place.Kit.Id} jumps at {r}");
                    before = eye;
                    if (world.Press < 0.9f) continue;
                    // The button is near the middle while it is down.
                    var z = Vector3.Normalize(eye.To - eye.At);
                    var right = Vector3.Normalize(Vector3.Cross(z, Vector3.UnitY));
                    var to = place.Kit.At.At + place.Kit.Button - eye.At;
                    var depth = Vector3.Dot(to, z);
                    Assert.InRange(Vector3.Dot(to, right) / depth / World.Lens, -0.8f, 0.8f);
                    Assert.InRange(Vector3.Dot(to, Vector3.Cross(right, z)) / depth / World.Lens, -0.8f, 0.8f);
                }
                world.Restart(World.Done);
                Assert.Equal((0, 0), (world.Press, world.Blank));
                Assert.True(Vector3.Distance(world.Camera().At, game.At) < 1e-4f);
                (world.R, world.Reach) = (0, 0);
                Assert.True(Vector3.Distance(world.Camera().At, game.At) < 1e-4f);
            }
    }

    [Fact]
    public void EveryBoxHasRoomOnItsShelf()
    {
        var games = Games(230).ToList();
        var shelf = new Shelf(games, games.Where((_, i) => i % 97 == 3), games.Where((_, i) => i % 31 == 5));
        Assert.Equal(Shelf.Recent, shelf.Places.Count(p => p.Section == Section.Lately));
        foreach (var bay in shelf.Bays)
            for (var r = 0; r < bay.Rows; r++)
            {
                var end = bay.X + Plan.BayPost;
                foreach (var p in bay.Lines[r])
                {
                    Assert.True(p.At.X - p.Kit.Box.X / 2 >= end, $"{p.Game.Title} stands in the one before");
                    end = p.At.X + p.Kit.Box.X / 2 + p.Beside;
                    Assert.True(p.Kit.Box.Y + 0.03f < bay.Pitch, $"{p.Game.Title} is too high");
                }
                Assert.True(end <= bay.X + Plan.BayStep, $"{bay.Name} is too narrow");
            }
    }

    [Fact]
    public void AGameIsFoundAgainWhereItWas()
    {
        var games = Games(20).ToList();
        var (a, b, c) = (games[3], games[30], games[50]);
        var shelf = new Shelf(games, [a, b], [b, c]);
        Assert.Equal(Section.Favourites, shelf.Find(b.Id, Section.Favourites)!.Section);
        Assert.Equal(Section.Console, shelf.Find(b.Id)!.Section);
        Assert.Null(shelf.Find("none"));
        // It is played: now it is the first of them.
        var next = new Shelf(games, [b, a], [b, c]);
        Assert.Equal((b, 0), (next.Again(shelf.Find(b.Id, Section.Lately)!)!.Game, next.Again(shelf.Find(b.Id, Section.Lately)!)!.Index));
        // No favourite any more: the one next to it, and at the end its place in its console.
        var liked = shelf.Find(b.Id, Section.Favourites)!;
        Assert.Equal((c, Section.Favourites), (new Shelf(games, [a, b], [c]).Again(liked)!.Game, new Shelf(games, [a, b], [c]).Again(liked)!.Section));
        Assert.Equal((b, Section.Console), (new Shelf(games).Again(liked)!.Game, new Shelf(games).Again(liked)!.Section));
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
