using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast.Retro;

/// <summary>
/// The boxes of the list, ready before they come into view. Each is worked out once, in the shape and size of a card, and kept as a small file.
/// The ones near the game in focus are in memory, those of the whole list are fetched bit by bit. The interface is never waited on, and
/// never waits: it asks for what is there, and hears when more is.
/// </summary>
internal sealed class Boxes : IDisposable
{
    /// <summary>As large as a card gets, on a 4K screen. Smaller screens read it smaller.</summary>
    public const int W = 584, H = 412;
    private const long Most = 300L << 20;

    private readonly string _folder;
    private readonly RetroSettings _settings;
    private readonly ArtShelf _shelf;
    private readonly Func<bool> _wait;
    private readonly Action<string> _log;
    private readonly object _lock = new();
    private readonly Dictionary<string, (BitmapSource Picture, long Used)> _ready = [];
    private readonly HashSet<string> _none = [], _reading = [], _fetching = [];
    private List<Game> _near = [];
    private readonly LinkedList<Game> _missing = []; // What has to be fetched. The front comes first.
    private readonly HashSet<string> _queued = [];
    private readonly CancellationTokenSource _end = new();
    private int _width = W;
    private long _bytes, _clock;
    private bool _started;
    private int _fetches, _failed;

    /// <summary>A box can be shown now. On a thread of its own.</summary>
    public event Action<Game, BitmapSource>? Ready;

    /// <param name="wait">Whether something runs that the fetching must not disturb.</param>
    public Boxes(string data, RetroSettings settings, ArtShelf shelf, Func<bool> wait, Action<string> log) =>
        (_folder, _settings, _shelf, _wait, _log) = (Directory.CreateDirectory(Path.Combine(data, "boxes")).FullName, settings, shelf, wait, log);

    public BitmapSource? Get(Game g)
    {
        lock (_lock)
        {
            if (!_ready.TryGetValue(g.Id, out var r)) return null;
            _ready[g.Id] = (r.Picture, ++_clock);
            return r.Picture;
        }
    }

    /// <summary>These are near, the first ones nearest. What was asked for before and is not among them can wait.</summary>
    /// <param name="width">How many pixels wide a card is on this screen.</param>
    public void Want(List<Game> near, int width)
    {
        width = Math.Clamp((width + 3) / 4 * 4, 120, W);
        lock (_lock)
        {
            if (width != _width) { _width = width; _ready.Clear(); _bytes = 0; }
            _near = near;
            Monitor.PulseAll(_lock);
        }
        if (_started) return;
        _started = true;
        for (var i = 0; i < Math.Clamp(Environment.ProcessorCount / 4, 1, 3); i++)
            new Thread(Read) { IsBackground = true, Name = "Boxes", Priority = ThreadPriority.BelowNormal }.Start();
    }

    /// <summary>One box for somebody outside of the shelves, such as the assistant. It is fetched if need be. Null when there is none, or not soon.</summary>
    public async Task<BitmapSource?> Load(Game g, int width, CancellationToken ct)
    {
        if (Source(g) is not { } s) return null;
        for (var i = 0; i < 40; i++)
        {
            if (s.Own is { } own && !File.Exists(s.File)) Keep(await File.ReadAllBytesAsync(own, ct).ConfigureAwait(false), s.File);
            if (new FileInfo(s.File) is { Exists: true, Length: > 0 } file)
            {
                using var f = file.OpenRead();
                return Open(f, Math.Clamp(width, 120, W), 0);
            }
            if (s.None.Length > 0 && File.Exists(s.None)) return null;
            if (i == 0) Queue(g, true);
            await Task.Delay(250, ct).ConfigureAwait(false);
        }
        return null;
    }

    /// <summary>Fetches the boxes of all games that have none on the disk yet, a few at a time.</summary>
    public void All(List<Game> games) => _ = Task.Run(() => { foreach (var g in games) if (Source(g) is { } s && !File.Exists(s.File)) Queue(g, false); });

