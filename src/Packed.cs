using System.IO;
using System.Text.Json.Serialization;
using SharpCompress.Archives;
using SharpCompress.Archives.SevenZip;
using SharpCompress.Archives.Zip;

namespace VibeCast.Retro;

/// <summary>
/// Games of the PlayStation inside .zip and .7z files. What is in there is told without unpacking it, from the list of its files and the first
/// pieces of a disc. A disc goes by the place of its archive and its own place in there, with a sign between them that no path can have.
/// </summary>
internal static class Packed
{
    private const char Mark = '|';
    /// <summary>No archive with games is larger.</summary>
    public const long Largest = 8L << 30;
    private static readonly string[] Lists = [".cue", ".chd", ".pbp"];
    /// <summary>Disks of a Macintosh. The ending .img is also one of the pieces of a CD, so what is in it has to tell.</summary>
    private static readonly string[] Disks = [".dsk", ".img", ".image", ".dc42", ".hfv", ".hda", ".toast", ".cdr"];
    /// <summary>What a disc can be made of. Nothing else is unpacked.</summary>
    private static readonly string[] Pieces = [.. Lists, ".bin", ".img", ".iso", ".sbi", ".sub", ".ccd", ".wav", ".mp3", ".ogg", ".flac", ".ape", .. Disks];

    /// <summary>A disc in an archive.</summary>
    /// <param name="Name">What it is called: by its own file, or by the archive when it is alone in there.</param>
    internal sealed record Disc([property: JsonPropertyName("i")] string Inside, [property: JsonPropertyName("n")] string Name, [property: JsonPropertyName("c")] uint Crc, [property: JsonPropertyName("l")] long Length,
        [property: JsonPropertyName("s")] string? Serial, [property: JsonPropertyName("o")] string System);

    /// <summary>By its ending. Which of the two it really is, its first bytes tell.</summary>
    public static bool Is(string path) => Path.GetExtension(path).ToLowerInvariant() is ".zip" or ".7z" || MacPack.Is(path);
    public static string At(string archive, string inside) => $"{archive}{Mark}{inside}";
    /// <summary>The file on the drive: the archive, for a disc that is in one.</summary>
    public static string File(string path) => path.IndexOf(Mark) is >= 0 and var at ? path[..at] : path;
    /// <summary>The place in the archive, or null for a file of its own.</summary>
    public static string? Inside(string path) => path.IndexOf(Mark) is >= 0 and var at ? path[(at + 1)..] : null;

    /// <summary>Whether it is a file by which a disc is known.</summary>
    public static bool IsList(string name) => Lists.Contains(Ending(name)) || Disks.Contains(Ending(name));
    private static ReadOnlySpan<byte> Seven => [(byte)'7', (byte)'z', 0xBC, 0xAF, 0x27, 0x1C];
    /// <summary>By what is in it.</summary>
    public static bool IsSeven(string path) { using var f = DiscFile.Open(path); var head = new byte[6]; f.ReadAtLeast(head, 6, false); return head.AsSpan().SequenceEqual(Seven); }

    /// <summary>Opens either kind, whatever its name says.</summary>
    public static IArchive Open(Stream file)
    {
        var head = new byte[6];
        file.Position = 0;
        file.ReadAtLeast(head, 6, false);
        file.Position = 0;
        var how = new SharpCompress.Readers.ReaderOptions { LeaveStreamOpen = true };
        if (head.AsSpan().SequenceEqual(Seven)) return SevenZipArchive.OpenArchive(file, how);
        if (head.AsSpan().StartsWith("PK\x3\x4"u8) || head.AsSpan().StartsWith("PK\x5\x6"u8)) return ZipArchive.OpenArchive(file, how);
        throw new InvalidDataException("It isn't a .zip or .7z file.");
    }

    /// <summary>The files in there, in their order.</summary>
    public static List<IArchiveEntry> Files(IArchive all) => [.. all.Entries.Where(e => !e.IsDirectory && e.Key is not null)];
    public static bool IsPiece(IArchiveEntry e) => IsPiece(e.Key!);
    public static bool IsPiece(string name) => Pieces.Contains(Ending(name));

