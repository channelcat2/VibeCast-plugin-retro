using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>
/// What is seen while something takes a moment, and what that is. A floor of light runs towards a sun as games once drew them. When the page opens,
/// the creatures of some games march over it; when a game starts, its box floats there. Everything is drawn from the time, so it is there at once.
/// Nothing in here pushes an opacity, or a clip that is not an upright rectangle: for each of them WPF draws into a surface of its own, and a hundred of those
/// in a picture halved the frame rate. What is faint has a faint brush, and the whole fades under black. What never moves is drawn once and kept.
/// </summary>
internal sealed class Loader : FrameworkElement
{
    private const int Marchers = 7, Cols = 11, Rows = 9, Blocks = 28;
    private const double Out = 0.17;

    private readonly Func<(string What, double? Share)> _ask;
    private readonly string _title;
    private readonly double _in, _wait, _still;
    private readonly DrawingVisual _back = new() { CacheMode = new BitmapCache() }, _front = new();
    private readonly BitmapSource? _box;
    private readonly (Geometry One, Geometry Two, Brush Skin, Brush Shade)[] _creatures;
    private readonly (double X, double Y, double Size, double Turn)[] _stars;
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private readonly bool _moves = SystemParameters.ClientAreaAnimation;
    private double _left = -1, _share;
    private Action? _then;
    private (string What, FormattedText Text)? _words;
    private FormattedText? _name;

    private static readonly Brush Sky = Down((0x05040B, 0), (0x140B2E, 0.55), (0x4A1E63, 1)), Ground = Down((0x1B0B38, 0), (0x07050F, 0.55), (0x030207, 1)),
        Sun = Down((0xFFE27A, 0), (0xFF8A5B, 0.45), (0xF0407F, 1)), Lit = Down((0xFFD36E, 0), (0xF2588A, 1)), Unlit = Pieces.Solid(Colors.White, 0.10), Dim = Pieces.Solid(Color.FromRgb(0xCF, 0xC6, 0xE6));
    private static readonly Brush Haze = Around(Color.FromArgb(120, 0xF2, 0x58, 0x8A)), Glow = Around(Color.FromArgb(60, 0xF2, 0x58, 0x8A));

    /// <summary>One brush in many strengths.</summary>
    private static Brush[] Strengths(Brush of) => [.. Enumerable.Range(0, 33).Select(i => { var b = of.Clone(); b.Opacity = i / 32.0; b.Freeze(); return b; })];
    private static Brush At(Brush[] all, double strength) => all[(int)Math.Round(Math.Clamp(strength, 0, 1) * 32)];
    private static readonly Brush[] White = Strengths(Brushes.White), Black = Strengths(Brushes.Black), Lights = Strengths(Lit);

    /// <param name="ask">What is being done now, and how much of it is done when that is known. Asked with each picture.</param>
    /// <param name="seeds">Games whose creatures march. Any numbers will do.</param>
    /// <param name="box">The box of the game that starts, instead of the creatures.</param>
    /// <param name="soft">Seconds until it is all there.</param>
    /// <param name="wait">Seconds before that. What is ready sooner is not covered at all.</param>
    /// <param name="still">Seconds until it starts to move. While the whole page grows, there is enough movement, and enough to do.</param>
    public Loader(string title, Func<(string, double?)> ask, IEnumerable<uint> seeds, BitmapSource? box = null, double soft = 0.12, double wait = 0, double still = 0)
    {
        (_title, _ask, _box, _in, _wait, _still) = (title, ask, box, soft, wait, still);
        IsHitTestVisible = false;
        AddVisualChild(_back);
        AddVisualChild(_front);
        _creatures = [.. seeds.Concat(Enumerable.Range(1, Marchers).Select(i => (uint)i * 2654435761)).Take(box is null ? Marchers : 1).Select(Creature)];
        var chance = new Random(7);
        _stars = [.. Enumerable.Range(0, 70).Select(_ => (chance.NextDouble(), chance.NextDouble() * 0.9, 1 + chance.NextDouble() * 1.8, chance.NextDouble() * 6.3))];
        Loaded += (_, _) => CompositionTarget.Rendering += Next;
        Unloaded += (_, _) => CompositionTarget.Rendering -= Next;
    }

    /// <summary>Draws one that nobody sees, so that the next one is there at once.</summary>
    public static void Warm()
    {
        var l = new Loader("Retro games", () => ("Opening the game room", null), []) { Scale = () => 1 };
        l.Measure(new(1920, 1080));
        l.Arrange(new(0, 0, 1920, 1080));
    }

