using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast.Retro.Room;

/// <summary>
/// The large pictures of what is held in the hand: all sides of one box, and the pages around the open ones of its manual, and the label of its cartridge or the print of its disc. They are fetched and
/// painted on a thread of their own, and go to the graphics card a strip at a time.
/// </summary>
internal sealed class Sheets : ISheets, IDisposable
{
    /// <summary>So many pages are there at once: the open ones, and those of the next leaves both ways.</summary>
    public const int Around = 8;
    /// <summary>The front is always there too, for a manual that is closed.</summary>
    private const int Places = Around + 1;
    /// <summary>The sides of a box that there are pictures of: three that are scanned, and one with its top and its bottom. Then the label or the print of what is in it.</summary>
    internal const int Rest = 3, Label = 4;
    private const int Faces = Label + 1;
    private static int PlaceOf(int number) => number == 0 ? Around : number % Around;
    /// <summary>The longer side of a picture.</summary>
    private const int Long = 2160;

    private readonly Func<Game, BoxSide, Task<BitmapSource?>> _scan;
    private readonly Func<Game, Task<BitmapSource?>> _cover, _scene, _label;
    private readonly Action<string> _log;
    private readonly object _lock = new();
    private readonly Thread _thread;
    private bool _end;

    private sealed record Job(int Turn, bool IsPage, int Number, int Place, byte[] Pixels, int Width, int Height, bool Small = false) { public int Done; }
    private readonly Queue<Job> _ready = new();
    /// <summary>Room for the next pictures, by its size. Only for what is open now: every manual has a size of its own, and what the last ones left would pile up.</summary>
    private readonly Dictionary<int, Stack<byte[]>> _spare = [];
    internal long Spare { get { lock (_lock) return _spare.Sum(s => (long)s.Key * s.Value.Count); } }

    // What is wanted. The turn says whether what was painted is still meant.
    private int _box, _book, _leaf;
    private (Game Game, Kit Kit)? _held;
    private Task<Scans>[] _sides = [];
    /// <summary>What one picture is painted of, and whether there is a scan that did not come.</summary>
    private sealed record Scans(BitmapSource? One, BitmapSource? Two = null, bool Away = false);
    private bool[] _sideDone = new bool[Faces];
    private Booklet? _pages;
    private readonly int[] _painted = new int[Places];
    private bool[] _smallDone = [];

    // What the graphics card has. Only for the thread that draws.
    private Renderer? _on;
    private int _shownBox, _shownBook;
    private readonly float[] _sideIn = new float[Faces], _pageIn = new float[Places];
    private readonly int[] _pageAt = new int[Places];
    private float[] _smallIn = [];
    private volatile bool _busy;

