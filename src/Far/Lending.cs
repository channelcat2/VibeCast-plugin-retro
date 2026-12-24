using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using VibeCast.Core;

namespace VibeCast.Retro.Far;

/// <summary>A file of the game that runs, which the others may have while the party lasts.</summary>
/// <param name="Name">With the folders it needs, but never where it lies.</param>
internal sealed record Loan(string Name, long Size);

/// <summary>
/// The side of whoever runs the game: gives its files, piece by piece, to those who ask. Everything else goes first on the line. Two who ask
/// for the same piece get it together.
/// </summary>
internal sealed class Lending : IDisposable
{
    /// <summary>Nothing larger is lent, for it would take the whole evening.</summary>
    public const long Most = 4L << 30;
    public const int MostFiles = 200;

    private readonly List<(Loan Loan, Func<Stream> Open)> _files;
    private readonly HostLine _wire;
    private readonly Action<string> _log;
    private readonly Dictionary<(int File, int Piece), ushort> _wanted = [];
    private readonly Queue<(int File, int Piece)> _order = [];
    private readonly SemaphoreSlim _there = new(0);
    private readonly CancellationTokenSource _end = new();

    /// <summary>For looking at the way of a small game: so many KB a second.</summary>
    private static readonly int? Slow = int.TryParse(Environment.GetEnvironmentVariable("VIBECAST_RETRO_SLOW"), out var kb) ? kb : null;

    public List<Loan> Files { get; }

    private Lending(List<(Loan Loan, Func<Stream> Open)> files, HostLine wire, Action<string> log)
    {
        (_files, _wire, _log, Files) = (files, wire, log, [.. files.Select(f => f.Loan)]);
        _ = Task.Run(Run);
    }

    /// <summary>Null when the game can't be lent. Reads the drive.</summary>
    public static Lending? Of(Game game, HostLine wire, Action<string> log) => Pieces(game) is { Count: > 0 and <= MostFiles } all && all.Sum(f => f.Loan.Size) is > 0 and <= Most ? new(all, wire, log) : null;

    internal static List<(Loan Loan, Func<Stream> Open)> Pieces(Game game)
    {
        // A cartridge goes by itself, whatever else is in its archive.
        if (game.Inside is { } inside && !game.Console.Discs)
        {
            var rom = Game.Read(game.Path, inside);
            return [(new(Path.GetFileName(inside), rom.Length), () => new MemoryStream(rom, false))];
        }
        return [.. Shared.Bare(game).Select(f => (new Loan(f.Name, new FileInfo(f.Path).Length), (Func<Stream>)(() => new FileStream(f.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))))];
    }

    /// <summary>Somebody asks for pieces.</summary>
    public void Want(byte guest, ReadOnlySpan<byte> m)
    {
        if (guest > 15 || !Msg.TryWants(m, out var file, out var pieces) || file >= _files.Count) return;
        lock (_order)
            foreach (var p in pieces)
            {
                if ((long)p * Msg.Piece >= _files[file].Loan.Size) continue;
                var bit = (ushort)(1 << guest);
                if (_wanted.TryGetValue((file, p), out var others)) { _wanted[(file, p)] = (ushort)(others | bit); continue; }
                if (_order.Count > 4000) return;
                _wanted[(file, p)] = bit;
                _order.Enqueue((file, p));
                _there.Release();
            }
    }

