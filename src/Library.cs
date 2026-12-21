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
    [JsonPropertyName("d")] public string? Developer { get; init; }
    [JsonPropertyName("p")] public string? Publisher { get; init; }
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
}

internal sealed class Facts
{
    [JsonPropertyName("texts")] public string[][] Texts { get; init; } = [];
    /// <summary>The names of the pictures there are, in the collection of libretro.</summary>
    [JsonPropertyName("pictures")] public string[] Pictures { get; init; } = [];
    [JsonPropertyName("games")] public Dictionary<string, Fact> Games { get; init; } = [];

    private static readonly Lazy<Facts> Read = new(() =>
    {
        using var packed = Assembly.GetExecutingAssembly().GetManifestResourceStream("snes.json.gz")!;
        using var open = new GZipStream(packed, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<Facts>(open)!;
    });
    public static Facts All => Read.Value;
}

/// <summary>A game in the person's folder.</summary>
internal sealed record Game(string Id, string Path, string? Inside, uint Crc, long Size)
{
    /// <summary>The name of its file, without the ending.</summary>
    public string File => System.IO.Path.GetFileNameWithoutExtension(Inside ?? Path);
    public Fact? Fact { get; init; }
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

    public static Game Of(string path, string? inside, uint crc, long size)
    {
        var fact = Facts.All.Games.GetValueOrDefault(crc.ToString("X8"));
        var name = fact?.Name ?? System.IO.Path.GetFileNameWithoutExtension(inside ?? path);
        var (title, tags) = Split(name);
        var g = new Game(crc.ToString("x8"), path, inside, crc, size) { Fact = fact, Title = title, Tags = tags, Sort = Regex.Replace(title, @"^(The|A|An) ", "", RegexOptions.IgnoreCase) };
        return g with { About = fact?.Text is { } t && t < Facts.All.Texts.Length ? (Facts.All.Texts[t][1], Facts.All.Texts[t][0]) : (Sentence(g), null) };
    }

    /// <summary>"Legend of Zelda, The - A Link to the Past (USA) (Rev 1)" is The Legend of Zelda: A Link to the Past, with "USA, Rev 1".</summary>
    internal static (string Title, string Tags) Split(string name)
    {
        var tags = string.Join(", ", Regex.Matches(name, @"[\(\[]([^\)\]]+)[\)\]]").Select(m => m.Groups[1].Value).Where(t => !Regex.IsMatch(t, @"^[!a-z]$|^En(,|$)|^[A-Z][a-z](,[A-Z][a-z])+$")));
        var title = Regex.Replace(name, @"\s*[\(\[].*$", "").Trim();
        if (title.Length == 0) title = name;
        title = Regex.Replace(title, @"^(.+?), (The|A|An|Les|Le|La|Der|Die|Das)(?= - |$)", "$2 $1").Replace('_', ' ');
        return (Regex.Replace(title, " - ", ": "), tags);
    }

    private static string Sentence(Game g)
    {
        if (g.Fact is not { } f) return "This game is not in the list of known games, so nothing is known about it.";
        var kind = f.Genre is { } x ? $"{(x[0] is 'A' or 'E' ? "An" : "A")} {x.ToLowerInvariant()} game" : "A game";
        var by = f.Developer ?? f.Publisher;
        return kind + (by is null ? "" : $" by {by}") + (f.Year is null ? "" : $", from {f.Year}") + ".";
    }

    /// <summary>The file with everything read, without the 512 bytes some copiers put before it.</summary>
    public static byte[] Read(string path, string? inside)
    {
        byte[] all;
        if (inside is null) all = System.IO.File.ReadAllBytes(path);
        else
        {
            using var zip = ZipFile.OpenRead(path);
            var entry = zip.GetEntry(inside) ?? throw new FileNotFoundException(inside);
            if (entry.Length > Library.Largest) throw new InvalidDataException("The file is too large for a game.");
            all = new byte[entry.Length];
            using var s = entry.Open();
            s.ReadExactly(all);
        }
        return (all.Length & 0x7FFF) == 512 ? all[512..] : all;
    }
}

/// <summary>Finds the games in the folder that was chosen, also in folders inside it and in .zip files.</summary>
internal sealed class Library(string data, Action<string> log)
{
    public const long Largest = 16 << 20;
    private static readonly string[] Endings = [".sfc", ".smc", ".fig", ".swc"];
    private readonly string _known = Path.Combine(data, "library.json");
    private Dictionary<string, Known> _files = [];

