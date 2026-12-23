using System.Numerics;
using Vortice.Direct3D11;

namespace VibeCast.Retro.Room;

/// <summary>
/// How the bar above the shelves moves: it comes down console after console, the light behind the choice glides, and what is chosen grows. Everything
/// is in units of a page that is 1080 high. <see cref="Browse"/> knows what is in it. Belongs to the thread that draws.
/// </summary>
internal sealed class Bar
{
    /// <summary>A painted sheet, and what is written on it.</summary>
    internal readonly record struct Sheet(ID3D11ShaderResourceView? View, string? Shown);

    /// <summary>One line of choices on its way.</summary>
    private sealed class Rail
    {
        /// <summary>What is asked for, and what is seen: another one until its words are painted.</summary>
        public Browse.Line? Next, Now;
        public int At;
        public bool On;
        public float Start, Begins, Much, Fresh;
        public Spring Line, Mark, Wide, Lit;
        public Spring[] Near = [];

        public bool Rests => Now is not { } l || Fresh >= 1 && l.Key == Next?.Key && Line.Rests(Start) && Mark.Rests(l.All[At].X) && Wide.Rests(l.All[At].Wide) && Lit.Rests(On ? 1 : 0) && Near.Select((n, i) => n.Rests(i == At ? 1 : 0)).All(r => r);
        public void Jump()
        {
            Line.Jump(Start); Mark.Jump(Now!.All[At].X); Wide.Jump(Now.All[At].Wide); Lit.Jump(On ? 1 : 0);
            Near = new Spring[Now.All.Count];
            Near[At].Jump(1);
        }
        public void Step(float seconds)
        {
            if (Now is not { } l) return;
            Fresh = Math.Min(1, Fresh + seconds * 7);
            Line.Step(Start, 0.060f, seconds);
            Mark.Step(l.All[At].X, 0.032f, seconds);
            Wide.Step(l.All[At].Wide, 0.032f, seconds);
            Lit.Step(On ? 1 : 0, 0.040f, seconds);
            for (var i = 0; i < Near.Length; i++) Near[i].Step(i == At ? 1 : 0, 0.045f, seconds);
        }
    }

    private readonly Rail _tabs = new(), _letters = new();
    private bool _open;
    /// <summary>How far it has come down from above.</summary>
    private float _drop;
    /// <summary>The colour of what is chosen. It changes with the look of the room.</summary>
    private Vector3 _light;

    public bool Rests => _drop is 0 or 1 && (_drop == 0 || _tabs.Rests && _letters.Rests);
    public bool Seen => _drop > 0;

    /// <summary>What it shows from now on.</summary>
    /// <param name="start">Where each line begins. That moves along with the choice, so it is asked for with it.</param>
    public void Show(Browse.Line tabs, int tab, float start, Browse.Line? letters, int letter, float begins, bool low)
    {
        Put(_tabs, tabs, tab, start, !low);
        if (letters is null) { _letters.Next = null; _letters.On = false; } else Put(_letters, letters, letter, begins, low);
        _open = true;
        static void Put(Rail r, Browse.Line line, int at, float start, bool on)
        {
            (r.Next, r.On) = (line, on);
            // Until its own words are there, the ones before it stay as they are.
            if (r.Now?.Key == line.Key) (r.Now, r.At, r.Start) = (line, at, start); else (r.Begins, r.Much) = (start, at);
        }
    }
    public void Away() => _open = false;
    public void Clear() { _tabs.Now = _letters.Now = null; }

    public void Step(float seconds, Vector3 light)
    {
        _light = _light == default || _drop == 0 ? light : Vector3.Lerp(light, _light, MathF.Exp(-seconds * 5));
        _drop = Math.Clamp(_drop + seconds * (_open ? 2.6f : -5), 0, 1);
        _tabs.Step(seconds);
        _letters.Step(seconds);
    }

