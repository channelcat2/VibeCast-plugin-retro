using System.IO;
using System.IO.Compression;
using System.IO.Hashing;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace VibeCast.Retro;

/// <summary>What is known about a version of a game, by the checksum of its file. Made by tools/facts.py.</summary>
internal sealed record Fact
{
    [JsonPropertyName("n")] public string Name { get; init; } = "";
    /// <summary>The list says "Sega ???" when it does not know which part of a company it was. Then there is only the publisher.</summary>
    [JsonPropertyName("d")] public string? Developer { get; init => field = Certain(value); }
    [JsonPropertyName("p")] public string? Publisher { get; init => field = Certain(value); }
    private static string? Certain(string? name) => name?.Contains("???") == true ? null : name;
    [JsonPropertyName("g")] public string? Genre { get; init; }
    [JsonPropertyName("y")] public int? Year { get; init; }
    [JsonPropertyName("u")] public int? Players { get; init; }
    [JsonPropertyName("s")] public string? Series { get; init; }
    [JsonPropertyName("h")] public string? Chip { get; init; }
    [JsonPropertyName("t")] public int? Text { get; init; }
    [JsonPropertyName("b")] public int? Box { get; init; }
    [JsonPropertyName("c")] public int? Scene { get; init; }
    [JsonPropertyName("i")] public int? Opening { get; init; }
    [JsonPropertyName("l")] public int? Logo { get; init; }
    /// <summary>The cover in src/data/covers that was made for a game that never had a box.</summary>
    [JsonPropertyName("m")] public string? Made { get; init; }
    /// <summary>1 when it knows a controller with sticks.</summary>
    [JsonPropertyName("a")] public int? Sticks { get; init; }
    // For the arcade: the name of its file, how many buttons it has, what it is played with instead of a stick, whether its screen stands upright, the file
    // of its board or of the game it is another version of, whether it has a disk, and whether the emulator can't play it yet.
    [JsonPropertyName("z")] public string? Set { get; init; }
    [JsonPropertyName("k")] public int? Keys { get; init; }
    [JsonPropertyName("w")] public string? With { get; init; }
    [JsonPropertyName("v")] public int? Upright { get; init; }
    [JsonPropertyName("r")] public string? Parent { get; init; }
    [JsonPropertyName("o")] public int? Disk { get; init; }
    [JsonPropertyName("x")] public int? Unfinished { get; init; }
}

internal sealed class Facts
{
    [JsonPropertyName("texts")] public string[][] Texts { get; init; } = [];
    /// <summary>The names of the pictures there are, in the collection of libretro.</summary>
    [JsonPropertyName("pictures")] public string[] Pictures { get; init; } = [];
    [JsonPropertyName("games")] public Dictionary<string, Fact> Games { get; init; } = [];
    /// <summary>Those that only their name tells.</summary>
    [JsonPropertyName("more")] public Fact[] More { get; init; } = [];
    /// <summary>Files of the arcade that belong to several games, and are none.</summary>
    [JsonPropertyName("parts")] public string[] Parts { get; init; } = [];

    private Dictionary<string, Fact>? _names;
    /// <summary>For files that can only be told by their name.</summary>
    public Fact? Named(string name)
    {
        if (_names is null)
        {
            var all = new Dictionary<string, Fact>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Games.Values.Concat(More)) all.TryAdd(f.Name, f);
            _names = all;
        }
        return _names.GetValueOrDefault(name);
    }

    private Dictionary<string, Fact>? _like;
    /// <summary>The same, when it may be written another way.</summary>
    public Fact? Like(string name)
    {
        if (_like is null)
        {
            var all = new Dictionary<string, Fact>();
            foreach (var f in Games.Values.Concat(More).OrderBy(f => f.Text is null).ThenBy(f => f.Box is null)) all.TryAdd(Dos.Plain(Game.Split(f.Name).Title), f);
            _like = all;
        }
        return _like.GetValueOrDefault(Dos.Plain(name)) ?? (_short ??= _like.GroupBy(l => Short(l.Key)).Where(l => l.Count() == 1).ToDictionary(l => l.Key, l => l.First().Value)).GetValueOrDefault(Short(Dos.Plain(name)));
    }
    private Dictionary<string, Fact>? _short;
    /// <summary>"Larry 1: In the Land of the Lizards" is also written "Larry 1 - Land of the Lizards".</summary>
    private static string Short(string plain) => string.Join(' ', plain.Split(' ').Where(w => w is not ("in" or "of")));

    private Dictionary<string, List<Fact>>? _loose;
    /// <summary>
    /// The game with this name, for a copy whose contents are in no list. Other releases and changed copies are often named
    /// "Mario Party (U) [!]" where the list says "Mario Party (USA)". The name has to be the whole name, so a sequel is never taken for the first part.
    /// </summary>
    public Fact? Alike(string file)
    {
        if (_loose is null)
        {
            var all = new Dictionary<string, List<Fact>>();
            foreach (var f in Games.Values.Concat(More).DistinctBy(f => f.Name))
                foreach (var key in Keys(Game.Split(f.Name).Title)) (all.TryGetValue(key, out var there) ? there : all[key] = []).Add(f);
            _loose = all;
        }
        var (title, tags) = Game.Split(file);
        var land = Regions(tags);
        // Of several versions, the one for the same country, then a finished one, then the one most is known about.
        return Keys(title).Select(_loose.GetValueOrDefault).FirstOrDefault(l => l is not null)?
            .OrderByDescending(f => Regions(Game.Split(f.Name).Tags) is var of && land.Length > 0 ? of.Intersect(land).Count() : of.Contains("USA") ? 1 : 0)
            .ThenBy(f => Regex.IsMatch(f.Name, @"\((Proto|Beta|Demo|Sample|Pirate|Unl)", RegexOptions.IgnoreCase))
            .ThenBy(f => f.Box is null).ThenBy(f => f.Text is null).ThenBy(f => f.Name.Length).First();
    }

    /// <summary>The ways to look a title up, the surest first: as it is written, without "Disney's" or the 1 of a first part, and with its words in any order.</summary>
    private static IEnumerable<string> Keys(string title)
    {
        var plain = Dos.Plain(title);
        if (plain.Length == 0) yield break;
        yield return plain.Replace(" ", "");
        var bare = Regex.Replace(Regex.Replace(plain, "^disney ?s ", ""), "(?<=[a-z]) 1$", "");
        if (bare != plain) yield return bare.Replace(" ", "");
        yield return "~" + string.Join(' ', bare.Split(' ').Order(StringComparer.Ordinal));
        // Programs from the net have their version in the name, and no "&", as in "DiamondsMore2.0.4".
        var loose = string.Concat(Dos.Plain(Regex.Replace(title, @"\s*v?\d+(\.\d+)+\s*$", "")).Split(' ').Where(w => w != "and"));
        if (loose.Length > 5) yield return "+" + loose;
    }

    private static string[] Regions(string tags) => [.. tags.Split(',', StringSplitOptions.TrimEntries).SelectMany<string, string>(t => t switch
    {
        "U" => ["USA"], "E" => ["Europe"], "J" => ["Japan"], "JU" or "UJ" => ["Japan", "USA"], "UE" or "EU" => ["USA", "Europe"], "W" or "JUE" or "World" => ["USA", "Europe", "Japan"],
        "G" => ["Germany"], "F" => ["France"], "S" => ["Spain"], "I" => ["Italy"], "A" => ["Australia"], "K" => ["Korea"], "B" => ["Brazil"],
        "USA" or "Europe" or "Japan" or "Germany" or "France" or "Spain" or "Italy" or "Australia" or "Korea" or "Brazil" => [t], _ => [],
    })];

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Facts>> Read = [];
    /// <summary>Read when it is first asked for, which takes a moment, and then kept.</summary>
    public static Facts Of(GameSystem system) => Read.GetOrAdd(system.Id, id => new(() =>
    {
        using var packed = Assembly.GetExecutingAssembly().GetManifestResourceStream(id + ".json.gz")!;
        using var open = new GZipStream(packed, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<Facts>(open)!;
    })).Value;
}

