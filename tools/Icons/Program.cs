// Makes the pictures of the consoles for the bar above the shelves: photographs of the models that stand in the game room, taken in a small studio.
// dotnet run --project tools/Icons -c Release -- src/Room/icons [rays] [console ...]
// dotnet run --project tools/Icons -c Release -- <folder> beside [console ...]
//   the same consoles as they stand beside the characters of a shared game, and how one is thrown to somebody else.
// dotnet run --project tools/Icons -c Release -- <folder> pads [rays] [console ...]
//   only the controllers, or with 0 rays how long they take to make, from in front, from the side, from behind and from below, for working on them.
// Run it again when a model changes, or for a new console, which needs a line in View (src/Room/Showpiece.cs) when it should not be seen from the usual side.
using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Retro.Room;

internal static class Icons
{
    private const int Wide = 440, High = 288;

    [STAThread]
    private static void Main(string[] args)
    {
        System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal;
        var folder = Directory.CreateDirectory(args[0]).FullName;
        if (args.Length > 1 && args[1] == "beside") { Beside.Draw(folder, args[2..]); return; }
        if (args.Length > 1 && args[1] == "pads") { Pads(folder, args.Length > 2 ? int.Parse(args[2]) : 60, [.. args.Skip(3)]); return; }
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
            var v = View.Of(id);
            var (pixels, w, h) = trace.Picture(v.Yaw, v.Pitch, Wide, (int)(High * v.High), rays, v.Bright);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4)));
            using (var f = File.Create(Path.Combine(folder, id + ".png"))) png.Save(f);
            Console.WriteLine($"{id}: {w} x {h}, {clock.Elapsed.TotalSeconds:0.0} s");
        }
    }

    /// <summary>The controllers of each console on one sheet, each seen from several sides.</summary>
    private static void Pads(string folder, int rays, HashSet<string> only)
    {
        if (rays == 0)
        {
            // No pictures, only how long each takes to make, the best of five.
            foreach (var m in typeof(Grips).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static).Where(m => m.ReturnType == typeof(Mesh) && m.GetParameters() is [{ ParameterType: var t }] && t == typeof(Ink)))
                Console.WriteLine($"{m.Name}: {Enumerable.Range(0, 5).Min(_ => { var c = System.Diagnostics.Stopwatch.StartNew(); m.Invoke(null, [new Ink()]); return c.Elapsed.TotalMilliseconds; }):0} ms");
            return;
        }
        foreach (var (id, kit) in Kit.All)
        {
            if (only.Count > 0 && !only.Contains(id)) continue;
            var ink = new Ink();
            var shapes = kit.Console(ink).Where(p => p.Pad).Select(p => p.Shape).ToList();
            if (shapes.Count == 0) continue;
            var writing = ink.Finish();
            for (var i = 0; i < shapes.Count; i++)
            {
                const int w = 900, h = 640;
                var v = new DrawingVisual();
                using (var d = v.RenderOpen())
                {
                    d.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x70, 0x78, 0x84)), null, new(0, 0, w * 3, h * 2));
                    foreach (var (n, yaw, pitch) in new[] { (0, 0f, 88f), (1, -32f, 38f), (2, 0f, 18f), (3, 90f, 4f), (4, 180f, 30f), (5, 0f, -88f) })
                    {
                        var trace = new Trace(writing, null);
                        trace.Add(shapes[i], Matrix4x4.Identity, 0);
                        var (pixels, pw, ph) = trace.Picture(yaw, pitch, w - 40, h - 40, rays, 1.15f);
                        d.DrawImage(BitmapSource.Create(pw, ph, 96, 96, PixelFormats.Bgra32, null, pixels, pw * 4), new(n % 3 * w + (w - pw) / 2, n / 3 * h + (h - ph) / 2, pw, ph));
                    }
                }
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w * 3, h * 2, 96, 96, PixelFormats.Bgr32, null, Ink.Pixels(v, w * 3, h * 2), w * 12)));
                using var f = File.Create(Path.Combine(folder, $"pad_{id}{(i > 0 ? i + 1 : "")}.png"));
                png.Save(f);
                Console.WriteLine($"{id} {i + 1}: {shapes[i].Count.Corners / 3} triangles");
            }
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
            _ => [.. Showpiece.Parts(id, ink).Select(p => (p.Shape, p.At, (int)p.What))],
        };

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
            // The glass of a tube goes from -1 to 1, and up.
            if (id is "arcade" or "dos" or "mac") p = new((p.X + 1) / 2, (1 - p.Y) / 2);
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
