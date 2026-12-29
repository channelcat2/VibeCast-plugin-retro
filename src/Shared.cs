using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>
/// The games of the VibeCast server. They are in the list like one's own, and a file is only fetched when somebody plays it or wants it
/// here. Every game has its place in a folder of this plugin from the start, so that all else works with it as with any file.
/// </summary>
internal sealed partial class Shared : IDisposable
{
    private readonly IServer _server;
    private readonly RetroSettings _settings;
    private readonly Library _library;
    private readonly string _folder;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _end = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _busy = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, SharedFile> _files = new(StringComparer.OrdinalIgnoreCase); // By the place on this PC.
    private string? _rev, _of;
    private (string?, bool, bool) _was;
    private bool _syncing, _again;
    private CancellationTokenSource? _work;

    /// <summary>What it does with many files right now, such as "Downloading 12 of 80". Null when nothing.</summary>
    public string? Working { get; private set; }
    /// <summary>Why that ended before it was done.</summary>
    public string? Problem { get; private set; }
    /// <summary>On the interface thread.</summary>
    public event Action? Changed;
    /// <summary>Pictures that lie beside the games on the server have come.</summary>
    public event Action? Pictures;

    public Shared(IServer server, RetroSettings settings, Library library, string data, Action<string> log)
    {
        (_server, _settings, _library, _folder, _log) = (server, settings, library, Path.Combine(data, "server"), log);
        library.Shared = this;
        server.Changed += OnServer;
        server.Heard += OnHeard;
        DiscFile.Elsewhere = Open;
        Copy = new(server, settings, data, log, Look);
        OnServer();
    }

    public bool Joined => _server.Joined;
    public string Title => _server.Title;
    /// <summary>Its games are wanted here.</summary>
    public bool On => _server.Joined && _settings.Shared && Allowed;
    public const string Permission = "library";
    /// <summary>
    /// The groups of whoever is here allow the server's games. That is remembered, so that they don't show again whenever the server is away. What was
    /// downloaded stays on the disk for those who are allowed.
    /// </summary>
    public bool Allowed
    {
        get
        {
            if (Root is not { } root) return true;
            if (!_server.Online || _server.Me is null) return !File.Exists(root + Closed);
            var may = _server.Can("retro." + Permission);
            try { if (may) File.Delete(root + Closed); else if (!File.Exists(root + Closed)) { Directory.CreateDirectory(_folder); File.WriteAllText(root + Closed, ""); } }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return may;
        }
    }
    private const string Closed = ".closed";
    private string? Root => _server.Id is { } id ? Path.Combine(_folder, id) : null;

    // ---- What the server has ----

    private void OnServer()
    {
        var now = (_server.Id, _server.Online, Allowed);
        if (now == _was) return;
        _was = now;
        _ = Sync();
    }

    private void OnHeard(Live m) { if (m.Kind == "games") _ = Sync(); }

    /// <summary>Asks what has changed. Without an answer it stays with what it knew last.</summary>
    public Task Sync()
    {
        _again = true;
        return _syncing ? _sync : _sync = Follow();
    }
    private Task _sync = Task.CompletedTask;

    private async Task Follow()
    {
        _syncing = true;
        try
        {
            do
            {
                _again = false;
                var (root, before) = (Root, _rev + _of);
                if (!On || root is null) { (_files, _rev, _of) = (new(StringComparer.OrdinalIgnoreCase), null, null); }
                else
                {
                    if (_of != root && await Task.Run(() => Remembered(root)) is { } index) Take(index, root);
                    if (_server.Online)
                        try
                        {
                            var news = await _server.Ask<SharedIndex>(HttpMethod.Get, $"v1/games?have={(_of == root ? _rev : null)}", null, _end.Token);
                            if (Root == root && (_of != root || news.Rev != _rev))
                            {
                                Take(news, root);
                                await Task.Run(() => { Remember(news, root); Tidy(root); });
                                _ = Beside();
                            }
                        }
                        catch (Exception e) when (IsTrouble(e)) { _log($"the games of the server can't be asked for: {e.Message}"); }
                }
                if (_rev + _of != before) await _library.Look(_settings.Folder);
            } while (_again && !_end.IsCancellationRequested);
        }
        finally { _syncing = false; }
        Changed?.Invoke();
    }