/// <summary>A game in the person's folder.</summary>
internal sealed record Game(string Id, string Path, string? Inside, uint Crc, long Size)
{
    public GameSystem Console { get; init; } = GameSystem.Snes;
    /// <summary>The name of its file, without the ending.</summary>
    /// <summary>All its discs, when there are several. For those in an archive, see <see cref="Packed"/>.</summary>
    public IReadOnlyList<string> Discs { get; init; } = [];
    public string File => MacPack.Is(Path) ? MacPack.Called(Path) : Console.Id == Dos.Id && !Packed.Is(Path) ? System.IO.Path.GetFileName(Path) : System.IO.Path.GetFileNameWithoutExtension(Inside ?? Path);
    /// <summary>For DOS, what can be started, the likely one first.</summary>
    public IReadOnlyList<string> Programs { get; init; } = [];
    /// <summary>For DOS, see <see cref="Dos.Found"/>.</summary>
    public IReadOnlyList<string> Cards { get; init; } = [];
    /// <summary>For DOS, it came on a CD and not on floppies, see <see cref="Dos.OnCd"/>.</summary>
    public bool Cd { get; init; }
    /// <summary>It is a folder with files of any kind, or a file that the server doesn't take.</summary>
    public bool Stays => Shared.IsFolder(Path) || Console.Id == Dos.Id && !Path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
    public Fact? Fact { get; init; }
    /// <summary>Only its name says which game it is, its contents are in no list.</summary>
    public bool ByName { get; init; }
    /// <summary>The host of the party has it. Here nothing more is known than what it is.</summary>
    public bool Theirs { get; init; }
    public string Title { get; init; } = "";
    /// <summary>Such as "Europe" or "Beta", when the name says so.</summary>
    public string Tags { get; init; } = "";
    public int Players => Fact?.Players ?? 1;
    public bool PlayersKnown => Fact?.Players is not null;
    /// <summary>What it is about, and the article that says so.</summary>
    public (string Text, string? Article) About { get; init; }
    /// <summary>For the order in lists.</summary>
    public string Sort { get; init; } = "";
    public char Letter => Sort.Length > 0 && char.IsAsciiLetter(Sort[0]) ? char.ToUpperInvariant(Sort[0]) : '#';

    /// <param name="serial">The number of a disc.</param>
    /// <param name="discs">All its discs, when there are several.</param>
    /// <param name="of">The console, when more than the ending of the file is known.</param>
    /// <param name="called">What a disc is called that is in no list, when it is not its file that says so.</param>
    public static Game Of(string path, string? inside, uint crc, long size, string? serial = null, IReadOnlyList<string>? discs = null, GameSystem? of = null, string? called = null)
    {
        var system = of ?? GameSystem.OfFile(inside ?? path) ?? GameSystem.Snes;
        var facts = Facts.Of(system);
        var fact = system.Id == Dos.Id ? Best(facts, serial, Split(called ?? "").Title) : system.Id == Mac.Id ? facts.Games.GetValueOrDefault(serial ?? "") ?? Mac.Known(facts, called ?? DiscFile.Called(path)) : !system.Discs ? facts.Games.GetValueOrDefault(crc.ToString("X8")) : (serial is null ? null : facts.Games.GetValueOrDefault(serial)) ?? facts.Named(called ?? DiscFile.Called(path));
        // Games for both handhelds go by either ending.
        if (fact is null && system.Id is "gb" or "gbc" && GameSystem.Of(system.Id == "gb" ? "gbc" : "gb")! is var other && Facts.Of(other).Games.TryGetValue(crc.ToString("X8"), out var there))
            (system, facts, fact) = (other, Facts.Of(other), there);
        var byName = false;
        if (fact is null && system.Id != Dos.Id && system.Id != Mac.Id)
        {
            var file = called ?? DiscFile.Called(inside ?? path);
            fact = facts.Alike(system.Discs ? DiscFile.Part(file).Name : file);
            if (fact is null && system.Id is "gb" or "gbc" && GameSystem.Of(system.Id == "gb" ? "gbc" : "gb")! is var twin && Facts.Of(twin).Alike(file) is { } same)
                (system, facts, fact) = (twin, Facts.Of(twin), same);
            byName = fact is not null;
        }
        var name = fact?.Name ?? called ?? DiscFile.Called(inside ?? path);
        if (discs is { Count: > 1 }) name = DiscFile.Part(name).Name;
        var (title, tags) = Split(name);
        // Which version it is, its file says better than the list.
        if (byName && Split(called ?? DiscFile.Called(inside ?? path)).Tags is { Length: > 0 } own)
            tags = string.Join(", ", own.Split(", ").Where(t => discs is not { Count: > 1 } || !t.StartsWith("Disc ", StringComparison.OrdinalIgnoreCase)).Select(t => t switch { "U" => "USA", "E" => "Europe", "J" => "Japan", _ => t }));
        var g = new Game(crc.ToString("x8"), path, inside, crc, size) { Console = system, Discs = discs ?? [], Fact = fact, ByName = byName, Title = title, Tags = tags, Sort = Regex.Replace(title, @"^(The|A|An) ", "", RegexOptions.IgnoreCase), Cd = system.Id == Dos.Id && Dos.OnCd(path, $"{called} {name}", title, size, discs?.Count ?? 1) };
        return g with { About = fact?.Text is { } t && t < facts.Texts.Length ? (facts.Texts[t][1], facts.Texts[t][0]) : (Sentence(g), null) };
    }

    /// <summary>Its program is the surest sign, but one program can run several games. Then the name tells.</summary>
    private static Fact? Best(Facts facts, string? program, string name)
    {
        var (sure, like) = (program is null ? null : facts.Games.GetValueOrDefault(program), facts.Like(name));
        return sure is null || like is not null && Dos.Plain(Split(sure.Name).Title) != Dos.Plain(name) ? like ?? sure : sure;
    }

