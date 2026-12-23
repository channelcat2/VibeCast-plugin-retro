using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace VibeCast.Retro;

/// <summary>
/// Games for the Macintosh as people sent them around: in a StuffIt archive, which may be wrapped once more. There is a copy of a disk in it, or
/// the files of the game by themselves. Those are put on a disk of their own. Both come out as something the emulator can read.
/// </summary>
internal static partial class MacPack
{
    /// <summary>A disk that comes out of an archive.</summary>
    /// <param name="File">What it is called once it is unpacked.</param>
    /// <param name="Volume">What it is, or null when that is only known afterwards.</param>
    internal sealed record Disk(string File, string Name, long Size, Mac.Volume? Volume, Action<Stream, Action<long>, CancellationToken> Write);

    /// <summary>By its name. Browsers and archives of old programs put a line before or after the endings.</summary>
    public static bool Is(string path) => Named().IsMatch(path);
    [GeneratedRegex(@"\.(sit|sea|hqx)_?$|\.(sit|sea|image|img|toast|dsk)_?\.bin$", RegexOptions.IgnoreCase)] private static partial Regex Named();
    [GeneratedRegex(@"_?\.(sit|sea|hqx|bin|image|img|dsk|toast|smi)_?$", RegexOptions.IgnoreCase)] private static partial Regex Ending();
    [GeneratedRegex(@"(?<=[A-Za-z])(?=v?\d+\.\d)")] private static partial Regex Version();
    /// <summary>A file without all its endings, and with spaces: Leprechaun_3.0.image_.sit is Leprechaun 3.0.</summary>
    public static string Called(string path)
    {
        var name = Path.GetFileName(path);
        while (Ending().Replace(name, "") is { Length: > 0 } less && less != name) name = less;
        return Version().Replace(name.Replace('_', ' '), " ").Trim();
    }

