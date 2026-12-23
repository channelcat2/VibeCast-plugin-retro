using System.Windows;
using System.Windows.Media;
using VibeCast.Core;
using VibeCast.Retro.Room;

namespace VibeCast.Retro;

/// <summary>The line below what is held in the hand: which page it is, and which button does what. Drawn, so that the game room can show it too.</summary>
internal sealed record Caption(string Key, Size Size, Func<double, DrawingVisual> Draw)
{
    private const double High = 68;
    private static readonly Brush Bright = Pieces.Solid(Color.FromRgb(0xF4, 0xF5, 0xF7)), Back = Pieces.Solid(Color.FromRgb(0x10, 0x11, 0x15), 0.94);

    /// <param name="manual">There is one to be taken out.</param>
    /// <param name="medium">What the game is on, such as "disc". Null when it isn't in the box.</param>
    public static Caption Of(Holding h, string title, bool manual, string? medium = null)
    {
        List<(Nav Does, string? Key, string Says)> all = [];
        var mouse = InHand.With == Hand.Mouse;
        void Add(Nav does, string? key, string says) { if (key is not null) all.Add((does, key, says)); }
        var (sides, middle, back) = (mouse ? "Click the sides" : "\u2190  \u2192", mouse ? "Click the middle" : InHand.Name(Nav.Select), mouse ? "Right-click" : InHand.Name(Nav.Back));
        var swap = mouse ? "Wheel \u2193" : InHand.With == Hand.Keyboard ? "F4" : InHand.Name(Nav.PlayPause);
        var game = medium is null ? "" : char.ToUpperInvariant(medium[0]) + medium[1..];
        if (h.Reading && h.Pages == 0) title = !h.Slow ? "" : h.Got > 0 ? $"Loading manual\u2026 {h.Got * 100:0} %" : "Loading manual\u2026";
        else if (h.Reading)
        {
            title = h.Said;
            if (h.Near && !mouse) Add(Nav.Down, "\u2191  \u2193", "Next page"); else Add(Nav.Right, sides, "Turn the page");
            Add(Nav.Select, middle, h.Near ? "Whole page" : "Zoom in");
        }
        else
        {
            if (h.Near && !mouse) Add(Nav.Down, "\u2190 \u2191 \u2193 \u2192", "Move"); else Add(Nav.Right, sides, "Rotate");
            Add(Nav.Select, middle, h.Near ? "Zoom out" : "Zoom in");
            if (h.Loose) Add(Nav.PlayPause, swap, "Box");
            else if (medium is not null) Add(Nav.PlayPause, swap, game);
            var lid = mouse ? "Middle-click" : InHand.With == Hand.Keyboard ? "Tab" : GamesScreen.ThemeKey;
            if (h.Opens && !h.Loose) Add(Nav.Forward, lid, h.Open ? "Close" : "Open");
            if (h.Slides) Add(Nav.Forward, lid, "Hold to open");
            if (manual) Add(Nav.Menu, mouse ? "Wheel \u2191" : InHand.Name(Nav.Menu), "Manual");
        }
        // The wheel turns its pages.
        if (h.Reading && !h.Alone && !mouse && medium is not null) Add(Nav.PlayPause, swap, game);
        Add(Nav.Back, back, h.Near ? "Zoom out" : h.Reading ? h.Alone ? "Close" : "Back to box" : h.Loose && !h.Direct ? "Back to box" : "Put back");
        // The two would say the same.
        if (h.Loose && !h.Direct) all.RemoveAll(k => k.Does == Nav.PlayPause);
        // Twice the same would only take room.
        if (h.Near) all.RemoveAll(k => k.Does == Nav.Back);
        return Made(title, all);
    }

