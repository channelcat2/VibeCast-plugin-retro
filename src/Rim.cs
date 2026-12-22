using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace VibeCast.Retro;

/// <summary>
/// Finds the outermost part of the picture that a Nintendo 64 game never draws nor clears, where whatever is in the memory flickers. A television hid it.
/// Two things have to agree. The game tells the console how far it may draw, and the widest of those limits, which stay in the memory for a while,
/// has to leave the same margin on facing sides. And in the picture there has to be a hard line along that margin. So a game that uses all of its picture is left alone.
/// </summary>
internal sealed class Rim
{
    /// <summary>The memory is looked through in so many parts, one for each picture.</summary>
    internal const int Parts = 8;
    /// <summary>How many times in a row the limits have to be the same, and how many more pictures with a hard line than without one it takes.</summary>
    internal const int Rounds = 4, Often = 20;
    private const int Black = 24;

    private (int L, int T, int R, int B) _all = None;
    private readonly HashSet<(int, int, int, int)> _seen = [];
    private int _part, _rounds, _lines;
    private float[]? _margin;
    private static readonly (int, int, int, int) None = (int.MaxValue, int.MaxValue, 0, 0);

    /// <summary>What to sweep: left, top, right and bottom, as parts of the picture. Null when there is nothing to.</summary>
    public float[]? Found { get; private set; }

    /// <summary>Looks at one more picture as it came from the game, and at a part of the console's memory.</summary>
    public unsafe void See(ReadOnlySpan<uint> memory, byte* picture, int width, int height)
    {
        if (memory.Length < Parts * 16) return;
        var part = memory.Length / Parts & ~15;
        Look(memory.Slice(_part * part, part));
        if (++_part == Parts) Round();
        if (_margin is not { } m || Found is not null || _rounds < Rounds) return;
        _lines = Math.Clamp(_lines + (Line(picture, width, height, m) ? 1 : -1), 0, Often);
        if (_lines == Often) Found = m;
    }

    private void Round()
    {
        var now = _seen.Contains(_all) ? Margin(_all) : null;
        if (Found is not null)
        {
            // Limits further in, or none while it loads, change nothing. Further out, the game draws there now.
            if (_seen.Count > 0 && Wider(_all, Found)) (_margin, _rounds, _lines, Found) = (now, 0, 0, null);
        }
        else if (_margin is null || now is null || !now.AsSpan().SequenceEqual(_margin)) (_margin, _rounds, _lines) = (now, 0, 0);
        else _rounds = Math.Min(_rounds + 1, Rounds);
        (_part, _all) = (0, None);
        _seen.Clear();
    }

    /// <summary>Whether limits leave less of a margin than was found, in a picture of either size.</summary>
    private static bool Wider((int L, int T, int R, int B) r, float[] m)
    {
        var (w, h) = (r.R > 320 * 4 ? 640 * 4 : 320 * 4, r.B > 240 * 4 ? 480 * 4 : 240 * 4);
        return r.L < m[0] * w - 1 || r.T < m[1] * h - 1 || w - r.R < m[2] * w - 1 || h - r.B < m[3] * h - 1;
    }

    /// <param name="r">In quarters of a point.</param>
    internal static float[]? Margin((int L, int T, int R, int B) r)
    {
        var (w, h) = (r.L + r.R, r.T + r.B); // The size of the picture, when facing margins are the same.
        if (w is not (320 * 4 or 640 * 4) || h is not (240 * 4 or 480 * 4) || r.L + r.T == 0) return null;
        var (x, y) = ((float)r.L / w, (float)r.T / h);
        return x > Edges.Most || y > Edges.Most ? null : [x, y, x, y];
    }

    /// <summary>Finds the commands that set how far may be drawn: ED, left and top in 12 bits each, then how, right and bottom.</summary>
    private void Look(ReadOnlySpan<uint> memory)
    {
        var (top, command) = (Vector256.Create(0xFF000000u), Vector256.Create(0xED000000u));
        var eights = MemoryMarshal.Cast<uint, Vector256<uint>>(memory);
        for (var i = 0; i < eights.Length; i++)
        {
            if (!Vector256.EqualsAny(eights[i] & top, command)) continue;
            for (var k = i * 8; k < i * 8 + 8; k += 2)
            {
                var (a, b) = (memory[k], memory[k + 1]);
                if (a >> 24 != 0xED || b >> 26 != 0) continue;
                var r = (L: (int)(a >> 12 & 0xFFF), T: (int)(a & 0xFFF), R: (int)(b >> 12 & 0xFFF), B: (int)(b & 0xFFF));
                if (r.L >= r.R || r.T >= r.B || r.R > 640 * 4 || r.B > 480 * 4) continue;
                _seen.Add(r);
                _all = (Math.Min(_all.L, r.L), Math.Min(_all.T, r.T), Math.Max(_all.R, r.R), Math.Max(_all.B, r.B));
            }
        }
    }

    /// <summary>Whether the picture breaks off along the margin on at least one side, with something other than black beyond it.</summary>
    private static unsafe bool Line(byte* picture, int width, int height, float[] margin)
    {
        for (var side = 0; side < 4; side++)
        {
            var upright = side % 2 == 0;
            var (across, along) = upright ? (width, height) : (height, width);
            var at = (int)MathF.Round(margin[side] * across);
            var step = Math.Max(1, across / 240); // About a point of the console. Those right at the line may be mixed.
            if (at < 2 * step) continue;
            var (over, within, lit, n) = (0, 0, 0, 0);
            for (var i = along / 8; i < along * 7 / 8; i += 2, n++)
            {
                byte* P(int line) { if (side >= 2) line = across - 1 - line; return picture + (upright ? i * width + line : line * width + i) * 4; }
                byte* o = P(at - 1 - step), a = P(at + step), b = P(at + 3 * step);
                if (o[0] > Black || o[1] > Black || o[2] > Black) lit++;
                for (var c = 0; c < 3; c++) { over += Math.Abs(o[c] - a[c]); within += Math.Abs(a[c] - b[c]); }
            }
            if (lit > n / 8 && over > 2 * within + n * 3 * 6) return true;
        }
        return false;
    }
}
