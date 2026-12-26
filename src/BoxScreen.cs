using VibeCast.Core;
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

    /// <summary>Puts it away. Null when this is a page of its own.</summary>
    private readonly Action? _away;
    private readonly Teller? _teller;
    private readonly string? _guide;
    private string Paper => _guide is null ? "manual" : "guide";
    /// <summary>Where it is open, for the next time. Whoever only follows somebody else keeps their own place.</summary>
    private void Keep()
    {
        if (_away is not null || _held.Pages == 0) return;
        var record = _retro.Settings.Of(_game);
        if ((_guide is null ? record.ManualLeaf : record.GuideLeaf) == _held.Leaf) return;
        if (_guide is null) record.ManualLeaf = _held.Leaf; else record.GuideLeaf = _held.Leaf;
        _retro.Settings.Save();
    }
    public Game Game => _game;
    public Wish What => _held.What;

    /// <param name="away">Given when it lies over the list, held as somebody else in the party holds it.</param>
    /// <param name="tells">Those who follow along see it too. Not over a game that runs.</param>
    /// <param name="guide">A guide as a PDF file, which is read in place of the manual.</param>
    public BoxScreen(Retro retro, Game game, Wish what, Action? away = null, bool tells = true, string? guide = null)
    {
        (_away, _guide) = (away, guide);
        if (away is null && tells) _teller = new(retro.Host.Server.Browses);
        (_retro, _game, _kit, _held) = (retro, game, Kit.Of(game), new Holding(what, Kit.Of(game)?.Loose ?? default));
        _grasp = new(() => retro.Pads.Holds(Nav.Forward), () => !_closed && _held.Slid, () => Handle(_held.Let()));
        MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle && _held.Slides) { e.Handled = true; CaptureMouse(); Push(Nav.Forward, Hand.Keyboard); } };
        MouseUp += (_, e) => { if (e.ChangedButton == MouseButton.Middle) { ReleaseMouseCapture(); _grasp.Up(); } };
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
        MouseWheel += (_, e) => { e.Handled = true; if (_held.Reading) OnNav(e.Delta > 0 ? Nav.Left : Nav.Right); else if (e.Delta < 0) OnNav(Nav.PlayPause); else if (_retro.Papers.HasManual(_game)) Handle(_held.Press(Nav.Menu)); };
        if (_kit is { } kit) { Build(kit); Dress(kit); }
        if (what == Wish.Manual) Fetch();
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
        Face(new(x, y, z), new(x, y, -z), new(x, -y, -z), new(x, -y, z), kit.Kind == BoxKind.Case ? null : BoxSide.Other);
        Face(new(-x, y, -z), new(x, y, -z), new(x, y, z), new(-x, y, z), kit.Kind == BoxKind.Case ? null : BoxSide.Top);
        Face(new(-x, -y, z), new(x, -y, z), new(x, -y, -z), new(-x, -y, -z), kit.Kind == BoxKind.Case ? null : BoxSide.Bottom);
        all.Transform = new Transform3DGroup { Children = { new RotateTransform3D(_yaw), new RotateTransform3D(_tilt), _place } };
        _box.Children.Add(new ModelVisual3D { Content = new Model3DGroup { Children = { new AmbientLight(Color.FromRgb(0xA0, 0xA0, 0xA0)), new DirectionalLight(Color.FromRgb(0x60, 0x60, 0x60), new(-0.15, -0.25, -1)), all, Medium(kit, Shells.Of(_game)) } } });
    }

    // ---- What is in it ----

    private readonly AxisAngleRotation3D _spin = new(new(0, 1, 0), 0), _lean = new(new(1, 0, 0), 0);
    private readonly TranslateTransform3D _out = new();
    private readonly DiffuseMaterial _label = new(Ink.Solid(0x8A8A90));

    /// <summary>The same cartridge or disc as in the game room. It is in the box, which slides down off it.</summary>
    private Model3DGroup Medium(Kit kit, Shell shell)
    {
        const int sheet = 2048;
        var ink = new Ink(sheet);
        var all = Parts(kit.Shutters ? Carts.Floppy(ink, true, false) : kit.Media(ink, shell.Form, true), ink, shell, sheet);
        if (kit.Shutters)
        {
            var shutter = Parts(Carts.Shutter(), ink, shell, sheet);
            shutter.Transform = _slide;
            all.Children.Add(shutter);
        }
        all.Transform = new Transform3DGroup { Children = { new RotateTransform3D(_spin), new RotateTransform3D(_yaw), new RotateTransform3D(_lean), _out } };
        return all;
    }

    private readonly TranslateTransform3D _slide = new();

    private Model3DGroup Parts(Mesh mesh, Ink ink, Shell shell, int sheet)
    {
        var all = new Model3DGroup();
        var parts = new Dictionary<Matter, MeshGeometry3D>();
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var m = (Matter)(int)mesh.Vertices[mesh.Indices[i]].Matter;
            if (!parts.TryGetValue(m, out var part)) parts[m] = part = new();
            for (var k = 0; k < 3; k++)
            {
                var v = mesh.Vertices[mesh.Indices[i + k]];
                part.TriangleIndices.Add(part.Positions.Count);
                part.Positions.Add(new(v.At.X, v.At.Y, v.At.Z));
                part.Normals.Add(new(v.Normal.X, v.Normal.Y, v.Normal.Z));
                part.TextureCoordinates.Add(new(v.Uv.X, v.Uv.Y));
            }
        }
        // Writing lies on something, and can be seen through, so it comes last.
        foreach (var (m, part) in parts.OrderBy(p => p.Key switch { Matter.CartClear => 1, Matter.Decal => 2, _ => 0 }))
        {
            // What has a picture is given its corners, or the brush would be laid on as much of it as there is.
            Brush Whole(BitmapSource b) => new ImageBrush(b) { ViewportUnits = BrushMappingMode.Absolute };
            var f = Matters.All[(int)m];
            Material paint = m switch
            {
                Matter.Label => _label,
                Matter.Decal => new DiffuseMaterial(Whole(Frozen(ink.Finish(), sheet))),
                Matter.DiscBack or Matter.DiscSilver => new DiffuseMaterial(Whole(Frozen(Rainbow(f.Colour), 256))),
                Matter.CartWhite => new DiffuseMaterial(Ink.Solid(0xC9CAC6)),
                Matter.CartSilver => new DiffuseMaterial(Ink.Solid(0x9A9CA2)),
                Matter.Cart or Matter.CartGloss => new DiffuseMaterial(Ink.Solid(shell.Colour)),
                Matter.CartClear => new DiffuseMaterial(Ink.Solid(shell.Colour, 0.55)),
                _ => new DiffuseMaterial(Ink.Solid(f.Colour)),
            };
            if (m != Matter.Decal && f.Rough < 0.6f)
            {
                var shine = (byte)(255 * (f.Metal > 0.5f ? 0.45 : 0.16));
                paint = new MaterialGroup { Children = { paint, new SpecularMaterial(new SolidColorBrush(Color.FromRgb(shine, shine, shine)), 8 / Math.Max(0.1, f.Rough)) } };
            }
            part.Freeze();
            all.Children.Add(new GeometryModel3D(part, paint));
        }
        return all;
    }

    private static BitmapSource Frozen(byte[] pixels, int size)
    {
        var b = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, pixels, size * 4);
        b.Freeze();
        return b;
    }

    /// <summary>The colours on the side of a disc that is read, in rays from its middle.</summary>
    private static byte[] Rainbow(uint colour)
    {
        const int n = 256;
        var all = new byte[n * n * 4];
        for (var i = 0; i < n * n; i++)
        {
            var (x, y) = (i % n - n / 2 + 0.5, i / n - n / 2 + 0.5);
            var turn = Math.Atan2(y, x) / Math.PI;
            var ray = Math.Pow(Math.Abs(Math.Cos(turn * Math.PI - 0.9)), 6);
            for (var c = 0; c < 3; c++)
            {
                var hue = Math.Clamp(1.35 - Math.Abs((turn * 5 + c / 3.0 + 10) % 1 * 2 - 1) * 2.1, 0, 1);
                all[i * 4 + 2 - c] = (byte)Math.Min(255, (colour >> (16 - c * 8) & 255) + hue * ray * 110);
            }
            all[i * 4 + 3] = 255;
        }
        return all;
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
            void Stick()
            {
                const int size = 1024;
                var b = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
                b.Render(Stickers.Large(Try(Task.Run(() => _retro.Art.Scan(_game))), Cover, _game, kit, size, size));
                b.Freeze();
                _retro.Host.Later(() =>
                {
                    if (_closed) return;
                    var brush = new ImageBrush(b) { ViewportUnits = BrushMappingMode.Absolute };
                    RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
                    _label.Brush = brush;
                });
            }
            try
            {
                if (_held.Direct) Stick();
                // The cover is there already, and the sharper scan follows.
                Put(BoxSide.Front, Cover() is { } c ? Sheets.Whole(c, w, h, kit.Printed.X / kit.Printed.Y) : Sheets.PaintBack(_game, kit, w, h, null, Pictures.Plain(_game.Crc), false, ""));
                foreach (var side in new[] { BoxSide.Front, BoxSide.Spine, BoxSide.Back, BoxSide.Other, BoxSide.Top, BoxSide.Bottom }.Where(_sides.ContainsKey))
                {
                    if (_closed) return;
                    BitmapSource? scan = null;
                    var away = false;
                    try { scan = Task.Run(() => _retro.Art.Held(_game, side)).GetAwaiter().GetResult(); } catch (IOException) { away = true; }
                    // The other narrow side is the same as the spine until its own is here, and as long as nobody scanned it.
                    if (side > BoxSide.Spine && scan is null) continue;
                    if (side is BoxSide.Top or BoxSide.Bottom) { Put(side, Sheets.Whole(scan!, w, h, kit.Box.X / kit.Box.Z)); continue; }
                    if (Sheets.Face(side == BoxSide.Other ? BoxSide.Spine : side, scan, away, _game, kit, Cover, () => Try(Task.Run(() => _retro.Art.Scene(_game))), w, h) is { } v) { Put(side, v); if (side == BoxSide.Spine && _sides.ContainsKey(BoxSide.Other)) Put(BoxSide.Other, v); }
                    // One of the first things that can be asked for.
                    if (side == BoxSide.Front && !_held.Direct) Stick();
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

    /// <summary>Held as the one does who is followed.</summary>
    public void Lead(HeldThere to)
    {
        _caption.Visibility = Visibility.Hidden; // Nobody can press anything while following.
        _sees = to;
        if (_lacks)
        {
            if (to.Reading) to = to with { Reading = false, Near = false, X = 0, Y = 0 };
            else { _lacks = false; Note(null); }
        }
        var did = _held.Follow(to);
        if (did != Holding.Did.Nothing) Handle(did);
    }
    private HeldThere? _sees;
    private bool _lacks;

    private Browsing Told(HeldThere? held) => new(PartyItem.Game)
    {
        Place = HeldThere.Place(_game.Console.Id, held), Item = _game.Id, Title = _game.Title, Detail = _game.Console.Name, Picture = Papers.Cover(_game),
    };

    private void Show(bool now = false)
    {
        Say();
        _teller?.Say(Told(HeldThere.Of(_held)));
        if (ActualHeight <= 0) return;
        var (h, aspect) = (_held.Now, _held.Aspect = ActualWidth / ActualHeight);
        var reads = h is { Reading: true, Pages: > 0 };
        if (_kit is { } kit)
        {
            var s = Sight.Of(kit.Box.X, kit.Box.Y, kit.Box.X, aspect, Sight.Air);
            var near = h.Near && !h.Reading && !h.Loose;
            var far = near ? s.Near : s.Far;
            _eye.FieldOfView = 2 * Math.Atan(Sight.Lens * aspect) * 180 / Math.PI;
            To(_yaw, AxisAngleRotation3D.AngleProperty, World.YawOf(h.Quarter), now);
            To(_tilt, AxisAngleRotation3D.AngleProperty, h.Loose ? 0 : h.Tilt * 38, now);
            To(_place, TranslateTransform3D.OffsetZProperty, -far - kit.Box.Z / 2, now);
            var side = (h.Quarter & 1) == 0 ? 1 : 0;
            To(_place, TranslateTransform3D.OffsetXProperty, near ? -h.X * side * Math.Max(0, kit.Box.X / 2 - Sight.Lens * far * aspect * Sight.Wide) : 0, now);
            // Under the manual, or what was in it, there is nothing to see of it.
            To(_place, TranslateTransform3D.OffsetYProperty, reads || h.Loose ? -4 * Sight.Lens * far : Sight.Lens * far * Sight.Middle - (near ? h.Y * Math.Max(0, kit.Box.Y / 2 - Sight.Lens * far * Sight.High) : 0), now);
            Hold(kit, h, aspect, far, reads, now);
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

    /// <param name="box">How far away its box is.</param>
    private void Hold(Kit kit, Hands h, double aspect, double box, bool reads, bool now)
    {
        To(_spin, AxisAngleRotation3D.AngleProperty, World.YawOf(h.Spin), now);
        To(_slide, TranslateTransform3D.OffsetXProperty, h.Slid ? Carts.Slides : 0, now);
        // In its box it is turned as that is.
        To(_lean, AxisAngleRotation3D.AngleProperty, h.Tilt * 38, now);
        if (!h.Loose)
        {
            To(_out, TranslateTransform3D.OffsetXProperty, _place.OffsetX, now);
            To(_out, TranslateTransform3D.OffsetYProperty, reads ? -4 * Sight.Lens * box : Sight.Lens * box * Sight.Middle, now);
            To(_out, TranslateTransform3D.OffsetZProperty, -box - kit.Box.Z / 2, now);
            return;
        }
        var s = Sight.Of(kit.MediaSize.X, kit.MediaSize.Y, kit.MediaSize.X, aspect, World.Airy);
        var far = h.Near ? s.Near : s.Far;
        var wide = (h.Spin & 1) == 0 ? 1 : 0;
        To(_out, TranslateTransform3D.OffsetZProperty, -far - kit.MediaSize.Z / 2, now);
        To(_out, TranslateTransform3D.OffsetXProperty, h.Near ? -h.X * wide * Math.Max(0, kit.MediaSize.X / 2 - Sight.Lens * far * aspect * Sight.Wide) : 0, now);
        To(_out, TranslateTransform3D.OffsetYProperty, Sight.Lens * far * Sight.Middle - (h.Near ? h.Y * Math.Max(0, kit.MediaSize.Y / 2 - Sight.Lens * far * Sight.High) : 0), now);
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
            if (_away is not null) (_lacks, why) = (true, _retro.Papers.HasManual(_game) ? why : "The host is reading the manual.\nIt isn't available on this PC.");
            Note(why, _away is null);
            Show();
        }
        if (_guide is null && !_retro.Papers.HasManual(_game)) { Without("No manual is available for this game.\nTo add one, put a PDF with the same name next to the game file."); return; }
        var stop = _fetch = CancellationTokenSource.CreateLinkedTokenSource(_gone.Token);
        try
        {
            var got = _guide is not null ? Task.FromResult(_guide) : _retro.Papers.Manual(_game, part => _retro.Host.Later(() => { if (_pages is null && !stop.IsCancellationRequested) Note($"Loading manual… {part * 100:0} %"); }), stop.Token);
            if (await Task.WhenAny(got, Task.Delay(350)) != got && !stop.IsCancellationRequested) Note($"Loading {Paper}…");
            var book = await Booklet.Open(await got);
            if (_closed || stop.IsCancellationRequested) return;
            _pages = book;
            var (w, h) = Sheets.SizeOf(book.Shape);
            book.Ahead(w, h);
            var record = _retro.Settings.Of(_game);
            _held.Bring(book.Count, book.Shape, _away is not null ? 0 : (_guide is null ? record.ManualLeaf : record.GuideLeaf) ?? 0);
            if (_away is not null && _sees is { Reading: true } at) _held.Follow(at);
            Note(null);
            Lay();
            _leafShown = _held.Leaf; // It opens there at once.
            Leaf();
            Show();
        }
        catch (OperationCanceledException) { Note(null); }
        catch (Exception e) when (e is IOException or System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            _retro.Host.Log($"the manual of {_game.Title}: {e.Message}");
            if (!_closed) Without(e is IOException ? e.Message : $"Couldn't open this {Paper}.");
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
        var c = Caption.Of(_held, _game.Title, _retro.Papers.HasManual(_game), _kit?.Medium);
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
            case Holding.Did.Away: if (_away is { } away) away(); else _retro.Host.CloseScreen(); return;
            case Holding.Did.Taken: _fetch?.Cancel(); To(_spin, AxisAngleRotation3D.AngleProperty, 0, true); break;
            case Holding.Did.Shut: _fetch?.Cancel(); break;
            case Holding.Did.Manual when _held.Pages == 0: Fetch(); break;
            case Holding.Did.Leafed: Leaf(); Keep(); break;
        }
        if (did != Holding.Did.Nothing) Sounds.Play(Cue.Move);
        Show();
    }

    public override bool OnNav(Nav key)
    {
        _caption.Visibility = Visibility.Visible;
        if (_kit is null && key is (Nav.PlayPause or Nav.Play or Nav.Forward)) return true;
        Push(key);
        return true;
    }
    private void Push(Nav key, Hand? by = null)
    {
        var did = _held.Press(key);
        if (key == Nav.Forward && _held.Slid) _grasp.Down(by);
        Handle(did);
    }
    private readonly Grasp _grasp;
    public override bool OnKey(Key key, bool down, bool repeat)
    {
        if (key != Key.Tab || !_held.Slides || down && Keyboard.Modifiers != ModifierKeys.None) return false;
        if (!down) _grasp.Up(); else if (!repeat) OnNav(Nav.Forward);
        return true;
    }
    public override void Close() { _closed = true; _teller?.End(Told(null)); _gone.Cancel(); _pages?.Close(); }
}
