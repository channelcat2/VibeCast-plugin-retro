using System.Numerics;
using System.Windows.Media;

namespace VibeCast.Retro.Room;

/// <summary>
/// Casts the shell of a cartridge out of plastic: pieces with round edges, hollows and holes in them, screws, molded words, and the board with its
/// contacts in an opening that is really hollow. All lengths are in millimetres, from the middle of the cartridge, x to the right and y up.
/// </summary>
/// <param name="near">With all that is seen only from near by. Without it there is less than a tenth of the triangles, for the shelves.</param>
/// <param name="skin">What it is made of: one of the materials that have the colour of the game.</param>
internal sealed class Cast(Ink ink, bool near, Matter skin)
{
    private const float Mm = 0.001f;
    public readonly Mesh Mesh = new();
    public bool Near => near;
    /// <summary>For tests: every surface that is made on this thread, with its holes.</summary>
    [ThreadStatic] internal static Action<Vector2[], Vector2[][]>? Seen;
    private readonly int _steps = near ? 4 : 1;

    /// <summary>A hollow in a surface.</summary>
    /// <param name="Deep">How deep its floor lies, and with a slope how much of that is left at its lower end, from 0 to 1.</param>
    /// <param name="Lip">How round its edge is.</param>
    /// <param name="Floor">Its floor, when that is not of the same plastic.</param>
    /// <param name="In">More hollows in its floor.</param>
    internal sealed record Dent(Vector2[] Line, float Deep, float Lip = 0.25f, Matter? Floor = null, Dent[]? In = null, float Slope = 1);

    /// <summary>One side of a piece, seen from the front of that side: what is behind has its x turned around.</summary>
    internal sealed class Side
    {
        public readonly List<Dent> Dents = [];
        public readonly Mesh On = new();
    }

    // ---- Outlines ----

    public static Vector2[] Rect(float x0, float y0, float x1, float y1, float r = 0, int steps = 4) =>
        r > 0 ? Mesh.Round(Math.Abs(x1 - x0), Math.Abs(y1 - y0), r, steps, (x0 + x1) / 2, (y0 + y1) / 2) : [new(Math.Max(x0, x1), Math.Min(y0, y1)), new(Math.Max(x0, x1), Math.Max(y0, y1)), new(Math.Min(x0, x1), Math.Max(y0, y1)), new(Math.Min(x0, x1), Math.Min(y0, y1))];
    /// <summary>An outline through these points, with corners that are round by this radius where there is room for it.</summary>
    public static Vector2[] Line(float round, params float[] xy)
    {
        Vector2[] at = [.. Enumerable.Range(0, xy.Length / 2).Select(i => new Vector2(xy[i * 2], xy[i * 2 + 1]))];
        var all = new List<Vector2>();
        for (var i = 0; i < at.Length; i++)
        {
            var (a, b, c) = (at[(i + at.Length - 1) % at.Length], at[i], at[(i + 1) % at.Length]);
            var (p, q) = (Vector2.Normalize(b - a), Vector2.Normalize(c - b));
            var turn = MathF.Atan2(p.X * q.Y - p.Y * q.X, Vector2.Dot(p, q));
            if (Math.Abs(turn) < 0.01f) { all.Add(b); continue; }
            var most = 0.48f * Math.Min(Vector2.Distance(a, b), Vector2.Distance(b, c));
            var cut = Math.Min(round * MathF.Tan(Math.Abs(turn) / 2), most);
            var r = cut / MathF.Tan(Math.Abs(turn) / 2);
            var from = b - p * cut;
            var side = new Vector2(-p.Y, p.X) * MathF.Sign(turn);
            const int steps = 5;
            for (var k = 0; k <= steps; k++) { var t = Math.Abs(turn) * k / steps; all.Add(from + p * (r * MathF.Sin(t)) + side * (r * (1 - MathF.Cos(t)))); }
        }
        return [.. all];
    }