    protected override int VisualChildrenCount => 2;
    protected override Visual GetVisualChild(int index) => index == 0 ? _back : _front;
    protected override Size ArrangeOverride(Size size)
    {
        if (size != _drawn) { _drawn = size; Sharpen(); Back(size.Width, size.Height); Front(); }
        return size;
    }
    private Size _drawn;

    /// <summary>How much larger the page is shown than it is laid out. What is kept has that many points, so that it is sharp.</summary>
    public required Func<double> Scale { get; init; }
    private double _scale = 1;
    private void Sharpen()
    {
        var now = Scale();
        if (now is not (> 0 and < 8) || Math.Abs(now - _scale) < 0.001) return;
        _scale = now;
        _back.CacheMode = new BitmapCache(now);
    }

    private void Next(object? s, EventArgs e)
    {
        Sharpen();
        if (_left >= 0 || _clock.Elapsed.TotalSeconds > _still) Front();
        if (_left < 0 || _clock.Elapsed.TotalSeconds - _left < Out) return;
        CompositionTarget.Rendering -= Next;
        var then = _then;
        _then = null;
        then?.Invoke();
    }

    /// <summary>It flies towards the sun and is gone. Then comes what was waited for.</summary>
    public void Leave(Action then)
    {
        if (_left >= 0) return;
        (_then, _left) = (then, _clock.Elapsed.TotalSeconds);
        if (!IsLoaded || _left <= _wait) { _then = null; then(); }
    }

