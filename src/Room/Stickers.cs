using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast.Retro.Room;

/// <summary>
/// The real stickers of cartridges and the real prints of discs, out of the scans of the LaunchBox Games Database. Which scan belongs to which game is
/// in src/data/media, made by tools/media.py. A scan of a cartridge shows all of it, so its sticker is cut out here: nearly all of one kind of
/// cartridge were scanned or drawn to the same outline, which is known by its shape.
/// </summary>
internal static class Stickers
{
    /// <summary>Goes up when something is cut out differently, so that what was kept is made anew.</summary>
    public const int Version = 4;

    private sealed class Scans
    {
        [JsonPropertyName("pictures")] public string[] Pictures { get; init; } = [];
        [JsonPropertyName("games")] public Dictionary<string, int> Games { get; init; } = [];
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Scans>> Read = [];
    private static Scans Of(string system) => Read.GetOrAdd(system, id => new(() =>
    {
        using var packed = Assembly.GetExecutingAssembly().GetManifestResourceStream("media." + id + ".json.gz");
        if (packed is null) return new();
        using var open = new GZipStream(packed, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<Scans>(open)!;
    })).Value;

    /// <summary>The same picture at the other address of the same database. Now and then only one of the two answers.</summary>
    public static string Other(string address) => address.Replace("https://images.launchbox-app.com/", "https://gamesdb-images.launchbox.gg/");

    /// <summary>Where the scan of a game is, or null when there is none.</summary>
    public static string? Address(Game g) => g.Fact is { } f && Of(g.Console.Id) is var all && all.Games.TryGetValue(f.Name, out var n) && n < all.Pictures.Length
        ? "https://images.launchbox-app.com/" + Uri.EscapeDataString(all.Pictures[n]) : null;

    /// <summary>A kind of cartridge: the shapes its scans have, as width by height, and where its sticker is in them, from 0 to 1.</summary>
    /// <param name="Loose">These are photographs, which differ a little, so the edges are looked for near by.</param>
    private sealed record Shape(double From, double To, double Left, double Top, double Right, double Bottom, bool Loose = false);

    /// <summary>Cartridges of a Game Boy lie a little differently in every photograph, more to the side and higher or lower.</summary>
    private static IEnumerable<Shape> Photographs(double top, double bottom) =>
        from down in new[] { 0, -0.018, 0.018, -0.036 } from more in new[] { 0, 0.036 } select new Shape(0.84, 0.945, 0.135, top + down, 0.867 + more, bottom + down, true);

    private static readonly Dictionary<string, Shape[]> Shapes = new()
    {
        ["snes"] = [new(1.50, 1.63, 0.195, 0.004, 0.808, 0.436), new(1.32, 1.50, 0.066, 0.056, 0.934, 0.466)], // The American one, and that of everywhere else.
        ["nes"] = [new(0.86, 0.92, 0.404, 0.004, 0.864, 0.672, true)],
        // The usual one, without what is seen of the title on its upper edge, the tall one of Electronic Arts, and the one another cartridge goes on.
        ["genesis"] = [new(1.47, 1.62, 0.146, 0.038, 0.860, 0.885), new(1.04, 1.12, 0.216, 0.004, 0.920, 0.814), new(1.445, 1.46, 0.015, 0.262, 0.985, 0.447)],
        ["genesis.accolade"] = [new(1.02, 1.14, 0.130, 0.004, 0.872, 0.782)],
        ["nes.tengen"] = [new(0.84, 0.96, 0.115, 0.302, 0.885, 0.970)],
        ["n64"] = [new(1.44, 1.56, 0.256, 0.088, 0.744, 0.910)],
        ["gb"] = [new(0.9155, 0.9255, 0.133, 0.307, 0.873, 0.871), .. Photographs(0.297, 0.868)],
        // The last one is long, for the battery of what makes it shake.
        ["gbc"] = [new(0.9155, 0.9255, 0.133, 0.307, 0.873, 0.871), .. Photographs(0.310, 0.885), new(0.66, 0.70, 0.045, 0.040, 0.935, 0.264)],
        ["gba"] = [new(1.64, 1.72, 0.144, 0.234, 0.858, 0.858), new(1.72, 1.80, 0.135, 0.230, 0.865, 0.874)],
        ["gba.sun"] = [new(1.36, 1.43, 0.090, 0.390, 0.920, 0.880, true), new(1.306, 1.34, 0.092, 0.424, 0.908, 0.902, true), new(1.28, 1.306, 0.094, 0.395, 0.908, 0.862, true), new(1.64, 1.72, 0.144, 0.234, 0.858, 0.858)],
        ["gba.tilt"] = [new(1.29, 1.39, 0.084, 0.415, 0.916, 0.905, true), new(1.29, 1.39, 0.082, 0.455, 0.933, 0.926, true)],
        ["gba.rumble"] = [new(1.24, 1.31, 0.074, 0.429, 0.919, 0.914, true), new(1.24, 1.31, 0.087, 0.432, 0.908, 0.910, true)],
        ["gba.gyro"] = [new(1.05, 1.13, 0.084, 0.518, 0.916, 0.922, true), new(0.97, 1.05, 0.070, 0.530, 0.945, 0.910, true)],
        ["gg"] = [new(0.95, 1.01, 0.113, 0.192, 0.911, 0.769)],
        ["arcade"] = [new(1.60, 7.00, 0, 0, 1, 1)], // The sign above the machine, all of it.
        ["sms"] = [new(1.50, 1.62, 0.010, 0.010, 0.990, 0.215)],
    };

    /// <summary>The sticker or the print, as large as a cover is on the graphics card. Null when the scan shows something else than expected.</summary>
    public static byte[]? Cut(BitmapSource scan, Kit kit, bool disc, string form = "") => Found(scan, kit, disc, form) is { } v ? Ink.Pixels(v, N, N) : null;

    /// <summary>The same as large as it is wanted, for looking at it from near by: out of the scan, or what stands in for that.</summary>
    /// <param name="cover">The front of its box, for a game without a scan. Null when there is none of that either.</param>
    public static Visual Large(BitmapSource? scan, Func<BitmapSource?> cover, Game g, Kit kit, int w, int h)
    {
        if ((scan is null ? null : Found(scan, kit, g.Console.Discs, Shells.Of(g).Form)) is not { } v)
        {
            BitmapSource from;
            if (cover() is { } c)
            {
                const int sharp = 1024;
                from = Picture(Ink.Pixels(Sheets.Whole(c, sharp, sharp, kit.Printed.X / kit.Printed.Y), sharp, sharp), sharp);
            }
            else from = Picture(Pictures.Front(null, g, kit), N);
            v = Instead(from, g, kit);
        }
        v.Transform = new ScaleTransform((double)w / N, (double)h / N);
        return new ContainerVisual { Children = { v } };
    }

    /// <summary>The same, drawn on a square of <see cref="N"/>.</summary>
    private static DrawingVisual? Found(BitmapSource scan, Kit kit, bool disc, string form)
    {
        var (w, h) = (scan.PixelWidth, scan.PixelHeight);
        if (w < 100 || h < 60 || (long)w * h > 40_000_000) return null;
        var all = new FormatConvertedBitmap(scan, PixelFormats.Bgra32, null, 0);
        var p = new byte[w * h * 4];
        all.CopyPixels(p, w * 4, 0);
        var (left, top, right, bottom) = Seen(p, w, h, disc);
        double wide = right - left, high = bottom - top, shape = wide / high;
        if (wide < 90 || high < 50) return null;
        if (disc) return shape is < 0.94 or > 1.06 ? null : Print(Whole(p, w, h), new(left, top, wide, high));
        // One that was drawn is known for sure. Of several that may fit a photograph, it is the one with the clearest edges all around.
        var (most, part) = (-1.0, default(Rect));
        foreach (var s in (Shapes.GetValueOrDefault($"{kit.Id}.{form}") ?? Shapes.GetValueOrDefault(kit.Id) ?? []).Where(s => shape >= s.From && shape < s.To))
        {
            double x0 = left + s.Left * wide, x1 = left + s.Right * wide, y0 = top + s.Top * high, y1 = top + s.Bottom * high, a, b, c = 0, d;
            var (px, py) = (wide * 0.022, high * 0.022);
            var (u0, u1) = (Edge(p, w, x0, px, y0, y1, true, 1, out a), Edge(p, w, x1, px, y0, y1, true, -1, out b));
            var v0 = s.Top > 0.01 ? Edge(p, w, y0, py, x0, x1, false, 1, out c) : y0;
            var v1 = Edge(p, w, y1, py, x0, x1, false, -1, out d);
            if (s.Loose) (x0, x1, y0, y1) = (u0, u1, v0, v1);
            var clear = Math.Min(a, 45) + Math.Min(b, 45) + Math.Min(c, 45) + Math.Min(d, 45);
            if (!s.Loose) clear = 1000;
            if (clear > most) (most, part) = (clear, new(x0, y0, x1 - x0, y1 - y0));
        }
        return most < 0 ? null : Paste(Whole(p, w, h), part, kit.StickerOf(form));
    }

    private static BitmapSource Whole(byte[] p, int w, int h)
    {
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, p, w * 4);
        b.Freeze();
        return b;
    }

