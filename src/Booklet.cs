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
/// page and others lying open, two pages at once. Those are cut apart here, so that the leaves can be turned. In some of those, a page that has no other beside it, such as the front,
/// is in the middle of a picture that is wide enough for two. Windows itself reads the file.
/// </summary>
internal sealed class Booklet
{
    /// <summary>So many scans are drawn at the same time, each out of a copy of its own, for one copy does one after the other. One of them is left for the page somebody waits for. Windows draws them with the graphics card, and with more of them the room began to stutter.</summary>
    private const int Hands = 2;
    private readonly byte[] _bytes;
    private readonly System.Collections.Concurrent.ConcurrentBag<PdfDocument> _files = [];
    private readonly IReadOnlyList<(int Scan, int Part, int Of)> _pages;
    /// <summary>Where the only page on a scan is that has room for two, from 0 to 1.</summary>
    private readonly IReadOnlyDictionary<int, Rect> _alone;
    private readonly SemaphoreSlim _free = new(Hands);

    private Booklet(byte[] bytes, PdfDocument file, IReadOnlyList<(int, int, int)> pages, IReadOnlyDictionary<int, Rect> alone, double shape) { (_bytes, _pages, _alone, Shape) = (bytes, pages, alone, shape); _files.Add(file); }

    public int Count => _pages.Count;
    /// <summary>The width of a page by its height.</summary>
    public double Shape { get; }