    /// <summary>The same creature that is on the box of a game without a cover, with its feet in two places.</summary>
    private static (Geometry, Geometry, Brush, Brush) Creature(uint seed)
    {
        var chance = new Random((int)seed);
        var (one, two) = (new StreamGeometry { FillRule = FillRule.Nonzero }, new StreamGeometry { FillRule = FillRule.Nonzero });
        using (var a = one.Open())
        using (var b = two.Open())
            for (var y = 0; y < Rows; y++)
            {
                var (first, second) = (new bool[Cols + 1], new bool[Cols + 1]);
                for (var x = 0; x <= Cols / 2; x++)
                {
                    var edge = Math.Abs(y - Rows / 2.0 + 0.5) / (Rows / 2.0) + (Cols / 2 - x) / (Cols / 2.0);
                    if (chance.NextDouble() > (x == Cols / 2 ? 1 : 1.12 - edge * 0.55) || y == 3 && x == Cols / 2 - 2) continue; // The eyes stay open.
                    foreach (var at in new[] { x, Cols - 1 - x }.Distinct())
                    {
                        first[at] = true;
                        second[y >= Rows - 2 && at != Cols / 2 ? at + (at < Cols / 2 ? 1 : -1) : at] = true;
                    }
                }
                Row(a, first, y);
                Row(b, second, y);
            }
        one.Freeze();
        two.Freeze();
        var hue = seed % 360;
        return (one, two, Pieces.Solid(Hue(hue, 0.70)), Pieces.Solid(Hue(hue, 0.42)));

        // Squares beside each other are one piece, which is a third of the work.
        static void Row(StreamGeometryContext g, bool[] on, double y)
        {
            for (var x = 0; x < Cols; x++)
            {
                if (!on[x]) continue;
                var from = x;
                while (on[x]) x++;
                g.BeginFigure(new(from, y), true, true);
                g.PolyLineTo([new(x + 0.03, y), new(x + 0.03, y + 1.03), new(from, y + 1.03)], false, false);
            }
        }
        static Color Hue(double h, double light)
        {
            byte F(double k) { k = (k + h / 30) % 12; return (byte)(255 * (light - 0.9 * Math.Min(light, 1 - light) * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1)))); }
            return Color.FromRgb(F(0), F(8), F(4));
        }
    }

    private static Brush Down(params (int Colour, double At)[] stops)
    {
        var b = new LinearGradientBrush(new GradientStopCollection(stops.Select(s => new GradientStop(Look.Rgb((uint)s.Colour), s.At))), 90);
        b.Freeze();
        return b;
    }
    private static Brush Around(Color c)
    {
        var b = new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }
    private static double Soft(double x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }

    /// <summary>What never moves: the sky, the sun and the floor.</summary>
    private void Back(double w, double h)
    {
        using var d = _back.RenderOpen();
        if (w <= 0 || h <= 0) return;
        double unit = h / 1080, far = h * 0.60, mid = w / 2, r = 235 * unit;
        d.PushClip(new RectangleGeometry(new(0, 0, w, h)));
        d.DrawRectangle(Sky, null, new(0, 0, w, far + 1));
        d.DrawEllipse(Haze, null, new(mid, far), r * 3.1, r * 1.75);
        d.DrawEllipse(Sun, null, new(mid, far - r * 0.42), r, r);
        d.DrawRectangle(Ground, null, new(0, far, w, h - far));
        var most = (int)Math.Ceiling(mid / (h * 0.045)) + 2;
        for (var i = -most; i <= most; i++) d.DrawLine(Line(Math.Clamp(0.55 - Math.Abs(i) * 0.4 / most, 0.1, 0.6)), new(mid + i * h * 0.045, far), new(mid + i * h * 0.30, h));
    }

    /// <summary>What moves over that.</summary>
    private void Front()
    {
        using var d = _front.RenderOpen();
        double w = _drawn.Width, h = _drawn.Height, now = _clock.Elapsed.TotalSeconds, t = _moves ? Going(now - _still) : 0;
        if (w <= 0 || h <= 0) return;
        if (now <= _wait) { d.DrawRectangle(Brushes.Black, null, new(0, 0, w, h)); return; }
        d.PushClip(new RectangleGeometry(new(0, 0, w, h)));
        var away = _left < 0 ? 0 : Soft((now - _left) / Out);
        double unit = h / 1080, far = h * 0.60, mid = w / 2, r = 235 * unit;
        if (away > 0)
        {
            var nearer = new ScaleTransform(1 + away * 0.35, 1 + away * 0.35, mid, far);
            _back.Transform = nearer;
            d.PushTransform(nearer);
        }
        foreach (var (x, y, size, turn) in _stars)
            if (Math.Pow(x * w - mid, 2) + Math.Pow(y * far - far + r * 0.42, 2) > r * r) d.DrawRectangle(At(White, 0.35 + 0.35 * Math.Sin(t * 2.1 + turn)), null, new(x * w, y * far, size * 1.6 * unit, size * 1.6 * unit));
        // The stripes of the sun, which sink.
        for (var i = 0; i < 7; i++)
        {
            var at = (i + t * 0.32 % 1) / 7;
            var top = far - r * 0.78 * (1 - at);
            d.DrawGeometry(Sky, null, Stripe(mid, far - r * 0.42, r + unit, top, Math.Min((2 + 15 * at) * unit, far - top)));
        }
        for (var i = 0; i < 13; i++)
        {
            // Lines at even distances, seen from a little above the floor.
            var z = 1 + (i + 1 - t * 1.7 % 1) * 0.42;
            var y = far + (h - far) * 1.25 / z / z * 0.9;
            if (y < h + 4) d.DrawRectangle(Line(Math.Clamp(1.5 / z, 0.08, 0.9)).Brush, null, new(0, y - 0.8, w, 1.6));
        }
        d.DrawRectangle(Lit, null, new(0, far - 1.5 * unit, w, 3 * unit));

        if (_box is null) March(d, mid, far, unit, t); else Float(d, mid, far, unit, t, now);
        Say(d, mid, h, unit, now, t);
        if (away > 0) d.Pop();
        var seen = Soft((now - _wait) / _in) * (1 - away);
        if (seen < 1) d.DrawRectangle(Pieces.Solid(Colors.Black, 1 - seen), null, new(0, 0, w, h));
    }

    /// <summary>It comes into motion softly.</summary>
    private static double Going(double x) => x < 0 ? 0 : x < 0.5 ? x * x : x - 0.25;

    /// <summary>What lies between two heights in a circle.</summary>
    private static StreamGeometry Stripe(double x, double y, double r, double top, double high)
    {
        double Half(double at) => Math.Sqrt(Math.Max(0, r * r - (at - y) * (at - y)));
        var (a, b) = (Half(top), Half(top + high));
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new(x - a, top), true, true);
            c.PolyLineTo([new(x + a, top), new(x + b, top + high), new(x - b, top + high)], false, false);
        }
        g.Freeze();
        return g;
    }

    private static readonly Pen[] Lines = [.. Enumerable.Range(0, 11).Select(i => { var p = new Pen(Pieces.Solid(Color.FromRgb(0xD8, 0x5C, 0xE6), i / 10.0), 1.6); p.Freeze(); return p; })];
    private static Pen Line(double strong) => Lines[(int)Math.Round(strong * 10)];

    /// <summary>They walk in step, and a wave of jumps goes through them.</summary>
    private void March(DrawingContext d, double mid, double far, double unit, double t)
    {
        double size = 9 * unit, step = 176 * unit, foot = far + 96 * unit;
        for (var i = 0; i < _creatures.Length; i++)
        {
            var (one, two, skin, shade) = _creatures[i];
            var jump = Math.Pow(Math.Max(0, Math.Sin(t * 3.6 - i * 0.62)), 2);
            var x = mid + (i - (_creatures.Length - 1) / 2.0) * step - Cols * size / 2;
            var body = jump < 0.05 && (int)(t * 5) % 2 == 0 ? two : one;
            d.DrawEllipse(At(Black, 0.45 * (1 - 0.55 * jump)), null, new(x + Cols * size / 2, foot + 5 * unit), size * (5.4 - 1.6 * jump), 9 * unit);
            d.PushTransform(new MatrixTransform(size, 0, 0, size * (1 + 0.10 * jump), x, foot - Rows * size * (1 + 0.10 * jump) - jump * 78 * unit));
            d.PushTransform(new TranslateTransform(0.32, 0.32));
            d.DrawGeometry(shade, null, body);
            d.Pop();
            d.DrawGeometry(skin, null, body);
            d.Pop();
        }
    }

    /// <summary>The box hangs over the floor and turns a little.</summary>
    private void Float(DrawingContext d, double mid, double far, double unit, double t, double now)
    {
        double high = 400 * unit, wide = high * _box!.PixelWidth / _box.PixelHeight;
        if (wide > 560 * unit) (high, wide) = (high * 560 * unit / wide, 560 * unit);
        double turn = Math.Sin(t * 1.1), up = Math.Sin(t * 1.7) * 9 * unit, come = 1 - Math.Pow(1 - Math.Clamp(now / 0.5, 0, 1), 3), foot = far + 70 * unit;
        d.PushTransform(new MatrixTransform((0.94 + 0.06 * Math.Cos(t * 1.1)) * (0.8 + 0.2 * come), turn * 0.035, 0, 0.8 + 0.2 * come, mid, foot - 26 * unit + up));
        d.DrawRoundedRectangle(Pieces.Solid(Colors.Black, 0.45), null, new(-wide / 2 + 14 * unit, -high + 16 * unit, wide, high), 6 * unit, 6 * unit);
        d.DrawImage(_box, new(-wide / 2, -high, wide, high));
        // A light passes over it now and then.
        var pass = t * 0.55 % 1 * 2.6 - 0.8;
        if (pass is > -0.3 and < 1.1) d.DrawRectangle(Shine(-wide / 2 + pass * wide, wide * 0.30), null, new(-wide / 2, -high, wide, high));
        d.Pop();
        d.DrawEllipse(Glow, null, new(mid, foot + 14 * unit), wide * 0.62, 22 * unit);
    }
    /// <summary>A slanted light so wide, that begins there at the foot of the box.</summary>
    private static LinearGradientBrush Shine(double x, double wide)
    {
        const double slant = 0.325;
        var on = wide / (1 + slant * slant);
        var b = new LinearGradientBrush(new GradientStopCollection([new(Color.FromArgb(0, 255, 255, 255), 0), new(Color.FromArgb(90, 255, 255, 255), 0.5), new(Color.FromArgb(0, 255, 255, 255), 1)]), new Point(x, 0), new Point(x + on, on * slant)) { MappingMode = BrushMappingMode.Absolute };
        b.Freeze();
        return b;
    }

    private void Say(DrawingContext d, double mid, double h, double unit, double now, double t)
    {
        var (what, share) = _ask();
        if (_words?.What != what || _words?.Text is null) _words = (what, Words(what, 27 * unit, Dim, false));
        _name ??= Words(_title, 56 * unit, Brushes.White, true);
        d.DrawText(_name, new(mid - _name.MaxTextWidth / 2, h * 0.775 - _name.Height / 2));
        d.DrawText(_words.Value.Text, new(mid - _words.Value.Text.MaxTextWidth / 2, h * 0.888));
        double size = 15 * unit, gap = 5 * unit, left = mid - (Blocks * (size + gap) - gap) / 2, top = h * 0.848;
        _share += ((share ?? 0) - _share) * 0.25;
        for (var i = 0; i < Blocks; i++)
        {
            var on = share is null ? Math.Max(0, 1 - Math.Abs(i - (t * 0.8 % 1 * (Blocks + 10) - 5)) / 4.0) : Math.Clamp(_share * Blocks - i, 0, 1);
            var at = new Rect(left + i * (size + gap), top, size, size);
            d.DrawRectangle(Unlit, null, at);
            if (on <= 0) continue;
            d.DrawRectangle(At(Lights, on), null, at);
        }
    }
    private static FormattedText Words(string text, double size, Brush brush, bool bold) =>
        new(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Ui.Font, FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), size, brush, 1) { MaxTextWidth = 1500 * size / (bold ? 56 : 27), MaxLineCount = bold ? 1 : 2, TextAlignment = TextAlignment.Center, Trimming = TextTrimming.CharacterEllipsis };
}
