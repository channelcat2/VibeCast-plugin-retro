using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using BitmapDecoder = Windows.Graphics.Imaging.BitmapDecoder;
using BitmapEncoder = Windows.Graphics.Imaging.BitmapEncoder;
using BitmapFrame = System.Windows.Media.Imaging.BitmapFrame;
using Windows.Storage.Streams;

namespace VibeCast.Retro;

/// <summary>
/// A manual as single pages, in the order in which they are bound: the first one is the front, and the last one the back. Some were scanned page by
/// page and others lying open, two pages at once. Those are cut apart here, so that the leaves can be turned. Windows itself reads the file.
/// </summary>
internal sealed class Booklet
{
    /// <summary>So many scans are drawn at the same time, each out of a copy of its own, for one copy does one after the other. One of them is left for the page somebody waits for. Windows draws them with the graphics card, and with more of them the room began to stutter.</summary>
    private const int Hands = 2;
    private readonly byte[] _bytes;
    private readonly System.Collections.Concurrent.ConcurrentBag<PdfDocument> _files = [];
    private readonly IReadOnlyList<(int Scan, int Part, int Of)> _pages;
    private readonly SemaphoreSlim _free = new(Hands);

    private Booklet(byte[] bytes, PdfDocument file, IReadOnlyList<(int, int, int)> pages, double shape) { (_bytes, _pages, Shape) = (bytes, pages, shape); _files.Add(file); }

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
            var file = await Load(bytes).ConfigureAwait(false);
            var shapes = new double[file.PageCount];
            for (var i = 0; i < shapes.Length; i++) { using var p = file.GetPage((uint)i); shapes[i] = p.Size.Width / Math.Max(1, p.Size.Height); }
            if (shapes.Length == 0) throw new IOException("This manual has no pages.");
            // Those of this collection were all scanned page by page, and its sharp scans take seconds to look at.
            var folded = !Path.GetFileName(path).StartsWith("kirkland", StringComparison.OrdinalIgnoreCase) && Unclear(shapes) && await Folded(bytes, shapes.Length).ConfigureAwait(false);
            var pages = Bound(shapes, folded);
            return new(bytes, file, pages, ShapeOf(shapes, pages)) { Said = $"{(folded ? "folded " : "")}{string.Join(' ', shapes.GroupBy(s => Math.Round(s, 2)).Select(s => $"{s.Key}x{s.Count()}"))}" };
        }
        // What Windows says when a file is damaged or locked has many types.
        catch (Exception e) when (e is not IOException) { throw new IOException("The scan of this manual can't be read.", e); }
    }

    private static async Task<PdfDocument> Load(byte[] bytes)
    {
        using var memory = new InMemoryRandomAccessStream();
        await memory.WriteAsync(bytes.AsBuffer()).AsTask().ConfigureAwait(false);
        memory.Seek(0);
        return await PdfDocument.LoadFromStreamAsync(memory).AsTask().ConfigureAwait(false);
    }

    /// <summary>All scans are about as wide as an open booklet, and as wide as a page that lies on its side. Only what is on them tells which it is.</summary>
    private static bool Unclear(IReadOnlyList<double> shapes) => Narrow(shapes) is > 1.05 and < 2.3;
    private static double Narrow(IReadOnlyList<double> shapes) => shapes.Order().ElementAt(shapes.Count / 10);

    /// <summary>Whether two pages lie side by side: then hardly anything crosses the middle.</summary>
    private static async Task<bool> Folded(byte[] bytes, int count)
    {
        const int wide = 480;
        // The cover says nothing, and the last page is often empty.
        var next = count > 4 ? 0 : -1;
        var (crossed, seen) = (0, 0);
        // A sharp scan takes half a second, so some are looked at together, and three that agree are enough.
        await Task.WhenAll(Enumerable.Range(0, Hands).Select(async _ =>
        {
            var file = await Load(bytes).ConfigureAwait(false);
            while (Volatile.Read(ref seen) is var many && Volatile.Read(ref crossed) is var not && many < 7 && !(many >= 3 && (not == 0 || not == many)) && Interlocked.Increment(ref next) is var n && n < count)
            {
                using var page = file.GetPage((uint)n);
                using var made = new InMemoryRandomAccessStream();
                await page.RenderToStreamAsync(made, new PdfPageRenderOptions { DestinationWidth = wide, BitmapEncoderId = BitmapEncoder.BmpEncoderId }).AsTask().ConfigureAwait(false);
                made.Seek(0);
                var b = new FormatConvertedBitmap(BitmapFrame.Create(made.AsStreamForRead(), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad), PixelFormats.Gray8, null, 0);
                var p = new byte[b.PixelWidth * b.PixelHeight];
                b.CopyPixels(p, b.PixelWidth, 0);
                if (Crossed(p, b.PixelWidth) is not { } much) continue;
                Interlocked.Increment(ref seen);
                if (much > 0.45) Interlocked.Increment(ref crossed);
            }
        })).ConfigureAwait(false);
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

    /// <summary>Which part of which scan each page is, from the widths of the scans by their heights.</summary>
    /// <param name="folded">Where that is not clear from the widths: two pages lie side by side.</param>
    internal static IReadOnlyList<(int Scan, int Part, int Of)> Bound(IReadOnlyList<double> shapes, bool folded)
    {
        // The width of one page. Some scans show two of them, and one that folds out even more.
        var narrow = Narrow(shapes);
        var page = folded ? shapes.Order().ElementAt(shapes.Count / 2) / 2 : narrow >= 2.3 ? narrow / 2 : narrow;
        var all = new List<(int, int, int)>();
        for (var i = 0; i < shapes.Count; i++)
        {
            var n = Math.Clamp((int)Math.Round(shapes[i] / page), 1, 4);
            // The cover lying open has the back on its left.
            if (i == 0 && n == 2) all.Add((0, 1, 2)); else for (var k = 0; k < n; k++) all.Add((i, k, n));
        }
        if (all[0] == (0, 1, 2)) all.Add((0, 0, 2));
        return all;
    }

    private static double ShapeOf(double[] shapes, IReadOnlyList<(int Scan, int Part, int Of)> pages) =>
        Math.Clamp(pages.Select(p => shapes[p.Scan] / p.Of).Order().ElementAt(pages.Count / 2), 0.4, 2.4);

    // ---- All pages, before anybody turns to them ----

    private readonly object _lock = new();
    /// <summary>The pages that were drawn or are being drawn, packed as pictures, for a whole manual unpacked would take a gigabyte.</summary>
    private readonly Dictionary<int, Task<byte[]>> _kept = [];
    private (int W, int H) _size;
    private int _at;
    private bool _closed;

    /// <summary>From now on all pages are made ready in this size, those beside the open ones first.</summary>
    public void Ahead(int width, int height)
    {
        lock (_lock)
        {
            if (_size != default || _closed) return;
            _size = (width, height);
        }
        for (var i = 1; i < Hands; i++) _ = Task.Run(Fill);
    }

    private async Task Fill()
    {
        // Until the manual has come out of its box, nothing else gets in the way of that.
        await Task.Delay(1500).ConfigureAwait(false);
        while (true)
        {
            Task<byte[]> next;
            lock (_lock)
            {
                if (_closed) return;
                var (best, off) = (-1, int.MaxValue);
                for (var i = 0; i < _pages.Count; i++)
                    // Forward is where most people go.
                    if (!_kept.ContainsKey(i) && (i >= _at ? i - _at : (_at - i) * 2) is var o && o < off) (best, off) = (i, o);
                if (best < 0) return;
                next = Kept(best);
            }
            try { await next.ConfigureAwait(false); } catch (IOException) { } // Whoever comes to that page is told.
        }
    }

    private Task<byte[]> Kept(int number) => _kept.TryGetValue(number, out var t) ? t : _kept[number] = Task.Run(() => Draw(number, _size.W, _size.H));

    /// <summary>Nobody reads it any more.</summary>
    public void Close() { lock (_lock) { _closed = true; _kept.Clear(); } }

    /// <summary>A page, painted to fill this many points. One of another shape has paper around it.</summary>
    /// <exception cref="IOException">It can't be read.</exception>
    public async Task<BitmapSource> Page(int number, int width, int height)
    {
        Task<byte[]>? kept = null;
        lock (_lock) if (!_closed && _size == (width, height)) (_at, kept) = (number, Kept(number));
        var packed = await (kept ?? Draw(number, width, height)).ConfigureAwait(false);
        return await Task.Run(() =>
        {
            BitmapSource b = BitmapFrame.Create(new MemoryStream(packed), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            if (b.PixelWidth == width && b.PixelHeight == height) return b;
            var v = new DrawingVisual();
            using (var d = v.RenderOpen())
            {
                d.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
                d.DrawImage(b, new Rect((width - b.PixelWidth) / 2, (height - b.PixelHeight) / 2, b.PixelWidth, b.PixelHeight));
            }
            var on = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            on.Render(v);
            on.Freeze();
            return on;
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// A page as a packed picture, as large as fits. Windows packs it itself: every picture that goes through WPF makes .NET look for memory to give
    /// back, and all threads wait for that, so that a manual with many pages made the room stutter.
    /// </summary>
    private async Task<byte[]> Draw(int number, int width, int height)
    {
        var (scan, part, of) = _pages[number];
        await _free.WaitAsync().ConfigureAwait(false);
        PdfDocument? file = null;
        try
        {
            lock (_lock) if (_closed) throw new IOException("Nobody reads this manual any more.");
            if (!_files.TryTake(out file)) file = await Load(_bytes).ConfigureAwait(false);
            using var page = file.GetPage((uint)scan);
            var (w, h) = (page.Size.Width / of, page.Size.Height);
            var fit = Math.Min(width / w, height / h);
            var stretch = Math.Max(width / w, height / h) < fit * 1.12; // A little out of shape is seen by nobody, a white edge is.
            var (pw, ph) = stretch ? (width, height) : ((int)Math.Round(w * fit), (int)Math.Round(h * fit));
            var larger = _larger;
            var plain = of == 1 && larger == 1;
            var how = new PdfPageRenderOptions
            {
                DestinationWidth = (uint)Math.Ceiling(pw * of / larger), DestinationHeight = (uint)Math.Ceiling(ph / larger),
                BitmapEncoderId = plain ? BitmapEncoder.JpegEncoderId : BitmapEncoder.BmpEncoderId, BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255),
            };
            using var made = new InMemoryRandomAccessStream();
            await page.RenderToStreamAsync(made, how).AsTask().ConfigureAwait(false);
            made.Seek(0);
            var whole = await BitmapDecoder.CreateAsync(made).AsTask().ConfigureAwait(false);
            _larger = Math.Round((double)whole.PixelWidth / how.DestinationWidth, 2);
            if (!plain || whole.PixelWidth != pw || whole.PixelHeight != ph) await Cut(made, whole, part, of, (uint)pw, (uint)ph).ConfigureAwait(false);
            var all = new byte[made.Size];
            await made.GetInputStreamAt(0).ReadAsync(all.AsBuffer(), (uint)all.Length, InputStreamOptions.None).AsTask().ConfigureAwait(false);
            return all;
        }
        catch (Exception e) when (e is not IOException) { throw new IOException("A page of this manual can't be read.", e); }
        finally { if (file is not null) _files.Add(file); _free.Release(); }
    }

    /// <summary>Windows draws a page larger than it was asked to, by the scaling of the display. How much is only seen on what it drew.</summary>
    private static double _larger = 1;

    /// <summary>Leaves one page of a drawn scan, in exactly this size.</summary>
    private static async Task Cut(InMemoryRandomAccessStream made, BitmapDecoder whole, int part, int of, uint width, uint height)
    {
        // A few points too many are left out at the edge, for a page that is made smaller by so little gets soft. Only the first page can be much too large.
        var (w, h) = (whole.PixelWidth, whole.PixelHeight);
        if (w < width * of || h < height || w > width * of + 8 || h > height + 8) (w, h) = (width * (uint)of, height);
        using var page = await whole.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, new BitmapTransform
        {
            ScaledWidth = w, ScaledHeight = h, InterpolationMode = BitmapInterpolationMode.Fant,
            Bounds = new() { X = Math.Min(w - width, w * (uint)part / (uint)of), Y = 0, Width = width, Height = height },
        }, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).AsTask().ConfigureAwait(false);
        made.Size = 0;
        made.Seek(0);
        var pack = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, made).AsTask().ConfigureAwait(false);
        pack.SetSoftwareBitmap(page);
        await pack.FlushAsync().AsTask().ConfigureAwait(false);
    }
}
