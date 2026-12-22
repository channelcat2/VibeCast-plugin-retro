using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast.Retro.Room;

/// <summary>
/// Small writing and signs on things in the room, all on one sheet. Shapes ask for what they need while they are built, and the sheet is painted
/// when all are done. On one thread.
/// </summary>
internal sealed class Ink
{
    private const int Size = Renderer.WritingSize;
    private readonly DrawingVisual _sheet = new();
    private readonly DrawingContext _on;
    // Rows of about the same height, so that a poster and a small word don't waste each other's room.
    private readonly List<(double Y, double High, double X)> _rows = [];
    private double _next = 4;

    public Ink() => _on = _sheet.RenderOpen();

    internal static FormattedText Text(string text, double size, Brush brush, bool bold = false, string font = "Segoe UI Variable Display, Segoe UI", bool slanted = false) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(font), slanted ? FontStyles.Italic : FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), size, brush, 1);

    /// <summary>A place on the sheet for something of this size, which draws itself there.</summary>
    private Vector4 Place(double w, double h, Action<DrawingContext> draw)
    {
        var k = _rows.FindIndex(row => row.High >= h && row.High <= h * 1.25 + 6 && row.X + w + 8 <= Size);
        if (k < 0 && _next + h + 8 > Size) k = _rows.FindIndex(row => row.High >= h && row.X + w + 8 <= Size);
        if (k < 0)
        {
            if (_next + h + 8 > Size || w + 12 > Size) throw new InvalidOperationException("The sheet for writing is full.");
            _rows.Add((_next, h, 4));
            _next += h + 8;
            k = _rows.Count - 1;
        }
        var (y, _, x) = _rows[k];
        _rows[k] = _rows[k] with { X = x + w + 8 };
        _on.PushTransform(new TranslateTransform(x, y));
        _on.PushClip(new RectangleGeometry(new(-3, -3, w + 6, h + 6)));
        draw(_on);
        _on.Pop();
        _on.Pop();
        var r = new Vector4((float)(x / Size), (float)(y / Size), (float)((x + w) / Size), (float)((y + h) / Size));
        return r;
    }

    /// <summary>Writes on a surface.</summary>
    /// <param name="right">The way the words run, and up: the way they stand. Both of length 1.</param>
    /// <param name="high">The height of the letters' line, in metres.</param>
    public void Write(Mesh on, string text, uint colour, Vector3 middle, Vector3 right, Vector3 up, float high, bool bold = true, string font = "Arial", bool slanted = false)
    {
        var t = Text(text, 56, Solid(colour), bold, font, slanted);
        var r = Place(t.WidthIncludingTrailingWhitespace + 4, t.Height, d => d.DrawText(t, new Point(2, 0)));
        Lay(on, r, middle, right, up, high, (float)((t.WidthIncludingTrailingWhitespace + 4) / t.Height));
    }

    /// <summary>A sign that draws itself on a square or a strip.</summary>
    public void Draw(Mesh on, double w, double h, Action<DrawingContext> draw, Vector3 middle, Vector3 right, Vector3 up, float high) => Lay(on, Place(w, h, draw), middle, right, up, high, (float)(w / h));

    private static void Lay(Mesh on, Vector4 r, Vector3 middle, Vector3 right, Vector3 up, float high, float shape) =>
        on.Quad(middle + Vector3.Normalize(Vector3.Cross(right, up)) * 0.00025f, right * high * shape, up * high, Matter.Decal, r.X, r.Y, r.Z, r.W);

    public static SolidColorBrush Solid(uint colour, double opacity = 1)
    {
        var b = new SolidColorBrush(Color.FromRgb((byte)(colour >> 16), (byte)(colour >> 8), (byte)colour)) { Opacity = opacity };
        b.Freeze();
        return b;
    }

    public byte[] Finish()
    {
        _on.Close();
        return Pixels(_sheet, Size, Size);
    }

    internal static byte[] Pixels(Visual v, int width, int height)
    {
        var b = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        var all = new byte[width * height * 4];
        b.CopyPixels(all, width * 4, 0);
        return all;
    }
}