    /// <summary>What is not empty around it. Some scans lie on a white ground instead, those of discs on a black one too.</summary>
    private static (int Left, int Top, int Right, int Bottom) Seen(byte[] p, int w, int h, bool disc)
    {
        bool Clear(int x, int y) => p[(y * w + x) * 4 + 3] <= 40;
        var ground = 0;
        var plain = false;
        {
            var c = new[] { 0, w - 1, (h - 1) * w, h * w - 1 };
            plain = c.All(i => p[i * 4 + 3] > 200 && Enumerable.Range(0, 3).All(k => Math.Abs(p[i * 4 + k] - p[k]) < 12) && (disc || p[i * 4] > 240 && p[i * 4 + 1] > 240 && p[i * 4 + 2] > 240));
        }
        bool Empty(int x, int y)
        {
            if (Clear(x, y)) return true;
            if (!plain) return false;
            var i = (y * w + x) * 4;
            return Math.Abs(p[i] - p[ground]) + Math.Abs(p[i + 1] - p[ground + 1]) + Math.Abs(p[i + 2] - p[ground + 2]) < 40;
        }
        // A few stray points are nothing.
        bool Row(int y) { var n = 0; for (var x = 0; x < w; x++) if (!Empty(x, y) && ++n > 2) return true; return false; }
        bool Column(int x) { var n = 0; for (var y = 0; y < h; y++) if (!Empty(x, y) && ++n > 2) return true; return false; }
        var (left, top, right, bottom) = (0, 0, w, h);
        while (top < bottom && !Row(top)) top++;
        while (bottom > top && !Row(bottom - 1)) bottom--;
        while (left < right && !Column(left)) left++;
        while (right > left && !Column(right - 1)) right--;
        return (left, top, right, bottom);
    }

