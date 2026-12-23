using System.IO;
using System.IO.Compression;

namespace VibeCast.Retro;

/// <summary>
/// Games from the arcade. Each is a .zip with the contents of all chips of its board, and the emulator knows it by the name of that file, such as mslug.zip.
/// Boards that took many games, such as the Neo Geo, have a file of their own which lies beside, and a few games had a hard disk or a CD: a .chd file in
/// a folder with the name of the game.
/// </summary>
internal static class Arcade
{
    public const string Id = "arcade";
    private static Facts Facts => Facts.Of(GameSystem.Of(Id)!);
    private static HashSet<string>? _parts;
    private static HashSet<string> Parts => _parts ??= new(Facts.Parts, StringComparer.OrdinalIgnoreCase);

    private static uint Sum(string set) => Library.Sum(set.ToLowerInvariant());
    public static Fact? Known(string set) => Facts.Games.GetValueOrDefault(Sum(set).ToString("X8"));
    /// <summary>It belongs to games, and is none.</summary>
    public static bool IsPart(string set) => Parts.Contains(set);
    private static string Set(string path) => Path.GetFileNameWithoutExtension(path);

    /// <summary>Whether this .zip is from the arcade. Games for consoles and computers can have the same names, but there is something else in them.</summary>
    /// <param name="inside">The names of what is in it, or as many of them as are known.</param>
    public static bool Is(string path, IReadOnlyList<string> inside)
    {
        if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || !IsPart(Set(path)) && Known(Set(path)) is null) return false;
        if (inside.Any(f => Dos.IsProgram(f) || Packed.IsList(f))) return false;
        // The chips are often called .bin as well, but never like the game itself.
        return !inside.Any(f => GameSystem.OfFile(f) is { Discs: false } && (!Loose.Contains(Path.GetExtension(f).ToLowerInvariant()) || inside.Count == 1 && Path.GetFileNameWithoutExtension(f).Equals(Set(path), StringComparison.OrdinalIgnoreCase)));
    }
    private static readonly string[] Loose = [".bin", ".md", ".gen", ".smd"];

    /// <summary>What the list of files keeps of it. A part has no length, as other things that are no games.</summary>
    public static Library.Known Kept(string path, long size) => IsPart(Set(path)) ? new(0, 0, 0, null, 0) { Packs = [] } : new(0, 0, Sum(Set(path)), null, size, null, Id) { Packs = [] };

    public static Library.Known? Zip(FileInfo file, ZipArchive zip) => Is(file.FullName, [.. zip.Entries.Where(e => e.Name.Length > 0).Select(e => e.Name)]) ? Kept(file.FullName, file.Length) : null;

    /// <summary>The disk of a game from the arcade, and not a game for a console.</summary>
    public static bool IsDisk(string path) => path.EndsWith(".chd", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(Path.GetDirectoryName(path)) is { Length: > 0 } set && Known(set) is { Disk: not null };

    /// <summary>The files beside a game that it may need: those of its board, the game it is another version of, and its disk.</summary>
    /// <param name="all">Files that are there.</param>
    public static List<string> Beside(Game g, IEnumerable<string> all)
    {
        if (g.Console.Id != Id || Path.GetDirectoryName(g.Path) is not { } folder) return [];
        var (parent, set) = (g.Fact?.Parent, Set(g.Path));
        return [.. all.Where(f => Path.GetExtension(f).ToLowerInvariant() switch
        {
            ".zip" => Same(Path.GetDirectoryName(f), folder) && !Same(f, g.Path) && (IsPart(Set(f)) || Same(Set(f), parent)),
            ".chd" => Path.GetDirectoryName(f) is { } own && Same(Path.GetDirectoryName(own), folder) && Path.GetFileName(own) is var name && (Same(name, set) || Same(name, parent)),
            _ => false,
        })];
    }
    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The same for a game in one's own folder.</summary>
    public static List<string> Beside(Game g)
    {
        if (g.Console.Id != Id || Path.GetDirectoryName(g.Path) is not { } folder || !Directory.Exists(folder)) return [];
        var disks = new[] { Set(g.Path), g.Fact?.Parent }.OfType<string>().Select(n => Path.Combine(folder, n)).Where(Directory.Exists).SelectMany(d => Directory.EnumerateFiles(d, "*.chd"));
        return Beside(g, Directory.EnumerateFiles(folder, "*.zip").Concat(disks));
    }

    /// <summary>
    /// The machines of Williams from around 1981 have a memory with settings. While that is empty they only say so, and somebody had to open the machine and
    /// press a button. They write it by themselves then, so here they are turned off and on once, before anybody sees it.
    /// </summary>
    private static readonly HashSet<string> Empty = ["defender", "stargate", "robotron", "joust", "bubbles", "splat", "sinistar", "blaster"];
    public static void Settle(Core core, string rom, string saves)
    {
        var set = Set(rom).ToLowerInvariant();
        if (!Empty.Contains(set) && !Empty.Contains(Known(set)?.Parent ?? "") || Directory.Exists(Path.Combine(saves, "mame", "nvram", set))) return;
        for (var i = 0; i < 900 && !core.Ended; i++) core.Run();
        core.Reset();
    }

    /// <summary>What it lacks to be started, in words. Null when nothing is known to be missing.</summary>
    public static string? Missing(Game g)
    {
        if (g.Console.Id != Id) return null;
        var there = Beside(g);
        if (g.Fact?.Parent is { } board && IsPart(board) && !there.Any(f => Same(Set(f), board)))
            return $"The board of this game has a file of its own, {board}.zip. Put it into the folder where {Path.GetFileName(g.Path)} is.";
        if (g.Fact?.Disk is not null && !there.Any(f => f.EndsWith(".chd", StringComparison.OrdinalIgnoreCase)))
            return $"This game also had a disk, which is a .chd file. Put it into a folder with the name {Set(g.Path)}, beside {Path.GetFileName(g.Path)}.";
        return null;
    }

    /// <summary>Why a game that has all it needs did not start.</summary>
    public static string Refused(Game g) => g.Fact?.Unfinished is not null ? "The emulator can't play this game yet."
        : "This copy of the game does not fit the emulator. Arcade games change with new versions of MAME, and a newer copy may work.";
}
