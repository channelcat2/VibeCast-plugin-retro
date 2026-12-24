using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>
/// The boxes, labels, prints and other pictures of games, as they came. Each is looked for on this PC first, then on the VibeCast server, and only then on
/// the internet. What came from there is kept here and brought to the server, so that no other PC has to fetch it again. For the games on the server it
/// also sees to it that their boxes, labels and manuals are there. A picture is known by the address it is from, which is the same everywhere. Manuals lie
/// in a folder of their own, see <see cref="Papers"/>, and go to the server and come from it the same way.
/// </summary>
internal sealed class ArtShelf : IDisposable
{
    /// <summary>What the server has. The same as SharedArt of VibeCast, which older ones don't know yet.</summary>
    internal sealed record Index(string Rev, List<string> Keys, bool Add, bool Manuals = false);

    private const long Spare = 5L << 30;
    /// <summary>How much of the disk pictures may take: a tenth of what is free. 3,500 games with all sides of their boxes and their labels come to an estimated 10 GB, and with too little room the oldest ones would be thrown out and fetched again and again.</summary>
    internal static long Most(long free) => Math.Clamp(free / 10, 4L << 30, 24L << 30);
    private const int Largest = 40 << 20, LargestManual = 300 << 20, Fresh = 120_000, Old = 600_000, Round = 300_000;
    private readonly IServer _server;
    private readonly string _folder;
    private readonly Func<bool> _on, _busy;
    private readonly Action<string> _log;
    private readonly Func<string, Task<byte[]?>> _web;
    private readonly ConcurrentDictionary<string, Lazy<Task<byte[]?>>> _coming = [];
    private readonly CancellationTokenSource _end = new();
    private readonly SemaphoreSlim _asking = new(1), _wake = new(0);
    private readonly ConcurrentQueue<string> _first = new();
    private readonly ConcurrentDictionary<string, string> _papers = [];
    private readonly HashSet<string> _skip = [];
    private readonly object _lock = new();
    private HashSet<string> _there = [];
    private string? _of, _rev;
    private long? _asked;
    private long _away;
    private bool _knows, _may, _manuals, _online;

    /// <summary>The games of the server, whose boxes, labels and manuals belong there too.</summary>
    public Func<IEnumerable<Game>> Games { get; set; } = () => [];
    /// <summary>Between two that nobody waits for, in milliseconds. The sites belong to others.</summary>
    internal int Gap { get; set; } = 1500;
    /// <summary>The same between two manuals, which are much larger.</summary>
    internal int Pause { get; set; } = 20_000;
    /// <summary>The same between two scans of the Internet Archive.</summary>
    internal int Space { get; set; } = 10_000;
    /// <summary>Nothing runs that a large download could disturb. Asked on any thread.</summary>
    public Func<bool> Quiet { get; set; } = () => true;
    /// <summary>How long nobody has pressed anything. Asked on any thread.</summary>
    public Func<TimeSpan> Idle { get; set; } = () => TimeSpan.MaxValue;
    /// <summary>So long nobody presses anything before a large download begins.</summary>
    private static readonly TimeSpan Settled = TimeSpan.FromSeconds(5);
    /// <summary>How often it looks whether it may go on, in milliseconds.</summary>
    internal int Look { get; set; } = 1000;
    /// <summary>Gets the manual of a game for the server: null when there is none, and an <see cref="IOException"/> when it can't be had now.</summary>
    public Func<Game, CancellationToken, Task<(Stream All, bool Far)?>>? Manual { get; set; }

    /// <param name="on">Pictures are wanted at all.</param>
    /// <param name="busy">Something plays that must not be disturbed. Asked on any thread.</param>
    /// <param name="web">Fetches one from the internet. Null when there is none.</param>
    public ArtShelf(IServer server, string data, Func<bool> on, Func<bool> busy, Action<string> log, Func<string, Task<byte[]?>> web)
    {
        (_server, _folder, _on, _busy, _log, _web, _online) = (server, Path.Combine(data, "art"), on, busy, log, web, server.Online);
        server.Changed += OnServer;
    }