    internal sealed record Known(long Size, long Time, uint Crc, string? Inside, long Length);

    public List<Game> Games { get; private set; } = [];
    public bool Looking { get; private set; }
    /// <summary>Why the folder can't be read, or null.</summary>
    public string? Problem { get; private set; }
    public bool Looked { get; private set; }
    /// <summary>On whatever thread the search was started from.</summary>
    public event Action? Changed;

    public static bool IsGame(string file) => Endings.Contains(Path.GetExtension(file).ToLowerInvariant());

    /// <summary>Looks through the folder. Only files that are new or have changed are read.</summary>
    public async Task Look(string? folder)
    {
        if (Looking) return;
        Looking = true;
        Changed?.Invoke();
        var (games, problem) = await Task.Run(() => Search(folder));
        (Games, Problem, Looking, Looked) = (games, problem, false, true);
        Changed?.Invoke();
    }

    private (List<Game>, string?) Search(string? folder)
    {
        if (folder is null) return ([], null);
        if (!Directory.Exists(folder)) return ([], "The folder with the games is not there. If it is on another drive or computer, check that it is connected.");
        try { if (_files.Count == 0 && File.Exists(_known)) _files = JsonSerializer.Deserialize<Dictionary<string, Known>>(File.ReadAllText(_known)) ?? []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        var now = new Dictionary<string, Known>(StringComparer.OrdinalIgnoreCase);
        var games = new Dictionary<uint, Game>();
        var how = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 6, IgnoreInaccessible = true };
        try
        {
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", how).OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase))
            {
                var zip = file.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase);
                if (!zip && !IsGame(file.Name) || file.Length > Largest * 2) continue;
                try
                {
                    var time = file.LastWriteTimeUtc.Ticks;
                    if (!_files.TryGetValue(file.FullName, out var k) || k.Size != file.Length || k.Time != time) k = Examine(file, zip) with { Size = file.Length, Time = time };
                    now[file.FullName] = k;
                    if (k.Length == 0) continue; // A .zip with something else.
                    games.TryAdd(k.Crc, Game.Of(file.FullName, k.Inside, k.Crc, k.Length));
                }
                catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException) { log($"{file.Name} can't be read: {e.Message}"); }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ([], $"The folder can't be read: {e.Message}"); }
        _files = now;
        try { File.WriteAllText(_known, JsonSerializer.Serialize(now)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return ([.. games.Values.OrderBy(g => g.Sort, StringComparer.CurrentCultureIgnoreCase).ThenBy(g => g.Tags)], null);
    }

    private static Known Examine(FileInfo file, bool zip)
    {
        string? inside = null;
        if (zip)
        {
            using var z = ZipFile.OpenRead(file.FullName);
            inside = z.Entries.FirstOrDefault(e => IsGame(e.Name) && e.Length <= Largest)?.FullName;
            if (inside is null) return new(0, 0, 0, null, 0);
        }
        var rom = Game.Read(file.FullName, inside);
        return new(0, 0, Crc32.HashToUInt32(rom), inside, rom.Length);
    }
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

    public static string Port1(Game g) => Is(g, Mouse) ? "mouse" : "pad";
    public static string Port2(Game g) => Is(g, Scope) ? "scope" : g.Players > 2 ? "multitap" : "pad";
    public static bool Blend(Game g) => Is(g, Mixing);

    public static Device First(Game g, GameSettings s) => (s.Port1 ?? Port1(g)) == "mouse" ? Device.Mouse : Device.Controller;
    /// <param name="players">How many can play now. Two need no adapter, and a few games don't like one.</param>
    public static Device Second(Game g, GameSettings s, int players) => (s.Port2 ?? (Port2(g) == "multitap" && players < 3 ? "pad" : Port2(g))) switch
        { "mouse" => Device.Mouse, "multitap" => Device.Multitap, "scope" => Device.SuperScope, _ => Device.Controller };

    public static Dictionary<string, string> Options(Game g, GameSettings s)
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
