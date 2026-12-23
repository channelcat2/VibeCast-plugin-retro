using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace VibeCast.Retro.Far;

/// <summary>
/// Where a game stands, as one PC gives it to another: all that its emulator keeps, with its settings and what the cartridge remembers. Between
/// two moments only a part of that changes, so only that part has to travel once both have an earlier one.
/// </summary>
internal static class Moment
{
    private const int Block = 4096, MostBlocks = (64 << 20) / Block;

    /// <summary>All of it, in one piece. The head fills whole blocks, so that what comes after it lies where it lay before. Null when the emulator can't tell yet.</summary>
    public static byte[]? Of(Core core, IReadOnlyDictionary<string, string> options, Device one, Device two)
    {
        if (core.Ended || core.Ran < Netplay.Warm || core.Save() is not { Length: > 0 } state) return null;
        core.Touch();
        var cartridge = core.Memory(Core.Cartridge);
        var clock = core.Memory(Core.Clock);
        var head = JsonSerializer.SerializeToUtf8Bytes(new Netplay.About(new(options), one, two, core.Disc, state.Length, cartridge.Length, clock.Length));
        var room = (4 + head.Length + Block - 1) / Block * Block;
        var all = new byte[room + state.Length + cartridge.Length + clock.Length];
        BitConverter.TryWriteBytes(all, head.Length);
        head.CopyTo(all, 4);
        state.CopyTo(all, room);
        cartridge.CopyTo(all.AsSpan(room + state.Length));
        clock.CopyTo(all.AsSpan(room + state.Length + cartridge.Length));
        return all;
    }