    private async Task Run()
    {
        var (open, at) = ((Stream?)null, -1);
        try
        {
            while (true)
            {
                await _there.WaitAsync(_end.Token).ConfigureAwait(false);
                // Only a few wait on the line itself, so that whoever leaves is not sent much more.
                while (_wire.Slow > 3) await Task.Delay(4, _end.Token).ConfigureAwait(false);
                (int File, int Piece) next;
                ushort to;
                lock (_order) { next = _order.Dequeue(); _wanted.Remove(next, out to); }
                try
                {
                    if (at != next.File) { open?.Dispose(); open = null; (open, at) = (_files[next.File].Open(), next.File); }
                    open!.Position = (long)next.Piece * Msg.Piece;
                    var data = new byte[(int)Math.Min(Msg.Piece, _files[next.File].Loan.Size - open.Position)];
                    await open.ReadExactlyAsync(data, _end.Token).ConfigureAwait(false);
                    _wire.Slowly(Msg.Lend(to, next.File, next.Piece, data));
                    if (Slow is { } kb) await Task.Delay(data.Length / kb, _end.Token).ConfigureAwait(false);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log($"a piece of the game can't be lent: {e.Message}"); open?.Dispose(); (open, at) = (null, -1); await Task.Delay(500, _end.Token).ConfigureAwait(false); }
            }
        }
        catch (OperationCanceledException) { }
        finally { open?.Dispose(); }
    }

    public void Dispose() => _end.Cancel();
}

/// <summary>
/// The side of those who joined: a game that comes from whoever runs it. What has arrived stays when it is interrupted. It asks for a few pieces
/// at a time, and for fewer as soon as they take longer, so that the pictures and the buttons on the same line are not held up.
/// </summary>
internal sealed class Borrowing(IReadOnlyList<Loan> files, string folder)
{
    private const int Least = 2, Largest = 96;
    private readonly Lock _gate = new();
    private readonly bool[][] _has = [.. files.Select(f => new bool[Count(f.Size)])];
    private readonly Dictionary<(int File, int Piece), long> _asked = [];
    private readonly AutoResetEvent _came = new(false);
    private FileStream?[] _open = new FileStream?[files.Count];
    private double _window = 4, _best = double.MaxValue, _late;
    private long _last, _arrived;
    private string? _trouble;

    public IReadOnlyList<Loan> Files => files;
    public string Folder => folder;
    public long Size { get; } = files.Sum(f => f.Size);
    /// <summary>How much of it is here, from 0 to 1.</summary>
    public double Part => Size == 0 ? 1 : Math.Min(1, (double)Interlocked.Read(ref _arrived) / Size);
    /// <summary>How many pieces may be on their way.</summary>
    internal double Window => _window;
    private static int Count(long size) => (int)((size + Msg.Piece - 1) / Msg.Piece);

    /// <summary>Why these files are not taken, or null. They come from somebody else, so nothing is taken for granted.</summary>
    public static string? Refuses(IReadOnlyList<Loan> files, string folder)
    {
        if (files.Count is 0 or > Lending.MostFiles || files.Any(f => f is null || f.Name is null || f.Size < 0) || files.Sum(f => Math.Min(f.Size, Lending.Most + 1)) is <= 0 or > Lending.Most) return "the game can't be sent";
        var places = files.Select(f => Fits(f.Name) ? Shared.Place(folder, f.Name) : null).ToList();
        return places.Contains(null) || places.Distinct(StringComparer.OrdinalIgnoreCase).Count() < places.Count ? "the game can't be sent" : null;
    }

