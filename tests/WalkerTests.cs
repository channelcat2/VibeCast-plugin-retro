using System.IO;
using System.Numerics;
using VibeCast.Core;
using VibeCast.Retro.Room;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>The characters in the game room.</summary>
public class WalkerTests
{
    private static List<Game> Games(int each) => RoomTests.Games(each);
    private static readonly Guest[] Party = [new("", "fox", 1, true), new("p1", "cat", 2, false), new("p2", "frog", 3, false), new("p3", "panda", 4, false)];

    private static World Of(Shelf shelf, Skin skin, string kit, IReadOnlyList<Guest> guests, int at = 8)
    {
        foreach (var g in guests) AvatarPainter.Warm(g.Avatar).Wait();
        var world = new World(null!, shelf, null!) { Skin = skin, Wide = 0 };
        world.Look(shelf.Places.Where(p => !p.Prized && p.Kit.Id == kit).ElementAt(at));
        world.Invite(guests);
        Wait(world, 8);
        return world;
    }
    private static void Wait(World world, float seconds) { for (var t = 0f; t < seconds; t += 1 / 60f) world.Step(1 / 60f); }

    /// <summary>Their faces are drawn by a copy of what VibeCast draws them with.</summary>
    [Fact]
    public void FacesAreAsElsewhere()
    {
        static string Plain(string s) => s.Replace("\r", "").Trim();
        var all = Plain(AvatarFigure.Source);
        var face = all[all.IndexOf("float ellipse(", StringComparison.Ordinal)..all.IndexOf("float4 Show(", StringComparison.Ordinal)];
        using var r = new StreamReader(typeof(World).Assembly.GetManifestResourceStream("Room.face.hlsli")!);
        var ours = Plain(r.ReadToEnd());
        Assert.Equal(Plain(face), ours[ours.IndexOf("float ellipse(", StringComparison.Ordinal)..]);
    }

    /// <summary>With them everything goes on as without: the camera and the boxes don't know about them.</summary>
    [Fact]
    public void NothingWaitsForThem()
    {
        foreach (var skin in Skin.All)
        {
            var shelf = new Shelf(Games(30), showcase: skin.Showcase);
            var (with, without) = (Of(shelf, skin, "snes", Party), Of(shelf, skin, "snes", []));
            for (var i = 0; i < 40; i++)
            {
                if (i == 10) foreach (var w in new[] { with, without }) w.Look(shelf.Places[w.Focus!.Index + 5]);
                if (i > 20) foreach (var w in new[] { with, without }) w.T += 0.1f;
                Wait(with, 0.1f);
                Wait(without, 0.1f);
                Assert.Equal(without.Camera(), with.Camera());
                Assert.Equal(without.Box(without.Focus!), with.Box(with.Focus!));
            }
        }
    }

    /// <summary>In every look, before every console: they are before the shelf, sit when the game is there, and are back at the shelf afterwards.</summary>
    [Fact]
    public void EverybodySitsInTime()
    {
        Parallel.ForEach(Skin.All, skin =>
        {
            foreach (var kit in Kit.All.Keys)
            {
                var shelf = new Shelf(Games(30), showcase: skin.Showcase);
                var world = Of(shelf, skin, kit, Party[..1]);
                Assert.InRange(world.Seats[0].At.X, world.LooksAt + 0.25f, world.LooksAt + 0.5f);
                Assert.Equal(0, world.Seats[0].Sits);
                while (world.T < world.End) { world.T = Math.Min(world.End, world.T + 1 / 60f); world.Step(1 / 60f); }
                Assert.True(world.Seats[0].Sits > 0, $"{skin.Id} {kit}: still on the way at {world.Seats[0].At}");
                Wait(world, 0.5f);
                Assert.Equal(1, world.Seats[0].Sits);
                world.Back = true;
                while (world.T > 0) { world.T = Math.Max(0, world.T - 1.5f / 60); world.Step(1 / 60f); }
                world.Back = false;
                Wait(world, 6);
                Assert.Equal(0, world.Seats[0].Sits);
                Assert.InRange(world.Seats[0].At.X, world.LooksAt + 0.25f, world.LooksAt + 0.5f);
            }
        });
    }

    /// <summary>Nobody stands before the game that is chosen, wherever the others look.</summary>
    [Fact]
    public void TheChosenGameIsSeen()
    {
        Parallel.ForEach(Skin.All, skin =>
        {
            foreach (var (kit, chosen) in new[] { ("snes", 8), ("snes", 0), ("nes", 0), ("gb", 8), ("ps2", 3), ("dos", 8) })
            {
                var shelf = new Shelf(Games(30), showcase: skin.Showcase);
                var world = Of(shelf, skin, kit, [Party[0], .. Party[1..].Select((g, i) => g with { Game = shelf.Places.Where(p => !p.Prized && p.Kit.Id == kit).ElementAt(Math.Max(0, chosen - 1 + i)).Game.Id })], chosen);
                var eye = world.Camera();
                var box = world.Box(world.Focus!).At;
                foreach (var one in world.People)
                {
                    var at = one.At.Translation;
                    // Where it is seen at the distance of the box.
                    var x = eye.At.X + (at.X - eye.At.X) * (eye.At.Z - box.Z) / (eye.At.Z - at.Z);
                    Assert.True(MathF.Abs(x - box.X) > 0.10f + world.Focus!.Kit.Box.X / 2, $"{skin.Id} {kit} {chosen}: {x - box.X}");
                }
                // Nor in the table, or two in one place.
                Assert.All(world.Seats, s => Assert.True(s.At.X > 0.98f, $"{skin.Id} {kit} {chosen}: at {s.At}"));
                foreach (var (a, i) in world.Seats.Select((s, i) => (s.At, i))) foreach (var b in world.Seats.Skip(i + 1)) Assert.True(Vector2.Distance(a, b.At) > 0.15f, $"{skin.Id} {kit} {chosen}: {Vector2.Distance(a, b.At)}");
            }
        });
    }

