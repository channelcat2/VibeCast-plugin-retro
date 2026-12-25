using System.IO;
using System.IO.Compression;
using System.IO.Hashing;
using System.Text;
using System.Text.RegularExpressions;

namespace VibeCast.Retro;

/// <summary>
/// Games for DOS. One is a folder with programs in it, or the same in a .zip. It goes by its programs, so that both are the same game. What a game
/// writes goes into a file among its saves, and the folder or the .zip stays as it is.
/// </summary>
internal static partial class Dos
{
    public const string Id = "dos";
    /// <summary>What it is called for the emulator, which names the file with everything the game wrote after it.</summary>
    private const string Name = "game", Written = Name + ".pure.zip";
    /// <summary>Raised when the program that starts a game is chosen in another way.</summary>
    public const int Rules = 5;
    private static readonly string[] Endings = [".exe", ".com", ".bat"];
    private static readonly string[] Images = [".cue", ".iso", ".chd", ".ins"];
    /// <summary>Cartridges and discs. With one of these, the programs beside it are tools for that.</summary>
    private static readonly HashSet<string> Others = [.. GameSystem.All.Where(s => s.Id != Id).SelectMany(s => s.Endings).Except([".wad", ".bin", ".md", ".gen", ".iso", ".cue", ".chd", ".m3u", ".elf", ".sms", ".gg", ".fig", .. GameSystem.Of(Mac.Id)!.Endings])];
    /// <summary>What many games bring along, and what is not the game.</summary>
    [GeneratedRegex(@"^(set-?up|.*setup|install?|.*inst|instal.*|uninst.*|deinst.*|config|cfg|conf|readme|read|manual|help|hints?|order.*|catalog.*|register|vendor|.*setsnd|setsound|setblast|sound|snd.*|dos4gw|dos4g.*|dos32a|pmodew?|cwsdpmi|cwsdpr0|go32|emm386|himem|mouse|univbe|uvconfig|vesa.*|vbe.*|pkunzip|unzip|lha|arj|chkdsk|test.*|detect.*|update|patch.*|upgrade|convert|edit|editor|.*edit|commit|modem|sersetup|ipxsetup|dwango|autoexec|makeboot|makedisk|bootdisk|info|view|crack.*|trainer|cheat.*|autorun|copy.*)$")]
    private static partial Regex Beside();

    /// <summary>A file of a game, by its place in there with \ between folders.</summary>
    internal sealed record Piece(string Path, long Size, Func<Stream> Open)
    {
        /// <summary>When it is known without reading it.</summary>
        public uint? Crc { get; init; }
    }

    /// <summary>What was found.</summary>
    /// <param name="Programs">The most likely one first.</param>
    /// <param name="Fact">The program by which the list of known games knows it.</param>
    internal sealed record Found(uint Sum, long Length, List<string> Programs, string? Fact)
    {
        /// <summary>The sound cards that it asks for when it starts, by their ids in <see cref="SoundCard"/>. None when it doesn't ask.</summary>
        public List<string> Cards { get; init; } = [];
        /// <summary>A CD lies among its files.</summary>
        public bool Cd { get; init; }
    }

    // ---- Floppies or a CD ----

    /// <summary>No game on floppies was this large, whatever was unpacked from them.</summary>
    private const long Floppies = 100 << 20;
    /// <summary>These came only on a CD, or in the shops nearly so. For copies that are nothing but the files from the hard disk.</summary>
    internal static readonly string[] CdOnly =
    [
        "Myst", "The 7th Guest", "The 11th Hour", "Phantasmagoria", "Under a Killing Moon", "The Pandora Directive", "Full Throttle", "The Dig", "Star Wars: Rebel Assault", "Star Wars: Rebel Assault II - The Hidden Empire", "Star Wars: Dark Forces",
        "Wing Commander III: Heart of the Tiger", "Wing Commander IV: The Price of Freedom", "MechWarrior 2: 31st Century Combat", "MechWarrior 2: Mercenaries", "Warcraft II: Tides of Darkness", "Duke Nukem 3D", "Quake", "Blood", "Shadow Warrior", "Redneck Rampage",
        "Descent II", "Tomb Raider", "Fallout", "Dungeon Keeper", "Carmageddon", "Grand Theft Auto", "Crusader: No Remorse", "Crusader: No Regret", "BioForge", "Toonstruck", "Ripper", "Realms of the Haunting", "Master of Orion II: Battle at Antares", "Heroes of Might and Magic II: The Succession Wars", "Syndicate Wars", "Theme Hospital", "Screamer",
    ];
    /// <summary>This one came on floppies, but copies of it bring the music of a later CD along.</summary>
    internal static bool OnFloppies(string title) => Plain(title).StartsWith("monkey island 2");
    private static readonly HashSet<string> OnCds = [.. CdOnly.Select(Plain)];
    [GeneratedRegex(@"\bCD(-?ROM)?\b")] private static partial Regex SaysCd();

