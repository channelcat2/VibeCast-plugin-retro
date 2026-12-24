using System.Numerics;
using System.Text;
using VibeCast.Retro.Room;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>Measures in every look that games, shelves and desk leave each other room.</summary>
public sealed class ClearanceTests
{
    public static TheoryData<string> Looks => [.. Skin.All.Select(s => s.Id)];

    private sealed class Bare : ICovers
    {
        public void Dress(ref Thing thing, Place place, bool near) { }
        public void Dress(ref Thing thing, Bay sign) { }
        public void Label(ref Thing thing, Place place) { }
    }

    /// <summary>How far something may touch before it counts: less than anybody can see.</summary>
    private const float Touch = 0.0012f;

    /// <summary>Whether a triangle comes into a block around 0.</summary>
    private static bool Meets(Vector3 half, Vector3 a, Vector3 b, Vector3 c)
    {
        var (low, high) = (Vector3.Min(a, Vector3.Min(b, c)), Vector3.Max(a, Vector3.Max(b, c)));
        if (low.X > half.X || low.Y > half.Y || low.Z > half.Z || high.X < -half.X || high.Y < -half.Y || high.Z < -half.Z) return false;
        bool Apart(Vector3 way)
        {
            var (p, q, r) = (Vector3.Dot(a, way), Vector3.Dot(b, way), Vector3.Dot(c, way));
            var far = Vector3.Dot(half, Vector3.Abs(way));
            return MathF.Min(p, MathF.Min(q, r)) > far || MathF.Max(p, MathF.Max(q, r)) < -far;
        }
        var (e, f, g) = (b - a, c - b, a - c);
        if (Apart(Vector3.Cross(e, f))) return false;
        foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
            if (Apart(Vector3.Cross(axis, e)) || Apart(Vector3.Cross(axis, f)) || Apart(Vector3.Cross(axis, g))) return false;
        return true;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Mesh, (Vector3 Low, Vector3 High)> Sizes = [];
    private static (Vector3 Low, Vector3 High) SizeOf(Mesh m) => Sizes.GetOrAdd(m, static m => m.Vertices.Aggregate((new Vector3(99), new Vector3(-99)), (s, v) => (Vector3.Min(s.Item1, v.At), Vector3.Max(s.Item2, v.At))));

    /// <summary>Where a shape comes into a block that is as large as said and stands there, or null.</summary>
    private static Vector3? Into(Mesh shape, Matrix4x4 at, Vector3 size, Matrix4x4 block)
    {
        if (!Matrix4x4.Invert(block, out var back)) return null;
        var to = at * back;
        var half = size / 2 - new Vector3(Touch);
        // First as a whole.
        var (low, high) = SizeOf(shape);
        var (mid, wide) = (Vector3.Transform((low + high) / 2, to), (high - low) / 2);
        var reach = Vector3.Abs(new Vector3(to.M11, to.M12, to.M13)) * wide.X + Vector3.Abs(new Vector3(to.M21, to.M22, to.M23)) * wide.Y + Vector3.Abs(new Vector3(to.M31, to.M32, to.M33)) * wide.Z;
        var off = Vector3.Abs(mid) - reach - half;
        if (off.X > 0 || off.Y > 0 || off.Z > 0) return null;
        var points = new Vector3[shape.Vertices.Count];
        for (var i = 0; i < points.Length; i++) points[i] = Vector3.Transform(shape.Vertices[i].At, to);
        for (var i = 0; i < shape.Indices.Count; i += 3)
        {
            var (a, b, c) = (points[(int)shape.Indices[i]], points[(int)shape.Indices[i + 1]], points[(int)shape.Indices[i + 2]]);
            if (Meets(half, a, b, c)) return Vector3.Clamp((a + b + c) / 3, -half, half);
        }
        return null;
    }

    /// <summary>
    /// Every console with full shelves, among all its games and among the favourites: no box and no cartridge goes into a board, a side, what is around
    /// it or the box beside it, neither while it stands there nor on its way out and back.
    /// </summary>
    [Theory, MemberData(nameof(Looks))]
    public async Task NoGameSticksThroughItsShelf(string look)
    {
        var models = await AllModels.Ready();
        var skin = Skin.Of(look);
        var games = RoomTests.Games(130);
        // One favourite after the other is of another console, and each is once at the left end of a line and once at the right.
        var each = games.GroupBy(g => g.Console).Select(g => g.ToList()).ToList();
        var stars = Enumerable.Range(0, 5).SelectMany(n => each.Select(g => g[Math.Min(n, g.Count - 1)])).Distinct().ToList();
        var shelf = new Shelf(games, stars.Skip(3).Take(9), stars, skin.Showcase);
        var world = new World(models, shelf, new Bare()) { Skin = skin, Wide = 0, Life = 0 };
        var (things, motes, bad) = (new List<Thing>(), new List<Mote>(), new SortedDictionary<string, int>());
        var boxes = models.Kits.Values.SelectMany(k => new[] { (k.Closed, k.Kit), (k.Body, k.Kit) }).ToDictionary(k => k.Item1, k => k.Kit);
        var medias = models.Kits.Values.SelectMany(k => k.Media.Values.SelectMany(m => new[] { (m.Near, k.Kit), (m.Far, k.Kit) })).ToDictionary(k => k.Item1, k => k.Kit);
        // The full lines of a part: its first game, one in the middle and its last.
        var at = shelf.Bays.GroupBy(b => (b.Section, b.Lines.First(l => l.Count > 0)[0].Kit.Id)).SelectMany(g => g.Key.Section == Section.Console ? g.Take(1) : g)
            .SelectMany(b => { var l = b.Lines.OrderByDescending(l => l.Count).First(); return b.Section == Section.Console ? [l[0], l[l.Count / 2], l[^1]] : b.Lines.SelectMany(q => q); }).ToList();
        // All that is seen after a leap to other shelves, while they turn or go by. It happens between the others, for it takes long to look at all.
        for (var leap = 0; leap < 3; leap++)
        {
            world.Look(shelf.Places[0]);
            for (var i = 0; i < 90; i++) world.Step(1 / 30f);
            world.Look(shelf.Places[^(1 + leap * (shelf.Places.Count / 3))]);
            for (var moment = 1; moment < 5; moment++) { for (var i = 0; i < 5; i++) world.Step(1 / 60f); Measure(true); }
        }
        foreach (var place in at)
        {
            world.Look(place);
            for (var i = 0; i < 90; i++) world.Step(1 / 30f);
            // There, and on its way back while the next one comes out.
            for (var moment = 0; moment < 9; moment++)
            {
                if (moment == 1) world.Look(shelf.Next(place, Nav.Right) is var n && n != place ? n : shelf.Next(place, Nav.Left));
                if (moment > 0) for (var i = 0; i < 2; i++) world.Step(1 / 60f);
                Measure(moment == 0);
            }
        }
        void Measure(bool all)
        {
            {
                world.Show(things, motes);
                var room = models.Rooms[skin.Rooms.Length == 1 ? skin.Rooms[0] : skin.For(world.Focus!.Kit)];
                var hard = room.Bays.Values.SelectMany(b => new[] { b.Bay, b.End }).Concat(room.Around.Values.SelectMany(a => a.Where(h => !h.Holder.Soft).Select(h => h.Shape))).Append(room.Table).ToHashSet();
                var around = things.Where(t => hard.Contains(t.Shape) && t.Seen is > 0.5f and < 1.5f).ToList();
                var out_ = things.Where(t => boxes.ContainsKey(t.Shape) && t.Picked > 0).ToList();
                foreach (var t in all ? things.Where(t => boxes.ContainsKey(t.Shape) || medias.ContainsKey(t.Shape)) : things.Where(t => (boxes.ContainsKey(t.Shape) || medias.ContainsKey(t.Shape)) && t.Picked > 0))
                {
                    var box = boxes.TryGetValue(t.Shape, out var kit);
                    kit ??= medias[t.Shape];
                    var size = box ? kit.Box : new Vector3(kit.MediaSize.X, kit.MediaSize.Y, kit.MediaSize.Z);
                    foreach (var h in around)
                        if (Into(models[h.Shape], h.At, size, t.At) is { } where)
                        {
                            var what = $"{kit.Id} {(box ? "box" : "game")} {(t.Picked > 0 ? "on its way" : "on the shelf")}: {(h.Shape == room.Table ? "the table" : room.Bays.Values.Any(b => b.Bay == h.Shape || b.End == h.Shape) ? "the shelf" : "what is around it")}";
                            if (!bad.TryGetValue(what, out var many)) what += "";
                            bad[what] = many + 1;
                            if (many == 0) bad[$"{what}, for example at {where / size * 2:0.00}"] = 1;
                        }
                    // The box beside it.
                    if (box) foreach (var o in out_)
                        if (!(o.Shape == t.Shape && o.At == t.At) && Into(models[o.Shape], o.At, size, t.At) is not null) bad[$"{kit.Id}: the box beside it"] = 1;
                }
            }
        }
        var said = new StringBuilder();
        foreach (var (what, many) in bad.Take(60)) said.Append($"\n{what} ({many})");
        Assert.True(bad.Count == 0, said.ToString());
    }

    /// <summary>A column may stand before the line between two parts, as in the castle.</summary>
    private const float Post = 0.040f;
    /// <summary>The parts of a bookcase stand beside each other, and none of them goes into the next one: there its sides would be cut off.</summary>
    [Theory, MemberData(nameof(Looks))]
    public async Task NoShelfCutsIntoTheNext(string look)
    {
        var models = await AllModels.Ready();
        foreach (var era in Skin.Of(look).Rooms)
        {
            var curl = era.Rack.Curl;
            foreach (var (bay, _) in models.Rooms[era].Bays.Values)
                foreach (var v in models[bay].Vertices)
                {
                    // How far along the bookcase it is, on a tower as an angle.
                    var x = curl == 0 ? v.At.X : MathF.Atan2(v.At.X, v.At.Z - Plan.ShelfFront - 1 / curl) / -curl;
                    Assert.InRange(x, -Post, Plan.BayStep + Post);
                }
        }
    }
}
