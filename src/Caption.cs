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
    public static Caption Of(Holding h, string title, bool manual)
    {
        List<(Nav Does, string? Key, string Says)> all = [];
        var mouse = InHand.With == Hand.Mouse;
        void Add(Nav does, string? key, string says) { if (key is not null) all.Add((does, key, says)); }
        var (sides, middle, back) = (mouse ? "Click the sides" : "\u2190  \u2192", mouse ? "Click the middle" : InHand.Name(Nav.Select), mouse ? "Right-click" : InHand.Name(Nav.Back));
        if (h.Reading && h.Pages == 0) title = "";
        else if (h.Reading)
        {
            title = h.Said;
            if (h.Near && !mouse) Add(Nav.Down, "\u2191  \u2193", "Read on"); else Add(Nav.Right, sides, "Turn the page");
            Add(Nav.Select, middle, h.Near ? "Whole page" : "Zoom in");
        }
        else
        {
            if (h.Near && !mouse) Add(Nav.Down, "\u2190 \u2191 \u2193 \u2192", "Look around"); else Add(Nav.Right, sides, "Turn it");
            Add(Nav.Select, middle, h.Near ? "Zoom out" : "Zoom in");
            if (manual) { var key = InHand.Name(Nav.PlayPause) is null || mouse ? Nav.Menu : Nav.PlayPause; Add(key, mouse ? "Wheel" : InHand.Name(key), "Manual"); }
        }
        Add(Nav.Back, back, h.Near ? "Zoom out" : h.Reading ? h.Alone ? "Close it" : "To the box" : "Put it back");
        // Twice the same would only take room.
        if (h.Near) all.RemoveAll(k => k.Does == Nav.Back);
        return Made(title, all);
    }

    /// <summary>Before the button of a console is pressed.</summary>
    /// <param name="reset">It has one for that. Otherwise its switch does it.</param>
    public static Caption Of(bool reset)
    {
        var mouse = InHand.With == Hand.Mouse;
        List<(Nav Does, string? Key, string Says)> all = [(Nav.Select, mouse ? "Click" : InHand.Name(Nav.Select), reset ? "Press Reset" : "Turn it off and on"), (Nav.Back, mouse ? "Right-click" : InHand.Name(Nav.Back), "Leave it")];
        return Made("", [.. all.Where(k => k.Key is not null)]);
    }

    /// <summary>While all looks of the game room go by, one after the other.</summary>
    /// <param name="list">What is pressed for the plain list.</param>
    public static Caption Of(Skin s, string? list)
    {
        var mouse = InHand.With == Hand.Mouse;
        List<(Nav Does, string? Key, string Says)> all = [(Nav.Right, mouse ? "Click the sides" : "\u2190  \u2192", $"{Array.IndexOf(Skin.All, s) + 1} of {Skin.All.Length}"), (Nav.Select, mouse ? "Click the middle" : InHand.Name(Nav.Select), "Keep it"),
            (Nav.PlayPause, mouse ? null : list, "Plain list"), (Nav.Back, mouse ? "Right-click" : InHand.Name(Nav.Back), "As it was")];
        return Made(s.Name, [.. all.Where(k => k.Key is not null)]);
    }

    /// <summary>The button at the game somebody is at in the game room. A click on it does the same.</summary>
    public static Caption Look(string? key) => Made("", [(Nav.Forward, key, "Look at the box")], 0.82);

    private static Caption Made(string title, List<(Nav Does, string? Key, string Says)> all, double scale = 1)
    {
        PadStyle? pad = InHand.With == Hand.Controller ? InHand.Pad : null;
        var wide = 34.0 + (title == "" ? 0 : Title(title).Width + 40) + all.Sum(k => KeyWide(k, pad) + Says(k.Says).Width + 12 + 34);
        return new($"{title}|{pad}|{string.Join('|', all)}", new(Math.Ceiling(wide * scale), Math.Ceiling(High * scale)), unit => Paint(unit * scale, title, pad, all, wide));
    }

    private static FormattedText Title(string s) { var t = Ink.Text(s, 25, Bright, true); (t.MaxTextWidth, t.MaxLineCount, t.Trimming) = (640, 1, TextTrimming.CharacterEllipsis); return t; }
    private static FormattedText Says(string s) => Ink.Text(s, 23, Bright);
    private static FormattedText KeyText(string s) => Ink.Text(s, 20, Bright, true);
    private static bool Drawn(Nav does, PadStyle? pad) => pad is not null && does is Nav.Select or Nav.Back or Nav.PlayPause or Nav.Menu or Nav.Forward;
    private static double KeyWide((Nav Does, string? Key, string) k, PadStyle? pad) => k.Key is null ? -12 : Drawn(k.Does, pad) ? 42 : KeyText(k.Key).Width + 26;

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
            if (k.Key is null) { } // There is only something to click.
            else if (Drawn(k.Does, pad)) d.DrawImage(Pieces.Button(pad!.Value, k.Does switch { Nav.Select => PadButton.South, Nav.PlayPause => PadButton.West, Nav.Back => PadButton.East, Nav.Forward => PadButton.RightTrigger, _ => PadButton.North }, 42, unit), new Rect(x, (High - 42) / 2, 42, 42));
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