    /// <summary>The outline pushed inwards. Corners that are rounder than there is room for become sharp, and never cross themselves.</summary>
    public static Vector2[] Shrunk(Vector2[] line, float by)
    {
        if (by <= 0) return line;
        const int steps = 20;
        for (var k = 0; k < steps; k++)
        {
            var next = Mesh.Inset(line, by / steps);
            for (var again = 0; again < 4; again++)
                for (var i = 0; i < line.Length; i++)
                {
                    var j = (i + 1) % line.Length;
                    if (next[i] == next[j] || Vector2.Dot(next[j] - next[i], line[j] - line[i]) > 0 && Vector2.Distance(next[i], next[j]) > 0.004f) continue;
                    // All that lie at one of the two places go along.
                    var (a, b, mid) = (next[i], next[j], (next[i] + next[j]) / 2);
                    for (var n = 0; n < next.Length; n++) if (next[n] == a || next[n] == b) next[n] = mid;
                }
            line = next;
        }
        return line;
    }

    // ---- Surfaces ----

    /// <summary>A surface that looks to the front, with its hollows.</summary>
    private void Face(Mesh m, Vector2[] line, float z, Matter of, IEnumerable<Dent> dents)
    {
        float Lip(Dent d) => near ? d.Lip : 0;
        // What runs up to the edge stops a little before it, so that there is a wall.
        var (from, to) = (line.Aggregate(Vector2.Min), line.Aggregate(Vector2.Max));
        Vector2[] Inside(Dent d) { var by = new Vector2(Lip(d) + 0.12f); return [.. d.Line.Select(p => Vector2.Clamp(p, from + by, to - by))]; }
        var all = dents.Select(d => d with { Line = Inside(d) }).ToList();
        Vector2[][] holes = [.. all.Select(d => Lip(d) > 0 ? Mesh.Inset(d.Line, -d.Lip) : d.Line)];
        Seen?.Invoke(line, holes);
        m.Fill(Mesh.Holed(line, holes), z, true, of);
        foreach (var d in all)
        {
            var rings = new List<(Vector2[] Line, float Down)>();
            if (Lip(d) > 0) for (var i = 0; i <= 3; i++) { var a = MathF.PI / 2 * i / 3; rings.Add((Mesh.Inset(d.Line, -d.Lip * (1 - MathF.Sin(a))), d.Lip * (1 - MathF.Cos(a)))); }
            else rings.Add((d.Line, 0));
            // Light hardly comes into it, least of all where its walls meet its floor.
            var (start, dark) = (m.Vertices.Count, 0.62f * Math.Clamp(d.Deep / 1.6f, 0.45f, 1));
            var (low, high) = (d.Line.Min(p => p.Y), d.Line.Max(p => p.Y));
            var floor = near ? Shrunk(d.Line, Math.Min(0.12f, d.Deep * 0.06f)) : d.Line;
            if (d.Slope >= 1)
            {
                rings.Add((floor, d.Deep));
                rings.Reverse();
                m.Skin([.. rings.Select(r => (r.Line.Reverse().ToArray(), z - r.Down))], of);
                Shade(m, start, v => dark * Math.Clamp((z - v.Z) / d.Deep, 0, 1));
                if (!near) { Face(m, floor, z - d.Deep, d.Floor ?? of, d.In ?? []); continue; }
                var inner = Shrunk(floor, Math.Min(Math.Min(1.3f, d.Deep * 1.2f), Wide(floor) * 0.33f));
                start = m.Vertices.Count;
                for (var i = 0; i < floor.Length; i++)
                {
                    var j = (i + 1) % floor.Length;
                    var (first, y) = (m.Vertices.Count, z - d.Deep);
                    if (floor[i] == floor[j] && inner[i] == inner[j]) continue;
                    foreach (var (p, k) in new[] { (floor[i], dark), (floor[j], dark), (inner[j], 0), (inner[i], 0) }) m.Vertices.Add(new(new(p, y), Vector3.UnitZ, new(0, -1 - k), (int)(d.Floor ?? of)));
                    foreach (var k in new[] { 0, 1, 2, 0, 2, 3 }) m.Indices.Add(first + k);
                }
                Face(m, inner, z - d.Deep, d.Floor ?? of, d.In ?? []);
                continue;
            }
            // The floor rises towards its lower end, where it runs out into the surface.
            var (left, right) = (d.Line.Min(p => p.X), d.Line.Max(p => p.X));
            const int rows = 10;
            (float Y, float Z) Row(int r) { var t = (float)r / rows; return (low + (high - low) * t, z - d.Deep * (d.Slope + (1 - d.Slope) * t * t)); }
            Quad(m, new(right, high, z), new(left, high, z), new(left, high, z - d.Deep), new(right, high, z - d.Deep), of);
            for (var r = 0; r < rows; r++)
            {
                var (a, b) = (Row(r), Row(r + 1));
                Quad(m, new(left, b.Y, z), new(left, a.Y, z), new(left, a.Y, a.Z), new(left, b.Y, b.Z), of);
                Quad(m, new(right, a.Y, z), new(right, b.Y, z), new(right, b.Y, b.Z), new(right, a.Y, a.Z), of);
                var first = m.Vertices.Count;
                foreach (var (x, k) in new[] { (left, r), (right, r), (right, r + 1), (left, r + 1) })
                    m.Vertices.Add(new(new(x, Row(k).Y, Row(k).Z), Vector3.Normalize(new(0, d.Deep * (1 - d.Slope) * 2 * k / rows / (high - low), 1)), default, (int)(d.Floor ?? of)));
                foreach (var k in new[] { 0, 1, 2, 0, 2, 3 }) m.Indices.Add(first + k);
            }
            Shade(m, start, v => dark * 0.7f * Math.Clamp((z - v.Z) / d.Deep, 0, 1));
        }
    }

