using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>Something that goes to the server: a game with all its files, or a program that a console starts with.</summary>
/// <param name="Files">Each file here, and its path there.</param>
/// <param name="Replaces">Files there that go once these have arrived.</param>
/// <param name="Art">Where its box and its label are from. They go there too.</param>
internal sealed record Parcel(string Id, string Title, GameSystem Console, List<(string From, string To)> Files, long Size, List<string>? Replaces = null, List<string>? Art = null);

/// <summary>Adding to the games of the server, and looking after them.</summary>
internal sealed partial class Shared
{
    /// <summary>The folder there with the programs that consoles start with, one for each console.</summary>
    public const string SystemFolder = "System files";

    /// <summary>Every game on the server, also those that are in one's own folder too.</summary>
    public List<Game> Theirs { get; set; } = [];

    /// <summary>The room there and what may be done. Null when the server does not answer, or is too old for it.</summary>
    public async Task<(SharedRoom? Room, string? Why)> Room()
    {
        if (!_server.Online) return (null, "The VibeCast server isn't responding. Check that it's on.");
        try { return (await _server.Ask<SharedRoom>(HttpMethod.Get, "v1/games/room", null, _end.Token), null); }
        catch (ServerRefused e) when (e.Status == HttpStatusCode.NotFound) { return (null, "The server needs an update. It updates automatically within a few hours. Try again later."); }
        catch (Exception e) when (IsTrouble(e)) { return (null, e is ServerRefused ? e.Message : "The VibeCast server isn't responding. Check that it's on."); }
    }

    /// <summary>What went wrong the last time was read, and is over.</summary>
    public void Fresh() { if (Working is null) Problem = null; }

    // ---- What goes there ----

    /// <summary>A game with its discs, tracks and the picture beside it. Lists come last, when all is there that they name.</summary>
    public static Parcel Pack(Game g)
    {
        var all = Files(g, File.Exists);
        var root = Common(all);
        if (Art.Endings.Select(e => Path.ChangeExtension(g.Path, e)).FirstOrDefault(File.Exists) is { } picture) all.Add(picture);
        // Several files stay together in a folder, so that tracks with the same name don't meet.
        var folder = g.Console.Name + "/" + (all.Count(f => !Art.Endings.Contains(Path.GetExtension(f).ToLowerInvariant())) > 1 ? DiscFile.Part(Path.GetFileNameWithoutExtension(g.Path)).Name.Trim(' ', '.') + "/" : "");
        return new(g.Id, g.Title, g.Console, [.. all.Select(f => (f, folder + Path.GetRelativePath(root, f).Replace('\\', '/')))], all.Sum(f => new FileInfo(f).Length), Art: ArtShelf.Of(g));
    }

    /// <summary>Only what the game is made of, and what each file is called beside the others.</summary>
    internal static List<(string Path, string Name)> Bare(Game g)
    {
        var all = Files(g, File.Exists);
        if (all.Count == 0) return [];
        var root = Common(all);
        return [.. all.Select(f => (f, Path.GetRelativePath(root, f).Replace('\\', '/')))];
    }

    /// <summary>The folder that has them all.</summary>
    private static string Common(List<string> all)
    {
        var root = Path.GetDirectoryName(all[0])!;
        foreach (var f in all) while (!f.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(root) is { } up) root = up;
        return root;
    }

    /// <summary>A program that a console starts with.</summary>
    public static Parcel Pack(string program, string of) => Home(of) is var console ? new(program, Path.GetFileName(program), console, [(program, $"{SystemFolder}/{console.Name}/{Path.GetFileName(program)}")], new FileInfo(program).Length) : null!;
    private static GameSystem Home(string of) => GameSystem.Of(of.Split(' ')[0])!;

    /// <summary>The files a game is known by: one for each disc, or an archive with all of them.</summary>
    private static List<string> Tops(Game g) => g.Discs.Count > 1 ? [.. g.Discs.Select(Packed.File).Distinct(StringComparer.OrdinalIgnoreCase)] : [g.Path];

