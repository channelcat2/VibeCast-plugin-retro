using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace VibeCast.Retro;

/// <summary>
/// A manual as single pages, in the order in which they are bound: the first one is the front, and the last one the back. Some were scanned page by
/// page and others lying open, two pages at once. Those are cut apart here, so that the leaves can be turned. Windows itself reads the file.
/// </summary>
internal sealed class Booklet
{
    internal enum Half { Whole, Left, Right }
    private readonly PdfDocument _file;
    private readonly IReadOnlyList<(int Page, Half Half)> _pages;
    private readonly SemaphoreSlim _one = new(1);

    private Booklet(PdfDocument file, IReadOnlyList<(int, Half)> pages, double shape) => (_file, _pages, Shape) = (file, pages, shape);

    public int Count => _pages.Count;
    /// <summary>The width of a page by its height.</summary>
    public double Shape { get; }

    /// <summary>For looking at why it was cut as it is.</summary>
    internal string Said { get; private init; } = "";

    /// <exception cref="IOException">It can't be read.</exception>
    public static async Task<Booklet> Open(string path)
    {
        try
        {
            var bytes = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
            using var memory = new InMemoryRandomAccessStream();
            await memory.WriteAsync(bytes.AsBuffer()).AsTask().ConfigureAwait(false);
            memory.Seek(0);
            var file = await PdfDocument.LoadFromStreamAsync(memory).AsTask().ConfigureAwait(false);
            var shapes = new double[file.PageCount];
            for (var i = 0; i < shapes.Length; i++) { using var p = file.GetPage((uint)i); shapes[i] = p.Size.Width / Math.Max(1, p.Size.Height); }
            if (shapes.Length == 0) throw new IOException("This manual has no pages.");
            var folded = Unclear(shapes) && await Folded(file).ConfigureAwait(false);
            var pages = Bound(shapes, folded);
            return new(file, pages, ShapeOf(shapes, pages)) { Said = $"{(folded ? "folded " : "")}{string.Join(' ', shapes.GroupBy(s => Math.Round(s, 2)).Select(s => $"{s.Key}x{s.Count()}"))}" };
        }
        // What Windows says when a file is damaged or locked has many types.
        catch (Exception e) when (e is not IOException) { throw new IOException("The scan of this manual can't be read.", e); }
    }

    /// <summary>All scans are about as wide as an open booklet, and as wide as a page that lies on its side. Only what is on them tells which it is.</summary>
    private static bool Unclear(IReadOnlyList<double> shapes) => Narrow(shapes) is > 1.05 and < 2.3;
    private static double Narrow(IReadOnlyList<double> shapes) => shapes.Order().ElementAt(shapes.Count / 10);

    /// <summary>Whether two pages lie side by side: then hardly anything crosses the middle.</summary>
    private static async Task<bool> Folded(PdfDocument file)
    {
        const int wide = 480;
        var (crossed, seen) = (0, 0);
        // The cover says nothing, and the last page is often empty.
        var from = file.PageCount > 4 ? 1u : 0;
        for (var n = from; n < file.PageCount && seen < 7; n++)
        {
            using var page = file.GetPage(n);
            using var made = new InMemoryRandomAccessStream();
            await page.RenderToStreamAsync(made, new PdfPageRenderOptions { DestinationWidth = wide, BitmapEncoderId = Windows.Graphics.Imaging.BitmapEncoder.BmpEncoderId }).AsTask().ConfigureAwait(false);
            made.Seek(0);
            var b = new FormatConvertedBitmap(BitmapFrame.Create(made.AsStreamForRead(), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad), PixelFormats.Gray8, null, 0);
            var p = new byte[b.PixelWidth * b.PixelHeight];
            b.CopyPixels(p, b.PixelWidth, 0);
            if (Crossed(p, b.PixelWidth) is not { } much) continue;
            seen++;
            if (much > 0.45) crossed++;
        }
        return seen > 0 && crossed * 2 < seen;
    }