    public static (Netplay.About About, byte[] State, byte[] Cartridge, byte[] Clock)? Read(byte[] all)
    {
        try
        {
            if (all.Length < Block || BitConverter.ToInt32(all) is var length && (length <= 0 || length > all.Length - 4)) return null;
            var about = JsonSerializer.Deserialize<Netplay.About>(all.AsSpan(4, length));
            var at = (4 + length + Block - 1) / Block * Block;
            if (about?.Options is null || about.State <= 0 || about.Cartridge < 0 || about.Clock < 0 || (long)at + about.State + about.Cartridge + about.Clock != all.Length) return null;
            return (about, all[at..(at += about.State)], all[at..(at += about.Cartridge)], all[at..]);
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Has the game go on from there. On the game's thread.</summary>
    public static bool Enter(Core core, GameSystem console, byte[] all, out Netplay.About? about)
    {
        about = null;
        if (Read(all) is not { } p) return false;
        about = p.About;
        core.Options(p.About.Options);
        core.Plug(0, p.About.One);
        core.Plug(1, p.About.Two);
        if (console.Discs) for (var i = 2; i < Msg.MostPads; i++) core.Plug(i, p.About.Two);
        core.Disc = p.About.Disc;
        var (seen, heard) = (core.OnPicture, core.OnSound);
        (core.OnPicture, core.OnSound) = (null, null);
        do core.Run(); while (core.Ran < Netplay.Warm && !core.Ended); // Settings are read before a picture.
        var there = core.Restore(p.State);
        for (var i = 0; i < 60 && !there && !core.Ended; i++) { core.Run(); there = core.Restore(p.State); }
        foreach (var (which, was) in new[] { (Core.Cartridge, p.Cartridge), (Core.Clock, p.Clock) }) if (there && core.Memory(which) is var memory && memory.Length == was.Length) was.CopyTo(memory);
        (core.OnPicture, core.OnSound) = (seen, heard);
        core.Touch();
        return there;
    }

    /// <summary>What it takes to get from the one to the other. Without the first it is all of the second.</summary>
    public static byte[] Pack(byte[]? from, byte[] to)
    {
        var blocks = (to.Length + Block - 1) / Block;
        var (changed, buffer) = (new byte[(blocks + 7) / 8], new byte[Block]);
        for (var b = 0; b < blocks; b++)
            if (from is null || !Part(from, b).SequenceEqual(Part(to, b))) changed[b / 8] |= (byte)(1 << b % 8);
        var into = new MemoryStream();
        using (var zip = new ZLibStream(into, CompressionLevel.Fastest, true))
        {
            zip.Write(BitConverter.GetBytes(to.Length));
            zip.Write(changed);
            for (var b = 0; b < blocks; b++)
            {
                if ((changed[b / 8] >> b % 8 & 1) == 0) continue;
                var part = Part(to, b);
                part.CopyTo(buffer);
                if (from is not null) Mix(buffer.AsSpan(0, part.Length), Part(from, b));
                zip.Write(buffer, 0, part.Length);
            }
        }
        return into.ToArray();
    }

    /// <summary>Null when it can't be read.</summary>
    public static byte[]? Unpack(byte[]? from, byte[] packed)
    {
        try
        {
            using var zip = new ZLibStream(new MemoryStream(packed), CompressionMode.Decompress);
            var head = new byte[4];
            zip.ReadExactly(head);
            var length = BitConverter.ToInt32(head);
            if (length is <= 0 or > MostBlocks * Block) return null;
            var (to, blocks) = (new byte[length], (length + Block - 1) / Block);
            var changed = new byte[(blocks + 7) / 8];
            zip.ReadExactly(changed);
            for (var b = 0; b < blocks; b++)
            {
                var part = to.AsSpan(b * Block, Math.Min(Block, length - b * Block));
                if ((changed[b / 8] >> b % 8 & 1) == 0) { if (from is null || Part(from, b) is var same && same.Length != part.Length) return null; Part(from, b).CopyTo(part); continue; }
                zip.ReadExactly(part);
                if (from is not null) Mix(part, Part(from, b));
            }
            return to;
        }
        catch (Exception e) when (e is InvalidDataException or IOException) { return null; }
    }

    private static ReadOnlySpan<byte> Part(byte[] of, int block) => (long)block * Block >= of.Length ? default : of.AsSpan(block * Block, Math.Min(Block, of.Length - block * Block));

    /// <summary>What is the same in both becomes nothing, which takes no room.</summary>
    private static void Mix(Span<byte> into, ReadOnlySpan<byte> with)
    {
        var n = Math.Min(into.Length, with.Length);
        var a = MemoryMarshal.Cast<byte, Vector<byte>>(into[..n]);
        var b = MemoryMarshal.Cast<byte, Vector<byte>>(with[..n]);
        for (var i = 0; i < a.Length; i++) a[i] ^= b[i];
        for (var i = a.Length * Vector<byte>.Count; i < n; i++) into[i] ^= with[i];
    }
}

/// <summary>
/// Takes moments of a game from one PC to the other and back, in pieces, with only as many on their way as the line copes with, so that the
/// pictures and the buttons on it are not held up. Both sides keep the last ones that both have. On any thread.
/// </summary>
/// <param name="host">Which of the two sides this is.</param>
/// <param name="send">To the other side, where <see cref="Take"/> gets it.</param>
/// <param name="came">A moment that arrived, with its number.</param>
internal sealed class Carrier(bool host, Action<byte[]> send, Action<int, byte[]> came)
{
    private const int Piece = 16 << 10, Kept = 3;
    private const byte Part = 1, Has = 2;
    private readonly Lock _gate = new();
    private readonly List<(int Number, byte[] All)> _both = [];
    private int _number = host ? 0 : 1;

    private sealed class Out(int number, int from, byte[] all, byte[] packed)
    {
        public readonly int Number = number, From = from, Count = (packed.Length + Piece - 1) / Piece;
        public readonly byte[] All = all, Packed = packed;
        public readonly TaskCompletionSource<bool> Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Next, There;
        public readonly Queue<long> Sent = [];
    }
    private Out? _out;
    private (int Number, int From, byte[]?[] Parts, int Here) _in = (-1, -1, [], 0);
    private double _window = 8, _best = double.MaxValue, _late;

    /// <summary>How much of the one on its way is there, from 0 to 1.</summary>
    public double There { get { lock (_gate) return _out is { } o ? (double)o.There / o.Count : 1; } }
    /// <summary>Something is still on its way from here.</summary>
    public bool Busy { get { lock (_gate) return _out is not null; } }
    /// <summary>How much of what comes is here.</summary>
    public double Here { get { lock (_gate) return _in.Parts.Length == 0 ? 0 : (double)_in.Here / _in.Parts.Length; } }
    /// <summary>So many bytes were sent, for the log.</summary>
    public long Bytes { get; private set; }

    /// <summary>Sends a moment. What was still on its way is left out. True once it is there, and false when another one took its place.</summary>
    /// <param name="swift">Nothing else matters now.</param>
    public (int Number, Task<bool> There) Send(byte[] all, bool swift = false)
    {
        (int Number, byte[] All) from;
        lock (_gate) from = _both.Count > 0 ? _both[^1] : (-1, null!);
        var packed = Moment.Pack(from.Number < 0 ? null : from.All, all);
        Out now;
        lock (_gate)
        {
            _out?.Done.TrySetResult(false);
            _out = now = new(_number += 2, from.Number, all, packed);
            if (swift) _window = Math.Max(_window, 48);
            Bytes += packed.Length;
        }
        Pump();
        return (now.Number, now.Done.Task);
    }

    private void Pump()
    {
        lock (_gate)
            while (_out is { } o && o.Next < o.Count && o.Next - o.There < (int)_window)
            {
                var data = o.Packed.AsSpan(o.Next * Piece, Math.Min(Piece, o.Packed.Length - o.Next * Piece));
                o.Sent.Enqueue(Stopwatch.GetTimestamp());
                send([Part, .. BitConverter.GetBytes(o.Number), .. BitConverter.GetBytes(o.From), .. BitConverter.GetBytes((ushort)o.Next++), .. BitConverter.GetBytes((ushort)o.Count), .. data]);
            }
    }

    public void Take(ReadOnlySpan<byte> m)
    {
        if (m.Length == 7 && m[0] == Has) There_(BitConverter.ToInt32(m[1..]), BitConverter.ToUInt16(m[5..]));
        else if (m.Length > 13 && m[0] == Part) Arrived(BitConverter.ToInt32(m[1..]), BitConverter.ToInt32(m[5..]), BitConverter.ToUInt16(m[9..]), BitConverter.ToUInt16(m[11..]), m[13..]);
    }

    private void There_(int number, int count)
    {
        lock (_gate)
        {
            if (_out is not { } o || o.Number != number || count <= o.There || count > o.Next) return;
            var took = 0.0;
            for (; o.There < count; o.There++) took = Stopwatch.GetElapsedTime(o.Sent.Dequeue()).TotalMilliseconds;
            // What a piece takes at best is the way itself. What is more is waiting.
            _best = Math.Min(_best, took);
            _late = _late == 0 ? took : _late + (took - _late) * 0.2;
            _window = Math.Clamp(_late < _best + 60 ? _window + 1 : _window - 0.5, 3, 256);
            if (o.There == o.Count) { Keep(o.Number, o.All); _out = null; o.Done.TrySetResult(true); }
        }
        Pump();
    }

    private void Arrived(int number, int from, int part, int count, ReadOnlySpan<byte> data)
    {
        byte[] packed, all;
        lock (_gate)
        {
            if (number < _in.Number || part >= count || data.Length > Piece) return;
            if (number > _in.Number) _in = (number, from, new byte[]?[count], 0);
            if (_in.Parts.Length != count || _in.Parts[part] is not null) return;
            _in.Parts[part] = data.ToArray();
            _in.Here++;
            send([Has, .. BitConverter.GetBytes(number), .. BitConverter.GetBytes((ushort)_in.Here)]);
            if (_in.Here < count) return;
            packed = [.. _in.Parts.SelectMany(p => p!)];
            _in.Parts = [];
            var old = _both.Find(b => b.Number == from).All;
            if (from >= 0 && old is null || Moment.Unpack(old, packed) is not { } now) return;
            Keep(number, all = now);
        }
        came(number, all);
    }

    private void Keep(int number, byte[] all) { _both.Add((number, all)); if (_both.Count > Kept) _both.RemoveAt(0); }

    /// <summary>Nobody waits any more.</summary>
    public void Stop() { lock (_gate) { _out?.Done.TrySetResult(false); _out = null; } }
}
