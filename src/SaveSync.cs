using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>A save as the server lists it. Rev tells what is in it, By is the name of whoever saved it, and Note is the disc.</summary>
internal sealed record SharedSave(string Name, string Rev, long Size, long Time, string By, string? Note = null);

/// <summary>
/// The saves of games and the VibeCast server. Each game goes on either with one's own saves, which are on every VibeCast one uses, or with those of
/// everybody on the server. Either is a folder on this PC that is compared with the server before and after playing, so all of it works while
/// the server is away. When two went on from the same place, both places are kept.
/// </summary>
internal sealed class SaveSync : IDisposable
{
    private static readonly string[] Memory = [".srm", ".rtc", ".sav", ".eep", ".sra", ".fla", ".mpk", ".mcr", ".mcd", ".mc", ".ps2", ".raw", ".gci", ".brm", ".zip"];
    private const string Cartridge = "memory.zip", List = "server.json", Kept = "kept";
    private const long AtOnce = 2 << 20, MostMemory = 64 << 20;
    private readonly IServer _server;
    private readonly RetroSettings _settings;
    private readonly Library _library;
    private readonly string _data;
    private readonly Action<string> _log;
    private readonly Action<Action> _later;
    private readonly Func<string?> _profile;
    /// <summary>Ends as soon as somebody else is here, since the server then answers with their saves.</summary>
    private volatile CancellationTokenSource _same = new();
    private string? _whose;
    private readonly CancellationTokenSource _end = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = [];
    private readonly ConcurrentDictionary<string, string> _news = [];
    private volatile string? _playing;
    private string? _title;
    private bool _supported = true, _online, _sending, _again;

    /// <summary>The saves of a game are others now, or who can have them. On the interface thread.</summary>
    public event Action? Changed;

    public SaveSync(IServer server, RetroSettings settings, Library library, string data, Action<string> log, Action<Action> later, Func<string?>? profile = null)
    {
        (_server, _settings, _library, _data, _log, _later, _profile) = (server, settings, library, data, log, later, profile ?? (() => null));
        Shares = new(server, settings, data, log, later, () => Me, () => _same.Token) { Own = Own };
        Shares.Changed += () => Changed?.Invoke();
        _server.Changed += OnServer;
        _server.Heard += OnHeard;
        _library.Changed += OnLibrary;
        OnServer();
    }

    // ---- Whose ----

    private string? Me => _server.Joined ? _server.Me?.Id ?? _settings.Person : null;

    /// <summary>There is a choice between one's own and those of everybody.</summary>
    public bool Offers(Game g) => _supported && g.Console.Moments && Me is not null && _server.Id is not null;
    public string Title => _server.Title;

    /// <summary>This game goes on with the saves of everybody.</summary>
    public bool Together(Game g) => Offers(g) && !Shares.Supported && (_settings.Games.GetValueOrDefault(g.Id)?.Together ?? _settings.SavesTogether);

    public void Choose(Game g, bool together)
    {
        _settings.Of(g).Together = together;
        _settings.Save();
        _news.TryRemove(g.Id, out _);
        Changed?.Invoke();
        _ = Sync(g);
    }

    /// <summary>The saves this game goes on with: a shared one, or one's own.</summary>
    public Saves Of(Game g) => Offers(g) && Shares.Line(g) is { } id ? Shares.At(g, id) : Own(g);
    /// <summary>One's own, with all slots. With an older server, those of everybody when that was chosen.</summary>
    public Saves Own(Game g) => Of(g, Together(g));

    /// <summary>The saves on the server that people share by name.</summary>
    public Shares Shares { get; }
    /// <summary>The saves of this game can be shared. What a Macintosh has written on its disks doesn't go along, so its saved places would not fit.</summary>
    public bool Shareable(Game g) => Offers(g) && Shares.Supported && !Shares.Closed && g.Console.Id != Mac.Id;

    /// <summary>The first person on this PC has the saves that were there before. Each other one has a folder of their own.</summary>
    private Saves Of(Game g, bool together)
    {
        var folder = together ? Path.Combine(_data, "together", _server.Id!, g.Id)
            : _profile() is { } profile ? Path.Combine(_data, "people", In(profile), g.Id)
            : Me is { } me && _settings.SavesOf is { } first && me != first ? Path.Combine(_data, "people", me, g.Id)
            : Path.Combine(_data, "games", g.Id);
        var saves = new Saves(folder);
        if (Offers(g)) { saves.Far = Read(saves, together).Items; saves.Bring = slot => Bring(g, together, saves, slot); saves.Forget = slot => Forget(together, saves, slot); }
        return saves;
    }