    /// <summary>How much is drawn across the middle of a grey picture, where 1 is as much as elsewhere on it. Null for an empty one.</summary>
    internal static double? Crossed(byte[] p, int wide)
    {
        var high = p.Length / wide;
        double Ink(int from, int to)
        {
            long sum = 0;
            for (var y = high / 12; y < high * 11 / 12; y++) for (var x = from; x < to; x++) sum += Math.Max(0, Math.Abs(p[y * wide + x] - p[y * wide + x + 1]) - 8);
            return sum / (double)((to - from) * high);
        }
        // The fold may be a little off the middle, and has a shadow.
        var all = (Ink(wide * 12 / 100, wide * 42 / 100) + Ink(wide * 58 / 100, wide * 88 / 100)) / 2;
        if (all < 0.5) return null;
        var least = double.MaxValue;
        for (var at = wide * 47 / 100; at + wide * 2 / 100 <= wide * 53 / 100; at += Math.Max(1, wide / 200)) least = Math.Min(least, Ink(at, at + wide * 2 / 100));
        return least / all;
    }

    /// <summary>Which half of which scan each page is, from the widths of the scans by their heights.</summary>
    /// <param name="folded">Where that is not clear from the widths: two pages lie side by side.</param>
    internal static IReadOnlyList<(int Page, Half Half)> Bound(IReadOnlyList<double> shapes, bool folded)
    {
        // A page that is about twice as wide as the narrow ones shows two.
        var narrow = Narrow(shapes);
        var several = shapes.Any(s => s < narrow * 1.25) && shapes.Any(s => s > narrow * 1.6);
        bool Two(double s) => several ? s > narrow * 1.6 && s < narrow * 2.6 : narrow >= 2.3 && s >= 2 || folded && s > 1.05;
        var all = new List<(int, Half)>();
        for (var i = 0; i < shapes.Count; i++)
        {
            if (!Two(shapes[i])) { all.Add((i, Half.Whole)); continue; }
            // The cover lying open has the back on its left.
            if (i == 0) all.Add((i, Half.Right)); else { all.Add((i, Half.Left)); all.Add((i, Half.Right)); }
        }
        if (Two(shapes[0])) all.Add((0, Half.Left));
        return all;
    }

    private static double ShapeOf(double[] shapes, IReadOnlyList<(int Page, Half Half)> pages) =>
        Math.Clamp(pages.Select(p => shapes[p.Page] / (p.Half == Half.Whole ? 1 : 2)).Order().ElementAt(pages.Count / 2), 0.4, 2.4);

    /// <summary>A page, painted to fill this many points. One of another shape has paper around it.</summary>
    public async Task<BitmapSource> Page(int number, int width, int height)
    {
        var (n, half) = _pages[number];
        await _one.WaitAsync().ConfigureAwait(false);
        try
        {
            using var page = _file.GetPage((uint)n);
            var (w, h) = (page.Size.Width * (half == Half.Whole ? 1 : 0.5), page.Size.Height);
            var fit = Math.Min(width / w, height / h);
            var stretch = Math.Max(width / w, height / h) < fit * 1.12; // A little out of shape is seen by nobody, a white edge is.
            var (pw, ph) = stretch ? (width, height) : ((int)Math.Round(w * fit), (int)Math.Round(h * fit));
            using var made = new InMemoryRandomAccessStream();
            var how = new PdfPageRenderOptions { DestinationWidth = (uint)pw, DestinationHeight = (uint)ph, BitmapEncoderId = Windows.Graphics.Imaging.BitmapEncoder.BmpEncoderId, BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255) };
            if (half != Half.Whole) how.SourceRect = new(half == Half.Left ? 0 : w, 0, w, h);
            await page.RenderToStreamAsync(made, how).AsTask().ConfigureAwait(false);
            made.Seek(0);
            var b = new BitmapImage();
            b.BeginInit();
            (b.CacheOption, b.CreateOptions, b.StreamSource) = (BitmapCacheOption.OnLoad, BitmapCreateOptions.IgnoreColorProfile, made.AsStreamForRead());
            b.EndInit();
            b.Freeze();
            if (stretch && b.PixelWidth == width && b.PixelHeight == height) return b;
            var v = new DrawingVisual();
            using (var d = v.RenderOpen())
            {
                d.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
                d.DrawImage(b, new Rect((width - pw) / 2, (height - ph) / 2, pw, ph));
            }
            var all = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            all.Render(v);
            all.Freeze();
            return all;
        }
        catch (Exception e) when (e is not IOException) { throw new IOException("A page of this manual can't be read.", e); }
        finally { _one.Release(); }
    }
}