    /// <summary>Before the button of a console is pressed.</summary>
    /// <param name="reset">It has one for that. Otherwise its switch does it.</param>
    public static Caption Of(bool reset)
    {
        var mouse = InHand.With == Hand.Mouse;
        List<(Nav Does, string? Key, string Says)> all = [(Nav.Select, mouse ? "Click" : InHand.Name(Nav.Select), reset ? "Press Reset" : "Turn off and on"), (Nav.Back, mouse ? "Right-click" : InHand.Name(Nav.Back), "Cancel")];
        return Made("", [.. all.Where(k => k.Key is not null)]);
    }

    /// <summary>Below the strip of themes.</summary>
    public static Caption Of(Themes.Choice c)
    {
        var mouse = InHand.With == Hand.Mouse;
        List<(Nav Does, string? Key, string Says)> all = [(Nav.Right, mouse ? "Click" : "\u2190  \u2192", "Browse"), (Nav.Select, mouse ? "Click again" : InHand.Name(Nav.Select), "Select"),
            (Nav.Back, mouse ? "Right-click" : InHand.Name(Nav.Back), "Cancel")];
        return Made(c.Name, [.. all.Where(k => k.Key is not null)]);
    }

    private static Caption Made(string title, List<(Nav Does, string? Key, string Says)> all)
    {
        PadStyle? pad = InHand.With == Hand.Controller ? InHand.Pad : null;
        var wide = 34.0 + (title == "" ? 0 : Title(title).Width + 40) + all.Sum(k => KeyWide(k, pad) + Says(k.Says).Width + 12 + 34);
        return new($"{title}|{pad}|{string.Join('|', all)}", new(Math.Ceiling(wide), High), unit => Paint(unit, title, pad, all, wide));
    }

    private static FormattedText Title(string s) { var t = Ink.Text(s, 25, Bright, true); (t.MaxTextWidth, t.MaxLineCount, t.Trimming) = (640, 1, TextTrimming.CharacterEllipsis); return t; }
    private static FormattedText Says(string s) => Ink.Text(s, 23, Bright);
    private static FormattedText KeyText(string s) => Ink.Text(s, 20, Bright, true);
    private static bool Drawn(Nav does, PadStyle? pad) => pad is not null && does is Nav.Select or Nav.Back or Nav.PlayPause or Nav.Menu or Nav.Forward;
    private static (ImageSource Picture, double Wide) Glyph(Nav does, PadStyle pad, double unit) => Pieces.Button(pad, does switch { Nav.Select => PadButton.South, Nav.PlayPause => PadButton.West, Nav.Back => PadButton.East, Nav.Forward => PadButton.RightTrigger, _ => PadButton.North }, 42, unit);
    private static double KeyWide((Nav Does, string? Key, string) k, PadStyle? pad) => Drawn(k.Does, pad) ? Glyph(k.Does, pad!.Value, 1).Wide : KeyText(k.Key!).Width + 26;

    private static DrawingVisual Paint(double unit, string title, PadStyle? pad, List<(Nav Does, string? Key, string Says)> all, double wide)
    {
        var v = new DrawingVisual();
        using var d = v.RenderOpen();
        d.PushTransform(new ScaleTransform(unit, unit));
        d.DrawRoundedRectangle(Back, null, new Rect(0, 0, wide, High), High / 2, High / 2);
        var x = 34.0;
        if (title != "") { var t = Title(title); d.DrawText(t, new Point(x, (High - t.Height) / 2)); x += t.Width + 40; }
        foreach (var k in all)
        {
            var w = KeyWide(k, pad);
            if (Drawn(k.Does, pad)) d.DrawImage(Glyph(k.Does, pad!.Value, unit).Picture, new Rect(x, (High - 42) / 2, w, 42));
            else
            {
                d.DrawRoundedRectangle(null, new Pen(Pieces.Solid(Colors.White, 0.6), 1.5), new Rect(x, 15, w, High - 30), 10, 10);
                var t = KeyText(k.Key!);
                d.DrawText(t, new Point(x + 13, (High - t.Height) / 2));
            }
            var s = Says(k.Says);
            d.DrawText(s, new Point(x += w + 12, (High - s.Height) / 2));
            x += s.Width + 34;
        }
        return v;
    }
}