    /// <summary>How wide something long is, also when it is bent.</summary>
    private static float Wide(Vector2[] line)
    {
        var (area, around) = (0f, 0f);
        for (var i = 0; i < line.Length; i++) { var (a, b) = (line[i], line[(i + 1) % line.Length]); (area, around) = (area + a.X * b.Y - b.X * a.Y, around + Vector2.Distance(a, b)); }
        return area / around;
    }

    /// <summary>Says how much of the light around does not come to these vertices, in a place where nothing else is written for this plastic.</summary>
    private static void Shade(Mesh m, int from, Func<Vector3, float> dark)
    {
        for (var i = from; i < m.Vertices.Count; i++) m.Vertices[i] = m.Vertices[i] with { Uv = new(0, -1 - dark(m.Vertices[i].At)) };
    }

    private static void Quad(Mesh m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Matter of)
    {
        var n = Vector3.Cross(b - a, c - a);
        if (n.LengthSquared() < 1e-12f) n = Vector3.Cross(c - a, d - a);
        if (n.LengthSquared() < 1e-12f) return;
        n = Vector3.Normalize(n);
        var first = m.Vertices.Count;
        foreach (var p in new[] { a, b, c, d }) m.Vertices.Add(new(p, n, default, (int)of));
        foreach (var i in new[] { 0, 1, 2, 0, 2, 3 }) m.Indices.Add(first + i);
    }

    /// <summary>The opening for the connector of the console, in the bottom of a piece.</summary>
    internal sealed record Mouth(float X0, float X1, float Z0, float Z1, float Deep);