    /// <param name="left">Where the page begins on a wider screen, in points.</param>
    /// <param name="unit">How many points a unit of the page has.</param>
    public void Draw(List<Panel> panels, Sheet icons, Sheet tabs, Sheet letters, float left, float unit, float seen, int width, int height)
    {
        foreach (var (rail, sheet) in new[] { (_tabs, tabs), (_letters, letters) })
        {
            if (rail.Next is not { } next) { if (rail == _letters) rail.Now = null; continue; }
            if (rail.Now?.Key == next.Key || sheet.Shown != next.Key) continue;
            // Other letters, or the first time: there is nothing to glide from.
            (rail.Now, rail.At, rail.Start, rail.Fresh) = (next, (int)rail.Much, rail.Begins, 0);
            rail.Jump();
        }
        if (_drop <= 0 || seen <= 0) return;

        var most = Ease.Soft(Math.Min(1, _drop * 1.8f)) * seen;
        // The room behind it is out of focus and dark, and gets clear towards the shelves.
        panels.Add(new(null, Where(-left, 0, width / unit + left, Browse.Under), most) { Kind = PanelKind.Frost });
        var fine = _tabs.Rests && _letters.Rests && _drop >= 1;

        Line(_tabs, tabs, Browse.TabsTop, Browse.TabsHigh, 0, true);
        Line(_letters, letters, Browse.LettersTop, Browse.LettersHigh, 0.25f, false);

        void Line(Rail r, Sheet sheet, float top, float high, float later, bool consoles)
        {
            if (r.Now is not { } line || sheet.View is not { } view || sheet.Shown != line.Key) return;
            var (from, to) = (r.Line.Now, r.Line.Now + line.Wide);
            // Where it goes on beyond the edge of the screen, it fades out.
            var (more, rest) = (Ease.Clamp((Browse.Edge - 6 - from) / 60), Ease.Clamp((to - (width - left) / unit + Browse.Edge - 6) / 60));
            var whole = line.Wide <= Browse.Page - 2 * Browse.Edge;
            if (whole) (more, rest) = (0, 0);
            float Come(int i) => Ease.Out(Ease.Clamp(_drop * 2.1f - later - Math.Min(9, Math.Abs(i - r.At)) * 0.085f));
            var (lit, come) = (r.Lit.Now, Come(r.At));
            var m = Browse.Glow;
            var card = Where(from + r.Mark.Now - m, top - m - (1 - come) * 46, r.Wide.Now + 2 * m, high + 2 * m);
            panels.Add(new(null, card, most * come * r.Fresh) { Kind = PanelKind.Glass, Tint = new(_light, lit), Left = more, Right = rest, Round = consoles ? 20 : 25 });
            for (var i = 0; i < line.All.Count; i++)
            {
                var c = line.All[i];
                var x = from + c.X;
                if ((x + c.Wide) * unit + left < 0 || x * unit + left > width) continue;
                var (near, here) = (r.Near[i].Now, Come(i));
                var (y, all) = (top - (1 - here) * 46, most * here * r.Fresh);
                var dim = Ease.Mix(consoles ? 0.74f : 0.60f, 1, near);
                if (!consoles) { Piece(view, c, x, 0, 1, y, 0, all * dim, line); continue; }
                Piece(view, c, x, 0, Browse.Row / Browse.TabsHigh, y, (Browse.Grown - 1) / 2 * c.IconWide * near, all * Ease.Mix(0.80f, 1, near), line);
                Piece(view, c, x, Browse.Row / Browse.TabsHigh, 1, y, 0, all * dim, line);
                if (icons.View is null) continue;
                var big = 1 + (Browse.Grown - 1) * near;
                var (w, h) = (Browse.CellWide * big, Browse.CellHigh * big);
                var middle = (X: x + c.IconAt, Y: y + Browse.IconRow - 1.5f * near);
                panels.Add(new(icons.View, Where(middle.X - w / 2, middle.Y - h / 2, w, h, fine && i == r.At), all) { From = new((float)i / line.All.Count, 0, (i + 1f) / line.All.Count, 1), Tint = new(new Vector3(Ease.Mix(0.86f, 1.04f, near)), 1), Left = more, Right = rest });
            }

            // A part of the sheet with the words, from one height to another.
            void Piece(ID3D11ShaderResourceView v, Browse.Choice c, float x, float a, float b, float y, float aside, float much, Browse.Line l) =>
                panels.Add(new(v, Where(x + aside, y + a * high, c.Wide, (b - a) * high, fine), much) { From = new(c.X / l.Wide, a, (c.X + c.Wide) / l.Wide, b), Left = more, Right = rest });
        }

        // From units of the page to what a panel wants. At rest, points of the sheets lie exactly on those of the screen.
        Vector4 Where(float x, float y, float w, float h, bool exact = false)
        {
            var (px, py, pw, ph) = (left + x * unit, y * unit, w * unit, h * unit);
            if (exact) (px, py) = (MathF.Round(px), MathF.Round(py));
            return new((px + pw / 2) / width * 2 - 1, 1 - (py + ph / 2) / height * 2, pw / width, ph / height);
        }
    }

    /// <summary>The colour for a room: its own, or that of a lamp for the rooms of the years.</summary>
    public static Vector3 Light(Era room)
    {
        if (room.Own is null) return new(1.0f, 0.50f, 0.07f);
        var c = room.Comes / Math.Max(room.Comes.X, Math.Max(room.Comes.Y, room.Comes.Z));
        // Not so strong that it hurts next to white words.
        return Vector3.Lerp(c, Vector3.One, 0.08f);
    }
}
