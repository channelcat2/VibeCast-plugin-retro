using System.Buffers.Binary;
using System.IO;
using System.IO.Hashing;

namespace VibeCast.Retro;

/// <summary>Everything on a disk of a Mac (HFS), to write another one with it.</summary>
internal sealed class MacVolume : IDisposable
{
    /// <param name="Id">The number of a folder, by which its files name it.</param>
    internal sealed record Folder(uint Id, uint In, byte[] Name, uint Made, uint Changed);
    internal sealed record Fork(long Length, (uint At, uint Count)[] Pieces);
    internal sealed record File(uint In, byte[] Name, uint Type, uint Creator, ushort Flags, uint Made, uint Changed, Fork Data, Fork Resources);

    private readonly Stream _file;
    private readonly long _unit, _begin;
    private readonly Dictionary<(uint File, bool Resources), List<(uint From, uint At, uint Count)>> _more = [];
    public byte[] About { get; }
    /// <summary>What a Mac reads first when it starts.</summary>
    public byte[] Boot { get; }
    public List<Folder> Folders { get; } = [];
    /// <summary>Some of what is on it could not be read. Then it is not copied file by file.</summary>
    public bool Damaged { get; private set; }
    public List<File> Files { get; } = [];
    public byte[] Name => About[37..(37 + Math.Min((int)About[36], 27))];
    /// <summary>The folder with the system, or 0.</summary>
    public uint System => StuffIt.Long(About, 92);
    public long Free => StuffIt.Short(About, 34) * _unit;

    public MacVolume(string path) : this(DiscFile.Open(path)) { }
    public MacVolume(Stream file)
    {
        _file = Mac.Flat(file);
        if (Mac.Begin(_file) is not { } start) throw new InvalidDataException("There is no disk of a Mac in it.");
        (Boot, About) = (Read(start, 1024), Read(start + 1024, 512));
        if (About[0] != 'B' || About[1] != 'D') throw new InvalidDataException("It is another kind of disk.");
        (_unit, _begin) = (StuffIt.Long(About, 20), start + StuffIt.Short(About, 28) * 512L);
        if (_unit == 0 || _unit % 512 != 0) throw new InvalidDataException("The disk is damaged.");
        // Where the pieces are that found no place in the list of all files.
        Leaves(new(StuffIt.Long(About, 130), Three(About, 134)), (k, d) =>
        {
            if (k.Length < 7 || d.Length < 12) return;
            var key = (StuffIt.Long(k, 1), k[0] == 0xFF);
            if (!_more.TryGetValue(key, out var list)) _more[key] = list = [];
            var from = (uint)StuffIt.Short(k, 5);
            foreach (var (at, count) in Three(d, 0)) { list.Add((from, at, count)); from += count; }
        });
        Leaves(Whole(4, false, StuffIt.Long(About, 146), Three(About, 150)), (k, d) =>
        {
            if (k.Length < 6 || k.Length < 6 + k[5]) return;
            var (parent, name) = (StuffIt.Long(k, 1), k[6..(6 + k[5])]);
            if (d.Length >= 70 && d[0] == 1) Folders.Add(new(StuffIt.Long(d, 6), parent, name, StuffIt.Long(d, 10), StuffIt.Long(d, 14)));
            else if (d.Length >= 102 && d[0] == 2)
            {
                var id = StuffIt.Long(d, 20);
                Files.Add(new(parent, name, StuffIt.Long(d, 4), StuffIt.Long(d, 8), (ushort)StuffIt.Short(d, 12), StuffIt.Long(d, 44), StuffIt.Long(d, 48),
                    Whole(id, false, StuffIt.Long(d, 26), Three(d, 74)), Whole(id, true, StuffIt.Long(d, 36), Three(d, 86))));
            }
        });
    }

    private Fork Whole(uint id, bool resources, long length, (uint, uint)[] first) => new(length, _more.TryGetValue((id, resources), out var more) ? [.. first, .. more.OrderBy(m => m.From).Select(m => (m.At, m.Count))] : first);
    private static (uint At, uint Count)[] Three(byte[] b, int at) => [.. Enumerable.Range(0, 3).Select(i => ((uint)StuffIt.Short(b, at + i * 4), (uint)StuffIt.Short(b, at + 2 + i * 4))).Where(p => p.Item2 > 0)];

