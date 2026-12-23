using System.Buffers.Binary;
using System.IO;

namespace VibeCast.Retro;

/// <summary>Writes a disk for a Mac (HFS) with files on it that came without one. Everything stands in one piece, and there is some room for what a game saves.</summary>
internal sealed class MacDisk
{
    /// <param name="Data">Its two parts: how long they are, and the way to them.</param>
    internal sealed record File(int In, byte[] Name, uint Type, uint Creator, ushort Flags, uint Made, uint Changed, (long Length, Func<Stream> Open) Data, (long Length, Func<Stream> Open) Resources);
    /// <param name="In">Another folder before it in the list, or -1 for the disk itself.</param>
    internal sealed record Folder(int In, byte[] Name, uint Made, uint Changed);

    private const int Node = 512, FirstNumber = 16, List = 3;
    private readonly byte[] _name;
    private readonly List<Folder> _folders;
    private readonly List<File> _files;
    private readonly uint _made, _unit;
    private readonly int _begin, _units;
    private readonly byte[] _tree;
    private readonly List<(long At, long Length, Func<Stream> Open)> _parts = [];
    private readonly int _used;
    /// <summary>Of the whole disk.</summary>
    public long Size => (_begin + (long)_units * _unit / 512 + 2) * 512;

    private readonly byte[]? _boot;
    private readonly int _system;

    /// <param name="boot">For a disk that a Mac can start from: its first 1024 bytes, and in which folder the system is.</param>
    /// <param name="room">How much is free on it at least.</param>
    public MacDisk(byte[] name, IReadOnlyList<Folder> folders, IReadOnlyList<File> files, byte[]? boot = null, int system = -1, long room = 0)
    {
        (_boot, _system) = (boot, system);
        _name = Plain(name, 27);
        (_folders, _files) = ([.. folders], [.. files]);
        // Two of the same name can't be in one place.
        var there = new HashSet<string>();
        byte[] Own(int at, byte[] wish)
        {
            var own = Plain(wish, 31);
            for (var n = 2; !there.Add($"{at}:{Convert.ToHexString([.. own.Select(b => Order[b])])}"); n++) own = [.. Plain(wish, 31 - $" {n}".Length), .. System.Text.Encoding.ASCII.GetBytes($" {n}")];
            return own;
        }
        for (var i = 0; i < _folders.Count; i++) _folders[i] = _folders[i] with { Name = Own(_folders[i].In, _folders[i].Name) };
        for (var i = 0; i < _files.Count; i++) _files[i] = _files[i] with { Name = Own(_files[i].In, _files[i].Name) };
        // The same archive always makes the same disk, since what a game writes on it is kept by places on the disk.
        _made = _files.Select(f => f.Changed).Concat(_folders.Select(f => f.Changed)).DefaultIfEmpty(0u).Max();
        var records = 2 + _folders.Count * 2 + _files.Count;
        // Room for four times as many files. The map in the first node counts no more than 2048 nodes.
        var nodes = Math.Clamp(records * 4 / 3 + 32, 64, 2048);
        if (records / 2 > nodes) throw new InvalidDataException("There are too many files in it for one disk.");
        var bytes = _files.Sum(f => f.Data.Length + f.Resources.Length);
        long Units(long length) => (length + _unit - 1) / _unit;
        long all;
        for (_unit = 512; ; _unit += 512)
        {
            all = Units(16 * Node) + Units(nodes * Node) + _files.Sum(f => Units(f.Data.Length) + Units(f.Resources.Length));
            all += Units(Math.Max(Math.Max(1 << 20, room), bytes / 10));
            if (all <= 60_000) break;
        }
        // Never smaller than a floppy disk.
        _units = (int)Math.Max(all, Units(800 << 10));
        _begin = List + (_units + 4095) / 4096;
        var at = Units(16 * Node) + Units(nodes * Node);
        (long, long) Put((long Length, Func<Stream> Open) part)
        {
            if (part.Length == 0) return (0, 0);
            var here = (at, Units(part.Length));
            _parts.Add((_begin * 512 + at * _unit, part.Length, part.Open));
            at += here.Item2;
            return here;
        }
        var placed = _files.Select(f => (Data: Put(f.Data), Resources: Put(f.Resources))).ToList();
        _used = (int)at;
        _tree = Tree(nodes, placed);
    }

    /// <summary>A name that a disk can have. A colon stands between folders.</summary>
    private static byte[] Plain(byte[] name, int most) { byte[] n = [.. name.Take(most).Select(b => b == ':' ? (byte)'-' : b)]; return n.Length == 0 ? "Untitled"u8.ToArray() : n; }
    private static void Long(Span<byte> b, int at, long v) => BinaryPrimitives.WriteUInt32BigEndian(b[at..], (uint)v);
    private static void Short(Span<byte> b, int at, long v) => BinaryPrimitives.WriteUInt16BigEndian(b[at..], (ushort)v);

