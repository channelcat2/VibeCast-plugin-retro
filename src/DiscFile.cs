using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace VibeCast.Retro;

/// <summary>Reads what a disc image is, without unpacking or loading it.</summary>
internal static partial class DiscFile
{
    /// <summary>Goes up by one when there are discs of another console among those that are known, so that files which were none until now are looked at again.</summary>
    public const int Rules = 1;

    /// <summary>Files that are not on this PC, or null for one that is nowhere.</summary>
    public static Func<string, Stream?>? Elsewhere { get; set; }
    internal static Stream Open(string path) => File.Exists(path) ? File.OpenRead(path) : Elsewhere?.Invoke(path) ?? File.OpenRead(path);
    private static bool Exists(string path) { if (File.Exists(path)) return true; using var there = Elsewhere?.Invoke(path); return there is not null; }
    private static string Text(string path) { using var r = new StreamReader(Open(path)); return r.ReadToEnd(); }

    /// <summary>The console a disc is for, and the number that is printed on it, such as SLUS-00594. Null when it is for none we know.</summary>
    public static (string System, string? Serial)? Look(string path)
    {
        switch (Ending(path))
        {
            case Download or ".xex": return Three(path);
            // Its only sign is at the very end.
            case ".zar": using (var f = Open(path)) return f.Length > 144 && Head(f, 4, f.Length - 4).AsSpan().SequenceEqual((ReadOnlySpan<byte>)[0x16, 0x9F, 0x52, 0xD6]) ? ("x360", null) : null;
            case ".m3u": return Listed(path).FirstOrDefault(Exists) is { } first && !first.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase) ? Look(first) : null;
            case ".cue":
                // The game on a disc of the Dreamcast begins with the third track. What a CD player finds comes before it.
                var tracks = Tracks(path).ToList();
                if (tracks.Count > 2 && Exists(tracks[2]) && Dream(tracks[2]) is { } dream) return dream;
                return tracks.FirstOrDefault() is { } bin && Exists(bin) ? Look(bin) : null;
            case ".gdi": return Sheets(Text(path)).ElementAtOrDefault(2) is { } name && Beside(path, name) is var game && Exists(game) ? Dream(game) : null;
            case ".cdi": using (var f = Open(path)) return Juggled(f) ? ("dc", null) : null;
            case ".pbp" or ".chd": using (var f = Open(path)) return Look(f, Path.GetExtension(path).ToLowerInvariant(), Path.GetFileNameWithoutExtension(path));
            case ".dsk" or ".img" or ".image" or ".dc42" or ".hfv" or ".hda" or ".toast" or ".cdr": return Mac.Look(path) is null ? null : (Mac.Id, null);
            case ".wua" or ".wux" or ".wud" or ".rpx" or ".wuhb" or ".tmd": return WiiU.Look(path);
            case ".zso": return Packing(path).StartsWith("ZISO", StringComparison.Ordinal) ? ("ps2", null) : null;
            case ".rvz" or ".gcz" or ".ciso" or ".gcm" or ".wia" or ".wbfs": return Cube(path);
            case ".wad": return Channel(path);
            // Programs that people made for these consoles, without a disc.
            case ".dol": return Begins(path, [0, 0, 1, 0]) ? (ForWii(path) ? Remote.Id : "gc", null) : null;
            // Games of the PlayStation 3 as folders: one of these files stands for all of it.
            case ".sfb" or ".sfo": return Folder(path);
            case ".elf": return Begins(path, [0x7F, 0x45, 0x4C, 0x46, 1, 1]) ? ("ps2", null) : null;
        }
        if (Cube(path) is { } cube) return cube;
        if (Box(path) is { } box) return box;
        if (Third(path) is { } third) return third;
        if (WiiU.Look(path) is { } wiiU) return wiiU;
        using var file = Open(path);
        return Look(file, "", "") ?? (Mac.Look(file) is null ? null : (Mac.Id, null));
    }

    /// <summary>The same for a disc of the PlayStation or PlayStation 2, wherever it is read from.</summary>
    /// <param name="ending">Of its file, which tells how it is packed.</param>
    /// <param name="name">What it is called, for a kind of file in which nothing can be told.</param>
    public static (string System, string? Serial)? Look(Stream file, string ending, string name)
    {
        if (ending == ".pbp") return ("psx", Packed(file));
        // What is in it is packed. The name has to do.
        if (ending == ".chd") return Head(file, 8).AsSpan().SequenceEqual("MComprHD"u8) ? (Giga(file) ? "dc" : Large(file) ? "ps2" : ByName(name, "psx", "ps2"), null) : null;
        var disc = new Image(file);
        if (disc.Find("SYSTEM.CNF") is { } start && Encoding.ASCII.GetString(start) is var text)
        {
            if (Boots().Match(text) is not { Success: true } m) return null;
            var number = Name().Match(m.Groups[2].Value.ToUpperInvariant());
            return (m.Groups[1].Value == "2" ? "ps2" : "psx", number.Success ? $"{number.Groups[1].Value}-{number.Groups[2].Value}{number.Groups[3].Value}" : null);
        }
        return disc.Find("PSX.EXE") is not null ? ("psx", null) : null;
    }

    [GeneratedRegex(@"BOOT(2?)\s*=\s*cdrom0?:\\*(\S+)", RegexOptions.IgnoreCase)] private static partial Regex Boots();
    [GeneratedRegex(@"([A-Z]{4})[_-](\d{3})\.?(\d{2})")] private static partial Regex Name();
    [GeneratedRegex(@"^\s*FILE\s+(?:""([^""]+)""|(\S+))", RegexOptions.IgnoreCase | RegexOptions.Multiline)] private static partial Regex Lines();

    private static byte[] Head(string path, int count, long at = 0) { using var f = Open(path); return Head(f, count, at); }
    private static byte[] Head(Stream f, int count, long at = 0) { var b = new byte[count]; if (at < f.Length) { f.Position = at; f.ReadAtLeast(b, count, false); } return b; }
    private static string Packing(string path) => Encoding.ASCII.GetString(Head(path, 8));
    private static bool Begins(string path, ReadOnlySpan<byte> with) => Head(path, with.Length).AsSpan().SequenceEqual(with);
    /// <summary>Whether a .chd holds more than a CD can.</summary>
    private static bool Large(Stream file) => System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(Head(file, 40).AsSpan(32)) > 1UL << 30;

    /// <summary>The first of these consoles that has a game of this name, or else the first.</summary>
    internal static string ByName(string name, params string[] systems)
        => systems.FirstOrDefault(s => GameSystem.Of(s) is { } of && Facts.Of(of).Named(name) is not null) ?? systems.FirstOrDefault(s => GameSystem.Of(s) is { } of && Facts.Of(of).Alike(name) is not null) ?? systems[0];

    /// <summary>A disc of the GameCube or the Wii, which begins with four letters for the game, two for the maker and a mark. Null when it is another one.</summary>
    private static (string, string?)? Cube(string path)
    {
        var head = Head(path, 0x90);
        if (head.AsSpan().StartsWith("RVZ\x1"u8) || head.AsSpan().StartsWith("WIA\x1"u8)) return head[0x4B] is 1 or 2 ? Mark(head.AsSpan(0x58)) : null;
        // The first disc in it begins with the second piece.
        if (head.AsSpan().StartsWith("WBFS"u8)) return head[8] is >= 9 and <= 16 ? Mark(Head(path, 0x20, 1L << head[8])) : null;
        if (head.AsSpan().StartsWith("CISO"u8)) return Mark(Head(path, 0x20, 0x8000));
        if (!head.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x01, 0xC0, 0x0B, 0xB1])) return Mark(head);
        // In pieces that are packed each. The places of the pieces and their checksums come before them.
        if (BitConverter.ToInt32(head, 28) is not (> 0 and < 1 << 22 and var pieces)) return null;
        var first = new byte[0x20];
        using var f = Open(path);
        f.Position = 32 + 12L * pieces;
        if (BitConverter.ToInt64(head, 32) < 0) f.ReadAtLeast(first, first.Length, false);
        else using (var z = new System.IO.Compression.ZLibStream(f, System.IO.Compression.CompressionMode.Decompress)) z.ReadAtLeast(first, first.Length, false);
        return Mark(first);
    }

    private static (string, string?)? Mark(ReadOnlySpan<byte> disc)
    {
        var wii = disc.Slice(0x18, 4).SequenceEqual((ReadOnlySpan<byte>)[0x5D, 0x1C, 0x9E, 0xA3]);
        if (!wii && !disc.Slice(0x1C, 4).SequenceEqual((ReadOnlySpan<byte>)[0xC2, 0x33, 0x9F, 0x3D])) return null;
        var id = Encoding.ASCII.GetString(disc[..4]);
        return (wii ? Remote.Id : "gc", id.All(char.IsAsciiLetterOrDigit) ? id : null);
    }

    /// <summary>A game that was bought in the shop of the Wii. Its ticket, after what proves who made it, has its four letters.</summary>
    private static (string, string?)? Channel(string path)
    {
        var head = Head(path, 0x20);
        if (!head.AsSpan().StartsWith((ReadOnlySpan<byte>)[0, 0, 0, 0x20, (byte)'I', (byte)'s', 0, 0])) return null;
        long Part(int at) => (System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(at)) + 63L) & ~63L;
        var title = Head(path, 8, 64 + Part(8) + Part(12) + 0x1DC);
        var id = Encoding.ASCII.GetString(title, 4, 4);
        return (Remote.Id, id.All(char.IsAsciiLetterOrDigit) ? id : null);
    }

    /// <summary>Whether a program was made for the Wii: only its processor has the register that each of them sets at the start.</summary>
    private static bool ForWii(string path)
    {
        var all = Head(path, (int)Math.Min(new FileInfo(path) is { Exists: true } file ? file.Length : 1 << 20, 32 << 20));
        static uint At(ReadOnlySpan<byte> from, int at) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(from[at..]);
        // Seven pieces of program, each with its place in the file and its length.
        for (var i = 0; i < 7 && all.Length >= 0x100; i++)
        {
            var (from, length) = (At(all, i * 4), At(all, 0x90 + i * 4));
            for (var at = (long)from; at + 4 <= Math.Min(from + (long)length, all.Length); at += 4) if ((At(all, (int)at) & 0xFC1FFFFF) == 0x7C13FBA6) return true;
        }
        return false;
    }

    /// <summary>A disc of the Xbox or the Xbox 360, whose files are in a tree of their maker's own. The program it begins with tells them apart. Null when it is another one.</summary>
    private static (string, string?)? Box(string path)
    {
        using var f = Open(path);
        // Copies of whole discs have a film for DVD players before the game, whose length has changed over the years.
        foreach (var from in (ReadOnlySpan<long>)[0, 0x18300000, 0xFD90000, 0x2080000])
        {
            if (Part(from + 0x10000, 28) is not { } about || !about.AsSpan().StartsWith("MICROSOFT*XBOX*MEDIA"u8)) continue;
            var size = BitConverter.ToInt32(about, 24);
            if (size is <= 0 or > 1 << 20 || Part(from + BitConverter.ToUInt32(about, 20) * 2048L, size) is not { } folder) return null;
            if (Find(folder, "default.xex") is { } later) return ("x360", Numbered(f, from + later * 2048L));
            return Find(folder, "default.xbe") is { } first ? ("xbox", Title(from + first * 2048L)) : null;
        }
        return null;

        // Names that come before this one are at the left, others at the right.
        static uint? Find(byte[] folder, string name)
        {
            for (int at = 0, steps = 0; at + 14 <= folder.Length && at + 14 + folder[at + 13] <= folder.Length && steps < 64; steps++)
            {
                var order = string.Compare(name, Encoding.ASCII.GetString(folder, at + 14, folder[at + 13]), StringComparison.OrdinalIgnoreCase);
                if (order == 0) return BitConverter.ToUInt32(folder, at + 4);
                var next = BitConverter.ToUInt16(folder, at + (order < 0 ? 0 : 2));
                if (next is 0 or 0xFFFF) return null;
                at = next * 4;
            }
            return null;
        }

        byte[]? Part(long at, int count) { var b = new byte[count]; if (at + count > f.Length) return null; f.Position = at; f.ReadExactly(b); return b; }
        // Two letters for the maker and a number, as they are printed on the disc.
        string? Title(long program)
        {
            if (Part(program, 0x120) is not { } head || !head.AsSpan().StartsWith("XBEH"u8)) return null;
            var at = (long)BitConverter.ToUInt32(head, 0x118) - BitConverter.ToUInt32(head, 0x104);
            if (at < 0 || Part(program + at, 12) is not { } about) return null;
            var (number, second, first) = (BitConverter.ToUInt16(about, 8), (char)about[10], (char)about[11]);
            return char.IsAsciiLetterOrDigit(first) && char.IsAsciiLetterOrDigit(second) ? $"{first}{second}-{number:000}" : null;
        }
    }

    // ---- Xbox 360 ----

    /// <summary>Stands for the ending of a download from the shop of the Xbox 360. Those have none: their names are 40 letters and digits, or a few more.</summary>
    public const string Download = ".live";
    /// <summary>The ending of a file in small letters, by which its console is found.</summary>
    public static string Ending(string path) => Path.GetExtension(path) is { Length: > 0 } e ? e.ToLowerInvariant() : Path.GetFileName(path) is { Length: >= 40 and <= 42 } name && name.All(char.IsAsciiHexDigit) ? Download : "";

    /// <summary>The number of a program for the Xbox 360, as it is printed on its disc. Everything in there has its highest byte first.</summary>
    private static string? Numbered(Stream f, long program)
    {
        var head = Head(f, 0x1000, program);
        if (!head.AsSpan().StartsWith("XEX2"u8)) return null;
        // What is known of it comes in pairs: what it is, and where that is.
        for (int i = 0, at = 0x18; i < Big(head, 0x14) && at + 8 <= head.Length; i++, at += 8)
            if (Big(head, at) == 0x00040006) return Printed(Big(Head(f, 16, program + Big(head, at + 4)), 12));
        return null;
    }
    private static uint Big(byte[] from, int at) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(from.AsSpan(at));
    /// <summary>Two letters for the maker and a number. Programs that people made themselves have none.</summary>
    internal static string? Printed(uint title) => ((char)(title >> 24), (char)(title >> 16 & 255)) is var (first, second) && char.IsAsciiLetterOrDigit(first) && char.IsAsciiLetterOrDigit(second) ? $"{first}{second}-{title & 0xFFFF:0000}" : null;

    /// <summary>A program for the Xbox 360, or a download with everything in it. Updates and extras of a game come in such files too, and are none.</summary>
    private static (string, string?)? Three(string path)
    {
        using var f = Open(path);
        if (Ending(path) == ".xex") return Head(f, 4).AsSpan().SequenceEqual("XEX2"u8) ? ("x360", Numbered(f, 0)) : null;
        return Head(f, 0x364) is var head && IsDownload(head) ? ("x360", Printed(Big(head, 0x360))) : null;
    }
    /// <summary>Discs that were bought in the shop, games that were only sold there, and samples of games.</summary>
    private static bool IsDownload(byte[] head) => Encoding.ASCII.GetString(head, 0, 4) is "LIVE" or "PIRS" or "CON " && Big(head, 0x344) is 0x7000 or 0xD0000 or 0x80000;

    /// <summary>The name that a download has written in it, first in English.</summary>
    private static string? Inscribed(string path)
    {
        try { using var f = Open(path); return Encoding.BigEndianUnicode.GetString(Head(f, 0x100, 0x411)).Split('\0')[0].Trim() is { Length: > 0 } name ? name : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>A disc of the PlayStation 3. Its name and number stand before everything else, also when the rest is locked. Null when it is another one.</summary>
    private static (string, string?)? Third(string path)
    {
        var head = Head(path, 0x20, 0x800);
        return head.AsSpan().StartsWith("PlayStation3\0"u8) ? ("ps3", Number(Encoding.ASCII.GetString(head, 0x10, 0x10))) : null;
    }

    /// <summary>The files that may lie beside a locked disc of the PlayStation 3 and open it. Without its key it can't be played, so it goes wherever the disc goes.</summary>
    public static IEnumerable<string> Keys(Game g, string path) => g.Console.Id == "ps3" && path.EndsWith(".iso", StringComparison.OrdinalIgnoreCase) ? [Path.ChangeExtension(path, ".dkey"), Path.ChangeExtension(path, ".key")] : [];

    /// <summary>Whether a file belongs to a game that is a folder, and isn't the one that stands for it.</summary>
    public static bool Within(string folder, IReadOnlySet<string> games)
    {
        for (var at = folder; at is not null; at = Path.GetDirectoryName(at)) if (games.Contains(at)) return true;
        return false;
    }

    /// <summary>Whether a file stands for all of its folder: the program a game of the Xbox 360 begins with, and two kinds for the PlayStation 3.</summary>
    public static bool Stands(string path) => Path.GetExtension(path).ToLowerInvariant() is ".sfb" or ".sfo" || Path.GetFileName(path).Equals("default.xex", StringComparison.OrdinalIgnoreCase);

    /// <summary>What a game is called that is in no list: by its file, or by its folder when it is one.</summary>
    public static string Called(string path)
    {
        if (WiiU.Called(path) is { } called) return called;
        if (Ending(path) == Download) return Inscribed(path) ?? Path.GetFileName(path);
        if (!Stands(path) || Path.GetDirectoryName(path) is not { } folder) return Path.GetFileNameWithoutExtension(path);
        return Path.GetFileName(folder) is { Length: > 0 } name ? name : path.EndsWith(".xex", StringComparison.OrdinalIgnoreCase) ? "Xbox 360" : "PlayStation 3";
    }

    private static (string, string?)? Folder(string path)
    {
        var all = Head(path, (int)Math.Min(new FileInfo(path).Length, 1 << 16));
        if (all.AsSpan().StartsWith(".SFB"u8)) return ("ps3", Number(Encoding.ASCII.GetString(all)));
        if (!all.AsSpan().StartsWith("\0PSF"u8) || !File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "USRDIR", "EBOOT.BIN"))) return null;
        return ("ps3", Number(Encoding.ASCII.GetString(all)));
    }

    private static string? Number(string text) => Numbers().Match(text) is { Success: true } m ? $"{m.Groups[1].Value}-{m.Groups[2].Value}" : null;
    [GeneratedRegex(@"\b([BNMX][CLP][A-Z]{2})-?(\d{5})(?!\d)")] private static partial Regex Numbers();

    /// <summary>A disc of the Dreamcast, by the first piece of its game. Null when it is another one.</summary>
    private static (string, string?)? Dream(string path)
    {
        var head = Head(path, 0x100);
        if (head.AsSpan(1, 10).IndexOfAnyExcept((byte)255) < 0) head = head[16..];
        return head.AsSpan().StartsWith("SEGA SEGAKATANA"u8) ? ("dc", Bare(Encoding.ASCII.GetString(head, 0x40, 10))) : null;
    }

    /// <summary>The number of a disc without what is written another way on its case: "MK-51000", "MK-51000 " and "51000" are the same.</summary>
    internal static string? Bare(string number) => Regex.Replace(number.Trim(), @"^MK|\W", "") is { Length: > 0 } bare ? bare : null;

    /// <summary>A copy made with DiscJuggler, which says so at its end. Only those of the Dreamcast are played from such files.</summary>
    private static bool Juggled(Stream f) => f.Length > 8 && BitConverter.ToUInt32(Head(f, 4, f.Length - 8)) is 0x80000004 or 0x80000005 or 0x80000006;

    /// <summary>The files in a .gdi, which has a line for each track: its number, where it begins, its kind, how large a piece is, the file and where in it.</summary>
    internal static IEnumerable<string> Sheets(string text) => Sheet().Matches(text).Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
    [GeneratedRegex(@"^\s*\d+\s+\d+\s+\d+\s+\d+\s+(?:""([^""]+)""|(\S+))\s+-?\d+\s*$", RegexOptions.Multiline)] private static partial Regex Sheet();

    /// <summary>Whether a file only names the pieces of a disc that lie beside it.</summary>
    public static bool IsSheet(string path) => Path.GetExtension(path).ToLowerInvariant() is ".cue" or ".gdi";

    /// <summary>A .chd says of each track what it is, and those of the Dreamcast have a kind of their own.</summary>
    private static bool Giga(Stream file)
    {
        var head = Head(file, 64);
        // The later kinds have it here.
        if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(12)) != 5) return false;
        var at = System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(head.AsSpan(48));
        for (var steps = 0; at != 0 && at < (ulong)file.Length && steps < 8; steps++)
        {
            var one = Head(file, 16, (long)at);
            if (one.AsSpan().StartsWith("CHGD"u8) || one.AsSpan().StartsWith("CHGT"u8)) return true;
            at = System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(one.AsSpan(8));
        }
        return false;
    }

    /// <summary>The files a .cue or .gdi is made of, in their order.</summary>
    public static IEnumerable<string> Tracks(string cue) => (cue.EndsWith(".gdi", StringComparison.OrdinalIgnoreCase) ? Sheets(Text(cue)) : Named(Text(cue))).Select(n => Beside(cue, n));
    /// <summary>The same, as they are written there.</summary>
    public static IEnumerable<string> Named(string text) => Lines().Matches(text).Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);

    /// <summary>The discs in a .m3u.</summary>
    public static IEnumerable<string> Listed(string list) => Text(list).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#').Select(l => Beside(list, l));

    // Names in such files come from anywhere, and some hold what no path can.
    private static string Beside(string file, string name) { try { return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, name)); } catch (ArgumentException) { return ""; } }

    private static string? Packed(Stream f)
    {
        var head = new byte[16];
        if (f.ReadAtLeast(head, 16, false) < 16 || !head.AsSpan().StartsWith("\0PBP"u8)) return null;
        var (from, to) = (BitConverter.ToUInt32(head, 8), BitConverter.ToUInt32(head, 12));
        if (to <= from || to - from > 1 << 16) return null;
        var about = new byte[to - from];
        f.Position = from;
        f.ReadExactly(about);
        return Regex.Match(Encoding.ASCII.GetString(about), @"([A-Z]{4})(\d{5})\0") is { Success: true } m ? $"{m.Groups[1].Value}-{m.Groups[2].Value}" : null;
    }

    /// <summary>A CD or DVD as a file, either only what is on it or with everything around each piece of it.</summary>
    private sealed class Image
    {
        private readonly Stream _file;
        private readonly int _size = 2048, _skip, _piece, _shift;

        public Image(Stream file)
        {
            _file = file;
            _file.Position = 0;
            var head = new byte[24];
            var all = _file.ReadAtLeast(head, 24, false) == 24;
            // Packed in pieces of a sector, mostly: .cso.
            if (all && head.AsSpan().StartsWith("CISO"u8)) { (_piece, _shift) = (BitConverter.ToInt32(head, 16), head[21]); if (_piece is < 2048 or > 1 << 24 || _piece % 2048 != 0 || _shift > 16) throw new InvalidDataException("A packed disc of an unknown kind."); }
            else if (all && head.AsSpan(0, 12).SequenceEqual((ReadOnlySpan<byte>)[0, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 0])) (_size, _skip) = (2352, head[15] == 2 ? 24 : 16);
        }

        /// <summary>Where a piece of a packed disc is, after what stands before all of them. The highest bit says that it is not packed.</summary>
        private byte[]? Unpack(long sector)
        {
            var two = new byte[8];
            _file.Position = 24 + sector * 2048 / _piece * 4;
            if (_file.ReadAtLeast(two, 8, false) < 8) return null;
            var (at, plain) = ((long)(BitConverter.ToUInt32(two) & 0x7FFFFFFF) << _shift, two[3] >= 0x80);
            var piece = new byte[_piece];
            _file.Position = at;
            if (plain) _file.ReadAtLeast(piece, _piece, false);
            else { using var z = new System.IO.Compression.DeflateStream(_file, System.IO.Compression.CompressionMode.Decompress, true); z.ReadAtLeast(piece, _piece, false); }
            return piece.AsSpan((int)(sector * 2048 % _piece), 2048).ToArray();
        }

        private byte[]? Read(long sector, int count = 1)
        {
            var all = new byte[count * 2048];
            if (_piece > 0)
            {
                for (var i = 0; i < count; i++) if (Unpack(sector + i) is { } p) p.CopyTo(all, i * 2048); else return null;
                return all;
            }
            for (var i = 0; i < count; i++)
            {
                _file.Position = (sector + i) * _size + _skip;
                if (_file.ReadAtLeast(all.AsSpan(i * 2048, 2048), 2048, false) < 2048) return null;
            }
            return all;
        }

        /// <summary>The first 2 KB of a file in the outermost folder.</summary>
        public byte[]? Find(string name)
        {
            if (Read(16) is not { } about || !about.AsSpan(1, 5).SequenceEqual("CD001"u8)) return null;
            var (at, size) = (BitConverter.ToUInt32(about, 158), BitConverter.ToInt32(about, 166));
            if (size is <= 0 or > 1 << 20 || Read(at, (size + 2047) / 2048) is not { } folder) return null;
            for (var i = 0; i < folder.Length - 33;)
            {
                int length = folder[i];
                if (length == 0) { i = (i / 2048 + 1) * 2048; continue; } // No entry goes over the end of a sector.
                if (i + 33 + folder[i + 32] <= folder.Length && Encoding.ASCII.GetString(folder, i + 33, folder[i + 32]).Split(';')[0].Equals(name, StringComparison.OrdinalIgnoreCase)) return Read(BitConverter.ToUInt32(folder, i + 2));
                i += length;
            }
            return null;
        }
    }

    /// <summary>"Final Fantasy VII (USA) (Disc 2)" is number 2 of "Final Fantasy VII (USA)".</summary>
    public static (string Name, int Number) Part(string name)
    {
        var m = Regex.Match(name, @"\s*[\(\[]Dis[ck] (\d+)(?: of \d+)?[\)\]]", RegexOptions.IgnoreCase);
        // Floppy disks mostly have it without brackets.
        if (!m.Success) m = Regex.Match(name, @"(?<=\S)[\s_-]+Disk[ _]?(\d{1,2})(?: of \d+)?$", RegexOptions.IgnoreCase);
        return m.Success ? (name.Remove(m.Index, m.Length), int.Parse(m.Groups[1].Value)) : (name, 0);
    }
}
