using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>Something that goes to the server, and how it went.</summary>
internal sealed class Copy(Parcel what)
{
    public Parcel What { get; } = what;
    public bool Done { get; set; }
    /// <summary>Why it was left out.</summary>
    public string? Why { get; set; }
    public bool Waits => !Done && Why is null;
}

/// <summary>
/// Copies games to the server while people do other things. While something plays it gives way as soon as the line is full. It goes on by itself when the server comes back or
/// VibeCast is started again, and keeps what became of each game until the next ones come. All on the interface thread.
/// </summary>
internal sealed class Copying : IDisposable
{
    private const int TickMs = 500, AskMs = 500, WindowMs = 30_000, SaveMs = 5000;

    /// <summary>What is kept for the next start.</summary>
    private sealed record Kept(string Server, bool Paused, List<KeptParcel> Parcels);
    private sealed record KeptParcel(string Id, string Title, string Console, List<string[]> Files, long Size, List<string>? Replaces, List<string>? Art = null);

    private readonly IServer _server;
    private readonly RetroSettings _settings;
    private readonly string _file;
    private readonly Action<string> _log;
    private readonly Func<Task> _arrived;
    private readonly Queue<(long At, long Sent)> _last = new();
    private readonly List<Copy> _all = [];
    private CancellationTokenSource? _stop;
    private Task _run = Task.CompletedTask;
    private long _before, _part, _sent, _ticked, _saved, _awake, _worked, _began;
    private double _best, _next;
    private bool _gentle, _gone, _foreign;
    private volatile Manners? _manners;

    /// <summary>Something plays, which it should not disturb.</summary>
    public Func<bool>? Playing { get; set; }
    /// <summary>How long it waits for a server that went away, before it says so.</summary>
    internal TimeSpan Patience { get; set; } = TimeSpan.FromMinutes(30);

    public IReadOnlyList<Copy> All => _all;
    /// <summary>The one it is at.</summary>
    public Copy? Now { get; private set; }
    public long Part => _part;
    public bool Running { get; private set; }
    public bool Paused { get; private set; }
    /// <summary>The server does not answer just now.</summary>
    public bool Away { get; private set; }
    public bool Gentle => _gentle;
    /// <summary>Why it stopped before the end.</summary>
    public string? Problem { get; private set; }
    public bool Over => _all.Count > 0 && !Running && !Paused && _all.All(c => !c.Waits);
    public long Total { get; private set; }
    public long Copied => Math.Min(Total, _before + _part);
    public double Share => Total == 0 ? 1 : (double)Copied / Total;
    /// <summary>Bytes in a second, or null until that can be told.</summary>
    public double? Speed { get; private set; }
    public TimeSpan? Left => Speed is > 0 and var s && Running && !Away ? TimeSpan.FromSeconds((Total - Copied) / s) : null;
    /// <summary>How long it has worked on these, without its pauses.</summary>
    public TimeSpan Took => TimeSpan.FromMilliseconds(_worked + (Running ? Environment.TickCount64 - _began : 0));

    /// <summary>One has arrived.</summary>
    public event Action<Parcel>? Brought;
    /// <summary>Several times a second while it works.</summary>
    public event Action? Changed;
    /// <summary>All are done, or it can't go on.</summary>
    public event Action? Ended;

    /// <param name="arrived">Has the server look at what came.</param>
    public Copying(IServer server, RetroSettings settings, string data, Action<string> log, Func<Task> arrived)
    {
        (_server, _settings, _file, _log, _arrived) = (server, settings, Path.Combine(data, "copying.json"), log, arrived);
        server.Changed += OnServer;
        Load();
        OnServer();
    }

    /// <summary>Copies these as well, after those that wait already. What was there stays as it is. Ends when all is done or it stops.</summary>
    public Task Add(IEnumerable<Parcel> parcels)
    {
        if (!_server.Online && !Running) { Problem = "Couldn't start copying. The VibeCast server isn't responding. Check that it's on."; Changed?.Invoke(); return Task.CompletedTask; }
        if (Over || _all.Count == 0) Clear();
        var waiting = _all.Where(c => c.Waits).Select(c => c.What.Id).ToHashSet();
        foreach (var p in parcels.Where(p => waiting.Add(p.Id)))
        {
            // One that was left out before gets another try.
            if (_all.RemoveAll(c => c.Why is not null && c.What.Id == p.Id) > 0) Count();
            _all.Add(new(p));
        }
        Count();
        Save(true);
        return Go();
    }

