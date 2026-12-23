using System.Buffers.Binary;
using System.IO;
using System.IO.Hashing;
using System.Text;

namespace VibeCast.Retro;

/// <summary>
/// Reads StuffIt archives, in which nearly everything for the Macintosh was sent around: those of StuffIt 5 and the ones before it. A file of a Mac
/// has two parts, its data and its resources, and each is packed by itself. How they are packed, with all the tables here, is known from
/// XADMaster, the library of The Unarchiver, by Dag Ågren and MacPaw (LGPL-2.1 or later).
/// </summary>
internal static class StuffIt
{
    /// <summary>One of the two parts of a file.</summary>
    /// <param name="Sum">Of what comes out. The packing 15 has its own.</param>
    internal sealed record Part(int Packing, long At, long Packed, long Length, ushort Sum);
    /// <param name="Folders">The numbers of the folders it is in, in <see cref="Found.Folders"/>. -1 for none.</param>
    internal sealed record Item(int In, byte[] Name, uint Type, uint Creator, ushort Flags, uint Made, uint Changed, Part Data, Part Resources, bool Locked)
    {
        public bool IsProgram => Type == 0x4150504C; // APPL
    }
    internal sealed record Folder(int In, byte[] Name, uint Made, uint Changed);
    internal sealed record Found(List<Folder> Folders, List<Item> Items);

    /// <summary>Where the archive begins, or null when it is none.</summary>
    public static long? Begin(Stream f)
    {
        var head = Read(f, 0, 256);
        foreach (var at in (ReadOnlySpan<int>)[0, 128])
        {
            if (at == 128 && !Wrapped(head)) break;
            var h = head.AsSpan(at);
            if (h.StartsWith("StuffIt (c)1997-"u8) && h[82] == 5 || h.StartsWith("S"u8) && h[1] is (byte)'I' or (byte)'T' && h[10..].StartsWith("rLau"u8)) return at;
        }
        return null;
    }
    /// <summary>A file of a Mac whose two parts were put into one, with a head before them.</summary>
    internal static bool Wrapped(ReadOnlySpan<byte> head) => head.Length >= 128 && head[0] == 0 && head[1] is > 0 and < 64 && head[74] == 0 && head[82] == 0 && Long(head, 83) is > 0 and < 0x7FFFFFFF;

    public static Found Look(Stream f)
    {
        if (Begin(f) is not { } start) throw new InvalidDataException("It isn't a StuffIt archive.");
        return Read(f, start, 1)[0] == 'S' && Read(f, start + 1, 1)[0] == 't' ? Later(f, start) : First(f, start);
    }

    // ---- What is in there ----

    private static Found Later(Stream f, long start)
    {
        var (all, places) = (new Found([], []), new Dictionary<uint, int>());
        var head = Read(f, start, 100);
        var at = start + Long(head, 94);
        for (int left = Short(head, 92), n = 0; left > 0; left--)
        {
            if (++n > 100_000) throw new InvalidDataException("The list of files has no end.");
            var here = (uint)(at - start);
            var h = Read(f, at, 48);
            if (Long(h, 0) != 0xA5A5A5A5) throw new InvalidDataException("The list of files is damaged.");
            var (version, end, flags, name) = (h[4], at + Short(h, 6), h[9], (int)Short(h, 30));
            var parent = Long(h, 26) is var up && places.TryGetValue(up, out var known) ? known : -1;
            if ((flags & 0x40) != 0)
            {
                // These stand after a folder and mean nothing.
                if (Long(h, 34) == 0xFFFFFFFF) { left++; at = end; continue; }
                places[here] = all.Folders.Count;
                all.Folders.Add(new(parent, Read(f, at + 48, name), Long(h, 10), Long(h, 14)));
                left += Short(h, 46);
                at = end + (version == 1 ? 36 : 32);
                continue;
            }
            var called = Read(f, at + 48 + h[47], name);
            var more = Read(f, end, 64);
            var next = end + (version == 1 ? 36 : 32);
            var resources = new Part(0, next, 0, 0, 0);
            if ((Short(more, 0) & 1) != 0)
            {
                var r = Read(f, next, 14);
                next += 14 + r[13];
                resources = new(r[12] & 15, next, Long(r, 4), Long(r, 0), Short(r, 8));
            }
            var data = new Part(h[46] & 15, next + resources.Packed, Long(h, 38), Long(h, 34), Short(h, 42));
            all.Items.Add(new(parent, called, Long(more, 4), Long(more, 8), Short(more, 12), Long(h, 10), Long(h, 14), data, resources, (flags & 0x20) != 0));
            at = data.At + data.Packed;
        }
        return all;
    }

