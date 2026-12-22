using System.Collections.Concurrent;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast.Retro.Room;

/// <summary>
/// The covers and the spines of the boxes. They are painted on threads of their own, the nearest first, and what was painted once is kept on the
/// disk. The thread that draws only takes what is ready, a little with each picture, so that it never waits.
/// </summary>
internal sealed class Pictures : ICovers, IDisposable
{
    private const int Version = 4;
    /// <summary>Covers around the one in focus that are kept ready.</summary>
    private const int Near = 30;

    private sealed class Entry
    {
        public int Cover = -1, Spine = -1;
        public float CoverIn, SpineIn;
        public long Used;
        public Vector3 Colour;
    }
    private sealed record Ready(string Key, bool Cover, byte[][]? Sizes, Vector3 Colour);
    private sealed record Task_(string Key, bool Cover, Game? Game, Kit Kit, string Name);

    private readonly string _folder;
    private readonly Func<Game, Task<BitmapSource?>> _load;
    private readonly Func<bool> _wait;
    private readonly Action<string> _log;
    private readonly Dictionary<string, Entry> _entries = [];
    private readonly ConcurrentQueue<Ready> _ready = new();
    private readonly object _lock = new();
    private List<Task_> _wanted = [];
    /// <summary>What was painted, what is being painted, and what has only words so far because its cover is not here yet.</summary>
    private readonly HashSet<(string, bool)> _done = [], _doing = [], _plain = [];
    private Queue<int> _freeCovers = new(Enumerable.Range(0, Renderer.CoverSlots)), _freeSpines = new(Enumerable.Range(0, Renderer.SpineSlots));
    private volatile bool _end;
    private long _clock;
    private Place? _around;

    /// <param name="load">The box of a game, or null when it has none.</param>
    /// <param name="wait">Something runs that must not be disturbed.</param>
    public Pictures(string data, Func<Game, Task<BitmapSource?>> load, Func<bool> wait, Action<string> log)
    {
        (_folder, _load, _wait, _log) = (Directory.CreateDirectory(Path.Combine(data, "room")).FullName, load, wait, log);
        // The first ones never wait for the internet. The others mostly do nothing else.
        var painters = Math.Clamp(Environment.ProcessorCount / 4, 2, 4);
        for (var i = 0; i < painters + 4; i++)
        {
            var fetches = i >= painters;
            var t = new Thread(() => Work(fetches)) { IsBackground = true, Name = "Room pictures", Priority = ThreadPriority.BelowNormal };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }
    }

    // ---- For the thread that draws ----

    private Entry Of(string key, uint crc)
    {
        if (_entries.TryGetValue(key, out var e)) return e;
        return _entries[key] = new() { Colour = Plain(crc) };
    }

    public void Dress(ref Thing thing, Place place, bool near)
    {
        var e = Of(place.Game.Id, place.Game.Crc);
        e.Used = _clock;
        thing.Tint = e.Colour;
        (thing.Spine, thing.SpineIn) = (e.Spine, e.SpineIn);
        (thing.Cover, thing.CoverIn) = (e.Cover, e.CoverIn);
    }

    public void Dress(ref Thing thing, Bay sign)
    {
        var e = Of("sign " + sign.Name, 0);
        e.Used = _clock;
        (thing.Spine, thing.SpineIn) = (e.Spine, e.SpineIn);
    }