    /// <summary>One of the known games, without a file: for tests and for looking at the room.</summary>
    internal static Game Example(GameSystem system, string key) => system.Id == Dos.Id && Facts.Of(system).Games[key] is var known
        ? Of("x" + system.Endings[0], null, Crc32.HashToUInt32(System.Text.Encoding.UTF8.GetBytes(key)), 1, key, null, system, known.Name) : system.Discs
        ? Of("x" + system.Endings[0], null, Crc32.HashToUInt32(System.Text.Encoding.UTF8.GetBytes(key)), 1, key, null, system) : Of("x" + system.Endings[0], null, Convert.ToUInt32(key, 16), 1);

    /// <summary>"Legend of Zelda, The - A Link to the Past (USA) (Rev 1)" is The Legend of Zelda: A Link to the Past, with "USA, Rev 1".</summary>
    internal static (string Title, string Tags) Split(string name)
    {
        var tags = string.Join(", ", Regex.Matches(name, @"[\(\[]([^\)\]]+)[\)\]]").Select(m => m.Groups[1].Value).Where(t => !Regex.IsMatch(t, @"^[!a-z]$|^En(,|$)|^[A-Z][a-z](,[A-Z][a-z])+$")));
        var title = Regex.Replace(name, @"\s*[\(\[].*$", "").Trim();
        if (title.Length == 0) title = name;
        title = Regex.Replace(title, @"^(.+?), (The|A|An|Les|Le|La|Der|Die|Das)(?= - |$)", "$2 $1").Replace('_', ' ');
        // "7th Guest The" lost its comma on the way.
        title = Regex.Replace(title, @"^(.+[^\s,:-]) The$", "The $1");
        return (Regex.Replace(title, " - ", ": "), tags);
    }

    private static string Sentence(Game g)
    {
        if (g.Fact is not { } f) return g.Console.Discs ? "No information is available for this disc." : "No information is available for this game.";
        var kind = f.Genre is { } x ? $"{(x[0] is 'A' or 'E' ? "An" : "A")} {x.ToLowerInvariant()} game" : "A game";
        var by = f.Developer ?? f.Publisher;
        return kind + (by is null ? "" : $" by {by}") + (f.Year is null ? "" : $", from {f.Year}") + ".";
    }

    /// <summary>The file with everything read. For the Super Nintendo without the 512 bytes some copiers put before it.</summary>
    public static byte[] Read(string path, string? inside)
    {
        byte[] all;
        if (inside is null) all = System.IO.File.ReadAllBytes(path);
        else
        {
            using var zip = ZipFile.OpenRead(path);
            var entry = zip.GetEntry(inside) ?? throw new FileNotFoundException(inside);
            if (entry.Length > (GameSystem.OfFile(inside)?.Largest ?? 0)) throw new InvalidDataException("The file is too large for a game.");
            all = new byte[entry.Length];
            using var s = entry.Open();
            s.ReadExactly(all);
        }
        return GameSystem.OfFile(inside ?? path) == GameSystem.Snes && (all.Length & 0x7FFF) == 512 ? all[512..] : all;
    }
}

/// <summary>Finds the games in the folder that was chosen, also in folders inside it, in .zip files and, for discs, in .7z files.</summary>
internal sealed class Library(string data, Action<string> log)
{
    private readonly string _known = Path.Combine(data, "library8.json"); // The ones before knew fewer consoles.
    private Dictionary<string, Known> _files = [];

    internal sealed record Known(long Size, long Time, uint Crc, string? Inside, long Length, string? Serial = null, string? System = null)
    {
        /// <summary>The discs in an archive. Null when it was not looked for any, as versions before did.</summary>
        public List<Packed.Disc>? Packs { get; init; }
        /// <summary>For DOS, see <see cref="Dos.Found"/>.</summary>
        public List<string>? Programs { get; init; }
        public List<string>? Cards { get; init; }
        public bool Cd { get; init; }
        /// <summary>For DOS, by which rules the programs were put in order. Under older ones the game is looked at again. For a file that is no game, see <see cref="DiscFile.Rules"/>.</summary>
        public int Rules { get; init; }
        public bool Old => System == Dos.Id ? Rules != Dos.Rules : Length == 0 && Packs is null && Rules != DiscFile.Rules;
        /// <summary>What was found in a file as it was at this time.</summary>
        internal Known Dated(long size, long time) => this with { Size = size, Time = time, Rules = Length == 0 && Packs is null ? DiscFile.Rules : Rules };
        /// <summary>For DOS, what a CD is called.</summary>
        public string? Label { get; init; }
    }

    public List<Game> Games { get; private set; } = [];
    /// <summary>Starting programs of consoles that lie among the games, by the console.</summary>
    public Dictionary<string, List<string>> Programs { get; private set; } = [];
    public bool Looking { get; private set; }
    /// <summary>Why the folder can't be read, or null.</summary>
    public string? Problem { get; private set; }
    public bool Looked { get; private set; }
    /// <summary>How many files of the folder were looked at, and how many there are. While it is being looked through.</summary>
    public (int Done, int All) Progress { get; private set; }
    /// <summary>On whatever thread the search was started from.</summary>
    public event Action? Changed;

    /// <summary>The games of the VibeCast server, which are in the list too.</summary>
    public Shared? Shared { get; set; }
    /// <summary>Games that are in the folder and on the server as well, by their id. The ones in the folder are played.</summary>
    public HashSet<string> Twice { get; private set; } = [];
    private bool _again;

    public static bool IsGame(string file) => GameSystem.OfFile(file) is not null;

    /// <summary>Looks through these folders and files instead of one folder.</summary>
    public IReadOnlyList<string>? Only { get; init; }

    private static IEnumerable<FileInfo> All(string place, EnumerationOptions how) => System.IO.File.Exists(place) ? [new(place)] : Directory.Exists(place) ? new DirectoryInfo(place).EnumerateFiles("*", how) : [];

    /// <summary>Looks through the folder. Only files that are new or have changed are read.</summary>
    public async Task Look(string? folder)
    {
        if (Looking) { _again = true; return; }
        Looking = true;
        Changed?.Invoke();
        var (games, problem) = await Task.Run(() => Search(folder));
        while (_again) { _again = false; (games, problem) = await Task.Run(() => Search(folder)); }
        (Games, Problem, Looking, Looked) = (games, problem, false, true);
        Changed?.Invoke();
    }