    private static Found First(Stream f, long start)
    {
        var (all, folder) = (new Found([], []), -1);
        var end = Math.Min(f.Length, start + Long(Read(f, start, 14), 6));
        for (var at = start + 22; at + 112 <= end;)
        {
            var h = Read(f, at, 112);
            if (Sum(h.AsSpan(0, 110)) != Short(h, 110)) throw new InvalidDataException("The list of files is damaged.");
            var name = h[3..(3 + Math.Min((int)h[2], 31))];
            at += 112;
            // Either of the two packings may say that a folder begins or ends.
            bool Is(int what) => (h[0] & 0x6F) == what || (h[1] & 0x6F) == what;
            if (Is(0x20)) { all.Folders.Add(new(folder, name, Long(h, 76), Long(h, 80))); folder = all.Folders.Count - 1; continue; }
            if (Is(0x21)) { folder = folder < 0 ? -1 : all.Folders[folder].In; continue; }
            var resources = new Part(h[0] & 15, at, Long(h, 92), Long(h, 84), Short(h, 100));
            var data = new Part(h[1] & 15, at + resources.Packed, Long(h, 96), Long(h, 88), Short(h, 102));
            all.Items.Add(new(folder, name, Long(h, 66), Long(h, 70), Short(h, 74), Long(h, 76), Long(h, 80), data, resources, ((h[0] | h[1]) & 0x80) != 0));
            at = data.At + data.Packed;
        }
        return all;
    }

    /// <summary>What was packed, from its beginning to its end. It says so when it is damaged.</summary>
    public static Stream Open(Stream f, Part p)
    {
        if (p.At < 0 || p.At + p.Packed > f.Length) throw new InvalidDataException("The archive is not complete.");
        if (p.Length == 0) return new MemoryStream([], false);
        var from = new Bits(f, p.At, p.Packed);
        return p.Packing switch
        {
            0 => new Plain(from, p),
            1 => new Repeats(from, p),
            2 => new Words(from, p),
            3 => new Letters(from, p),
            13 => new Window(from, p),
            15 => new Sorted(from, p),
            var other => throw new InvalidDataException($"Files packed in the way number {other} can't be read."),
        };
    }
    public static bool Knows(Part p) => p.Length == 0 || p.Packing is 0 or 1 or 2 or 3 or 13 or 15;