    /// <summary>What is near comes first. Asked again only when the focus is somewhere else.</summary>
    public void Around(Shelf shelf, Place? focus)
    {
        if (focus is null || focus == _around) return;
        _around = focus;
        var tasks = new List<Task_>();
        var p = shelf.Places;
        // Those next to it, and where the next step may lead.
        var covers = p.Where(q => Math.Abs(q.Bay - focus.Bay) <= 1).OrderBy(q => Vector2.DistanceSquared(new(q.At.X * 1.0f, q.At.Y * 1.5f), new(focus.At.X, focus.At.Y * 1.5f))).Take(Near - 4)
            .Concat([shelf.Next(focus, Nav.PageDown), shelf.Next(focus, Nav.PageUp), shelf.Next(focus, Nav.Left), shelf.Next(focus, Nav.Right)]).Distinct().ToList();
        Task_ Of(Place q, bool cover) => new(q.Game.Id, cover, q.Game, q.Kit, q.Game.Title);
        tasks.AddRange(covers.Take(5).Select(q => Of(q, true)));
        tasks.AddRange(shelf.Bays.OrderBy(b => Math.Abs(b.X - focus.At.X)).Take(24).Select(b => new Task_("sign " + b.Name, false, null, b.Kit, b.Name)));
        var spines = p.OrderBy(q => Math.Abs(q.At.X - focus.At.X)).Take(Renderer.SpineSlots - 80).ToList();
        tasks.AddRange(spines.Take(140).Select(q => Of(q, false)));
        tasks.AddRange(covers.Skip(5).Select(q => Of(q, true)));
        tasks.AddRange(spines.Skip(140).Select(q => Of(q, false)));
        _keep = [.. covers.Select(q => q.Game.Id)];
        lock (_lock)
        {
            // Those that had to make room are painted again when they come near.
            foreach (var t in tasks) if (_entries.TryGetValue(t.Key, out var e) && (t.Cover ? e.Cover : e.Spine) < 0) { if (_gone.Remove((t.Key, t.Cover))) _done.Remove((t.Key, t.Cover)); }
            _wanted = tasks;
            Monitor.PulseAll(_lock);
        }
    }
    private HashSet<string> _keep = [];
    private readonly HashSet<(string, bool)> _gone = [];

    /// <summary>How many of the nearest have to be there before the room is shown.</summary>
    public int Now = 170;

    /// <summary>Everything around the focus is there, as far as it can be.</summary>
    public bool Settled { get { lock (_lock) return _ready.IsEmpty && _wanted.Take(Now).All(t => _done.Contains((t.Key, t.Cover))); } }

    /// <summary>The nearest have their real covers too.</summary>
    public bool Real { get { lock (_lock) return Settled && !_wanted.Take(60).Any(t => _plain.Contains((t.Key, t.Cover))); } }

    /// <summary>Takes a few finished pictures and lets the others come in softly.</summary>
    public void Take(Renderer r, float seconds, int most = 3)
    {
        _clock++;
        for (var i = 0; i < most && _ready.TryDequeue(out var n); i++)
        {
            var e = Of(n.Key, 0);
            if (n.Colour != default) e.Colour = n.Colour;
            if (n.Sizes is null) continue;
            if (n.Cover)
            {
                if (e.Cover < 0) e.Cover = Free(_freeCovers, true);
                e.CoverIn = 0;
                if (e.Cover >= 0) r.Cover(e.Cover, n.Sizes);
            }
            else
            {
                if (e.Spine < 0) e.Spine = Free(_freeSpines, false);
                e.SpineIn = 0;
                if (e.Spine >= 0) r.Spine(e.Spine, n.Sizes);
            }
        }
        foreach (var e in _entries.Values)
        {
            if (e.Cover >= 0 && e.CoverIn < 1) e.CoverIn = Math.Min(1, e.CoverIn + seconds * 5);
            if (e.Spine >= 0 && e.SpineIn < 1) e.SpineIn = Math.Min(1, e.SpineIn + seconds * 5);
        }
    }

    /// <summary>The graphics card has none of them any more.</summary>
    public void Forget()
    {
        lock (_lock)
        {
            _entries.Clear();
            _ready.Clear();
            _done.Clear();
            _gone.Clear();
            _plain.Clear();
            (_freeCovers, _freeSpines) = (new(Enumerable.Range(0, Renderer.CoverSlots)), new(Enumerable.Range(0, Renderer.SpineSlots)));
            Monitor.PulseAll(_lock);
        }
    }

    /// <summary>At the beginning nobody sees them come in.</summary>
    public void AllIn() { foreach (var e in _entries.Values) (e.CoverIn, e.SpineIn) = (e.Cover >= 0 ? 1 : 0, e.Spine >= 0 ? 1 : 0); }

    private int Free(Queue<int> free, bool cover)
    {
        if (free.TryDequeue(out var slot)) return slot;
        var old = _entries.Where(e => (cover ? e.Value.Cover : e.Value.Spine) >= 0 && (!cover || !_keep.Contains(e.Key))).OrderBy(e => cover ? 0 : e.Value.Used).ThenBy(e => e.Value.Used).FirstOrDefault();
        if (old.Value is null) return -1;
        lock (_lock) _gone.Add((old.Key, cover));
        if (cover) { slot = old.Value.Cover; (old.Value.Cover, old.Value.CoverIn) = (-1, 0); }
        else { slot = old.Value.Spine; (old.Value.Spine, old.Value.SpineIn) = (-1, 0); }
        return slot;
    }

