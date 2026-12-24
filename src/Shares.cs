using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>One time that somebody played a shared save, as the server lists it. Kept is false when only that is still known, and not how it was then.</summary>
internal sealed record SharePlay(string Rev, long Time, long Seconds, List<string> People, List<string> Names, long Size)
{
    public bool State { get; init; }
    public int Disc { get; init; }
    public string? Core { get; init; }
    public bool Kept { get; init; } = true;
    public DateTime When => new DateTime(Time, DateTimeKind.Utc).ToLocalTime();
}

/// <summary>A save on the server that people share by its name. Its last play is how it is now, and its first is when it was shared.</summary>
internal sealed record Share(string Id, string Name, string? By, string ByName, long Made, List<SharePlay> Plays)
{
    public List<string> Now { get; init; } = [];
    public bool May { get; init; }
    public SharePlay Last => Plays[^1];
}

/// <summary>
/// The shared saves of the VibeCast server. Whoever plays one has it in a folder of its own on this PC, apart from their own saves. Before a game the
/// newest version comes here, and after it how it is then goes there. When somebody else has played on from the same version, one's own
/// progress becomes another shared save, so that neither is lost.
/// </summary>
internal sealed class Shares(IServer server, RetroSettings settings, string data, Action<string> log, Action<Action> later, Func<string?> me, Func<CancellationToken> same)
{
    public const int MostName = 40;
    private const string Told = "shared-saves", Note = "shared.json", State = "state", Image = "picture.png", Memory = "memory.zip", Auto = "auto";
    private const long Most = 256 << 20;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = [];
    private readonly ConcurrentDictionary<string, List<Share>> _lists = []; // By game, of whoever is here.

    /// <summary>What is known about a shared save on this PC. The stamp is what its files were like when they were the same as this version.</summary>
    /// <param name="Taking">Files are being put here, so what is here counts for nothing.</param>
    /// <param name="Broken">It could not be loaded, so what was played since does not belong to it.</param>
    /// <param name="Branch">The save that the progress here is about to become.</param>
    internal sealed record Local(string Rev, string Stamp, string Name, bool Taking = false, long Seconds = 0, List<string>? With = null, bool Broken = false, string? Branch = null);

    /// <summary>On the interface thread.</summary>
    public event Action? Changed;
    /// <summary>Something happened to somebody's save that they should know: a title and a sentence. On the interface thread.</summary>
    public event Action<string, string>? Tells;
    /// <summary>One's own saves of a game, for those that are gone from the server.</summary>
    public Func<Game, Saves> Own { get; set; } = _ => throw new InvalidOperationException();

    // ---- Which ----

    /// <summary>The server knows shared saves. Remembered, so that it is also known while that is away.</summary>
    public bool Supported => server.Id is { } id && settings.ShareServer == id && me() is not null;
    /// <summary>Whoever is here is a guest, who has only their own.</summary>
    public bool Closed { get; private set; }

    /// <summary>The shared save that this game goes on with, or null for one's own.</summary>
    public string? Line(Game g) => Supported && settings.Games.GetValueOrDefault(g.Id)?.Shared?.Split('/') is [var on, var id] && on == server.Id ? id : null;

    public void Use(Game g, string? id)
    {
        if (Line(g) == id) return;
        settings.Of(g).Shared = id is null ? null : $"{server.Id}/{id}";
        settings.Save();
        Changed?.Invoke();
    }

    private string Folder(string game) => Path.Combine(data, "shared", server.Id!, me()!, game);
    public Saves At(Game g, string id) => new(Path.Combine(Folder(g.Id), id)) { Shared = true };