    /// <summary>The folder of a profile that isn't the first one. Whoever had one before there were profiles goes on with it. It never changes after that, so no save has to move.</summary>
    private string In(string profile)
    {
        if (_settings.SavesIn is { } known) return known;
        var one = Me is { } me && me != _settings.SavesOf && Directory.Exists(Path.Combine(_data, "people", me)) ? me : "p-" + profile;
        // Without a server it could still turn out to be somebody who was here before.
        if (Me is not null || Directory.Exists(Path.Combine(_data, "people", one))) _settings.SavesIn = one;
        return one;
    }

    /// <summary>Another profile is in use, with its settings. On the interface thread.</summary>
    public void Rebind()
    {
        Another();
        _news.Clear();
        OnServer();
    }

    private void Another()
    {
        _whose = _server.Me?.Id;
        Shares.Forget();
        var was = _same;
        _same = new();
        was.Cancel();
    }

    /// <summary>What somebody should know about the saves of a game, such as that somebody else plays with them now.</summary>
    public string? News(Game g) => _news.GetValueOrDefault(g.Id)
        ?? (Shares.Line(g) is { } id && Shares.Known(g).Find(s => s.Id == id)?.Now.FirstOrDefault(p => p != Me && _server.People.Any(o => o.Id == p && o.Online)) is { } now ? $"{_server.People.First(p => p.Id == now).Name} is playing this save right now." : null)
        ?? (Together(g) && _server.People.FirstOrDefault(p => p.Online && p.Id != Me && p.Doing == Doing(g)) is { } other ? $"{other.Name} is playing this game with the shared saves right now." : null);

    private static string Doing(Game g) => "Playing " + (g.Title.Length > 60 ? g.Title[..60].Trim() : g.Title);

    // ---- When ----

    private void OnServer()
    {
        var came = _server.Me?.Id != _whose;
        if (came) Another();
        if (_server.Joined && _server.Me?.Id is { } me && _server.Id is { } id)
        {
            // Saves from before belong to whoever was here first. After a change of server, or when they are gone from it, to whoever is here now.
            var first = _profile() is not null ? _settings.SavesOf : _settings.SavesOf is { } was && _settings.SavesServer == id && _server.People.Any(p => p.Id == was) ? was : me;
            var on = _profile() is not null ? _settings.SavesServer : id;
            if ((_settings.Person, _settings.SavesOf, _settings.SavesServer) != (me, first, on)) { (_settings.Person, _settings.SavesOf, _settings.SavesServer) = (me, first, on); _settings.Save(); }
        }
        if (_server.Online != _online)
        {
            _online = _server.Online;
            if (_online) { _supported = true; Say(); _ = SendAll(); }
        }
        else if (came && _online && _whose is not null) _ = SendAll();
        Changed?.Invoke();
    }

    private void OnLibrary() => _later(() => _ = SendAll());

    private void OnHeard(Live m)
    {
        Shares.Heard(m, Find);
        if (m.Kind != "saves" || m.Text?.Split('/') is not [var set, var id] || _library.Games.FirstOrDefault(g => g.Id == id) is not { } g) return;
        if (Together(g) == (set == "all")) _ = Sync(g);
    }

    private Game? Find(string id) => _library.Games.FirstOrDefault(g => g.Id == id);

    /// <summary>
    /// Asks whether the server knows shared saves by now. Games that went on with the one set of everybody then go on with the shared save that the
    /// server makes of it. What was not sent yet goes there first.
    /// </summary>
    public async Task Meet()
    {
        if (Shares.Supported || !_server.Online || _playing is not null || _server.Id is null || !await Shares.Knows() || _playing is not null) return;
        var ct = _same.Token;
        var all = Shares.Closed ? [] : _library.Games.Where(g => Together(g) && (_settings.Games.ContainsKey(g.Id) || Directory.Exists(Of(g, true).Folder))).ToList();
        foreach (var g in all) if (Directory.Exists(Of(g, true).Folder)) await Sync(g, true);
        if (ct.IsCancellationRequested || !_server.Online) return;
        Shares.Remember();
        foreach (var g in all) if (await Shares.Look(g) && Shares.Known(g).Find(s => s.Id == "set-auto") is { } now) Shares.Use(g, now.Id);
        Changed?.Invoke();
    }

