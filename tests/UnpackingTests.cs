using System.Numerics;
using VibeCast.Retro.Room;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>The game comes out of its box on the table, and goes back into it.</summary>
public sealed class UnpackingTests(Xunit.Abstractions.ITestOutputHelper say)
{
    /// <summary>A triangle reaches into a block that lies around the middle: along each of its edges, across the triangle, and along what is square to an edge of both.</summary>
    private static bool Cuts(Vector3 a, Vector3 b, Vector3 c, Vector3 half)
    {
        if (Math.Min(a.X, Math.Min(b.X, c.X)) > half.X || Math.Max(a.X, Math.Max(b.X, c.X)) < -half.X || Math.Min(a.Y, Math.Min(b.Y, c.Y)) > half.Y || Math.Max(a.Y, Math.Max(b.Y, c.Y)) < -half.Y || Math.Min(a.Z, Math.Min(b.Z, c.Z)) > half.Z || Math.Max(a.Z, Math.Max(b.Z, c.Z)) < -half.Z) return false;
        bool Apart(Vector3 n)
        {
            if (n.LengthSquared() < 1e-14f) return false;
            var (p, q, r) = (Vector3.Dot(a, n), Vector3.Dot(b, n), Vector3.Dot(c, n));
            var reach = Vector3.Dot(half, Vector3.Abs(n));
            return Math.Min(p, Math.Min(q, r)) > reach || Math.Max(p, Math.Max(q, r)) < -reach;
        }
        if (Apart(Vector3.Cross(b - a, c - a))) return false;
        foreach (var e in new[] { b - a, c - b, a - c }) if (Apart(Vector3.Cross(e, Vector3.UnitX)) || Apart(Vector3.Cross(e, Vector3.UnitY)) || Apart(Vector3.Cross(e, Vector3.UnitZ))) return false;
        return true;
    }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Mesh, Vector3[]> Around = new();
    /// <summary>The corners of the block that a shape just fits into.</summary>
    private static Vector3[] Corners(Mesh m) => Around.GetValue(m, m =>
    {
        var (min, max) = m.Vertices.Count == 0 ? default : (m.Vertices.Select(v => v.At).Aggregate(Vector3.Min), m.Vertices.Select(v => v.At).Aggregate(Vector3.Max));
        return [.. Enumerable.Range(0, 8).Select(i => new Vector3((i & 1) == 0 ? min.X : max.X, (i & 2) == 0 ? min.Y : max.Y, (i & 4) == 0 ? min.Z : max.Z))];
    });
    /// <summary>Whether a shape at its place reaches into a block at another.</summary>
    private static bool Meets(Mesh m, Matrix4x4 at, Pose block, Vector3 half)
    {
        Matrix4x4.Invert(block.Matrix, out var back);
        var way = at * back;
        // Mostly they are far from each other. Then its corners say so, without every point of it.
        var (min, max) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var c in Corners(m)) { var p = Vector3.Transform(c, way); (min, max) = (Vector3.Min(min, p), Vector3.Max(max, p)); }
        if (min.X > half.X || max.X < -half.X || min.Y > half.Y || max.Y < -half.Y || min.Z > half.Z || max.Z < -half.Z) return false;
        var all = m.Vertices.Select(v => Vector3.Transform(v.At, way)).ToArray();
        for (var i = 0; i < m.Indices.Count; i += 3) if (Cuts(all[m.Indices[i]], all[m.Indices[i + 1]], all[m.Indices[i + 2]], half)) return true;
        return false;
    }

    private static readonly Shelf All = new([.. RoomTests.Games(40), DosTests.RedAlert]);
    /// <summary>For each console a game from the upper and one from the lowest line, and one of each shape.</summary>
    private static IEnumerable<Place> Some() => All.Places.GroupBy(p => p.Kit).SelectMany(g => g.GroupBy(p => Shells.Of(p.Game).Form).Select(f => f.First()).Append(g.MaxBy(p => p.Row)!)).Distinct();
    private static World Before(Place p)
    {
        var world = new World(null!, All, null!) { Wide = 0, Life = 0 };
        world.Look(p);
        for (var i = 0; i < 600; i++) world.Step(1 / 60f);
        return world;
    }

    [Fact]
    public void NothingGoesThroughAnything()
    {
        var bad = new System.Collections.Concurrent.ConcurrentBag<string>();
        var ink = new Ink();
        var kits = Kit.All.Values.Append(Kit.DosCd).ToDictionary(k => k, k => (Box: Boxmaker.Open(k, ink), Console: k.Console(ink).ToArray()));
        Parallel.ForEach(Some(), new() { MaxDegreeOfParallelism = 8 }, place =>
        {
            var k = place.Kit;
            var ((body, doors), console) = kits[k];
            var form = Shells.Of(place.Game).Form;
            // What touches is not in it yet.
            var half = k.SizeOf(form) / 2 - new Vector3(Math.Min(0.0008f, k.SizeOf(form).Z / 4));
            var world = Before(place);
            foreach (var blow in new[] { false, true })
            {
                world.T = 0;
                world.Blow = blow && k.Blown;
                if (blow && !k.Blown) continue;
                for (var t = World.Tucked; t < world.OverSlot; t += 1 / 60f)
                {
                    world.T = t;
                    var (game, box) = (world.Media(place), world.Box(place));
                    void Bad(string what) => bad.Add($"{k.Id} {form} line {place.Row} {(blow ? "blown " : "")}{what} at {t:0.00}");
                    // In a case it is held by what stands around it.
                    if ((k.Kind == BoxKind.Carton ? t > World.OpenBox : t > World.Out) && Meets(body, box.Matrix, game, half)) Bad("the game in its box");
                    if (t > World.OpenBox) foreach (var d in doors) if (Meets(d.Shape, d.Moves(World.Lid(k, t)) * box.Matrix, game, half)) { Bad("the game in the lid"); break; }
                    if (t > World.TakeOut) foreach (var part in console) if (Meets(part.Shape, (part.Moves?.Invoke(world.Moves(k, t)) ?? Matrix4x4.Identity) * k.At.Matrix, game, half)) { Bad("the game in the console"); break; }
                    foreach (var part in console) if (Meets(part.Shape, (part.Moves?.Invoke(default) ?? Matrix4x4.Identity) * k.At.Matrix, box, k.Box / 2)) { Bad("the box in the console"); break; }
                    if (k.Stands) continue;
                    // Only a box whose corners are that low can be in the table.
                    var low = Corners(body).Select(c => Vector3.Transform(c, box.Matrix)).Concat(doors.SelectMany(d => { var m = d.Moves(World.Lid(k, t)) * box.Matrix; return Corners(d.Shape).Select(c => Vector3.Transform(c, m)); })).Min(v => v.Y) >= Plan.TableY ? 9 : body.Vertices.Select(v => Vector3.Transform(v.At, box.Matrix)).Concat(doors.SelectMany(d => { var m = d.Moves(World.Lid(k, t)) * box.Matrix; return d.Shape.Vertices.Select(v => Vector3.Transform(v.At, m)); }))
                        .Where(v => v.X < Plan.TableRight && v.Z < Plan.TableFront).Select(v => v.Y).DefaultIfEmpty(9).Min();
                    if (low < Plan.TableY - 0.0008f) Bad($"the box {(Plan.TableY - low) * 1000:0.0} mm in the table");
                    if (Enumerable.Range(0, 8).Select(i => Vector3.Transform(half * new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1), game.Matrix)).Any(v => v.Y < Plan.TableY && v.X < Plan.TableRight && v.Z < Plan.TableFront)) Bad("the game in the table");
                }
            }
        });
        foreach (var b in bad.GroupBy(b => b.Split(" at ")[0]).OrderBy(g => g.Key)) say.WriteLine($"{b.Key} at {b.Min(x => x.Split(" at ")[^1])} to {b.Max(x => x.Split(" at ")[^1])}");
        Assert.Empty(bad);
    }

    /// <summary>In every room there is a place for the box, open and closed.</summary>
    [Fact]
    public async Task TheBoxHasRoomOnTheTable()
    {
        var models = await AllModels.Ready();
        var bad = new List<string>();
        var (ink, kits) = (new Ink(), Kit.All.Values.Append(Kit.DosCd).Where(k => !k.Stands).DistinctBy(k => (k.Style, k.Box, k.MediaSize)).ToList());
        var boxes = kits.Select(k => (Kit: k, Doors: Boxmaker.Open(k, ink).Doors, At: World.Laid(k))).ToList();
        foreach (var (room, plot) in models.Rooms)
        {
            foreach (var (prop, _, desk) in plot.Props)
            {
                if (!desk) continue;
                foreach (var (k, doors, at) in boxes)
                {
                    if (Meets(prop.Shape, prop.At, at, k.Box / 2 - new Vector3(0.0010f))) bad.Add($"{room.Id}: the box of {k.Id} in what is on the desk, {plot.Props.ToList().FindIndex(p => p.Prop == prop)}");
                    // Around the open lid.
                    if (k.Kind != BoxKind.Case) continue;
                    var lid = doors[^1];
                    var v = lid.Shape.Vertices.Select(q => q.At).ToList();
                    var (min, max) = (v.Aggregate(Vector3.Min), v.Aggregate(Vector3.Max));
                    if (Meets(prop.Shape, prop.At, new Pose((min + max) / 2, Quaternion.Identity).In(new Pose(lid.Moves(1).Translation, Quaternion.CreateFromRotationMatrix(lid.Moves(1))).In(at)), (max - min) / 2)) bad.Add($"{room.Id}: the lid of {k.Id} in what is on the desk");
                }
            }
        }
        // And what is part of the desks themselves, also on the way of the game out of the box.
        foreach (var era in Skin.All.SelectMany(s => s.Rooms).Distinct())
        {
            var desk = era.Build is { } build ? build(ink).Table : Furniture.Table();
            if (desk is null) continue;
            foreach (var (k, _, at) in boxes)
            {
                var up = at with { At = at.At + new Vector3(0, 0.002f, 0) };
                if (Meets(desk, Matrix4x4.Identity, up, k.Box / 2)) bad.Add($"{era.Id}: the box of {k.Id} in the desk");
                if (k.Kind == BoxKind.Carton && Meets(desk, Matrix4x4.Identity, World.Freely(k).In(up), k.MediaSize / 2)) bad.Add($"{era.Id}: the game of {k.Id} in the desk");
            }
        }
        foreach (var b in bad) say.WriteLine(b);
        Assert.Empty(bad);
    }

    /// <summary>On headphones, what is heard of the box and of the game comes from them, all the way.</summary>
    [Fact]
    public void WhatIsHeardGoesAlong()
    {
        foreach (var place in Some())
        {
            var world = Before(place);
            var heard = new List<(Heard Sound, float When)>();
            var ears = new Ears(world, h => heard.Add((h, world.T)));
            void Run(float to) { while (world.T != to) { var was = world.T; world.T = to > was ? Math.Min(to, was + 1 / 120f) : Math.Max(to, was - 1 / 120f); ears.Moved(was, world.T); } }
            foreach (var to in new[] { world.OverSlot, 0 })
            {
                heard.Clear();
                Run(to);
                foreach (var (s, when) in heard)
                {
                    var (game, box, turn) = (s.Name.StartsWith("take.") || s.Name.StartsWith("keep."), new[] { "grab.", "home.", "up.", "down.", "turn." }.Any(s.Name.StartsWith), s.Name.StartsWith("open.") || s.Name.StartsWith("shut."));
                    foreach (var later in new[] { 0, 0.05f, 0.10f, 0.15f })
                    {
                        world.T = Math.Max(0, to > 0 ? when + later : when - later);
                        var at = s.At!(later);
                        if (game) Assert.InRange(Vector3.Distance(at, world.Media(place).At), 0, 0.001f);
                        if (box) Assert.InRange(Vector3.Distance(at, world.Box(place).At), 0, 0.001f);
                        // At its edge, and not in it.
                        if (turn) Assert.InRange(Vector3.Distance(at, world.Box(place).At), place.Kit.Kind == BoxKind.Carton ? 0.03f : 0, place.Kit.Box.Length());
                    }
                    world.T = to;
                }
                Assert.Contains(heard, h => h.Sound.Name.StartsWith("turn."));
            }
        }
    }

    /// <summary>What was beside the box goes behind it, and is inside from then on. Nobody sees it at that moment, and the box and the game are in the picture until the one lies open and the other is out.</summary>
    [Fact]
    public void WhatHappensIsSeenAndTheTrickIsNot()
    {
        var bad = new List<string>();
        foreach (var place in Some())
        {
            var (world, k) = (Before(place), place.Kit);
            Vector2 On(Eye eye, Vector3 at)
            {
                var z = Vector3.Normalize(eye.To - eye.At);
                var right = Vector3.Normalize(Vector3.Cross(z, Vector3.UnitY));
                var to = at - eye.At;
                return new Vector2(Vector3.Dot(to, right) / (16f / 9), Vector3.Dot(to, Vector3.Cross(right, z))) / Vector3.Dot(to, z) / eye.Lens;
            }
            world.T = World.Tucked;
            var (eye, box) = (world.Camera(), world.Box(place));
            Matrix4x4.Invert(box.Matrix, out var back);
            var from = Vector3.Transform(eye.At, back);
            var (behind, size) = (k.Behind, k.SizeOf(Shells.Of(place.Game).Form) / 2);
            // Every corner is seen through the front of the box or its other sides.
            for (var i = 0; i < 8; i++)
            {
                var corner = Vector3.Transform(size * new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1), behind.Matrix);
                bool Hidden() { for (var u = 0f; u <= 1; u += 0.001f) { var p = Vector3.Abs(from + (corner - from) * u); if (p.X <= k.Box.X / 2 && p.Y <= k.Box.Y / 2 && p.Z <= k.Box.Z / 2) return true; } return false; }
                if (!Hidden()) { bad.Add($"{k.Id} line {place.Row}: the game is seen behind its box"); break; }
            }
            for (var t = 0f; t <= world.End; t += 1 / 60f)
            {
                world.T = t;
                var (b, g) = (On(world.Camera(), world.Box(place).At), On(world.Camera(), world.Media(place).At));
                if (t <= World.TakeOut + 0.1f && (Math.Abs(b.X) > 0.6f || b.Y is > 0.75f or < -0.5f)) bad.Add($"{k.Id} line {place.Row}: the box at {b:0.00} at {t:0.00}");
                if (t is > World.TakeOut && t <= world.OverSlot && (Math.Abs(g.X) > 0.75f || Math.Abs(g.Y) > 0.80f)) bad.Add($"{k.Id} line {place.Row}: the game at {g:0.00} at {t:0.00}");
            }
        }
        foreach (var b in bad.Take(60)) say.WriteLine(b);
        Assert.Empty(bad);
    }
}
