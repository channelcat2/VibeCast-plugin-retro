using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct3D11;

namespace VibeCast.Retro.Room;

/// <summary>
/// The strip to choose a theme from: a picture of each look of the room, and the list as one more. All of them are seen at once, and the ends are
/// next to each other, so that none is more than five presses away. Knows where they are, in units of a page that is 1920 by 1080.
/// </summary>
internal sealed class Themes(int at)
{
    /// <param name="Skin">Null for the list.</param>
    internal sealed record Choice(Skin? Skin)
    {
        public string Id => Skin?.Id ?? GamesScreen.List;
        public string Name => Skin?.Name ?? "List view";
        public string About => Skin?.About ?? "Covers in rows, without the 3D room.";
    }
    public static readonly Choice[] All = [new(null), .. Skin.All.Select(s => new Choice(s))];

    public static int Of(Skin s) => 1 + Array.IndexOf(Skin.All, s);
    /// <summary>The one that the settings say.</summary>
    public static int Of(RetroSettings s) => s.View == GamesScreen.Room ? Of(Skin.Of(s.RoomSkin)) : 0;
    /// <summary>Makes it the one that is used from now on. The list leaves the room as it was, for whoever comes back to it.</summary>
    public static void Keep(RetroSettings s, Choice c)
    {
        s.View = c.Skin is null ? GamesScreen.List : GamesScreen.Room;
        if (c.Skin is { } skin) s.RoomSkin = skin.Id;
        s.Save();
    }

    public int At { get; private set; } = at;
    public Choice Now => All[At];
    public void Go(int by) => At = ((At + by) % All.Length + All.Length) % All.Length;
    public void To(int index) => At = Math.Clamp(index, 0, All.Length - 1);

    // ---- Where they are ----

    public const float Page = 1920, Wide = 140, High = Wide * 9 / 16, Grown = 1.6f, Gap = 11, Apart = 14, Floor = 974, Rim = 5;
    /// <summary>The place of each picture: all stand on one line, and the chosen one pushes the others aside while it grows.</summary>
    /// <param name="near">From 0 to 1 how much each is the chosen one.</param>
    public static Rect[] Places(Func<int, float> near)
    {
        var all = new Rect[All.Length];
        double x = 0;
        for (var i = 0; i < all.Length; i++)
        {
            var big = 1 + (Grown - 1) * near(i);
            all[i] = new(x, Floor - High * big, Wide * big, High * big);
            x += Wide * big + Gap + (i == 0 ? Apart : 0); // The list is something else than the rooms.
        }
        var start = (Page - (x - Gap)) / 2;
        for (var i = 0; i < all.Length; i++) all[i].X += start;
        return all;
    }
    /// <summary>How large the strip is on a screen that is this wide and 1080 high. One that is less wide than usual has all of it too, only smaller.</summary>
    public static double Fit(double wide) => Math.Min(1, wide / Page);
    /// <summary>What lies at a point of a screen that is this wide and 1080 high.</summary>
    public int? On(double x, double y, double wide) => Hit((x - wide / 2) / Fit(wide) + Page / 2, (y - 1080) / Fit(wide) + 1080);
    /// <summary>What lies at a point of the page.</summary>
    public int? Hit(double x, double y)
    {
        var places = Places(i => i == At ? 1 : 0);
        for (var i = 0; i < places.Length; i++) if (Rect.Inflate(places[i], Gap / 2, 8).Contains(x, y)) return i;
        return null;
    }

    // ---- Painting ----

    private static readonly Dictionary<string, BitmapSource> Loaded = [];
    /// <summary>A small picture of it, which came with the plugin.</summary>
    public static BitmapSource Picture(Choice c)
    {
        lock (Loaded)
        {
            if (Loaded.TryGetValue(c.Id, out var there)) return there;
            using var s = typeof(Themes).Assembly.GetManifestResourceStream($"themes.{c.Id}") ?? throw new FileNotFoundException(c.Id);
            var b = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            b.Freeze();
            return Loaded[c.Id] = b;
        }
    }