    /// <summary>What was saved while the server was away.</summary>
    private async Task SendAll()
    {
        if (!_server.Online) return;
        if (_sending) { _again = true; return; } // The server may have been away in between.
        (_sending, _again) = (true, false);
        var same = _same;
        try
        {
            await Meet();
            await Shares.SendAll(Find, () => _playing);
            foreach (var g in _library.Games.Where(g => _settings.Games.ContainsKey(g.Id)).ToList())
            {
                if (_end.IsCancellationRequested || !_server.Online || same != _same) return;
                if (!Offers(g)) continue;
                foreach (var together in new[] { false, true })
                    if (await Task.Run(() => Directory.Exists(Of(g, together).Folder) && Unsent(g, together))) await Sync(g, together);
            }
        }
        catch (Exception e) when (Shared.IsTrouble(e)) { _log($"the saves could not be compared with the server: {e.Message}"); }
        finally { _sending = false; }
        if ((_again || same != _same) && !_end.IsCancellationRequested) _ = SendAll(); // Those of whoever came meanwhile.
    }

    private bool Unsent(Game g, bool together)
    {
        var saves = Of(g, together);
        var known = Read(saves, together).Items;
        var here = Here(saves);
        return here.Any(h => !known.TryGetValue(h.Key, out var k) || k.Stamp != h.Value) || known.Any(k => !k.Value.Away && !here.ContainsKey(k.Key));
    }