    private void Leaves(Fork tree, Action<byte[], byte[]> each)
    {
        // Its length is that of its pieces, whatever else is said.
        tree = tree with { Length = tree.Pieces.Sum(p => (long)p.Count) * _unit };
        if (tree.Length < 512) return;
        using var s = Open(tree);
        var node = new byte[512];
        bool Node(uint n)
        {
            s.Position = n * 512L;
            try { if (s.Position < s.Length && s.ReadAtLeast(node, 512, false) == 512) return true; }
            catch (Exception e) when (e is EndOfStreamException or InvalidDataException or ArgumentException) { }
            Damaged = true;
            return false;
        }
        if (!Node(0)) return;
        var next = StuffIt.Long(node, 24);
        for (var seen = 0; next != 0 && seen < tree.Length / 512; seen++)
        {
            if (!Node(next)) return;
            next = StuffIt.Long(node, 0);
            for (int i = 0, count = Math.Min((int)StuffIt.Short(node, 10), 250); i < count; i++)
            {
                int at = StuffIt.Short(node, 510 - 2 * i), end = StuffIt.Short(node, 508 - 2 * i), data = at + (node[Math.Min(at, 511)] + 2 & ~1);
                if (at < 14 || end > 512 || data > end) { Damaged = true; continue; }
                each(node[(at + 1)..data], node[data..end]);
            }
        }
    }

    private byte[] Read(long at, int count) { var b = new byte[count]; _file.Position = at; _file.ReadExactly(b); return b; }

    public Stream Open(Fork f) => new Pieces(this, f);
    public byte[] All(Fork f) { using var s = Open(f); var b = new byte[f.Length]; s.ReadExactly(b); return b; }
    public void Dispose() => _file.Dispose();

    private sealed class Pieces(MacVolume of, Fork fork) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => fork.Length;
        public override long Position { get; set; }
        public override int Read(byte[] buffer, int offset, int count)
        {
            count = (int)Math.Min(count, Length - Position);
            if (count <= 0) return 0;
            var off = Position;
            foreach (var (at, units) in fork.Pieces)
            {
                var size = units * of._unit;
                if (off >= size) { off -= size; continue; }
                of._file.Position = of._begin + at * of._unit + off;
                var n = of._file.Read(buffer, offset, (int)Math.Min(count, size - off));
                Position += n;
                return n;
            }
            throw new InvalidDataException("The disk is damaged.");
        }
        public override long Seek(long offset, SeekOrigin origin) => Position = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => Position + offset, _ => Length + offset };
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

/// <summary>
/// Some games need a newer part of the system than the one the Mac starts with, and bring it on their disk, to be put into the System Folder by hand.
/// For such a game the Mac starts from a copy of the disk that already has it. The disk of the person stays as it is.
/// </summary>
internal static class MacExtras
{
    private static readonly uint Extension = Sign("INIT"), Panel = Sign("cdev");
    private static uint Sign(string four) => BinaryPrimitives.ReadUInt32BigEndian(global::System.Text.Encoding.ASCII.GetBytes(four));

    /// <summary>The Sound Manager, or QuickTime, which also brings the Component Manager that the first needs before system 7.1.</summary>
    private static MacVolume.File? Sound(MacVolume v) => v.Files.Find(f => f.Type == Extension && f.Creator == Sign("sad ") && f.Resources.Length > 0);
    private static MacVolume.File? QuickTime(MacVolume v) => v.Files.Find(f => f.Type == Extension && f.Resources.Length > 0 && MacApps.Text(f.Name).StartsWith("QuickTime", StringComparison.OrdinalIgnoreCase) && !MacApps.Text(f.Name).Contains("PowerPlug", StringComparison.OrdinalIgnoreCase));

