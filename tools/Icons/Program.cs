// Makes the pictures of the consoles for the bar above the shelves: photographs of the models that stand in the game room, taken in a small studio.
// dotnet run --project tools/Icons -c Release -- src/Room/icons [rays] [console ...]
// Run it again when a model changes, or for a new console, which needs a line in Views when it should not be seen from the usual side.
using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Retro.Room;

internal static class Icons
{
    /// <summary>From where it is seen, in degrees, how bright, and how high its picture is against the others.</summary>
    private sealed record View(float Yaw = -28, float Pitch = 32, float Bright = 1, float High = 1);
    private static readonly Dictionary<string, View> Views = new()
    {
        ["gb"] = new(-24, 12), ["gbc"] = new(-24, 12), ["gba"] = new(-20, 16), ["gg"] = new(-20, 16, 1.5f), ["mac"] = new(-30, 16), ["dos"] = new(-28, 18), ["arcade"] = new(-34, 14, 1.15f),
        ["genesis"] = new(Bright: 1.7f), ["sms"] = new(Bright: 1.5f), ["n64"] = new(Pitch: 28, Bright: 1.7f), ["ps2"] = new(34, 16, 1.8f), ["xbox"] = new(Bright: 1.7f), ["ps3"] = new(Pitch: 26, Bright: 1.7f), ["gc"] = new(-32, 28, 1.15f),
        ["lately"] = new(-22, 14, 1.1f), ["favourites"] = new(-22, 12, 1.2f),
    };

    private const int Wide = 440, High = 288;