    /// <summary>Those that were left out once more.</summary>
    public Task Again() => Add([.. _all.Where(c => c.Why is not null).Select(c => c.What)]);

    public void Pause()
    {
        if (!Running || Paused) return;
        Paused = true;
        _stop?.Cancel();
        Save(true);
        Changed?.Invoke();
    }

    public Task Go()
    {
        Paused = false;
        if (!Running && !_gone && _all.Any(c => c.Waits)) _run = Run();
        return _run;
    }

    /// <summary>Leaves out all that has not arrived.</summary>
    public void Stop()
    {
        Paused = false;
        _all.RemoveAll(c => c.Waits);
        _stop?.Cancel();
        Count();
        if (_all.Count == 0) Clear();
        Save(true);
        Changed?.Invoke();
    }

    /// <summary>Forgets what became of the last ones.</summary>
    public void Clear()
    {
        if (Running) return;
        _all.Clear();
        (Problem, Paused, _worked, _part, Speed) = (null, false, 0, 0, null);
        Count();
        Save(true);
    }

    private void Count() => (Total, _before) = (_all.Sum(c => c.What.Size), _all.Where(c => !c.Waits).Sum(c => c.What.Size));

    private void OnServer()
    {
        if (_server.Online && !Running && !Paused && _server.Id is not null) _ = Go();
    }

    private async Task Run()
    {
        using var stop = _stop = new CancellationTokenSource();
        (Running, Problem, _began, _ticked) = (true, null, Environment.TickCount64, 0);
        _last.Clear();
        Changed?.Invoke();
        var came = false;
        while (!stop.IsCancellationRequested && _all.Find(c => c.Waits) is { } now)
        {
            (Now, _part) = (now, 0);
            Tick();
            try
            {
                var one = Bring(now.What, stop.Token);
                while (await Task.WhenAny(one, Task.Delay(TickMs)) != one) Tick();
                await one;
                now.Done = came = true;
                Brought?.Invoke(now.What);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
            catch (Skipped e) { now.Why = e.Message; _log($"Couldn't copy {now.What.Title}: {e.Message}"); }
            catch (Exception e)
            {
                _log($"Copying stopped at {now.What.Title}: {e}");
                var away = Shared.IsTrouble(e) && e is not ServerRefused;
                Problem = away ? "The VibeCast server isn't responding. Copying resumes when it's back online." : e is ServerRefused ? e.Message : "Something went wrong while copying: " + e.Message;
                Paused = !away;
                break;
            }
            _part = 0;
            Count();
            Save(false);
        }
        _worked += Environment.TickCount64 - _began;
        (Running, Away, Now, _part, _stop) = (false, false, null, 0, null);
        if (_gone) return;
        // Told as it really was, for the next time somebody asks how long it takes.
        if (!_gentle && Speed is { } s) { _settings.CopySpeed = s; _settings.Save(); }
        (Speed, _gentle, _manners) = (null, false, null);
        Save(true);
        if (came) await _arrived();
        Changed?.Invoke();
        if (Over || Problem is not null) Ended?.Invoke();
        // More came while the server looked, or it was told to go on.
        if (!Paused && Problem is null && !Running && _all.Any(c => c.Waits)) await Go();
    }

    private void Tick()
    {
        var now = Environment.TickCount64;
        if (now - _ticked < TickMs - 50) return;
        _ticked = now;
        var gentle = Playing?.Invoke() == true;
        if (gentle != _gentle)
        {
            _gentle = gentle;
            _last.Clear();
            _manners = gentle ? new(Start) : null;
            if (_manners is { } m && _stop is { } stop) { var ct = stop.Token; _ = Task.Run(() => Listen(m, ct), CancellationToken.None); }
        }
        if (Away) _last.Clear();
        _last.Enqueue((now, Interlocked.Read(ref _sent)));
        while (_last.Count > 2 && now - _last.Peek().At > WindowMs) _last.Dequeue();
        var (at, sent) = _last.Peek();
        Speed = now - at < 2000 ? Away ? null : Speed : (Interlocked.Read(ref _sent) - sent) * 1000.0 / (now - at);
        if (!_gentle && Speed is { } s) _best = Math.Max(_best * 0.98, s);
        // A PC that nobody uses would go to sleep in the middle.
        if (!Away && now - _awake > 30_000) { _awake = now; SetThreadExecutionState(1); }
        Changed?.Invoke();
    }

    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint how);

    // ---- One of them ----

    private sealed class Skipped(string why) : Exception(why);