    // ---- The list of all files, sorted by folder and name ----

    private static int Compare(byte[] a, byte[] b)
    {
        if (a.AsSpan(1, 4).SequenceCompareTo(b.AsSpan(1, 4)) is not 0 and var by) return by;
        for (var i = 6; i < a.Length && i < b.Length; i++) if (Order[a[i]] - Order[b[i]] is not 0 and var letter) return letter;
        return a.Length - b.Length;
    }
    /// <summary>What a record is found by, without its length: the number of its folder and its name.</summary>
    private static byte[] Key(uint folder, byte[] name) { var k = new byte[6 + name.Length]; Long(k, 1, folder); k[5] = (byte)name.Length; name.CopyTo(k, 6); return k; }
    private uint Number(int folder) => folder < 0 ? 2 : (uint)(FirstNumber + folder);

    private byte[] Tree(int nodes, List<((long At, long Units) Data, (long At, long Units) Resources)> placed)
    {
        var all = new List<(byte[] Key, byte[] Data)>();
        void Folder(int i, uint parent, byte[] name, uint made, uint changed)
        {
            var d = new byte[70];
            d[0] = 1;
            Short(d, 4, _folders.Count(f => f.In == i) + _files.Count(f => f.In == i));
            Long(d, 6, Number(i)); Long(d, 10, made); Long(d, 14, changed);
            all.Add((Key(parent, name), d));
            var t = new byte[46];
            t[0] = 3;
            Long(t, 10, parent);
            t[14] = (byte)name.Length;
            name.CopyTo(t, 15);
            all.Add((Key(Number(i), []), t));
        }
        Folder(-1, 1, _name, _made, _made);
        for (var i = 0; i < _folders.Count; i++) Folder(i, Number(_folders[i].In), _folders[i].Name, _folders[i].Made, _folders[i].Changed);
        for (var i = 0; i < _files.Count; i++)
        {
            var (f, (data, resources)) = (_files[i], placed[i]);
            var d = new byte[102];
            d[0] = 2;
            Long(d, 4, f.Type); Long(d, 8, f.Creator);
            Short(d, 12, f.Flags & 0xFEFF); // Its place on the desktop is not known yet.
            Long(d, 20, FirstNumber + _folders.Count + i);
            Short(d, 24, data.At); Long(d, 26, f.Data.Length); Long(d, 30, data.Units * _unit);
            Short(d, 34, resources.At); Long(d, 36, f.Resources.Length); Long(d, 40, resources.Units * _unit);
            Long(d, 44, f.Made); Long(d, 48, f.Changed);
            Short(d, 74, data.At); Short(d, 76, data.Units); Short(d, 86, resources.At); Short(d, 88, resources.Units);
            all.Add((Key(Number(f.In), f.Name), d));
        }
        all.Sort((a, b) => Compare(a.Key, b.Key));

        var tree = new byte[nodes * Node];
        var (next, height, root, records) = (1, 0, 0, all.Count);
        // The files themselves first, and above them the first of each node, until one node has them all.
        for (var row = all; ; height++)
        {
            var above = new List<(byte[] Key, byte[] Data)>();
            var begin = next;
            for (var i = 0; i < row.Count;)
            {
                if (next >= nodes) throw new InvalidDataException("There are too many files in it for one disk.");
                var node = tree.AsSpan(next * Node, Node);
                var (at, count) = (14, 0);
                var pointer = new byte[4];
                Long(pointer, 0, next);
                above.Add((row[i].Key, pointer));
                for (; i < row.Count; i++, count++)
                {
                    var (key, data) = row[i];
                    // Above the files all keys are of one length.
                    var length = height == 0 ? key.Length : 37;
                    var head = 1 + length + 1 & ~1;
                    if (at + head + data.Length + 2 * (count + 2) > Node) break;
                    node[at] = (byte)length;
                    key.CopyTo(node[(at + 1)..]);
                    data.CopyTo(node[(at + head)..]);
                    Short(node, Node - 2 - 2 * count, at);
                    at += head + data.Length;
                }
                Short(node, Node - 2 - 2 * count, at);
                if (i < row.Count) Long(node, 0, next + 1);
                if (next > begin) Long(node, 4, next - 1);
                node[8] = height == 0 ? (byte)0xFF : (byte)0;
                node[9] = (byte)(height + 1);
                Short(node, 10, count);
                next++;
            }
            if (above.Count == 1) { root = next - 1; height++; break; }
            row = above;
        }
        var last = 1;
        while (Big(tree, last * Node) is not 0 and var more) last = (int)more;
        Head(tree, height, root, records, 1, last, 37, nodes, next);
        return tree;
    }
    private static uint Big(byte[] b, int at) => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at));

    /// <summary>The first node of a list tells of all others.</summary>
    private static void Head(Span<byte> n, int height, int root, int records, int first, int last, int key, int nodes, int used)
    {
        n[8] = 1;
        Short(n, 10, 3);
        Short(n, 14, height); Long(n, 16, root); Long(n, 20, records); Long(n, 24, first); Long(n, 28, last);
        Short(n, 32, Node); Short(n, 34, key); Long(n, 36, nodes); Long(n, 40, nodes - used);
        for (var i = 0; i < used; i++) n[248 + i / 8] |= (byte)(0x80 >> i % 8);
        Short(n, 510, 14); Short(n, 508, 120); Short(n, 506, 248); Short(n, 504, 504);
    }

    // ---- Writing ----

    public void Write(Stream to, Action<long> wrote, CancellationToken ct)
    {
        to.SetLength(Size);
        var about = new byte[512];
        "BD"u8.CopyTo(about);
        Long(about, 2, _made); Long(about, 6, _made); Short(about, 10, 0x100);
        Short(about, 12, _files.Count(f => f.In < 0)); Short(about, 14, List); Short(about, 16, _used); Short(about, 18, _units);
        Long(about, 20, _unit); Long(about, 24, _unit * 4); Short(about, 28, _begin); Long(about, 30, FirstNumber + _folders.Count + _files.Count); Short(about, 34, _units - _used);
        about[36] = (byte)_name.Length;
        _name.CopyTo(about, 37);
        Long(about, 74, _unit * 4); Long(about, 78, _unit * 4); Short(about, 82, _folders.Count(f => f.In < 0)); Long(about, 84, _files.Count); Long(about, 88, _folders.Count);
        // Its window opens by itself when the desktop is there.
        if (_boot is null) Long(about, 92 + 8, 2); else Long(about, 92, Number(_system));
        var (extents, list) = ((16 * Node + _unit - 1) / _unit, (_tree.Length + _unit - 1) / _unit);
        Long(about, 130, extents * _unit); Short(about, 134, 0); Short(about, 136, extents);
        Long(about, 146, list * _unit); Short(about, 150, extents); Short(about, 152, list);
        to.Position = 0;
        to.Write(_boot ?? new byte[1024]);
        to.Write(about);
        var map = new byte[(_begin - List) * 512];
        for (var i = 0; i < _used; i++) map[i / 8] |= (byte)(0x80 >> i % 8);
        to.Write(map);
        var none = new byte[Node];
        Head(none, 0, 0, 0, 0, 0, 7, (int)(extents * _unit / Node), 1);
        to.Position = _begin * 512L;
        to.Write(none);
        to.Position = _begin * 512L + extents * _unit;
        to.Write(_tree);
        // The list may have got a little more room than was asked for.
        if (list * _unit != _tree.Length)
        {
            var head = _tree[..Node];
            var extra = (int)(list * _unit - _tree.Length) / Node;
            Long(head, 36, Big(head, 36) + extra); Long(head, 40, Big(head, 40) + extra);
            to.Position = _begin * 512L + extents * _unit;
            to.Write(head);
        }
        var piece = new byte[1 << 18];
        foreach (var (at, length, open) in _parts)
        {
            using var from = open();
            to.Position = at;
            var left = length;
            while (left > 0)
            {
                ct.ThrowIfCancellationRequested();
                var n = from.Read(piece, 0, (int)Math.Min(piece.Length, left));
                if (n == 0) throw new InvalidDataException("The archive ends too early.");
                to.Write(piece, 0, n);
                left -= n;
                wrote(n);
            }
        }
        // There is a second copy at the end.
        to.Position = Size - 1024;
        to.Write(about);
    }

    /// <summary>The order of letters in names on a Mac, where large and small ones are the same. From the Linux kernel's HFS (GPL-2.0), and before that from ARDI.</summary>
    private static readonly byte[] Order = Convert.FromHexString(
        "000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F20222328292A2B2C2F303132333435363738393A3B3C3D3E3F40414243444546"
        + "474857595D5F66686A6C727476787A7E8C8E909295979EA0A2A4A7A9AAABACAD4E4857595D5F66686A6C727476787A7E8C8E909295979EA0A2A4A7AFB0B1B2B3"
        + "4A4C5A607B7F984F49514A4B4C5A606364656E6F70717B8485867F809A9B9C98B4B5B6B7B8B9BA94BBBCBDBEBFC04D81C1C2C3C4C5C6C7C8C9CACB558ACC4D81"
        + "CDCECFD0D1D2D32627D420494B808282D5D624252D2ED7D8A6D9DADBDCDDDEDFE0E1E2E3E4E5E6E7E8E9EAEBECEDEEEFF0F1F2F3F4F5F6F7F8F9FAFBFCFDFEFF");
}