    private static string Ending(string key) => Path.GetExtension(key).ToLowerInvariant();
    private static string Stem(string key) => Path.GetFileNameWithoutExtension(key);
    private static string Folder(string key) => (Path.GetDirectoryName(key) ?? "").Replace('\\', '/');

    /// <summary>The discs in an archive, or none. It can also be one that is not on this PC.</summary>
    public static List<Disc> Look(string path)
    {
        using var file = DiscFile.Open(path);
        // What is damaged goes wrong in many ways in there.
        try { return Look(file, path); }
        catch (Exception e) when (e is not (IOException or OperationCanceledException or InvalidDataException or UnauthorizedAccessException) && !Shared.IsTrouble(e)) { throw new InvalidDataException(e.Message, e); }
    }

    private static List<Disc> Look(Stream file, string path)
    {
        if (MacPack.Is(path)) return [.. MacPack.Disks(file, path).Select(d => new Disc(d.File, d.Name, Library.Sum(d.Name.ToLowerInvariant()), d.Size, null, Mac.Id))];
        using var all = Open(file);
        var files = Files(all);
        var lists = files.Where(e => Lists.Contains(Ending(e.Key!))).OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase).ToList();
        if (lists.Count == 0) lists = [.. files.Where(e => Disks.Contains(Ending(e.Key!))).OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase)];
        if (lists.Count == 0) return [];
        var own = Path.GetFileNameWithoutExtension(path);
        string Name(IArchiveEntry e, int i)
        {
            var name = Stem(e.Key!);
            if (DiscFile.Part(name).Number > 0) return name;
            // With a list of discs, those are one game, also when their names don't say so.
            return lists.Count == 1 ? own : files.Any(f => Ending(f.Key!) == ".m3u") && lists.All(l => DiscFile.Part(Stem(l.Key!)).Number == 0) ? $"{own} (Disc {i + 1})" : name;
        }
        var found = new List<Disc>();
        foreach (var game in lists.Select((e, i) => (Entry: e, Name: Name(e, i))).GroupBy(d => DiscFile.Part(d.Name) is { Number: > 0 } p ? p.Name : d.Entry.Key!, StringComparer.OrdinalIgnoreCase))
        {
            // The first disc tells for all. The others may only come after everything before them was unpacked.
            var discs = game.OrderBy(d => DiscFile.Part(d.Name).Number).ToList();
            if (Peek(all, files, discs[0].Entry, discs[0].Name, out var track) is not var (system, serial) || system is not ("psx" or Mac.Id)) continue;
            // A Mac has no use for the list of the tracks, and it may name others only. It gets the one with the files.
            if (system == Mac.Id && track is not null && track != discs[0].Entry) { found.Add(new(track.Key!, discs[0].Name, Library.Sum(discs[0].Name.ToLowerInvariant()), track.Size, null, system)); continue; }
            foreach (var (e, name) in discs)
            {
                var number = e == discs[0].Entry ? serial : null;
                found.Add(new(e.Key!, name, Library.Sum(number ?? name.ToLowerInvariant()), Math.Max(1, files.Where(f => Belongs(f, e)).Sum(f => f.Size)), number, system));
            }
        }
        return found;
    }

    private static bool Belongs(IArchiveEntry piece, IArchiveEntry list) => piece == list || Ending(list.Key!) == ".cue" && IsPiece(piece) && Folder(piece.Key!) == Folder(list.Key!) && Stem(piece.Key!).StartsWith(Stem(list.Key!), StringComparison.OrdinalIgnoreCase);

    /// <summary>What a disc is, from as little of it as possible.</summary>
    private static (string System, string? Serial)? Peek(IArchive all, List<IArchiveEntry> files, IArchiveEntry disc, string name, out IArchiveEntry from)
    {
        from = disc;
        // In a solid archive a file only comes after all that stands before it.
        bool Near(IArchiveEntry e, long most) => !all.IsSolid || files.TakeWhile(f => f != e).Sum(f => f.Size) <= most;
        if (disc.IsEncrypted) return null;
        if (Ending(disc.Key!) == ".cue")
        {
            string? first = null;
            if (disc.Size < 1 << 16 && Near(disc, 1 << 20)) using (var s = disc.OpenEntryStream()) using (var r = new StreamReader(s)) first = DiscFile.Named(r.ReadToEnd()).FirstOrDefault() is { } f ? Path.GetFileName(f) : null;
            var stem = Stem(disc.Key!);
            bool Starts(string key) => Stem(key).StartsWith(stem, StringComparison.OrdinalIgnoreCase);
            bool One(string key) => System.Text.RegularExpressions.Regex.IsMatch(Stem(key), @"Track 0*1\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            // Without having read it, the names tell which file its first track is in.
            var track = files.Where(f => Folder(f.Key!) == Folder(disc.Key!) && Ending(f.Key!) is ".bin" or ".img" or ".iso")
                .OrderBy(f => Path.GetFileName(f.Key!).Equals(first, StringComparison.OrdinalIgnoreCase) ? 0 : Stem(f.Key!).Equals(stem, StringComparison.OrdinalIgnoreCase) ? 1 : Starts(f.Key!) && One(f.Key!) ? 2 : Starts(f.Key!) ? 3 : One(f.Key!) ? 4 : 5)
                .ThenByDescending(f => f.Size).FirstOrDefault();
            if (track is null) return null;
            from = track;
        }
        (string, string?) ByName() => (DiscFile.ByName(name, "psx", "ps2"), null);
        var floppy = Disks.Contains(Ending(disc.Key!));
        if (!Near(from, Ahead.Most)) return floppy ? null : ByName();
        using var stream = from.OpenEntryStream();
        try { return floppy ? Mac.Look(new Ahead(stream, from.Size)) is null ? null : (Mac.Id, null) : DiscFile.Look(new Ahead(stream, from.Size), Ending(from.Key!), name) ?? Cd(from); }
        catch (TooFar) { return floppy ? null : ByName(); }
        (string, string?)? Cd(IArchiveEntry e) { using var again = e.OpenEntryStream(); return Mac.Look(new Ahead(again, e.Size)) is null ? null : (Mac.Id, null); }
    }

    /// <summary>What a disk of a Macintosh in an archive has on it, or null when it can't be told without unpacking much.</summary>
    public static Mac.Volume? Volume(string path)
    {
        if (Inside(path) is not { } inside) return null;
        try
        {
            using var file = DiscFile.Open(File(path));
            if (MacPack.Is(File(path))) return MacPack.Disks(file, File(path)).Find(d => d.File == inside)?.Volume;
            using var all = Open(file);
            var files = Files(all);
            if (files.FirstOrDefault(f => f.Key == inside) is not { IsEncrypted: false } disk || all.IsSolid && files.TakeWhile(f => f != disk).Sum(f => f.Size) > Ahead.Most) return null;
            using var stream = disk.OpenEntryStream();
            return Mac.Look(new Ahead(stream, disk.Size));
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return null; }
    }

    internal sealed class TooFar : Exception;

    /// <summary>The beginning of a file that can only be read forwards, as one in which any place can be read. What was read is kept.</summary>
    internal sealed class Ahead(Stream from, long length) : Stream
    {
        public const int Most = 32 << 20;
        private readonly MemoryStream _read = new();
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get; set; }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> to)
        {
            var end = Math.Min(Position + to.Length, length);
            if (Position >= end) return 0;
            if (end > Most) throw new TooFar();
            var piece = new byte[1 << 16];
            _read.Position = _read.Length;
            while (_read.Length < end && from.Read(piece) is > 0 and var n) _read.Write(piece, 0, n);
            _read.Position = Math.Min(Position, _read.Length);
            var got = _read.Read(to[..(int)(end - Position)]);
            Position += got;
            return got;
        }
        public override long Seek(long offset, SeekOrigin origin) => Position = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => Position + offset, _ => Length + offset };
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