    /// <summary>A piece of the shell from one depth to another.</summary>
    /// <param name="edge">How round it is to the front and to the back.</param>
    /// <param name="sides">Instead of that, how far its left and right end curve away to the front, over which depth.</param>
    public void Piece(Vector2[] line, float back, float front, (float Front, float Back) edge, Side? ahead = null, Side? behind = null, Mouth? mouth = null, Matter? of = null, (float In, float Over)? sides = null)
    {
        var m = new Mesh();
        var matter = of ?? skin;
        var (half, tall) = (line.Max(p => Math.Abs(p.X)), line.Max(p => Math.Abs(p.Y)));
        Vector2[] Front(float s) => sides is { } c ? [.. line.Select(p => new Vector2(p.X * (1 - c.In * s / half), p.Y * (1 - edge.Front * s / tall)))] : Shrunk(line, edge.Front * s);
        var over = sides?.Over ?? edge.Front;
        var rings = new List<(Vector2[] Line, float Z)>();
        var steps = sides is null ? _steps : _steps * 2;
        for (var i = 0; i <= _steps; i++) { var a = MathF.PI / 2 * i / _steps; rings.Add((Shrunk(line, edge.Back * (1 - MathF.Sin(a))), back + edge.Back * (1 - MathF.Cos(a)))); }
        for (var i = steps; i >= 0; i--) { var a = MathF.PI / 2 * i / steps; rings.Add((Front(1 - MathF.Sin(a)), front - over * (1 - MathF.Cos(a)))); }
        // The lowest edge, where the mouth is.
        var at = -1;
        if (mouth is not null)
        {
            var low = line.Min(p => p.Y);
            at = Enumerable.Range(0, line.Length).Where(i => line[i].Y < low + 0.01f && line[(i + 1) % line.Length].Y < low + 0.01f).MaxBy(i => Math.Abs(line[i].X - line[(i + 1) % line.Length].X));
        }
        m.Skin(rings, matter, open: at < 0 ? null : (r, i) => i == at && r == _steps);
        Face(m, rings[^1].Line, front, matter, ahead?.Dents ?? []);
        if (ahead is not null) m.Put(ahead.On, 0, 0, front);
        // The other side is made the same way and turned around. Its outline has to be the mirror image of this one.
        Vector2[] turned = [.. rings[0].Line.Reverse().Select(p => new Vector2(-p.X, p.Y))];
        var other = new Mesh();
        Face(other, turned, 0, matter, behind?.Dents ?? []);
        if (behind is not null) other.Put(behind.On);
        m.Put(other, Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(0, 0, back));
        if (mouth is not null)
        {
            var (a, b) = (line[at], line[(at + 1) % line.Length]);
            var (x0, x1, z0, z1) = (Math.Min(a.X, b.X), Math.Max(a.X, b.X), rings[_steps].Z, rings[_steps + 1].Z);
            var under = new Mesh();
            Face(under, Rect(x0, z0, x1, z1), 0, matter, [new(Rect(mouth.X0, mouth.Z0, mouth.X1, mouth.Z1, 0.3f, 2), mouth.Deep, 0.25f, Matter.Hole)]);
            // What was up looks to the front now, and what was to the front down.
            m.Put(under, Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(0, a.Y, 0));
        }
        Mesh.Put(m, Matrix4x4.CreateScale(Mm));
    }

    /// <summary>The side of a piece, to be written on before the piece is made.</summary>
    public static Side On() => new();

    // ---- What is on it ----

    /// <summary>The edge of the board, with its lower corners cut away and contacts at one side or both.</summary>
    /// <param name="ends">How far from the opening the board ends, and how far up it is seen.</param>
    /// <param name="faces">Contacts at the front, at the back.</param>
    /// <param name="gaps">After which contacts there is a gap, and how wide those are.</param>
    public void Board(float wide, float thick, float z, float low, float high, int count, float pitch, (bool Front, bool Back) faces, (int[] After, float Wide)? gaps = null)
    {
        if (!near) return;
        var m = new Mesh();
        var h = wide / 2;
        m.Put(new Mesh().Plate(Line(0.2f, h - 1, low, h, low + 1, h, high, -h, high, -h, low + 1, -h + 1, low), thick, 0.35f, Matter.Circuit, 1), 0, 0, z);
        var more = gaps is { } g ? g.After.Length * g.Wide : 0;
        for (var i = 0; i < count; i++)
        {
            var x = (i - (count - 1) / 2f) * pitch - more / 2 + (gaps is { } gg ? gg.After.Count(a => i >= a) * gg.Wide : 0);
            var line = Rect(x - pitch * 0.31f, low + 0.7f, x + pitch * 0.31f, Math.Min(high - 0.5f, low + 8.5f), pitch * 0.12f, 2);
            if (faces.Front) m.Fill(line, z + thick / 2 + 0.03f, true, Matter.Pad);
            if (faces.Back) m.Fill(line, z - thick / 2 - 0.03f, false, Matter.Pad);
        }
        Mesh.Put(m, Matrix4x4.CreateScale(Mm));
    }

