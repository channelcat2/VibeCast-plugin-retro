using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using VibeCast.Retro.Room;

namespace VibeCast.Retro;

/// <summary>The box of a game and its manual as a page, for where there is no game room around them. The buttons do the same as there, see <see cref="Holding"/>.</summary>
internal sealed class BoxScreen : Screen
{
    private const int Turning = 300;
    private readonly Retro _retro;
    private readonly Game _game;
    private readonly Kit? _kit;
    private readonly Holding _held;
    private readonly CancellationTokenSource _gone = new();
    private CancellationTokenSource? _fetch;
    private bool _closed;

    private readonly Viewport3D _box = new() { ClipToBounds = false };
    private readonly PerspectiveCamera _eye = new(new(), new(0, 0, -1), new(0, 1, 0), 50) { NearPlaneDistance = 0.01, FarPlaneDistance = 20 };
    private readonly AxisAngleRotation3D _yaw = new(new(0, 1, 0), 0), _tilt = new(new(1, 0, 0), 0);
    private readonly TranslateTransform3D _place = new();

    private readonly Canvas _book = new() { Opacity = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly ScaleTransform _size = new(1, 1);
    private readonly TranslateTransform _shift = new();
    private readonly Image _left = Page(), _right = Page(), _leaf = Page();
    private readonly ScaleTransform _bend = new(1, 1);
    private Booklet? _pages;
    private int _leafShown, _turn;
    private readonly Dictionary<int, BitmapSource> _there = [];
    private readonly HashSet<int> _asked = [];

    private readonly Image _caption = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 14), Stretch = Stretch.Uniform };
    private readonly TextBlock _note = Ui.Label("", 28, maxWidth: 900);
    private readonly Border _noted;

    public BoxScreen(Retro retro, Game game, bool reading)
    {
        (_retro, _game, _kit, _held) = (retro, game, Kit.All.GetValueOrDefault(game.Console.Id), new Holding(reading));
        Background = Ui.Background;
        ClipToBounds = true;
        var back = new Backdrop();
        back.Show(retro.Art.Scene(game));
        Children.Add(back);
        _box.Camera = _eye;
        Children.Add(_box);
        _book.RenderTransform = new TransformGroup { Children = { _size, _shift } };
        _leaf.RenderTransform = _bend;
        foreach (var p in new[] { _left, _right, _leaf }) _book.Children.Add(p);
        Children.Add(_book);
        Children.Add(_caption);
        (_note.TextAlignment, _note.TextWrapping, _note.LineHeight) = (TextAlignment.Center, TextWrapping.Wrap, 40);
        Children.Add(_noted = new Border { Child = _note, Padding = new(44, 30, 44, 30), CornerRadius = new(26), Background = Pieces.Solid(Color.FromRgb(0x12, 0x13, 0x18), 0.94), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Hidden });
        Cursor = Cursors.Hand;
        InHand.While(this, Say);
        SizeChanged += (_, _) => Show(true);
        MouseLeftButtonUp += (_, e) => { e.Handled = true; var p = e.GetPosition(this); Handle(_held.Click((float)(p.X / ActualWidth * 2 - 1), (float)(1 - p.Y / ActualHeight * 2))); };
        MouseRightButtonUp += (_, e) => { e.Handled = true; OnNav(Nav.Back); };
        MouseWheel += (_, e) => { e.Handled = true; if (!_held.Reading && _retro.Papers.HasManual(_game)) Handle(_held.Press(Nav.Menu)); else OnNav(e.Delta > 0 ? Nav.Left : Nav.Right); };
        if (_kit is { } kit) { Build(kit); Dress(kit); }
        if (reading) Fetch();
    }

    private static Image Page()
    {
        var i = new Image { Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
        return i;
    }

    // ---- The box ----

    private readonly Dictionary<BoxSide, List<DiffuseMaterial>> _sides = [];

    private void Build(Kit kit)
    {
        var (x, y, z) = (kit.Box.X / 2.0, kit.Box.Y / 2.0, kit.Box.Z / 2.0);
        var all = new Model3DGroup();
        void Face(Point3D a, Point3D b, Point3D c, Point3D d, BoxSide? side)
        {
            var paint = new DiffuseMaterial(Ink.Solid(kit.Kind == BoxKind.Case ? 0x18181Bu : 0x2A2B30u));
            if (side is { } s) { if (!_sides.TryGetValue(s, out var l)) _sides[s] = l = []; l.Add(paint); }
            // From the left above, round to the left below.
            all.Children.Add(new GeometryModel3D(new MeshGeometry3D { Positions = [a, b, c, d], TextureCoordinates = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)], TriangleIndices = [0, 2, 1, 0, 3, 2] }, paint));
        }
        if (kit.Kind == BoxKind.Case)
        {
            // Plastic all around, and the paper on it, a little smaller.
            Face(new(-x, y, z), new(x, y, z), new(x, -y, z), new(-x, -y, z), null);
            Face(new(x, y, -z), new(-x, y, -z), new(-x, -y, -z), new(x, -y, -z), null);
            Face(new(-x, y, -z), new(-x, y, z), new(-x, -y, z), new(-x, -y, -z), null);
        }
        var (f, e) = (kit.Frame, kit.Kind == BoxKind.Case ? 0.0002 : 0);
        double left = -x + f.Hinge, right = x - f.Edge, top = y - f.Top, low = -y + f.Bottom, in_ = kit.Kind == BoxKind.Case ? z - Kit.SpineEdge : z;
        Face(new(left, top, z + e), new(right, top, z + e), new(right, low, z + e), new(left, low, z + e), BoxSide.Front);
        // The paper behind a jewel case is as wide as the case.
        if (kit.Style == BoxStyle.Jewel) left = -x + f.Edge;
        Face(new(right, top, -z - e), new(left, top, -z - e), new(left, low, -z - e), new(right, low, -z - e), BoxSide.Back);
        Face(new(-x - e, top, -in_), new(-x - e, top, in_), new(-x - e, low, in_), new(-x - e, low, -in_), BoxSide.Spine);
        // A box of cardboard has the same on both of its narrow sides.
        Face(new(x, y, z), new(x, y, -z), new(x, -y, -z), new(x, -y, z), kit.Kind == BoxKind.Case ? null : BoxSide.Spine);
        Face(new(-x, y, -z), new(x, y, -z), new(x, y, z), new(-x, y, z), null);
        Face(new(-x, -y, z), new(x, -y, z), new(x, -y, -z), new(-x, -y, -z), null);
        all.Transform = new Transform3DGroup { Children = { new RotateTransform3D(_yaw), new RotateTransform3D(_tilt), _place } };
        _box.Children.Add(new ModelVisual3D { Content = new Model3DGroup { Children = { new AmbientLight(Color.FromRgb(0xA0, 0xA0, 0xA0)), new DirectionalLight(Color.FromRgb(0x60, 0x60, 0x60), new(-0.15, -0.25, -1)), all } } });
    }

    /// <summary>Each side as soon as it is there. They are painted on a thread of their own, for they are large.</summary>
    private void Dress(Kit kit)
    {
        var (w, h) = Sheets.SizeOf(kit.Printed.X / kit.Printed.Y);
        var work = new Thread(() =>
        {
            BitmapSource? Try(Task<BitmapSource?> t) { try { return t.GetAwaiter().GetResult(); } catch (Exception e) when (e is IOException or OperationCanceledException) { return null; } }
            BitmapSource? cover = null;
            BitmapSource? Cover() => cover ??= Try(Task.Run(() => _retro.Art.Cover(_game, 1000)));
            void Put(BoxSide side, DrawingVisual v)
            {
                var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                b.Render(v);
                b.Freeze();
                _retro.Host.Later(() =>
                {
                    if (_closed) return;
                    var brush = new ImageBrush(b) { ViewportUnits = BrushMappingMode.Absolute };
                    RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
                    foreach (var m in _sides[side]) m.Brush = brush;
                });
            }
            try
            {
                // The cover is there already, and the sharper scan follows.
                Put(BoxSide.Front, Cover() is { } c ? Sheets.Whole(c, w, h, kit.Printed.X / kit.Printed.Y) : Sheets.PaintBack(_game, kit, w, h, null, Pictures.Plain(_game.Crc), false, ""));
                foreach (var side in new[] { BoxSide.Front, BoxSide.Spine, BoxSide.Back })
                {
                    if (_closed) return;
                    BitmapSource? scan = null;
                    var away = false;
                    try { scan = Task.Run(() => _retro.Art.Side(_game, side)).GetAwaiter().GetResult(); } catch (IOException) { away = true; }
                    if (Sheets.Face(side, scan, away, _game, kit, Cover, () => Try(Task.Run(() => _retro.Art.Scene(_game))), w, h) is { } v) Put(side, v);
                }
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or OutOfMemoryException or InvalidOperationException or NotSupportedException or ArgumentException) { _retro.Host.Log($"the box of {_game.Title} can't be painted: {e.Message}"); }
        }) { IsBackground = true, Name = "Box", Priority = ThreadPriority.BelowNormal };
        work.SetApartmentState(ApartmentState.STA);
        work.Start();
    }

    // ---- Where things are ----

    private static void To(IAnimatable what, DependencyProperty which, double to, bool now)
    {
        if (now) { what.BeginAnimation(which, null); ((DependencyObject)what).SetValue(which, to); }
        else what.BeginAnimation(which, new DoubleAnimation(to, TimeSpan.FromMilliseconds(Turning)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private void Show(bool now = false)
    {
        Say();
        if (ActualHeight <= 0) return;
        var (h, aspect) = (_held.Now, _held.Aspect = ActualWidth / ActualHeight);
        var reads = h is { Reading: true, Pages: > 0 };
        if (_kit is { } kit)
        {
            var s = Sight.Of(kit.Box.X, kit.Box.Y, kit.Box.X, aspect, Sight.Air);
            var near = h.Near && !h.Reading;
            var far = near ? s.Near : s.Far;
            _eye.FieldOfView = 2 * Math.Atan(Sight.Lens * aspect) * 180 / Math.PI;
            To(_yaw, AxisAngleRotation3D.AngleProperty, World.YawOf(h.Quarter), now);
            To(_tilt, AxisAngleRotation3D.AngleProperty, h.Tilt * 38, now);
            To(_place, TranslateTransform3D.OffsetZProperty, -far - kit.Box.Z / 2, now);
            var side = (h.Quarter & 1) == 0 ? 1 : 0;
            To(_place, TranslateTransform3D.OffsetXProperty, near ? -h.X * side * Math.Max(0, kit.Box.X / 2 - Sight.Lens * far * aspect * Sight.Wide) : 0, now);
            // Under the manual there is nothing to see of it.
            To(_place, TranslateTransform3D.OffsetYProperty, reads ? -4 * Sight.Lens * far : Sight.Lens * far * Sight.Middle - (near ? h.Y * Math.Max(0, kit.Box.Y / 2 - Sight.Lens * far * Sight.High) : 0), now);
        }
        To(_book, OpacityProperty, reads ? 1 : 0, now);
        if (_pages is null) return;
        var shut = _held.Seen is not { Left: not null, Right: not null };
        var b = Sight.Of(shut ? h.Shape : h.Shape * 2, 1, h.Shape, aspect);
        var scale = ActualHeight / (2 * Sight.Lens * (h.Near ? b.Near : b.Far));
        // The pages are 1 high, and their back is in the middle of the page.
        var (x, y) = ((_held.Seen.Left is null ? -0.5 : _held.Seen.Right is null ? 0.5 : -h.X * 0.5) * h.Shape * scale, -ActualHeight / 2 * Sight.Middle + h.Y * Math.Max(0, scale / 2 - ActualHeight / 2 * Sight.High));
        To(_size, ScaleTransform.ScaleXProperty, scale / 1000, now);
        To(_size, ScaleTransform.ScaleYProperty, scale / 1000, now);
        To(_shift, TranslateTransform.XProperty, x, now);
        To(_shift, TranslateTransform.YProperty, reads ? y : y + ActualHeight, now);
    }

    // ---- The manual ----

    private void Lay()
    {
        var w = 1000 * _held.Shape;
        foreach (var (p, left) in new[] { (_left, -w), (_right, 0.0), (_leaf, 0.0) }) { (p.Width, p.Height) = (w, 1000); Canvas.SetLeft(p, left); Canvas.SetTop(p, -500); }
        _leaf.Visibility = Visibility.Hidden;
    }

    /// <summary>Shows the open pages. The leaf between them goes over from one side to the other.</summary>
    private async void Leaf()
    {
        var (from, to, turn) = (_leafShown, _held.Leaf, ++_turn);
        _leafShown = to;
        Want();
        BitmapSource? Of(int n) => _there.GetValueOrDefault(n);
        var (left, right) = (to * 2 - 1, to * 2);
        if (from == to) { (_left.Source, _right.Source) = (Of(left), Of(right)); return; }
        var on = to > from;
        var w = _leaf.Width;
        // The page that lies still on the one side, and on the other what comes to light under the leaf.
        if (on) _right.Source = Of(right); else _left.Source = Of(left);
        void Half(int page, bool atRight, double a, double b, EasingMode how)
        {
            _leaf.Source = Of(page);
            Canvas.SetLeft(_leaf, atRight ? 0 : -w);
            _bend.CenterX = atRight ? 0 : w;
            _leaf.Visibility = Visibility.Visible;
            _bend.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(a, b, TimeSpan.FromMilliseconds(Turning / 2)) { EasingFunction = new SineEase { EasingMode = how } });
        }
        Half(on ? from * 2 : from * 2 - 1, on, 1, 0, EasingMode.EaseIn);
        await Task.Delay(Turning / 2);
        if (turn != _turn || _closed) return;
        Half(on ? left : right, !on, 0, 1, EasingMode.EaseOut);
        await Task.Delay(Turning / 2 + 20);
        if (turn != _turn || _closed) return;
        (_left.Source, _right.Source) = (Of(left), Of(right));
        _leaf.Visibility = Visibility.Hidden;
    }

    /// <summary>Gets the open pages, and those around them. Others are forgotten.</summary>
    private async void Want()
    {
        if (_pages is not { } book) return;
        var (w, h) = Sheets.SizeOf(book.Shape);
        foreach (var n in _there.Keys.Where(n => Math.Abs(n - _held.Leaf * 2) > 8).ToList()) { _there.Remove(n); _asked.Remove(n); }
        foreach (var off in new[] { 0, -1, 1, 2, -2, -3, 3, 4 })
        {
            var n = _held.Leaf * 2 + off;
            if (n < 0 || n >= book.Count || !_asked.Add(n)) continue;
            try
            {
                var page = await book.Page(n, w, h);
                if (_closed) return;
                _there[n] = page;
                if (n == _held.Leaf * 2 - 1 && _leaf.Visibility != Visibility.Visible) _left.Source = page;
                if (n == _held.Leaf * 2 && _leaf.Visibility != Visibility.Visible) _right.Source = page;
            }
            catch (Exception e) when (e is IOException or System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException or NotSupportedException) { _retro.Host.Log($"page {n + 1} of the manual of {_game.Title} can't be read: {e.Message}"); }
        }
    }

    private async void Fetch()
    {
        void Without(string why)
        {
            _held.Without();
            Note(why, true);
            Show();
        }
        if (!_retro.Papers.HasManual(_game)) { Without("There is no manual in this box: no scan of it is known.\nYou can put one of your own beside the game, as a PDF file with the same name."); return; }
        var stop = _fetch = CancellationTokenSource.CreateLinkedTokenSource(_gone.Token);
        try
        {
            var got = _retro.Papers.Manual(_game, part => _retro.Host.Later(() => { if (_pages is null && !stop.IsCancellationRequested) Note($"Getting the manual… {part * 100:0} %"); }), stop.Token);
            if (await Task.WhenAny(got, Task.Delay(350)) != got && !stop.IsCancellationRequested) Note("Getting the manual…");
            var book = await Booklet.Open(await got);
            if (_closed || stop.IsCancellationRequested) return;
            _pages = book;
            var (w, h) = Sheets.SizeOf(book.Shape);
            book.Ahead(w, h);
            _held.Bring(book.Count, book.Shape);
            Note(null);
            Lay();
            Leaf();
            Show();
        }
        catch (OperationCanceledException) { Note(null); }
        catch (Exception e) when (e is IOException or System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            _retro.Host.Log($"the manual of {_game.Title}: {e.Message}");
            if (!_closed) Without(e is IOException ? e.Message : "This manual can't be read.");
        }
    }

    // ---- Words and buttons ----

    private int _notes;
    private async void Note(string? text, bool passes = false)
    {
        if (_closed) return;
        var mine = ++_notes;
        (_note.Text, _noted.Visibility) = (text ?? "", text is null ? Visibility.Hidden : Visibility.Visible);
        if (!passes || text is null) return;
        await Task.Delay(RoomScreen.NoteTime(text));
        if (!_closed && mine == _notes) _noted.Visibility = Visibility.Hidden;
    }

    private string _said = "";
    private void Say()
    {
        var c = Caption.Of(_held, _game.Title, _retro.Papers.HasManual(_game));
        var unit = Math.Max(1, _retro.Host.UiScale);
        if (_said == (_said = $"{c.Key} {unit}")) return;
        var (w, h) = ((int)Math.Ceiling(c.Size.Width * unit), (int)Math.Ceiling(c.Size.Height * unit));
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, Ink.Pixels(c.Draw(unit), w, h), w * 4);
        (_caption.Source, _caption.Width, _caption.Height) = (b, c.Size.Width, c.Size.Height);
    }

    private void Handle(Holding.Did did)
    {
        if (_closed) return;
        switch (did)
        {
            case Holding.Did.Away: _retro.Host.CloseScreen(); return;
            case Holding.Did.Shut: _fetch?.Cancel(); break;
            case Holding.Did.Manual when _held.Pages == 0: Fetch(); break;
            case Holding.Did.Leafed: Leaf(); break;
        }
        if (did != Holding.Did.Nothing) Sounds.Play(Cue.Move);
        Show();
    }

    public override bool OnNav(Nav key) { Handle(_held.Press(key)); return true; }
    public override void Close() { _closed = true; _gone.Cancel(); _pages?.Close(); }
}
