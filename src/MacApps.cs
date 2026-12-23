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
        catch (Exception e) when (Shared.IsTrouble(e) || e is InvalidDataException or ArgumentException) { return []; }
    }
    internal static List<App> On(Stream f)
    {
        f = Mac.Flat(f);
        if (Mac.Begin(f) is not { } start) return [];
        var about = Read(start + 1024, 512);
        if (about is null || about[0] != 'B' || about[1] != 'D') return [];
        long unit = Long(about, 20), begin = start + Short(about, 28) * 512L;
        if (unit == 0 || unit % 512 != 0) return [];
        // The list of all files, which is a file itself. It is hardly ever in more pieces than those that are named here.
        byte[]? Node(uint n)
        {
            var off = n * 512L;
            for (var i = 0; i < 3; i++)
            {
                var size = Short(about, 152 + i * 4) * unit;
                if (off < size) return Read(begin + Short(about, 150 + i * 4) * unit + off, 512);
                off -= size;
            }
            return null;
        }
        var (folders, apps) = (new Dictionary<uint, (uint In, string Name)>(), new List<App>());
        if (Node(0) is not { } first) return [];
        var next = Long(first, 24);
        for (var tries = 0; next != 0 && tries < 100_000; tries++)
        {
            if (Node(next) is not { } node || node[8] != 0xFF) break;
            next = Long(node, 0);
            for (int i = 0, count = Math.Min((int)Short(node, 10), 200); i < count; i++)
            {
                int r = Short(node, 510 - i * 2);
                if (r + 8 > 512 || node[r] < 6 || node[r + 6] > 31 || r + 7 + node[r + 6] > 512) continue;
                var (parent, name, d) = (Long(node, r + 2), node[(r + 7)..(r + 7 + node[r + 6])], r + ((node[r] + 2) & ~1));
                if (d + 10 > 512) continue;
                if (node[d] == 1) folders[Long(node, d + 6)] = (parent, Text(name));
                else if (node[d] == 2 && d + 102 <= 512 && node.AsSpan(d + 4).StartsWith("APPL"u8) && (Short(node, d + 12) & 0x4000) == 0)
                    apps.Add(new(Text(name), parent, name, Long(node, d + 26) + (long)Long(node, d + 36), Encoding.Latin1.GetString(node, d + 8, 4)) { Made = Long(about, 2), Disk = about[37..(37 + Math.Min((int)about[36], 27))] });
            }
        }
        return [.. apps.Select(a => a with { Path = Above(a.Folder) + a.Path })];

        string Above(uint folder)
        {
            var path = "";
            for (var i = 0; i < 30 && folder > 2 && folders.TryGetValue(folder, out var at); i++) (path, folder) = (at.Name + ":" + path, at.In);
            return path;
        }
        byte[]? Read(long at, int count) { if (at < 0 || at + count > f.Length) return null; var b = new byte[count]; f.Position = at; return f.ReadAtLeast(b, count, false) == count ? b : null; }
        static uint Long(byte[] b, int at) => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at));
        static ushort Short(byte[] b, int at) => BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(at));
    }

    /// <summary>Programs that come with a game or with the system, and are not what anybody wants to play.</summary>
    [GeneratedRegex(@"read ?me|install|teach ?text|simple ?text|register|registration|\bdocs?\b|manual|documentation|instructions|\bhelp\b|\binfo\b|editor|\bedit\b|convert|configur|settings|setup|prefs|preferences|util|stuff ?it|expander|extract|compact pro|disk ?copy|disinfectant|resedit|updater|patch|sound manager|quicktime|unlock|uninstall|chooser|scrapbook|calculator|puzzle\b$|alarm|key caps|demo reader|order form|launch(er)?\b|server|tracker|hypercard player", RegexOptions.IgnoreCase)]
    private static partial Regex Beside();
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