    private (List<Game>, string?) Search(string? folder)
    {
        string? problem = null;
        if (Only is null && folder is not null && !Directory.Exists(folder)) (folder, problem) = (null, "The games folder wasn't found. If it's on another drive or computer, check that it's connected.");
        try { if (_files.Count == 0 && File.Exists(_known)) _files = JsonSerializer.Deserialize<Dictionary<string, Known>>(File.ReadAllText(_known)) ?? []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        var now = new Dictionary<string, Known>(StringComparer.OrdinalIgnoreCase);
        var games = new Dictionary<uint, Game>();
        var discs = new List<(string Path, string Name, Known Known)>();
        var programs = new Dictionary<string, List<string>>();
        var how = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 6, IgnoreInaccessible = true };
        if (folder is not null || Only is not null) try
        {
            var files = (Only ?? [folder!]).SelectMany(p => All(p, how)).DistinctBy(f => f.FullName, StringComparer.OrdinalIgnoreCase).OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase).ToList();
            // Discs that a list names belong to that list.
            var listed = files.Where(f => f.Extension.Equals(".m3u", StringComparison.OrdinalIgnoreCase) && f.Length < 1 << 16).SelectMany(f => { try { return DiscFile.Listed(f.FullName).ToList(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; } })
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            // So do all the files of a game that is a folder.
            var whole = files.Where(f => f.Name.Equals("PS3_DISC.SFB", StringComparison.OrdinalIgnoreCase) || f.Name.Equals("PARAM.SFO", StringComparison.OrdinalIgnoreCase)
                // One that lies in the outermost folder belongs to no folder, or everything else would be a part of it.
                || f.Name.Equals("default.xex", StringComparison.OrdinalIgnoreCase) && !(folder is not null && Path.TrimEndingDirectorySeparator(f.DirectoryName!).Equals(Path.TrimEndingDirectorySeparator(folder), StringComparison.OrdinalIgnoreCase))).Select(f => f.DirectoryName!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            bool Inside(FileInfo file) => whole.Count > 0 && DiscFile.Within(whole.Contains(file.DirectoryName!) && DiscFile.Stands(file.Name) ? Path.GetDirectoryName(file.DirectoryName!)! : file.DirectoryName!, whole);
            files = [.. files.Where(f => !Inside(f) && !listed.Contains(f.FullName))];
            var inner = WiiU.Inner(files);
            if (inner.Count > 0) files.RemoveAll(f => inner.Contains(f.FullName));
            if (Only is null)
            {
                // A game for DOS is a folder as well, whatever lies in there.
                var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var (place, inside) in Dos.Folders(folder!, files))
                    try
                    {
                        if (Folder(place, inside) is not { } k) continue;
                        now[place] = k;
                        if (k.Length == 0) continue;
                        games.TryAdd(k.Crc, Made(place, k));
                        taken.UnionWith(inside.Select(f => f.FullName));
                    }
                    catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException) { log($"Couldn't read {place}: {e.Message}"); }
                if (taken.Count > 0) files.RemoveAll(f => taken.Contains(f.FullName));
            }
            Examine(files);
            foreach (var file in files)
            {
                if (ConsoleFiles.Of(file) is { } console) { (programs.TryGetValue(console, out var p) ? p : programs[console] = []).Add(file.FullName); continue; }
                var zip = Packed.Is(file.Name);
                if (file.Length > (zip ? Packed.Largest : GameSystem.Room(file.Name))) continue;
                try
                {
                    var time = file.LastWriteTimeUtc.Ticks;
                    if (Remembered(file) is not { } k) k = (Arcade.IsDisk(file.FullName) ? new Known(0, 0, 0, null, 0) : GameSystem.OfFile(file.Name)?.Discs == true ? Disc(file.FullName, file.Length) : Examine(file, zip)).Dated(file.Length, time);
                    now[file.FullName] = k;
                    if (k.Length == 0) continue; // A .zip with something else.
                    if (GameSystem.OfFile(file.Name)?.Discs == true || k.Packs is { Count: > 0 }) { discs.AddRange(Found(file.FullName, k)); continue; }
                    games.TryAdd(k.Crc, Made(file.FullName, k));
                }
                catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException) { log($"Couldn't read {file.Name}: {e.Message}"); }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { problem = $"Couldn't read the folder: {e.Message}"; }
        var (twice, theirs) = (new HashSet<string>(), new List<(string Path, Known Known)>());
        foreach (var (path, k) in Shared?.Games(_files) ?? [])
        {
            now[path] = k;
            if (k.Length == 0) continue;
            theirs.Add((path, k));
            if (IsDisc((path, k)))
                foreach (var disc in Found(path, k).ToList()) { if (discs.Any(d => d.Known.Crc == disc.Known.Crc)) twice.Add(disc.Known.Crc.ToString("x8")); discs.Add(disc); }
            else if (!games.TryAdd(k.Crc, Made(path, k))) twice.Add(k.Crc.ToString("x8"));
        }
        foreach (var g in Discs(discs)) games.TryAdd(g.Crc, g);
        Shared?.Theirs = [.. Discs(theirs.Where(IsDisc).SelectMany(t => Found(t.Path, t.Known))).Concat(theirs.Where(t => !IsDisc(t)).Select(t => Made(t.Path, t.Known))).OrderBy(g => g.Sort, StringComparer.CurrentCultureIgnoreCase).ThenBy(g => g.Tags)];
        (_files, Programs, Twice) = (now, programs, twice);
        try { File.WriteAllText(_known, JsonSerializer.Serialize(now)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return ([.. games.Values.OrderBy(g => g.Sort, StringComparer.CurrentCultureIgnoreCase).ThenBy(g => g.Tags)], problem);
    }

    private static Game Made(string path, Known k) => k.System != Dos.Id ? Game.Of(path, k.Inside, k.Crc, k.Length, of: k.System == Arcade.Id ? GameSystem.Of(Arcade.Id) : null)
        : Game.Of(path, null, k.Crc, k.Length, k.Serial, null, GameSystem.Of(Dos.Id), Packed.Is(path) || path.EndsWith(".dosz", StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path)) is var g && k.Cd && !Dos.OnFloppies(g.Title) ? g with { Programs = k.Programs ?? [], Cards = k.Cards ?? [], Cd = true } : g with { Programs = k.Programs ?? [], Cards = k.Cards ?? [] };

    private static Known Made(Dos.Found? f) => f is null ? new(0, 0, 0, null, 0) { Packs = [] } : new(0, 0, f.Sum, null, Math.Max(1, f.Length), f.Fact, Dos.Id) { Packs = [], Programs = f.Programs, Cards = f.Cards, Cd = f.Cd, Rules = Dos.Rules };

    /// <summary>A folder with programs, which is looked at again when a file in it is another one.</summary>
    private Known? Folder(string folder, List<FileInfo> files)
    {
        var (size, time) = (files.Sum(f => f.Length), files.Max(f => f.LastWriteTimeUtc.Ticks) + files.Count);
        if (_files.TryGetValue(folder, out var was) && was.Size == size && was.Time == time && !was.Old) return was;
        // Discs of consoles can have programs beside them as well.
        var other = Dos.Foreign(files.Select(f => f.Name)) || files.Where(f => f.Extension.ToLowerInvariant() is ".cue" or ".iso" or ".chd" or ".gdi" or ".cdi").Take(4).Any(f => DiscFile.Look(f.FullName) is ({ }, _));
        return Made(other ? null : Dos.Folder(folder, files)) with { Size = size, Time = time };
    }

    /// <summary>What an archive has in it besides cartridges: discs, or a game for DOS.</summary>
    internal static Known Archive(string path) => Discs(path) is var discs && (discs.Length > 0 || Packed.IsSeven(path)) ? discs : Made(Dos.Zip(path));

    /// <summary>What is known of a file that has not changed since. An archive in which nothing was found before discs were looked for is new.</summary>
    private Known? Remembered(FileInfo f) => _files.TryGetValue(f.FullName, out var k) && k.Size == f.Length && k.Time == f.LastWriteTimeUtc.Ticks && !k.Old && !(k.Length == 0 && k.Packs is null && Packed.Is(f.Name))
        // Before the games for DOS on CDs were known, nothing was found on them.
        && !(k.Length == 0 && k.Rules != Dos.Rules && (f.Extension.ToLowerInvariant() is ".iso" or ".cue")) ? k : null;

    /// <summary>The disc in a file, or all those in an archive, with their names.</summary>
    private static IEnumerable<(string Path, string Name, Known Known)> Found(string path, Known k) => k.Packs is { Count: > 0 } all
        ? all.Select(d => (Packed.At(path, d.Inside), d.Name, k with { Crc = d.Crc, Length = d.Length, Serial = d.Serial, System = d.System, Packs = null })) : [(path, Path.GetFileNameWithoutExtension(path), k)];

    internal static uint Sum(string name) => Crc32.HashToUInt32(System.Text.Encoding.UTF8.GetBytes(name));

    /// <summary>An archive with discs. Its length is 0 when there are none.</summary>
    internal static Known Discs(string archive) => Packed.Look(archive) is var all && all.Count > 0 ? new(0, 0, all[0].Crc, null, all[0].Length) { Packs = all } : new(0, 0, 0, null, 0) { Packs = [] };

    private static bool IsDisc((string Path, Known Known) f) => GameSystem.OfFile(f.Path)?.Discs == true || f.Known.Packs is { Count: > 0 };

    /// <summary>Several discs are one game, which goes by its first.</summary>
    private static IEnumerable<Game> Discs(IEnumerable<(string Path, string Name, Known Known)> discs)
    {
        var kinds = discs.ToLookup(d => d.Known.System == Dos.Id);
        foreach (var g in kinds[true].GroupBy(d => (Path.GetDirectoryName(d.Path)!.ToUpperInvariant(), d.Known.Crc)))
        {
            // Mostly they are called CD1 and CD2, or after the game with a number.
            var all = g.OrderBy(d => d.Known.Label, StringComparer.OrdinalIgnoreCase).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).DistinctBy(d => d.Known.Label is { Length: > 0 } l ? l : d.Name).ToList();
            var (path, name, k) = all[0];
            yield return Game.Of(path, null, k.Crc, k.Length, k.Serial, all.Count > 1 ? [.. all.Select(d => d.Path)] : null, GameSystem.Of(Dos.Id), name) with { Programs = k.Programs ?? [] };
        }
        foreach (var g in kinds[false].GroupBy(d => DiscFile.Part(d.Name) is { Number: > 0 } p ? $"{d.Known.System} {p.Name}" : d.Path, StringComparer.OrdinalIgnoreCase))
        {
            var all = g.OrderBy(d => DiscFile.Part(d.Name).Number).DistinctBy(d => DiscFile.Part(d.Name).Number).ToList();
            var (path, name, k) = all[0];
            var inside = Packed.Inside(path);
            yield return Game.Of(Packed.File(path), inside, k.Crc, k.Length, k.Serial, all.Count > 1 ? [.. all.Select(d => d.Path)] : null, k.System is { } s ? GameSystem.Of(s) : null, inside is null ? null : name);
        }
    }

    /// <summary>A disc goes by its number, so that it is the same game in any kind of file. Without one it goes by its name.</summary>
    internal static Known Disc(string path, long length)
    {
        if (DiscFile.Look(path) is not ({ } system, var serial))
            return Dos.Disc(path) is ({ } dos, var label) ? Made(dos) with { Packs = null, Label = label } : new(0, 0, 0, null, 0) { Rules = Dos.Rules };
        return new(0, 0, Sum(serial ?? DiscFile.Called(path).ToLowerInvariant()), null, Math.Max(1, length), serial, system);
    }

    /// <summary>Those that are new here, several at a time: after an update that wants to know more about each game, this is all of them.</summary>
    private void Examine(List<FileInfo> files)
    {
        var fresh = files.Where(f => Remembered(f) is null)
            .Where(f => Packed.Is(f.Name) ? f.Length <= 128 << 20 : GameSystem.OfFile(f.Name) is { Discs: false } && f.Length <= GameSystem.Room(f.Name)).Where(f => ConsoleFiles.Of(f) is null).ToList();
        if (fresh.Count < 8) return;
        var (known, done) = (new System.Collections.Concurrent.ConcurrentDictionary<string, Known>(), 0);
        Parallel.ForEach(fresh, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 2, 8) }, f =>
        {
            // What can't be read is tried again below, where it is also said.
            try { known[f.FullName] = Examine(f, Packed.Is(f.Name)).Dated(f.Length, f.LastWriteTimeUtc.Ticks); }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException) { }
            Progress = (Interlocked.Increment(ref done), fresh.Count);
        });
        foreach (var (name, k) in known) _files[name] = k;
    }

    private static Known Examine(FileInfo file, bool zip)
    {
        string? inside = null;
        if (MacPack.Is(file.Name)) return Discs(file.FullName);
        if (file.Extension.Equals(".dosz", StringComparison.OrdinalIgnoreCase)) return Made(Dos.Zip(file.FullName));
        if (zip)
        {
            if (file.Length > 128 << 20 && !Packed.IsSeven(file.FullName))
            {
                using var large = ZipFile.OpenRead(file.FullName);
                if (Arcade.Zip(file, large) is { } board) return board;
            }
            if (file.Length > 128 << 20 || Packed.IsSeven(file.FullName)) return Archive(file.FullName);
            using var z = ZipFile.OpenRead(file.FullName);
            if (z.Entries.Any(e => Packed.IsList(e.Name)) && Discs(file.FullName) is { Length: > 0 } discs) return discs;
            if (Arcade.Zip(file, z) is { } arcade) return arcade;
            if (Dos.Zip(file.FullName, z) is { } dos) return Made(dos);
            inside = z.Entries.FirstOrDefault(e => GameSystem.OfFile(e.Name) is { Discs: false } s && e.Length <= s.Largest)?.FullName;
            if (inside is null) return new(0, 0, 0, null, 0) { Packs = [] };
        }
        var rom = Game.Read(file.FullName, inside);
        var name = inside ?? file.Name;
        // Many other things end in .bin.
        if (Path.GetExtension(name).Equals(".bin", StringComparison.OrdinalIgnoreCase) && (rom.Length < 0x200 || !rom.AsSpan(0x100, 16).StartsWith("SEGA"u8) && !rom.AsSpan(0x100, 16).StartsWith(" SEGA"u8))) return new(0, 0, 0, null, 0) { Packs = zip ? [] : null };
        // The games of the Nintendo 64 are written down in three orders, and known by the one the console has.
        if (GameSystem.OfFile(name)?.Id == "n64" && rom.Length > 4)
        {
            if (rom[0] == 0x37) for (var i = 0; i + 1 < rom.Length; i += 2) (rom[i], rom[i + 1]) = (rom[i + 1], rom[i]);
            else if (rom[0] == 0x40) for (var i = 0; i + 3 < rom.Length; i += 4) (rom[i], rom[i + 1], rom[i + 2], rom[i + 3]) = (rom[i + 3], rom[i + 2], rom[i + 1], rom[i]);
        }
        var crc = Crc32.HashToUInt32(rom);
        if (GameSystem.OfFile(name)?.Id == "nes" && rom.Length > 0x4000 && rom.AsSpan().StartsWith("NES\x1A"u8)) crc = Sum(name, crc, Crc32.HashToUInt32(rom.AsSpan(16)));
        return new(0, 0, crc, inside, rom.Length);
    }

    /// <summary>What stands before a NES game says how its cartridge was built, and is written in several ways. The game itself tells which one it is.</summary>
    /// <param name="bare">The checksum without that.</param>
    internal static uint Sum(string name, uint crc, uint bare) => bare != 0 && GameSystem.OfFile(name)?.Id == "nes" && Facts.Of(GameSystem.Of("nes")!).Games is var known
        && !known.ContainsKey(crc.ToString("X8")) && known.ContainsKey(bare.ToString("X8")) ? bare : crc;
}