    [STAThread]
    private static void Main(string[] args)
    {
        System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal;
        var folder = Directory.CreateDirectory(args[0]).FullName;
        var rays = args.Length > 1 ? int.Parse(args[1]) : 600;
        var only = args.Skip(2).ToHashSet();
        foreach (var id in Kit.All.Keys.Append("lately").Append("favourites"))
        {
            if (only.Count > 0 && !only.Contains(id)) continue;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var ink = new Ink();
            var parts = Things.Of(id, ink);
            var trace = new Trace(ink.Finish(), Things.Screen(id));
            foreach (var (shape, at, part) in parts) trace.Add(shape, at, part);
            var v = Views.GetValueOrDefault(id) ?? new();
            var (pixels, w, h) = trace.Picture(v.Yaw, v.Pitch, Wide, (int)(High * v.High), rays, v.Bright);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4)));
            using (var f = File.Create(Path.Combine(folder, id + ".png"))) png.Save(f);
            Console.WriteLine($"{id}: {w} x {h}, {clock.Elapsed.TotalSeconds:0.0} s");
        }
    }

    /// <summary>What is photographed.</summary>
    private static class Things
    {
        private static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY, Z = Vector3.UnitZ;

        public static List<(Mesh, Matrix4x4, int)> Of(string id, Ink ink) => id switch
        {
            "lately" => [(Clock(), Matrix4x4.Identity, 0)],
            "favourites" => [(Furniture.Star(), Matrix4x4.Identity, 0)],
            "arcade" => Cabinet(ink),
            "dos" => [.. Parts(id, ink), .. Monitor()],
            "mac" => [.. Parts(id, ink), (new Mesh().Quad(new(0, 0.1620f, 0.0906f), X * 0.1350f, Y * 0.1030f, Matter.TvTrim), Matrix4x4.Identity, 1)],
            "ps2" => [.. Parts(id, ink).Select(p => (p.Item1, p.Item2 * Matrix4x4.CreateRotationZ(MathF.PI / 2), p.Item3)), .. Stand()],
            _ => Parts(id, ink),
        };

        /// <summary>The console by itself: without its controllers and their plugs, and handhelds without what they stand on.</summary>
        private static List<(Mesh, Matrix4x4, int)> Parts(string id, Ink ink)
        {
            var all = Kit.All[id].Console(ink).ToList();
            if (all.FindIndex(p => p.Cable) is >= 0 and var cable) all = all[..cable];
            if (Kit.All[id] is VibeCast.Retro.Room.Kits.Handheld) all = all[..^2];
            return [.. all.Where(p => !p.Pad && !p.Shape.Vertices.Any(v => ((Matter)(int)v.Matter).ToString() == "PadBlack")).Select(p => (p.Shape, p.Moves?.Invoke(new(1, 0, 0)) ?? Matrix4x4.Identity, p.Screen ? 1 : p.Led ? 2 : 0))];
        }

        private static IEnumerable<(Mesh, Matrix4x4, int)> Stand()
        {
            yield return (new Mesh().Block(new(-0.039f, -0.1560f, 0), new(0.110f, 0.010f, 0.150f), 0.003f, Matter.PadBlue, 3), Matrix4x4.Identity, 0);
        }

        /// <summary>The television is its screen in the room. By itself it needs one of its own.</summary>
        private static IEnumerable<(Mesh, Matrix4x4, int)> Monitor()
        {
            const float w = 0.330f, h = 0.270f, y = 0.282f, z = 0.130f;
            var m = new Mesh();
            m.Block(new(0, 0.120f, 0), new(0.200f, 0.075f, 0.170f), 0.008f, Matter.Cream, 3);
            m.Block(new(0, y, z - 0.040f), new(w, h, 0.080f), 0.012f, Matter.Cream, 4);
            m.Block(new(0, y, z - 0.150f), new(w - 0.05f, h - 0.05f, 0.180f), 0.030f, Matter.Cream, 4);
            m.Block(new(0, y + 0.012f, z), new(w - 0.044f, h - 0.060f, 0.004f), 0.0015f, Matter.DmgDark, 2);
            m.Block(new(0.120f, y - h / 2 + 0.018f, z + 0.001f), new(0.026f, 0.012f, 0.005f), 0.0015f, Matter.DmgGrey, 2);
            yield return (m, Matrix4x4.Identity, 0);
            yield return (new Mesh().Quad(new(0, y + 0.012f, z + 0.0026f), X * (w - 0.066f), Y * (h - 0.082f), Matter.TvTrim), Matrix4x4.Identity, 1);
        }

        /// <summary>A whole machine, for what is only a box with a slot in the room.</summary>
        private static List<(Mesh, Matrix4x4, int)> Cabinet(Ink ink)
        {
            var all = new List<(Mesh, Matrix4x4, int)>();
            // From the side: how far to the front, and how high.
            Vector2[] line = [new(-0.36f, 0), new(0.28f, 0), new(0.28f, 0.80f), new(0.42f, 0.90f), new(0.42f, 0.97f), new(0.12f, 1.08f), new(0.00f, 1.50f), new(0.24f, 1.55f), new(0.27f, 1.78f), new(-0.28f, 1.82f), new(-0.36f, 1.74f)];
            var m = new Mesh();
            foreach (var s in new[] { -1, 1 })
            {
                m.Put(new Mesh().Plate(line, 0.030f, 0.006f, Matter.Navy, 2), Matrix4x4.CreateRotationY(-MathF.PI / 2) * Matrix4x4.CreateTranslation(s * 0.325f, 0, 0));
                // Stripes on its side.
                for (var i = 0; i < 3; i++)
                {
                    var (a, b) = (new Vector2(-0.345f, 0.30f + i * 0.13f), new Vector2(0.27f, 0.62f + i * 0.13f - (i == 2 ? 0.10f : 0)));
                    var mid = (a + b) / 2;
                    var up = Vector3.Normalize(new Vector3(0, b.X - a.X, -(b.Y - a.Y)));
                    if (i < 2) m.Quad(new(s * 0.3405f, mid.Y, mid.X), new Vector3(0, b.Y - a.Y, b.X - a.X) * -s, up * 0.095f, i == 0 ? Matter.Pink : Matter.Yellow);
                }
            }
            Mesh Sheet(int from, float inset, float wide, Matter c)
            {
                var (a, b) = (line[from], line[from + 1]);
                var along = b - a;
                var (mid, up) = ((a + b) / 2, new Vector3(0, along.Y, along.X));
                var n = Vector3.Normalize(Vector3.Cross(X, up));
                return new Mesh().Quad(new Vector3(0, mid.Y, mid.X) - n * inset, X * wide, up, c);
            }
            for (var i = 1; i < line.Length - 1; i++) m.Put(Sheet(i, i is 5 or 7 ? 0.03f : 0.012f, 0.62f, i == 4 ? Matter.TvTrim : i is 5 or 6 ? Matter.CaseBlack : i == 2 ? Matter.Pink : Matter.TvShell));
            // The door for the coins.
            m.Block(new(0, 0.42f, 0.272f), new(0.30f, 0.34f, 0.02f), 0.006f, Matter.Silver, 2);
            foreach (var s in new[] { -1, 1 }) { m.Block(new(s * 0.07f, 0.48f, 0.284f), new(0.07f, 0.09f, 0.01f), 0.004f, Matter.TvTrim, 2); m.Block(new(s * 0.07f, 0.48f, 0.290f), new(0.045f, 0.05f, 0.008f), 0.003f, Matter.GlowRed, 1); }
            // A stick with a ball, and buttons, on the slope.
            var slope = Matrix4x4.CreateRotationX(-MathF.PI / 2 + MathF.Atan2(1.08f - 0.97f, 0.30f)) * Matrix4x4.CreateTranslation(0, 1.012f, 0.272f);
            var ball = new (float, float)[13];
            for (var i = 0; i < ball.Length; i++) { var a = -MathF.PI / 2 + MathF.PI * i / 12; ball[i] = (MathF.Max(0.0001f, 0.036f * MathF.Cos(a)), 0.105f + 0.036f * MathF.Sin(a)); }
            m.Put(new Mesh().Turned(Matter.Chrome, true, false, 24, (0.010f, 0), (0.010f, 0.09f)).Put(new Mesh().Turned(Matter.Red, false, false, 36, ball)), Matrix4x4.CreateTranslation(-0.17f, 0, 0) * slope);
            Matter[] buttons = [Matter.Yellow, Matter.White, Matter.Teal, Matter.Red, Matter.Lime, Matter.Pink];
            for (var i = 0; i < 6; i++) m.Put(new Mesh().Turned(buttons[i], true, false, 28, (0.029f, 0), (0.029f, 0.014f), (0.024f, 0.022f)), Matrix4x4.CreateTranslation(0.01f + i % 3 * 0.085f, 0.04f - i / 3 * 0.085f, 0) * slope);
            all.Add((m, Matrix4x4.Identity, 0));
            // Its picture, and the sign that is lit from behind.
            var glass = Sheet(5, 0.024f, 0.52f, Matter.TvTrim);
            all.Add((glass, Matrix4x4.Identity, 1));
            all.Add((Sheet(7, 0.022f, 0.60f, Matter.Yellow), Matrix4x4.Identity, 3));
            return all;
        }

        private static Mesh Clock()
        {
            var m = new Mesh();
            m.Put(new Mesh().Turned(Matter.Silver, true, false, 96, (0.050f, -0.008f), (0.052f, -0.006f), (0.052f, 0.006f), (0.050f, 0.009f), (0.046f, 0.009f), (0.044f, 0.004f)));
            m.Put(new Mesh().Turned(Matter.White, true, false, 96, (0.0445f, 0.0045f), (0.0001f, 0.0045f)));
            for (var i = 0; i < 12; i++) m.Put(new Mesh().Block(new(0, 0.038f, 0.0052f), new(i % 3 == 0 ? 0.004f : 0.0022f, 0.007f, 0.001f), 0, Matter.TvTrim), Matrix4x4.CreateRotationZ(i * MathF.PI / 6));
            m.Put(new Mesh().Block(new(0, 0.010f, 0.0066f), new(0.0056f, 0.026f, 0.0014f), 0.0006f, Matter.TvTrim), Matrix4x4.CreateRotationZ(1.05f));
            m.Put(new Mesh().Block(new(0, 0.014f, 0.0082f), new(0.0044f, 0.036f, 0.0014f), 0.0006f, Matter.TvTrim), Matrix4x4.CreateRotationZ(0.0f));
            m.Put(new Mesh().Turned(Matter.Orange, true, false, 30, (0.0046f, 0.0050f), (0.0046f, 0.0100f), (0.0030f, 0.0112f)));
            return m;
        }

        /// <summary>What the screen of a handheld shows, in the light of the console.</summary>
        public static Func<int, Vector2, Vector3> Screen(string id) => (part, p) =>
        {
            Vector3 L(uint c) => Renderer.Linear(c);
            static bool On(string[] rows, float x, float y) => x >= 0 && y >= 0 && (int)y < rows.Length && (int)x < rows[(int)y].Length && rows[(int)y][(int)x] == '#';
            if (part == 3)
            {
                // The sign: a sunset in stripes.
                var c = Vector3.Lerp(L(0xFF3D8B), L(0xFFC233), p.Y);
                return (Math.Abs(p.X - 0.5f) < 0.34f && Math.Abs(p.Y - 0.5f) < 0.24f ? On(["###  #    ##  # #", "# #  #   #  # # #", "###  #   ####  # ", "#    #   #  #  # ", "#    ### #  #  # "], (p.X - 0.18f) / 0.64f * 17, (p.Y - 0.26f) / 0.48f * 5) ? L(0x2A1050) : c : c) * 1.5f;
            }
            if (id == "arcade")
            {
                // Rows of visitors, a ship and its shot.
                string[] one = ["  #     #  ", "   #   #   ", "  #######  ", " ## ### ## ", "###########", "# ####### #", "# #     # #", "   ## ##   "];
                var (x, y) = (p.X * 60, p.Y * 48);
                for (var row = 0; row < 3; row++) for (var i = 0; i < 4; i++) if (On(one, x - 4 - i * 14, y - 5 - row * 10)) return L(new[] { 0xFF5C8Au, 0xFFD23Fu, 0x57E0FFu }[row]) * 2.0f;
                if (On(["    #    ", "   ###   ", " ####### ", "#########"], x - 26, y - 41)) return L(0x7CFF6B) * 2.0f;
                return Math.Abs(x - 30.5f) < 0.6f && y is > 35 and < 39 ? new Vector3(2) : L(0x0B0B2A) * 1.4f;
            }
            if (id == "dos")
            {
                var (x, y) = (p.X * 34, p.Y * 24);
                string[] prompt = ["### #   #   #   ", "#   #  #   #    ", "#      # #  #   ", "#   #  #   #    ", "### # #   #  ###"];
                return L(On(prompt, (x - 3) * 1.05f, (y - 3) * 0.9f) || On(["## ### ## # ## # ###", "# ## ### ## ##"], x - 3, (y - 12) / 2) && y % 2 < 1.2f ? 0x7CFF9Au : 0x06281Cu) * 1.5f;
            }
            if (id == "mac")
            {
                var (x, y) = (p.X * 40, p.Y * 30);
                if (y < 2.6f) return L(x is > 2 and < 13 && y is > 0.9f and < 1.8f && (int)x % 4 != 0 ? 0x20242Au : 0xF4F6F4u) * 1.1f;
                if (x is > 8 and < 32 && y is > 7 and < 24) return L(x is < 8.8f or > 31.2f || y is < 7.8f or > 23.2f || y is > 7.8f and < 10.4f && (int)(y * 2) % 2 == 0 || On(["##### ### ####", "#### ##### ##", "### #### #####", "##### ##"], x - 13, (y - 12.5f) / 1.25f) && (y - 12.5f) / 1.25f % 1 < 0.55f ? 0x20242Au : 0xFFFFFFu) * 1.1f;
                return L(0x8FA6B4) * 1.0f;
            }
            p.Y = 1 - p.Y;
            // A small landscape: a sun over hills.
            var hill = 0.66f + 0.10f * MathF.Sin(p.X * 7 + 0.6f) - 0.05f * MathF.Sin(p.X * 15);
            var sun = Vector2.Distance(p * new Vector2(1.15f, 1), new(0.80f, 0.34f)) < 0.15f;
            if (id == "gb") return L(p.Y > hill ? 0x4E6B1Cu : sun ? 0xD8E070u : 0xA9BE33u) * 0.9f;
            return p.Y > hill ? L(0x2FA35C) * 1.1f : sun ? L(0xFFE27A) * 1.6f : Vector3.Lerp(L(0x3E8CF0), L(0xBFE6FF), p.Y * 1.3f) * 1.2f;
        };
    }
}
