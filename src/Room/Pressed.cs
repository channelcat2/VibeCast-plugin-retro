using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace VibeCast.Retro.Room;

/// <summary>
/// Numbers that are seldom looked at, in a fraction of their room. The first bytes of all of them come first, then the second ones and so on, for
/// those are much alike. What it needs on the way is not from .NET, which would keep it for a long time.
/// </summary>
internal static unsafe class Pressed
{
    public static byte[] Of<T>(ReadOnlySpan<T> all) where T : unmanaged
    {
        if (all.IsEmpty) return [];
        var from = MemoryMarshal.AsBytes(all);
        var most = BrotliEncoder.GetMaxCompressedLength(from.Length);
        var room = (byte*)NativeMemory.Alloc((nuint)(from.Length + most));
        try
        {
            var sorted = new Span<byte>(room, from.Length);
            var to = new Span<byte>(room + from.Length, most);
            var (each, at) = (sizeof(T), 0);
            for (var b = 0; b < each; b++) for (var i = b; i < from.Length; i += each) sorted[at++] = from[i];
            if (!BrotliEncoder.TryCompress(sorted, to, out var size, 1, 22)) throw new InvalidOperationException("It could not be pressed.");
            return to[..size].ToArray();
        }
        finally { NativeMemory.Free(room); }
    }

    /// <summary>As it was before, into room for exactly that.</summary>
    public static void Open<T>(byte[] pressed, Span<T> all) where T : unmanaged
    {
        if (all.IsEmpty) return;
        var to = MemoryMarshal.AsBytes(all);
        var room = (byte*)NativeMemory.Alloc((nuint)to.Length);
        try
        {
            var sorted = new Span<byte>(room, to.Length);
            if (!BrotliDecoder.TryDecompress(pressed, sorted, out var size) || size != to.Length) throw new InvalidDataException("It is not as long as it was.");
            var (each, at) = (sizeof(T), 0);
            for (var b = 0; b < each; b++) for (var i = b; i < to.Length; i += each) to[i] = sorted[at++];
        }
        finally { NativeMemory.Free(room); }
    }
}

/// <summary>A large picture in strips that are pressed together. Most of the sheet with all the small writing in the room is empty.</summary>
internal sealed unsafe class Strips(int size, byte[][] strips)
{
    public const int High = 128;
    public int Size => size;
    public long Bytes => strips.Sum(s => (long)s.Length);

    /// <summary>All of it, four bytes for each point and without room between the lines.</summary>
    public void CopyTo(byte* to) => Parallel.For(0, strips.Length, i => Pressed.Open(strips[i], new Span<uint>(to + (long)i * High * size * 4, High * size)));
}