    /// <summary>For looking at why it was cut as it is.</summary>
    internal string Said { get; private init; } = "";
    /// <summary>From which scan a page is, and which part of it.</summary>
    internal string Where(int page) => _pages[page] is var p && p.Scan < 0 ? "empty" : p.Of < 2 ? $"scan {p.Scan + 1}{(p.Of == 0 ? ", alone" : "")}" : $"scan {p.Scan + 1}, {p.Part + 1} of {p.Of}";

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
            var folded = !Path.GetFileName(path).StartsWith("kirkland", StringComparison.OrdinalIgnoreCase) && Unclear(shapes) && (Narrow(shapes) > 1.6 || await Folded(bytes, shapes.Length).ConfigureAwait(false));
            var alone = await Lonely(bytes, [.. Bound(shapes, folded).Where(p => p.Of == 2).Select(p => p.Scan).Distinct()]).ConfigureAwait(false);
            var pages = Bound(shapes, folded, alone.ContainsKey);
            return new(bytes, file, pages, alone, ShapeOf(shapes, pages, alone)) { Said = $"{(folded ? "folded " : "")}{(alone.Count > 0 ? $"{alone.Count} alone " : "")}{string.Join(' ', shapes.GroupBy(s => Math.Round(s, 2)).Select(s => $"{s.Key}x{s.Count()}"))}" };
        }
        // What Windows says when a file is damaged or locked has many types.
        catch (Exception e) when (e is not IOException) { throw new IOException("Couldn't open this manual.", e); }
    }

    private static async Task<PdfDocument> Load(byte[] bytes)
    {
        using var memory = new InMemoryRandomAccessStream();
        await memory.WriteAsync(bytes.AsBuffer()).AsTask().ConfigureAwait(false);
        memory.Seek(0);
        return await PdfDocument.LoadFromStreamAsync(memory).AsTask().ConfigureAwait(false);
    }

    /// <summary>All scans are about as wide as an open booklet, and as wide as a page that lies on its side. Only what is on them tells which it is. No page is more than half as wide again as it is high, though.</summary>
    private static bool Unclear(IReadOnlyList<double> shapes) => Narrow(shapes) is > 1.05 and < 2.3;
    private static double Narrow(IReadOnlyList<double> shapes) => shapes.Order().ElementAt(shapes.Count / 10);

    /// <summary>Whether two pages lie side by side: then hardly anything crosses the middle.</summary>
    private static async Task<bool> Folded(byte[] bytes, int count)
    {
        // The cover says nothing, and the last page is often empty.
        var next = count > 4 ? 0 : -1;
        var (crossed, clear, seen) = (0, 0, 0);
        // A sharp scan takes half a second, so some are looked at together, and three without anything across the middle are enough. It takes five the other way, for the first pages may have a picture over both.
        await Task.WhenAll(Enumerable.Range(0, Hands).Select(async _ =>
        {
            var file = await Load(bytes).ConfigureAwait(false);
            while (Volatile.Read(ref seen) is var many && Volatile.Read(ref crossed) is var not && many < 7 && !(many >= 3 && not == 0 || many >= 5 && not == many) && Interlocked.Increment(ref next) is var n && n < count)
            {
                var (p, width) = await Small(file, n).ConfigureAwait(false);
                if (Crossed(p, width) is not { } much) continue;
                Interlocked.Increment(ref seen);
                if (much > 0.45) Interlocked.Increment(ref crossed);
                if (much < 0.3) Interlocked.Increment(ref clear);
            }
        })).ConfigureAwait(false);
        // A picture often goes over both pages, but on single pages the middle is seldom empty.
        return seen > 0 && (crossed * 2 < seen || clear * 3 >= seen);
    }

    /// <summary>A scan as a small grey picture, and how wide that is.</summary>
    private static async Task<(byte[] Points, int Wide)> Small(PdfDocument file, int scan)
    {
        using var page = file.GetPage((uint)scan);
        using var made = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(made, new PdfPageRenderOptions { DestinationWidth = 480, BitmapEncoderId = BitmapEncoder.BmpEncoderId }).AsTask().ConfigureAwait(false);
        made.Seek(0);
        var b = new FormatConvertedBitmap(BitmapFrame.Create(made.AsStreamForRead(), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad), PixelFormats.Gray8, null, 0);
        var p = new byte[b.PixelWidth * b.PixelHeight];
        b.CopyPixels(p, b.PixelWidth, 0);
        return (p, b.PixelWidth);
    }

    /// <summary>Which of these scans have only one page in their middle, and where it is on them.</summary>
    /// <remarks>Of about a hundred manuals the only one with such pages had its front and back scanned like that. So the others are only looked at when one of those is, for a sharp scan takes half a second.</remarks>
    private static async Task<IReadOnlyDictionary<int, Rect>> Lonely(byte[] bytes, IReadOnlyList<int> scans)
    {
        var ends = scans.Where((_, i) => i == 0 || i == scans.Count - 1).ToList();
        var found = await LonelyOf(bytes, ends).ConfigureAwait(false);
        if (found.Count == 0 || scans.Count == ends.Count) return found;
        foreach (var (scan, at) in await LonelyOf(bytes, [.. scans.Except(ends)]).ConfigureAwait(false)) found[scan] = at;
        return found;
    }

    private static async Task<Dictionary<int, Rect>> LonelyOf(byte[] bytes, IReadOnlyList<int> scans)
    {
        var found = new Dictionary<int, Rect>();
        if (scans.Count == 0) return found;
        var next = -1;
        await Task.WhenAll(Enumerable.Range(0, Math.Min(4, scans.Count)).Select(async _ =>
        {
            var file = await Load(bytes).ConfigureAwait(false);
            while (Interlocked.Increment(ref next) is var n && n < scans.Count)
            {
                var (p, wide) = await Small(file, scans[n]).ConfigureAwait(false);
                if (Alone(p, wide) is { } at) lock (found) found[scans[n]] = at;
            }
        })).ConfigureAwait(false);
        return found;
    }

    /// <summary>Where the only page in the middle of a grey picture is, from 0 to 1. Null when there are two, or it can't be told from what is around it.</summary>
    internal static Rect? Alone(byte[] p, int wide)
    {
        var high = p.Length / wide;
        int ground = p[high / 2 * wide + 1];
        // Around it, a picture that was made wider by a program is of one colour, and then a dark cover on black is seen too. A scanner leaves noise.
        var even = true;
        for (var y = high / 8; y < high * 7 / 8 && even; y++) even = Math.Abs(p[y * wide + 1] - ground) <= 2 && Math.Abs(p[y * wide + wide - 3] - ground) <= 2;
        var least = even ? 8 : 24;
        // How much of a line is not as empty as the edge.
        double Column(int x, int from, int to) { var n = 0; for (var y = from; y < to; y++) if (Math.Abs(p[y * wide + x] - ground) > least) n++; return n / (double)(to - from); }
        double Row(int y, int from, int to) { var n = 0; for (var x = from; x < to; x++) if (Math.Abs(p[y * wide + x] - ground) > least) n++; return n / (double)(to - from); }
        var (left, right, top, low) = (0, wide - 1, 0, high - 1);
        while (left < wide / 2 && Column(left, 0, high) < 0.03) left++;
        while (right > wide / 2 && Column(right, 0, high) < 0.03) right--;
        var (width, off) = ((right - left + 1) / (double)wide, Math.Abs(left - (wide - 1 - right)) / (double)wide);
        if (width is < 0.38 or > 0.62 || off > 0.08) return null;
        while (top < high / 4 && Row(top, left, right) < 0.03) top++;
        while (low > high * 3 / 4 && Row(low, left, right) < 0.03) low--;
        // A page has straight edges. Words or a picture in the middle of two empty pages have not.
        double Edge(int x, int step) => Math.Max(Column(x + step, top, low + 1), Column(x + 2 * step, top, low + 1));
        if (Edge(left, 1) < 0.6 || Edge(right, -1) < 0.6) return null;
        // The outermost points are half empty.
        return new Rect((left + 1.0) / wide, (top + (top > 0 ? 1.0 : 0)) / high, (right - left - 1.0) / wide, (low - top + 1.0 - (top > 0 ? 1 : 0) - (low < high - 1 ? 1 : 0)) / high);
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
    /// <param name="alone">Whether a scan that has room for two pages has only one, in its middle.</param>
    /// <returns>A page of scan -1 is empty. Of 0 parts means the only page in the middle.</returns>
    internal static IReadOnlyList<(int Scan, int Part, int Of)> Bound(IReadOnlyList<double> shapes, bool folded, Func<int, bool>? alone = null)
    {
        // The width of one page. Some scans show two of them, and one that folds out even more.
        var narrow = Narrow(shapes);
        var page = folded ? shapes.Order().ElementAt(shapes.Count / 2) / 2 : narrow >= 2.3 ? narrow / 2 : narrow;
        var all = new List<(int Scan, int Part, int Of)>();
        for (var i = 0; i < shapes.Count; i++)
        {
            var n = Math.Clamp((int)Math.Round(shapes[i] / page), 1, 4);
            if (n == 2 && alone?.Invoke(i) == true) { all.Add((i, 0, 0)); continue; }
            // The cover lying open has the back on its left.
            if (i == 0 && n == 2) { all.Add((0, 1, 2)); continue; }
            // Pages that lie side by side stay so: the first page is on the right, and then every second one is on the left.
            // An empty one goes before a page that was scanned by itself after the front, for it is the back of the front that nobody scans.
            if (n > 1 && all.Count > 0) Left(all.Count > 1 && all[^1].Of < 2);
            for (var k = 0; k < n; k++) all.Add((i, k, n));
        }
        var last = all[^1];
        if (all[0] == (0, 1, 2)) { Left(); all.Add((0, 0, 2)); }
        // The back is on the left when all is turned.
        else if (last.Of < 2 && all.Any(p => p.Of > 1)) { all.RemoveAt(all.Count - 1); Left(); all.Add(last); }
        return all;
        void Left(bool before = false) { if (all.Count % 2 == 0) all.Insert(all.Count - (before ? 1 : 0), (-1, 0, 1)); }
    }

    private static double ShapeOf(double[] shapes, IReadOnlyList<(int Scan, int Part, int Of)> pages, IReadOnlyDictionary<int, Rect> alone)
    {
        var all = pages.Where(p => p.Scan >= 0).Select(p => p.Of == 0 ? shapes[p.Scan] * alone[p.Scan].Width / alone[p.Scan].Height : shapes[p.Scan] / p.Of).Order().ToList();
        return Math.Clamp(all[all.Count / 2], 0.4, 2.4);
    }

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

    private Task<byte[]> Kept(int number)
    {
        if (_kept.TryGetValue(number, out var t)) return t;
        t = _kept[number] = Task.Run(() => Draw(number, _size.W, _size.H));
        t.ContinueWith(_ => Drawn?.Invoke(), TaskScheduler.Default);
        return t;
    }

    /// <summary>Another page is ready, see <see cref="Packed"/>.</summary>
    public Action? Drawn;
    /// <summary>A page as a packed picture, if it is ready. Nothing in it for an empty one.</summary>
    public byte[]? Packed(int number) { lock (_lock) return _kept.TryGetValue(number, out var t) && t.IsCompletedSuccessfully ? t.Result : null; }

    /// <summary>Nobody reads it any more.</summary>
    public void Close()
    {
        lock (_lock)
        {
            if (_closed) return;
            _closed = true;
            _kept.Clear();
            _files.Clear();
        }
        Tidy();
    }

    private static int _turn;
    /// <summary>
    /// What Windows has opened of a manual goes when .NET has found out that nobody needs it. That can take long, because .NET doesn't know how large it is,
    /// and one manual after another would pile up. Nothing stands still for this.
    /// </summary>
    private static async void Tidy()
    {
        var turn = Interlocked.Increment(ref _turn);
        await Task.Delay(3000).ConfigureAwait(false);
        if (turn == Volatile.Read(ref _turn)) GC.Collect(2, GCCollectionMode.Forced, blocking: false, compacting: false);
    }

    /// <summary>A page, painted to fill this many points. One of another shape has paper around it.</summary>
    /// <exception cref="IOException">It can't be read.</exception>
    public async Task<BitmapSource> Page(int number, int width, int height)
    {
        Task<byte[]>? kept = null;
        lock (_lock) if (!_closed && _size == (width, height)) (_at, kept) = (number, Kept(number));
        var packed = await (kept ?? Draw(number, width, height)).ConfigureAwait(false);
        return await Task.Run(() =>
        {
            BitmapSource? b = packed.Length == 0 ? null : BitmapFrame.Create(new MemoryStream(packed), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            if (b is not null && b.PixelWidth == width && b.PixelHeight == height) return b;
            var v = new DrawingVisual();
            using (var d = v.RenderOpen())
            {
                d.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
                if (b is not null) d.DrawImage(b, new Rect((width - b.PixelWidth) / 2, (height - b.PixelHeight) / 2, b.PixelWidth, b.PixelHeight));
            }
            var on = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            on.Render(v);
            on.Freeze();
            return on;
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// A page as a packed picture, as large as fits. Windows packs it itself: every picture that goes through WPF makes .NET look for memory to give
    /// back, and all threads wait for that, so that a manual with many pages made the room stutter. Nothing for an empty page.
    /// </summary>
    private async Task<byte[]> Draw(int number, int width, int height)
    {
        var (scan, part, of) = _pages[number];
        if (scan < 0) return [];
        // The part of the scan that is this page.
        var at = of == 0 ? _alone[scan] : new Rect(part / (double)of, 0, 1.0 / of, 1);
        await _free.WaitAsync().ConfigureAwait(false);
        PdfDocument? file = null;
        try
        {
            lock (_lock) if (_closed) throw new IOException("Nobody reads this manual any more.");
            if (!_files.TryTake(out file)) file = await Load(_bytes).ConfigureAwait(false);
            using var page = file.GetPage((uint)scan);
            var (w, h) = (page.Size.Width * at.Width, page.Size.Height * at.Height);
            var fit = Math.Min(width / w, height / h);
            var stretch = Math.Max(width / w, height / h) < fit * 1.12; // A little out of shape is seen by nobody, a white edge is.
            var (pw, ph) = stretch ? (width, height) : ((int)Math.Round(w * fit), (int)Math.Round(h * fit));
            var larger = _larger;
            var plain = of == 1 && larger == 1;
            var how = new PdfPageRenderOptions
            {
                DestinationWidth = (uint)Math.Ceiling(pw / at.Width / larger - 0.001), DestinationHeight = (uint)Math.Ceiling(ph / at.Height / larger - 0.001),
                BitmapEncoderId = plain ? BitmapEncoder.JpegEncoderId : BitmapEncoder.BmpEncoderId, BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255),
            };
            using var made = new InMemoryRandomAccessStream();
            await page.RenderToStreamAsync(made, how).AsTask().ConfigureAwait(false);
            made.Seek(0);
            var whole = await BitmapDecoder.CreateAsync(made).AsTask().ConfigureAwait(false);
            _larger = Math.Round((double)whole.PixelWidth / how.DestinationWidth, 2);
            if (!plain || whole.PixelWidth != pw || whole.PixelHeight != ph) await Cut(made, whole, at, (uint)pw, (uint)ph).ConfigureAwait(false);
            var all = new byte[made.Size];
            await made.GetInputStreamAt(0).ReadAsync(all.AsBuffer(), (uint)all.Length, InputStreamOptions.None).AsTask().ConfigureAwait(false);
            return all;
        }
        catch (Exception e) when (e is not IOException) { throw new IOException("Couldn't open a page of this manual.", e); }
        finally { lock (_lock) if (file is not null && !_closed) _files.Add(file); _free.Release(); }
    }

    /// <summary>Windows draws a page larger than it was asked to, by the scaling of the display. How much is only seen on what it drew.</summary>
    private static double _larger = 1;

    /// <summary>Leaves one page of a drawn scan, in exactly this size.</summary>
    private static async Task Cut(InMemoryRandomAccessStream made, BitmapDecoder whole, Rect at, uint width, uint height)
    {
        // A few points too many are left out at the edge, for a page that is made smaller by so little gets soft. Only the first page can be much too large.
        var (w, h) = (whole.PixelWidth, whole.PixelHeight);
        var (wide, high) = ((uint)Math.Round(width / at.Width), (uint)Math.Round(height / at.Height));
        if (w < wide || h < high || w > wide + 8 || h > high + 8) (w, h) = (wide, high);
        using var page = await whole.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, new BitmapTransform
        {
            ScaledWidth = w, ScaledHeight = h, InterpolationMode = BitmapInterpolationMode.Fant,
            Bounds = new() { X = Math.Min(w - width, (uint)(w * at.X)), Y = Math.Min(h - height, (uint)(h * at.Y)), Width = width, Height = height },
        }, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).AsTask().ConfigureAwait(false);
        made.Size = 0;
        made.Seek(0);
        var pack = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, made).AsTask().ConfigureAwait(false);
        pack.SetSoftwareBitmap(page);
        await pack.FlushAsync().AsTask().ConfigureAwait(false);
    }
}
