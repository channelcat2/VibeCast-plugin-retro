using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace VibeCast.Retro;

/// <summary>The programs on a disk of a Mac, and which of them is the game, so that it can be opened without the desktop.</summary>
internal static partial class MacApps
{
    /// <param name="Path">With the folders it is in, with a colon between them as on a Mac.</param>
    /// <param name="Folder">The number of its folder.</param>
    /// <param name="Name">As it is written on the disk.</param>
    /// <param name="Size">Of the program and its data.</param>
    /// <param name="Kind">Four letters that belong to this program alone.</param>
    internal sealed record App(string Path, uint Folder, byte[] Name, long Size, string Kind)
    {
        public string Title => Path[(Path.LastIndexOf(':') + 1)..];
        /// <summary>On which disk, by when that was made and its name.</summary>
        public uint Made { get; init; }
        public byte[] Disk { get; init; } = [];
    }

    /// <summary>What stands for the desktop in <see cref="GameSettings.Program"/>.</summary>
    public const string Desktop = "desktop";

    // Letters beyond the English ones are other ones on a Mac. Only what is seen of them matters here.
    internal static string Text(ReadOnlySpan<byte> b)
    {
        const string late = "ÄÅÇÉÑÖÜáàâäãåçéèêëíìîïñóòôöõúùûü†°¢£§•¶ß®©™´¨≠ÆØ∞±≤≥¥µ∂∑∏π∫ªºΩæø¿¡¬√ƒ≈∆«»… ÀÃÕŒœ–—“”‘’÷◊ÿŸ⁄¤‹›ﬁﬂ‡·‚„‰ÂÊÁËÈÍÎÏÌÓÔ\uF8FFÒÚÛÙıˆ˜¯˘˙˚¸˝˛ˇ";
        var t = new StringBuilder(b.Length);
        foreach (var c in b) t.Append(c < 128 ? (char)c : late[c - 128]);
        return t.ToString();
    }

    /// <summary>All programs on a disk that has folders. Nothing for the very first kind of disk.</summary>
    public static List<App> On(string path)
    {
        try { using var f = DiscFile.Open(path); return On(f); }
        catch (Exception e) when (Shared.IsTrouble(e) || e is InvalidDataException or ArgumentException or EndOfStreamException or IndexOutOfRangeException) { return []; }
    }
    internal static List<App> On(Stream f)
    {
        MacVolume disk;
        try { disk = new MacVolume(f); }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { return []; }
        var folders = disk.Folders.DistinctBy(d => d.Id).ToDictionary(d => d.Id);
        string Above(uint folder)
        {
            var path = "";
            for (var i = 0; i < 30 && folder > 2 && folders.TryGetValue(folder, out var at); i++) (path, folder) = (Text(at.Name) + ":" + path, at.In);
            return path;
        }
        // Those that can't be seen on the Mac are parts of others.
        return [.. disk.Files.Where(a => a.Type == 0x4150504C && (a.Flags & 0x4000) == 0) // APPL
            .Select(a => new App(Above(a.In) + Text(a.Name), a.In, a.Name, a.Data.Length + a.Resources.Length, Encoding.Latin1.GetString([(byte)(a.Creator >> 24), (byte)(a.Creator >> 16), (byte)(a.Creator >> 8), (byte)a.Creator]))
            { Made = StuffIt.Long(disk.About, 2), Disk = disk.Name })];
    }

    /// <summary>Programs that come with a game or with the system, and are not what anybody wants to play.</summary>
    [GeneratedRegex(@"read ?me|install|teach ?text|simple ?text|register|registration|\bdocs?\b|manual|documentation|instructions|\bhelp\b|\binfo\b|editor|\bedit\b|convert|configur|settings|setup|prefs|preferences|util|stuff ?it|expander|extract|compact pro|disk ?copy|disinfectant|resedit|updater|patch|sound manager|quicktime|unlock|uninstall|chooser|scrapbook|calculator|puzzle\b$|alarm|key caps|demo reader|order form|launch(er)?\b|server|tracker|hypercard player", RegexOptions.IgnoreCase)]
    private static partial Regex Beside();
    [GeneratedRegex(@"\binstall(er)?\b", RegexOptions.IgnoreCase)] private static partial Regex Installing();
    /// <summary>It puts the game on the hard disk, instead of being the game.</summary>
    public static bool Installs(App a) => Installing().IsMatch(a.Title);
    public static bool IsBeside(App a) => Beside().IsMatch(a.Title);
    private static readonly HashSet<string> System = ["ttxt", "MACS", "SIT!", "SITx", "RSED", "WILD", "ERIK", "mfdr", "bbkr", "hdst", "DDSK", "djld", "cwin", "kcht"];

    private static string Plain(string s) => string.Concat(s.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    /// <summary>The one to open by itself. A disk with many programs, none of them called like it, is one to look around in.</summary>
    public static App? Likely(List<App> sorted, string title) => sorted.Count(a => !Beside().IsMatch(a.Title)) > 2 && Fits(Plain(sorted[0].Title), Plain(title)) == 3 ? null : sorted.FirstOrDefault();

    /// <summary>Those that may be the game, the most likely one first. Those of the system are left out.</summary>
    public static List<App> Sort(IEnumerable<App> apps, string title)
    {
        var wanted = Plain(title);
        return [.. apps.Where(a => !System.Contains(a.Kind) && !a.Path.StartsWith("System Folder:", StringComparison.OrdinalIgnoreCase) && !a.Path.StartsWith("Trash:", StringComparison.Ordinal))
            .OrderBy(a => Beside().IsMatch(a.Title) && !Beside().IsMatch(title) ? 1 : 0)
            .ThenBy(a => Fits(Plain(a.Title), wanted)).ThenBy(a => a.Path.Count(c => c == ':')).ThenByDescending(a => a.Size)];
    }
    /// <summary>0 for the same, 1 for one that begins like the other, 2 for one within the other, and 3.</summary>
    private static int Fits(string a, string b) => a.Length < 2 || b.Length < 2 ? 3 : a == b ? 0 : a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal) ? 1 : a.Contains(b) || b.Contains(a) ? 2 : 3;

    /// <summary>Which one a game is started with, or null for the desktop.</summary>
    public static App? Of(Game g, GameSettings s, IEnumerable<string> disks)
    {
        if (s.Program == Desktop) return null;
        var all = Sort(disks.SelectMany(On), g.Title);
        return all.Find(a => a.Path == s.Program) ?? Likely(all, g.Title);
    }

    /// <summary>What the emulator is told of it, for the small program in its core/mac/starter.h.</summary>
    /// <param name="colours">Bits for each point, or 0 to leave them as they are.</param>
    public static string Wish(App a, int colours)
    {
        var all = new byte[41 + a.Name.Length];
        BinaryPrimitives.WriteUInt16BigEndian(all, (ushort)colours);
        BinaryPrimitives.WriteUInt32BigEndian(all.AsSpan(2), a.Made);
        all[6] = (byte)a.Disk.Length;
        a.Disk.CopyTo(all, 7);
        BinaryPrimitives.WriteUInt32BigEndian(all.AsSpan(36), a.Folder);
        all[40] = (byte)a.Name.Length;
        a.Name.CopyTo(all, 41);
        return Convert.ToHexString(all);
    }
}
