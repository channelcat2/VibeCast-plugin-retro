using System.Numerics;

namespace VibeCast.Retro.Room;

internal static partial class Skins
{
    /// <summary>World 1-1 of a game that never was.</summary>
    private static Skin Pixels() => One("Pixel land", "A sunny land of blocks with coins that turn, slimes that hop, a knight on his way, and an evening every few minutes.", new()
    {
        Id = "pixels", Systems = [], Wall = None, Floor = new(0, 0x4F9A34, 0x4F9A34), Rug = None, Own = "Pixels",
        Sun = Vector3.Normalize(new(-0.50f, 0.74f, 0.46f)), SunColour = V(2.9f, 2.55f, 1.95f), Lamp = V(0.55f, 0.32f, 0.09f), Ceiling = default, Track = V(1.00f, 1.05f, 1.15f), Strip = V(1.0f, 0.85f, 0.55f), Exposure = 1.0f, Soft = 0.004f,
        Comes = V(1.6f, 1.3f, 0.3f), Back = 0.24f, Whole = (V(1.30f, 1.60f, 3.70f), V(0.36f, 0.72f, 0.0f)),
        Far = d => d.Y < 0 ? V(0.12f, 0.24f, 0.08f) : Vector3.Lerp(V(0.52f, 0.66f, 0.78f), V(0.24f, 0.40f, 0.72f), Ease.Clamp(d.Y * 1.5f)),
        Lives = t => { var late = Ease.Clamp((0.5f - 0.5f * MathF.Cos(t * MathF.Tau / 150) - 0.35f) / 0.40f); late = late * late * (3 - 2 * late); return new() { Sun = 1 - 0.45f * late, Track = 1 - 0.25f * late, Lamp = 0.6f + 1.1f * late }; },
        Floats = f =>
        {
            // Seeds and butterflies, all of them square, and sparks from the coins.
            for (var i = 0; i < 50; i++)
                f.Add(new(-2.4f + 7 * Floating.Part(Floating.Chance(i, 1) + 0.012f * f.Time - f.Slid / 7), 0.15f + 2.0f * Floating.Part(Floating.Chance(i, 2) + 0.01f * f.Time) + 0.05f * MathF.Sin(f.Time * 1.3f + i), -2.6f + 3.4f * Floating.Chance(i, 3)), 0.005f, i % 3 == 0 ? new(1.2f, 0.5f, 0.7f) : new(1.0f, 1.0f, 0.7f), 0.55f, Floating.Square);
            for (var i = 0; i < 24; i++)
            {
                var u = Floating.Part(Floating.Chance(i, 11) + f.Time * 0.8f);
                var k = i % 8;
                var x = -1.95f + 0.8f * k + 6.4f * MathF.Round((f.Slid + 1.5f - k * 0.8f) / 6.4f) - f.Slid;
                f.Add(new(x + 0.16f * (Floating.Chance(i, 12) - 0.5f), 1.62f + 0.24f * (Floating.Chance(i, 13) - 0.5f) + (k % 2 == 0 ? 0 : 0.2f), -1.95f), 0.008f * MathF.Sin(MathF.PI * u), new(1.8f, 1.5f, 0.6f), 1, Floating.Square);
            }
        },
        Finishes = new()
        {
            [Matter.Wood] = new(0xC98A4B, 0.70f, 0, 0), [Matter.DarkWood] = new(0x8A5427, 0.75f, 0, 0), [Matter.LampFoot] = new(0xFFC83D, 0.35f, 0.2f, 0), [Matter.Sign] = new(0xF2D27A, 0.5f, 0, 0), [Matter.Strip] = new(0xFFE9B0, 0.9f, Kind: 8),
            [Matter.TvShell] = new(0xC63A2E, 0.45f, 0, 0), [Matter.TvFront] = new(0xE0493A, 0.40f, 0, 0), [Matter.TvTrim] = new(0x2A1512, 0.5f, 0, 0),
        },
        Rack = new() { Hangs = 0.8f, Sways = (i, t) => new(0, 0.018f * MathF.Round(3 * MathF.Sin(t * 1.1f + i * 2.1f)) / 3, 0) },
        Build = ink =>
        {
            const float b = 0.40f;
            var f = new Fittings { Shell = Dome().Put(Ground()), Table = PixelTable(), Tv = PixelTv(ink), Bay = PixelBay, BayEnd = (_, _) => new() };
            Mesh Cubes(params (int X, int Y, int Z)[] at) { var m = new Mesh(); foreach (var (x, y, z) in at) m.Put(Box(Matter.OwnC, (x + 0.5f) * b, (y + 0.5f) * b, (z + 0.5f) * b, b, b, b)); return m; }
            void Many(Mesh m, float x, float y, float z, float every, float kind, Func<float, Matrix4x4>? moves = null) => f.Props.Add(new(m, At(x, y, z), NoShadow: true) { Every = every, Tint = new(kind / 8, 0, 0), Moves = moves });
            f.Props.Add(new(PixelSeat(), At(-0.42f, 0, 1.50f), NoShadow: true));
            // Steps of earth, walls of brick, and blocks that hang in the air as they do.
            Many(Cubes((0, 0, 0), (1, 0, 0), (2, 0, 0), (1, 1, 0), (2, 1, 0), (2, 2, 0), (3, 0, 0), (3, 1, 0), (3, 2, 0), (3, 3, 0)), 2.6f, 0, -3.6f, 12.8f, 0);
            Many(Cubes((0, 0, 0), (1, 0, 0), (0, 1, 0)), -3.0f, 0, -2.9f, 12.8f, 0);
            Many(Cubes((0, 0, 0), (1, 0, 0), (2, 0, 0)), 6.4f, 0, -3.0f, 12.8f, 3);
            Many(Cubes((0, 0, 0), (0, 1, 0), (0, 2, 0)), 8.4f, 0, -3.8f, 12.8f, 3);
            foreach (var (x, y, z, n) in new[] { (-1.6f, 1.25f, -2.6f, 3), (1.4f, 1.55f, -2.7f, 2), (4.6f, 1.05f, -2.5f, 3), (7.4f, 1.45f, -2.8f, 2) }) Many(Cubes([.. Enumerable.Range(0, n).Select(i => (i, 0, 0))]), x, y, z, 12.8f, 1, t => Matrix4x4.CreateTranslation(0, 0.02f * MathF.Sin(t * 1.1f + x), 0));
            foreach (var (x, y, z) in new[] { (-0.4f, 1.25f, -2.6f), (2.2f, 1.55f, -2.7f), (5.8f, 1.05f, -2.5f), (9.2f, 1.75f, -2.8f) })
                Many(Cubes((0, 0, 0)), x, y, z, 12.8f, 2, t => { var u = Floating.Part(t / 4.7f + x * 0.13f); return Matrix4x4.CreateTranslation(0, 0.02f * MathF.Sin(t * 1.1f + x) + (u < 0.06f ? 0.10f * MathF.Sin(MathF.PI * u / 0.06f) : 0), 0); });
            // Coins in a row, and one that jumps out of each block of gold.
            var coin = Voxels(0.028f, 2, Matter.OwnE, "..4444..", ".444444.", "44133344", "44133344", "44133344", "44133344", ".444444.", "..4444..");
            for (var i = 0; i < 8; i++) { var k = i; f.Props.Add(new(coin, At(-1.95f + 0.8f * i, 1.62f + (i % 2 == 0 ? 0 : 0.2f), -1.95f), NoShadow: true) { Every = 6.4f, Moves = t => Matrix4x4.CreateRotationY(t * 3.2f - k * 0.5f) * Matrix4x4.CreateTranslation(0, 0.03f * MathF.Sin(t * 2.2f - k * 0.7f), 0) }); }
            foreach (var (x, y, z) in new[] { (-0.4f, 1.25f, -2.6f), (2.2f, 1.55f, -2.7f), (5.8f, 1.05f, -2.5f), (9.2f, 1.75f, -2.8f) })
                f.Props.Add(new(coin, At(x + 0.2f, y + 0.4f, z + 0.2f), NoShadow: true) { Every = 12.8f, Travel = (t, _) => { var u = Floating.Part(t / 4.7f + x * 0.13f) / 0.16f; return (new(0, u < 1 ? 1.9f * u * (1 - u) * 1.3f : 0, 0), 1); }, Moves = t => Matrix4x4.CreateRotationY(t * 14) });
            // Who lives here: each has two pictures, that take turns.
            void Walks(string[] one, string[] two, float cube, float from, float y, float z, float every, float speed, float quick, float hop, int deep = 3)
            {
                var pictures = new[] { Voxels(cube, deep, Matter.OwnD, one), Voxels(cube, deep, Matter.OwnD, two) };
                for (var i = 0; i < 2; i++)
                {
                    var which = i;
                    f.Props.Add(new(pictures[i], Matrix4x4.CreateRotationY(speed < 0 ? MathF.PI : 0), NoShadow: true) { Every = every, Travel = (t, _) => { var step = Floating.Part(t * quick); return (new(from + speed * t, y + cube * one.Length / 2 + hop * MathF.Max(0, MathF.Sin(MathF.Tau * step)), z), (step < 0.5f ? 0 : 1) == which ? 1 : 0); } });
                }
            }
            string[] slime = ["....5555....", "..55555555..", ".5558555555.", ".5588555555.", "555505550555", "555505550555", "555555555555", "555550005555", "655555555556", ".6666666666."];
            string[] flat = ["............", "............", "...555555...", ".5555555555.", "555505550555", "555505550555", "555555555555", "555500000555", "655555555556", "666666666666"];
            Walks(flat, slime, 0.026f, 0, 0, -1.75f, 6.2f, 0.16f, 0.9f, 0.16f, 8);
            Walks([.. flat.Select(s => s.Replace('5', 'A').Replace('6', '9').Replace('8', '1'))], [.. slime.Select(s => s.Replace('5', 'A').Replace('6', '9').Replace('8', '1'))], 0.020f, 3, 0, -2.3f, 7.4f, -0.12f, 1.2f, 0.13f, 8);
            string[] knight = ["....22....", "...222E...", "..EEEEEE..", "..EEFFFF..", "..EEF1F1..", "..EEEEEE..", ".777EE7...", "7777777E1.", "7E77477E1.", ".E77777E1.", "..777774..", "..FF.FF...", "..FF..FF..", ".FFF...FF."];
            string[] other = ["...22.....", "...222E...", "..EEEEEE..", "..EEFFFF..", "..EEF1F1..", "..EEEEEE..", ".777EE7...", "7777777E1.", ".E77477E1.", ".E77777E1.", "..777774..", "...FFFF...", "...FFF....", "...FFFF..."];
            Walks(knight, other, 0.036f, 1.5f, 0, -2.15f, 15, 0.42f, 1.9f, 0, 4);
            string[] bird = ["....333...", ".3..3303..", ".333333344", "..33113...", "...333...."], down = ["....333...", "3...3303..", ".333333344", "..311333..", "..11333..."];
            Walks(bird, down, 0.022f, 0, 2.05f, -3.2f, 9, 0.75f, 2.6f, 0.05f);
            Walks([.. bird.Select(s => s.Replace('3', '7'))], [.. down.Select(s => s.Replace('3', '7'))], 0.018f, 4, 1.70f, -3.8f, 11, -0.55f, 3.1f, 0.05f);
            // Trees and flowers.
            var tree = Voxels(0.075f, 4, Matter.OwnD, "....5555....", "..55565555..", ".5555555565.", "555655555555", "556555565555", "555555555565", ".5565555555.", "..55555655..", ".....BB.....", ".....CB.....", ".....BB.....", ".....CB.....", "....BBBB....");
            foreach (var (x, z, s) in new[] { (-2.5f, -4.4f, 1.3f), (0.9f, -4.8f, 1.6f), (5.4f, -4.5f, 1.2f), (8.0f, -5.2f, 1.7f), (10.4f, -4.4f, 1.1f) }) f.Props.Add(new(tree, Matrix4x4.CreateTranslation(0, 0.075f * 6.5f, 0) * At(x, 0, z, 0, s), NoShadow: true) { Every = 14.4f });
            var flower = Voxels(0.022f, 2, Matter.OwnD, "..2.2..", ".22422.", "..444..", ".22422.", "..252..", "...5...", ".5.5...", ".555.5.", "...555.", "...5...");
            var blue = Voxels(0.022f, 2, Matter.OwnD, "..8.8..", ".88188.", "..111..", ".88188.", "..858..", "...5...", ".5.5...", ".555.5.", "...555.", "...5...");
            for (var i = 0; i < 14; i++) { var k = i; f.Props.Add(new(i % 2 == 0 ? flower : blue, At(-2.6f + i * 0.9f + 0.4f * Floating.Chance(i, 1), 0.11f, -1.2f - 1.4f * Floating.Chance(i, 2)), NoShadow: true) { Every = 12.6f, Moves = t => Matrix4x4.CreateTranslation(0, 0.11f, 0) * Matrix4x4.CreateRotationZ(0.09f * MathF.Round(2 * MathF.Sin(t * 1.4f + k)) / 2) * Matrix4x4.CreateTranslation(0, -0.11f, 0) }); }
            // A lamp out of blocks.
            f.Lamp = Box(Matter.DarkWood, 0, 0.02f, 0, 0.13f, 0.04f, 0.13f).Put(Box(Matter.DarkWood, 0, 0.12f, 0, 0.035f, 0.20f, 0.035f));
            var fire = new[] { Voxels(0.016f, 4, Matter.OwnE, "...3....", "..33..3.", ".3343...", ".34433..", "3441433.", ".344143.", "..3443.."), Voxels(0.016f, 4, Matter.OwnE, ".....3..", ".3..33..", "...3433.", "..33443.", ".3341443", ".341443.", "..3443..") };
            for (var i = 0; i < 2; i++) { var which = i; f.Props.Add(new(fire[i], At(-0.80f, Top + 0.275f, -0.47f), NoShadow: true) { Travel = (t, _) => (default, (int)(t * 5) % 2 == which ? 1 : 0) }); }
            return f;
        },
    });

