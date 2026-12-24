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
    private readonly int _size;
    private readonly DrawingGroup _sheet = new();
    private DrawingContext _on;
    // All the largest places that are still free. They lie over each other.
    private List<Rect> _free;
    private readonly Dictionary<(string, uint, bool, bool, string, bool), Vector4> _words = [];

    /// <param name="size">Smaller for the writing on a single thing.</param>
    public Ink(int size = Renderer.WritingSize) => (_size, _free, _on) = (size, [new(4, 4, size - 4, size - 4)], _sheet.Open());

    internal static FormattedText Text(string text, double size, Brush brush, bool bold = false, string font = "Segoe UI Variable Display, Segoe UI", bool slanted = false) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(font), slanted ? FontStyles.Italic : FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), size, brush, 1);

    /// <summary>A place on the sheet for something of this size, which draws itself there.</summary>
    private Vector4 Place(double w, double h, Action<DrawingContext> draw)
    {
        // Where it fits best: the least is left at one of its sides. There is a gap to what is next to it, for the smaller sizes of the sheet.
        var need = new System.Windows.Size(Math.Ceiling(w) + 8, Math.Ceiling(h) + 8);
        var fits = _free.Where(f => f.Width >= need.Width && f.Height >= need.Height).OrderBy(f => Math.Min(f.Width - need.Width, f.Height - need.Height)).ToList();
        if (fits.Count == 0) throw new InvalidOperationException("The sheet for writing is full.");
        var (x, y) = (fits[0].X, fits[0].Y);
        var mine = new Rect(x, y, need.Width, need.Height);
        var left = new List<Rect>();
        foreach (var f in _free)
        {
            if (mine.Left >= f.Right || mine.Right <= f.Left || mine.Top >= f.Bottom || mine.Bottom <= f.Top) { left.Add(f); continue; }
            if (mine.Left > f.Left) left.Add(new(f.Left, f.Top, mine.Left - f.Left, f.Height));
            if (mine.Right < f.Right) left.Add(new(mine.Right, f.Top, f.Right - mine.Right, f.Height));
            if (mine.Top > f.Top) left.Add(new(f.Left, f.Top, f.Width, mine.Top - f.Top));
            if (mine.Bottom < f.Bottom) left.Add(new(f.Left, mine.Bottom, f.Width, f.Bottom - mine.Bottom));
        }
        _free = [.. left.Where((f, i) => f.Width > 24 && f.Height > 24 && !left.Where((g, j) => j != i && g.Contains(f) && (g != f || j < i)).Any())];
        _on.PushTransform(new TranslateTransform(x, y));
        _on.PushClip(new RectangleGeometry(new(-3, -3, w + 6, h + 6)));
        draw(_on);
        _on.Pop();
        _on.Pop();
        var r = new Vector4((float)(x / _size), (float)(y / _size), (float)((x + w) / _size), (float)((y + h) / _size));
        return r;
    }

    /// <summary>Writes on a surface.</summary>
    /// <param name="right">The way the words run, and up: the way they stand. Both of length 1.</param>
    /// <param name="high">The height of the letters' line, in metres.</param>
    public void Write(Mesh on, string text, uint colour, Vector3 middle, Vector3 right, Vector3 up, float high, bool bold = true, string font = "Arial", bool slanted = false)
    {
        // Small print needs fewer pixels, and a word that is there already is used again.
        var t = Text(text, high < 0.0055f ? 36 : 56, Solid(colour), bold, font, slanted);
        if (!_words.TryGetValue((text, colour, high < 0.0055f, bold, font, slanted), out var r))
            _words[(text, colour, high < 0.0055f, bold, font, slanted)] = r = Place(t.WidthIncludingTrailingWhitespace + 4, t.Height, d => d.DrawText(t, new Point(2, 0)));
        Lay(on, r, middle, right, up, high, (float)((t.WidthIncludingTrailingWhitespace + 4) / t.Height));
    }

    /// <summary>
    /// Something that is molded in the plastic and stands out of it. Only its edges are drawn, light where they look up and dark where they look down,
    /// so that it fits on a surface of any colour.
    /// </summary>
    /// <param name="shape">Within this width and height.</param>
    public void Mold(Mesh on, string name, double w, double h, Func<Geometry> shape, Vector3 middle, Vector3 right, Vector3 up, float high, bool sunk = false)
    {
        if (!_words.TryGetValue((name, sunk ? 1u : 0u, false, false, "molded", false), out var r))
            _words[(name, sunk ? 1u : 0u, false, false, "molded", false)] = r = Place(w, h, d =>
            {
                var g = shape();
                var (deep, way) = (Math.Max(1.6, h * 0.030), sunk ? -1 : 1);
                Geometry Edge(double by) { var moved = new GeometryGroup { FillRule = FillRule.Nonzero, Children = { g }, Transform = new TranslateTransform(by * 0.6, by) }; return Geometry.Combine(moved, g, GeometryCombineMode.Exclude, null, 0.05, ToleranceType.Absolute); }
                d.DrawGeometry(Solid(0xFFFFFF, 0.05), null, g);
                for (var i = 3; i > 0; i--)
                {
                    d.DrawGeometry(Solid(0x000000, 0.24), null, Edge(way * deep * i / 3));
                    d.DrawGeometry(Solid(0xFFFFFF, 0.17), null, Edge(-way * deep * i / 4));
                }
            });
        Lay(on, r, middle, right, up, high, (float)(w / h));
    }

    /// <summary>Words that are molded in the plastic.</summary>
    public void Mold(Mesh on, string text, Vector3 middle, Vector3 right, Vector3 up, float high, bool sunk = false, string font = "Arial", bool bold = true, bool slanted = false)
    {
        var t = Text(text, high < 0.0030f ? 34 : 64, Brushes.White, bold, font, slanted);
        Mold(on, $"{text}|{font}|{slanted}|{high < 0.0030f}", t.WidthIncludingTrailingWhitespace + 12, t.Height, () => t.BuildGeometry(new(6, 0)), middle, right, up, high, sunk);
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

    public byte[] Finish() => Pixels(Now(), _size, _size);

    /// <summary>The same for a large sheet that is kept, without ever having all of it at once.</summary>
    public Strips Press()
    {
        var b = new RenderTargetBitmap(_size, _size, 96, 96, PixelFormats.Pbgra32);
        b.Render(Now());
        var strip = new uint[Strips.High * _size];
        var all = new byte[_size / Strips.High][];
        for (var i = 0; i < all.Length; i++)
        {
            b.CopyPixels(new System.Windows.Int32Rect(0, i * Strips.High, _size, Strips.High), strip, _size * 4, 0);
            all[i] = Pressed.Of<uint>(strip);
        }
        return new(_size, all);
    }

    private DrawingVisual Now()
    {
        _on.Close();
        var v = new DrawingVisual();
        using (var d = v.RenderOpen()) d.DrawDrawing(_sheet);
        // More can come onto the same sheet later.
        _on = _sheet.Append();
        return v;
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