    internal static Local? Read(Saves s)
    {
        // Not while it is just being written.
        lock (s.Gate) try { return File.Exists(Path.Combine(s.Folder, Note)) ? JsonSerializer.Deserialize<Local>(File.ReadAllText(Path.Combine(s.Folder, Note))) : null; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }
    private static void Write(Saves s, Local l)
    {
        lock (s.Gate) Put(s, l);
    }
    private static void Put(Saves s, Local l)
    {
        Directory.CreateDirectory(s.Folder);
        var file = Path.Combine(s.Folder, Note);
        File.WriteAllText(file + ".new", JsonSerializer.Serialize(l));
        File.Move(file + ".new", file, true);
    }
    private static string StampOf(Saves s) => SaveSync.Stamp([s.File(Auto), s.DiscFile(Auto), .. SaveSync.MemoryOf(s.Folder)]);
    internal static bool Unsent(Saves s) { lock (s.Gate) return Read(s) is { Taking: false } l && l.Stamp != StampOf(s); }

    /// <summary>This one can be played while the server is away.</summary>
    public bool Here(Game g, string id) => Read(At(g, id)) is { Taking: false };

    /// <summary>What this game's save is called, also without the server.</summary>
    public string? NameOf(Game g, string id) => Known(g).Find(s => s.Id == id)?.Name ?? Read(At(g, id))?.Name;

    // ---- What there is ----

    private static string At(string game, string? id = null) => $"v1/shared-saves/{game}" + (id is null ? "" : "/" + id);

    /// <summary>Asks the server whether it knows shared saves. False when it doesn't, or can't be asked.</summary>
    public async Task<bool> Knows()
    {
        try { await server.Ask<List<Share>>(HttpMethod.Get, At("0"), null, same()); Closed = false; return true; }
        catch (ServerRefused e) when (e.Status == HttpStatusCode.Forbidden) { return Closed = true; }
        catch (Exception e) when (Shared.IsTrouble(e)) { return false; }
    }
    public void Remember() { settings.ShareServer = server.Id; settings.Save(); }

    /// <summary>The list as it was asked for last, also in a former run.</summary>
    public List<Share> Known(Game g)
    {
        if (!Supported) return [];
        return _lists.GetOrAdd(g.Id, _ =>
        {
            try { return File.Exists(ListOf(g.Id)) ? JsonSerializer.Deserialize<List<Share>>(File.ReadAllText(ListOf(g.Id))) ?? [] : []; }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return []; }
        });
    }
    private string ListOf(string game) => Path.Combine(Folder(game), "list.json");
    public void Forget() => _lists.Clear();

    /// <summary>Asks for the list. False when the server is away.</summary>
    public async Task<bool> Look(Game g)
    {
        if (!Supported || !server.Online) return false;
        try { await Fresh(g, same()); return true; }
        catch (Exception e) when (Shared.IsTrouble(e)) { log($"the shared saves of {g.Title} can't be asked for: {e.Message}"); return false; }
    }