/// <summary>What fits a game by itself, and what was chosen instead.</summary>
internal static class Fit
{
    /// <summary>Games made for something else than a controller. Matched with the start of the name.</summary>
    private static readonly string[] Mouse = ["Mario Paint", "Mario to Wario", "Mario & Wario"],
        Scope = ["Super Scope 6", "Nintendo Scope 6", "Battle Clash", "Space Bazooka", "Metal Combat", "Yoshi's Safari", "Yoshi no Road Hunting", "T2: The Arcade Game", "Terminator 2: The Arcade", "X-Zone", "Bazooka Blitzkrieg", "Destructive", "Tin Star", "The Hunt for Red October", "Operation Thunderbolt", "Lamborghini American Challenge"],
        // They draw every other column in another colour and trust the television to mix the two.
        Mixing = ["Kirby's Dream Land 3", "Hoshi no Kirby 3", "Jurassic Park"];
    private static bool Is(Game g, string[] names) => names.Any(n => g.Title.StartsWith(n, StringComparison.OrdinalIgnoreCase));

    public static string Port1(Game g) => g.Console == GameSystem.Snes && Is(g, Mouse) ? "mouse" : "pad";
    public static string Port2(Game g) => g.Console != GameSystem.Snes ? "pad" : Is(g, Scope) ? "scope" : g.Players > 2 ? "multitap" : "pad";
    public static bool Blend(Game g) => Is(g, Mixing);