    internal enum Head { Star, Wing, Cross }
    /// <summary>A screw in its well. Those of Nintendo and Sega have a head that no usual tool fits on.</summary>
    public void Screw(Side s, float x, float y, float r, float deep, Head head = Head.Star)
    {
        if (!near) return;
        s.Dents.Add(new(Mesh.Circle(r, 28, x, y), deep, 0.35f));
        var m = new Mesh();
        var q = r * 0.80f;
        if (head == Head.Star)
        {
            // A collar, and a bolt with six rounded grooves around it.
            m.Turned(Matter.Rubber, true, false, 28, (q, 0), (q, 0.5f), (q * 0.92f, 0.62f));
            Vector2[] star = [.. Enumerable.Range(0, 48).Select(i => MathF.Tau * i / 48).Select(a => new Vector2(MathF.Cos(a), MathF.Sin(a)) * q * (0.68f + 0.085f * MathF.Tanh(3 * MathF.Cos(6 * a))))];
            m.Put(new Mesh().Plate(star, 1.4f, 0.15f, Matter.Bolt, 2), 0, 0, 1.0f);
            m.Put(new Mesh().Turned(Matter.Rubber, true, false, 16, (q * 0.16f, 0), (q * 0.16f, 0.02f)), 0, 0, 1.70f);
        }
        else
        {
            m.Turned(Matter.Bolt, true, false, 28, (q, 0), (q, 0.45f), (q * 0.88f, 0.80f), (q * 0.55f, 0.95f));
            var arms = head == Head.Wing ? 3 : 4;
            for (var i = 0; i < arms; i++) m.Put(new Mesh().Fill(Rect(-q * 0.11f, 0, q * 0.11f, q * 0.62f, 0.05f, 1), 0, true, Matter.Rubber), Matrix4x4.CreateRotationZ(MathF.Tau * i / arms) * Matrix4x4.CreateTranslation(0, 0, 0.97f));
        }
        s.On.Put(m, x, y, -deep);
    }

    /// <summary>Molded words.</summary>
    public void Words(Side s, string text, float x, float y, float high, float z = 0, string font = "Arial", bool bold = true, bool slanted = false, bool sunk = false)
    {
        if (!near) return;
        var m = new Mesh();
        ink.Mold(m, text, new Vector3(x, y, z) * Mm, Vector3.UnitX, Vector3.UnitY, high * Mm, sunk, font, bold, slanted);
        s.On.Put(m, Matrix4x4.CreateScale(1 / Mm));
    }

    /// <summary>A molded shape, drawn on a field of this size in millimetres with y down.</summary>
    public void Shape(Side s, string name, float x, float y, float w, float h, Func<Geometry> shape, float z = 0, bool sunk = false, double fine = 12)
    {
        if (!near) return;
        var m = new Mesh();
        ink.Mold(m, name, w * fine, h * fine, () => new GeometryGroup { FillRule = FillRule.Nonzero, Children = { shape() }, Transform = new ScaleTransform(fine, fine) }, new Vector3(x, y, z) * Mm, Vector3.UnitX, Vector3.UnitY, h * Mm, sunk);
        s.On.Put(m, Matrix4x4.CreateScale(1 / Mm));
    }

    /// <summary>A name in an oval that is molded around it.</summary>
    public void Oval(Side s, string text, float x, float y, float wide, float z = 0)
    {
        var high = wide * 0.235f;
        Shape(s, "oval|" + text, x, y, wide, high, () =>
        {
            Geometry Ring(double inset) => new RectangleGeometry(new(inset, inset, wide - 2 * inset, high - 2 * inset), high / 2 - inset, high / 2 - inset);
            var t = Ink.Text(text, high * 0.70, Brushes.White, true, "Arial Rounded MT Bold, Arial");
            var word = t.BuildGeometry(new((wide - t.Width) / 2, (high - t.Height) / 2));
            var line = high * 0.075;
            return new GeometryGroup { FillRule = FillRule.Nonzero, Children = { Geometry.Combine(Ring(line * 0.6), Ring(line * 1.7), GeometryCombineMode.Exclude, null), word } };
        }, z, fine: 480 / wide);
    }

    /// <summary>The sticker of the game. Its picture fills this outline.</summary>
    public void Label(Side s, Vector2[] line, float z = 0.05f) => s.On.Fill(line, z, true, Matter.Label);