    public static string Key(string address) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(address)), 0, 16);
    private string Place(string key) => Path.Combine(_folder, key);

    /// <summary>The box of a game, the label of its cartridge or the print of its disc, and all sides of its box but those of <see cref="Slow"/>.</summary>
    public static List<string> Of(Game g) => [.. new[] { Papers.Cover(g), Room.Stickers.Address(g) }.OfType<string>().Concat(Parts(g).Where(p => !p.Slow).Select(p => p.Address)).Where(a => !Papers.IsMade(a)).Distinct()];

    /// <summary>The scans of unfolded boxes with its narrow sides. They are large and come from the Internet Archive, so they wait until everything else is there.</summary>
    public static List<string> Slow(Game g) => [.. Parts(g).Where(p => p.Slow).Select(p => p.Address).Distinct()];
    private static IEnumerable<Cut> Parts(Game g) => Enum.GetValues<BoxSide>().Select(s => Papers.Part(g, s)).OfType<Cut>();

    /// <summary>It lies here, so nothing has to be done for it.</summary>
    public bool Here(string address) => Papers.IsMade(address) || File.Exists(Place(Key(address)));
    /// <summary>It need not come over the internet, and nobody has to be spared.</summary>
    public bool Close(string address) => Here(address) || _knows && _server.Online && There(Key(address));

    private void OnServer()
    {
        var was = _online;
        _online = _server.Online;
        // It may be a newer version now.
        if (_online && !was) { _asked = null; Volatile.Write(ref _away, 0); Wake(); }
    }

    /// <summary>There may be something to do.</summary>
    public void Wake() { if (_wake.CurrentCount == 0) _wake.Release(); }

    // ---- One picture ----

    /// <summary>A picture as it came. Null when there is none. Throws what a connection throws when it can't be had now.</summary>
    public Task<byte[]?> Get(string address)
    {
        // Whoever wants the same one at the same time gets the same one.
        var mine = new Lazy<Task<byte[]?>>(() => Task.Run(() => Find(address)));
        var one = _coming.GetOrAdd(address, mine);
        var task = one.Value;
        if (one == mine) _ = task.ContinueWith(_ => _coming.TryRemove(new(address, mine)), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return task;
    }

    private async Task<byte[]?> Find(string address)
    {
        if (Papers.IsMade(address)) return Papers.ReadMade(address);
        var key = Key(address);
        if (Papers.Used(Place(key)))
            try { return await File.ReadAllBytesAsync(Place(key)).ConfigureAwait(false); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (await FromServer(key).ConfigureAwait(false) is { } theirs) return theirs;
        if (await _web(address).ConfigureAwait(false) is not { } bytes) return null;
        if (IsPicture(bytes)) { Keep(key, bytes); Wake(); }
        return bytes;
    }

    private async Task<byte[]?> FromServer(string key)
    {
        if (!await Ready(Fresh).ConfigureAwait(false) || !There(key)) return null;
        try
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
            wait.CancelAfter(TimeSpan.FromSeconds(60));
            await using var from = await _server.Read("v1/art/" + key, 0, null, wait.Token).ConfigureAwait(false);
            var all = new MemoryStream();
            var some = new byte[1 << 16];
            for (int n; (n = await from.ReadAsync(some, wait.Token).ConfigureAwait(false)) > 0;)
            {
                all.Write(some, 0, n);
                if (all.Length > Largest) return null;
            }
            var bytes = all.ToArray();
            if (IsPicture(bytes)) { Keep(key, bytes); return bytes; }
            _log($"a picture on the server can't be read, so it comes from the internet: {key}");
        }
        catch (ServerRefused e) when (e.Status == HttpStatusCode.NotFound) { lock (_lock) _there.Remove(key); }
        catch (Exception e) when (Shared.IsTrouble(e)) { if (!_end.IsCancellationRequested) Trouble(e); }
        return null;
    }

    /// <summary>A manual from the server, as this file. False when it has none, or does not answer.</summary>
    public async Task<bool> Paper(string address, string file, CancellationToken stop)
    {
        var key = Key(address);
        if (!await Ready(Fresh).ConfigureAwait(false) || !There(key)) return false;
        var to = $"{file}.{Environment.CurrentManagedThreadId}.part";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await using (var from = await _server.Read("v1/art/" + key, 0, null, stop).ConfigureAwait(false))
            await using (var f = File.Create(to))
            {
                var some = new byte[1 << 16];
                while (true)
                {
                    using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop, _end.Token);
                    patience.CancelAfter(TimeSpan.FromSeconds(30));
                    var n = await from.ReadAsync(some, patience.Token).ConfigureAwait(false);
                    if (n == 0) break;
                    await f.WriteAsync(some.AsMemory(0, n), stop).ConfigureAwait(false);
                    if (f.Length > LargestManual) return false;
                }
                var start = new byte[1024];
                f.Position = 0;
                var many = await f.ReadAtLeastAsync(start, start.Length, false, stop).ConfigureAwait(false);
                if (!Papers.IsManual(start.AsSpan(0, many))) { _log($"a manual on the server can't be read: {key}"); return false; }
            }
            File.Move(to, file, true);
            return true;
        }
        catch (ServerRefused e) when (e.Status == HttpStatusCode.NotFound) { lock (_lock) _there.Remove(key); }
        catch (Exception e) when (!stop.IsCancellationRequested && Shared.IsTrouble(e)) { if (!_end.IsCancellationRequested) Trouble(e); }
        catch (UnauthorizedAccessException e) { _log($"a manual can't be kept: {e.Message}"); }
        finally { try { File.Delete(to); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
        return false;
    }

    /// <summary>The manual of a game lies here, and the server may want it.</summary>
    public void Have(string address, string file) { if (_papers.TryAdd(address, file)) Wake(); }

    /// <summary>A disk that is almost full is left alone.</summary>
    private void Keep(string key, byte[] bytes)
    {
        try { if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(_folder))!).AvailableFreeSpace is > Spare and var free) Papers.Keep(Place(key), bytes, Most(free)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
    }

    /// <summary>It is one from its first point to its last.</summary>
    private static bool IsPicture(byte[] bytes)
    {
        try
        {
            if (bytes.Length > Largest) return false;
            var b = BitmapFrame.Create(new MemoryStream(bytes, false), BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            // A strip at a time. All of a large scan would be a hundred megabytes that .NET doesn't know of, and gives back late.
            var line = (b.PixelWidth * b.Format.BitsPerPixel + 7) / 8;
            const int lines = 64;
            var some = System.Buffers.ArrayPool<byte>.Shared.Rent(line * lines);
            try { for (var y = 0; y < b.PixelHeight; y += lines) b.CopyPixels(new System.Windows.Int32Rect(0, y, b.PixelWidth, Math.Min(lines, b.PixelHeight - y)), some, line, 0); }
            finally { System.Buffers.ArrayPool<byte>.Shared.Return(some); }
            return b.PixelWidth > 0;
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or ArgumentException or IOException or OverflowException or System.Runtime.InteropServices.COMException) { return false; }
    }

    /// <summary>One that was kept elsewhere before.</summary>
    public void Adopt(string address, string file)
    {
        try { if (File.Exists(file)) { Directory.CreateDirectory(_folder); File.Move(file, Place(Key(address)), true); } }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // ---- What the server has ----

    private bool There(string key) { lock (_lock) return _there.Contains(key); }

    private void Trouble(Exception e)
    {
        // Every picture would wait for a server that hangs.
        if (Environment.TickCount64 >= Interlocked.Exchange(ref _away, Environment.TickCount64 + 30_000)) _log($"the server can't be asked for pictures: {e.Message}");
    }

    /// <summary>Whether the server keeps pictures and answers. What is known about it is not older than this.</summary>
    private async Task<bool> Ready(int age)
    {
        if (!_server.Online || _server.Id is not { } id) return false;
        await _asking.WaitAsync(_end.Token).ConfigureAwait(false);
        try
        {
            if (id != _of) { lock (_lock) { _there = []; _skip.Clear(); } (_of, _rev, _asked, _knows, _may, _manuals) = (id, null, null, false, false, false); }
            if (Environment.TickCount64 < Volatile.Read(ref _away)) return false;
            if (_asked is { } at && Environment.TickCount64 - at < (_knows ? age : Old)) return _knows;
            try
            {
                var now = await _server.Ask<Index>(HttpMethod.Get, "v1/art?have=" + _rev, null, _end.Token).ConfigureAwait(false);
                if (now?.Keys is null) return _knows = false;
                if (now.Rev != _rev) lock (_lock) _there = [.. now.Keys];
                (_rev, _may, _manuals, _knows) = (now.Rev, now.Add, now.Manuals, true);
            }
            catch (ServerRefused e) when (e.Status == HttpStatusCode.NotFound) { _knows = false; } // It is an older version.
            catch (Exception e) when (Shared.IsTrouble(e)) { if (!_end.IsCancellationRequested) Trouble(e); return false; }
            _asked = Environment.TickCount64;
            return _knows;
        }
        finally { _asking.Release(); }
    }

    /// <summary>How many of the boxes, labels and manuals of its games the server has. Null when that is not known.</summary>
    public (int There, int All)? Count()
    {
        if (!_knows || !_server.Online) return null;
        var games = Games().ToList();
        var all = games.SelectMany(g => Of(g).Concat(Slow(g))).Concat(_manuals ? games.Select(Papers.Address).OfType<string>() : []).Select(Key).ToHashSet();
        lock (_lock) return (all.Count(_there.Contains), all.Count);
    }

    // ---- To the server ----

    /// <summary>Works from now on, whenever there is something to do.</summary>
    public void Start() => _ = Task.Run(async () =>
    {
        try
        {
            await Task.Delay(10_000, _end.Token).ConfigureAwait(false);
            while (true)
            {
                try { await Fill().ConfigureAwait(false); }
                catch (Exception e) when (e is not OperationCanceledException) { _log($"the pictures for the server had to stop: {e.Message}"); }
                await _wake.WaitAsync(Round, _end.Token).ConfigureAwait(false);
                await Task.Delay(2000, _end.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
    });

    /// <summary>These belong to a game that was just copied there, and go before all others.</summary>
    public void Bring(IEnumerable<string> addresses)
    {
        foreach (var a in addresses) _first.Enqueue(a);
        Wake();
    }

    /// <summary>Brings the server what it lacks: what lies here, and the boxes, labels and manuals of its games, which may have to be fetched for it.</summary>
    internal async Task Fill()
    {
        if (!_on() || !await Ready(Fresh).ConfigureAwait(false) || !_may) return;
        _full = false;
        await FillPictures().ConfigureAwait(false);
        if (_manuals) await FillManuals().ConfigureAwait(false);
        // Not all of them at once, for new pictures and manuals go before them.
        if (!_full && await FillSlow(30).ConfigureAwait(false)) Wake();
    }

    /// <summary>One after the other, with pauses, so many of the scans that wait for everything else. True when there are more.</summary>
    private async Task<bool> FillSlow(int most)
    {
        bool Lacks(string address) { var key = Key(address); lock (_lock) return !_there.Contains(key) && !_skip.Contains(key); }
        var all = Games().SelectMany(Slow).Distinct().Where(Lacks).ToArray();
        Random.Shared.Shuffle(all);
        var sent = 0;
        foreach (var address in all.Take(most))
        {
            await Rested().ConfigureAwait(false);
            if (!_first.IsEmpty) return true;
            if (!_on() || !_server.Online) return false;
            if (!Lacks(address)) continue;
            byte[]? bytes;
            var far = !Here(address);
            // The archive wants to be left alone for now.
            try { bytes = await Get(address).ConfigureAwait(false); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or HttpRequestException or OperationCanceledException && !_end.IsCancellationRequested) { return false; }
            if (bytes is null || far && !Here(address) && !IsPicture(bytes)) lock (_lock) _skip.Add(Key(address));
            else if (!await Send(Key(address), bytes).ConfigureAwait(false)) return false;
            else sent++;
            if (far) await Task.Delay(Space, _end.Token).ConfigureAwait(false);
        }
        if (sent > 0) _log($"{sent} scans of unfolded boxes were brought to the server");
        return all.Length > most;
    }

    /// <summary>One after the other, with long pauses, those that lie here first. Pictures of a game that was just copied go before them.</summary>
    private async Task FillManuals()
    {
        bool Lacks(string address) { var key = Key(address); lock (_lock) return !_there.Contains(key) && !_skip.Contains(key); }
        var games = Games().Select(g => (Game: g, Address: Papers.Address(g))).Where(g => g.Address is not null && Lacks(g.Address)).DistinctBy(g => g.Address).ToArray();
        Random.Shared.Shuffle(games);
        var sent = 0;
        foreach (var (address, game) in _papers.Keys.Where(Lacks).Select(a => (a, (Game?)null)).Concat(games.Select(g => (g.Address!, (Game?)g.Game))).ToList())
        {
            await Rested().ConfigureAwait(false);
            if (!_first.IsEmpty) await FillPictures().ConfigureAwait(false);
            if (!_on() || !_server.Online) break;
            if (!Lacks(address)) continue;
            (Stream All, bool Far)? got = null;
            using var calm = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
            var watch = Watch(calm);
            try { got = _papers.TryGetValue(address, out var file) && File.Exists(file) ? (File.OpenRead(file), false) : game is null || Manual is null ? null : await Manual(game, calm.Token).ConfigureAwait(false); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (game is null) continue; break; } // The archive wants to be left alone for now.
            catch (OperationCanceledException) when (!_end.IsCancellationRequested) { continue; } // Something began. It comes in a later round.
            finally { await calm.CancelAsync().ConfigureAwait(false); await watch.ConfigureAwait(false); }
            if (got is not { } manual) { lock (_lock) _skip.Add(Key(address)); continue; }
            await using (manual.All)
            {
                if (manual.All.Length > LargestManual) { lock (_lock) _skip.Add(Key(address)); continue; }
                if (!await Send(Key(address), manual.All).ConfigureAwait(false)) break;
            }
            sent++;
            if (manual.Far) await Task.Delay(Pause, _end.Token).ConfigureAwait(false);
        }
        if (sent > 0) _log($"{sent} manuals were brought to the server");
    }

    /// <summary>Manuals and large scans wait for a moment when nothing runs that they could disturb, and nobody presses anything.</summary>
    private async Task Rested()
    {
        while (_busy() || !Quiet() || Idle() < Settled) await Task.Delay(Look, _end.Token).ConfigureAwait(false);
    }

    /// <summary>Ends a download once something begins that it could disturb. Somebody who only moves around on the home page is no reason.</summary>
    private async Task Watch(CancellationTokenSource calm)
    {
        try
        {
            while (!_busy() && Quiet()) await Task.Delay(Look, calm.Token).ConfigureAwait(false);
            await calm.CancelAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
    }

    private bool _full;
    /// <summary>Brings one there. False when there is no use in going on.</summary>
    private Task<bool> Send(string key, byte[] bytes) => Send(key, new MemoryStream(bytes, false));
    private async Task<bool> Send(string key, Stream all)
    {
        try
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
            wait.CancelAfter(TimeSpan.FromMinutes(3) + TimeSpan.FromSeconds(all.Length / 100_000));
            await _server.Write("v1/art/" + key, all, wait.Token).ConfigureAwait(false);
            lock (_lock) _there.Add(key);
        }
        catch (ServerRefused e) when (e.Status is HttpStatusCode.InsufficientStorage or HttpStatusCode.Forbidden or HttpStatusCode.NotFound) { _log($"the server takes no more: {e.Message}"); _full = true; return false; }
        catch (ServerRefused e) { _log($"the server does not take one: {e.Message}"); lock (_lock) _skip.Add(key); }
        catch (Exception e) when (Shared.IsTrouble(e) && !_end.IsCancellationRequested) { Trouble(e); return false; }
        return true;
    }

    private async Task FillPictures()
    {
        var games = Games().SelectMany(Of).Distinct().Where(a => !There(Key(a))).ToArray();
        // Several PCs may do this at once, so each has an order of its own.
        Random.Shared.Shuffle(games);
        var here = Directory.Exists(_folder) ? Directory.EnumerateFiles(_folder).Select(Path.GetFileName).Where(k => k!.Length == 32 && !There(k)).ToList() : [];
        var rest = new Queue<(string Key, string? Address)>([.. here.Select(k => (k!, (string?)null)), .. games.Select(a => (Key(a), (string?)a))]);
        var (sent, failed) = (0, 0);
        while (failed < 5)
        {
            var (key, address) = _first.TryDequeue(out var now) ? (Key(now), now) : rest.TryDequeue(out var next) ? next : default;
            if (key is null) break;
            lock (_lock) if (_there.Contains(key) || _skip.Contains(key)) continue;
            while (_busy()) await Task.Delay(1000, _end.Token).ConfigureAwait(false);
            if (!_on() || !_server.Online) break;
            byte[]? bytes;
            var far = !File.Exists(Place(key));
            try { bytes = !far ? await File.ReadAllBytesAsync(Place(key), _end.Token).ConfigureAwait(false) : address is null ? null : await Get(address).ConfigureAwait(false); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or HttpRequestException or OperationCanceledException && !_end.IsCancellationRequested) { failed++; continue; }
            // Not to be had, or nothing that can be shown.
            if (bytes is null || far && !File.Exists(Place(key)) && !IsPicture(bytes)) { lock (_lock) _skip.Add(key); if (far && address is not null) await Task.Delay(Gap, _end.Token).ConfigureAwait(false); continue; }
            if (!await Send(key, bytes).ConfigureAwait(false)) break;
            if (There(key)) (sent, failed) = (sent + 1, 0);
            if (far) await Task.Delay(Gap, _end.Token).ConfigureAwait(false);
        }
        if (sent > 0) _log($"{sent} pictures of games were brought to the server");
    }

    public void Dispose()
    {
        _server.Changed -= OnServer;
        _end.Cancel();
    }
}

/// <summary>Where pictures come from on the internet: the collection of libretro, the LaunchBox Games Database with its two addresses, and the Internet Archive.</summary>
internal sealed class ArtSites(Action<string> log, HttpClient? client = null, Archive? archive = null)
{
    private readonly Archive _archive = archive ?? new(client);
    private readonly HttpClient Client = client ?? Usual;
    private static readonly HttpClient Usual = new() { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 40 << 20 };
    private readonly SemaphoreSlim _three = new(3), _six = new(6);
    private long _rest;
    private int _refused, _came;
    private bool _second;

    public async Task<byte[]?> Fetch(string url)
    {
        if (url.StartsWith(Archive.Host, StringComparison.Ordinal)) return await _archive.Picture(url, log).ConfigureAwait(false);
        if (Room.Stickers.Other(url) != url) return await Scan(url).ConfigureAwait(false);
        await _six.WaitAsync().ConfigureAwait(false);
        try
        {
            using var answer = await Client.GetAsync(url).ConfigureAwait(false);
            if (answer.StatusCode == HttpStatusCode.NotFound) return null;
            answer.EnsureSuccessStatusCode();
            return await answer.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        }
        finally { _six.Release(); }
    }

    private static bool Gone(Exception e) => e is HttpRequestException { StatusCode: HttpStatusCode.NotFound or HttpStatusCode.Gone };

    private async Task<byte[]?> Scan(string url)
    {
        await _three.WaitAsync().ConfigureAwait(false);
        try
        {
            // While the site is away it is left alone, and asked again after longer and longer pauses.
            if (Environment.TickCount64 < Volatile.Read(ref _rest)) throw new IOException("the site with the scans is left alone for a while");
            byte[] bytes;
            try
            {
                // The one that answered last comes first.
                var (first, second) = Volatile.Read(ref _second) ? (Room.Stickers.Other(url), url) : (url, Room.Stickers.Other(url));
                try { bytes = await Client.GetByteArrayAsync(first).ConfigureAwait(false); }
                catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
                {
                    try { bytes = await Client.GetByteArrayAsync(second).ConfigureAwait(false); }
                    // One of them does not have it and the other does not answer, so it may still be there. All the others can go on.
                    catch (HttpRequestException x) when (x.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone && !Gone(e)) { throw new IOException($"{new Uri(second).Host} does not have it, and {new Uri(first).Host} does not answer", e); }
                    catch (Exception x) when (x is HttpRequestException or OperationCanceledException && Gone(e) && !Gone(x)) { throw new IOException($"{new Uri(first).Host} does not have it, and {new Uri(second).Host} does not answer", x); }
                    if (e is not HttpRequestException { StatusCode: HttpStatusCode.NotFound }) { var other = second != url; if (other != _second) log($"scans now come from {new Uri(second).Host}: {e.Message}"); Volatile.Write(ref _second, other); }
                }
            }
            catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                log($"a scan is not there any more: {url}");
                return null;
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
            {
                var pause = 30 << Math.Min(_refused++, 5);
                Volatile.Write(ref _rest, Environment.TickCount64 + pause * 1000L);
                log($"a scan did not come: {((e as HttpRequestException)?.StatusCode is { } s ? $"{(int)s} {s}" : e.Message)}. Asking again in {pause} s");
                throw new IOException(e.Message, e);
            }
            if (_refused > 0 || _came == 0) log("scans of cartridges and discs are coming");
            (_refused, _came) = (0, _came + 1);
            return bytes;
        }
        finally { _three.Release(); }
    }
}
