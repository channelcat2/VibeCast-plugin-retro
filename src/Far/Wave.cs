namespace VibeCast.Retro.Far;

/// <summary>
/// Makes sound smaller without losing any of it. Each value is foretold from the two before it on its side, and only what is off is written,
/// with as many bits as this piece needs. Every piece stands on its own.
/// </summary>
internal static class Wave
{
    /// <param name="sound">Left and right in turn.</param>
    public static byte[] Pack(ReadOnlySpan<short> sound)
    {
        var bits = new Bits(sound.Length * 2 + 8);
        for (var side = 0; side < 2; side++)
        {
            var (sum, count) = (0L, 0);
            for (var i = side; i < sound.Length; i += 2, count++) sum += Fold(sound[i] - Guess(sound, i));
            // The fewest bits for values of about this size.
            var k = 0;
            while (k < 18 && (long)count << (k + 1) <= sum) k++;
            bits.Put((uint)k, 5);
            for (var i = side; i < sound.Length; i += 2)
            {
                var v = Fold(sound[i] - Guess(sound, i));
                var high = v >> k;
                if (high < 24) bits.Put(1, (int)high + 1);
                else { bits.Put(0, 24); bits.Put(v, 20); continue; }
                bits.Put(v & (1u << k) - 1, k);
            }
        }
        return bits.Done();
    }

    /// <summary>Into a place for as many values as there were. False when it is damaged.</summary>
    public static bool Unpack(ReadOnlySpan<byte> data, Span<short> sound)
    {
        var at = 0;
        for (var side = 0; side < 2; side++)
        {
            if (!Get(data, ref at, 5, out var k) || k > 18) return false;
            for (var i = side; i < sound.Length; i += 2)
            {
                var high = 0u;
                uint one;
                while (true)
                {
                    if (!Get(data, ref at, 1, out one)) return false;
                    if (one == 1 || ++high == 24) break;
                }
                uint v;
                if (high == 24) { if (!Get(data, ref at, 20, out v)) return false; }
                else { if (!Get(data, ref at, (int)k, out var low)) return false; v = high << (int)k | low; }
                sound[i] = (short)(Guess(sound, i) + ((int)(v >> 1) ^ -(int)(v & 1)));
            }
        }
        return true;
    }

    private static int Guess(ReadOnlySpan<short> s, int i) => i < 2 ? 0 : i < 4 ? s[i - 2] : 2 * s[i - 2] - s[i - 4];
    private static uint Fold(int v) => (uint)(v << 1 ^ v >> 31);

    private static bool Get(ReadOnlySpan<byte> data, ref int at, int count, out uint v)
    {
        v = 0;
        if (at + count > data.Length * 8) return false;
        for (var end = at + count; at < end; at++) v = v << 1 | (uint)(data[at >> 3] >> (7 - (at & 7)) & 1);
        return true;
    }

    private sealed class Bits(int room)
    {
        private byte[] _all = new byte[room];
        private int _at;
        public void Put(uint v, int count)
        {
            if (_at + count > _all.Length * 8) Array.Resize(ref _all, _all.Length * 2);
            for (var i = count - 1; i >= 0; i--, _at++) if ((v >> i & 1) != 0) _all[_at >> 3] |= (byte)(0x80 >> (_at & 7));
        }
        public byte[] Done() => _all[..((_at + 7) >> 3)];
    }
}