    /// <summary>The sticker goes on over the upper edge of a piece, in the colours that it has at its end.</summary>
    /// <param name="tall">How high the sticker is at the front.</param>
    /// <param name="top">The upper edge of the piece at a place, how round that is, and how far to the back the sticker goes.</param>
    public void Over(float x0, float x1, float front, Func<float, float> top, float round, float tall, float far)
    {
        var m = new Mesh();
        var way = new List<(float Y, float Z, Vector3 N, float Gone)>();
        var steps = near ? 6 : 2;
        for (var i = 0; i <= steps; i++) { var a = MathF.PI / 2 * i / steps; way.Add((-round + round * MathF.Sin(a), front - round + round * MathF.Cos(a), new(0, MathF.Sin(a), MathF.Cos(a)), round * a)); }
        way.Add((0, front - far, Vector3.UnitY, round * MathF.PI / 2 + far - round));
        const int across = 8;
        for (var i = 0; i < way.Count - 1; i++)
            for (var k = 0; k < across; k++)
            {
                var first = m.Vertices.Count;
                foreach (var (w, u) in new[] { (way[i], k), (way[i], k + 1), (way[i + 1], k + 1), (way[i + 1], k) })
                {
                    var x = x0 + (x1 - x0) * u / across;
                    m.Vertices.Add(new(new Vector3(x, top(x) + w.Y, w.Z) + w.N * 0.05f, w.N, new((float)u / across, 0.006f * Math.Min(1, w.Gone / tall)), (int)Matter.Label));
                }
                foreach (var j in new[] { 0, 1, 2, 0, 2, 3 }) m.Indices.Add(first + j);
            }
        Mesh.Put(m, Matrix4x4.CreateScale(Mm));
    }

    /// <summary>The small print at the back.</summary>
    /// <param name="paper">The colour of the sticker, and that of the words.</param>
    public void Print(Side s, float x, float y, float w, float h, uint paper, uint words, string head, string[] lines, string foot, float z = 0.04f, bool middle = false)
    {
        s.On.Fill(Rect(x - w / 2, y - h / 2, x + w / 2, y + h / 2, 1.4f), z, true, paper switch { 0x2B2B30 => Matter.PrintDark, 0x57555B => Matter.PrintGrey, 0x0E0E10 => Matter.PrintBlack, _ => Matter.PrintPale });
        if (!near) return;
        const double fine = 8;
        var m = new Mesh();
        ink.Draw(m, w * fine, h * fine, d =>
        {
            var (wide, high) = (w * fine, h * fine);
            var brush = Ink.Solid(words);
            var size = high / (lines.Length * 1.30 + 4.1);
            foreach (var l in lines) size = Math.Min(size, wide * 0.90 / Ink.Text("•  " + l, 1, brush, true, "Arial Narrow, Arial").Width);
            var top = high * 0.07;
            var t = Ink.Text(head, size * 1.35, brush, true, "Arial");
            var at = middle ? (wide - t.Width) / 2 : wide * 0.05;
            d.DrawText(t, new(at, top));
            if (middle) d.DrawLine(new Pen(brush, size * 0.12), new(at - size, top + t.Height), new(at + t.Width + size, top + t.Height));
            top += t.Height + size * 0.30;
            foreach (var l in lines) { d.DrawText(Ink.Text("•  " + l, size, brush, true, "Arial Narrow, Arial"), new(wide * 0.05, top)); top += size * 1.30; }
            var f = Ink.Text(foot, size * 0.85, brush, false, "Arial");
            d.DrawText(f, new(wide * 0.95 - f.Width, high * 0.95 - f.Height));
        }, new Vector3(x, y, z) * Mm, Vector3.UnitX, Vector3.UnitY, h * Mm);
        s.On.Put(m, Matrix4x4.CreateScale(1 / Mm));
    }

    /// <summary>A chip with its legs, lying on something.</summary>
    public void Chip(Side s, float x, float y, float w, float h, float z, int legs, bool upright = false)
    {
        var m = new Mesh().Block(new(0, 0, 1.0f), new(w, h, 1.7f), 0.25f, Matter.Rubber, 1);
        if (near) for (var i = 0; i < legs; i++) foreach (var e in new[] { -1, 1 }) m.Block(new((i - (legs - 1) / 2f) * (w * 0.92f / legs), e * (h / 2 + 0.55f), 0.45f), new(w * 0.92f / legs * 0.42f, 1.3f, 0.6f), 0.08f, Matter.Silver, 1);
        s.On.Put(m, (upright ? Matrix4x4.CreateRotationZ(MathF.PI / 2) : Matrix4x4.Identity) * Matrix4x4.CreateTranslation(x, y, z));
    }
}
