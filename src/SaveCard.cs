using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace VibeCast.Retro;

/// <summary>A save on the page of saves: the picture of its moment, with a sign for what it is. In focus it is the large one in the middle.</summary>
internal sealed class SaveCard : Grid
{
    public const double W = 640, H = 480;
    private const double Small = 0.6, Gap = 46;
    private readonly ScaleTransform _size = new(Small, Small);
    private readonly TranslateTransform _move = new();
    private readonly Border _picture = new() { CornerRadius = new CornerRadius(26), ClipToBounds = true }, _ring = new() { CornerRadius = new CornerRadius(33), BorderThickness = new Thickness(5), BorderBrush = Ui.Accent, Margin = new Thickness(-9), Opacity = 0 };
    private readonly Grid _over = new() { Opacity = 0, IsHitTestVisible = false };
    private readonly Path _icon, _badge;
    private readonly Border _mark, _tag;
    private bool _placed, _gone;
    private int _far = int.MinValue;
    /// <summary>What its picture was made from, so that the same one isn't drawn again.</summary>
    public object? Shown { get; private set; }
    public BitmapSource? Image { get; private set; }

    public SaveCard(string icon, Action pressed)
    {
        (Width, Height, Cursor, HorizontalAlignment, VerticalAlignment) = (W, H, Cursors.Hand, HorizontalAlignment.Left, VerticalAlignment.Top);
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = new TransformGroup { Children = { _size, _move } };
        _icon = MenuIcons.Draw(icon, 120, Pieces.Solid(Colors.White, 0.35), 1.3);
        _icon.HorizontalAlignment = HorizontalAlignment.Center;
        _badge = MenuIcons.Draw(icon, 32, Brushes.White, 2);
        _badge.HorizontalAlignment = HorizontalAlignment.Center;
        _mark = new Border { Width = 62, Height = 62, CornerRadius = new CornerRadius(31), Background = Pieces.Solid(Color.FromArgb(0xC8, 0x12, 0x14, 0x19)), Child = _badge, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(18), Visibility = Visibility.Collapsed };
        _tag = new Border { Height = 46, CornerRadius = new CornerRadius(23), Padding = new Thickness(18, 0, 20, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(18, 26, 18, 18), Visibility = Visibility.Collapsed };
        var plain = new Border { CornerRadius = new CornerRadius(26), Background = Pieces.Slope(Color.FromRgb(0x2B, 0x31, 0x3C), Color.FromRgb(0x17, 0x1A, 0x20), 60), Child = _icon };
        var edge = new Border { CornerRadius = new CornerRadius(26), BorderThickness = new Thickness(2), BorderBrush = Pieces.Solid(Colors.White, 0.15) };
        foreach (var c in new UIElement[] { _ring, plain, _picture, edge, _mark, _tag, _over }) Children.Add(c);
        MouseLeftButtonUp += (_, e) => { e.Handled = true; pressed(); };
        Opacity = 0;
    }

    public void Show(BitmapSource? picture, object from)
    {
        if (Equals(Shown, from)) return;
        var first = Shown is null;
        Shown = from;
        Image = picture;
        if (picture is null) return;
        var brush = new ImageBrush(picture) { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
        // What a narrower picture leaves free is black, as on a screen.
        _picture.Background = Brushes.Black;
        _picture.Child = new Border { CornerRadius = new CornerRadius(26), Background = brush };
        Ui.Animate(_picture, OpacityProperty, 1, 260, first ? 0 : 0.4);
        _mark.Visibility = Visibility.Visible;
    }

    /// <summary>A few words at its corner, such as who plays it now.</summary>
    public void Mark(string? words, bool live)
    {
        _tag.Visibility = words is null ? Visibility.Collapsed : Visibility.Visible;
        if (words is null) return;
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (live) line.Children.Add(new Ellipse { Width = 13, Height = 13, Fill = Pieces.Solid(Color.FromRgb(0x5B, 0xE0, 0x85)), Margin = new Thickness(0, 3, 11, 0) });
        line.Children.Add(Pieces.OneLine(words, 22, live ? Brushes.White : Ui.OnAccent, true));
        (_tag.Background, _tag.Child) = (live ? Pieces.Solid(Color.FromArgb(0xD0, 0x12, 0x14, 0x19)) : Ui.Accent, line);
    }

    /// <summary>Where it stands: so many places from the one in the middle.</summary>
    /// <param name="lit">The focus is on the cards, and not on the buttons.</param>
    public void Place(int far, bool lit, bool moving)
    {
        if (_gone) return;
        Ui.Animate(_ring, OpacityProperty, far == 0 && lit ? 1 : 0, 160);
        if (_placed && far == _far) return;
        var (x, size, seen) = Of(far);
        var from = _placed ? (double?)null : Of(far + Math.Sign(far)).X;
        if (!_placed && far == 0) from = 0;
        (_far, _placed) = (far, true);
        Panel.SetZIndex(this, 10 - Math.Min(9, Math.Abs(far)));
        IsHitTestVisible = seen > 0;
        var ms = moving ? 340 : 0;
        if (from is { } f && moving && _move.X == 0) _move.X = f;
        Ui.Move(_move, TranslateTransform.XProperty, x, ms);
        Ui.Move(_size, ScaleTransform.ScaleXProperty, size, ms, from: Opacity == 0 && far == 0 && moving ? 0.86 : null);
        Ui.Move(_size, ScaleTransform.ScaleYProperty, size, ms, from: Opacity == 0 && far == 0 && moving ? 0.86 : null);
        Ui.Animate(this, OpacityProperty, seen, ms);
    }
    private static (double X, double Size, double Seen) Of(int far) => far == 0 ? (0, 1, 1)
        : (Math.Sign(far) * (W / 2 + Gap + W * Small / 2 + (Math.Abs(far) - 1) * (W * Small + Gap)), Small, Math.Abs(far) switch { 1 => 0.8, 2 => 0.45, _ => 0 });

    /// <summary>It is deleted: it sinks and is gone.</summary>
    public void Fall()
    {
        _gone = true;
        Ui.Move(_move, TranslateTransform.YProperty, 90, 260, ease: new CubicEase { EasingMode = EasingMode.EaseIn });
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(_size, p, 0.78, 260);
        Ui.Animate(this, OpacityProperty, 0, 240);
    }

    /// <summary>It flies to a place on the page, such as the shared saves.</summary>
    public void Fly(double x, double y)
    {
        _gone = true;
        Panel.SetZIndex(this, 50);
        var up = new CubicEase { EasingMode = EasingMode.EaseInOut };
        Ui.Move(_move, TranslateTransform.XProperty, x, 460, ease: up);
        Ui.Move(_move, TranslateTransform.YProperty, y, 460, ease: new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseIn });
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(_size, p, 0.06, 460, ease: up);
        Ui.Animate(this, OpacityProperty, 0, 140, delay: 380);
    }

    // ---- While something is done with it ----

    private Path? _part;
    private TextBlock? _said;
    private const double R = 62;

    /// <summary>A ring that fills, with a word below it. A share of null only turns.</summary>
    public void Busy(string words, double? share)
    {
        if (_part is null)
        {
            _over.Children.Clear();
            _over.Children.Add(new Border { CornerRadius = new CornerRadius(26), Background = Pieces.Solid(Color.FromArgb(0xB4, 0x0C, 0x0D, 0x10)) });
            var ring = new Grid { Width = 2 * R + 12, Height = 2 * R + 12, HorizontalAlignment = HorizontalAlignment.Center };
            ring.Children.Add(new Ellipse { Stroke = Pieces.Solid(Colors.White, 0.18), StrokeThickness = 10 });
            ring.Children.Add(_part = new Path { Stroke = Ui.Accent, StrokeThickness = 10, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            _said = Pieces.OneLine(words, 27, bold: true).Margin(0, 24, 0, 0);
            _said.HorizontalAlignment = HorizontalAlignment.Center;
            var all = Ui.Stack(ring, _said);
            all.VerticalAlignment = VerticalAlignment.Center;
            _over.Children.Add(all);
            Ui.Animate(_over, OpacityProperty, 1, 180);
        }
        _said!.Text = words;
        var turn = share is null;
        if (turn && _part.RenderTransform is not RotateTransform)
        {
            var t = new RotateTransform(0, R + 6, R + 6);
            _part.RenderTransform = t;
            t.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever });
        }
        else if (!turn) _part.RenderTransform = Transform.Identity;
        _part.Data = Arc(share ?? 0.25);
    }

    private static Geometry Arc(double share)
    {
        var a = Math.Clamp(share, 0.005, 0.999) * 2 * Math.PI;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new(R + 6, 5), false, false);
            c.ArcTo(new(R + 6 + Math.Sin(a) * (R + 1), R + 6 - Math.Cos(a) * (R + 1)), new(R + 1, R + 1), 0, a > Math.PI, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        return g;
    }

    public void Rest() { _part = null; Ui.Animate(_over, OpacityProperty, 0, 200); }

    /// <summary>It worked: a tick jumps up.</summary>
    public void Done(string words)
    {
        _part = null;
        _over.Children.Clear();
        _over.Children.Add(new Border { CornerRadius = new CornerRadius(26), Background = Pieces.Solid(Color.FromArgb(0x8C, 0x0C, 0x0D, 0x10)) });
        var size = new ScaleTransform(1, 1);
        var tick = MenuIcons.Draw(MenuIcons.Check, 74, Ui.OnAccent, 2.8);
        tick.HorizontalAlignment = HorizontalAlignment.Center;
        var round = new Border { Width = 128, Height = 128, CornerRadius = new CornerRadius(64), Background = Ui.Accent, Child = tick, RenderTransform = size, RenderTransformOrigin = new Point(0.5, 0.5), HorizontalAlignment = HorizontalAlignment.Center };
        var said = Pieces.OneLine(words, 30, bold: true).Margin(0, 22, 0, 0);
        said.HorizontalAlignment = HorizontalAlignment.Center;
        var all = Ui.Stack(round, said);
        all.VerticalAlignment = VerticalAlignment.Center;
        _over.Children.Add(all);
        Ui.Animate(_over, OpacityProperty, 1, 120);
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(size, p, 1, 380, from: 0.3, ease: new BackEase { Amplitude = 0.7, EasingMode = EasingMode.EaseOut });
    }
}