    /// <summary>A game begins: the newest saves are brought here, unless that takes too long. Until <see cref="Ended"/>, none is changed under it.</summary>
    /// <param name="part">How much of a shared save is here.</param>
    /// <returns>Why the game can't be played with these saves, or null.</returns>
    public async Task<string?> Begin(Game g, Action<double>? part = null)
    {
        _title = Doing(g);
        Say();
        (_line, _before) = (Offers(g) ? Shares.Line(g) : null, _settings.Of(g).Seconds);
        if (_line is { } id)
        {
            if (await Shares.Begin(g, id, part) is { } wrong) { (_line, _title) = (null, null); Say(); return wrong; }
        }
        else if (Offers(g) && _server.Online)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
            wait.CancelAfter(8000);
            await Sync(g, Together(g), wait.Token);
        }
        _playing = g.Id;
        _news.TryRemove(g.Id, out _);
        return null;
    }
    private string? _line;
    private long _before;

    /// <summary>It is over, and all of it has been written.</summary>
    /// <param name="with">Who else held a controller.</param>
    public void Ended(Game g, IReadOnlyCollection<string>? with = null)
    {
        // Written down before anything else can send it.
        if (_line is { } played) try { Shares.Played(g, played, Math.Max(0, _settings.Of(g).Seconds - _before), with ?? []); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _log($"the time of a shared save can't be written: {e.Message}"); }
        (_playing, _title) = (null, null);
        Say();
        // The slots are one's own also while a shared save is played.
        var id = _line;
        _line = null;
        _ = id is not null ? Both() : Alone();
        async Task Alone() { await Sync(g); if (_server.Online) await Meet(); } // The server may have been updated meanwhile.
        async Task Both() { await Task.Run(() => Shares.Ended(g, id)); await Sync(g); }
    }
    /// <summary>The saved place could not be loaded.</summary>
    public void Broke(Game g) { if (_line is { } id) Shares.Broke(g, id); }

    private void Say() { if (_server.Online) _server.Say(new Live("doing") { Text = _title }); }

    // ---- What is where ----

    /// <summary>What is known about one save: which version of it is here, and what the files were like then.</summary>
    internal sealed record Known(string Rev, string Stamp, long Time, long Size, string By, string? Note, bool Away = false);
    private sealed record Listed(string Of, Dictionary<string, Known> Items);

    private Listed Read(Saves saves, bool together)
    {
        var of = $"{_server.Id}/{(together ? "all" : Me)}";
        try
        {
            var file = Path.Combine(saves.Folder, List);
            if (File.Exists(file) && JsonSerializer.Deserialize<Listed>(File.ReadAllText(file)) is { } was && was.Of == of) return was;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return new(of, []);
    }

    private static void Write(Saves saves, Listed all)
    {
        var file = Path.Combine(saves.Folder, List);
        File.WriteAllText(file + ".new", JsonSerializer.Serialize(all));
        File.Move(file + ".new", file, true);
    }

    internal static string Stamp(params string[] files) => string.Join('|', files.Where(File.Exists).Select(f => new FileInfo(f)).Select(f => $"{f.Length}:{f.LastWriteTimeUtc.Ticks}"));
    internal static string Rev(byte[] all) => Convert.ToHexStringLower(SHA256.HashData(all), 0, 12);

    internal static List<string> MemoryOf(string folder) => !Directory.Exists(folder) ? [] : [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .Where(f => (Memory.Contains(Path.GetExtension(f).ToLowerInvariant()) || OfWii(Path.GetRelativePath(folder, f))) && !Path.GetRelativePath(folder, f).StartsWith(Kept, StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

    /// <summary>The Wii has a disk with a folder for each game, whose saves can be called anything.</summary>
    internal static bool OfWii(string file) => file.Replace('\\', '/') is var f && f.StartsWith("User/Wii/title/0001", StringComparison.OrdinalIgnoreCase) && f.Contains("/data/", StringComparison.OrdinalIgnoreCase);

    /// <summary>What is in the folder, by the names on the server, each with what its files are like.</summary>
    private static Dictionary<string, string> Here(Saves saves)
    {
        var all = new Dictionary<string, string>();
        foreach (var slot in Slots()) if (File.Exists(saves.File(slot))) all[slot + ".state"] = Stamp(saves.File(slot), saves.DiscFile(slot));
        if (MemoryOf(saves.Folder) is { Count: > 0 } files) all[Cartridge] = Stamp([.. files]);
        return all;
    }

    private static IEnumerable<string> Slots() => Enumerable.Range(1, Saves.Slots).Select(n => n.ToString()).Prepend("auto");
    private static string SlotOf(string name) => name[..name.IndexOf('.')];

    /// <summary>The name of the file with the game is left out, since another PC can have another one.</summary>
    private static string Inside(string folder, string file) => Path.GetDirectoryName(file) == folder.TrimEnd('\\') ? "game" + Path.GetExtension(file).ToLowerInvariant() : Path.GetRelativePath(folder, file).Replace('\\', '/');

    internal static (string Rev, byte[] What) Pack(Saves saves, string name)
    {
        lock (saves.Gate)
        {
            if (name != Cartridge) { var state = File.ReadAllBytes(saves.File(SlotOf(name))); return (Rev(state), state); }
            var files = MemoryOf(saves.Folder);
            if (files.Sum(f => new FileInfo(f).Length) > MostMemory) throw new InvalidDataException("Its memory is too large.");
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var all = new MemoryStream();
            using (var zip = new ZipArchive(all, ZipArchiveMode.Create, true))
                foreach (var f in files.DistinctBy(f => Inside(saves.Folder, f)))
                {
                    // The emulator has it open while the game runs.
                    using var from = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    var b = new byte[from.Length];
                    from.ReadExactly(b);
                    hash.AppendData(Encoding.UTF8.GetBytes(Inside(saves.Folder, f) + "\n" + b.Length + "\n"));
                    hash.AppendData(b);
                    using var to = zip.CreateEntry(Inside(saves.Folder, f), CompressionLevel.Fastest).Open();
                    to.Write(b);
                }
            return (Convert.ToHexStringLower(hash.GetHashAndReset(), 0, 12), all.ToArray());
        }
    }

    // ---- Comparing ----

    public Task Sync(Game g) => Sync(g, Together(g));

    private async Task Sync(Game g, bool together, CancellationToken ct = default)
    {
        var same = _same;
        // While the server still has somebody else here, it would compare their saves with these.
        if (!Offers(g) || !_server.Online || _server.Me is null || _server.Me.Id != _whose) return;
        var saves = Of(g, together);
        var gate = _gates.GetOrAdd(saves.Folder, _ => new(1));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct, _end.Token, same.Token);
        var changed = false;
        try
        {
            await gate.WaitAsync(stop.Token);
            try { changed = await Task.Run(() => Compare(g, together, saves, stop.Token), stop.Token); }
            finally { gate.Release(); }
        }
        catch (ServerRefused e) when (e.Status == HttpStatusCode.NotFound) { _supported = false; changed = true; } // An older server.
        catch (OperationCanceledException) { }
        catch (Exception e) when (Shared.IsTrouble(e) || e is InvalidDataException) { _log($"the saves of {g.Title} could not be compared with the server: {e.Message}"); }
        if (changed && !_end.IsCancellationRequested) _later(() => Changed?.Invoke());
    }

    private string At(Game g, bool together, string? name = null) => $"v1/saves/{(together ? "all" : "mine")}/{g.Id}" + (name is null ? "" : "/" + name);

    private async Task<bool> Compare(Game g, bool together, Saves saves, CancellationToken ct)
    {
        var far = (await _server.Ask<List<SharedSave>>(HttpMethod.Get, At(g, together), null, ct).ConfigureAwait(false)).ToDictionary(s => s.Name);
        ct.ThrowIfCancellationRequested();
        var list = Read(saves, together);
        var known = list.Items;
        var changed = false;
        foreach (var name in Slots().Select(s => s + ".state").Append(Cartridge))
        {
            ct.ThrowIfCancellationRequested();
            var here = Here(saves);
            var (stamp, there, was) = (here.GetValueOrDefault(name), far.GetValueOrDefault(name), known.GetValueOrDefault(name));
            // Under a running game only what it has saved into a slot is sent.
            var running = _playing == g.Id && name is "auto.state" or Cartridge;
            if (running) continue;
            var mine = stamp is null ? was is { Away: false } : was is null || was.Away || was.Stamp != stamp;
            var theirs = there?.Rev != was?.Rev;
            if (!mine && !theirs) continue;
            var packed = mine && stamp is not null ? Pack(saves, name) : default;
            if (packed.Rev is not null && packed.Rev == there?.Rev) { known[name] = Of(there, stamp!); Write(saves, list); changed = true; continue; }
            if (packed.Rev is not null && packed.Rev == was?.Rev && theirs) mine = false; // Only written again.
            if (mine && theirs && stamp is not null && there is not null) { Aside(g, saves, name, there, far, known); mine = false; }
            else if (mine && stamp is null && theirs) mine = false; // Deleted here, but saved again elsewhere.
            if (mine && stamp is not null)
            {
                if (await Send(g, together, saves, name, packed.Rev!, packed.What, there, far, ct).ConfigureAwait(false) is not { } sent) continue; // Somebody was faster. The next time sorts it out.
                (known[name], far[name]) = (Of(sent, stamp), sent);
            }
            else if (mine)
            {
                if (there is not null) await _server.Ask<JsonElement>(HttpMethod.Delete, $"{At(g, together, name)}?had={there.Rev}", null, ct).ConfigureAwait(false);
                if (far.GetValueOrDefault(Picture(name)) is { } picture) await _server.Ask<JsonElement>(HttpMethod.Delete, $"{At(g, together, picture.Name)}?had={picture.Rev}", null, ct).ConfigureAwait(false);
                known.Remove(name);
                far.Remove(name);
            }
            else if (there is null) { Drop(saves, name); known.Remove(name); }
            else await Take(g, together, saves, name, there, far.GetValueOrDefault(Picture(name)), known, ct).ConfigureAwait(false);
            changed = true;
            Write(saves, list);
        }
        saves.Far = known;
        return changed;
    }

    private static Known Of(SharedSave s, string stamp, bool away = false) => new(s.Rev, stamp, s.Time, s.Size, s.By, s.Note, away);
    private static string Picture(string name) => name == Cartridge ? "" : SlotOf(name) + ".png";

    /// <summary>Somebody went on from the same place. What is here moves to an empty slot, from where it is sent like any other.</summary>
    private void Aside(Game g, Saves saves, string name, SharedSave there, Dictionary<string, SharedSave> far, Dictionary<string, Known> known)
    {
        lock (saves.Gate)
        {
            if (name != Cartridge && Slots().FirstOrDefault(s => s != "auto" && !File.Exists(saves.File(s)) && !far.ContainsKey(s + ".state") && !known.ContainsKey(s + ".state")) is { } free)
            {
                saves.Move(SlotOf(name), free);
                _news[g.Id] = $"{there.By} saved newer progress. {(name == "auto.state" ? "Your automatic save" : $"Your slot {SlotOf(name)}")} was moved to slot {free}.";
                return;
            }
            // What the cartridge remembers is in the place as well, so this is only to be safe.
            var to = Directory.CreateDirectory(Path.Combine(saves.Folder, Kept, DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss"))).FullName;
            foreach (var f in name == Cartridge ? MemoryOf(saves.Folder) : [saves.File(SlotOf(name))]) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
        }
    }

    private static void Drop(Saves saves, string name)
    {
        if (name != Cartridge) { saves.Delete(SlotOf(name)); return; }
        lock (saves.Gate) foreach (var f in MemoryOf(saves.Folder)) File.Delete(f);
    }

    /// <summary>Null when somebody else saved there first.</summary>
    private async Task<SharedSave?> Send(Game g, bool together, Saves saves, string name, string rev, byte[] what, SharedSave? there, Dictionary<string, SharedSave> far, CancellationToken ct)
    {
        try
        {
            var time = (name == Cartridge ? DateTime.UtcNow : File.GetLastWriteTimeUtc(saves.File(SlotOf(name)))).Ticks;
            // The picture first, so that no place is there without its own.
            if (Picture(name) is { Length: > 0 } picture && saves.PictureFile(SlotOf(name)) is var file && File.Exists(file))
            {
                var b = await File.ReadAllBytesAsync(file, ct).ConfigureAwait(false);
                await Put(picture, Rev(b), b, far.GetValueOrDefault(picture)?.Rev).ConfigureAwait(false);
                far[picture] = new(picture, Rev(b), b.Length, time, "");
            }
            var note = name == Cartridge ? null : saves.Disc(SlotOf(name)) is > 0 and var disc ? disc.ToString() : null;
            await Put(name, rev, what, there?.Rev, note).ConfigureAwait(false);
            return new(name, rev, what.Length, time, _server.Me?.Name ?? "", note);

            Task Put(string to, string r, byte[] b, string? had, string? n = null) => _server.Write($"{At(g, together, to)}?rev={r}&had={had}&time={time}" + (n is null ? "" : "&note=" + n), new MemoryStream(b), ct);
        }
        catch (ServerRefused e) when (e.Status == HttpStatusCode.Conflict) { return null; }
    }

    private async Task Take(Game g, bool together, Saves saves, string name, SharedSave there, SharedSave? picture, Dictionary<string, Known> known, CancellationToken ct)
    {
        if (name == Cartridge)
        {
            var all = await Get(g, together, there, ct).ConfigureAwait(false);
            Unpack(saves, all);
            known[name] = Of(there, Here(saves).GetValueOrDefault(name) ?? "");
            return;
        }
        var slot = SlotOf(name);
        var png = picture is null ? null : await Get(g, together, picture, ct).ConfigureAwait(false);
        // Large ones come when somebody wants to go there.
        var state = slot == "auto" || there.Size <= AtOnce ? await Get(g, together, there, ct).ConfigureAwait(false) : null;
        saves.Put(slot, state, png, int.TryParse(there.Note, out var disc) ? disc : 0, new DateTime(there.Time, DateTimeKind.Utc));
        known[name] = Of(there, Here(saves).GetValueOrDefault(name) ?? "", state is null);
    }

    /// <summary>Replaces what the game itself has saved. Nothing else than such files is taken.</summary>
    internal static void Unpack(Saves saves, byte[]? all)
    {
        lock (saves.Gate)
        {
            // It is looked at as a whole before anything goes.
            var files = new List<(string To, byte[] What)>();
            if (all is not null)
            {
                using var zip = new ZipArchive(new MemoryStream(all));
                foreach (var e in zip.Entries)
                {
                    var to = Path.GetFullPath(Path.Combine(saves.Folder, e.FullName));
                    if (!to.StartsWith(Path.GetFullPath(saves.Folder) + "\\", StringComparison.OrdinalIgnoreCase) || !Memory.Contains(Path.GetExtension(to).ToLowerInvariant()) && !OfWii(Path.GetRelativePath(saves.Folder, to))) continue;
                    using var from = e.Open();
                    var b = new MemoryStream();
                    from.CopyTo(b);
                    files.Add((to, b.ToArray()));
                }
            }
            Directory.CreateDirectory(saves.Folder);
            foreach (var f in MemoryOf(saves.Folder)) File.Delete(f);
            foreach (var (to, what) in files) { Directory.CreateDirectory(Path.GetDirectoryName(to)!); File.WriteAllBytes(to, what); }
        }
    }

    // ---- Backups of what the game itself saves ----

    /// <summary>The backups, the newest first, by the names of their folders.</summary>
    internal static List<(string Name, DateTime When)> Backups(Saves saves) => Path.Combine(saves.Folder, Kept) is var all && Directory.Exists(all)
        ? [.. Directory.GetDirectories(all).Where(d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Any(f => Memory.Contains(Path.GetExtension(f).ToLowerInvariant()) || OfWii(Path.GetRelativePath(d, f)))).Select(d => (Path.GetFileName(d), Directory.GetCreationTime(d))).OrderByDescending(d => d.Item1)] : [];

    /// <summary>Keeps a memory as a backup, and gives its name.</summary>
    internal static string SetAside(Saves saves, byte[] memory)
    {
        lock (saves.Gate)
        {
            string name;
            for (var n = 0; Directory.Exists(Path.Combine(saves.Folder, Kept, name = DateTime.Now.AddSeconds(n).ToString("yyyy-MM-dd HH.mm.ss"))); n++) { }
            Unpack(new Saves(Path.Combine(saves.Folder, Kept, name)), memory);
            return name;
        }
    }

    /// <summary>A backup becomes what the game goes on with. What it had until now becomes a backup.</summary>
    internal static void BringBack(Saves saves, string name)
    {
        lock (saves.Gate)
        {
            var from = new Saves(Path.Combine(saves.Folder, Kept, name));
            var what = Pack(from, Cartridge).What;
            if (MemoryOf(saves.Folder).Count > 0) SetAside(saves, Pack(saves, Cartridge).What);
            Unpack(saves, what);
            Directory.Delete(from.Folder, true);
        }
    }
    internal static void DropBackup(Saves saves, string name) { lock (saves.Gate) if (Directory.Exists(Path.Combine(saves.Folder, Kept, name))) Directory.Delete(Path.Combine(saves.Folder, Kept, name), true); }

    private async Task<byte[]> Get(Game g, bool together, SharedSave s, CancellationToken ct)
    {
        await using var from = await _server.Read($"{At(g, together, s.Name)}?rev={s.Rev}", 0, null, ct).ConfigureAwait(false);
        using var all = new MemoryStream();
        await from.CopyToAsync(all, ct).ConfigureAwait(false);
        return all.Length == s.Size ? all.ToArray() : throw new IOException("A save did not arrive whole.");
    }

    /// <summary>Fetches a place that was only listed until now. Not on the interface thread.</summary>
    private void Bring(Game g, bool together, Saves saves, string slot)
    {
        var list = Read(saves, together);
        if (!list.Items.TryGetValue(slot + ".state", out var k) || !k.Away) return;
        try
        {
            var state = Get(g, together, new(slot + ".state", k.Rev, k.Size, k.Time, k.By, k.Note), _same.Token).GetAwaiter().GetResult();
            saves.Put(slot, state, null, int.TryParse(k.Note, out var disc) ? disc : 0, new DateTime(k.Time, DateTimeKind.Utc));
            list.Items[slot + ".state"] = k with { Away = false, Stamp = Here(saves).GetValueOrDefault(slot + ".state") ?? "" };
            Write(saves, list);
        }
        catch (Exception e) when (Shared.IsTrouble(e)) { _log($"a save of {g.Title} can't be fetched: {e.Message}"); }
    }

    /// <summary>One that was only listed has no file whose absence would tell that it was deleted.</summary>
    private void Forget(bool together, Saves saves, string slot)
    {
        var list = Read(saves, together);
        if (!list.Items.TryGetValue(slot + ".state", out var k)) return;
        saves.Far[slot + ".state"] = list.Items[slot + ".state"] = k with { Away = false, Stamp = "" };
        Write(saves, list);
    }

    /// <summary>Copies a place from the saves in use to the other ones, into an empty slot. Gives that, or null when all are full.</summary>
    public async Task<string?> Give(Game g, string slot)
    {
        var (from, together) = (Of(g), !Together(g));
        await Sync(g, together);
        var to = Of(g, together);
        var free = Slots().FirstOrDefault(s => s != "auto" && to.When(s) is null);
        if (free is null || !await Task.Run(() => from.Copy(slot, to, free))) return null;
        await Sync(g, together);
        return free;
    }

    public void Dispose()
    {
        _end.Cancel();
        _server.Changed -= OnServer;
        _server.Heard -= OnHeard;
        _library.Changed -= OnLibrary;
    }
}