    /// <summary>The strongest straight edge near a place. What is nearer counts more, so that nothing within the picture is taken for it.</summary>
    private static double Edge(byte[] p, int w, double at, double reach, double from, double to, bool upright, int inwards, out double best)
    {
        var h = p.Length / 4 / w;
        var most = (upright ? w : h) - 2;
        best = 0;
        var place = at;
        double a = from + (to - from) * 0.12, b = to - (to - from) * 0.12, step = Math.Max(1, (b - a) / 160);
        for (var i = (int)Math.Max(1, at - reach); i <= Math.Min(most, at + reach); i++)
        {
            double sum = 0;
            var n = 0;
            for (var t = a; t < b; t += step, n++)
            {
                var (q, r) = upright ? (((int)t * w + i - 1) * 4, ((int)t * w + i + 1) * 4) : (((i - 1) * w + (int)t) * 4, ((i + 1) * w + (int)t) * 4);
                sum += Math.Min(90, Math.Abs(p[q] - p[r]) + Math.Abs(p[q + 1] - p[r + 1]) + Math.Abs(p[q + 2] - p[r + 2]));
            }
            var strong = sum / n * (1 - 0.5 * Math.Abs(i - at) / reach);
            if (strong > best) (best, place) = (strong, i);
        }
        // Without a clear one it stays where it mostly is.
        return best < 14 ? at : place + inwards * 1.5;
    }

    private const int N = Renderer.CoverSize;

    private static DrawingVisual Paste(BitmapSource from, Rect part, double shape)
    {
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var d = v.RenderOpen())
        {
            var own = part.Width / part.Height;
            var to = new Rect(0, 0, N, N);
            // A sticker of quite another shape stays whole, on the colour it has at its edge.
            if (own / shape is < 0.84 or > 1.19)
            {
                d.DrawRectangle(new SolidColorBrush(Around(from, part)), null, to);
                var (w, h) = own > shape ? ((double)N, N * shape / own) : (N * own / shape, (double)N);
                to = new((N - w) / 2, (N - h) / 2, w, h);
            }
            d.DrawRectangle(Part(from, part), null, to);
        }
        return v;
    }

