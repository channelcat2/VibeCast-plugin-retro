using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace VibeCast.Retro;

/// <summary>A button of a <see cref="PillRow"/>. The id tells it from others when its words change.</summary>
internal sealed record Pill(string Id, string Icon, string Label, Action Do);

/// <summary>A line of round buttons, each with a drawing and a word. One light glides between them.</summary>
/// <param name="tabs">The one that is chosen stays lit softly while the focus is elsewhere.</param>
internal sealed class PillRow(double height, bool tabs = false) : Grid
{
    private sealed record Part(Pill Pill, Border Box, Path Icon, TextBlock Words, SolidColorBrush Ink);
    private readonly List<Part> _all = [];
    private readonly StackPanel _line = new() { Orientation = Orientation.Horizontal };
    private readonly RectangleGeometry _shape = new();
    private readonly Brush _gold = new LinearGradientBrush(Color.FromRgb(0xF7, 0xBC, 0x35), Color.FromRgb(0xE2, 0x98, 0x08), 90) { Opacity = 0 }, _soft = new SolidColorBrush(Color.FromArgb(0x2C, 255, 255, 255)) { Opacity = 0 };
    private static readonly Brush Rest = Pieces.Solid(Color.FromArgb(0x1C, 255, 255, 255));
    private bool _active, _built;
    private Rect _at = Rect.Empty;

    /// <summary>The pointer went to one of them.</summary>
    public event Action? Pointed;
    public int Index { get; private set; }
    public int Count => _all.Count;
    public Pill? Now => Index < _all.Count ? _all[Index].Pill : null;
    public bool Active { get => _active; set { if (_active == value) return; _active = value; Paint(); } }

    public void Set(IEnumerable<Pill> pills, string? focus = null)
    {
        Build();
        var next = pills.ToList();
        var was = focus ?? Now?.Id;
        if (next.Select(p => p.Id).SequenceEqual(_all.Select(p => p.Pill.Id)))
            for (var i = 0; i < next.Count; i++) { _all[i] = _all[i] with { Pill = next[i] }; if (_all[i].Words.Text != next[i].Label) _all[i].Words.Text = next[i].Label; }
        else
        {
            _all.Clear();
            _line.Children.Clear();
            foreach (var p in next) Add(p);
            _at = Rect.Empty;
        }
        Index = Math.Max(0, _all.FindIndex(p => p.Pill.Id == was));
        Paint();
    }

    private void Build()
    {
        if (_built) return;
        _built = true;
        if (tabs) Children.Add(new Border { CornerRadius = new CornerRadius(height / 2 + 6), Background = Pieces.Solid(Color.FromArgb(0x9A, 0x16, 0x19, 0x1F)), Margin = new Thickness(-6), IsHitTestVisible = false });
        var under = new Canvas { IsHitTestVisible = false };
        under.Children.Add(new Path { Data = _shape, Fill = _soft });
        under.Children.Add(new Path { Data = _shape, Fill = _gold });
        Children.Add(under);
        Children.Add(_line);
        (HorizontalAlignment, VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Top);
        _line.LayoutUpdated += (_, _) => Place();
    }

    private void Add(Pill p)
    {
        var ink = new SolidColorBrush(((SolidColorBrush)Ui.Text).Color);
        var icon = MenuIcons.Draw(p.Icon, height * 0.42, ink, 2);
        icon.Margin = new Thickness(0, 0, height * 0.18, 0);
        var words = Pieces.OneLine(p.Label, height * 0.35, ink, true);
        words.VerticalAlignment = VerticalAlignment.Center;
        words.Margin = new Thickness(0, -2, 0, 0);
        var box = new Border
        {
            Height = height, CornerRadius = new CornerRadius(height / 2), Padding = new Thickness(height * 0.38, 0, height * 0.48, 0), Background = tabs ? Brushes.Transparent : Rest,
            Margin = new Thickness(0, 0, tabs ? 0 : 16, 0), Cursor = Cursors.Hand, Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, words } },
        };
        System.Windows.Automation.AutomationProperties.SetName(box, p.Label);
        var at = _all.Count;
        box.MouseEnter += (_, _) => { if (tabs || at >= _all.Count) return; Index = at; Pointed?.Invoke(); Paint(); };
        box.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (at >= _all.Count) return; Index = at; Pointed?.Invoke(); Paint(); _all[at].Pill.Do(); };
        _all.Add(new(p, box, icon, words, ink));
        _line.Children.Add(box);
    }

    /// <summary>False at the end of the line.</summary>
    public bool Go(int by)
    {
        if (Index + by < 0 || Index + by >= _all.Count) return false;
        Index += by;
        Paint();
        return true;
    }
    public void To(string id) { if (_all.FindIndex(p => p.Pill.Id == id) is >= 0 and var i) { Index = i; Paint(); } }

    /// <summary>One of them jumps up a little, for something that has arrived there.</summary>
    public void Bump(string id)
    {
        if (_all.Find(p => p.Pill.Id == id) is not { } part) return;
        var size = new ScaleTransform(1, 1);
        (part.Box.RenderTransform, part.Box.RenderTransformOrigin) = (size, new Point(0.5, 0.5));
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.Move(size, p, 1, 520, from: 1.16, ease: new ElasticEase { Oscillations = 1, Springiness = 4 });
    }
    /// <summary>The middle of one of them, on that page.</summary>
    public Point Middle(string id, Visual on) => _all.Find(p => p.Pill.Id == id) is { } part && part.Box.ActualWidth > 0 ? part.Box.TransformToVisual(on).Transform(new(part.Box.ActualWidth / 2, part.Box.ActualHeight / 2)) : new(960, 90);

    private void Paint()
    {
        for (var i = 0; i < _all.Count; i++)
        {
            var on = i == Index;
            var to = ((SolidColorBrush)(on && _active ? Ui.OnAccent : tabs && !on ? Ui.Dim : Ui.Text)).Color;
            if ((Color)_all[i].Ink.GetAnimationBaseValue(SolidColorBrush.ColorProperty) == to) continue;
            _all[i].Ink.BeginAnimation(SolidColorBrush.ColorProperty, IsLoaded ? new ColorAnimation(to, TimeSpan.FromMilliseconds(150)) : null);
            _all[i].Ink.Color = to;
        }
        Ui.Animate(_gold, Brush.OpacityProperty, _active && _all.Count > 0 ? 1 : 0, 150);
        Ui.Animate(_soft, Brush.OpacityProperty, tabs && _all.Count > 0 ? 1 : 0, 150);
        Place();
    }

    private void Place()
    {
        if (Index >= _all.Count || _all[Index].Box is not { ActualWidth: > 0 } box) return;
        var to = new Rect((Point)VisualTreeHelper.GetOffset(box), box.RenderSize);
        if (to == _at) return;
        (_shape.RadiusX, _shape.RadiusY) = (height / 2, height / 2);
        var jump = _at.IsEmpty;
        _at = to;
        if (jump) { _shape.BeginAnimation(RectangleGeometry.RectProperty, null); _shape.Rect = to; return; }
        _shape.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(to, TimeSpan.FromMilliseconds(240)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }, HandoffBehavior.SnapshotAndReplace);
    }
}