    private void Take(SharedIndex index, string root)
    {
        var all = new Dictionary<string, SharedFile>(StringComparer.OrdinalIgnoreCase);
        // The names come from another computer, so none may lead out of the folder.
        foreach (var f in index.Files) if (Place(root, f.Path) is { } place) all.TryAdd(place, f);
        (_files, _rev, _of) = (all, index.Rev, root);
    }

    internal static string? Place(string root, string path)
    {
        try { return path.IndexOfAny([':', '*', '?', '"', '<', '>', '|']) < 0 && Path.GetFullPath(Path.Combine(root, path.Replace('/', '\\'))) is var p && p.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase) ? p : null; }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException) { return null; }
    }

    private static SharedIndex? Remembered(string root)
    {
        try { return JsonSerializer.Deserialize<SharedIndex>(File.ReadAllText(root + ".json")); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private void Remember(SharedIndex index, string root)
    {
        try { Directory.CreateDirectory(_folder); File.WriteAllText(root + ".json", JsonSerializer.Serialize(index)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log($"the list of the server's games can't be written: {e.Message}"); }
    }

    /// <summary>What the server took away or replaced goes here too. Saves are elsewhere and stay.</summary>
    private void Tidy(string root)
    {
        if (!Directory.Exists(root)) return;
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToList())
            if (!file.EndsWith(".part", StringComparison.Ordinal) && !(_files.TryGetValue(file, out var f) && Has(file, f))) Delete(file);
    }

    /// <summary>Before a file of the server goes from this PC. On any thread.</summary>
    public Action<string>? Leaving { get; set; }

    private void Delete(string file)
    {
        try { Leaving?.Invoke(file); }
        catch (Exception e) when (IsTrouble(e)) { _log($"{Path.GetFileName(file)} is still unpacked: {e.Message}"); }
        try { File.Delete(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log($"{Path.GetFileName(file)} can't be removed: {e.Message}"); }
    }

    /// <summary>All games there, for the list. Discs that are new are looked at from afar, which takes a few small pieces of each.</summary>
    public IEnumerable<(string Path, Library.Known Known)> Games(IReadOnlyDictionary<string, Library.Known> known)
    {
        var files = _files;
        var listed = files.Where(f => IsList(f.Key)).SelectMany(f => DiscFile.Listed(f.Key)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, f) in files)
        {
            if (listed.Contains(path) || IsFolder(path) || f.Path.StartsWith(SystemFolder + "/", StringComparison.OrdinalIgnoreCase)) continue;
            Library.Known? k = null;
            if (Arcade.IsDisk(path) || path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && Arcade.Is(path, [.. (f.Roms ?? []).Select(r => Path.GetFileName(r.Name ?? ""))]))
            {
                if (Packed.Is(path)) k = Arcade.Kept(path, f.Size);
            }
            else if (GameSystem.OfFile(path)?.Discs == true)
            {
                if (known.TryGetValue(path, out var was) && was.Size == f.Size && was.Time == f.Time && !was.Old) k = was;
                else if (f.Size <= GameSystem.Room(path))
                    try { k = Library.Disc(path, f.Size); }
                    catch (Exception e) when (IsTrouble(e) || e is InvalidDataException or NotSupportedException) { _log($"{f.Path} on the server can't be looked at: {e.Message}"); }
            }
            else if (f.Roms?.FirstOrDefault(r => GameSystem.OfFile(r.Name ?? path) is { Discs: false } s && r.Length <= s.Largest && (r.Sega || !(r.Name ?? path).EndsWith(".bin", StringComparison.OrdinalIgnoreCase))) is { } rom)
            {
                var name = rom.Name ?? path;
                k = new(0, 0, Library.Sum(name, rom.Crc, rom.Bare), rom.Name, rom.Length);
            }
            // The server only knows cartridges in there. Discs are looked for from here.
            else if (Packed.Is(path) && f.Size <= Packed.Largest)
            {
                if (known.TryGetValue(path, out var was) && was.Size == f.Size && was.Time == f.Time && was.Packs is not null && !was.Old) k = was;
                else
                    try { k = Library.Archive(path); }
                    catch (Exception e) when (IsTrouble(e) || e is InvalidDataException or NotSupportedException) { _log($"{f.Path} on the server can't be looked at: {e.Message}"); }
            }
            if (k is not null) yield return (path, k.Dated(f.Size, f.Time));
        }
    }

    /// <summary>A game of the PlayStation 3, Xbox 360 or Wii U that is a folder of many files, or a download that has a folder beside it. Those stay where they are, only .iso and .zar files are shared.</summary>
    internal static bool IsFolder(string path) => DiscFile.Stands(path) || DiscFile.Ending(path) == DiscFile.Download || WiiU.IsFolder(path);

    private static bool IsList(string path) => path.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase);

    // ---- Which files a game needs, and which are here ----

    private static bool Has(string path, SharedFile f) => new FileInfo(path) is { Exists: true } i && i.Length == f.Size && i.LastWriteTimeUtc.Ticks == f.Time;

    /// <summary>Everything a game is made of. Empty for games that are not from the server.</summary>
    private List<(string Path, SharedFile File)> Parts(Game g)
    {
        var (files, all) = (_files, new Dictionary<string, SharedFile>(StringComparer.OrdinalIgnoreCase));
        void Add(string path)
        {
            if (!files.TryGetValue(path, out var f) || !all.TryAdd(path, f)) return;
            foreach (var key in DiscFile.Keys(g, path)) Add(key);
            if (DiscFile.IsSheet(path)) foreach (var t in DiscFile.Tracks(path)) Add(t);
            else if (IsList(path)) foreach (var d in DiscFile.Listed(path)) Add(d);
        }
        if (g.Discs.Count > 1) foreach (var d in g.Discs) Add(Packed.File(d)); else Add(g.Path);
        return [.. all.Select(p => (p.Key, p.Value))];
    }

    /// <summary>What several games of the arcade share, and one of them needs. It is not taken away with a game.</summary>
    private IEnumerable<(string Path, SharedFile File)> Common(Game g)
    {
        if (g.Console.Id != Arcade.Id) return [];
        var files = _files;
        return Arcade.Beside(g, files.Keys).Select(p => (p, files[p]));
    }

    public bool Owns(Game g) => _files.ContainsKey(g.Path);
    /// <summary>It can be played without the server.</summary>
    public bool Here(Game g) => Parts(g).Concat(Common(g)).All(p => Has(p.Path, p.File));
    public long Size(Game g) => Parts(g).Sum(p => p.File.Size);

    /// <summary>The games of the server, and those of them that are on this PC.</summary>
    public (List<Game> All, List<Game> Here) Count() { var all = _library.Games.Where(Owns).ToList(); return (all, [.. all.Where(Here)]); }

    // ---- Fetching ----

    public static bool IsTrouble(Exception e) => e is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException or ServerRefused or System.Net.Sockets.SocketException or JsonException;

    /// <summary>What to tell somebody who wanted the game.</summary>
    public static string Why(Exception e) => e switch
    {
        ServerRefused => e.Message,
        NoRoom => e.Message,
        HttpRequestException or OperationCanceledException or System.Net.Sockets.SocketException => "The VibeCast server isn't responding. Check that it's on, then try again.",
        _ => "Couldn't download this game from the VibeCast server: " + e.Message,
    };

    internal sealed class NoRoom(string why) : IOException(why);

    /// <summary>Fetches as fast as it goes while a game is streamed to this PC over the same line, but not so fast that its pictures come later for it.</summary>
    /// <param name="late">How long a button takes until its picture is here, in milliseconds. 0 while that is not known.</param>
    internal sealed class Gentle(Func<int> late, Func<long>? clock = null)
    {
        private const double Least = 256 << 10, Most = 60 << 20;
        private readonly Func<long> _clock = clock ?? (() => Environment.TickCount64);
        private int _best = int.MaxValue;
        private long _looked, _until;
        /// <summary>So many bytes a second.</summary>
        public double Rate { get; private set; } = 4 << 20;

        /// <summary>How many milliseconds to wait after so many bytes.</summary>
        internal int After(int bytes)
        {
            var now = _clock();
            if (now - _looked >= 500)
            {
                var ms = late();
                if (ms > 0) _best = Math.Min(_best, ms);
                Rate = Math.Clamp(ms > 0 && ms > _best + 50 ? Rate * 0.6 : Rate * 1.25, Least, Most);
                _looked = now;
            }
            _until = Math.Max(_until, now) + (long)(bytes * 1000.0 / Rate);
            return (int)Math.Min(5000, _until - now);
        }

        public Task Wait(int bytes, CancellationToken ct) => After(bytes) is > 15 and var ms ? Task.Delay(ms, ct) : Task.CompletedTask;
    }

    /// <summary>Brings a game here, if it is not. Does nothing for one's own games.</summary>
    /// <param name="progress">How much has come, from 0 to 1. On any thread.</param>
    /// <param name="gentle">Holds it back while something else on the line must not wait.</param>
    public async Task Fetch(Game g, Action<double>? progress, CancellationToken ct, Gentle? gentle = null)
    {
        var parts = await Task.Run(() => Parts(g).Concat(Common(g)).Where(p => !Has(p.Path, p.File)).ToList(), ct);
        if (parts.Count == 0) return;
        long total = parts.Sum(p => p.File.Size), done = 0;
        foreach (var (path, file) in parts)
        {
            var before = done;
            await One(path, file, n => progress?.Invoke((double)(before + n) / total), ct, gentle);
            done += file.Size;
        }
        await Task.Run(() => MakeRoom(g), CancellationToken.None);
    }

    private async Task One(string path, SharedFile file, Action<long>? progress, CancellationToken ct, Gentle? gentle = null)
    {
        var turn = _busy.GetOrAdd(path, _ => new(1));
        await turn.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (Has(path, file)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace < file.Size + (1L << 30)) throw new NoRoom("This PC doesn't have enough free space for this game.");
            // What came before a connection broke is not fetched again, as long as it is still the same file there.
            var part = $"{path}.{file.Time:x}.part";
            for (var tries = 0; ; tries++)
            {
                try
                {
                    await using var to = new FileStream(part, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 1 << 17);
                    if (to.Length > file.Size) to.SetLength(0);
                    to.Position = to.Length;
                    if (to.Length < file.Size)
                    {
                        await using var from = await _server.Read(Address(file), to.Length, null, ct).ConfigureAwait(false);
                        var buffer = new byte[Slow is { } s ? Math.Clamp(s / 10, 1 << 10, 1 << 17) : 1 << 17];
                        while (true)
                        {
                            // A server that went away in the middle would never say so.
                            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
                            wait.CancelAfter(TimeSpan.FromSeconds(20));
                            var n = await from.ReadAsync(buffer, wait.Token).ConfigureAwait(false);
                            if (n == 0) break;
                            await to.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                            progress?.Invoke(to.Position);
                            tries = 0;
                            if (gentle is not null) await gentle.Wait(n, ct).ConfigureAwait(false);
                            if (Slow is { } slow) await Task.Delay((int)(n * 1000L / slow), ct).ConfigureAwait(false);
                        }
                    }
                    if (to.Length != file.Size) throw new HttpRequestException("The download is incomplete");
                    break;
                }
                catch (Exception e) when (tries < (_server.Online ? 2 : 0) && !ct.IsCancellationRequested && e is HttpRequestException or IOException and not NoRoom or OperationCanceledException) { ct.ThrowIfCancellationRequested(); if (tries >= 2) throw; await Task.Delay(1000 << tries, ct).ConfigureAwait(false); }
            }
            File.SetLastWriteTimeUtc(part, new DateTime(file.Time, DateTimeKind.Utc));
            File.Move(part, path, true);
        }
        finally { turn.Release(); }
    }

    /// <summary>For looking at how a game comes, with a small one: so many bytes a second.</summary>
    private static readonly int? Slow = int.TryParse(Environment.GetEnvironmentVariable("VIBECAST_RETRO_SLOW"), out var kb) ? kb << 10 : null;

    private static string Address(SharedFile f) => "v1/games/file?path=" + Uri.EscapeDataString(f.Path);

    /// <summary>A file of the server that is not here, to read pieces of it. Not on the interface thread.</summary>
    private Stream? Open(string path) => !_files.TryGetValue(path, out var f) ? null : f.Text is { } text ? new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)) : new Afar(this, f);

    private sealed class Afar(Shared all, SharedFile file) : Stream
    {
        private const int Piece = 1 << 16;
        private readonly Dictionary<long, byte[]> _pieces = [];
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => file.Size;
        public override long Position { get; set; }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> to)
        {
            if (Position >= Length || to.Length == 0) return 0;
            var at = Position / Piece;
            if (!_pieces.TryGetValue(at, out var piece)) _pieces[at] = piece = Task.Run(async () =>
            {
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(all._end.Token);
                wait.CancelAfter(TimeSpan.FromSeconds(20));
                var b = new byte[Math.Min(Piece, Length - at * Piece)];
                await using var from = await all._server.Read(Address(file), at * Piece, b.Length, wait.Token).ConfigureAwait(false);
                await from.ReadExactlyAsync(b, wait.Token).ConfigureAwait(false);
                return b;
            }).GetAwaiter().GetResult();
            var skip = (int)(Position - at * Piece);
            var n = Math.Min(to.Length, piece.Length - skip);
            piece.AsSpan(skip, n).CopyTo(to);
            Position += n;
            return n;
        }
        public override long Seek(long offset, SeekOrigin origin) => Position = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => Position + offset, _ => Length + offset };
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>Pictures beside the games are small, and wanted before anybody plays.</summary>
    private async Task Beside()
    {
        var games = _library.Games.Where(Owns).Select(g => Path.ChangeExtension(g.Path, null)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var any = false;
        try
        {
            foreach (var (path, f) in _files.Where(f => Art.Endings.Contains(Path.GetExtension(f.Key).ToLowerInvariant()) && f.Value.Size < 20 << 20).ToList())
                if (games.Contains(Path.ChangeExtension(path, null)) && !Has(path, f)) { await One(path, f, null, _end.Token); any = true; }
        }
        catch (Exception e) when (IsTrouble(e)) { if (!_end.IsCancellationRequested) _log($"the pictures on the server can't be fetched: {e.Message}"); }
        if (any) Pictures?.Invoke();
    }

    // ---- Room on this PC ----

    /// <summary>Takes away what was not played for the longest time until the rest fits. Games somebody wanted to have here stay.</summary>
    private void MakeRoom(Game playing)
    {
        if (_settings.SharedRoom is not { } most) return;
        Dictionary<string, DateTime> played = [];
        foreach (var (id, r) in _settings.Games.ToArray()) if (r.Played is { } p) played[id] = p;
        var here = Count().Here.Where(g => !_settings.Kept.Contains(g.Id)).Select(g => (Game: g, Size: Size(g))).ToList();
        var used = here.Sum(g => g.Size);
        foreach (var (g, size) in here.Where(g => g.Game.Id != playing.Id).OrderBy(g => played.GetValueOrDefault(g.Game.Id)))
        {
            if (used <= (long)most << 30) break;
            Remove(g);
            used -= size;
        }
    }

    /// <summary>Takes a game off this PC. It stays on the server, and so do its saves here.</summary>
    public void Remove(Game g) { foreach (var (path, _) in Parts(g)) Delete(path); }

    /// <summary>Everything that lies here, also of servers from before.</summary>
    public long Used() => Directory.Exists(_folder) ? new DirectoryInfo(_folder).EnumerateFiles("*", SearchOption.AllDirectories).Where(f => f.Extension != ".json").Sum(f => f.Length) : 0;

    public void RemoveAll()
    {
        _work?.Cancel();
        _settings.Kept.Clear();
        _settings.Save();
        if (!Directory.Exists(_folder)) return;
        foreach (var f in Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".json", StringComparison.Ordinal)).ToList()) Delete(f);
    }

    /// <summary>Wants a game here for good, or no longer.</summary>
    public void Keep(Game g, bool on)
    {
        if (on) { _settings.Kept.Add(g.Id); _settings.Save(); _ = Download([g]); }
        else { _settings.Kept.Remove(g.Id); _settings.Save(); Remove(g); Changed?.Invoke(); }
    }

    // ---- Many at once ----

    public void Cancel() => _work?.Cancel();

    /// <summary>Brings games here to stay.</summary>
    public Task Download(List<Game> games)
    {
        foreach (var g in games) _settings.Kept.Add(g.Id);
        _settings.Save();
        return Work("Downloading", games, async (g, tell, ct) => await Fetch(g, tell, ct));
    }

    /// <summary>One's own games that the server does not have.</summary>
    public List<Game> Mine() => [.. _library.Games.Where(g => !Owns(g) && !g.Stays && !_library.Twice.Contains(g.Id))];

    private Task Work(string what, List<Game> games, Func<Game, Action<double>, CancellationToken, Task> one) => Work(what, games, g => g.Title, one, null);

    /// <param name="more">Said behind it, instead of how far the one is that it is at.</param>
    private async Task Work<T>(string what, List<T> all, Func<T, string> title, Func<T, Action<double>, CancellationToken, Task> one, Func<string>? more, Func<Task>? last = null)
    {
        if (Working is not null || all.Count == 0) return;
        using var stop = _work = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
        (Problem, long shown) = (null, 0);
        for (var i = 0; i < all.Count && !stop.IsCancellationRequested; i++)
        {
            var part = 0.0;
            var now = all.Count == 1 ? $"{what} {title(all[0])}" : $"{what} {i + 1} of {all.Count}";
            Working = more is null ? now : $"{now}, {more()}";
            if (all.Count == 1 || Environment.TickCount64 - shown > 250) { shown = Environment.TickCount64; Changed?.Invoke(); }
            try
            {
                var task = one(all[i], p => part = p, stop.Token);
                // Large ones say how far they are.
                while (await Task.WhenAny(task, Task.Delay(500)) != task)
                {
                    Working = $"{now}, {more?.Invoke() ?? $"{part:P0}"}";
                    Changed?.Invoke();
                }
                await task;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception e) { Problem = e is HttpRequestException ? $"{what} stopped because the VibeCast server isn't responding. Start again later to continue where it stopped." : what == "Copying" && e is not ServerRefused ? "Copying stopped: " + e.Message : Why(e); _log($"{title(all[i])}: {e.Message}"); break; }
        }
        if (last is not null) await last();
        (Working, _work) = (null, null);
        Changed?.Invoke();
    }

    public void Dispose()
    {
        Copy.Dispose();
        _end.Cancel();
        _server.Changed -= OnServer;
        _server.Heard -= OnHeard;
        DiscFile.Elsewhere = null;
    }
}