    private bool Near(string id) => _near.Any(g => g.Id == id);

    private void Read()
    {
        while (!_end.IsCancellationRequested)
        {
            Game? g = null;
            int width;
            lock (_lock)
            {
                foreach (var n in _near) if (!_ready.ContainsKey(n.Id) && !_none.Contains(n.Id) && !_fetching.Contains(n.Id) && _reading.Add(n.Id)) { g = n; break; }
                if (g is null) { Monitor.Wait(_lock); continue; }
                width = _width;
            }
            try
            {
                if (Source(g) is not { } s) { lock (_lock) _none.Add(g.Id); continue; }
                if (s.Own is { } own && !File.Exists(s.File)) Keep(File.ReadAllBytes(own), s.File);
                var file = new FileInfo(s.File);
                // An empty file says that there is no such picture. It may come one day.
                if (file is not { Exists: true, Length: > 0 } && new FileInfo(s.None) is { Exists: true } none && none.LastWriteTimeUtc > DateTime.UtcNow.AddDays(-30)) { lock (_lock) _none.Add(g.Id); continue; }
                if (file is not { Exists: true, Length: > 0 }) { lock (_lock) _fetching.Add(g.Id); Queue(g, true); continue; }
                BitmapSource picture;
                using (var f = file.OpenRead()) picture = Open(f, width == W ? 0 : width, 0);
                Put(g, picture, width);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or System.Runtime.InteropServices.COMException or OverflowException)
            {
                _log($"the box of {g.Title} can't be read: {e.Message}");
                lock (_lock) _none.Add(g.Id);
                if (Source(g) is { Own: null } s) try { File.Delete(s.File); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            }
            finally { lock (_lock) _reading.Remove(g.Id); }
        }
    }

    private void Put(Game g, BitmapSource picture, int width)
    {
        lock (_lock)
        {
            if (width != _width) { Monitor.PulseAll(_lock); return; }
            if (_ready.TryAdd(g.Id, (picture, ++_clock))) _bytes += Size(picture);
            if (_bytes > Most)
                foreach (var old in _ready.OrderBy(r => r.Value.Used).Select(r => r.Key).ToList())
                {
                    if (_bytes < Most * 3 / 4) break;
                    if (Near(old) || !_ready.Remove(old, out var gone)) continue;
                    _bytes -= Size(gone.Picture);
                }
        }
        Ready?.Invoke(g, picture);
    }
    private static long Size(BitmapSource b) => (long)b.PixelWidth * b.PixelHeight * 4;

    /// <summary>Where the box of a game comes from, and the file it is kept in. Null when it has none.</summary>
    private (string? Own, List<string> Urls, string File, string None)? Source(Game g)
    {
        string Name(string from) => Path.Combine(_folder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(from)), 0, 12) + ".jpg");
        foreach (var e in Art.Endings)
            if (new FileInfo(Path.ChangeExtension(g.Path, e)) is { Exists: true } f) return (f.FullName, [], Name($"{f.FullName}|{f.Length}|{f.LastWriteTimeUtc.Ticks}"), "");
        // Which places were asked in vain is written down with them, so that a new one is asked as well.
        return _settings.Covers && Art.Boxes(g) is { Count: > 0 } urls ? (null, urls, Name(urls[0]), Name("none|" + string.Join('|', urls))) : null;
    }

    /// <summary>Covers were turned on or off.</summary>
    public void Again() { lock (_lock) { _none.Clear(); _ready.Clear(); _missing.Clear(); _queued.Clear(); _fetching.Clear(); _bytes = 0; Monitor.PulseAll(_lock); } }

    // ---- From the server or the internet ----

    private void Queue(Game g, bool first)
    {
        lock (_lock)
        {
            if (!_queued.Add(g.Id)) { if (!first || !_missing.Remove(g)) return; }
            if (first) _missing.AddFirst(g); else _missing.AddLast(g);
            if (_fetches >= 6) return;
            _fetches++;
        }
        _ = Task.Run(Fetch);
    }

    private async Task Fetch()
    {
        while (true)
        {
            Game g;
            lock (_lock)
            {
                if (_missing.First is not { } next || _end.IsCancellationRequested) { _fetches--; return; }
                g = next.Value;
                _missing.RemoveFirst();
            }
            var there = false;
            try
            {
                while (_wait()) await Task.Delay(1000, _end.Token);
                if (Source(g) is { Own: null } s)
                {
                    Exception? away = null;
                    foreach (var url in s.Urls)
                        try
                        {
                            if (await _shelf.Get(url).WaitAsync(_end.Token) is not { } picture) continue;
                            Keep(picture, s.File);
                            there = true;
                            break;
                        }
                        catch (Exception e) when (!_end.IsCancellationRequested && e is HttpRequestException or IOException or OperationCanceledException or NotSupportedException or FileFormatException) { away = e; }
                    if (!there && away is not null) throw away;
                    if (!there) await File.WriteAllBytesAsync(s.None, []);
                    _failed = 0;
                }
            }
            catch (OperationCanceledException) when (_end.IsCancellationRequested) { }
            catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException or NotSupportedException or FileFormatException or ArgumentException or System.Runtime.InteropServices.COMException)
            {
                // Without a connection there is no use in trying hundreds, nor in writing each one down.
                if (Interlocked.Increment(ref _failed) == 1) _log($"the box of {g.Title} can't be fetched: {e.Message}");
                if (_failed > 12) lock (_lock) { foreach (var m in _missing) { _fetching.Remove(m.Id); _none.Add(m.Id); } _missing.Clear(); _queued.Clear(); }
                Later();
            }
            // One that could not be fetched is tried again in a while.
            lock (_lock) { _fetching.Remove(g.Id); _queued.Remove(g.Id); if (!there) _none.Add(g.Id); Monitor.PulseAll(_lock); }
        }
    }

    /// <summary>What is near and could not be had is asked for again after a pause.</summary>
    private void Later()
    {
        if (Interlocked.Exchange(ref _later, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            try { await Task.Delay(Pause, _end.Token); }
            catch (OperationCanceledException) { return; }
            Volatile.Write(ref _later, 0);
            Opened();
            lock (_lock) Monitor.PulseAll(_lock);
        });
    }
    private int _later;
    internal int Pause { get; set; } = 30_000;

    /// <summary>The list was opened: what failed before may work now.</summary>
    public void Opened() { lock (_lock) _none.Clear(); _failed = 0; }

    // ---- Pictures ----

    private static void Keep(byte[] picture, string file)
    {
        var e = new JpegBitmapEncoder { QualityLevel = 92, Frames = { BitmapFrame.Create(Card(picture)) } };
        var to = $"{file}.{Environment.CurrentManagedThreadId}";
        using (var f = File.Create(to)) e.Save(f);
        try { File.Move(to, file, true); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException && File.Exists(file)) { File.Delete(to); } // Two games can have the same box.
    }

    [ThreadStatic] private static byte[]? _room; // Large pieces of memory again and again would make everything pause to be cleaned up.

    internal static BitmapSource Open(Stream from, int width, int height)
    {
        var b = new BitmapImage();
        b.BeginInit();
        (b.CacheOption, b.CreateOptions, b.DecodePixelWidth, b.DecodePixelHeight, b.StreamSource) = (BitmapCacheOption.OnLoad, BitmapCreateOptions.IgnoreColorProfile, width, height, from);
        b.EndInit();
        // As the graphics card wants it, so that nothing is left to do when it is first drawn.
        var (w, h) = (b.PixelWidth, b.PixelHeight);
        if (_room is null || _room.Length < w * h * 4) _room = new byte[w * h * 4];
        BitmapSource plain = b.Format == PixelFormats.Bgr32 ? b : new FormatConvertedBitmap(b, PixelFormats.Bgr32, null, 0);
        plain.CopyPixels(_room, w * 4, 0);
        var ready = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, _room, w * 4);
        ready.Freeze();
        return ready;
    }
    private static BitmapSource Open(byte[] data, int width, int height) => Open(new MemoryStream(data, false), width, height);

    private static byte[] Bytes(BitmapSource b)
    {
        var bytes = new byte[b.PixelWidth * b.PixelHeight * 4];
        (b.Format == PixelFormats.Bgr32 ? b : new FormatConvertedBitmap(b, PixelFormats.Bgr32, null, 0)).CopyPixels(bytes, b.PixelWidth * 4, 0);
        return bytes;
    }

    /// <summary>The box as it is, on its own colours: American ones lie, Japanese and European ones may stand.</summary>
    internal static BitmapSource Card(byte[] data)
    {
        var whole = BitmapFrame.Create(new MemoryStream(data, false), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
        double shape = (double)whole.PixelWidth / whole.PixelHeight, card = (double)W / H;
        if (Math.Abs(shape - card) <= 0.12) return Open(data, W, H);
        var (w, h) = shape > card ? (W, Math.Max(1, (int)Math.Round(W / shape))) : (Math.Max(1, (int)Math.Round(H * shape)), H);
        var (picture, mist) = (Bytes(Open(data, w, h)), Bytes(Open(data, Art.MistW, Art.MistH)));
        var all = new byte[W * H * 4];
        for (var y = 0; y < H; y++)
        {
            var v = Math.Clamp((y + 0.5) * Art.MistH / H - 0.5, 0, Art.MistH - 1);
            int y0 = (int)v, y1 = Math.Min(y0 + 1, Art.MistH - 1);
            for (var x = 0; x < W; x++)
            {
                var u = Math.Clamp((x + 0.5) * Art.MistW / W - 0.5, 0, Art.MistW - 1);
                int x0 = (int)u, x1 = Math.Min(x0 + 1, Art.MistW - 1);
                for (var c = 0; c < 3; c++)
                {
                    double At(int px, int py) => mist[(py * Art.MistW + px) * 4 + c];
                    var top = At(x0, y0) + (At(x1, y0) - At(x0, y0)) * (u - x0);
                    var low = At(x0, y1) + (At(x1, y1) - At(x0, y1)) * (u - x0);
                    all[(y * W + x) * 4 + c] = (byte)((top + (low - top) * (v - y0)) * 0.65);
                }
            }
        }
        var (left, above) = ((W - w) / 2, (H - h) / 2);
        for (var y = 0; y < h; y++) Buffer.BlockCopy(picture, y * w * 4, all, ((y + above) * W + left) * 4, w * 4);
        var b = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgr32, null, all, W * 4);
        b.Freeze();
        return b;
    }

    public void Dispose()
    {
        _end.Cancel();
        lock (_lock) Monitor.PulseAll(_lock);
    }
}

/// <summary>A number that follows another one as a weight on a spring would: it never jumps, and never starts or stops at once.</summary>
internal sealed class Follow(double soft = 0.085)
{
    private double _speed;
    public double Now { get; private set; }
    public double To { get; set; }
    public bool Rests => Now == To && _speed == 0;
    public void Jump(double to) => (Now, To, _speed) = (to, to, 0);
    /// <summary>Puts it somewhere on its way, for a way that is too long to be seen.</summary>
    public void From(double now) => Now = now;

    public void Step(double seconds)
    {
        // The exact answer for a spring that just doesn't swing, so that it is the same at every frame rate.
        var (w, off) = (1 / soft, Now - To);
        var (k, fall) = (_speed + w * off, Math.Exp(-w * seconds));
        Now = To + (off + k * seconds) * fall;
        _speed = (_speed - w * k * seconds) * fall;
        if (Math.Abs(Now - To) < 0.05 && Math.Abs(_speed) < 2) Jump(To);
    }
}
