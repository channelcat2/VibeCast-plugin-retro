using System.Numerics;
using System.Windows;
using System.Windows.Media;
using VibeCast.Core;
using Vortice.Direct3D11;

namespace VibeCast.Retro.Room;

/// <summary>
/// The row of all consoles at the top, which is there for as long as somebody is at the shelf: which ones there are, which one this is, and the
/// button that opens the bar with their names (<see cref="Browse"/>). A click on one goes there. In units of a page that is 1920 by 1080.
/// </summary>
internal sealed class Dock
{
    public const float Top = 22, High = 56, NameTop = Top + High + 5, NameHigh = 32, NameWide = 520, Widest = 54, Grown = 1.28f;
    private const float Side = 16, Apart = 11, Word = 21, Glyph = 38;
    private const string Says = "Consoles";

    private readonly PadStyle? _pad;
    private readonly string? _key;
    private readonly float _glyph;
    public Browse.Line Line { get; }
    /// <summary>Where the consoles begin within it, how much room each has, and how wide all of it is.</summary>
    public float Head { get; }
    public float Cell { get; }
    public float Wide { get; }
    public float Left => (Browse.Page - Wide) / 2;
    public Size Size => new(Wide, High);
    /// <summary>What is seen on it. The consoles themselves are on a sheet of their own.</summary>
    public string Key => $"{_pad} {_key} {Wide}";

    /// <param name="pad">The controller that is used, for a picture of its button.</param>
    /// <param name="key">What the button is called on anything else. Null for a mouse, which clicks.</param>
    public Dock(Browse.Line line, PadStyle? pad, string? key)
    {
        (Line, _pad, _key) = (line, pad, key);
        // Buttons with a name on them are at most this wide on all controllers. They are only drawn on the thread that paints.
        _glyph = pad is not null ? Glyph * 1.45f : key is not null ? (float)Math.Ceiling(Ink.Text(key, 18, Bright, true).Width) + 24 : 0;
        Head = Side + (_glyph > 0 ? _glyph + Apart : 0) + (float)Math.Ceiling(Ink.Text(Says, Word, Bright, true).Width) + Side;
        Cell = Math.Min(Widest, (Browse.Page - 2 * Browse.Edge - Head - Side / 2) / line.All.Count);
        Wide = Head + Cell * line.All.Count + Side / 2;
    }

    /// <summary>What lies at a point of the page: a console, or -1 for the words before them.</summary>
    public int? At(double x, double y)
    {
        if (y < Top || y >= Top + High || x < Left || x >= Left + Wide) return null;
        return x < Left + Head ? -1 : Math.Min(Line.All.Count - 1, (int)((x - Left - Head) / Cell));
    }

    private static readonly Brush Bright = Pieces.Solid(Color.FromRgb(0xF4, 0xF5, 0xF7)), Ground = Pieces.Solid(Color.FromRgb(0x0A, 0x0B, 0x10), 0.92);

    public Visual Paint(double unit) => Browse.Draw(unit, d =>
    {
        d.DrawRoundedRectangle(Ground, new Pen(Pieces.Solid(Colors.White, 0.16), 1.5), new Rect(1, 1, Wide - 2, High - 2), High / 2 - 1, High / 2 - 1);
        var x = (double)Side;
        if (_pad is { } style)
        {
            var (picture, wide) = Pieces.Button(style, PadButton.LeftTrigger, Glyph, unit);
            var fit = Math.Min(1, _glyph / wide);
            d.DrawImage(picture, new Rect(x + (_glyph - wide * fit) / 2, (High - Glyph * fit) / 2, wide * fit, Glyph * fit));
        }
        else if (_key is not null)
        {
            var k = Ink.Text(_key, 18, Bright, true);
            d.DrawRoundedRectangle(null, new Pen(Pieces.Solid(Colors.White, 0.6), 1.5), new Rect(x, 11, _glyph, High - 22), 9, 9);
            d.DrawText(k, new Point(x + 12, (High - k.Height) / 2));
        }
        if (_glyph > 0) x += _glyph + Apart;
        var t = Ink.Text(Says, Word, Bright, true);
        d.DrawText(t, new Point(x, (High - t.Height) / 2));
    });