    /// <summary>Only what games are made of.</summary>
    private static bool Fits(string name) => name.Length is > 0 and <= 200 && !name.Any(char.IsControl) && (GameSystem.OfFile(name) is not null || Packed.Is(name) || Packed.IsPiece(name) || name.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase));

    /// <summary>A piece has come. On any thread.</summary>
    public void Take(byte[] m)
    {
        if (!Msg.TryLend(m, out var file, out var piece, out var data) || file >= files.Count || piece >= _has[file].Length) return;
        var at = (long)piece * Msg.Piece;
        if (data.Length != Math.Min(Msg.Piece, files[file].Size - at)) return;
        lock (_gate)
        {
            if (_asked.Remove((file, piece), out var asked)) Steer(Stopwatch.GetElapsedTime(asked).TotalMilliseconds);
            if (_has[file][piece] || _open[file] is not { } to) return;
            try { to.Position = at; to.Write(data); }
            catch (IOException e) { _trouble = e.Message; _came.Set(); return; }
            _has[file][piece] = true;
            Interlocked.Add(ref _arrived, data.Length);
            _last = Stopwatch.GetTimestamp();
        }
        _came.Set();
    }

    /// <summary>What a piece takes at best is the way itself. What is more is waiting, and that others wait for too.</summary>
    private void Steer(double ms)
    {
        _best = Math.Min(_best, ms);
        _late = _late == 0 ? ms : _late + (ms - _late) * 0.2;
        _window = Math.Clamp(_late < _best + 60 ? _window + 1 / _window : _window - 0.5, Least, Largest);
    }

    /// <summary>Fetches what is missing. On a thread of its own, since it waits.</summary>
    /// <param name="send">To whoever runs the game.</param>
    public Task Run(Action<byte[]> send, CancellationToken ct) => Task.Run(() =>
    {
        if (Refuses(files, folder) is { } why) throw new InvalidDataException(why);
        Directory.CreateDirectory(folder);
        if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace < Size + (1L << 30)) throw new Full();
        try
        {
            lock (_gate)
            {
                for (var i = 0; i < files.Count; i++)
                {
                    var path = Shared.Place(folder, files[i].Name)!;
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    _open[i] = new(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
                }
                _asked.Clear();
                (_last, _best, _late, _window) = (Stopwatch.GetTimestamp(), double.MaxValue, 0, 4);
            }
            var (file, from) = (0, 0);
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                List<byte[]> asks = [];
                lock (_gate)
                {
                    if (_trouble is { } t) { _trouble = null; throw new IOException(t); }
                    if (_has.All(h => !h.Contains(false))) break;
                    if (Stopwatch.GetElapsedTime(_last).TotalSeconds > 40) throw new IOException("nothing came any more");
                    // The line may have broken in between, or it was asked of somebody who has just opened the game.
                    foreach (var old in _asked.Where(a => Stopwatch.GetElapsedTime(a.Value).TotalSeconds > 6).Select(a => a.Key).ToList()) { _asked.Remove(old); (file, from, _window) = (0, 0, 4); }
                    var room = (int)_window - _asked.Count;
                    while (room > 0 && file < files.Count)
                    {
                        List<int> pieces = [];
                        for (; from < _has[file].Length && pieces.Count < room; from++) if (!_has[file][from] && !_asked.ContainsKey((file, from))) pieces.Add(from);
                        foreach (var p in pieces) _asked[(file, p)] = Stopwatch.GetTimestamp();
                        if (pieces.Count > 0) asks.Add(Msg.Wants(file, pieces));
                        room -= pieces.Count;
                        if (from >= _has[file].Length) (file, from) = (file + 1, 0);
                    }
                }
                foreach (var a in asks) send(a);
                _came.WaitOne(200);
            }
        }
        finally { lock (_gate) { foreach (var f in _open) f?.Dispose(); _open = new FileStream?[files.Count]; } }
    }, ct);

    internal sealed class Full() : IOException("This PC doesn't have enough free space for this game.");
}

/// <summary>The games that were lent to this PC. They are here until the host ends the game or the party is over, and nobody finds them among one's own.</summary>
internal sealed class Borrowed : IDisposable
{
    private readonly IServer _server;
    private readonly string _folder;
    private readonly Action<string> _forget, _log;
    private readonly Dictionary<string, (Borrowing From, Game? Game)> _all = [];
    private (string? Party, string? Game) _party;
    private readonly Task _swept;
    /// <summary>For tests: how long the last game has to close.</summary>
    internal TimeSpan Wait { get; init; } = TimeSpan.FromSeconds(2);

    /// <param name="forget">An archive goes, and what was unpacked from it has to go too.</param>
    public Borrowed(IServer server, string data, Action<string> forget, Action<string> log)
    {
        (_server, _folder, _forget, _log) = (server, Path.Combine(data, "borrowed"), forget, log);
        _party = On;
        server.Changed += OnServer;
        _swept = Task.Run(() => Remove(_folder)); // From a party that ended while VibeCast was off.
    }