    private async Task<List<Share>> Fresh(Game g, CancellationToken ct)
    {
        var file = ListOf(g.Id);
        List<Share> all;
        try { all = await server.Ask<List<Share>>(HttpMethod.Get, At(g.Id), null, ct).ConfigureAwait(false); Closed = false; }
        catch (ServerRefused e) when (e.Status == HttpStatusCode.Forbidden) { Closed = true; all = []; }
        ct.ThrowIfCancellationRequested();
        all.RemoveAll(s => s.Plays.Count == 0);
        _lists[g.Id] = all;
        try
        {
            if (all.Count > 0 || File.Exists(file)) lock (_lists) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, JsonSerializer.Serialize(all)); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"a list of shared saves can't be written: {e.Message}"); }
        later(() => Changed?.Invoke());
        return all;
    }

    /// <summary>The server says that something changed. Asked again only for games that somebody looked at.</summary>
    public void Heard(Live m, Func<string, Game?> find) { if (m.Kind == Told && m.Text is { } id && _lists.ContainsKey(id) && find(id) is { } g) _ = Look(g); }

    /// <summary>The picture of a version. Null when there is none, or it can't be had now.</summary>
    public async Task<BitmapSource?> Picture(Game g, Share s, SharePlay p)
    {
        var file = Path.Combine(data, "shared", "pictures", p.Rev + ".png");
        try
        {
            if (!File.Exists(file))
            {
                // The one that is played here may have it.
                if (!server.Online || !p.Kept) return At(g, s.Id) is var here && Read(here)?.Rev == p.Rev ? await Task.Run(() => here.Picture(Auto)) : null;
                var b = await Get($"{At(g.Id, s.Id)}/picture?rev={p.Rev}", null, 0, same()).ConfigureAwait(false);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                var part = $"{file}.{Guid.NewGuid():N}";
                await File.WriteAllBytesAsync(part, b).ConfigureAwait(false);
                File.Move(part, file, true);
            }
            return await Task.Run(() => Saves.Open(file)).ConfigureAwait(false);
        }
        catch (Exception e) when (Shared.IsTrouble(e) || e is NotSupportedException) { return null; }
    }

    private async Task<byte[]> Get(string path, Action<double>? part, long size, CancellationToken ct)
    {
        await using var from = await server.Read(path, 0, null, ct).ConfigureAwait(false);
        using var all = new MemoryStream();
        var b = new byte[1 << 16];
        while (await from.ReadAsync(b, ct).ConfigureAwait(false) is > 0 and var n)
        {
            all.Write(b, 0, n);
            if (all.Length > Most) throw new IOException("A save is larger than it can be.");
            if (size > 0) part?.Invoke(Math.Min(1, (double)all.Length / size));
        }
        return size == 0 || all.Length == size ? all.ToArray() : throw new IOException("The download is incomplete.");
    }

    // ---- Packing ----

    /// <summary>A saved place with what the game itself has saved, or only that without a slot.</summary>
    private static (string Rev, byte[] All) Pack(Saves s, string? slot)
    {
        lock (s.Gate)
        {
            var state = slot is not null ? File.ReadAllBytes(s.File(slot)) : null;
            var memory = SaveSync.MemoryOf(s.Folder).Count > 0 ? SaveSync.Pack(s, Memory) : default;
            if (state is null && memory.What is null) throw new InvalidDataException("There is nothing to share.");
            var rev = SaveSync.Rev([.. state is null ? [] : System.Security.Cryptography.SHA256.HashData(state), .. System.Text.Encoding.ASCII.GetBytes(memory.Rev ?? "")]);
            using var all = new MemoryStream();
            using (var zip = new ZipArchive(all, ZipArchiveMode.Create, true))
            {
                void Add(string name, byte[]? b) { if (b is null) return; using var to = zip.CreateEntry(name, CompressionLevel.NoCompression).Open(); to.Write(b); }
                Add(State, state);
                if (slot is not null && File.Exists(s.PictureFile(slot))) Add(Image, File.ReadAllBytes(s.PictureFile(slot)));
                Add(Memory, memory.What);
            }
            if (all.Length > Most) throw new InvalidDataException("This save is too large to share.");
            return (rev, all.ToArray());
        }
    }

    private static (byte[]? State, byte[]? Picture, byte[]? Memory) Open(byte[] all)
    {
        using var zip = new ZipArchive(new MemoryStream(all));
        byte[]? Of(string name) { if (zip.GetEntry(name) is not { } e) return null; using var from = e.Open(); var b = new MemoryStream(); from.CopyTo(b); return b.ToArray(); }
        return (Of(State), Of(Image), Of(Memory));
    }

    /// <summary>Tells somebody how much of an upload is over.</summary>
    private sealed class Counted(byte[] all, Action<double>? part) : MemoryStream(all, false)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> to, CancellationToken ct = default) { var n = await base.ReadAsync(to, ct).ConfigureAwait(false); part?.Invoke(Length == 0 ? 1 : (double)Position / Length); return n; }
        public override Task CopyToAsync(Stream to, int size, CancellationToken ct) => Copy(to, ct);
        private async Task Copy(Stream to, CancellationToken ct) { var b = new byte[1 << 16]; while (await ReadAsync(b, ct).ConfigureAwait(false) is > 0 and var n) await to.WriteAsync(b.AsMemory(0, n), ct).ConfigureAwait(false); }
    }

    private Task Send(string game, string id, Saves s, string? slot, (string Rev, byte[] All) what, string had, string? name, long time, long seconds, IEnumerable<string>? with, Action<double>? part, CancellationToken ct)
    {
        var path = $"{At(game, id)}?rev={what.Rev}&had={had}&time={time}&seconds={seconds}&state={(slot is null ? "false" : "true")}";
        if (slot is not null) path += $"&disc={s.Disc(slot)}&core={s.CoreOf(slot)?.ToLowerInvariant()}";
        if (name is not null) path += "&name=" + Uri.EscapeDataString(name);
        if (with is not null) path += "&with=" + string.Join(',', with);
        return server.Write(path, new Counted(what.All, part), ct);
    }

    // ---- What somebody does with them ----

    private static string NewId() => Guid.NewGuid().ToString("N")[..16];
    /// <summary>A name that none of them has yet.</summary>
    internal static string Unique(string name, IEnumerable<Share> all)
    {
        var taken = all.Select(s => s.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        for (var n = 1; ; n++)
        {
            var end = n == 1 ? "" : $" {n}";
            var now = name[..Math.Min(name.Length, MostName - end.Length)].TrimEnd() + end;
            if (!taken.Contains(now)) return now;
        }
    }

    /// <summary>Puts a save on the server for everybody, and gives its id. One's own stays as it is.</summary>
    public async Task<string> Give(Game g, Saves from, string? slot, Action<double>? part = null)
    {
        var ct = same();
        var all = await Fresh(g, ct);
        var what = await Task.Run(() => { if (slot is not null && !File.Exists(from.File(slot))) from.Bring?.Invoke(slot); return Pack(from, slot); }, ct);
        var id = NewId();
        var when = (slot is null ? null : from.When(slot)) ?? DateTime.Now;
        await Send(g.Id, id, from, slot, what, "", Unique($"{server.Me?.Name ?? "Someone"}'s save", all), when.ToUniversalTime().Ticks, 0, null, part, ct);
        await Fresh(g, ct);
        return id;
    }

    public async Task Rename(Game g, string id, string name)
    {
        await server.Ask<JsonElement>(HttpMethod.Put, At(g.Id, id) + "/name", new { Name = name }, same());
        await Fresh(g, same());
    }

    public async Task Delete(Game g, string id)
    {
        await server.Ask<JsonElement>(HttpMethod.Delete, At(g.Id, id), null, same());
        // Whoever deletes it does not want it. For the others who played it, it stays, see Gone.
        await Under(g, id, s => { if (Unsent(s)) Gone(g, id, s); else if (Directory.Exists(s.Folder)) Directory.Delete(s.Folder, true); return Task.CompletedTask; }, same());
        if (Line(g) == id) Use(g, null);
        await Fresh(g, same());
    }

    /// <summary>Makes an older version the newest one again.</summary>
    public async Task Restore(Game g, string id, string rev)
    {
        await server.Ask<JsonElement>(HttpMethod.Post, At(g.Id, id) + "/restore", new { Rev = rev }, same());
        await Fresh(g, same());
    }

    /// <summary>Copies a version into an empty slot of one's own saves, and gives that. For one without a saved place it is a backup of the game's own save. Null when all slots are full.</summary>
    public async Task<string?> Copy(Game g, Share s, SharePlay p, Action<double>? part = null)
    {
        var all = await Get($"{At(g.Id, s.Id)}?rev={p.Rev}", part, p.Size, same());
        return await Task.Run(() =>
        {
            var (state, picture, memory) = Open(all);
            var own = Own(g);
            if (state is null) return SaveSync.SetAside(own, memory!);
            if (own.Free() is not { } free) return null;
            own.Put(free, state, picture, p.Disc, DateTime.UtcNow, p.Core);
            return free;
        });
    }

    // ---- Playing ----

    private async Task Under(Game g, string id, Func<Saves, Task> what, CancellationToken ct)
    {
        var s = At(g, id);
        var gate = _gates.GetOrAdd(s.Folder, _ => new(1));
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try { await what(s).ConfigureAwait(false); }
        finally { gate.Release(); }
    }

    /// <summary>The newest version comes here before it is played. Says why it can't be played, or null.</summary>
    public async Task<string?> Begin(Game g, string id, Action<double>? part = null)
    {
        var ct = same();
        string? wrong = null;
        try
        {
            if (!server.Online) return Here(g, id) ? null : "This save hasn't been downloaded yet, and the VibeCast server is offline.";
            await Push(g, id, ct).ConfigureAwait(false);
            // It may have become another one just now, and its own newest version is wanted then.
            var all = await Fresh(g, ct).ConfigureAwait(false);
            if (all.Find(s => s.Id == id) is not { } there)
            {
                if (Closed) return "Only members can use shared saves.";
                await Under(g, id, s => { Gone(g, id, s); return Task.CompletedTask; }, ct).ConfigureAwait(false);
                return "This save was deleted from the server.";
            }
            await Under(g, id, async s =>
            {
                if (Read(s) is { Taking: false } l && l.Rev == there.Last.Rev) { if (l.Name != there.Name) Write(s, l with { Name = there.Name }); return; }
                var what = await Get($"{At(g.Id, id)}?rev={there.Last.Rev}", part, there.Last.Size, ct).ConfigureAwait(false);
                Take(s, there, what);
            }, ct).ConfigureAwait(false);
            _ = Playing(g, id, true);
        }
        catch (Exception e) when (Shared.IsTrouble(e) || e is InvalidDataException)
        {
            log($"a shared save of {g.Title} can't be fetched: {e.Message}");
            if (!Here(g, id)) wrong = "Couldn't download this save. Check your connection to the VibeCast server.";
        }
        return wrong;
    }

    private static void Take(Saves s, Share there, byte[] all)
    {
        var (state, picture, memory) = Open(all);
        lock (s.Gate)
        {
            Write(s, new("", "", there.Name, Taking: true));
            SaveSync.Unpack(s, memory);
            s.Delete(Auto);
            if (state is not null) s.Put(Auto, state, picture, there.Last.Disc, there.Last.When.ToUniversalTime(), there.Last.Core);
            Write(s, new(there.Last.Rev, StampOf(s), there.Name));
        }
    }

    private async Task Playing(Game g, string id, bool on)
    {
        try { await server.Ask<JsonElement>(HttpMethod.Post, At(g.Id, id) + "/playing", new { On = on }, same()).ConfigureAwait(false); }
        catch (Exception e) when (Shared.IsTrouble(e)) { }
    }

    /// <summary>The saved place could not be loaded, so what is played from here on becomes a save of its own.</summary>
    public void Broke(Game g, string id) { var s = At(g, id); lock (s.Gate) if (Read(s) is { } l) Write(s, l with { Broken = true }); }

    /// <summary>It is over, and all of it has been written.</summary>
    public void Played(Game g, string id, long seconds, IReadOnlyCollection<string> with)
    {
        var s = At(g, id);
        lock (s.Gate) if (Read(s) is { } l && Unsent(s)) Write(s, l with { Seconds = l.Seconds + seconds, With = [.. (l.With ?? []).Union(with)] });
    }

    /// <summary>Sends that, when the server is there.</summary>
    public async Task Ended(Game g, string id)
    {
        if (!server.Online) return;
        try { await Push(g, id, same()).ConfigureAwait(false); await Playing(g, id, false).ConfigureAwait(false); await Fresh(g, same()).ConfigureAwait(false); }
        catch (Exception e) when (Shared.IsTrouble(e) || e is InvalidDataException) { log($"a shared save of {g.Title} can't be sent yet: {e.Message}"); }
    }

    /// <summary>All that was played while the server was away.</summary>
    /// <param name="playing">The game that runs, which is left alone.</param>
    public async Task SendAll(Func<string, Game?> find, Func<string?> playing)
    {
        if (!Supported || Path.GetDirectoryName(Folder("0")) is not { } all || !Directory.Exists(all)) return;
        foreach (var game in Directory.GetDirectories(all))
            foreach (var one in Directory.GetDirectories(game))
                if (find(Path.GetFileName(game)) is { } g && playing() != g.Id && Unsent(new Saves(one)))
                    try { await Push(g, Path.GetFileName(one), same()).ConfigureAwait(false); }
                    catch (Exception e) when (Shared.IsTrouble(e) || e is InvalidDataException) { log($"a shared save of {g.Title} can't be sent yet: {e.Message}"); }
    }

    private Task Push(Game g, string id, CancellationToken ct) => Under(g, id, async s =>
    {
        if (Read(s) is not { Taking: false } l) return;
        var stamp = StampOf(s);
        if (l.Stamp == stamp) { if (l.Broken) Write(s, l with { Broken = false }); return; }
        var slot = File.Exists(s.File(Auto)) ? Auto : null;
        if (slot is null && SaveSync.MemoryOf(s.Folder).Count == 0) { Write(s, l with { Taking = true }); return; } // Nothing was saved, so it stays as it is there, and is fetched again.
        var what = await Task.Run(() => Pack(s, slot), ct).ConfigureAwait(false);
        if (what.Rev == l.Rev) { Write(s, l with { Stamp = stamp, Seconds = 0, With = null, Broken = false }); return; } // Only written again.
        var time = (slot is not null ? File.GetLastWriteTimeUtc(s.File(Auto)) : SaveSync.MemoryOf(s.Folder).Max(File.GetLastWriteTimeUtc)).Ticks;
        if (l is { Broken: false, Branch: null })
            try
            {
                await Send(g.Id, id, s, slot, what, l.Rev, null, time, l.Seconds, l.With, null, ct).ConfigureAwait(false);
                Write(s, new(what.Rev, stamp, l.Name));
                return;
            }
            catch (ServerRefused e) when (e.Status == HttpStatusCode.Gone) { Gone(g, id, s); return; }
            catch (ServerRefused e) when (e.Status == HttpStatusCode.Conflict) { }
        // Somebody else went on from the same version.
        var all = await Fresh(g, ct).ConfigureAwait(false);
        var fresh = l.Branch ?? NewId();
        var name = Unique(all.Find(o => o.Id == fresh)?.Name ?? $"{Short(l.Name)} ({server.Me?.Name ?? "2"})", all.Where(o => o.Id != fresh));
        // Written down first, so that a second try doesn't make another one.
        Write(s, l with { Branch = fresh });
        // It may have arrived the last time, and then something was played after that.
        var had = all.Find(o => o.Id == fresh)?.Last.Rev ?? "";
        if (had != what.Rev) await Send(g.Id, fresh, s, slot, what, had, name, time, l.Seconds, l.With, null, ct).ConfigureAwait(false);
        lock (s.Gate)
        {
            Write(s, new(what.Rev, stamp, name));
            Directory.Move(s.Folder, At(g, fresh).Folder);
        }
        var other = all.Find(o => o.Id == id)?.Last.Names.FirstOrDefault();
        later(() =>
        {
            if (Line(g) == id) Use(g, fresh);
            Tells?.Invoke($"Saved as “{name}”", l.Broken ? $"“{l.Name}” couldn't be loaded and stays as it is." : $"{other ?? "Someone"} also played “{l.Name}”. Both saves are kept.");
        });
    }, ct);
    private static string Short(string name) => name.Length > 24 ? name[..24].TrimEnd() : name;

    /// <summary>Somebody deleted it on the server. Whoever played it here keeps it among their own.</summary>
    private void Gone(Game g, string id, Saves s)
    {
        string? to = null;
        if (Read(s) is not { } here) { later(() => { if (Line(g) == id) Use(g, null); }); return; }
        var name = here.Name;
        if (!here.Taking)
        {
            var own = Own(g);
            lock (s.Gate)
                if (!File.Exists(s.File(Auto))) to = SaveSync.MemoryOf(s.Folder).Count > 0 ? SaveSync.SetAside(own, SaveSync.Pack(s, Memory).What) : null;
                else if (own.Free() is { } free && s.Copy(Auto, own, free)) to = free;
                else return; // No slot is free, so it stays here until one is.
        }
        lock (s.Gate) if (Directory.Exists(s.Folder)) Directory.Delete(s.Folder, true);
        later(() =>
        {
            if (Line(g) == id) Use(g, null);
            Tells?.Invoke("Shared save deleted", to is null ? $"“{name}” is no longer on the server." : int.TryParse(to, out _) ? $"Your copy of “{name}” is in slot {to}." : $"Your copy of “{name}” is under Backups.");
        });
    }
}