    /// <summary>What a game came on, by all that is known of it without looking into it.</summary>
    internal static bool OnCd(string path, string name, string title, long size, int discs) =>
        discs > 1 || IsDisc(path) || size >= Floppies && !OnFloppies(title) || SaysCd().IsMatch(name) || Plain(title) is var plain && (OnCds.Contains(plain) || $"{plain} ".StartsWith("command conquer "));

    /// <summary>An image of a CD is among these files. Those of floppies are small.</summary>
    internal static bool HasCd(IReadOnlyList<Piece> files) => files.Any(f => Path.GetExtension(f.Path).ToLowerInvariant() switch
    {
        ".iso" or ".chd" or ".mdf" or ".nrg" or ".gog" or ".cdi" => f.Size >= 4 << 20,
        ".bin" or ".img" => f.Size >= 20 << 20,
        ".cue" => files.Sum(o => o.Size) >= 20 << 20,
        _ => false,
    });

    public static bool IsProgram(string file) => Endings.Contains(Path.GetExtension(file).ToLowerInvariant());
    /// <summary>Cartridges and discs lie there, so it is nothing for DOS.</summary>
    public static bool Foreign(IEnumerable<string> files) => files.Any(f => Others.Contains(Path.GetExtension(f).ToLowerInvariant()));