    /// <summary>
    /// The outermost part of the picture a game never draws nor clears, since a television hid it: left, top, right and bottom. What happens to be in the
    /// memory flickers there. Star Fox 64 stays 8 points away from every side of its 320 by 240, Super Smash Bros. 10. For others see <see cref="Rim"/>.
    /// </summary>
    public static float[]? Unswept(Game g) => g.Console.Id != "n64" ? null
        : Is(g, ["Star Fox 64", "Starfox 64", "StarFox64", "Lylat Wars", "Lylatwars"]) ? [8f / 320, 8f / 240, 8f / 320, 8f / 240]
        : Is(g, ["Super Smash Bros", "Smash Remix", "Nintendo All-Star! Dairantou", "Nintendo All Star! Dairantou"]) ? [10f / 320, 10f / 240, 10f / 320, 10f / 240] : null;

    /// <summary>
    /// For how many pictures of the television each new one of the game stays at least. Drawing takes the emulator no time, so a game that never waited for the
    /// next picture comes to more than the console ever drew, some of which stay twice as long as others. That looks choppy. 1 for all that run evenly.
    /// </summary>
    public static int Even(Game g) => g.Console.Id == "n64" && Is(g, ["Beetle Adventure Racing", "HSV Adventure Racing"]) ? 2 : 1;
    /// <summary>
    /// Games of the Nintendo 64 that stop at the start when the console has been on for less than half a second, which it never was there. The emulator's list
    /// made its processor a third slower than usual for them, so that more time passed: then they mostly started, but BattleTanx came to 12 pictures a second where much
    /// went on. With a later clock they always start, and the processor can be fast enough for the 30 pictures a second they were made for.
    /// </summary>
    public static bool Late(Game g) => g.Console.Id == "n64" && Is(g, ["BattleTanx", "Battle Tanx"]);
    /// <summary>Whether a game of the Nintendo 64 puts its flat pictures together from narrow strips, between which lines are seen when they are drawn finer.</summary>
    public static bool Strips(Game g) => Is(g, ["1080", "N64 1080", "Ten Eighty", "TenEighty"]);

    /// <summary>
    /// What a game of the PlayStation 2 needs besides the list of the emulator, which only has what goes for all settings.
    /// San Andreas packs the colours of its sky by adding large numbers, which only comes out right when the adder of the console is followed exactly: else
    /// there are pieces of pure red and yellow low in the sky. Its glow and colour pass read the picture back while they draw on it: with less than High
    /// the colours are too dark, unscaled buffers give square halos, and the usual offset gives bright and red edges. All compared with drawing in
    /// software. The second processor on a thread of its own takes half of the work off the first one, which the game needs to keep its pace.
    /// Katamari Damacy gets that thread too. The list has the most careful arithmetic for that processor there, and says of no game in the series that it
    /// can't have the thread. It is not known yet from a measurement how much it helps. What was saved without it can be loaded with it.
    /// </summary>
    private static Dictionary<string, string> Own(Game g) => Is(g, ["Gran Turismo 4"]) ? new()
    {
        // The list has the offset Align to Native, which draws a grid of thin lines over a race here when the picture is finer than the console's.
        ["pcsx2_enable_hw_hacks"] = "enabled", ["pcsx2_half_pixel_offset"] = "Special (Texture)",
    } : Is(g, ["Katamari Damacy"]) ? new() { ["pcsx2_mtvu"] = "enabled" } : !Is(g, ["Grand Theft Auto - San Andreas", "Grand Theft Auto San Andreas", "Grand Theft Auto: San Andreas", "GTA San Andreas", "GTA - San Andreas", "GTA: San Andreas"]) ? [] : new()
    {
        ["pcsx2_vu_accurate_addsub"] = "enabled", ["pcsx2_mtvu"] = "enabled", ["pcsx2_blending_accuracy"] = "High", ["pcsx2_native_scaling"] = "Aggressive",
        // This turns off the list's own graphics settings, of which there is only the offset.
        ["pcsx2_enable_hw_hacks"] = "enabled", ["pcsx2_half_pixel_offset"] = "Special (Texture)",
    };