    /// <summary>A small picture as a figure out of cubes. Every sign is a colour of the sheet in Pixels.hlsl, and a dot is for nothing there.</summary>
    private static Mesh Voxels(float cube, int deep, Matter of, params string[] rows)
    {
        var m = new Mesh();
        var (w, h) = (rows.Max(r => r.Length), rows.Length);
        char Is(int x, int y) => y < 0 || y >= h || x < 0 || x >= rows[y].Length ? '.' : rows[y][x];
        for (var y = 0; y < h; y++) for (var x = 0; x < w; x++)
        {
            if (Is(x, y) is var c && c == '.') continue;
            var colour = Convert.ToInt32(c.ToString(), 16);
            var at = new Vector3((x + 0.5f - w / 2f) * cube, (h / 2f - y - 0.5f) * cube, 0);
            // It gets thinner to its edges, so that it looks round.
            var edge = Enumerable.Range(1, 3).TakeWhile(i => Is(x - i, y) != '.' && Is(x + i, y) != '.' && Is(x, y - i) != '.' && Is(x, y + i) != '.').Count();
            var d = Math.Max(1, Math.Min(deep, deep / 2 + edge * 2)) * cube;
            foreach (var (n, a, b, l) in new[] { (Z, X, Y, d), (-Z, -X, Y, d), (X, -Z, Y, cube), (-X, Z, Y, cube), (Y, X, -Z, cube), (-Y, X, Z, cube) })
            {
                var (sa, sb) = (MathF.Abs(a.Z) > 0 ? d : cube, MathF.Abs(b.Z) > 0 ? d : cube);
                m.Quad(at + n * l / 2, a * sa, b * sb, of, colour, 0, colour, 0);
            }
        }
        return m;
    }
}