    // Each has as much room on the sheet as the largest place, so that the sheet stays the same for every number of them.
    public Size IconsSize => new(Line.All.Count * Widest * Grown, High * Grown);
    public Visual Icons(double unit)
    {
        var v = Browse.Draw(unit * Grown, d =>
        {
            for (var i = 0; i < Line.All.Count; i++)
                if (Line.All[i].Badge is { } b)
                {
                    var fit = Math.Min((Widest - 8) / b.Wide, 34 / b.High);
                    var (w, h) = (b.Wide * fit, b.High * fit);
                    d.DrawImage(b.Picture, new Rect((i + 0.5) * Widest - w / 2, (High - h) / 2, w, h));
                }
        });
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        return v;
    }

    /// <summary>The name of the console, below its picture.</summary>
    public static Visual Name(string name, double unit) => Browse.Draw(unit, d =>
    {
        // On a ground of its own, for some walls are as bright as the words.
        var t = Ink.Text(name, 19, Bright, true);
        var wide = t.Width + 28;
        d.DrawRoundedRectangle(Ground, null, new Rect((NameWide - wide) / 2, 0, wide, NameHigh), NameHigh / 2, NameHigh / 2);
        d.DrawText(t, new Point((NameWide - t.Width) / 2, (NameHigh - t.Height) / 2 - 0.5));
    });
}

/// <summary>How that row moves: the light glides to the console, and that one grows. Belongs to the thread that draws.</summary>
internal sealed class DockMotion
{
    internal readonly record struct Sheet(ID3D11ShaderResourceView? View, float Seen);

    private Dock? _dock;
    private int _at;
    private Spring _mark;
    private Spring[] _near = [];

    public bool Rests => _dock is null || _mark.Rests(_at) && _near.Select((n, i) => n.Rests(i == _at ? 1 : 0)).All(r => r);

    public void Show(Dock dock, int at)
    {
        var fresh = _near.Length != dock.Line.All.Count;
        (_dock, _at) = (dock, at);
        if (!fresh) return;
        _mark.Jump(at);
        _near = new Spring[dock.Line.All.Count];
        _near[at].Jump(1);
    }

    public void Step(float seconds)
    {
        _mark.Step(_at, 0.050f, seconds);
        for (var i = 0; i < _near.Length; i++) _near[i].Step(i == _at ? 1 : 0, 0.050f, seconds);
    }

    /// <param name="middle">The middle of the page, and <paramref name="unit"/> how many points a unit of it has.</param>
    public void Draw(List<Panel> panels, Sheet pill, Sheet icons, Sheet name, Vector3 light, float seen, float middle, float unit, int width, int height)
    {
        if (_dock is not { } dock || pill.View is null || icons.View is null) return;
        var much = Ease.Soft(pill.Seen) * seen;
        if (much <= 0) return;
        var (n, first) = (dock.Line.All.Count, dock.Left + dock.Head);
        panels.Add(new(pill.View, Where(dock.Left, Dock.Top, dock.Wide, Dock.High, true), much));
        var m = Browse.Glow;
        panels.Add(new(null, Where(first + _mark.Now * dock.Cell - m, Dock.Top + 4 - m, dock.Cell + 2 * m, Dock.High - 8 + 2 * m), much) { Kind = PanelKind.Glass, Tint = new(light, 0.8f), Round = 15 });
        for (var i = 0; i < n; i++)
        {
            var near = _near[i].Now;
            var big = dock.Cell / Dock.Widest * Ease.Mix(1, Dock.Grown, near);
            var (w, h) = (Dock.Widest * big, Dock.High * big);
            panels.Add(new(icons.View, Where(first + (i + 0.5f) * dock.Cell - w / 2, Dock.Top + (Dock.High - h) / 2, w, h), much * Ease.Mix(0.72f, 1, near)) { From = new((float)i / n, 0, (i + 1f) / n, 1) });
        }
        if (name.View is null) return;
        var under = Math.Clamp(first + (_mark.Now + 0.5f) * dock.Cell, Browse.Edge + 100, Browse.Page - Browse.Edge - 100);
        panels.Add(new(name.View, Where(under - Dock.NameWide / 2, Dock.NameTop, Dock.NameWide, Dock.NameHigh, _mark.Rests(_at)), much * Ease.Soft(name.Seen)));

        Vector4 Where(float x, float y, float w, float h, bool exact = false)
        {
            var (px, py, pw, ph) = (middle + (x - Browse.Page / 2) * unit, y * unit, w * unit, h * unit);
            if (exact) (px, py) = (MathF.Round(px), MathF.Round(py));
            return new((px + pw / 2) / width * 2 - 1, 1 - (py + ph / 2) / height * 2, pw / width, ph / height);
        }
    }
}