    /// <summary>The party and what it plays. A game that is opened again has another key.</summary>
    private (string?, string?) On => _server.Party is { } p ? (p.Id, p.Now?.Item is { App: PartyItem.Game } i ? i.Key : null) : default;

    private void OnServer()
    {
        if (!_server.Online) return; // It may be back in a moment, with the same party.
        lock (_all)
        {
            if (On == _party) return;
            _party = On;
            _all.Clear();
        }
        _ = Task.Run(Clear);
    }

    /// <summary>What nobody plays any more. The last game may still be closing.</summary>
    private async Task Clear()
    {
        for (var i = 0; i < 20 && Directory.Exists(_folder); i++)
        {
            await Task.Delay(i == 0 ? Wait : 2 * Wait).ConfigureAwait(false);
            List<string> stay;
            lock (_all) stay = [.. _all.Values.Select(a => a.From.Folder)];
            try { foreach (var d in Directory.GetDirectories(_folder)) if (!stay.Contains(d, StringComparer.OrdinalIgnoreCase)) Remove(d); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            if (stay.Count > 0 || Directory.GetDirectories(_folder).Length == 0) return;
        }
    }

    private void Remove(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            foreach (var f in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(Packed.Is).ToList()) _forget(f);
            Directory.Delete(folder, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log($"a game from the party can't be removed yet: {e.Message}"); }
    }

    /// <summary>The game from whoever runs it. Goes on where it was interrupted.</summary>
    /// <param name="send">To whoever runs it.</param>
    /// <param name="hears">Gets who takes the pieces that come, and null at the end.</param>
    /// <param name="on">Says how much is here.</param>
    /// <exception cref="InvalidDataException">It is not the game that it should be.</exception>
    public async Task<Game> Get(NetGame net, GameSystem console, IReadOnlyList<Loan> files, Action<byte[]> send, Action<Action<byte[]>?> hears, Action<double> on, CancellationToken ct)
    {
        (Borrowing From, Game? Game) it;
        var key = $"{console.Id}/{net.Id}";
        lock (_all)
            if (!_all.TryGetValue(key, out it) || !it.From.Files.SequenceEqual(files))
                _all[key] = it = (new(files, Path.Combine(_folder, Guid.NewGuid().ToString("N"))), null);
        if (it.Game is { } here && File.Exists(here.Path)) return here;
        // Otherwise that could take away what has just begun to come.
        await _swept.ConfigureAwait(false);
        hears(it.From.Take);
        try
        {
            var run = it.From.Run(send, ct);
            while (await Task.WhenAny(run, Task.Delay(500, CancellationToken.None)).ConfigureAwait(false) != run) on(it.From.Part);
            await run.ConfigureAwait(false);
        }
        finally { hears(null); }
        // It is looked at as any game is, so it can't be another one than it says.
        var data = it.From.Folder + ".look";
        Directory.CreateDirectory(data);
        var library = new Library(data, _log) { Only = [it.From.Folder] };
        await library.Look(null).ConfigureAwait(false);
        try { Directory.Delete(data, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        var game = library.Games.FirstOrDefault(g => g.Id == net.Id && g.Console == console);
        lock (_all)
        {
            if (game is null) _all.Remove(key);
            else if (_all.TryGetValue(key, out var now) && now.From == it.From) _all[key] = (it.From, game);
        }
        if (game is null) { Remove(it.From.Folder); throw new InvalidDataException("what came is another game"); }
        return game;
    }

    /// <summary>VibeCast closes. What can't be removed now goes at the next start.</summary>
    public void Dispose()
    {
        _server.Changed -= OnServer;
        for (var i = 0; i < 10 && Directory.Exists(_folder); i++) { if (i > 0) Thread.Sleep(100); Remove(_folder); }
    }
}