    // ---- Painting ----

    private void Work(bool fetches)
    {
        while (!_end)
        {
            Task_? t = null;
            var again = false;
            lock (_lock)
            {
                foreach (var w in _wanted) if (!_done.Contains((w.Key, w.Cover)) && _doing.Add((w.Key, w.Cover))) { t = w; break; }
                if (t is null && fetches) foreach (var w in _wanted) if (_plain.Contains((w.Key, w.Cover)) && _doing.Add((w.Key, w.Cover))) { (t, again) = (w, true); break; }
                if (t is null) { Monitor.Wait(_lock, 500); continue; }
            }
            try
            {
                while (!_end && _wait()) Thread.Sleep(300);
                if (t.Game is null) _ready.Enqueue(new(t.Key, false, Sizes(PaintSign(t.Name)), default));
                else if (t.Cover)
                {
                    var c = Cover(t, again);
                    if (c is null && again) continue;
                    _ready.Enqueue(new(t.Key, true, Shrink(c is null ? PaintPlain(t.Game, t.Kit) : Fitted(c, t.Kit), Renderer.CoverSize, Renderer.CoverSize), default));
                }
                else Spine(t, again);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException or OverflowException or AggregateException)
            {
                _log($"the box of {t.Name} can't be painted: {(e.InnerException ?? e).Message}");
            }
            finally
            {
                lock (_lock)
                {
                    _doing.Remove((t.Key, t.Cover));
                    _done.Add((t.Key, t.Cover));
                    if (again) _plain.Remove((t.Key, t.Cover)); else if (_plain.Contains((t.Key, t.Cover))) Monitor.PulseAll(_lock);
                }
            }
        }
    }

    /// <summary>
    /// The cover of a game. It may have to come over the internet, which must not hold up the others: at first it is only waited for as long as
    /// the disk takes, and <paramref name="again"/> another thread waits for it.
    /// </summary>
    private BitmapSource? Cover(Task_ t, bool again)
    {
        var c = _load(t.Game!);
        if (c.Wait(again ? 20000 : 150)) return c.Result;
        if (!again) lock (_lock) _plain.Add((t.Key, t.Cover));
        return null;
    }

    private void Spine(Task_ t, bool again)
    {
        var file = Path.Combine(_folder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Version}|{t.Key}|{t.Kit.Id}|{t.Name}")), 0, 12) + ".spine");
        if (File.Exists(file) && Read(file) is { } kept) { _ready.Enqueue(new(t.Key, false, kept.Sizes, kept.Colour)); return; }
        var cover = Cover(t, again);
        // Until it is here there is a plain one, with the same words.
        if (cover is null && again) return;
        var (colour, light) = cover is null ? (Plain(t.Game!.Crc), false) : Main(cover);
        var sizes = Sizes(PaintSpine(t.Game!, t.Kit, cover, colour, light));
        _ready.Enqueue(new(t.Key, false, sizes, colour));
        if (cover is null) return;
        var to = $"{file}.{Environment.CurrentManagedThreadId}";
        using (var f = new BinaryWriter(File.Create(to)))
        {
            f.Write(colour.X); f.Write(colour.Y); f.Write(colour.Z);
            foreach (var s in sizes) f.Write(s);
        }
        File.Move(to, file, true);
    }

    private static (byte[][] Sizes, Vector3 Colour)? Read(string file)
    {
        var all = File.ReadAllBytes(file);
        var sizes = new List<byte[]>();
        var at = 12;
        for (int w = Renderer.SpineW, h = Renderer.SpineH; ; w = Math.Max(1, w / 2), h = Math.Max(1, h / 2))
        {
            var n = ((w + 3) / 4) * ((h + 3) / 4) * 8;
            if (at + n > all.Length) return null;
            sizes.Add(all[at..(at + n)]);
            at += n;
            if (w == 1 && h == 1) break;
        }
        return ([.. sizes], new(BitConverter.ToSingle(all, 0), BitConverter.ToSingle(all, 4), BitConverter.ToSingle(all, 8)));
    }