    /// <param name="others">Disks of other games, any of which may have QuickTime. They are only opened when it is needed.</param>
    /// <returns>The disk to start from: the same, or a copy with what the game needs.</returns>
    public static string Start(string start, IEnumerable<string> own, IEnumerable<string> others, string data, Action<string> log)
    {
        foreach (var disk in own)
            try
            {
                using var from = new MacVolume(disk);
                if (Sound(from) is not { } sound) continue;
                using var to = new MacVolume(start);
                // It is part of the system from 7.5 on.
                if (to.Damaged || to.System == 0 || Version(to) is not (>= 0x0700 and < 0x0750 and var version) || In(to, to.System, "Extensions") is not { } extensions) return start;
                if (Sound(to) is not null) return start;
                var extras = new List<(MacVolume, MacVolume.Folder, MacVolume.File)> { (from, extensions, sound) };
                if (from.Files.Find(f => f.In == sound.In && f.Type == Panel && f.Creator == Sign("soun")) is { } panel && In(to, to.System, "Control Panels") is { } panels) extras.Add((from, panels, panel));
                if (version >= 0x0710 || QuickTime(to) is not null) return With(start, to, extras, "Sound Manager", data);
                // What was found once is kept on a small disk, so no archive has to be unpacked for it again.
                var kept = Path.Combine(data, "mac", "QuickTime.dsk");
                foreach (var other in new[] { kept }.Where(File.Exists).Concat(own).Concat(others))
                    try
                    {
                        using var third = new MacVolume(other);
                        if (QuickTime(third) is not { } film) continue;
                        extras.Add((third, extensions, film));
                        if (other != kept)
                            Write(kept, new MacDisk("QuickTime"u8.ToArray(), [], [new(-1, film.Name, film.Type, film.Creator, film.Flags, film.Made, film.Changed, (film.Data.Length, () => third.Open(film.Data)), (film.Resources.Length, () => third.Open(film.Resources)))]));
                        return With(start, to, extras, "Sound Manager and QuickTime", data);
                    }
                    catch (Exception e) when (IsDamage(e)) { }
                log("This game needs a newer Sound Manager, which needs QuickTime. No disk in the games folder has it.");
                return start;
            }
            catch (Exception e) when (IsDamage(e)) { log($"{Path.GetFileName(disk)} was not looked through: {e.Message}"); }
        return start;
    }
    private static bool IsDamage(Exception e) => e is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException or OverflowException;

    private static MacVolume.Folder? In(MacVolume v, uint folder, string name) => v.Folders.Find(f => f.In == folder && MacApps.Text(f.Name).Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Such as 0x0701 for 7.0.1.</summary>
    private static int? Version(MacVolume v) => v.Files.Find(f => f.In == v.System && (f.Type == Sign("zsys") || f.Type == Sign("ZSYS"))) is { Resources.Length: > 0 and < 64 << 20 } system
        && MacPack.Resource(v.All(system.Resources), "vers"u8) is { Length: >= 2 } said ? said[0] << 8 | said[1] : null;

    private static string With(string start, MacVolume to, List<(MacVolume From, MacVolume.Folder In, MacVolume.File File)> extras, string what, string data)
    {
        // What a game writes is kept by the name and size of a disk, so another disk to begin with gets another name.
        var sum = new Crc32();
        sum.Append(to.About);
        foreach (var (from, _, f) in extras) sum.Append(from.All(f.Resources));
        var place = Path.Combine(Directory.CreateDirectory(Path.Combine(data, "mac")).FullName, $"{Path.GetFileNameWithoutExtension(start)} with {what} {sum.GetCurrentHashAsUInt32():x8}.dsk");
        if (File.Exists(place)) return place;
        // Folders come before those in them.
        var (order, number) = (new List<MacVolume.Folder>(), new Dictionary<uint, int> { [2] = -1 });
        for (var left = to.Folders.Where(f => f.Id != 2).ToList(); left.Count > 0;)
        {
            var now = left.Where(f => number.ContainsKey(f.In)).ToList();
            if (now.Count == 0) break;
            foreach (var f in now) { number[f.Id] = order.Count; order.Add(f); }
            left.RemoveAll(now.Contains);
        }
        MacDisk.File Made(MacVolume of, uint folder, MacVolume.File f) => new(number[folder], f.Name, f.Type, f.Creator, f.Flags, f.Made, f.Changed, (f.Data.Length, () => of.Open(f.Data)), (f.Resources.Length, () => of.Open(f.Resources)));
        var files = to.Files.Where(f => number.ContainsKey(f.In) && !extras.Any(e => e.In.Id == f.In && e.File.Type == f.Type && e.File.Name.AsSpan().SequenceEqual(f.Name))).Select(f => Made(to, f.In, f)).Concat(extras.Select(e => Made(e.From, e.In.Id, e.File)));
        var disk = new MacDisk(to.Name, [.. order.Select(f => new MacDisk.Folder(number[f.In], f.Name, f.Made, f.Changed))], [.. files], to.Boot, number[to.System], to.Free);
        Write(place, disk);
        return place;
    }
    private static void Write(string place, MacDisk disk)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(place)!);
        using (var file = new FileStream(place + ".part", FileMode.Create, FileAccess.ReadWrite, FileShare.None)) disk.Write(file, _ => { }, default);
        File.Move(place + ".part", place, true);
    }
}
