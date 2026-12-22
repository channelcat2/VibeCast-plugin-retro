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
        var system = GameSystem.OfFile(inside ?? path) ?? GameSystem.Snes;
        var facts = Facts.Of(system);
        var fact = facts.Games.GetValueOrDefault(crc.ToString("X8"));
        // Games for both handhelds go by either ending.
        if (fact is null && system.Id is "gb" or "gbc" && GameSystem.Of(system.Id == "gb" ? "gbc" : "gb")! is var other && Facts.Of(other).Games.TryGetValue(crc.ToString("X8"), out var there))
            (system, facts, fact) = (other, Facts.Of(other), there);
        var name = fact?.Name ?? System.IO.Path.GetFileNameWithoutExtension(inside ?? path);
        var (title, tags) = Split(name);
        var g = new Game(crc.ToString("x8"), path, inside, crc, size) { Console = system, Fact = fact, Title = title, Tags = tags, Sort = Regex.Replace(title, @"^(The|A|An) ", "", RegexOptions.IgnoreCase) };
        return g with { About = fact?.Text is { } t && t < facts.Texts.Length ? (facts.Texts[t][1], facts.Texts[t][0]) : (Sentence(g), null) };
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

/// <summary>Finds the games in the folder that was chosen, also in folders inside it and in .zip files.</summary>
internal sealed class Library(string data, Action<string> log)
{
    private readonly string _known = Path.Combine(data, "library2.json"); // The one without a number knew only one console.
    private Dictionary<string, Known> _files = [];

    internal sealed record Known(long Size, long Time, uint Crc, string? Inside, long Length);

    public List<Game> Games { get; private set; } = [];
    public bool Looking { get; private set; }
    /// <summary>Why the folder can't be read, or null.</summary>
    public string? Problem { get; private set; }
    public bool Looked { get; private set; }
    /// <summary>On whatever thread the search was started from.</summary>
    public event Action? Changed;

    public static bool IsGame(string file) => GameSystem.OfFile(file) is not null;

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
                if (file.Length > (zip ? 128 << 20 : GameSystem.OfFile(file.Name)?.Largest ?? -1)) continue;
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
            inside = z.Entries.FirstOrDefault(e => GameSystem.OfFile(e.Name) is { } s && e.Length <= s.Largest)?.FullName;
            if (inside is null) return new(0, 0, 0, null, 0);
        }
        var rom = Game.Read(file.FullName, inside);
        var name = inside ?? file.Name;
        // Many other things end in .bin.
        if (Path.GetExtension(name).Equals(".bin", StringComparison.OrdinalIgnoreCase) && (rom.Length < 0x200 || !rom.AsSpan(0x100, 16).StartsWith("SEGA"u8) && !rom.AsSpan(0x100, 16).StartsWith(" SEGA"u8))) return new(0, 0, 0, null, 0);
        var crc = Crc32.HashToUInt32(rom);
        // What stands before a NES game says how its cartridge was built, and is written in several ways. The game itself tells which one it is.
        if (GameSystem.OfFile(name)?.Id == "nes" && rom.Length > 0x4000 && rom.AsSpan().StartsWith("NES\x1A"u8) && !Facts.Of(GameSystem.Of("nes")!).Games.ContainsKey(crc.ToString("X8"))
            && Crc32.HashToUInt32(rom.AsSpan(16)) is var bare && Facts.Of(GameSystem.Of("nes")!).Games.ContainsKey(bare.ToString("X8"))) crc = bare;
        return new(0, 0, crc, inside, rom.Length);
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

    public static string Port1(Game g) => g.Console == GameSystem.Snes && Is(g, Mouse) ? "mouse" : "pad";
    public static string Port2(Game g) => g.Console != GameSystem.Snes ? "pad" : Is(g, Scope) ? "scope" : g.Players > 2 ? "multitap" : "pad";
    public static bool Blend(Game g) => Is(g, Mixing);

    public static Device First(Game g, GameSettings s) => (s.Port1 ?? Port1(g)) == "mouse" ? Device.Mouse : Device.Controller;
    /// <param name="players">How many can play now. Two need no adapter, and a few games don't like one.</param>
    public static Device Second(Game g, GameSettings s, int players) => (s.Port2 ?? (Port2(g) == "multitap" && players < 3 ? "pad" : Port2(g))) switch
        { "mouse" => Device.Mouse, "multitap" => Device.Multitap, "scope" => Device.SuperScope, _ => Device.Controller };

    /// <summary>The colours a Game Boy game can have, by the name the emulator has for them.</summary>
    public static readonly (string? Id, string Name)[] Shades =
    [
        (null, "Shades of grey"), ("DMG Green", "Green, the first Game Boy"), ("GB Pocket", "Game Boy Pocket"), ("GB Light", "Game Boy Light"), ("GBC Brown ↑", "Brown"), ("GBC Red ↑A", "Red"), ("GBC Blue ←", "Blue"),
        ("GBC Dark Green →A", "Red and green"), ("GBC Pale Yellow ↓", "Pastel"), ("GBC Reverse →B", "Negative"), ("SGB 1-A", "Super Game Boy"),
    ];

    /// <summary>Pictures worked out ahead by us, for emulators that don't do it themselves.</summary>
    public static int Ahead(Game g, GameSettings s) => g.Console == GameSystem.Snes ? 0 : Math.Clamp(s.Ahead ?? 0, 0, 3);

    public static Dictionary<string, string> Options(Game g, GameSettings s) => g.Console.Emulator switch
    {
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
