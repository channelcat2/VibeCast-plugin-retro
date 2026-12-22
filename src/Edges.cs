namespace VibeCast.Retro;

/// <summary>
/// The black edges around a picture. A television hid what the outermost part of its tube had, so many games left it black, and the Nintendo 64
/// sends a few black lines and columns by itself. An edge counts once the picture has often ended there in a straight line,
/// so that a small drawing on a black page is not taken for one. It never covers what the game has once shown.
/// </summary>
internal sealed class Edges
{
    /// <summary>The most that is hidden on each side, as a part of the picture. More than that is meant to be seen, as the bars of a wide film.</summary>
    public const float Most = 0.08f;
    /// <summary>How many pictures have to end in the same place.</summary>
    internal const int Often = 20;
    private const int Black = 24;

    /// <summary>Left, top, right and bottom, as parts of the picture. -1 while it isn't known.</summary>
    private readonly float[] _known = [-1, -1, -1, -1];
    private readonly (int At, int Times)[] _seen = new (int, int)[4];

    /// <param name="known">What <see cref="Known"/> was the last time.</param>
    public Edges(float[]? known = null) { if (known is { Length: 4 } && known.All(k => k is -1 or >= 0 and <= Most)) known.CopyTo(_known, 0); }

    /// <summary>For the next time. Null while nothing is known.</summary>
    public float[]? Known => _known.All(k => k < 0) ? null : [.. _known];
    public (float Left, float Top, float Right, float Bottom) Now => (Math.Max(0, _known[0]), Math.Max(0, _known[1]), Math.Max(0, _known[2]), Math.Max(0, _known[3]));

    /// <summary>Looks at one more picture, whose rows follow each other without gaps.</summary>
    public unsafe void See(byte* picture, int width, int height)
    {
        if (width < 64 || height < 64) return;
        for (var side = 0; side < 4; side++)
        {
            var (across, along) = side % 2 == 0 ? (width, height) : (height, width);
            // What lies further in than a known edge says nothing new.
            var most = (int)MathF.Ceiling((_known[side] < 0 ? Most : _known[side]) * across);
            var (at, lit) = (0, 0);
            for (; at <= most; at++) if ((lit = Lit(picture, width, height, side, at)) > 0) break;
            if (at > most) continue; // All of it is black, now.
            var part = (float)at / across;
            if (_known[side] >= 0) { if (part < _known[side]) _known[side] = part; continue; }
            if (part > Most || lit < along / 8) continue;
            _seen[side] = _seen[side].At == at ? (at, _seen[side].Times + 1) : (at, 1);
            if (_seen[side].Times >= Often) _known[side] = part;
        }
    }

    /// <summary>Makes the outermost part of a picture black. See <see cref="Fit.Unswept"/>.</summary>
    public static unsafe void Sweep(byte* picture, int width, int height, float[] part)
    {
        var all = new Span<uint>(picture, width * height);
        var (left, top, right, bottom) = Whole((part[0], part[1], part[2], part[3]), height, width);
        all[..(top * width)].Clear();
        all[((height - bottom) * width)..].Clear();
        for (var y = top; y < height - bottom; y++)
        {
            var row = all.Slice(y * width, width);
            row[..left].Clear();
            row[(width - right)..].Clear();
        }
    }

    /// <summary>How many of every other point in a row or column are not black.</summary>
    private static unsafe int Lit(byte* picture, int width, int height, int side, int at)
    {
        var n = 0;
        if (side % 2 == 0)
        {
            var p = picture + (side == 0 ? at : width - 1 - at) * 4;
            for (var y = 0; y < height; y += 2) { var q = p + y * width * 4; if (q[0] > Black || q[1] > Black || q[2] > Black) n++; }
        }
        else
        {
            var p = picture + (side == 1 ? at : height - 1 - at) * width * 4;
            for (var x = 0; x < width; x += 2) { var q = p + x * 4; if (q[0] > Black || q[1] > Black || q[2] > Black) n++; }
        }
        return n;
    }

    /// <summary>What to leave out of a picture of so many lines and columns, in whole ones: left, top, right and bottom.</summary>
    public static (int Left, int Top, int Right, int Bottom) Whole((float Left, float Top, float Right, float Bottom) part, int lines, int columns)
    {
        static int Up(float part, int of) => (int)MathF.Ceiling(part * of - 0.01f);
        return (Up(part.Left, columns), Up(part.Top, lines), Up(part.Right, columns), Up(part.Bottom, lines));
    }
}