    private static ImageBrush Part(BitmapSource from, Rect part) => new(from) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new(part.X * from.Width / from.PixelWidth, part.Y * from.Height / from.PixelHeight, part.Width * from.Width / from.PixelWidth, part.Height * from.Height / from.PixelHeight), Stretch = Stretch.Fill };

    private static Color Around(BitmapSource from, Rect part)
    {
        var p = new byte[4];
        var colours = new List<Color>();
        for (var i = 1; i < 10; i++)
            foreach (var y in new[] { 0.04, 0.96 })
            {
                from.CopyPixels(new Int32Rect((int)(part.X + part.Width * i / 10), (int)(part.Y + part.Height * y), 1, 1), p, 4, 0);
                colours.Add(Color.FromRgb(p[2], p[1], p[0]));
            }
        return colours.OrderBy(c => c.R + c.G * 2 + c.B).ElementAt(colours.Count / 2);
    }

    /// <summary>A disc from edge to edge. Where one sees through it, there is the silver of ours.</summary>
    private static DrawingVisual Print(BitmapSource from, Rect part)
    {
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var d = v.RenderOpen())
        {
            d.DrawRectangle(Silver, null, new Rect(0, 0, N, N));
            d.DrawRectangle(Part(from, part), null, new Rect(0, 0, N, N));
        }
        return v;
    }
    private static readonly Brush Silver = Ink.Solid(0x9A9DA6);

    /// <summary>Which part of the front of a box is its picture, from 0 to 1, and the colour of the strip beside it, if it has one.</summary>
    private static (double First, double Last, Color? Colour) Strip(BitmapSource from, Kit kit)
    {
        // Where it ends, and whether it is on the right.
        var (at, right) = kit.Id switch { "genesis" or "gb" => (0.15, false), "gg" or "gbc" => (0.16, false), "gba" => (0.19, false), "n64" => (0.84, true), _ => (0, false) };
        if (at == 0) return (0, 1, null);
        var cover = new byte[N * N * 4];
        (from.PixelWidth == N ? from : new TransformedBitmap(from, new ScaleTransform((double)N / from.PixelWidth, (double)N / from.PixelHeight))).CopyPixels(cover, N * 4, 0);
        var edge = Edge(cover, N, N * at, N * 0.055, 0, N, true, right ? -1 : 1, out var clear);
        if (clear < 26) return (0, 1, null);
        var colours = new List<Color>();
        for (var y = N / 20; y < N * 19 / 20; y += 3)
            for (var k = 1; k < 8; k++)
            {
                var i = (y * N + (int)(right ? edge + (N - edge) * k / 8 : edge * k / 8)) * 4;
                colours.Add(Color.FromRgb(cover[i + 2], cover[i + 1], cover[i]));
            }
        // The most common one, as there are words on it.
        var most = colours.GroupBy(c => (c.R / 32, c.G / 32, c.B / 32)).MaxBy(c => c.Count())!.ToList();
        var colour = Color.FromRgb((byte)most.Average(c => c.R), (byte)most.Average(c => c.G), (byte)most.Average(c => c.B));
        return right ? (0, edge / N, colour) : (edge / N, 1, colour);
    }

    /// <summary>The part of a label that has no picture.</summary>
    private static void Field(DrawingContext d, Rect r, Game g, Color b)
    {
        Color Times(double t) => Color.FromRgb((byte)Math.Min(255, b.R * t), (byte)Math.Min(255, b.G * t), (byte)Math.Min(255, b.B * t));
        d.DrawRectangle(new LinearGradientBrush(Times(1.08), Times(0.80), r.Height > r.Width ? 90 : 0), null, r);
        Brush ink = b.R * 0.3 + b.G * 0.59 + b.B * 0.11 > 165 ? Ink.Solid(0x17181C) : Brushes.White;
        FormattedText Line(string text, double size, double room, double least = 0.2)
        {
            var t = Ink.Text(text, size, ink, true);
            if (t.Width > room) t = Ink.Text(text, Math.Max(size * least, size * room / t.Width * 0.99), ink, true);
            if (t.Width > room) (t.MaxTextWidth, t.MaxLineCount, t.Trimming) = (room, 1, TextTrimming.CharacterEllipsis);
            return t;
        }
        var name = g.Console.Id is "nes" ? "NES" : g.Console.Name.ToUpperInvariant();
        if (name.IndexOf(" (") is > 0 and var more) name = name[..more];
        if (r.Width > r.Height)
        {
            // Along the bottom.
            var small = Line(name, r.Height * 0.26, r.Width * 0.30);
            var title = Line(g.Title, r.Height * 0.50, r.Width * 0.92 - small.Width - r.Height * 0.3, 0.55);
            d.DrawText(title, new(r.X + r.Width * 0.04, r.Y + (r.Height - title.Height) / 2));
            d.DrawText(small, new(r.Right - r.Width * 0.04 - small.Width, r.Y + (r.Height - small.Height) / 2));
        }
        else if (r.Width < N * 0.42)
        {
            // Up the side.
            d.PushTransform(new TranslateTransform(r.X + r.Width / 2, r.Bottom));
            d.PushTransform(new RotateTransform(-90));
            var t = Line(name, Math.Min(r.Width * 0.62, N * 0.15), r.Height * 0.86);
            d.DrawText(t, new(r.Height * 0.07, -t.Height / 2));
            d.Pop();
            d.Pop();
        }
        else
        {
            var small = Line(name, N * 0.062, r.Width * 0.84);
            d.DrawText(small, new(r.X + r.Width * 0.08, r.Bottom - N * 0.07 - small.Height));
            d.DrawRectangle(ink, null, new(r.X + r.Width * 0.08, r.Bottom - N * 0.095 - small.Height, r.Width * 0.84, N * 0.007));
            // The title in as many lines as it needs, as large as its longest word lets it be.
            for (var size = N * 0.115; ; size -= N * 0.006)
            {
                var t = Ink.Text(g.Title, size, ink, true);
                (t.MaxTextWidth, t.LineHeight) = (r.Width * 0.84, size * 1.12);
                var last = size < N * 0.05;
                if (!last && (t.Height > N * 0.66 || g.Title.Split(' ').Any(w => Ink.Text(w, size, ink, true).Width > r.Width * 0.84))) continue;
                (t.MaxTextHeight, t.Trimming) = (N * 0.70, TextTrimming.CharacterEllipsis);
                d.DrawText(t, new(r.X + r.Width * 0.08, r.Y + N * 0.08));
                break;
            }
        }
    }

    /// <summary>For a game without a scan: the cover of its box. The title in the pattern of the maker on the narrow strip of a Master System cartridge, which never had a picture.</summary>
    /// <param name="cover">The whole front of its box, as it is on the graphics card.</param>
    public static byte[] Instead(byte[] cover, Game g, Kit kit) => Ink.Pixels(Instead(Picture(cover, N), g, kit), N, N);

    private static BitmapSource Picture(byte[] pixels, int n)
    {
        var b = BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgr32, null, pixels, n * 4);
        b.Freeze();
        return b;
    }

    private static DrawingVisual Instead(BitmapSource from, Game g, Kit kit)
    {
        var aspect = kit.StickerOf(Shells.Of(g).Form);
        // Parts of the cover are given as if it was as large as the label.
        var fine = (double)from.PixelWidth / N;
        ImageBrush Of(Rect r) => Part(from, new(r.X * fine, r.Y * fine, r.Width * fine, r.Height * fine));
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var d = v.RenderOpen())
        {
            var all = new Rect(0, 0, N, N);
            // The front of the box is squeezed into a square, so a part of it with the right shape is another one there.
            var box = (double)kit.Printed.X / kit.Printed.Y;
            if (kit.IsDisc)
            {
                // It fills the disc, as real prints do.
                var high = 0.96 * box;
                d.DrawRectangle(Of(new(N * 0.02, N * (0.48 - high / 2), N * 0.96, N * high)), null, all);
                double hub = N * (kit.Hole + 0.010) / kit.MediaSize.X;
                d.DrawEllipse(Silver, null, new(N / 2.0, N / 2.0), hub, hub);
            }
            else if (kit.Id == "arcade")
            {
                // The lit sign of a cabinet: the picture on the left runs out into a sunset, and the title is as large as it can be in one or two lines.
                double wide = N * aspect, art = N * Math.Min(1.0, box * 1.35);
                d.PushTransform(new ScaleTransform(1 / aspect, 1));
                d.DrawRectangle(new LinearGradientBrush([new(Color.FromRgb(0x2A, 0x10, 0x5E), 0), new(Color.FromRgb(0xC4, 0x24, 0x86), 0.62), new(Color.FromRgb(0xFF, 0x9A, 0x3C), 1)], 90), null, new(0, 0, wide, N));
                d.PushOpacityMask(new LinearGradientBrush([new(Colors.Black, 0.72), new(Colors.Transparent, 1)], 0));
                d.DrawRectangle(Of(new(N * 0.015, N * 0.06, N * 0.97, N * 0.97 * box / (art / N))), null, new(0, 0, art, N));
                d.Pop();
                var (left, room) = (art + N * 0.02, wide - art - N * 0.10);
                FormattedText Title(double size, Brush ink)
                {
                    var t = Ink.Text(g.Title, size, ink, true);
                    (t.MaxTextWidth, t.LineHeight, t.TextAlignment) = (room, size * 1.02, TextAlignment.Center);
                    return t;
                }
                var size = N * 0.60;
                while (size > N * 0.16 && (Title(size, Brushes.White).Height > Math.Min(N * 0.84, size * 2.2) || g.Title.Split(' ').Any(w => Ink.Text(w, size, Brushes.White, true).Width > room))) size -= N * 0.015;
                foreach (var (ink, by) in new (Brush, double)[] { (Ink.Solid(0x14062E, 0.75), size * 0.055), (Ink.Solid(0xFFF2C0), 0) })
                {
                    var t = Title(size, ink);
                    (t.MaxTextHeight, t.Trimming) = (N * 0.92, TextTrimming.CharacterEllipsis);
                    d.DrawText(t, new(left + by, (N - t.Height) / 2 + by));
                }
            }
            else if (aspect > 3.5)
            {
                d.DrawRectangle(Ink.Solid(kit.Band), null, all);
                var (line, thin) = (new Pen(Ink.Solid(0x000000, 0.35), 5), new Pen(Ink.Solid(0x000000, 0.35), 1));
                for (var x = 0.0; x < N; x += 11) d.DrawLine(thin, new(x, 0), new(x, N));
                for (var y = 0.0; y < N; y += 11 * aspect) d.DrawLine(line, new(0, y), new(N, y));
                d.PushTransform(new ScaleTransform(1 / aspect, 1));
                var t = Ink.Text(g.Title, 190, Brushes.White, true);
                var room = N * aspect * 0.90;
                if (t.Width > room) t.SetFontSize(190 * room / t.Width);
                d.DrawText(t, new(N * aspect * 0.05, (N - t.Height) / 2));
            }
            else
            {
                // Laid out in its true shape, as the real ones were: the picture up to the edges, and the rest is a field in the colour of the console with its name and the title.
                double wide = N * aspect, shape = aspect;
                // Many boxes have the name of the console on a strip at their side. The label has that itself, in the same colour.
                var (first, last, colour) = Strip(from, kit);
                box *= last - first;
                d.PushTransform(new ScaleTransform(1 / shape, 1));
                Rect art, field;
                if (shape > box * 1.08)
                {
                    var w = N * Math.Min(shape - 0.15, box * (kit.Id == "snes" ? 1.28 : 1.55));
                    // A narrow field runs up the left side, a wide one is on the right.
                    var right = wide - w > N * 0.42;
                    (art, field) = (new(right ? 0 : wide - w, 0, w, N), new(right ? w : 0, 0, wide - w, N));
                }
                else if (shape < box * 0.95)
                {
                    var h = N * Math.Min(0.87, shape / box * 1.08);
                    (art, field) = (new(0, 0, wide, h), new(0, h, wide, N - h));
                }
                else (art, field) = (new(0, 0, wide, N), Rect.Empty);
                // As much of the front as there is room for. Titles are mostly at its top, so more of its bottom is left out.
                var want = art.Width / art.Height;
                var (pw, ph) = want > box ? (0.97, 0.97 * box / want) : (0.97 * want / box, 0.97);
                (first, last) = (N * first, N * (last - first));
                d.DrawRectangle(Of(new(first + last * (1 - pw) / 2, N * (0.015 + (0.97 - ph) * 0.05), last * pw, N * ph)), null, art);
                if (!field.IsEmpty) Field(d, field, g, colour ?? (kit.Id == "snes" ? Color.FromRgb(0x18, 0x18, 0x1C) : ((SolidColorBrush)Ink.Solid(kit.Band)).Color));
            }
        }
        return v;
    }
}