    private static Vector3 Plain(uint crc)
    {
        var h = crc % 360 / 60f;
        float C(float n) { var k = (n + h) % 6; return 0.36f - 0.36f * 0.48f * Math.Clamp(Math.Min(k, 4 - k), 0, 1); }
        return Renderer.Linear((uint)(C(5) * 255) << 16 | (uint)(C(3) * 255) << 8 | (uint)(C(1) * 255));
    }

    /// <summary>The colour a cover is remembered by: strong ones count more than grey ones. And whether dark words are needed on it.</summary>
    private static (Vector3 Colour, bool Light) Main(BitmapSource cover)
    {
        const int n = 24;
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var d = v.RenderOpen()) d.DrawImage(cover, new Rect(0, 0, n, n));
        var p = Ink.Pixels(v, n, n);
        // The most common of a few kinds of colours, and the mean of those.
        var kinds = new (float Weight, Vector3 Sum)[13];
        for (var i = 0; i < p.Length; i += 4)
        {
            var c = new Vector3(p[i + 2], p[i + 1], p[i]) / 255;
            var (high, low) = (Math.Max(c.X, Math.Max(c.Y, c.Z)), Math.Min(c.X, Math.Min(c.Y, c.Z)));
            var strong = high - low;
            var hue = strong < 0.12f ? -1 : high == c.X ? ((c.Y - c.Z) / strong + 6) % 6 : high == c.Y ? (c.Z - c.X) / strong + 2 : (c.X - c.Y) / strong + 4;
            var k = hue < 0 ? 12 : (int)(hue * 2) % 12;
            var w = 0.12f + strong * strong * 1.6f;
            kinds[k] = (kinds[k].Weight + w, kinds[k].Sum + c * w);
        }
        var best = kinds.MaxBy(k => k.Weight);
        var m = best.Sum / Math.Max(best.Weight, 1e-4f);
        var bright = Vector3.Dot(m, new(0.3f, 0.59f, 0.11f));
        if (bright is > 0.38f and < 0.72f) m *= 0.38f / bright; // White words have to be read on it.
        m = Vector3.Clamp(m, new(0.02f), new(0.92f));
        return (Renderer.Linear((uint)(m.X * 255) << 16 | (uint)(m.Y * 255) << 8 | (uint)(m.Z * 255)), bright >= 0.72f);
    }

    private static Color Shown(Vector3 linear, float times = 1)
    {
        static byte B(float v) => (byte)(MathF.Pow(Math.Clamp(v, 0, 1), 1 / 2.2f) * 255);
        return Color.FromRgb(B(linear.X * times), B(linear.Y * times), B(linear.Z * times));
    }

    private static byte[] PaintSpine(Game g, Kit kit, BitmapSource? cover, Vector3 colour, bool light)
    {
        // Laid out in the true shape of the spine, 512 high, and then drawn as wide as the texture is.
        double wide = Renderer.SpineH * kit.Box.Z / kit.Box.Y, band = wide * 0.52, art = wide * 0.95;
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var d = v.RenderOpen())
        {
            d.PushTransform(new ScaleTransform(Renderer.SpineW / wide, 1));
            var fill = new LinearGradientBrush(Shown(colour, 1.15f), Shown(colour, 0.80f), 90);
            d.DrawRectangle(fill, null, new Rect(0, 0, wide, Renderer.SpineH));
            d.DrawRectangle(Ink.Solid(kit.Band), null, new Rect(0, 0, wide, band));
            var name = Ink.Text(g.Console.Id.ToUpperInvariant() switch { "GENESIS" => "GEN", var n => n }, band * 0.42, Brushes.White, true);
            if (name.Width > wide * 0.84) name.SetFontSize(band * 0.42 * wide * 0.84 / name.Width);
            d.DrawText(name, new Point((wide - name.Width) / 2, (band - name.Height) / 2));
            var low = (double)Renderer.SpineH;
            if (cover is not null)
            {
                low -= art;
                // The middle of the cover.
                var brush = new ImageBrush(cover) { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.UniformToFill };
                double cw = cover.Width, ch = cover.Height, s = Math.Min(cw, ch) * 0.80;
                brush.Viewbox = new Rect((cw - s) / 2, (ch - s) / 2 + ch * 0.04, s, s);
                d.DrawRectangle(brush, null, new Rect(0, low, wide, art));
            }
            // The title runs down the spine, in one line or in two.
            var room = low - band - wide * 0.30;
            var ink = light ? Ink.Solid(0x15161A) : Brushes.White;
            var size = wide * 0.56;
            var t = Ink.Text(g.Title, size, ink, true);
            if (t.Width > room && size * room / t.Width >= wide * 0.40) t = Ink.Text(g.Title, size * room / t.Width, ink, true);
            else if (t.Width > room)
                for (size = wide * 0.38; ; size -= wide * 0.02)
                {
                    t = Ink.Text(g.Title, size, ink, true);
                    (t.MaxTextWidth, t.LineHeight) = (room, size * 1.10);
                    if (t.Height < size * 2.6) break;
                    if (size > wide * 0.27) continue;
                    (t.MaxLineCount, t.Trimming) = (2, TextTrimming.CharacterEllipsis);
                    break;
                }
            d.PushTransform(new TranslateTransform(wide / 2, band + wide * 0.15));
            d.PushTransform(new RotateTransform(90));
            d.DrawText(t, new Point(0, -t.Height / 2));
        }
        return Ink.Pixels(v, Renderer.SpineW, Renderer.SpineH);
    }

    private static byte[] PaintSign(string name)
    {
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            d.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0xC9, 0xA2, 0x5E), Color.FromRgb(0xA8, 0x82, 0x40), 0), null, new Rect(0, 0, Renderer.SpineW, Renderer.SpineH));
            d.PushTransform(new TranslateTransform(Renderer.SpineW / 2.0, Renderer.SpineH / 2.0));
            d.PushTransform(new RotateTransform(-90));
            var t = Ink.Text(name, 58, Ink.Solid(0x2A1C0A), true);
            if (t.Width > 470) t.SetFontSize(58 * 470 / t.Width);
            d.DrawText(t, new Point(-t.Width / 2, -t.Height / 2));
        }
        return Ink.Pixels(v, Renderer.SpineW, Renderer.SpineH);
    }

    /// <summary>A cover for a game that has no picture.</summary>
    private static byte[] PaintPlain(Game g, Kit kit)
    {
        const int n = Renderer.CoverSize;
        var (w, h) = (kit.Box.X, kit.Box.Y);
        double wide = n * w / h;
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            d.PushTransform(new ScaleTransform(n / wide, 1));
            var c = Plain(g.Crc);
            d.DrawRectangle(new LinearGradientBrush(Shown(c, 1.4f), Shown(c, 0.45f), 60), null, new Rect(0, 0, wide, n));
            d.DrawRectangle(Ink.Solid(kit.Band), null, new Rect(0, 0, wide, 54));
            var s = Ink.Text(g.Console.Name, 26, Brushes.White, true);
            d.DrawText(s, new Point(26, 27 - s.Height / 2));
            var t = Ink.Text(g.Title, 62, Brushes.White, true);
            (t.MaxTextWidth, t.MaxTextHeight, t.Trimming) = (wide - 60, n - 130, TextTrimming.CharacterEllipsis);
            d.DrawText(t, new Point(30, 86));
        }
        return Ink.Pixels(v, n, n);
    }

    /// <summary>A cover over the whole front of the box. One of quite another shape stays whole, on its own colours.</summary>
    private static byte[] Fitted(BitmapSource cover, Kit kit)
    {
        const int n = Renderer.CoverSize;
        double shape = cover.Width / cover.Height, box = kit.Box.X / kit.Box.Y;
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var d = v.RenderOpen())
        {
            if (shape / box is > 0.82 and < 1.22) d.DrawImage(cover, new Rect(0, 0, n, n));
            else
            {
                d.DrawRectangle(new SolidColorBrush(Shown(Main(cover).Colour, 0.8f)), null, new Rect(0, 0, n, n));
                var (w, h) = shape > box ? ((double)n, n * box / shape) : (n * shape / box, (double)n);
                d.DrawImage(cover, new Rect((n - w) / 2, (n - h) / 2, w, h));
            }
        }
        return Ink.Pixels(v, n, n);
    }

    private static byte[][] Shrink(byte[] pixels, int w, int h)
    {
        var all = new List<byte[]> { pixels };
        while (w > 1 || h > 1)
        {
            var (from, fw, fh) = (all[^1], w, h);
            (w, h) = (Math.Max(1, w / 2), Math.Max(1, h / 2));
            var to = new byte[w * h * 4];
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    var (x0, x1, y0, y1) = (x * fw / w, Math.Min(fw - 1, x * fw / w + 1), y * fh / h, Math.Min(fh - 1, y * fh / h + 1));
                    for (var c = 0; c < 4; c++) to[(y * w + x) * 4 + c] = (byte)((from[(y0 * fw + x0) * 4 + c] + from[(y0 * fw + x1) * 4 + c] + from[(y1 * fw + x0) * 4 + c] + from[(y1 * fw + x1) * 4 + c] + 2) / 4);
                }
            all.Add(to);
        }
        return [.. all];
    }

    private static byte[][] Sizes(byte[] spine)
    {
        var sizes = Shrink(spine, Renderer.SpineW, Renderer.SpineH);
        for (int i = 0, w = Renderer.SpineW, h = Renderer.SpineH; i < sizes.Length; i++, w = Math.Max(1, w / 2), h = Math.Max(1, h / 2)) sizes[i] = Pack(sizes[i], w, h);
        return sizes;
    }

    /// <summary>To an eighth of the size, in blocks of 4 by 4 with two colours and two between them. The graphics card reads it as it is.</summary>
    internal static byte[] Pack(byte[] p, int w, int h)
    {
        var (bw, bh) = ((w + 3) / 4, (h + 3) / 4);
        var all = new byte[bw * bh * 8];
        Span<Vector3> c = stackalloc Vector3[16];
        for (var by = 0; by < bh; by++)
            for (var bx = 0; bx < bw; bx++)
            {
                var mean = Vector3.Zero;
                for (var i = 0; i < 16; i++)
                {
                    var at = (Math.Min(h - 1, by * 4 + i / 4) * w + Math.Min(w - 1, bx * 4 + i % 4)) * 4;
                    mean += c[i] = new(p[at + 2], p[at + 1], p[at]);
                }
                mean /= 16;
                // The direction in which the colours differ most.
                var axis = new Vector3(0.6f, 1, 0.4f);
                for (var turn = 0; turn < 4; turn++)
                {
                    var next = Vector3.Zero;
                    for (var i = 0; i < 16; i++) { var d = c[i] - mean; next += d * Vector3.Dot(d, axis); }
                    if (next.LengthSquared() < 1e-3f) break;
                    axis = Vector3.Normalize(next);
                }
                var (low, high) = (float.MaxValue, float.MinValue);
                for (var i = 0; i < 16; i++) { var d = Vector3.Dot(c[i] - mean, axis) / axis.LengthSquared(); (low, high) = (Math.Min(low, d), Math.Max(high, d)); }
                var (a, b) = (Small(mean + axis * high), Small(mean + axis * low));
                if (a < b) (a, b) = (b, a);
                var (ca, cb) = (Large(a), Large(b));
                uint bits = 0;
                if (a != b)
                {
                    var line = cb - ca;
                    var len = line.LengthSquared();
                    for (var i = 0; i < 16; i++)
                    {
                        var step = (int)Math.Clamp(MathF.Round(Vector3.Dot(c[i] - ca, line) / len * 3), 0, 3);
                        bits |= (step switch { 0 => 0u, 1 => 2u, 2 => 3u, _ => 1u }) << (i * 2);
                    }
                }
                var o = (by * bw + bx) * 8;
                (all[o], all[o + 1], all[o + 2], all[o + 3]) = ((byte)a, (byte)(a >> 8), (byte)b, (byte)(b >> 8));
                BitConverter.TryWriteBytes(all.AsSpan(o + 4), bits);
            }
        return all;
        static ushort Small(Vector3 v) { v = Vector3.Clamp(v, Vector3.Zero, new(255)); return (ushort)((int)(v.X * 31 / 255 + 0.5f) << 11 | (int)(v.Y * 63 / 255 + 0.5f) << 5 | (int)(v.Z * 31 / 255 + 0.5f)); }
        static Vector3 Large(ushort v) => new((v >> 11) * 255f / 31, (v >> 5 & 63) * 255f / 63, (v & 31) * 255f / 31);
    }

    public void Dispose()
    {
        _end = true;
        lock (_lock) Monitor.PulseAll(_lock);
    }
}