    /// <summary>All disks in an archive. Its file has to stay open until they are written.</summary>
    public static List<Disk> Disks(Stream file, string path)
    {
        try { return Look(file, Called(path)); }
        // What is damaged goes wrong in many ways in there.
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or OverflowException) { throw new InvalidDataException("The archive is damaged.", e); }
    }

    private static List<Disk> Look(Stream file, string name)
    {
        if (StuffIt.Read(file, 0, 1024) is var head && Encoding.Latin1.GetString(head).Contains("(This file must be converted with BinHex", StringComparison.Ordinal)) file = Hexed(file);
        if (StuffIt.Begin(file) is null)
        {
            // Only wrapped, without being packed.
            if (!StuffIt.Wrapped(head = StuffIt.Read(file, 0, 128))) return [];
            var length = StuffIt.Long(head, 83);
            if (128 + length > file.Length) return [];
            var alone = new StuffIt.Item(-1, head[2..(2 + head[1])], StuffIt.Long(head, 65), StuffIt.Long(head, 69), head[73], 0, 0, new(0, 128, length, length, 0), new(0, 128 + (length + 127 & ~127L), StuffIt.Long(head, 87), StuffIt.Long(head, 87), 0), false);
            return Image(file, alone, name, true) is { } one ? [one] : [];
        }
        var all = StuffIt.Look(file);
        var files = all.Items.Where(i => !i.Locked).ToList();
        if (files.Count == 0) return [];
        var images = files.Where(Likely).Select(i => (Item: i, Disk: Image(file, i, name, false))).Where(i => i.Disk is not null).ToList();
        if (images.Count == 1) return [images[0].Disk! with { Name = name }];
        if (images.Count > 1) return [.. images.Select((i, n) => i.Disk! with { File = $"{n + 1}.dsk", Name = Called(MacApps.Text(i.Item.Name)) })];
        if (!files.Exists(f => f.IsProgram)) return [];
        if (files.Find(f => !StuffIt.Knows(f.Data) || !StuffIt.Knows(f.Resources)) is { } strange) throw new NotSupportedException($"{MacApps.Text(strange.Name)} is packed in a way that isn't known.");
        (long, Func<Stream>) Part(StuffIt.Part p) => (p.Length, () => StuffIt.Open(file, p));
        var disk = new MacDisk([.. name.Where(c => c is >= ' ' and < (char)127).Select(c => (byte)c)], [.. all.Folders.Select(f => new MacDisk.Folder(f.In, f.Name, f.Made, f.Changed))],
            [.. files.Select(f => new MacDisk.File(f.In, f.Name, f.Type, f.Creator, f.Flags, f.Made, f.Changed, Part(f.Data), Part(f.Resources)))]);
        return [new("1.dsk", name, disk.Size, new(name, false, false, disk.Size), disk.Write)];
    }

    // ---- Copies of disks ----

    private static bool Likely(StuffIt.Item i) => !i.IsProgram && StuffIt.Knows(i.Data) && i.Data.Length >= 400 << 10
        && (Encoding.Latin1.GetString(BitConverter.GetBytes(System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(i.Type))) is "dImg" or "DIMG" or "dimg" or "rohd" or "hdro" or "devi" or "CDr3" or "CDr4"
            || i.Data.Length % 512 == 0 || Ending().IsMatch(MacApps.Text(i.Name)) || i.Resources.Length > 0 && i.Data.Length > 100 << 10);

    private static Disk? Image(Stream file, StuffIt.Item i, string name, bool bare)
    {
        Stream Open() => bare ? new Slice(file, i.Data.At, i.Data.Length) : StuffIt.Open(file, i.Data);
        Mac.Volume? volume = null;
        using (var ahead = Open())
            try { volume = Mac.Look(new Packed.Ahead(ahead, i.Data.Length)); }
            catch (Packed.TooFar) { }
        // One that was made smaller often begins like any other, so this comes first.
        if (i.Resources.Length is > 0 and <= 16 << 20 && StuffIt.Knows(i.Resources))
        {
            using var second = bare ? new Slice(file, i.Resources.At, i.Resources.Length) : StuffIt.Open(file, i.Resources);
            var resources = new byte[i.Resources.Length];
            second.ReadExactly(resources);
            if (Resource(resources, "bcem"u8) is { Length: >= 128 } list) return Pieces(list, Open, name, volume);
        }
        return volume is null ? null : new("1.dsk", name, i.Data.Length, volume, (to, wrote, ct) =>
        {
            using var from = Open();
            var piece = new byte[1 << 18];
            while (from.Read(piece, 0, piece.Length) is > 0 and var n) { ct.ThrowIfCancellationRequested(); to.Write(piece, 0, n); wrote(n); }
        });
    }

    /// <summary>The first resource of a kind.</summary>
    internal static byte[]? Resource(byte[] all, ReadOnlySpan<byte> kind)
    {
        if (all.Length < 16) return null;
        var (data, map) = ((int)StuffIt.Long(all, 0), (int)StuffIt.Long(all, 4));
        var kinds = map + StuffIt.Short(all, map + 24);
        for (int i = 0, count = StuffIt.Short(all, kinds) + 1; i < count && i < 4096; i++)
        {
            var at = kinds + 2 + i * 8;
            if (!all.AsSpan(at, 4).SequenceEqual(kind)) continue;
            var one = kinds + StuffIt.Short(all, at + 6);
            var from = data + (int)(StuffIt.Long(all, one + 4) & 0xFFFFFF);
            return all[(from + 4)..(from + 4 + (int)StuffIt.Long(all, from))];
        }
        return null;
    }

    /// <summary>A copy that Disk Copy 6 made smaller. Its resources say which piece of the disk is where, and how it is packed.</summary>
    private static Disk? Pieces(byte[] list, Func<Stream> open, string name, Mac.Volume? volume)
    {
        var (blocks, count) = (StuffIt.Long(list, 68), (int)StuffIt.Long(list, 124));
        if (blocks is 0 or > 4 << 20 || count <= 0 || 128 + count * 12L > list.Length) return null;
        var size = blocks * 512L;
        return new("1.dsk", name, size, volume is null ? null : volume with { Size = size }, (to, wrote, ct) =>
        {
            to.SetLength(size);
            using var from = open();
            var data = new byte[from.Length];
            from.ReadExactly(data);
            for (var i = 0; i < count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var at = 128 + i * 12;
                var (block, kind) = (StuffIt.Long(list, at) >> 8, list[at + 3]);
                if (kind == 0xFF) break;
                var end = i + 1 < count ? StuffIt.Long(list, at + 12) >> 8 : blocks;
                if (end < block || end > blocks) throw new InvalidDataException("The copy of the disk is damaged.");
                var length = (int)(end - block) * 512;
                wrote(length);
                if (kind == 0) continue;
                var piece = data.AsSpan((int)StuffIt.Long(list, at + 4), (int)StuffIt.Long(list, at + 8));
                to.Position = block * 512L;
                to.Write(kind switch { 2 => piece[..length], 0x83 => Unfold(piece, length), _ => throw new NotSupportedException("The copy of the disk is packed in a way that isn't known.") });
            }
        });
    }
    /// <summary>ADC: bytes as they are, and pieces of what came before.</summary>
    internal static byte[] Unfold(ReadOnlySpan<byte> b, int length)
    {
        var (o, at) = (new byte[length], 0);
        for (var i = 0; i < b.Length && at < length;)
        {
            var c = b[i];
            if ((c & 0x80) != 0) { var n = (c & 0x7F) + 1; b.Slice(i + 1, n).CopyTo(o.AsSpan(at)); at += n; i += 1 + n; continue; }
            int count, back;
            if ((c & 0x40) != 0) { (count, back) = ((c & 0x3F) + 4, b[i + 1] << 8 | b[i + 2]); i += 3; }
            else { (count, back) = ((c >> 2 & 15) + 3, (c & 3) << 8 | b[i + 1]); i += 2; }
            for (; count > 0; count--, at++) o[at] = o[at - back - 1];
        }
        return at == length ? o : throw new InvalidDataException("The copy of the disk is damaged.");
    }

    /// <summary>BinHex: a file of a Mac written in letters. Here only its data matters, which is the archive.</summary>
    internal static Stream Hexed(Stream f)
    {
        if (f.Length > 256 << 20) throw new InvalidDataException("It is too large for this kind of file.");
        const string letters = "!\"#$%&'()*+,-012345689@ABCDEFGHIJKLMNPQRSTUVXYZ[`abcdefhijklmpqr";
        f.Position = 0;
        using var text = new StreamReader(f, Encoding.Latin1, false, 1 << 16, leaveOpen: true);
        var all = new MemoryStream();
        int c, hold = 0, have = 0, last = 0;
        var (began, again) = (false, false);
        while (text.ReadLine() is { } line)
        {
            if (!began) { if (!line.StartsWith(':')) continue; began = true; line = line[1..]; }
            foreach (var l in line)
            {
                if (l == ':') goto done;
                if ((c = letters.IndexOf(l)) < 0) continue;
                (hold, have) = (hold << 6 | c, have + 6);
                if (have < 8) continue;
                have -= 8;
                var b = hold >> have & 0xFF;
                // A sign before a number says how often the last one comes.
                if (again) { again = false; if (b == 0) all.WriteByte((byte)(last = 0x90)); else for (var n = 1; n < b; n++) all.WriteByte((byte)last); }
                else if (b == 0x90) again = true;
                else all.WriteByte((byte)(last = b));
            }
        }
        done:
        var bytes = all.ToArray();
        // Its name, what kind it is and how long, and a sum come first.
        var at = 1 + bytes[0] + 1 + 4 + 4 + 2;
        var length = (int)StuffIt.Long(bytes, at);
        return new MemoryStream(bytes, at + 10, length, false);
    }

    /// <summary>A part of a file.</summary>
    private sealed class Slice(Stream from, long at, long length) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get; set; }
        public override int Read(byte[] buffer, int offset, int count)
        {
            count = (int)Math.Clamp(length - Position, 0, count);
            from.Position = at + Position;
            var n = count == 0 ? 0 : from.Read(buffer, offset, count);
            Position += n;
            return n;
        }
        public override long Seek(long offset, SeekOrigin origin) => Position = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => Position + offset, _ => length + offset };
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