    // Each has a little room around it on the sheet, so that nothing of the next one comes along.
    private const double Cell = Wide * Grown + 4, CellHigh = High * Grown + 4;
    public static readonly Size SheetSize = new(Cell * All.Length, CellHigh);
    public static System.Numerics.Vector4 OnSheet(int i) => new((float)((i + 2 / Cell) / All.Length), (float)(2 / CellHigh), (float)((i + 1 - 2 / Cell) / All.Length), (float)(1 - 2 / CellHigh));
    /// <summary>All pictures beside each other, as large as the chosen one is seen.</summary>
    public static Visual Sheet(double unit)
    {
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using var d = v.RenderOpen();
        d.PushTransform(new ScaleTransform(unit, unit));
        for (var i = 0; i < All.Length; i++) Paint(d, All[i], new(i * Cell + 2, 2, Cell - 4, CellHigh - 4));
        return v;
    }
    public static void Paint(DrawingContext d, Choice c, Rect to)
    {
        var round = to.Width * 0.045;
        if (c.Skin is null) { Sign(d, to, round); return; }
        d.PushClip(new RectangleGeometry(to, round, round));
        d.DrawImage(Picture(c), to);
        d.Pop();
    }

    private static readonly Brush Slate = Pieces.Slope(Color.FromRgb(0x3A, 0x45, 0x5C), Color.FromRgb(0x1F, 0x26, 0x36), 60), White = Pieces.Solid(Color.FromRgb(0xF4, 0xF5, 0xF7));
    private static readonly Brush[] Boxes = [Pieces.Solid(Color.FromRgb(0xFF, 0xC2, 0x3D)), Pieces.Solid(Color.FromRgb(0x4F, 0xC3, 0xF7)), Pieces.Solid(Color.FromRgb(0xF0, 0x6A, 0x7A))];
    /// <summary>The list has no place to take a picture of. A sign says what it is, also where it is small: a list, and the word for it.</summary>
    private static void Sign(DrawingContext d, Rect to, double round)
    {
        d.DrawRoundedRectangle(Slate, null, to, round, round);
        double u = to.Height / 90, high = 11 * u, left = to.X + (to.Width - 92 * u) / 2;
        for (var i = 0; i < 3; i++)
        {
            var y = to.Y + (11 + 16 * i) * u;
            d.DrawRoundedRectangle(Boxes[i], null, new Rect(left, y, 17 * u, high), 2 * u, 2 * u);
            d.DrawRoundedRectangle(White, null, new Rect(left + 24 * u, y + 2.5 * u, (i == 1 ? 52 : 68) * u, 6 * u), 3 * u, 3 * u);
        }
        var t = Ink.Text("List", 21 * u, White, true);
        d.DrawText(t, new Point(to.X + (to.Width - t.Width) / 2, to.Bottom - 7 * u - t.Height));
    }
}

/// <summary>How the strip moves, for the room and for the list: it comes up from below, and what is chosen grows.</summary>
internal sealed class ThemesMotion
{
    private readonly Spring[] _near = new Spring[Themes.All.Length];
    private int _at = -1;
    private Spring _up;
    private bool _open;

    public float Up => _up.Now;
    public float Near(int i) => _near[i].Now;
    public bool Rests => _up.Rests(_open ? 1 : 0) && (_up.Now == 0 || Enumerable.Range(0, _near.Length).All(i => _near[i].Rests(i == _at ? 1 : 0)));

    /// <summary>Which is chosen. Null takes the strip away.</summary>
    public void Show(int? at)
    {
        if (at is { } a && !_open && _up.Now < 0.05f) for (var i = 0; i < _near.Length; i++) _near[i].Jump(i == a ? 1 : 0);
        (_open, _at) = (at is not null, at ?? _at);
    }
    public void Step(float seconds)
    {
        _up.Step(_open ? 1 : 0, _open ? 0.070f : 0.045f, seconds);
        for (var i = 0; i < _near.Length; i++) _near[i].Step(i == _at ? 1 : 0, 0.040f, seconds);
    }
    /// <summary>Where each is now. While they come, the outer ones are a little later.</summary>
    public Rect[] Places()
    {
        var all = Themes.Places(Near);
        for (var i = 0; i < all.Length; i++) all[i].Y += (1 - _up.Now) * (90 + 22 * Math.Min(6, Math.Abs(i - _at)));
        return all;
    }

    /// <summary>In the room. Belongs to the thread that draws.</summary>
    public void Draw(List<Panel> panels, ID3D11ShaderResourceView? sheet, System.Numerics.Vector3 light, float left, float unit, int width, int height)
    {
        if (_up.Now <= 0.002f || sheet is null) return;
        var seen = Math.Clamp(_up.Now, 0, 1);
        panels.Add(new(null, new(0, -0.70f, 1, 0.30f), 0.92f * seen) { Kind = PanelKind.Veil });
        var fit = (float)Themes.Fit(width / unit);
        (left, unit) = (width / 2f - Themes.Page / 2 * unit * fit, unit * fit);
        var low = height - 1080 * unit;
        var all = Places();
        for (var i = 0; i < all.Length; i++)
        {
            var (r, near) = (all[i], Near(i));
            var m = Browse.Glow + Themes.Rim;
            if (near > 0.01f) panels.Add(new(null, Where(r.X - m, r.Y - m, r.Width + 2 * m, r.Height + 2 * m), near * seen) { Kind = PanelKind.Glass, Tint = new(light, near), Round = 14 });
            panels.Add(new(sheet, Where(r.X, r.Y, r.Width, r.Height), seen) { From = Themes.OnSheet(i), Tint = new(new System.Numerics.Vector3(0.80f + 0.20f * near), 1) });
        }
        System.Numerics.Vector4 Where(double x, double y, double w, double h) =>
            new((float)((left + (x + w / 2) * unit) / width * 2 - 1), (float)(1 - (low + (y + h / 2) * unit) / height * 2), (float)(w * unit / width), (float)(h * unit / height));
    }
}