    /// <summary>What a folder or an archive is as a game for DOS, or null when it is none.</summary>
    /// <param name="name">What the folder or the archive is called.</param>
    public static Found? Look(string name, IReadOnlyList<Piece> files)
    {
        if (Myst.Look(files) is { } myst) return myst;
        var programs = files.Where(f => IsProgram(f.Path) && f.Size > 0).ToList();
        if (programs.Count == 0 || Foreign(files.Select(f => f.Path))) return null;
        var top = programs.Min(Deep);
        var like = Plain(Game.Split(name).Title);
        var best = programs.Select(f => (File: f, Score: Score(f, like, top))).OrderByDescending(p => p.Score).ThenByDescending(p => p.File.Size).ToList();
        // A program for Windows also ends in .exe. The text that a .bat is can be for anything.
        var (known, runs) = (Facts.Of(GameSystem.Of(Id)!).Games, new List<(Piece File, int Score, string? Fact)>());
        var drive = Within(files);
        foreach (var (file, score) in best.Take(40))
        {
            var kind = Path.GetExtension(file.Path).ToLowerInvariant();
            if (kind == ".bat")
            {
                var other = Mounts().IsMatch(Text(file));
                // One that asks how to play knows better than any name where the game is and what has to be done before.
                var leads = !other && score > -40 && Leads().IsMatch(Path.GetFileNameWithoutExtension(file.Path)) && DosText.Follow(files, file, drive) is { Asked: true, Sure: true };
                runs.Add((file, score - (other ? 40 : 0) + (leads ? 120 : 0), null));
                continue;
            }
            if (kind == ".exe" && !Runs(file) || kind == ".com" && file.Size > 0x20000) continue;
            var crc = file.Crc ?? (file.Size <= 16 << 20 ? Sum(file) : 0);
            var fact = crc == 0 ? null : Same.GetValueOrDefault(crc.ToString("X8"), crc.ToString("X8"));
            if (fact is not null && !known.ContainsKey(fact)) fact = null;
            runs.Add((file, score + (fact is null ? 0 : 60), fact));
        }
        if (!runs.Any(r => !r.File.Path.EndsWith(".bat", StringComparison.OrdinalIgnoreCase))) return null;
        var all = runs.OrderByDescending(r => r.Score).ToList();
        // The largest other file tells apart what has the same program, such as the free and the whole version of a game.
        var large = files.Where(f => !IsProgram(f.Path)).Select(f => f.Size).DefaultIfEmpty(0).Max();
        var parts = programs.Select(f => $"{Path.GetFileName(f.Path).ToUpperInvariant()}:{f.Size}").Order(StringComparer.Ordinal).Append(large.ToString());
        return new(Crc32.HashToUInt32(Encoding.UTF8.GetBytes(string.Join('|', parts))), files.Sum(f => f.Size), [.. all.Take(24).Select(r => r.File.Path)], all.FirstOrDefault(r => r.Fact is not null).Fact)
        {
            Cd = HasCd(files),
            Cards = all[0].File.Path.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) ? [.. DosText.Follow(files, all[0].File, drive).Cards.Where(c => SoundCard.Of(c) is not null).Distinct()] : [],
        };
    }

    /// <summary>Other versions of programs in the list of known games: the DOS version of Red Alert from its later discs.</summary>
    private static readonly Dictionary<string, string> Same = new() { ["F40404A9"] = "13113BBC" };

    [GeneratedRegex(@"^(run|start|play|go|game|menu|pick|choose|begin|launch)$", RegexOptions.IgnoreCase)] private static partial Regex Leads();

    /// <summary>A text that sets up drives is for another emulator, on the PC of whoever wrote it.</summary>
    [GeneratedRegex(@"^\s*@?\s*((img)?mount\s+[a-z0-9]:?\s|.*\bdosbox(\.exe|\s+-|""))", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex Mounts();

    /// <summary>What is in a small file.</summary>
    internal static string Text(Piece file)
    {
        if (file.Size > 1 << 16) return "";
        try { using var r = new StreamReader(file.Open(), Encoding.Latin1); return r.ReadToEnd(); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return ""; }
    }

    private static int Deep(Piece f) => f.Path.Count(c => c == '\\');

    private static int Score(Piece file, string like, int top)
    {
        var stem = Path.GetFileNameWithoutExtension(file.Path).ToLowerInvariant();
        var (name, joined) = (Plain(stem).Replace(" ", ""), like.Replace(" ", ""));
        var first = string.Concat(like.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => char.IsAsciiDigit(w[0]) ? w : w[..1]));
        var score = Path.GetExtension(file.Path).ToLowerInvariant() switch { ".exe" => 3, ".com" => 2, _ => 1 } - 12 * (Deep(file) - top);
        if (Beside().IsMatch(stem)) score -= 80;
        if (name.Length == 0) return score;
        if (name == joined) return score + 45;
        if (name.Length >= 3 && joined.StartsWith(name) || joined.Length >= 3 && name.StartsWith(joined)) return score + 32;
        if (name.Length >= 2 && name == first) return score + 28;
        // DOOM2 for Doom II, and WOLF3D for Wolfenstein 3D: the start of it, and the number it ends with.
        if (name.Length >= 4 && joined.Length >= 4 && name[..4] == joined[..4]) return score + 22;
        if (stem is "start" or "run" or "play" or "go" or "game" or "main") return score + 10;
        return score;
    }

    /// <summary>It is a program for DOS, and not one for Windows with only a word for DOS at its start.</summary>
    private static bool Runs(Piece file)
    {
        using var s = file.Open();
        var head = new byte[0x40];
        if (s.ReadAtLeast(head, 0x40, false) < 0x1C || head[0] != 'M' && head[0] != 'Z' || head[1] != 'Z' && head[1] != 'M') return false;
        var at = BitConverter.ToInt32(head, 0x3C);
        if (at < 0x40 || at > file.Size - 2 || at > 1 << 20) return true;
        // An archive only gives one byte after the other.
        var skip = new byte[at - 0x40 + 2];
        return s.ReadAtLeast(skip, skip.Length, false) < skip.Length || skip.AsSpan(at - 0x40) is not ([(byte)'P', (byte)'E'] or [(byte)'N', (byte)'E']);
    }

    private static uint Sum(Piece file) { using var s = file.Open(); var c = new Crc32(); c.Append(s); return c.GetCurrentHashAsUInt32(); }

    /// <summary>A .zip, which can also be one that is not on this PC.</summary>
    public static Found? Zip(string path)
    {
        using var file = DiscFile.Open(path);
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        return Zip(path, zip);
    }

    public static Found? Zip(string path, ZipArchive zip) => zip.Entries.Any(e => IsProgram(e.Name) || Myst.IsData(e.Name)) && !zip.Entries.Any(e => e.IsEncrypted)
        ? Look(Path.GetFileNameWithoutExtension(path), [.. Pieces(zip)]) : null;

    private static bool IsDisc(string path) => Path.GetExtension(path).ToLowerInvariant() is ".iso" or ".cue";
    /// <summary>A CD with a game that starts from it, or whose folder only has to be copied. Null when it is none, or has nothing but an installer.</summary>
    /// <returns>The game, and what the disc is called.</returns>
    public static (Found Game, string Label)? Disc(string path)
    {
        if (!IsDisc(path)) return null;
        try
        {
            using var disc = new Iso(path);
            if (Look(Path.GetFileNameWithoutExtension(path), disc.Files) is not { } found || found.Fact is null && Beside().IsMatch(Path.GetFileNameWithoutExtension(found.Programs[0]).ToLowerInvariant())) return null;
            // All discs of a game mostly have the same programs where it lies, and are one game by that. Beside it can be others, such as a catalogue.
            var folder = found.Programs[0][..(found.Programs[0].LastIndexOf('\\') + 1)];
            var programs = disc.Files.Where(f => IsProgram(f.Path) && f.Size > 0 && f.Path.LastIndexOf('\\') + 1 == folder.Length && f.Path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)).Select(f => $"{f.Path.ToUpperInvariant()}:{f.Size}").Order(StringComparer.Ordinal);
            return (found with { Sum = Crc32.HashToUInt32(Encoding.UTF8.GetBytes(string.Join('|', programs))) }, disc.Label);
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or ArgumentException) { return null; }
    }

    private static IEnumerable<Piece> Pieces(ZipArchive zip) => zip.Entries.Where(e => e.Name.Length > 0).Select(e => new Piece(e.FullName.Replace('/', '\\'), e.Length, e.Open) { Crc = e.Crc32 });
    private static IEnumerable<Piece> Pieces(string folder, IEnumerable<FileInfo> files) => files.Select(f => new Piece(Path.GetRelativePath(folder, f.FullName), f.Length, () => f.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite)));

    public static Found? Folder(string folder, IEnumerable<FileInfo> files) => Look(Path.GetFileName(folder), [.. Pieces(folder, files)]);

    /// <summary>
    /// The folders that may be a game, with all their files: those nearest to the top that have a program in them themselves, or Myst. The folder with all the
    /// games is none.
    /// </summary>
    public static List<(string Folder, List<FileInfo> Files)> Folders(string root, IReadOnlyList<FileInfo> files)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var with = files.Where(f => IsProgram(f.Name) || Myst.IsData(f.Name)).Select(f => f.DirectoryName!).Where(d => !d.Equals(root, StringComparison.OrdinalIgnoreCase)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (with.Count == 0) return [];
        var all = new Dictionary<string, List<FileInfo>>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files)
        {
            string? found = null;
            for (var d = f.DirectoryName; d is not null && d.Length > root.Length; d = Path.GetDirectoryName(d)) if (with.Contains(d)) found = d;
            if (found is null) continue;
            if (!all.TryGetValue(found, out var list)) all[found] = list = [];
            list.Add(f);
        }
        // A folder with nothing but that one in it belongs to the game when its name has a year, or when the CDs lie there.
        foreach (var start in all.Keys.ToList())
            for (var (at, up) = (start, Path.GetDirectoryName(start)!); up.Length > root.Length; (at, up) = (up, Path.GetDirectoryName(up)!))
            {
                if (all.Keys.Any(k => k != at && k.StartsWith(up + "\\", StringComparison.OrdinalIgnoreCase))) break;
                var whole = files.Where(f => f.FullName.StartsWith(up + "\\", StringComparison.OrdinalIgnoreCase)).ToList();
                if (!InBrackets().IsMatch(Path.GetFileName(up)) && !whole.Any(f => Images.Contains(f.Extension.ToLowerInvariant()) && !f.FullName.StartsWith(at + "\\", StringComparison.OrdinalIgnoreCase))) break;
                all.Remove(at);
                all[up] = whole;
            }
        return [.. all.Select(a => (a.Key, a.Value))];
    }

    // ---- Names ----

    /// <summary>A name without what differs between two ways to write it, as tools/facts.py has it.</summary>
    internal static string Plain(string name)
    {
        var s = new StringBuilder();
        foreach (var c in name.Replace("&", " and ").Normalize(NormalizationForm.FormKD).ToLowerInvariant())
            if (char.IsAsciiLetterOrDigit(c)) s.Append(c);
            else if (c is not ('\'' or '’' or '.' or '!' or '?') && System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) s.Append(' ');
        return string.Join(' ', s.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w is not ("the" or "a" or "and")).Select(w => w switch { "ii" => "2", "iii" => "3", "iv" => "4", "v" => "5", "vi" => "6", "vii" => "7", "viii" => "8", _ => w }));
    }

    [GeneratedRegex(@"[\(\[]((?:19|20)\d\d)[\)\]]")] private static partial Regex InBrackets();
    /// <summary>When it came out, which tells the emulator how fast the PC of that time was.</summary>
    public static int? Year(Game g) => InBrackets().Match(Path.GetFileName(g.Path)) is { Success: true } m ? int.Parse(m.Groups[1].Value) : g.Fact?.Year;

    // ---- Playing ----

    private static readonly string[] Setups = ["setsound", "sndsetup", "soundset", "setsnd", "sound", "setup", "setblast", "sbsetup", "config"];
    /// <summary>Some collections have a second version of the game in a folder of its own, which is not the one that starts.</summary>
    [GeneratedRegex(@"\\(floppy|cga|ega|older|demo)\\", RegexOptions.IgnoreCase)] private static partial Regex OtherVersion();
    /// <summary>The program that came with a game to choose its sound, or null.</summary>
    public static string? Setup(Game g) => g.Programs.Where(p => !p.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) && !OtherVersion().IsMatch(p) && Setups.Contains(Path.GetFileNameWithoutExtension(p).ToLowerInvariant()))
        .OrderBy(p => Array.IndexOf(Setups, Path.GetFileNameWithoutExtension(p).ToLowerInvariant())).ThenBy(p => p.Count(c => c == '\\')).FirstOrDefault();

    /// <summary>The program that starts, or null when it is chosen in the menu that the emulator shows then.</summary>
    public static string? Starts(Game g, GameSettings s) => s.Program is { } own && g.Programs.Contains(own) ? own : g.Programs.FirstOrDefault();

    /// <summary>In DOS a name has eight letters, a point and three more. Longer ones get others there, which are not known here.</summary>
    internal static bool Short(string path) => path.Split('\\').All(p => Regex.IsMatch(p, @"^[A-Za-z0-9_\-!#$%&'()@^`{}~]{1,8}(\.[A-Za-z0-9_\-!$%&'()@^`{}~]{1,3})?$")) && !path.Contains('#');

    /// <summary>
    /// The only folder in there, when that is what the drive had in it: its programs lie in folders of their own, or a file beside them says where they
    /// were. Collections pack games like that. Otherwise the folder itself was on the drive, and null comes back.
    /// </summary>
    internal static string? Within(IReadOnlyList<Piece> files)
    {
        var tops = files.Where(f => f.Path.Contains('\\')).Select(f => f.Path[..f.Path.IndexOf('\\')]).Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToList();
        if (tops.Count != 1 || files.Any(f => Deep(f) == 0 && IsProgram(f.Path))) return null;
        var top = tops[0];
        // One kind of collection always has the drive in there. It puts a file called after the game and its year into it, and says how the emulator plays its music.
        if (files.Any(f => Deep(f) == 1 && Path.GetExtension(f.Path).ToLowerInvariant() is ".ba1" or ".exo" && InBrackets().IsMatch(Path.GetFileName(f.Path)))) return top;
        if (files.Any(f => Deep(f) <= 2 && f.Path.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) && Path.GetFileNameWithoutExtension(f.Path).Equals("run", StringComparison.OrdinalIgnoreCase) && Collected().IsMatch(Text(f)))) return top;
        if (!files.Any(f => Deep(f) == 1 && IsProgram(f.Path))) return top;
        return !Said(files).Contains(top) && Said(files).Overlaps(Inside(files)) ? top : null;
    }
    /// <summary>
    /// Whether the settings of a game look for the folder that is the drive under its own name as well. King's Quest V has its voices in C:\KQ5, and when
    /// they aren't found nobody says anything and its film is over in seconds. When there is a folder of the same name in it, that one is meant.
    /// </summary>
    internal static bool Named(IReadOnlyList<Piece> files, string within) => Short(within) && !Inside(files).Contains(within) && Said(files).Contains(within);
    /// <summary>The folders in the only one.</summary>
    private static HashSet<string> Inside(IReadOnlyList<Piece> files) => files.Where(f => Deep(f) > 1).Select(f => f.Path.Split('\\')[1]).ToHashSet(StringComparer.OrdinalIgnoreCase);
    /// <summary>The folders of drive C that the settings of a game name.</summary>
    private static HashSet<string> Said(IReadOnlyList<Piece> files) => files.Where(f => f.Size < 1 << 14 && Path.GetExtension(f.Path).ToLowerInvariant() is ".ini" or ".cfg" or ".bat" or ".cnf").Take(60)
        .SelectMany(f => OnDrive().Matches(Text(f)).Select(m => m.Groups[1].Value)).ToHashSet(StringComparer.OrdinalIgnoreCase);
    /// <summary>
    /// The only folder in there, when DOS can't have its name. The game can't know that name either, so it doesn't look for it, and without it the
    /// emulator finds the program.
    /// </summary>
    private static string? Long(IReadOnlyList<Piece> files) => files.Count > 0 && files[0].Path.IndexOf('\\') is > 0 and var at && files[0].Path[..(at + 1)] is var top
        && files.All(f => f.Path.StartsWith(top, StringComparison.OrdinalIgnoreCase)) && !Short(top[..at]) ? top[..at] : null;
    [GeneratedRegex(@"^\s*@?config\s+-set\s", RegexOptions.IgnoreCase | RegexOptions.Multiline)] private static partial Regex Collected();
    [GeneratedRegex(@"\bc:\\([^\\\s""<>|:*?/]+)", RegexOptions.IgnoreCase)] private static partial Regex OnDrive();

    /// <summary>
    /// What the emulator is given: a list that names the folder or the .zip. That way all of it lies under what the game writes, also when it is a
    /// folder, and has the same name everywhere.
    /// </summary>
    /// <param name="folder">Where the saves are.</param>
    public static string Prepare(Game g, string data, string folder, GameSettings s)
    {
        var (list, program, within) = Listed(g, data, s);
        var written = Path.Combine(folder, Written);
        // From the server it comes under a shorter name.
        if (Path.Combine(folder, Name + ".zip") is var came && File.Exists(came)) File.Move(came, written, true);
        // The emulator writes down which program was started last from its own menu, and would start that one again: a setup, mostly.
        if (File.Exists(written))
            try
            {
                bool last;
                using (var zip = ZipFile.OpenRead(written)) last = zip.GetEntry("AUTOBOOT.DBP") is not null;
                if (last) using (var zip = ZipFile.Open(written, ZipArchiveMode.Update)) zip.GetEntry("AUTOBOOT.DBP")!.Delete();
                if (within is not null) Outside(written, within);
            }
            catch (InvalidDataException) { }
        // The emulator looks for the folder as DOS writes it, in capitals.
        return program is not null && Short(program) ? $"{list}#{program.ToUpperInvariant()}" : list;
    }

    /// <summary>Whether a game draws its videos onto the screen while they are shown. Each picture of them then waits until it is done, or parts of it would flicker.</summary>
    private static bool Unfinished(Game g) => g.Title.Contains("7th Guest", StringComparison.OrdinalIgnoreCase);

    /// <summary>Writes the list, which the emulator reads again whenever the PC is turned on.</summary>
    internal static (string List, string? Program, string? Within) Listed(Game g, string data, GameSettings s)
    {
        var (program, within, named, keys, year) = (Starts(g, s), (string?)null, false, "", Year(g));
        if (IsDisc(g.Path)) return Discs(g, program, year, data, s.Card is null or "sb");
        try
        {
            using var zip = Directory.Exists(g.Path) ? null : new ZipArchive(DiscFile.Open(g.Path), ZipArchiveMode.Read);
            List<Piece> files = [.. zip is null ? Pieces(g.Path, new DirectoryInfo(g.Path).EnumerateFiles("*", SearchOption.AllDirectories)) : Pieces(zip)];
            within = Within(files) ?? Long(files);
            named = within is not null && Named(files, within);
            // A file of the collection can say when the game came out, which is surer than the year of a version that is known.
            if (!InBrackets().IsMatch(Path.GetFileName(g.Path)) && files.Where(f => Deep(f) <= 1 && f.Size < 1 << 14 && !IsProgram(f.Path)).Select(f => InBrackets().Match(Path.GetFileName(f.Path))).FirstOrDefault(m => m.Success) is { } m) year = int.Parse(m.Groups[1].Value);
            if (s.Program is null && program is not null && files.Find(f => f.Path == program) is { } first) keys = DosText.Follow(files, first, within, s.Card == "sbpro" ? "sb" : s.Card).Keys;
        }
        // The emulator says what is wrong with it.
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { }
        var own = Directory.CreateDirectory(Path.Combine(data, "dos", g.Id)).FullName;
        if (year is not null) own = Directory.CreateDirectory(Path.Combine(own, year.ToString()!)).FullName;
        var list = Path.Combine(own, Name + ".m3u");
        if (within is not null) program = program?.StartsWith(within + "\\") == true ? program[(within.Length + 1)..] : null;
        var plain = Directory.Exists(g.Path);
        File.WriteAllText(list, (keys.Length > 0 ? $"#EXT-VIBECAST-KEYS {keys}\n" : "") + (within is not null && !plain ? "#EXT-VIBECAST-INSIDE\n" : "") + (Unfinished(g) ? "#EXT-VIBECAST-WHOLE\n" : "")
            + $"#EXT-DOSBOX-PURE-OVERLAY\n{Place(within is not null && plain ? Path.Combine(g.Path, within) : g.Path, own)}\n"
            // Once more with its folder. It stays on the drive itself too, where save states from before know it.
            + (named ? "#EXT-DOSBOX-PURE-OVERLAY\n" + Place(g.Path, plain ? Directory.CreateDirectory(Path.Combine(own, "named")).FullName : own) + "\n" : ""));
        return (list, program, within);
    }

    /// <summary>
    /// A game on CDs. Its folder on the first becomes drive C, as after an installation, and all discs are in drives of their own, so nobody has to
    /// change them. One that lies in the outermost folder is started from the CD.
    /// </summary>
    private static (string List, string? Program, string? Within) Discs(Game g, string? program, int? year, string data, bool sixteen)
    {
        var own = Directory.CreateDirectory(Path.Combine(data, "dos", g.Id, year?.ToString() ?? "")).FullName;
        var (list, drive, folder) = (Path.Combine(own, Name + ".m3u"), Path.Combine(own, sixteen ? "drive.zip" : "drive8.zip"), program is not null && program.LastIndexOf('\\') is > 0 and var at ? program[..at] : null);
        var discs = g.Discs.Count > 1 ? g.Discs : [g.Path];
        if (!File.Exists(drive))
        {
            using var disc = new Iso(discs[0]);
            using (var zip = ZipFile.Open(drive + ".part", ZipArchiveMode.Create))
            {
                foreach (var f in disc.Files.Where(f => folder is not null && f.Path.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)))
                {
                    using var to = zip.CreateEntry(f.Path[(folder!.Length + 1)..].Replace('\\', '/'), CompressionLevel.Fastest).Open();
                    using var from = f.Open();
                    if (Installed(f, sixteen) is { } text) to.Write(Encoding.ASCII.GetBytes(text)); else from.CopyTo(to);
                }
                if (folder is null) using (var to = new StreamWriter(zip.CreateEntry("START.BAT").Open(), Encoding.ASCII)) to.Write($"@echo off\r\nD:\r\n{program}\r\n");
            }
            File.Move(drive + ".part", drive, true);
        }
        File.WriteAllText(list, $"#EXT-DOSBOX-PURE-OVERLAY\n{drive}\n" + string.Concat(discs.Take(8).Select((d, i) => $"{d}#{(char)('D' + i)}\n")));
        return (list, folder is null ? "START.BAT" : program![(folder.Length + 1)..], null);
    }

    /// <summary>What the installer of a game would have written into a file, for the Sound Blaster that is in the PC. Null when the file is right as it is.</summary>
    /// <param name="sixteen">Whether it is the Sound Blaster 16, or one that knows less.</param>
    private static string? Installed(Piece f, bool sixteen)
    {
        // Red Alert has no sound without a card in there. The numbers are those of its drivers, for 16 bits in stereo and 8 bits in mono.
        if (!Path.GetFileName(f.Path).Equals("REDALERT.INI", StringComparison.OrdinalIgnoreCase) || f.Size > 1 << 14) return null;
        using var r = new StreamReader(f.Open(), Encoding.ASCII);
        var text = r.ReadToEnd();
        return NoCard().Replace(text, "[Sound]\r\n" + (sixteen ? "Card=e018\r\nPort=220h\r\nIRQ=7\r\nDMA=5\r\nBitsPerSample=16\r\nChannels=2" : "Card=e000\r\nPort=220h\r\nIRQ=7\r\nDMA=1\r\nBitsPerSample=8\r\nChannels=1") + "\r\nReverse=0\r\nSpeed=22050\r\n");
    }
    [GeneratedRegex(@"\[Sound\]\s*\r?\nCard=0\s*\r?\n(\w+=[^\r\n]*\r?\n)*", RegexOptions.IgnoreCase)] private static partial Regex NoCard();

    /// <summary>What a game wrote when the drive was still taken to be around its folder is brought to where the game looks for it now.</summary>
    private static void Outside(string written, string within)
    {
        // What the emulator made of a name that is too long begins and ends like it.
        var made8 = Short(within) ? null : new Regex("^" + Regex.Escape(within[..2]) + "[^/]{0,5}" + Regex.Escape(within[^1..]) + "/", RegexOptions.IgnoreCase);
        using (var zip = ZipFile.OpenRead(written))
        {
            if (made8 is not null && zip.Entries.Select(e => made8.Match(e.FullName)).FirstOrDefault(m => m.Success) is { } m) within = m.Value[..^1];
            if (!zip.Entries.Any(e => e.FullName.StartsWith(within + "/", StringComparison.OrdinalIgnoreCase))) return;
        }
        using (var zip = ZipFile.OpenRead(written))
        using (var to = new ZipArchive(File.Create(written + ".part"), ZipArchiveMode.Create))
        {
            var there = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // What was written since comes first.
            foreach (var e in zip.Entries.OrderBy(e => e.FullName.StartsWith(within + "/", StringComparison.OrdinalIgnoreCase)))
            {
                var name = e.FullName.StartsWith(within + "/", StringComparison.OrdinalIgnoreCase) ? e.FullName[(within.Length + 1)..] : e.FullName;
                if (name.Length == 0 || !there.Add(name)) continue;
                var made = to.CreateEntry(name);
                made.LastWriteTime = e.LastWriteTime;
                using var from = e.Open();
                using var into = made.Open();
                from.CopyTo(into);
            }
        }
        File.Move(written + ".part", written, true);
    }

    /// <summary>
    /// The emulator finds folders only by plain letters, and only when the way to them is not long. Another one is given to it as a .zip, which is
    /// made again when something in the folder changed.
    /// </summary>
    private static string Place(string path, string own)
    {
        if (!Directory.Exists(path) || path.All(char.IsAscii) && path.Length < 180) return path;
        var (zip, files) = (Path.Combine(own, "folder.zip"), new DirectoryInfo(path).GetFiles("*", SearchOption.AllDirectories));
        var newest = files.Max(f => f.LastWriteTimeUtc);
        // The time of a .zip is that of the newest file in it, and it knows how many there are.
        if (File.Exists(zip) && Math.Abs((File.GetLastWriteTimeUtc(zip) - newest).TotalSeconds) < 2)
            try { using var there = ZipFile.OpenRead(zip); if (there.Entries.Count(e => e.Name.Length > 0) == files.Length) return zip; }
            catch (InvalidDataException) { }
        File.Delete(zip);
        File.Delete(zip + ".part");
        ZipFile.CreateFromDirectory(path, zip + ".part", CompressionLevel.Fastest, false);
        File.Move(zip + ".part", zip, true);
        File.SetLastWriteTimeUtc(zip, newest);
        return zip;
    }

    /// <summary>The file on the drive, without the program behind it.</summary>
    public static string Bare(string rom) => rom.IndexOf(".m3u#", StringComparison.Ordinal) is > 0 and var at ? rom[..(at + 4)] : rom;
}