    private static List<string> Files(Game g, Func<string, bool> there)
    {
        var all = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string path)
        {
            if (!there(path) || !seen.Add(path)) return;
            foreach (var key in DiscFile.Keys(g, path)) Add(key);
            if (DiscFile.IsSheet(path)) foreach (var t in DiscFile.Tracks(path)) Add(t);
            else if (IsList(path)) foreach (var d in DiscFile.Listed(path)) Add(d);
            all.Add(path);
        }
        foreach (var d in Tops(g)) Add(d);
        foreach (var f in Arcade.Beside(g)) Add(f);
        return all;
    }

    /// <summary>What is on its way to the server.</summary>
    public Copying Copy { get; }

    /// <summary>Copies them to the server. They stay here as they are.</summary>
    public Task Send(List<Parcel> parcels) => Copy.Add(parcels);

    // ---- What is there ----

    /// <summary>The files of a game there, with the picture beside it.</summary>
    private List<string> Paths(Game g)
    {
        var all = Parts(g).Select(p => p.File.Path).ToList();
        if (Art.Endings.Select(e => Path.ChangeExtension(g.Path, e)).Select(p => _files.GetValueOrDefault(p)).FirstOrDefault(f => f is not null) is { } picture) all.Add(picture.Path);
        return all;
    }

    /// <summary>The name of its file there, or of the first of several.</summary>
    public string Called(Game g) => DiscFile.Part(Path.GetFileNameWithoutExtension(g.Path)).Name;

    public List<SharedFile> SystemFiles() => [.. _files.Values.Where(f => f.Path.StartsWith(SystemFolder + "/", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f.Path, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>What belongs to no game that can be played here. Not on the interface thread.</summary>
    public List<SharedFile> Others()
    {
        var known = Theirs.SelectMany(g => Paths(g).Concat(Common(g).Select(p => p.File.Path))).Concat(SystemFiles().Select(f => f.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. _files.Values.Where(f => !known.Contains(f.Path)).OrderBy(f => f.Path, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Asks the server to change something. Says why it did not, or null.</summary>
    private async Task<string?> Change(HttpMethod how, string path, object? body)
    {
        try
        {
            await _server.Ask<JsonElement>(how, path, body, _end.Token);
            await Sync();
            return null;
        }
        catch (Exception e) when (IsTrouble(e)) { return e is ServerRefused ? e.Message : "The VibeCast server isn't responding. Check that it's on."; }
    }

    private async Task Look() { await Change(HttpMethod.Post, "v1/games/look", null); Changed?.Invoke(); }

    public Task<string?> Discard(IEnumerable<Game> games) => Discard([.. games.SelectMany(Paths)]);
    public Task<string?> Discard(List<string> files) => Change(HttpMethod.Post, "v1/games/remove", new RemoveAsk([.. files.Distinct()]));
    public Task<string?> BringBack(RemovedFiles r) => Change(HttpMethod.Post, "v1/games/removed/" + r.Id, null);
    public Task<string?> EmptyRemoved() => Change(HttpMethod.Delete, "v1/games/removed", null);
    public async Task<List<RemovedFiles>> Removed()
    {
        try { return await _server.Ask<List<RemovedFiles>>(HttpMethod.Get, "v1/games/removed", null, _end.Token) ?? []; }
        catch (Exception e) when (IsTrouble(e)) { return []; }
    }

    /// <summary>Gives a game another file name. Lists of discs and tracks name the files they need, so those keep theirs.</summary>
    public Task<string?> Rename(Game g, string name) => Moves(g, name) is { Count: > 0 } moves ? Change(HttpMethod.Post, "v1/games/move", new MoveAsk(moves)) : Task.FromResult<string?>(null);

    internal List<FileMove> Moves(Game g, string name)
    {
        var moves = new List<FileMove>();
        var tops = Tops(g);
        foreach (var top in tops)
        {
            var disc = tops.Count > 1 && DiscFile.Part(Path.GetFileNameWithoutExtension(top)).Number is > 0 and var n ? $" (Disc {n})" : "";
            foreach (var p in Art.Endings.Select(e => Path.ChangeExtension(top, e)).Concat(DiscFile.Keys(g, top)).Prepend(top))
                if (_files.TryGetValue(p, out var f) && f.Path[..(f.Path.LastIndexOf('/') + 1)] + name + disc + Path.GetExtension(f.Path) is var to && to != f.Path) moves.Add(new(f.Path, to));
        }
        return moves;
    }

    /// <summary>A game that can only be told by its name is another one under another name, and its saves would stay with the old one.</summary>
    public static bool ByName(Game g) => g.Console.Discs && DiscFile.Called(g.Path).ToLowerInvariant() is var name && (g.Crc == Library.Sum(name) || g.Crc == Library.Sum(name + " (disc 1)"));

    /// <summary>Other games in the same archive, which go where it goes.</summary>
    public List<Game> Beside(IReadOnlyCollection<Game> games) => games.SelectMany(Tops).Where(Packed.Is).ToHashSet(StringComparer.OrdinalIgnoreCase) is { Count: > 0 } all ? [.. Theirs.Where(g => !games.Any(o => o.Id == g.Id) && Tops(g).Any(all.Contains))] : [];

    /// <summary>Puts another copy of a game in the place of one that is there.</summary>
    public Task Replace(Game old, Game with) => Send([Pack(with) with { Title = old.Title, Replaces = Paths(old) }]);

    // ---- What consoles start with ----

    /// <summary>Brings what the server has for a console, when this PC has none itself.</summary>
    public async Task Programs(GameSystem console, CancellationToken ct)
    {
        foreach (var (path, f) in _files.Where(f => f.Value.Path.StartsWith($"{SystemFolder}/{console.Name}/", StringComparison.OrdinalIgnoreCase)).ToList())
            try
            {
                if (_library.Programs.GetValueOrDefault(console.Id)?.Any(p => !_files.ContainsKey(p)) == true && console.Id != "xbox") return;
                await One(path, f, null, ct);
                // Only what it really is, whatever the folder says.
                if (await Task.Run(() => ConsoleFiles.Of(new FileInfo(path)), ct) is not { } of || Home(of) != console) continue;
                var all = _library.Programs.TryGetValue(of, out var p) ? p : _library.Programs[of] = [];
                if (!all.Contains(path)) all.Add(path);
            }
            catch (Exception e) when (IsTrouble(e)) { if (ct.IsCancellationRequested) return; _log($"{f.Path} can't be fetched: {e.Message}"); }
    }
}