/// <summary>The same strip over the list, where no room is that could draw it.</summary>
internal sealed class ThemesBar : FrameworkElement
{
    private static readonly Brush Dark = Fade(), Back = Pieces.Solid(Color.FromRgb(0x10, 0x11, 0x15)), Dim = Pieces.Solid(Colors.Black, 0.22);
    private static readonly Color Lamp = Color.FromRgb(0xFF, 0xC2, 0x3D);
    private readonly ThemesMotion _motion = new();
    private readonly Themes _themes;
    private readonly Action _gone;
    private TimeSpan _drawn;
    private bool _runs;

    /// <param name="gone">It was taken away, and nothing of it is seen any more.</param>
    public ThemesBar(Themes themes, Action gone)
    {
        (_themes, _gone, IsHitTestVisible) = (themes, gone, false);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        Loaded += (_, _) => Run(true);
        Unloaded += (_, _) => Run(false);
        InHand.While(this, InvalidateVisual);
        _motion.Show(themes.At);
    }

    public void Show() { _motion.Show(_themes.At); Run(true); }
    public void Leave() { _motion.Show(null); Run(true); }

    private void Run(bool on)
    {
        if (on == _runs) return;
        _runs = on;
        _drawn = default;
        if (on) CompositionTarget.Rendering += Step; else CompositionTarget.Rendering -= Step;
    }
    private void Step(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _drawn) return;
        _motion.Step(_drawn == default ? 1 / 60f : (float)Math.Min(0.05, (now - _drawn).TotalSeconds));
        _drawn = now;
        InvalidateVisual();
        if (!_motion.Rests) return;
        Run(false);
        if (_motion.Up == 0) _gone();
    }

    /// <summary>What is at a place of this element.</summary>
    public int? Hit(Point p) => _themes.On(p.X, p.Y - (ActualHeight - 1080), ActualWidth);

    protected override void OnRender(DrawingContext d)
    {
        var up = Math.Clamp(_motion.Up, 0, 1);
        if (up <= 0) return;
        d.PushOpacity(up);
        d.DrawRectangle(Dark, null, new Rect(-ActualWidth, ActualHeight - 460, 3 * ActualWidth, 460));
        d.PushTransform(new TranslateTransform((ActualWidth - Themes.Page) / 2, ActualHeight - 1080));
        var fit = Themes.Fit(ActualWidth);
        d.PushTransform(new ScaleTransform(fit, fit, Themes.Page / 2, 1080));
        var all = _motion.Places();
        for (var i = 0; i < all.Length; i++)
        {
            var (r, near) = (all[i], _motion.Near(i));
            if (near > 0.01f)
            {
                var pen = new Pen(new SolidColorBrush(Lamp) { Opacity = near }, 3);
                d.DrawRoundedRectangle(Back, pen, Rect.Inflate(r, Themes.Rim, Themes.Rim), 14, 14);
            }
            Themes.Paint(d, Themes.All[i], r);
            if (near < 0.99f) { d.PushOpacity(1 - near); d.DrawRoundedRectangle(Dim, null, r, r.Width * 0.045, r.Width * 0.045); d.Pop(); }
        }
        d.Pop();
        var c = Caption.Of(_themes.Now);
        d.PushTransform(new TranslateTransform((Themes.Page - c.Size.Width) / 2, 1080 - 14 - c.Size.Height));
        d.DrawDrawing(c.Draw(1).Drawing);
        d.Pop();
        d.Pop();
        d.Pop();
    }

    private static LinearGradientBrush Fade()
    {
        var b = new LinearGradientBrush(new GradientStopCollection { new(Color.FromArgb(0, 8, 9, 12), 0), new(Color.FromArgb(0xE8, 8, 9, 12), 0.42), new(Color.FromArgb(0xFA, 8, 9, 12), 1) }, 90);
        b.Freeze();
        return b;
    }
}