    /// <summary>Whether it is played with a controller that has sticks. Early games of the PlayStation don't answer to one.</summary>
    public static bool Sticks(Game g, GameSettings s) => g.Console.Sticks && (g.Console.Id != "psx" || s.Port1 switch { "sticks" => true, "pad" => false, _ => g.Fact is not { Sticks: null } });
    public static Device First(Game g, GameSettings s) => Myst.Is(g) ? Device.Controller : g.Console.Id == Dos.Id ? s.Port1 switch { "keys" => Device.DosKeys, "mouse" => Device.DosMouse, "gravis" => Device.DosPad, "joystick" => Device.DosJoystick, _ => Device.Controller } : g.Console.Id == "psx" ? Sticks(g, s) ? Device.DualShock : Device.Controller : (s.Port1 ?? Port1(g)) == "mouse" ? Device.Mouse : Device.Controller;
    /// <param name="players">How many can play now. Two need no adapter, and a few games don't like one.</param>
    public static Device Second(Game g, GameSettings s, int players) => g.Console.Id == Dos.Id ? Device.Controller : g.Console.Id == WiiU.Id ? players > 1 ? Device.WiiUPro : Device.None : g.Console != GameSystem.Snes ? First(g, s) : (s.Port2 ?? (Port2(g) == "multitap" && players < 3 ? "pad" : Port2(g))) switch
        { "mouse" => Device.Mouse, "multitap" => Device.Multitap, "scope" => Device.SuperScope, _ => Device.Controller };

    /// <summary>The colours a Game Boy game can have, by the name the emulator has for them.</summary>
    public static readonly (string? Id, string Name)[] Shades =
    [
        (null, "Shades of grey"), ("DMG Green", "Green, the first Game Boy"), ("GB Pocket", "Game Boy Pocket"), ("GB Light", "Game Boy Light"), ("GBC Brown ↑", "Brown"), ("GBC Red ↑A", "Red"), ("GBC Blue ←", "Blue"),
        ("GBC Dark Green →A", "Red and green"), ("GBC Pale Yellow ↓", "Pastel"), ("GBC Reverse →B", "Negative"), ("SGB 1-A", "Super Game Boy"),
    ];

    /// <summary>Pictures worked out ahead by us, for emulators that don't do it themselves.</summary>
    public static int Ahead(Game g, GameSettings s) => g.Console == GameSystem.Snes || g.Console.Solid || g.Console.Computer ? 0 : Math.Clamp(s.Ahead ?? 0, 0, 3);

    /// <summary>How many times finer than the console an emulator draws whose picture grows with that. 0 for the others.</summary>
    public static int Finer(Game g, GameSettings s) => g.Console.Emulator switch
    {
        "pcsx2" => Math.Clamp(s.Sharper ?? 4, 1, 8) switch { 1 => 1, < 4 => 2, < 8 => 4, _ => 8 },
        "xemu" => Math.Clamp(s.Sharper ?? 3, 1, 10),
        "rpcs3" => Math.Clamp(s.Sharper ?? 2, 1, 4),
        "xenia_edge" => Math.Clamp(s.Sharper ?? 2, 1, 3),
        "cemu" => WiiU.Finer(s),
        "dolphin" => Math.Clamp(s.Sharper ?? 3, 1, 8),
        "flycast" => Math.Clamp(s.Sharper ?? 3, 1, 6),
        _ => 0,
    };

    /// <summary>The lines of the console in a picture that was drawn finer. What is more than a television of that time could show is sent to it as 480. 0 when it can't be told.</summary>
    public static int LinesOf(int height, int finer) => finer < 1 ? 0 : (height / finer) switch { < 160 => 0, <= 576 and var lines => lines, _ => 480 };