    /// <summary>Nobody walks through the table, however far one jumps along the shelf.</summary>
    [Fact]
    public void NobodyIsInTheTable()
    {
        foreach (var skin in Skin.All)
        {
            var shelf = new Shelf(Games(30), showcase: skin.Showcase);
            var world = Of(shelf, skin, "snes", Party);
            foreach (var jump in new[] { 0.9f, 0f, 0.5f, 0.02f, 0.3f })
            {
                world.Look(shelf.Places[(int)(jump * (shelf.Places.Count - 1))]);
                for (var i = 0; i < 300; i++)
                {
                    world.Step(1 / 60f);
                    Assert.All(world.Seats, s => Assert.False(s.At.X < 0.93f && s.At.Y < 0.2f, $"{skin.Id} {jump} {i} who {world.Seats.ToList().IndexOf(s)} stands {world.LooksAt}: {s.At}"));
                }
            }
        }
    }

    /// <summary>However far one jumps, in both directions: one's own is back in the picture soon, and nobody who is seen goes from one place to another in a moment.</summary>
    [Fact]
    public void JumpsDontTearThem()
    {
        foreach (var skin in Skin.All)
        {
            var shelf = new Shelf(Games(30), showcase: skin.Showcase);
            var world = Of(shelf, skin, "snes", Party);
            foreach (var jump in new[] { 0.95f, 0.3f, 0.5f, 0.05f, 0.7f })
            {
                world.Look(shelf.Places[(int)(jump * (shelf.Places.Count - 1))]);
                for (var i = 0; i < 150; i++)
                {
                    var before = world.Seats.Select(s => s.At.X - world.LooksAt).ToList();
                    world.Step(1 / 60f);
                    foreach (var (was, now) in before.Zip(world.Seats.Select(s => s.At.X - world.LooksAt)))
                        Assert.False(MathF.Abs(was) < 0.6f && MathF.Abs(now) < 0.6f && MathF.Abs(now - was) > 0.45f, $"{skin.Id} {jump} {i}: from {was} to {now}");
                }
                Assert.InRange(world.Seats[0].At.X - world.LooksAt, 0.25f, 0.5f);
            }
        }
    }

    /// <summary>The mouse finds everybody who is seen, and beside them the games, and always the one that is chosen.</summary>
    [Fact]
    public void CharactersAndGamesCanBeClicked()
    {
        Parallel.ForEach(Skin.All, skin =>
        {
            var shelf = new Shelf(Games(30), showcase: skin.Showcase);
            var world = Of(shelf, skin, "snes", [Party[0] with { Key = "me" }, Party[1] with { Game = shelf.Places.Where(p => !p.Prized && p.Kit.Id == "snes").ElementAt(8).Game.Id }]);
            world.Aspect = 16 / 9f;
            Wait(world, 2);
            var (people, games) = (new Dictionary<string, int>(), new HashSet<Place>());
            for (var y = -0.975f; y < 1; y += 0.05f)
                for (var x = -0.975f; x < 1; x += 0.05f)
                {
                    var (who, game) = (world.Who(x, y), world.Pick(x, y));
                    if (game == world.Focus) Assert.Null(who);
                    if (who is not null) people[who] = people.GetValueOrDefault(who) + 1; else if (game is not null) games.Add(game);
                }
            Assert.True(people.GetValueOrDefault("me") is > 24 and < 240, $"{skin.Id}: {people.GetValueOrDefault("me")} of 1600");
            Assert.True(games.Count >= 8 && games.Contains(world.Focus!), $"{skin.Id}: {games.Count} games");
            world.T = 0.5f;
            Assert.Null(world.Who(0.72f, -0.3f));
        });
    }

    [Fact]
    public void OnlyAPartyIsThere()
    {
        Person me = new("a", "Ann", "fox", 1) { Online = true }, bo = new("b", "Bo", "cat", 2) { Online = true }, cy = new("c", "Cy", "frog", 3) { Online = true };
        static Party Of(params string[] members) => new("p", "a", [.. members], [], [], null, false);
        List<Guest> There(Person? who, Party? party, params Person[] all) => RoomScreen.Together(who, all, party, id => id == "b" ? new Browsing("retro") { Item = "game", Place = "snes" } : null);

        Assert.Empty(There(null, null));
        Assert.Empty(There(me, null, me, bo));
        Assert.Empty(There(me, Of("a"), me, bo));
        Assert.Empty(There(me, Of("a", "b"), me, bo with { Online = false }));
        var all = There(me, Of("b", "a"), cy, bo, me);
        Assert.Equal(["a", "b"], all.Select(g => g.Key));
        Assert.True(all[0].Me && !all[1].Me);
        Assert.Equal((null, "game", "snes"), (all[0].Game, all[1].Game, all[1].Console));
    }

    [Fact]
    public void WhoeverLeavesIsGone()
    {
        var shelf = new Shelf(Games(30));
        var world = Of(shelf, Skin.All[0], "snes", Party);
        Assert.Equal(4, world.People.Count);
        world.Invite(Party[..2]);
        Wait(world, 1);
        Assert.Equal(2, world.People.Count);
        world.Invite([]);
        Wait(world, 1);
        Assert.Empty(world.People);
        Assert.False(world.Lively);
    }
}
