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
internal sealed class Shared : IDisposable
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
    private (string?, bool) _was;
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
        OnServer();
    }

    public bool Joined => _server.Joined;
    public string Title => _server.Title;
    /// <summary>Its games are wanted here.</summary>
    public bool On => _server.Joined && _settings.Shared;
    private string? Root => _server.Id is { } id ? Path.Combine(_folder, id) : null;

    // ---- What the server has ----

    private void OnServer()
    {
        var now = (_server.Id, _server.Online);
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
            if (listed.Contains(path) || IsFolder(path)) continue;
            Library.Known? k = null;
            if (GameSystem.OfFile(path)?.Discs == true)
            {
                if (known.TryGetValue(path, out var was) && was.Size == f.Size && was.Time == f.Time) k = was;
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
                if (known.TryGetValue(path, out var was) && was.Size == f.Size && was.Time == f.Time && was.Packs is not null) k = was;
                else
                    try { k = Library.Discs(path); }
                    catch (Exception e) when (IsTrouble(e) || e is InvalidDataException or NotSupportedException) { _log($"{f.Path} on the server can't be looked at: {e.Message}"); }
            }
            if (k is not null) yield return (path, k with { Size = f.Size, Time = f.Time });
        }
    }

    /// <summary>A game of the PlayStation 3 that is a folder of many files. Those stay where they are, only its .iso files are shared.</summary>
    private static bool IsFolder(string path) => Path.GetExtension(path).ToLowerInvariant() is ".sfb" or ".sfo";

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
            if (path.EndsWith(".cue", StringComparison.OrdinalIgnoreCase)) foreach (var t in DiscFile.Tracks(path)) Add(t);
            else if (IsList(path)) foreach (var d in DiscFile.Listed(path)) Add(d);
        }
        if (g.Discs.Count > 1) foreach (var d in g.Discs) Add(Packed.File(d)); else Add(g.Path);
        return [.. all.Select(p => (p.Key, p.Value))];
    }

    public bool Owns(Game g) => _files.ContainsKey(g.Path);
    /// <summary>It can be played without the server.</summary>
    public bool Here(Game g) => Parts(g).All(p => Has(p.Path, p.File));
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
        HttpRequestException or OperationCanceledException or System.Net.Sockets.SocketException => "This game is on the VibeCast server, which does not answer. Check that it is on, and try again.",
        _ => "This game could not be fetched from the VibeCast server: " + e.Message,
    };

    private sealed class NoRoom(string why) : IOException(why);

    /// <summary>Brings a game here, if it is not. Does nothing for one's own games.</summary>
    /// <param name="progress">How much has come, from 0 to 1. On any thread.</param>
    public async Task Fetch(Game g, Action<double>? progress, CancellationToken ct)
    {
        var parts = await Task.Run(() => Parts(g).Where(p => !Has(p.Path, p.File)).ToList(), ct);
        if (parts.Count == 0) return;
        long total = parts.Sum(p => p.File.Size), done = 0;
        foreach (var (path, file) in parts)
        {
            var before = done;
            await One(path, file, n => progress?.Invoke((double)(before + n) / total), ct);
            done += file.Size;
        }
        await Task.Run(() => MakeRoom(g), CancellationToken.None);
    }

    private async Task One(string path, SharedFile file, Action<long>? progress, CancellationToken ct)
    {
        var turn = _busy.GetOrAdd(path, _ => new(1));
        await turn.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (Has(path, file)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace < file.Size + (1L << 30)) throw new NoRoom("This PC has no room left for this game.");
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
                        var buffer = new byte[1 << 17];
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
                        }
                    }
                    if (to.Length != file.Size) throw new HttpRequestException("The file did not arrive whole");
                    break;
                }
                catch (Exception e) when (tries < (_server.Online ? 2 : 0) && !ct.IsCancellationRequested && e is HttpRequestException or IOException and not NoRoom or OperationCanceledException) { ct.ThrowIfCancellationRequested(); if (tries >= 2) throw; await Task.Delay(1000 << tries, ct).ConfigureAwait(false); }
            }
            File.SetLastWriteTimeUtc(part, new DateTime(file.Time, DateTimeKind.Utc));
            File.Move(part, path, true);
        }
        finally { turn.Release(); }
    }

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
    public List<Game> Mine() => _settings.Folder is { } folder ? [.. _library.Games.Where(g => !Owns(g) && !IsFolder(g.Path) && !_library.Twice.Contains(g.Id) && Path.GetFullPath(g.Path).StartsWith(Path.GetFullPath(folder).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))] : [];

    /// <summary>Copies them to the server, in a folder for each console. They stay here as they are.</summary>
    public async Task Send(List<Game> games)
    {
        var from = Path.GetFullPath(_settings.Folder!).TrimEnd('\\');
        await Work("Copying", games, async (g, tell, ct) =>
        {
            var files = await Task.Run(() => Own(g), ct);
            long total = files.Sum(f => new FileInfo(f).Length), done = 0;
            foreach (var file in files)
            {
                var before = done;
                done += new FileInfo(file).Length;
                await using var f = new Told(file, n => tell((double)(before + n) / Math.Max(1, total)));
                var to = $"{g.Console.Name}/{Path.GetRelativePath(from, file).Replace('\\', '/')}";
                try { await _server.Write($"v1/games/file?path={Uri.EscapeDataString(to)}&time={File.GetLastWriteTimeUtc(file).Ticks}", f, ct); }
                catch (ServerRefused e) when (e.Status == System.Net.HttpStatusCode.Conflict) { } // It is there from the last time.
            }
        });
        try { await _server.Ask<JsonElement>(HttpMethod.Post, "v1/games/look", null, _end.Token); }
        catch (Exception e) when (IsTrouble(e)) { } // It looks by itself every minute.
    }

    /// <summary>All files of a game in one's own folder, with the picture beside it. Lists come last, when all is there that they name.</summary>
    private static List<string> Own(Game g)
    {
        var all = new List<string>();
        void Add(string path)
        {
            if (!File.Exists(path) || all.Contains(path)) return;
            if (path.EndsWith(".cue", StringComparison.OrdinalIgnoreCase)) foreach (var t in DiscFile.Tracks(path)) Add(t);
            else if (IsList(path)) foreach (var d in DiscFile.Listed(path)) Add(d);
            all.Add(path);
        }
        foreach (var d in g.Discs.Count > 1 ? g.Discs : [g.Path]) Add(Packed.File(d));
        if (Art.Endings.Select(e => Path.ChangeExtension(g.Path, e)).FirstOrDefault(File.Exists) is { } picture) all.Add(picture);
        return all;
    }

    /// <summary>A file that says how far it was read.</summary>
    private sealed class Told(string path, Action<long> tell) : FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 17, true)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) { var n = await base.ReadAsync(buffer, ct).ConfigureAwait(false); tell(Position); return n; }
    }

    private async Task Work(string what, List<Game> games, Func<Game, Action<double>, CancellationToken, Task> one)
    {
        if (Working is not null || games.Count == 0) return;
        using var stop = _work = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
        (Problem, long shown) = (null, 0);
        var part = 0.0;
        for (var i = 0; i < games.Count && !stop.IsCancellationRequested; i++)
        {
            Working = games.Count == 1 ? $"{what} {games[0].Title}" : $"{what} {i + 1} of {games.Count}";
            if (games.Count == 1 || Environment.TickCount64 - shown > 250) { shown = Environment.TickCount64; Changed?.Invoke(); }
            try
            {
                var task = one(games[i], p => part = p, stop.Token);
                // Large ones say how far they are.
                while (await Task.WhenAny(task, Task.Delay(500)) != task)
                {
                    Working = (games.Count == 1 ? $"{what} {games[0].Title}" : $"{what} {i + 1} of {games.Count}") + $", {part:P0}";
                    Changed?.Invoke();
                }
                await task;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception e) { Problem = e is HttpRequestException ? $"{what} stopped, since the VibeCast server does not answer. Start it again when it does, and it goes on from there." : what == "Copying" && e is not ServerRefused ? "Copying stopped: " + e.Message : Why(e); _log($"{games[i].Title}: {e.Message}"); break; }
        }
        (Working, _work) = (null, null);
        Changed?.Invoke();
    }

    public void Dispose()
    {
        _end.Cancel();
        _server.Changed -= OnServer;
        _server.Heard -= OnHeard;
        DiscFile.Elsewhere = null;
    }
}