    private async Task Bring(Parcel p, CancellationToken ct)
    {
        var done = 0L;
        foreach (var (from, to) in p.Files)
        {
            var start = done;
            done += await One(from, to, p.Replaces is not null, n => _part = Math.Min(p.Size, start + n), ct);
            _part = Math.Min(p.Size, done);
        }
        if (p.Replaces?.Except(p.Files.Select(f => f.To)).ToList() is { Count: > 0 } old) await _server.Ask<JsonElement>(HttpMethod.Post, "v1/games/remove", new RemoveAsk(old), ct);
    }

    /// <summary>One file, which goes on from where it broke off, also the next day. Gives its size.</summary>
    private async Task<long> One(string from, string to, bool replace, Action<long> tell, CancellationToken ct)
    {
        FileInfo file;
        try { file = new FileInfo(from); using var _ = file.OpenRead(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new Skipped(File.Exists(from) ? $"Couldn't read {Path.GetFileName(from)}. It may be open in another program." : $"{Path.GetFileName(from)} no longer exists."); }
        var (time, size) = (file.LastWriteTimeUtc.Ticks, file.Length);
        if (size == 0) return 0;
        var about = $"path={Uri.EscapeDataString(to)}&time={time}&size={size}";
        var since = Environment.TickCount64;
        for (var tries = 0; ; tries++)
        {
            Told? open = null;
            try
            {
                var part = await _server.Ask<SharedPart>(HttpMethod.Get, "v1/games/part?" + about, null, ct);
                Away = false;
                if (!replace && part.There is { } there) { if (there == size) return size; throw new Skipped($"The server already has a different file named {Path.GetFileName(to)}."); }
                var had = part.Have;
                await using (open = new Told(from, async (n, stop) => { var before = had; Interlocked.Add(ref _sent, n - had); had = n; tell(n); since = Environment.TickCount64; await Breathe((int)(n - before), stop); }, () => _manners?.Piece ?? Told.Piece) { Position = part.Have })
                    await _server.Write($"v1/games/file?{about}&at={part.Have}{(replace ? "&replace=true" : "")}", open, ct);
                return size;
            }
            catch (ServerRefused e) when (e.Status is HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.RequestEntityTooLarge) { throw new Skipped($"{Path.GetFileName(to)}: {e.Message}"); }
            // The server may still be at the piece from before the connection broke.
            catch (Exception e) when (!ct.IsCancellationRequested && (e is ServerRefused { Status: HttpStatusCode.Locked or HttpStatusCode.RequestedRangeNotSatisfiable } || e is not ServerRefused && Shared.IsTrouble(e)))
            {
                if (open?.Broken == true) throw new Skipped($"Couldn't read all of {Path.GetFileName(from)}.");
                if (Environment.TickCount64 - since > Patience.TotalMilliseconds) throw e is HttpRequestException or ServerRefused ? e : new HttpRequestException(e.Message, e);
                Away = true;
                await Task.Delay(Math.Min(15_000, 500 << Math.Min(tries, 5)), ct);
            }
        }
    }

    private async Task Breathe(int sent, CancellationToken ct)
    {
        var wait = _manners?.After(sent) ?? 0;
        if (Slow is { } slow)
        {
            var now = Environment.TickCount64;
            _next = Math.Max(_next, now) + sent * 1000.0 / slow;
            wait = Math.Max(wait, (int)Math.Min(5000, _next - now));
        }
        if (wait > 15) await Task.Delay(wait, ct).ConfigureAwait(false);
    }

    /// <summary>Asks the server something small again and again, over a connection of its own, to notice when the line is full.</summary>
    private async Task Listen(Manners m, CancellationToken ct)
    {
        while (_manners == m && !ct.IsCancellationRequested)
        {
            var (began, sent) = (System.Diagnostics.Stopwatch.StartNew(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(AskMs * 6);
            try
            {
                var hello = await _server.Ask<JsonElement>(HttpMethod.Get, "v1/hello", null, wait.Token).ConfigureAwait(false);
                // Only the way there matters, since a film fills the way back. A server before 0.1.128 does not tell, and then it is both together.
                if (hello.ValueKind == JsonValueKind.Object && hello.TryGetProperty("now", out var there) && there.GetInt64() is > 0 and var at) m.Heard((int)Math.Clamp(at - sent, -1L << 30, 1 << 30));
                else m.Heard((int)began.ElapsedMilliseconds, true);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { m.Lost((int)began.ElapsedMilliseconds); }
            catch (Exception) { } // It is away, which the file notices too.
            try { await Task.Delay((int)Math.Max(50, (m.Unsure ? 0 : AskMs) - began.ElapsedMilliseconds), ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }
    }
    /// <summary>For looking at the page with small files: so many KB a second.</summary>
    private static readonly double? Slow = int.TryParse(Environment.GetEnvironmentVariable("VIBECAST_RETRO_SLOW"), out var kb) ? kb << 10 : null;
    /// <summary>What it begins with when something starts to play.</summary>
    private double Start => Math.Clamp((_best > 0 ? _best : _settings.CopySpeed ?? 16 << 20) / 4, 512 << 10, 10 << 20);

    /// <summary>A file that says how far it was read, and whether it was its own fault when something breaks.</summary>
    private sealed class Told(string path, Func<long, CancellationToken, Task> tell, Func<int> piece) : FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 17, true)
    {
        public const int Piece = 1 << 17;
        public bool Broken { get; private set; }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            int n;
            var most = piece();
            try { n = await base.ReadAsync(buffer.Length > most ? buffer[..most] : buffer, ct).ConfigureAwait(false); }
            catch (IOException) { Broken = true; throw; }
            await tell(Position, ct).ConfigureAwait(false);
            return n;
        }
    }

    // ---- How long it will take ----

    private double? _tried;
    /// <summary>Sends a little that the server forgets again, to see how fast it goes.</summary>
    public async Task Try(CancellationToken ct = default)
    {
        if (Running || !_server.Online) return;
        try
        {
            foreach (var size in new[] { 256 << 10, 4 << 20, 32 << 20 })
            {
                var began = System.Diagnostics.Stopwatch.StartNew();
                await _server.Write("v1/games/speed", new MemoryStream(new byte[size]), ct);
                _tried = size / Math.Max(0.001, began.Elapsed.TotalSeconds);
                if (began.ElapsedMilliseconds > 200) break;
            }
        }
        catch (Exception e) when (e is OperationCanceledException || Shared.IsTrouble(e)) { } // An older server does not know it.
    }

    /// <summary>About how long these take, or null when nothing is known about the way there.</summary>
    public TimeSpan? Estimate(long size, int files)
    {
        var speed = Running ? Speed : Math.Min(_tried ?? double.MaxValue, _settings.CopySpeed ?? double.MaxValue);
        return speed is > 0 and < double.MaxValue and var s ? TimeSpan.FromSeconds(size / s + files * 0.05) : null;
    }

    public static string Say(TimeSpan t) => t.TotalSeconds < 50 ? "less than a minute" : t.TotalMinutes < 1.5 ? "about a minute" : t.TotalMinutes < 59.5 ? $"about {t.TotalMinutes:0} minutes"
        : t.TotalMinutes < 90 ? "about an hour" : t.TotalHours < 24 ? $"about {Math.Round(t.TotalHours * 2) / 2:0.#} hours" : t.TotalDays < 1.5 ? "about a day" : $"about {t.TotalDays:0} days";

    // ---- For the next start ----

    private void Save(bool now)
    {
        if (_gone || !now && Environment.TickCount64 - _saved < SaveMs) return;
        _saved = Environment.TickCount64;
        try
        {
            var left = _all.Where(c => c.Waits).Select(c => c.What).ToList();
            if (left.Count == 0 && _foreign) return;
            _foreign = false;
            if (left.Count == 0 || _server.Id is not { } id) { File.Delete(_file); return; }
            var text = JsonSerializer.Serialize(new Kept(id, Paused, [.. left.Select(p => new KeptParcel(p.Id, p.Title, p.Console.Id, [.. p.Files.Select(f => new[] { f.From, f.To })], p.Size, p.Replaces, p.Art))]));
            File.WriteAllText(_file + ".new", text);
            File.Move(_file + ".new", _file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log($"What is left to copy can't be kept: {e.Message}"); }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_file) || JsonSerializer.Deserialize<Kept>(File.ReadAllText(_file)) is not { } kept) return;
            // Of another server. It waits until that one is used again, or something else is copied.
            if (kept.Server != _server.Id) { _foreign = true; return; }
            foreach (var p in kept.Parcels)
                if (GameSystem.Of(p.Console) is { } console) _all.Add(new(new(p.Id, p.Title, console, [.. p.Files.Select(f => (f[0], f[1]))], p.Size, p.Replaces, p.Art)));
            Paused = kept.Paused && _all.Count > 0;
            Count();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or IndexOutOfRangeException or NullReferenceException) { _log($"What was left to copy can't be read: {e.Message}"); }
    }

    public void Dispose()
    {
        Save(true);
        _gone = true;
        _server.Changed -= OnServer;
        _stop?.Cancel();
    }
}