    internal static byte[] Read(Stream f, long at, int count)
    {
        var b = new byte[count];
        if (at < 0 || at > f.Length) throw new InvalidDataException("The archive is not complete.");
        f.Position = at;
        f.ReadAtLeast(b, count, false);
        return b;
    }
    internal static uint Long(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadUInt32BigEndian(b[at..]);
    internal static ushort Short(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadUInt16BigEndian(b[at..]);

    private static readonly ushort[] Sums = [.. Enumerable.Range(0, 256).Select(i => { for (var k = 0; k < 8; k++) i = (i & 1) != 0 ? i >> 1 ^ 0xA001 : i >> 1; return (ushort)i; })];
    internal static ushort Sum(ReadOnlySpan<byte> all, ushort sum = 0) { foreach (var b in all) sum = (ushort)(sum >> 8 ^ Sums[(byte)(sum ^ b)]); return sum; }

    // ---- Unpacking ----

    private sealed class Bits(Stream from, long at, long left)
    {
        private readonly byte[] _all = new byte[1 << 16];
        private int _at, _end, _over;
        private uint _hold;
        private int _have;
        public byte Byte()
        {
            if (_at == _end)
            {
                from.Position = at;
                _at = 0;
                _end = left == 0 ? 0 : from.Read(_all, 0, (int)Math.Min(_all.Length, left));
                (at, left) = (at + _end, left - _end);
                // A few more are asked for at the end than there are.
                if (_end == 0) return ++_over > 16 ? throw new InvalidDataException("The archive ends too early.") : (byte)0;
            }
            return _all[_at++];
        }
        public bool AtEnd => left == 0 && _at == _end;
        /// <summary>The highest of a byte first.</summary>
        public int High() { if (_have == 0) (_hold, _have) = (Byte(), 8); return (int)(_hold >> --_have) & 1; }
        public int High(int count) { var v = 0; while (count-- > 0) v = v << 1 | High(); return v; }
        /// <summary>The lowest of a byte first.</summary>
        public int Low() { if (_have == 0) (_hold, _have) = (Byte(), 8); var bit = (int)_hold & 1; _hold >>= 1; _have--; return bit; }
        public int Low(int count) { var v = 0; for (var i = 0; i < count; i++) v |= Low() << i; return v; }
    }

    private abstract class Unpacking(Part p) : Stream
    {
        private long _done;
        private ushort _sum;
        protected abstract byte Next();
        protected virtual bool Fine => true;
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> to)
        {
            var n = (int)Math.Min(to.Length, p.Length - _done);
            if (n == 0) return 0;
            for (var i = 0; i < n; i++) to[i] = Next();
            _done += n;
            Seen(to[..n]);
            if (_done == p.Length && !Fine) throw new InvalidDataException("The archive is damaged.");
            return n;
        }
        protected virtual void Seen(ReadOnlySpan<byte> all) { _sum = Sum(all, _sum); if (_done == p.Length && _sum != p.Sum) throw new InvalidDataException("The archive is damaged."); }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => p.Length;
        public override long Position { get => _done; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class Plain(Bits from, Part p) : Unpacking(p) { protected override byte Next() => from.Byte(); }

    /// <summary>1: the same byte again and again.</summary>
    private sealed class Repeats(Bits from, Part p) : Unpacking(p)
    {
        private byte _last;
        private int _again;
        protected override byte Next()
        {
            if (_again > 0) { _again--; return _last; }
            if (from.Byte() is not 0x90 and var b) return _last = b;
            var count = from.Byte();
            if (count == 0) return _last = 0x90;
            _again = Math.Max(0, count - 2);
            return _last;
        }
    }

    /// <summary>2: LZW with numbers of up to 14 bits.</summary>
    private sealed class Words(Bits from, Part p) : Unpacking(p)
    {
        private const int Most = 1 << 14, Clear = 256;
        private readonly ushort[] _before = new ushort[Most];
        private readonly byte[] _letter = new byte[Most], _out = new byte[Most + 1];
        private int _count = 257, _size = 9, _last = -1, _left, _read;
        private byte _first;
        protected override byte Next()
        {
            while (_left == 0)
            {
                var code = from.Low(_size);
                _read++;
                if (code == Clear)
                {
                    // They come in groups of eight, and what is left of a group is not used.
                    if (_read % 8 != 0) from.Low(_size * (8 - _read % 8));
                    (_count, _size, _last, _read) = (257, 9, -1, 0);
                    continue;
                }
                if (_last < 0) { if (code > 255) throw new InvalidDataException("The archive is damaged."); (_first, _last) = ((byte)code, code); return _first; }
                if (code > _count || code == _count && _count == Most) throw new InvalidDataException("The archive is damaged.");
                var at = code;
                if (code == _count) { _out[_left++] = _first; at = _last; }
                for (; at > 256; at = _before[at]) _out[_left++] = _letter[at];
                _out[_left++] = _first = (byte)at;
                if (_count < Most)
                {
                    (_before[_count], _letter[_count]) = ((ushort)_last, _first);
                    if (++_count == 1 << _size && _size < 14) _size++;
                }
                _last = code;
            }
            return _out[--_left];
        }
    }

    /// <summary>Codes of different lengths. A place in the tree is that of its two branches; one below 0 is what comes out.</summary>
    private sealed class Tree
    {
        private readonly List<int> _all = [0, 0];
        public void Add(int value, uint code, int length, bool lowFirst)
        {
            var at = 0;
            for (var i = 0; i < length; i++)
            {
                at += (int)(code >> (lowFirst ? i : length - 1 - i)) & 1;
                if (_all[at] < 0 || i == length - 1 && _all[at] != 0) throw new InvalidDataException("The archive is damaged.");
                if (i == length - 1) { _all[at] = ~value; break; }
                if (_all[at] == 0) { _all[at] = _all.Count; _all.Add(0); _all.Add(0); }
                at = _all[at];
            }
        }
        public static Tree Of(ReadOnlySpan<int> lengths)
        {
            var (t, code) = (new Tree(), 0u);
            for (var length = 1; length <= 32; length++, code <<= 1)
                for (var i = 0; i < lengths.Length; i++) if (lengths[i] == length) t.Add(i, code++, length, false);
            return t;
        }
        public static Tree Of(string lengths) => Of([.. lengths.Select(c => char.IsDigit(c) ? c - '0' : c - 'a' + 10)]);
        /// <summary>One that is written down as it stands.</summary>
        public static Tree From(Bits b)
        {
            var t = new Tree();
            void Branch(uint code, int length)
            {
                if (length > 31) throw new InvalidDataException("The archive is damaged.");
                if (b.High() == 1) { t.Add(b.High(8), length == 0 ? 0 : code, Math.Max(1, length), false); return; }
                Branch(code << 1, length + 1);
                Branch(code << 1 | 1, length + 1);
            }
            Branch(0, 0);
            return t;
        }
        public int Low(Bits b) { var at = 0; while (true) { at = _all[at + b.Low()]; if (at < 0) return ~at; if (at == 0) throw new InvalidDataException("The archive is damaged."); } }
        public int High(Bits b) { var at = 0; while (true) { at = _all[at + b.High()]; if (at < 0) return ~at; if (at == 0) throw new InvalidDataException("The archive is damaged."); } }
    }

    /// <summary>3: a code for each letter.</summary>
    private sealed class Letters(Bits from, Part p) : Unpacking(p) { private readonly Tree _tree = Tree.From(from); protected override byte Next() => (byte)_tree.High(from); }

    /// <summary>13: letters and pieces of what came before, with codes that are known or come first.</summary>
    private sealed class Window : Unpacking
    {
        private readonly Bits _from;
        private readonly byte[] _window = new byte[1 << 16];
        private readonly Tree _first, _second, _offset;
        private Tree _now;
        private int _at, _left, _back;
        public Window(Bits from, Part p) : base(p)
        {
            _from = from;
            var how = from.Byte();
            if (how >> 4 is var known and > 0)
            {
                if (known > 5) throw new InvalidDataException("The archive is damaged.");
                (_first, _second, _offset) = (Tree.Of(FirstLengths[known - 1]), Tree.Of(SecondLengths[known - 1]), Tree.Of(OffsetLengths[known - 1]));
            }
            else
            {
                var meta = new Tree();
                for (var i = 0; i < Meta.Length; i++) meta.Add(i, Meta[i].Code, Meta[i].Length, true);
                _first = Lengths(meta, 321);
                _second = (how & 8) != 0 ? _first : Lengths(meta, 321);
                _offset = Lengths(meta, (how & 7) + 10);
            }
            _now = _first;
        }
        private Tree Lengths(Tree meta, int count)
        {
            var (all, length) = (new int[count], 0);
            for (var i = 0; i < count; i++)
            {
                var again = 0;
                switch (meta.Low(_from))
                {
                    case 31: length = -1; break;
                    case 32: length++; break;
                    case 33: length--; break;
                    case 34: again = _from.Low(); break;
                    case 35: again = _from.Low(3) + 2; break;
                    case 36: again = _from.Low(6) + 10; break;
                    case var v: length = v + 1; break;
                }
                for (; again > 0 && i < count; again--) all[i++] = length;
                if (i < count) all[i] = length;
            }
            return Tree.Of(all);
        }
        protected override byte Next()
        {
            if (_left == 0)
            {
                var v = _now.Low(_from);
                if (v < 256) { _now = _first; return Out((byte)v); }
                _now = _second;
                _left = v < 0x13E ? v - 0x100 + 3 : v == 0x13E ? _from.Low(10) + 65 : v == 0x13F ? _from.Low(15) + 65 : throw new InvalidDataException("The archive ends too early.");
                var bits = _offset.Low(_from);
                _back = bits == 0 ? 1 : (1 << bits - 1) + _from.Low(bits - 1) + 1;
            }
            _left--;
            return Out(_window[_at - _back & 0xFFFF]);
        }
        private byte Out(byte b) { _window[_at] = b; _at = _at + 1 & 0xFFFF; return b; }
    }

    /// <summary>15: whole blocks sorted by what follows each letter, which are then easy to foretell.</summary>
    private sealed class Sorted : Unpacking
    {
        private sealed class Model(int first, int last, int step, int most)
        {
            private readonly int[] _often = [.. Enumerable.Repeat(step, last - first + 1)];
            private int _all = step * (last - first + 1);
            public void Again() { Array.Fill(_often, step); _all = step * _often.Length; }
            public int Next(Sorted s)
            {
                var unit = s._range / _all;
                if (unit == 0) throw new InvalidDataException("The archive is damaged.");
                var (wanted, below, n) = (s._code / unit, 0, 0);
                for (; n < _often.Length - 1 && below + _often[n] <= wanted; n++) below += _often[n];
                var low = unit * below;
                s._code -= low;
                s._range = below + _often[n] == _all ? s._range - low : _often[n] * unit;
                while (s._range <= 1 << 24) { s._range <<= 1; s._code = s._code << 1 | s._from.High(); }
                _often[n] += step;
                if ((_all += step) > most) { _all = 0; for (var i = 0; i < _often.Length; i++) _all += _often[i] = _often[i] + 1 >> 1; }
                return first + n;
            }
        }
        private readonly Bits _from;
        private readonly Model _bit = new(0, 1, 1, 256), _kind = new(0, 10, 8, 1024);
        private readonly Model[] _far = [new(2, 3, 8, 1024), new(4, 7, 4, 1024), new(8, 15, 4, 1024), new(16, 31, 4, 1024), new(32, 63, 2, 1024), new(64, 127, 2, 1024), new(128, 255, 1, 1024)];
        private readonly int _size;
        private readonly byte[] _block;
        private uint[] _next = [];
        private readonly byte[] _order = new byte[256];
        private readonly Crc32 _sum = new();
        private int _range = 1 << 25, _code, _bits, _count, _at, _same, _again, _mixed, _mixAt;
        private uint _here, _wanted;
        private byte _last;
        private bool _mix, _ends;

        public Sorted(Bits from, Part p) : base(p)
        {
            _from = from;
            _code = from.High(26);
            if (Bits(8) != 'A' || Bits(8) != 's') throw new InvalidDataException("The archive is damaged.");
            _bits = (int)Bits(4) + 9;
            _block = new byte[_size = 1 << _bits];
            _ends = _bit.Next(this) == 1;
        }
        private uint Bits(int count) { var v = 0u; for (var i = 0; i < count; i++) if (_bit.Next(this) == 1) v |= 1u << i; return v; }

        private void Block()
        {
            for (var i = 0; i < 256; i++) _order[i] = (byte)i;
            _mix = _bit.Next(this) == 1;
            _here = Bits(_bits);
            _count = 0;
            while (true)
            {
                var kind = _kind.Next(this);
                if (kind < 2)
                {
                    long state = 1, run = 0;
                    for (; kind < 2; kind = _kind.Next(this), state <<= 1) if ((run += kind == 0 ? state : 2 * state) > _size) throw new InvalidDataException("The archive is damaged.");
                    if (_count + run > _size) throw new InvalidDataException("The archive is damaged.");
                    _block.AsSpan(_count, (int)run).Fill(_order[0]);
                    _count += (int)run;
                }
                if (kind == 10) break;
                var place = kind == 2 ? 1 : _far[kind - 3].Next(this);
                if (_count >= _size) throw new InvalidDataException("The archive is damaged.");
                var letter = _order[place];
                _order.AsSpan(0, place).CopyTo(_order.AsSpan(1));
                _block[_count++] = _order[0] = letter;
            }
            if (_here >= _count) throw new InvalidDataException("The archive is damaged.");
            _kind.Again();
            foreach (var m in _far) m.Again();
            if (_bit.Next(this) == 1) (_wanted, _ends) = (Bits(32), true);
            if (_next.Length < _count) _next = new uint[_count];
            var before = new int[256];
            foreach (var b in _block.AsSpan(0, _count)) before[b]++;
            for (int i = 0, sum = 0; i < 256; i++) (before[i], sum) = (sum, sum + before[i]);
            for (var i = 0; i < _count; i++) _next[before[_block[i]]++] = (uint)i;
        }

        protected override byte Next()
        {
            if (_again > 0) { _again--; return _last; }
            while (true)
            {
                if (_at >= _count)
                {
                    if (_ends) throw new InvalidDataException("The archive ends too early.");
                    Block();
                    (_at, _same, _last, _mixAt, _mixed) = (0, 0, 0, 0, Mixes[0]);
                }
                _here = _next[_here];
                var b = _block[_here];
                if (_mix && _mixed == _at) { b ^= 1; _mixAt = _mixAt + 1 & 255; _mixed += Mixes[_mixAt]; }
                _at++;
                if (_same == 4)
                {
                    _same = 0;
                    if (b == 0) continue;
                    _again = b - 1;
                    return _last;
                }
                if (b == _last) _same++;
                else (_same, _last) = (1, b);
                return b;
            }
        }
        protected override void Seen(ReadOnlySpan<byte> all) => _sum.Append(all);
        protected override bool Fine { get { if (!_ends && _at >= _count) Block(); return !_ends || _sum.GetCurrentHashAsUInt32() == _wanted; } }
    }

    // ---- Tables ----

    /// <summary>How long the code of each letter is, from 1 to z.</summary>
    private static readonly string[] FirstLengths =
    [
        "45788999979998999999999a99aa9a9959999a999999997998999999999999999899889999999789799779999a9aaa9995987598879988557a585899999a99a99aaaaaaa9aaaaaaa9aaaaaaaaaaaaaaa9aaaaaaa99aaaaaaaaaaaaaaaa9aaaaa9aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa9aaaaaaaaaaa99aa9aaaaaaa9aaa9a956558999999aaa9aaaaaaaaaaaaaaaaaaaaa9a999a9a9a9a9aaa9a9aa999699a95",
        "4778788887878798889999aa9aaaaa9959899ba9899989788899999a999a99a988777889889988787a8779999aabbba9868775777698676679666788889a9a9989aa9aa99aaaaaaa9aabaaaaaaababaa9baaaaaa99abababacabacbcacababbb9abbbccaaabbabaa9bababbbabbcbbaaabaabbcaabbcbbab9cabbbababab9a97356677888999baaacdbccbdccbccdcededfdeffedffefeffefddeffeeggfffcfa",
        "6666698849898999899a8aaa9aaa9aa9998a9a9a9a9a99898999aaaa999a9a9978898999899a99898988899999aaaaa98898978898aa89888a88889999aaaaa9799aaaaa9aaaaaa99aaaaaaaa9aaaaaa9aaaaaaa999aaaaaaaaaaaaaaa9aaaa989aaaaaaaaaa9aaa9aaaaaaaaaaaaaa99aaaaaa9aaaaaa999aaaaaa99a998989466678899aaa9aaaaaaaaaaaaaaaaa7aaa7aa7777767a77a77767667766969a6a",
        "266778787889899988999aa98a9a9a9969899a999a9999888889999999999aa977888899789a88788a8889899a9bab998798868887a978778a77789999ab9ba979aaabbaabaaabba9aabababaaababaa9aabaaaa9aaaababababbbacabababba8aababbbabababbb9abbabbbabbbaaaaabaabbaa9baabbaaabaaaaaa9baa8a86566778889abaabbccabccccdddddcddfecefgccdfegfhifhgffffddaecdhhiah4",
        "79999999989997999999999a9a9a9a9959799999777977878877999977799999979777799799777779787999999999999787778867977875695756779899999999a9aaa99aaaaaaa9aaaaaaaaaaa9aaa9aaa99a9999aaaaaaaaaaa9aaaaaaaaa9aaa9aaa999aaaaa9a9aa9aa9aaaaaaa9aaaaaaaaaaaaaaa9aaaaaaa9a9a9aa9568877799999999999999999999999999aaaaaaaaaaaaaaaaaaaaaaa9aa5a8989"
    ];
    private static readonly string[] SecondLengths =
    [
        "456677677768788889698989998a5979698a9a8899798989886998899a899a8a8888897a699b78898a7869a99a8b9b9a9898888a99aa89888b98899a8baa8a9a899b9b9aabac9cabab9aababababaaa9998768bb9cac9bbbacbbacabaaababbb9cacbcabacbcbcbcacbcbbacabacacacabbbabbbacbcaabb9cbcabacabacaba754667778877686779899abbbcbabcbcbccccbccbcbcbdbcadaeedefegffiii9i8",
        "566667777778787778888989899979886989898989898988888989899a8a899888788989798a8989898889999a9b9a9a88898889989a89888b8789999a9a9a98899a9a9a8a9a9bab9baaab9b9a9b9baa9a998a9b999bab9b9b9bababab9aabaa8a9aab9b9aab9aa99a9a9a9a9b9baa9a9b9b9b9a9b9b9b9a8b9a9a9a8a898987445666777788878899aaaaaabbaacbbccbccbccccccbcbdcdcdeeefdedeiih7g9",
        "56666777687879887789999a899a8a986a8a8a99999a998989899a9a998a9ba88889799a898b9a9a89999899aaacabaa89998988a9ab8a998c8999989a9caaa87ba9ab9b7bacacab9b9cacaca9bcacab9a9a9bbc9a8cbc9cacadacacaca9aca98bacacacabac8cabaaac9bacacbca9ac9aacababac8c9c8c8babab9a8a99898743556566778887779899b9b9899bcbccddcdedededddcddcddeeddeeeefihi8ga",
        "4566667767796887788869887989898969898a998a8a8989887999998a9a9a98789989997a9a99898988899a998b9baa88a88999a9ab999989888aa998ababb989ab9abb9caaacbb9bbc9b9aaaac9bab9bbbabbc9aacbbab9babab9bb98babba7cbbbbbcacbdbacbabababbbacbbabaaabacbcab9bababac9bbb9baa9baa9a974555667687899788a9aacabbbbabcbbbbbdcbcdcccdb9cd7dbdbabdffcefff6f5",
        "8abbbcbbc6bca5cccccccddeddcdcdcf4a79bba967896767877888888987a9aab786788987aa87887a767998bbbabbb8b676666876a967667a656777a8b9d7egceeffggeffffffffefdeegfhehfhcedgchdheddeecdffefhehfefgcgfefgfghhffhhdeffdcgghefgffddfdghfhhhghehegfhffehfhfgffggehhffgfhfegggggc4455666777888899999aaababbbbbcccddcdceecddddecddeeedeeffdfdhhh9h7"
    ];
    private static readonly string[] OffsetLengths =
    [
        "56333333346",
        "5644333334446",
        "67443333344457",
        "36542333446",
        "67764322336"
    ];
    private static readonly (uint Code, int Length)[] Meta = [(0x5d8, 11), (0x058, 8), (0x040, 8), (0x0c0, 8), (0x000, 8), (0x078, 7), (0x02b, 6), (0x014, 5), (0x00c, 5), (0x01c, 5), (0x01b, 5), (0x00b, 6), (0x010, 5), (0x020, 6), (0x038, 7), (0x018, 7), (0x0d8, 9), (0xbd8, 12), (0x180, 10), (0x680, 11), (0x380, 11), (0xf80, 12), (0x780, 12), (0x480, 11), (0x080, 11), (0x280, 11), (0x3d8, 12), (0xfd8, 12), (0x7d8, 12), (0x9d8, 12), (0x1d8, 12), (0x004, 5), (0x001, 2), (0x002, 2), (0x007, 3), (0x003, 4), (0x008, 5)];
    private static readonly ushort[] Mixes =
    [
        0xee, 0x56, 0xf8, 0xc3, 0x9d, 0x9f, 0xae, 0x2c, 0xad, 0xcd, 0x24, 0x9d, 0xa6, 0x101, 0x18, 0xb9, 0xa1, 0x82, 0x75, 0xe9, 0x9f, 0x55, 0x66, 0x6a, 0x86, 0x71, 0xdc, 0x84, 0x56, 0x96, 0x56, 0xa1,
        0x84, 0x78, 0xb7, 0x32, 0x6a, 0x3, 0xe3, 0x2, 0x11, 0x101, 0x8, 0x44, 0x83, 0x100, 0x43, 0xe3, 0x1c, 0xf0, 0x86, 0x6a, 0x6b, 0xf, 0x3, 0x2d, 0x86, 0x17, 0x7b, 0x10, 0xf6, 0x80, 0x78, 0x7a,
        0xa1, 0xe1, 0xef, 0x8c, 0xf6, 0x87, 0x4b, 0xa7, 0xe2, 0x77, 0xfa, 0xb8, 0x81, 0xee, 0x77, 0xc0, 0x9d, 0x29, 0x20, 0x27, 0x71, 0x12, 0xe0, 0x6b, 0xd1, 0x7c, 0xa, 0x89, 0x7d, 0x87, 0xc4, 0x101,
        0xc1, 0x31, 0xaf, 0x38, 0x3, 0x68, 0x1b, 0x76, 0x79, 0x3f, 0xdb, 0xc7, 0x1b, 0x36, 0x7b, 0xe2, 0x63, 0x81, 0xee, 0xc, 0x63, 0x8b, 0x78, 0x38, 0x97, 0x9b, 0xd7, 0x8f, 0xdd, 0xf2, 0xa3, 0x77,
        0x8c, 0xc3, 0x39, 0x20, 0xb3, 0x12, 0x11, 0xe, 0x17, 0x42, 0x80, 0x2c, 0xc4, 0x92, 0x59, 0xc8, 0xdb, 0x40, 0x76, 0x64, 0xb4, 0x55, 0x1a, 0x9e, 0xfe, 0x5f, 0x6, 0x3c, 0x41, 0xef, 0xd4, 0xaa,
        0x98, 0x29, 0xcd, 0x1f, 0x2, 0xa8, 0x87, 0xd2, 0xa0, 0x93, 0x98, 0xef, 0xc, 0x43, 0xed, 0x9d, 0xc2, 0xeb, 0x81, 0xe9, 0x64, 0x23, 0x68, 0x1e, 0x25, 0x57, 0xde, 0x9a, 0xcf, 0x7f, 0xe5, 0xba,
        0x41, 0xea, 0xea, 0x36, 0x1a, 0x28, 0x79, 0x20, 0x5e, 0x18, 0x4e, 0x7c, 0x8e, 0x58, 0x7a, 0xef, 0x91, 0x2, 0x93, 0xbb, 0x56, 0xa1, 0x49, 0x1b, 0x79, 0x92, 0xf3, 0x58, 0x4f, 0x52, 0x9c, 0x2,
        0x77, 0xaf, 0x2a, 0x8f, 0x49, 0xd0, 0x99, 0x4d, 0x98, 0x101, 0x60, 0x93, 0x100, 0x75, 0x31, 0xce, 0x49, 0x20, 0x56, 0x57, 0xe2, 0xf5, 0x26, 0x2b, 0x8a, 0xbf, 0xde, 0xd0, 0x83, 0x34, 0xf4, 0x17,
    ];
}
