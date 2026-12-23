using System.Numerics;
using VibeCast.Retro;
using VibeCast.Retro.Room;
using Xunit;

namespace VibeCast.Retro.Tests;

public class CartTests
{
    private static double Area(Vector2[] line) => Enumerable.Range(0, line.Length).Sum(i => { var (a, b) = (line[i], line[(i + 1) % line.Length]); return (double)a.X * b.Y - (double)b.X * a.Y; }) / 2;

    private static bool In(Vector2[] line, Vector2 p)
    {
        var inside = false;
        for (int i = 0, j = line.Length - 1; i < line.Length; j = i++)
            if (line[i].Y > p.Y != line[j].Y > p.Y && p.X < (line[j].X - line[i].X) * (p.Y - line[i].Y) / (line[j].Y - line[i].Y) + line[i].X) inside = !inside;
        return inside;
    }

    /// <summary>Words are drawn with WPF, on a thread of its own.</summary>
    private static void Apart(Action what)
    {
        Exception? wrong = null;
        var t = new Thread(() => { try { what(); } catch (Exception e) { wrong = e; } }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (wrong is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(wrong);
    }

    public static IEnumerable<object[]> All => Kit.All.Values.SelectMany(k => k.Forms.Select(f => new object[] { k.Id, f }));

    /// <summary>Hollows lie inside of what they are in, none in another, and what is around them is filled completely. It is as large as it is said to be, with its picture on it.</summary>
    [Theory, MemberData(nameof(All))]
    public void ACartridgeIsWhole(string id, string form) => Apart(() =>
    {
        var kit = Kit.All[id];
        var wrong = new List<string>();
        Cast.Seen = (line, holes) =>
        {
            string Where(Vector2[] h) => $"{h.Aggregate(Vector2.Min)} to {h.Aggregate(Vector2.Max)}";
            if (Area(line) <= 0) wrong.Add($"turned around: {Where(line)}");
            foreach (var h in holes) if (Area(h) <= 0) wrong.Add($"turned around: hollow {Where(h)}");
            foreach (var h in holes) if (h.Any(p => !In(line, p))) wrong.Add($"{Where(h)} leaves {Where(line)}");
            for (var i = 0; i < holes.Length; i++) for (var j = 0; j < holes.Length; j++) if (i != j && holes[i].Any(p => In(holes[j], p))) wrong.Add($"{Where(holes[i])} is in {Where(holes[j])}");
            if (wrong.Count > 0) return;
            var m = new Mesh().Fill(Mesh.Holed(line, holes), 0, true, Matter.Cart);
            double filled = 0, want = Area(line) - holes.Sum(Area);
            for (var i = 0; i < m.Indices.Count; i += 3) { var (a, b, c) = (m.Vertices[m.Indices[i]].At, m.Vertices[m.Indices[i + 1]].At, m.Vertices[m.Indices[i + 2]].At); filled += Vector3.Cross(b - a, c - a).Z / 2; }
            if (Math.Abs(filled - want) > want * 0.005) wrong.Add($"{Where(line)} with {holes.Length} is filled to {filled / want:0.000}");
        };
        try
        {
            var count = new int[2];
            foreach (var near in new[] { true, false })
            {
                Mesh m;
                try { m = kit.Media(new Ink(), form, near); } catch (InvalidOperationException e) when (wrong.Count > 0) { Assert.Fail($"{id} {form}: {e.Message} {string.Join("; ", wrong.Distinct())}"); return; }
                Assert.True(wrong.Count == 0, $"{id} {form} {(near ? "near" : "far")}: {string.Join("; ", wrong.Distinct())}");
                Assert.All(m.Vertices, v => Assert.True(float.IsFinite(v.Normal.X + v.At.X) && v.Normal.Length() is > 0.97f and < 1.03f));
                var (low, high) = (m.Vertices.Select(v => v.At).Aggregate(Vector3.Min), m.Vertices.Select(v => v.At).Aggregate(Vector3.Max));
                var off = Vector3.Max(Vector3.Abs(high - kit.SizeOf(form) / 2), Vector3.Abs(low + kit.SizeOf(form) / 2));
                Assert.True(Math.Max(off.X, Math.Max(off.Y, off.Z)) < 0.0022f, $"{id} {form}: from {low} to {high}, not {kit.SizeOf(form)}");
                Assert.Contains(m.Vertices, v => (int)v.Matter is (int)Matter.Label);
                count[near ? 0 : 1] = m.Indices.Count / 3;
            }
            Assert.True(count[0] < 40_000 && count[1] < 6_000, $"{id} {form}: {count[0]} triangles from near by, {count[1]} from afar");
        }
        finally { Cast.Seen = null; }
    });

    [Theory]
    [InlineData("n64", "Donkey Kong 64 (USA)", "", 0xE2B01C)]
    [InlineData("n64", "Donkey Kong 64 (Europe) (En,Fr,De,Es)", "", 0x7C7D82)]
    [InlineData("snes", "Super Metroid (Japan, USA) (En,Ja)", "", 0x858389)]
    [InlineData("snes", "Super Metroid (Europe) (En,Fr,De)", "round", 0x92909A)]
    [InlineData("nes", "Tetris (USA) (Tengen) (Unl)", "tengen", 0x1F1F22)]
    [InlineData("nes", "Tetris (USA)", "", 0x86858A)]
    [InlineData("nes", "Legend of Zelda, The (USA)", "", 0xA3946A)]
    [InlineData("n64", "Army Men - Sarge's Heroes (USA)", "", 0x7C7D82)]
    [InlineData("n64", "Army Men - Sarge's Heroes 2 (USA)", "", 0x0C7A47)]
    [InlineData("n64", "Pokemon Stadium 2 (USA)", "pair", 0x8F7840)]
    [InlineData("n64", "Pokemon Stadium 2 (Europe)", "pair", 0x8F7840)]
    [InlineData("n64", "Turok 2 - Seeds of Evil (Europe)", "", 0x1C1C1F)]
    [InlineData("gba", "WarioWare - Twisted! (USA, Australia)", "gyro", 0x1E1F22)]
    [InlineData("gba", "Drill Dozer (USA)", "rumble", 0x6B4A3C)]
    [InlineData("gba", "Boktai 2 - Solar Boy Django (USA)", "sun", 0x4A5452)]
    [InlineData("gba", "Shin Bokura no Taiyou - Gyakushuu no Sabata (Japan)", "sun", 0x4A5452)]
    [InlineData("gba", "Yoshi Topsy-Turvy (USA)", "tilt", 0x1C7F4C)]
    [InlineData("gba", "Beyblade G-Revolution (USA)", "", 0x3B3A3E)]
    [InlineData("genesis", "Road Rash II (USA, Europe)", "tall", 0x1C1C1F)]
    [InlineData("genesis", "Bubsy II (USA, Europe)", "accolade", 0x1C1C1F)]
    [InlineData("genesis", "Sonic The Hedgehog (USA, Europe)", "", 0x1C1C1F)]
    [InlineData("gbc", "Shantae (USA)", "", 0x2E323A)]
    [InlineData("gbc", "Pokemon - Gold Version (USA, Europe) (SGB Enhanced) (GB Compatible)", "black", 0xA88A3C)]
    [InlineData("psx", "Crash Bandicoot (USA)", "", 0)]
    public void TheShellOfAGameIsKnown(string system, string name, string form, uint colour) => Assert.Equal(new Shell(form, colour), Shells.Of(system, name));

    /// <summary>A title that is spelled otherwise than in the lists would never get its colour.</summary>
    [Fact]
    public void EveryColouredGameIsInTheLists()
    {
        var missing = Shells.Named.Where(n => !Facts.Of(GameSystem.Of(n.System)!).Games.Values.Any(f => f.Name == n.Title || f.Name.StartsWith(n.Title + " (", StringComparison.OrdinalIgnoreCase))).ToList();
        Assert.True(missing.Count == 0, string.Join(", ", missing));
    }

    [Fact]
    public void TheShaderKnowsTheSilver() => Assert.Contains($"#define CARTSILVER {(int)Matter.CartSilver} // Matter.CartSilver\n#define CARTWHITE {(int)Matter.CartWhite} ", System.IO.File.ReadAllText(Source()).Replace("\r", ""));

    private static string Source([System.Runtime.CompilerServices.CallerFilePath] string here = "") => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(here)!, "..", "src", "Room", "shaders", "room.hlsl");
}