    public Sheets(Func<Game, BoxSide, Task<BitmapSource?>> scan, Func<Game, Task<BitmapSource?>> cover, Func<Game, Task<BitmapSource?>> scene, Func<Game, Task<BitmapSource?>> label, Action<string> log)
    {
        (_scan, _cover, _scene, _label, _log) = (scan, cover, scene, label, log);
        Array.Fill(_painted, -1);
        Array.Fill(_pageAt, -1);
        _thread = new Thread(Work) { IsBackground = true, Name = "Room sheets", Priority = ThreadPriority.BelowNormal };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    /// <summary>Everything that is wanted is on the graphics card.</summary>
    public bool Settled => !_busy;

    /// <summary>Another box is taken into the hand, or null when it is back.</summary>
    public void Open(Game? game, Kit? kit)
    {
        lock (_lock)
        {
            _box++;
            _spare.Clear();
            _held = game is not null && kit is not null ? (game, kit) : null;
            // Both narrow sides share a picture, and so do its top and its bottom.
            _sides = game is null ? [] : [All(() => _scan(game, BoxSide.Front)), All(() => _scan(game, BoxSide.Back)), All(() => _scan(game, BoxSide.Spine), () => _scan(game, BoxSide.Other)),
                All(() => _scan(game, BoxSide.Top), () => _scan(game, BoxSide.Bottom)), All(() => _label(game))];
            foreach (var t in _sides) t.ContinueWith(_ => Wake(), TaskScheduler.Default);
            _sideDone = new bool[Faces];
            if (_held is null) Take(null);
            _busy = true;
            Monitor.PulseAll(_lock);
        }
    }

    private static async Task<Scans> All(params Func<Task<BitmapSource?>>[] from)
    {
        var away = false;
        var all = await Task.WhenAll(from.Select(f => Task.Run(async () => { try { return await f().ConfigureAwait(false); } catch (IOException) { away = true; return null; } }))).ConfigureAwait(false);
        return new(all[0], all.Length > 1 ? all[1] : null, away);
    }

    public void Read(Booklet? book) { lock (_lock) Take(book); }
    private void Take(Booklet? book)
    {
        if (_pages == book) return;
        _pages?.Close();
        if (book is not null) { var (w, h) = SizeOf(book.Shape); book.Drawn = Wake; book.Ahead(w, h); }
        (_pages, _leaf, _smallDone) = (book, 0, new bool[book?.Count ?? 0]);
        _book++;
        _spare.Clear();
        Array.Fill(_painted, -1);
        _busy = true;
        Monitor.PulseAll(_lock);
    }

    /// <summary>So many leaves are turned.</summary>
    public void Turn(int leaf) { lock (_lock) { if (_leaf == leaf) return; _leaf = leaf; _busy = true; Monitor.PulseAll(_lock); } }

    private void Wake() { lock (_lock) Monitor.PulseAll(_lock); }

    // ---- For drawing ----

    public float Side(int which) => _shownBox == _box ? Ease.Soft(_sideIn[which]) : 0;
    public (int Place, float In) Page(int number) => _shownBook == _book && PlaceOf(number) is var p && _pageAt[p] == number ? (p, Ease.Soft(_pageIn[p])) : (-1, 0);

    public (int Place, float In) Small(int number) => _shownBook == _book && number < _smallIn.Length && _smallIn[number] > 0 ? (number, Ease.Soft(_smallIn[number])) : (-1, 0);

    /// <summary>The size of the small pictures: all of them together stay below 48 MB on the graphics card.</summary>
    internal static (int W, int H) SmallOf(double shape, int count)
    {
        var all = Math.Min(280.0 * 280, 48e6 / 4 / 1.34 / Math.Max(1, count));
        return (Math.Max(16, (int)(Math.Sqrt(all * shape) / 4) * 4), Math.Max(16, (int)(Math.Sqrt(all / shape) / 4) * 4));
    }

    /// <summary>Brings on what was painted: some of it for each picture on the screen.</summary>
    public void Give(Renderer r, float seconds, int most = 3 << 20)
    {
        lock (_lock)
        {
            if (_on != r)
            {
                // Another graphics card, or the same one after it was lost. All is painted once more.
                _on = r;
                _box++;
                _book++;
                _sideDone = new bool[Faces];
                Array.Fill(_painted, -1);
                Array.Clear(_smallDone);
                Monitor.PulseAll(_lock);
            }
            if (_shownBox != _box) { _shownBox = _box; Array.Clear(_sideIn); }
            if (_shownBook != _book) { _shownBook = _book; Array.Fill(_pageAt, -1); Array.Clear(_pageIn); _smallIn = new float[_smallDone.Length]; }
            if (_held is null) r.Room(false, 0, 0, 0);
            if (_pages is null) { r.Room(true, 0, 0, 0); r.Little(0, 0, 0); }
            for (var i = 0; i < Faces; i++) if (_sideIn[i] > 0) _sideIn[i] = Math.Min(1, _sideIn[i] + seconds / 0.3f);
            for (var i = 0; i < Places; i++) if (_pageIn[i] > 0) _pageIn[i] = Math.Min(1, _pageIn[i] + seconds / 0.16f);
            for (var i = 0; i < _smallIn.Length; i++) if (_smallIn[i] > 0) _smallIn[i] = Math.Min(1, _smallIn[i] + seconds / 0.12f);
            while (most > 0 && _ready.TryPeek(out var j))
            {
                if (j.Small)
                {
                    if (j.Turn == _book && _pages is not null)
                    {
                        r.Little(j.Width, j.Height, _smallIn.Length);
                        r.Small!.Give(j.Place, j.Pixels, 0, j.Height);
                        most -= j.Pixels.Length;
                        _smallIn[j.Place] = 0.001f;
                    }
                }
                else if (j.Turn == (j.IsPage ? _book : _box) && (!j.IsPage || (j.Number == 0 || Math.Abs(j.Number - _leaf * 2) <= Around)))
                {
                    r.Room(j.IsPage, j.Width, j.Height, j.IsPage ? Places : Faces);
                    if (j.IsPage && j.Done == 0) _pageAt[j.Place] = -1; // The one that was there before.
                    var to = Math.Min(j.Height, j.Done + Math.Max(64, most / (j.Width * 4)));
                    (j.IsPage ? r.Pages : r.Sides)!.Give(j.Place, j.Pixels, j.Done, to);
                    most -= (to - j.Done) * j.Width * 4;
                    if ((j.Done = to) < j.Height) break;
                    if (j.IsPage) (_pageAt[j.Place], _pageIn[j.Place]) = (j.Number, 0.001f); else _sideIn[j.Place] = 0.001f;
                }
                else if (j.IsPage && j.Turn == _book && _painted[j.Place] == j.Number) _painted[j.Place] = -1; // Somebody turned on faster.
                _ready.Dequeue();
                Monitor.PulseAll(_lock);
                if (j.Turn != (j.IsPage ? _book : _box)) continue;
                if (!_spare.TryGetValue(j.Pixels.Length, out var s)) _spare[j.Pixels.Length] = s = new();
                if (s.Count < 3) s.Push(j.Pixels);
            }
        }
    }

    /// <summary>Whether something is still coming in.</summary>
    public bool Rests { get { lock (_lock) return !_busy && _ready.Count == 0 && _sideIn.All(i => i is 0 or 1) && _pageIn.All(i => i is 0 or 1) && _smallIn.All(i => i is 0 or 1); } }

    /// <summary>Everything that is there is there at once. For pictures of a moment.</summary>
    public void AllIn() { for (var i = 0; i < Faces; i++) if (_sideIn[i] > 0) _sideIn[i] = 1; for (var i = 0; i < Places; i++) if (_pageIn[i] > 0) _pageIn[i] = 1; for (var i = 0; i < _smallIn.Length; i++) if (_smallIn[i] > 0) _smallIn[i] = 1; }

    // ---- Painting ----

    /// <summary>The next page that is missing: the open ones first, then those that come next.</summary>
    private int? Missing()
    {
        if (_pages is not { } book) return null;
        foreach (var off in (ReadOnlySpan<int>)[0, -1, 1, 2, -2, 3, -3, 4])
            if (_leaf * 2 + off is var n && n >= 0 && n < book.Count && _painted[PlaceOf(n)] != n) return n;
        return _painted[Around] != 0 ? 0 : null;
    }

    private void Work()
    {
        while (true)
        {
            Func<Job?>? job = null;
            lock (_lock)
            {
                if (_end) return;
                // The one side of the box that is there, or a page.
                var side = -1;
                for (var i = _sides.Length - 1; i >= 0; i--) if (_sides[i].IsCompleted && !_sideDone[i]) side = i;
                if (_ready.Count < 3)
                {
                    if (_held is { } h && side >= 0)
                    {
                        _sideDone[side] = true;
                        var (turn, scan) = (_box, _sides[side]);
                        job = () => Paint(turn, side, scan, h.Game, h.Kit);
                    }
                    else if (Missing() is { } n)
                    {
                        _painted[PlaceOf(n)] = n;
                        var (turn, book) = (_book, _pages!);
                        job = () => Paint(turn, book, n);
                    }
                    else if (_pages is { } all && Array.FindIndex(_smallDone, d => !d) >= 0 && Next(all) is { } small)
                    {
                        _smallDone[small.Number] = true;
                        var turn = _book;
                        job = () => Little(turn, all, small.Number, small.Packed);
                    }
                }
                if (job is null)
                {
                    _busy = _ready.Count > 0 || _held is not null && _sideDone.Take(_sides.Length).Contains(false);
                    Monitor.Wait(_lock);
                    continue;
                }
            }
            try { if (job() is { } done) lock (_lock) _ready.Enqueue(done); }
            catch (Exception e) when (e is IOException or AggregateException or InvalidOperationException or ArgumentException or NotSupportedException or System.Runtime.InteropServices.COMException or OutOfMemoryException)
            {
                _log($"a picture of what is held can't be painted: {e.Message}");
            }
        }
    }

    /// <summary>The page nearest to the open ones that has no small picture yet, but is there.</summary>
    private (int Number, byte[] Packed)? Next(Booklet book)
    {
        for (var off = 0; off <= _smallDone.Length; off++)
            foreach (var n in (ReadOnlySpan<int>)[_leaf * 2 + off, _leaf * 2 - off])
                if (n >= 0 && n < _smallDone.Length && !_smallDone[n] && book.Packed(n) is { } packed) return (n, packed);
        return null;
    }

    private Job Little(int turn, Booklet book, int number, byte[] packed)
    {
        var (w, h) = SmallOf(book.Shape, book.Count);
        var all = Room(w * h * 4);
        if (packed.Length == 0) { Array.Fill(all, (byte)255); return new(turn, true, number, number, all, w, h, true); }
        // Its packing lets it be read as a small one at once, without ever being large.
        var b = new BitmapImage();
        b.BeginInit();
        (b.StreamSource, b.CacheOption, b.CreateOptions, b.DecodePixelWidth, b.DecodePixelHeight) = (new MemoryStream(packed), BitmapCacheOption.OnLoad, BitmapCreateOptions.IgnoreColorProfile, w, h);
        b.EndInit();
        BitmapSource plain = b.Format == PixelFormats.Bgr32 ? b : new FormatConvertedBitmap(b, PixelFormats.Bgr32, null, 0);
        plain.CopyPixels(all, w * 4, 0);
        return new(turn, true, number, number, all, w, h, true);
    }

    private byte[] Room(int size) { lock (_lock) return _spare.TryGetValue(size, out var s) && s.TryPop(out var b) ? b : new byte[size]; }

    /// <summary>The size of a picture of this shape, with the longer side as long as they are all.</summary>
    internal static (int W, int H) SizeOf(double shape) => shape > 1 ? (Long, (int)Math.Round(Long / shape / 4) * 4) : ((int)Math.Round(Long * shape / 4) * 4, Long);

    private Job Paint(int turn, Booklet book, int number)
    {
        var (w, h) = SizeOf(book.Shape);
        var page = book.Page(number, w, h).GetAwaiter().GetResult();
        return new(turn, true, number, PlaceOf(number), Copy(page, w, h), w, h);
    }

    private byte[] Copy(BitmapSource b, int w, int h)
    {
        if (b.Format != PixelFormats.Bgr32 && b.Format != PixelFormats.Bgra32 && b.Format != PixelFormats.Pbgra32) b = new FormatConvertedBitmap(b, PixelFormats.Bgr32, null, 0);
        var all = Room(w * h * 4);
        b.CopyPixels(all, w * 4, 0);
        return all;
    }

    private BitmapSource? Cover(Game g) { try { return _cover(g).GetAwaiter().GetResult(); } catch (IOException) { return null; } }

    private Job? Paint(int turn, int side, Task<Scans> task, Game g, Kit kit)
    {
        var (scan, second, away) = task.GetAwaiter().GetResult();
        var (w, h) = SizeOf(kit.Printed.X / kit.Printed.Y);
        if (side == Rest) return kit.Kind != BoxKind.Carton ? null : new(turn, false, 0, Rest, Pixels(PaintRest(g, kit, Cover(g), w, h, scan, second), w, h), w, h);
        BitmapSource? Try(Func<Game, Task<BitmapSource?>> from) { try { return from(g).GetAwaiter().GetResult(); } catch (IOException) { return null; } }
        // Until a scan that did not come is here, the small one is as good.
        if (side == Label) return away ? null : new(turn, false, 0, Label, Pixels(Stickers.Large(scan, () => Try(_cover), g, kit, w, h), w, h), w, h);
        DrawingVisual? One(BoxSide which, BitmapSource? of) => Face(which, of, away, g, kit, () => Try(_cover), () => Try(_scene), w, h);
        // A box of which only one of its narrow sides was scanned has it on both, as most real ones do.
        var v = side == (int)BoxSide.Spine ? Beside(One(BoxSide.Spine, scan ?? second)!, second is null || scan is null ? null : One(BoxSide.Spine, second), w, h) : One((BoxSide)side, scan);
        return v is null ? null : new(turn, false, 0, side, Pixels(v, w, h), w, h);
    }

    /// <summary>Two pictures next to each other, each half as wide, or the same one twice.</summary>
    private static DrawingVisual Beside(DrawingVisual left, DrawingVisual? right, int w, int h)
    {
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using var d = v.RenderOpen();
        for (var i = 0; i < 2; i++)
        {
            d.PushTransform(new MatrixTransform(0.5, 0, 0, 1, i * w / 2.0, 0));
            d.DrawDrawing((i == 0 ? left : right ?? left).Drawing);
            d.Pop();
        }
        return v;
    }

    /// <summary>A side of a box, painted where there is no scan of it. Null for a front without one, for which there is the cover.</summary>
    /// <param name="away">There is a scan, but it did not come.</param>
    internal static DrawingVisual? Face(BoxSide side, BitmapSource? scan, bool away, Game g, Kit kit, Func<BitmapSource?> coverOf, Func<BitmapSource?> sceneOf, int w, int h)
    {
        if (side == BoxSide.Front) return scan is null ? null : Whole(scan, w, h, kit.Printed.X / kit.Printed.Y);
        if (side == BoxSide.Back && scan is not null) return Whole(scan, w, h, kit.Printed.X / kit.Printed.Y);
        if (side == BoxSide.Spine && scan is not null && SpineIn(scan, kit) is { } real) return Whole(real, w, h, kit.SpineShape);
        var cover = coverOf();
        var (colour, light) = cover is null ? (Pictures.Plain(g.Crc), false) : Pictures.Main(cover);
        if (side == BoxSide.Back) return PaintBack(g, kit, w, h, sceneOf(), colour, light, away ? "Couldn't load the back of the box. Try again later." : "No image of the back is available.");
        const int sharp = 3;
        var spine = Pictures.PaintSpine(g, kit, cover, colour, light, sharp);
        var b = BitmapSource.Create(Renderer.SpineW * sharp, Renderer.SpineH * sharp, 96, 96, PixelFormats.Pbgra32, null, spine, Renderer.SpineW * sharp * 4);
        return Whole(b, w, h, (double)b.PixelWidth / b.PixelHeight);
    }

    /// <summary>The scan of a spine, standing upright. Null when it has quite another shape, for then it shows something else.</summary>
    internal static BitmapSource? SpineIn(BitmapSource scan, Kit kit)
    {
        // Many lie on their side.
        if (scan.PixelWidth > scan.PixelHeight) { scan = new TransformedBitmap(scan, new RotateTransform(90)); scan.Freeze(); }
        return (double)scan.PixelWidth / scan.PixelHeight / (kit.SpineShape) is > 0.6 and < 1.7 ? scan : null;
    }

    private byte[] Pixels(Visual v, int w, int h)
    {
        var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        return Copy(b, w, h);
    }

    /// <summary>A scan over all of a picture. One of quite another shape stays whole, on its own colours.</summary>
    /// <param name="shape">What the picture will be stretched to.</param>
    internal static DrawingVisual Whole(BitmapSource scan, int w, int h, double shape)
    {
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using var d = v.RenderOpen();
        Lay(d, scan, w, h, shape);
        return v;
    }

    private static void Lay(DrawingContext d, BitmapSource scan, double w, double h, double shape)
    {
        var own = (double)scan.PixelWidth / scan.PixelHeight;
        if (own / shape is > 0.82 and < 1.22 || w / h > shape * 2) { d.DrawImage(scan, new Rect(0, 0, w, h)); return; }
        d.DrawRectangle(new SolidColorBrush(Pictures.Shown(Pictures.Main(scan).Colour, 0.8f)), null, new Rect(0, 0, w, h));
        var (iw, ih) = own > shape ? (w, h * shape / own) : (w * own / shape, h);
        d.DrawImage(scan, new Rect((w - iw) / 2, (h - ih) / 2, iw, ih));
    }

    /// <summary>
    /// The top of a cardboard box and below it its bottom, as they were scanned. Where nobody did, the colours of the cover go on around the edge, as they do on most, with the name of the
    /// game on them.
    /// </summary>
    internal static DrawingVisual PaintRest(Game g, Kit kit, BitmapSource? cover, int w, int h, BitmapSource? top = null, BitmapSource? bottom = null)
    {
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using var d = v.RenderOpen();
        var (colour, _) = cover is null ? (Pictures.Plain(g.Crc), false) : Pictures.Main(cover);
        // In thousandths of the width of the box, so that nothing is stretched there.
        double high = 1000.0 * kit.Box.Z / kit.Box.X;
        for (var side = 0; side < 2; side++)
        {
            d.PushClip(new RectangleGeometry(new Rect(0, side * h / 2.0, w, h / 2.0)));
            d.PushTransform(new MatrixTransform(w / 1000.0, 0, 0, h / 2.0 / high, 0, side * h / 2.0));
            if ((side == 0 ? top : bottom) is { } real)
            {
                Lay(d, real, 1000, high, 1000 / high);
                d.Pop();
                d.Pop();
                continue;
            }
            d.DrawRectangle(new SolidColorBrush(Pictures.Shown(colour, 0.8f)), null, new Rect(0, 0, 1000, high));
            var bright = System.Numerics.Vector3.Dot(colour, new(0.3f, 0.59f, 0.11f));
            // A bottom that nobody scanned, because there is nothing on it, is as the ends of its top are.
            var (like, lines) = side == 1 && top is not null ? (top, new Rect(0.015, 0.3, 0.03, 0.4)) : (cover, new Rect(0.01, side == 0 ? 0.012 : 0.948, 0.98, 0.04));
            if (like is not null)
            {
                // The outermost lines of the cover, so few points of them that they run into each other.
                const int few = 14;
                var row = new DrawingVisual();
                RenderOptions.SetBitmapScalingMode(row, BitmapScalingMode.HighQuality);
                using (var r = row.RenderOpen())
                {
                    var edge = new ImageBrush(like) { ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, Viewbox = lines, Stretch = Stretch.Fill };
                    RenderOptions.SetBitmapScalingMode(edge, BitmapScalingMode.HighQuality);
                    r.DrawRectangle(edge, null, new Rect(0, 0, few, 2));
                    if (like == top)
                    {
                        var end = edge.Clone();
                        end.Viewbox = new Rect(1 - lines.Right, lines.Y, lines.Width, lines.Height);
                        r.DrawRectangle(end, null, new Rect(few / 2.0, 0, few / 2.0, 2));
                    }
                }
                var line = Ink.Pixels(row, few, 2);
                float sum = 0;
                for (var i = 0; i < line.Length; i += 4) sum += MathF.Pow((0.11f * line[i] + 0.59f * line[i + 1] + 0.3f * line[i + 2]) / 255, 2.2f);
                bright = sum / (few * 2);
                d.DrawImage(BitmapSource.Create(few, 2, 96, 96, PixelFormats.Pbgra32, null, line, few * 4), new Rect(-20, -high * 0.5, 1040, high * 2));
            }
            var ink = bright > 0.42f ? Ink.Solid(0x15161A) : Brushes.White;
            var small = Ink.Text(g.Console.Name.ToUpperInvariant(), high * 0.13, ink, true);
            var title = Ink.Text(g.Title, high * 0.36, ink, true);
            var room = 1000 - 2 * 45 - (side == 0 ? small.Width + 40 : 0);
            if (title.Width > room) title.SetFontSize(Math.Max(high * 0.16, high * 0.36 * room / title.Width));
            (title.MaxTextWidth, title.MaxLineCount, title.Trimming) = (room, 1, TextTrimming.CharacterEllipsis);
            if (side == 0)
            {
                d.DrawText(title, new Point(45, (high - title.Height) / 2));
                d.DrawText(small, new Point(955 - small.Width, (high - small.Height) / 2));
            }
            else
            {
                // Below: who made it and when, small, as it is there.
                var made = Ink.Text(string.Join("   ", new[] { g.Title, g.Fact?.Publisher ?? g.Fact?.Developer, g.Fact?.Year?.ToString() }.Where(s => !string.IsNullOrEmpty(s))), high * 0.13, ink, false);
                (made.MaxTextWidth, made.MaxLineCount, made.Trimming) = (910, 1, TextTrimming.CharacterEllipsis);
                d.DrawText(made, new Point(45, (high - made.Height) / 2));
            }
            d.Pop();
            d.Pop();
        }
        return v;
    }

    /// <summary>The back of a box that nobody scanned: what is known about the game, set as such backs are.</summary>
    internal static DrawingVisual PaintBack(Game g, Kit kit, int w, int h, BitmapSource? scene, System.Numerics.Vector3 colour, bool light, string why)
    {
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using var d = v.RenderOpen();
        Brush ink = light ? Ink.Solid(0x15161A) : Brushes.White, dim = light ? Ink.Solid(0x15161A, 0.72) : Ink.Solid(0xFFFFFF, 0.78);
        d.DrawRectangle(new LinearGradientBrush(Pictures.Shown(colour, 1.1f), Pictures.Shown(colour, 0.62f), 90), null, new Rect(0, 0, w, h));
        // In units in which the shorter side is 1000.
        var unit = Math.Min(w, h) / 1000.0;
        d.PushTransform(new ScaleTransform(unit, unit));
        double wide = w / unit, high = h / unit, edge = 64, y = 0;
        d.DrawRectangle(Ink.Solid(kit.Band), null, new Rect(0, 0, wide, 96));
        var console = Ink.Text(g.Console.Name.ToUpperInvariant(), 40, Brushes.White, true);
        d.DrawText(console, new Point(edge, 48 - console.Height / 2));
        FormattedText Text(string s, double size, Brush b, bool bold, double room, int lines)
        {
            var t = Ink.Text(s, size, b, bold);
            (t.MaxTextWidth, t.MaxLineCount, t.Trimming, t.LineHeight) = (room, lines, TextTrimming.CharacterEllipsis, size * 1.34);
            return t;
        }
        var low = high - edge;
        var foot = Text(why, 25, dim, false, wide - 2 * edge, 2);
        low -= foot.Height;
        d.DrawText(foot, new Point(edge, low));
        var facts = Text(string.Join("   ·   ", new[] { g.Fact?.Publisher ?? g.Fact?.Developer, g.Fact?.Year?.ToString(), g.Fact?.Genre, g.PlayersKnown ? g.Players == 1 ? "1 player" : $"1 to {g.Players} players" : null }.Where(s => !string.IsNullOrEmpty(s))), 32, ink, true, wide - 2 * edge, 2);
        low -= facts.Height + 14;
        d.DrawText(facts, new Point(edge, low));
        low -= 30;
        // On a wide box the picture is beside the words, on a high one above them.
        var beside = wide > high;
        var (left, room) = (edge, wide - 2 * edge);
        y = 96 + 46;
        if (scene is not null)
        {
            var shape = (double)scene.PixelWidth / scene.PixelHeight;
            var sw = Math.Min(beside ? wide * 0.44 : wide - 2 * edge, (beside ? low - y : (low - y) * 0.50) * shape);
            var at = new Rect(beside ? edge : (wide - sw) / 2, y, sw, sw / shape);
            d.DrawRectangle(Brushes.Black, null, new Rect(at.X - 7, at.Y - 7, at.Width + 14, at.Height + 14));
            d.DrawImage(scene, at);
            if (beside) (left, room) = (at.Right + 48, wide - edge - at.Right - 48); else y = at.Bottom + 44;
        }
        var title = Text(g.Title, 66, ink, true, room, 3);
        d.DrawText(title, new Point(left, y));
        y += title.Height + 18;
        if (!string.IsNullOrEmpty(g.About.Text) && (int)((low - y) / (34 * 1.34)) is > 0 and var lines) d.DrawText(Text(g.About.Text, 34, ink, false, room, lines), new Point(left, y));
        return v;
    }

    public void Dispose() { lock (_lock) { _end = true; _pages?.Close(); Monitor.PulseAll(_lock); } }
}