    /// <param name="players">How many controllers there are.</param>
    /// <param name="intro">The PlayStation shows its own intro when it is turned on or reset.</param>
    public static Dictionary<string, string> Options(Game g, GameSettings s, int players = 1, bool intro = false) => Myst.Is(g) ? Myst.Options(s) : g.Console.Emulator switch
    {
        "dosbox_pure" => new Dictionary<string, string>(SoundCard.For(s.Card, g.Cards.Contains(s.Card ?? "")).Select(o => KeyValuePair.Create(o.Key, o.Value)))
        {
            ["dosbox_pure_savestate"] = "on", ["dosbox_pure_menu_time"] = "3", ["dosbox_pure_on_screen_keyboard"] = "keyboard", ["dosbox_pure_auto_mapping"] = "true", ["dosbox_pure_mouse_input"] = "true", ["dosbox_pure_cycles"] = s.Speed ?? "auto",
            // In software: the other way draws with the graphics card, which only few games are worth.
            ["dosbox_pure_voodoo_perf"] = "1", ["dosbox_pure_aspect_correction"] = "doublescan", ["dosbox_pure_audiorate"] = "48000", ["dosbox_pure_perfstats"] = "none",
            ["dosbox_pure_volume_adlib"] = SoundCard.Music(g, s.Card),
        },
        "minivmac_ii" => Mac.Options(g, s),
        "mesen" => new()
        {
            ["mesen_aspect_ratio"] = "Auto", ["mesen_overscan_up"] = s.AllLines == true ? "None" : "8px", ["mesen_overscan_down"] = s.AllLines == true ? "None" : "8px", ["mesen_ntsc_filter"] = "Disabled",
            ["mesen_nospritelimit"] = s.NoFlicker == true ? "enabled" : "disabled", ["mesen_overclock"] = s.Faster switch { null or <= 100 => "None", <= 150 => "Low", <= 200 => "Medium", <= 300 => "High", _ => "Very High" },
            ["mesen_controllerturbospeed"] = "Disabled", ["mesen_audio_sample_rate"] = "48000",
        },
        "mgba" => new()
        {
            ["mgba_sgb_borders"] = "OFF", ["mgba_use_bios"] = "OFF", ["mgba_gb_colors"] = s.Shades ?? "Grayscale", ["mgba_color_correction"] = s.Vivid == true ? "OFF" : "Auto",
            ["mgba_interframe_blending"] = s.Blend == true ? "mix" : "OFF",
        },
        "mupen64plus_next" => new()
        {
            ["mupen64plus-rdp-plugin"] = "gliden64", ["mupen64plus-rsp-plugin"] = "hle", ["mupen64plus-ThreadedRenderer"] = "False", ["mupen64plus-cpucore"] = "dynamic_recompiler", ["mupen64plus-alt-map"] = "True",
            ["mupen64plus-BilinearMode"] = "3point", ["mupen64plus-aspect"] = "4:3", ["mupen64plus-43screensize"] = Math.Clamp(s.Sharper ?? 4, 1, 9) switch { 1 => "320x240", 2 => "640x480", 3 => "960x720", 4 or 5 => "1280x960", 6 or 7 => "1920x1440", _ => "2880x2160" },
            ["mupen64plus-EnableNativeResFactor"] = "0", ["mupen64plus-MultiSampling"] = "0", ["mupen64plus-FrameDuping"] = "False", ["mupen64plus-astick-deadzone"] = "0", ["mupen64plus-pak1"] = s.Pak ?? "memory", ["mupen64plus-pak2"] = s.Pak ?? "memory", ["mupen64plus-pak3"] = s.Pak ?? "memory", ["mupen64plus-pak4"] = s.Pak ?? "memory",
            ["mupen64plus-EnableTexCoordBounds"] = Strips(g) ? "True" : "False", ["vibecast_even"] = Even(g).ToString(), ["vibecast_seams"] = "1",
            ["vibecast_on"] = Late(g) ? "600" : "0", ["mupen64plus-CountPerOp"] = Late(g) ? "1" : "0",
        },
        "pcsx_rearmed" => new()
        {
            ["pcsx_rearmed_bios"] = "auto", ["pcsx_rearmed_show_bios_bootlogo"] = intro ? "enabled_no_pcsx" : "disabled", ["pcsx_rearmed_region"] = "auto", ["pcsx_rearmed_vibration"] = "enabled",
            ["pcsx_rearmed_multitap"] = players > 2 && g.Players > 2 ? "port 1" : "disabled", ["pcsx_rearmed_neon_enhancement_enable"] = s.Sharper is > 1 ? "enabled" : "disabled", ["pcsx_rearmed_rgb32_output"] = "enabled",
        },
        "pcsx2" => new Dictionary<string, string>(Own(g))
        {
            ["pcsx2_upscale_multiplier"] = Math.Clamp(s.Sharper ?? 4, 1, 8) switch { 1 => "1x (Native)", < 4 => "2x", < 8 => "4x", _ => "8x" }, ["pcsx2_shared_memory_cards"] = "disabled", ["pcsx2_fastboot"] = "enabled",
            ["pcsx2_analog_mode1"] = "enabled", ["pcsx2_analog_mode2"] = "enabled", ["pcsx2_multitap"] = players > 2 && g.Players > 2 ? "port 1" : "disabled",
        },
        "xemu" => new()
        {
            ["xemu_renderer"] = "opengl", ["xemu_surface_scale"] = Math.Clamp(s.Sharper ?? 3, 1, 10).ToString(), ["xemu_anisotropic_filtering"] = s.Sharper == 1 ? "1" : "8", ["xemu_skip_boot_anim"] = "enabled",
            // Its black bars begin half a point too far in, which leaves a line of the picture at the left and the top once it is drawn finer. Only for this game: in others the emulator may move what is right.
            ["xemu_half_pixel_offset"] = g.Title.Contains("Jet Set Radio Future", StringComparison.OrdinalIgnoreCase) ? "enabled" : "disabled",
        },
        "rpcs3" => new()
        {
            ["rpcs3_renderer"] = "vulkan", ["rpcs3_resolution_scale"] = Math.Clamp(s.Sharper ?? 2, 1, 4) * 100 + "", ["rpcs3_shader_mode"] = "async_interpreter", ["rpcs3_anisotropic_filter"] = "16", ["rpcs3_perf_overlay"] = "disabled", ["rpcs3_show_trophy_popups"] = "enabled",
            ["rpcs3_network_enabled"] = "disabled", ["rpcs3_show_rpcn_popups"] = "disabled",
        },
        "xenia_edge" => new()
        {
            // What games ask people is answered by the emulator itself, without a word over the picture.
            ["xenia_graphics_api"] = "d3d12", ["xenia_draw_resolution_scale"] = Math.Clamp(s.Sharper ?? 2, 1, 3).ToString(), ["xenia_anisotropic_filtering"] = "4", ["xenia_dialog_notifications"] = "disabled",
        },
        "cemu" => WiiU.Options(s, players),
        "dolphin" => new Dictionary<string, string>(g.Console.Id == Remote.Id ? Remote.Options(g, s) : [])
        {
            ["dolphin_efb_scale"] = Math.Clamp(s.Sharper ?? 3, 1, 8).ToString(), ["dolphin_osd_enabled"] = "disabled", ["dolphin_log_level"] = "3", ["dolphin_cheats_import"] = "disabled", ["dolphin_shader_compilation_mode"] = "2",
            ["dolphin_max_anisotropy"] = s.Sharper == 1 ? "0" : "4", ["dolphin_aspect_ratio"] = "0", ["dolphin_crop_overscan"] = "enabled", ["dolphin_libretro_vfs_enabled"] = "disabled",
            // Its pictures are shown as soon as they are drawn, two sooner than its console sent them to the television. Only for this game: others may draw on in a picture that is shown.
            ["dolphin_immediate_xfb"] = g.Title.Contains("Double Dash", StringComparison.OrdinalIgnoreCase) ? "enabled" : "disabled",
        },
        "flycast" => new()
        {
            ["reicast_internal_resolution"] = Math.Clamp(s.Sharper ?? 3, 1, 6) switch { 1 => "640x480", 2 => "1280x960", 3 => "1920x1440", < 6 => "2560x1920", _ => "3840x2880" }, ["reicast_anisotropic_filtering"] = s.Sharper == 1 ? "off" : "8",
            ["reicast_region"] = "Default", ["reicast_language"] = "English", ["reicast_broadcast"] = "Default", ["reicast_threaded_rendering"] = "disabled", ["reicast_analog_stick_deadzone"] = "0%", ["reicast_upnp"] = "disabled", ["reicast_dcnet"] = "disabled",
        },
        "mame" => new()
        {
            // An upright screen is drawn upright, and nothing is written down but what the board itself remembers.
            ["mame_rotation_mode"] = "internal", ["mame_thread_mode"] = "disabled", ["mame_softlists_enable"] = "disabled", ["mame_softlists_auto_media"] = "disabled", ["mame_buttons_profiles"] = "enabled",
            ["mame_lightgun_mode"] = "none", ["mame_mouse_enable"] = "disabled", ["mame_throttle"] = "disabled", ["mame_cheats_enable"] = "disabled", ["mame_read_config"] = "disabled", ["mame_write_config"] = "disabled",
        },
        "gearsystem" => new() { ["gearsystem_aspect_ratio"] = "4:3 DAR", ["gearsystem_no_sprite_limit"] = s.NoFlicker == true ? "Enabled" : "Disabled", ["gearsystem_hide_left_bar"] = "Auto" },
        "blastem" => new() { ["blastem_m68k_divider"] = s.Faster switch { null or <= 100 => "7", <= 150 => "5", <= 200 => "4", <= 300 => "3", _ => "2" } },
        _ => Super(g, s),
    };

    private static Dictionary<string, string> Super(Game g, GameSettings s)
    {
        var faster = Math.Clamp(s.Faster ?? 100, 100, 400).ToString();
        return new()
        {
            ["bsnes_aspect_ratio"] = "Auto",
            ["bsnes_ppu_overscan_v"] = s.AllLines == true ? "0" : "8",
            ["bsnes_blur_emulation"] = s.Blend ?? Blend(g) ? "ON" : "OFF",
            ["bsnes_video_filter"] = "None",
            ["bsnes_ppu_fast"] = "ON",
            ["bsnes_ppu_no_sprite_limit"] = s.NoFlicker == true ? "ON" : "OFF",
            ["bsnes_mode7_scale"] = $"{Math.Clamp(s.Sharper ?? 1, 1, 8)}x",
            ["bsnes_run_ahead_frames"] = s.Ahead is > 0 and <= 4 and var n ? n.ToString() : "OFF",
            ["bsnes_cpu_overclock"] = faster, ["bsnes_cpu_sfx_overclock"] = faster, ["bsnes_cpu_sa1_overclock"] = faster,
            ["bsnes_touchscreen_lightgun"] = "ON", ["bsnes_touchscreen_lightgun_superscope_reverse"] = "OFF",
        };
    }
}
