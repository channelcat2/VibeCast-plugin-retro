using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>How a box is made and opens.</summary>
internal enum BoxStyle
{
    /// <summary>Cardboard with a flap at the top.</summary>
    Top,
    /// <summary>Cardboard with a flap at its right end.</summary>
    End,
    /// <summary>Three thick plates of plastic with two hinges, as Sega had them: the paper lies under a clear film, in a frame that stands out a little.</summary>
    Clam,
    /// <summary>The same for a disc, thinner.</summary>
    Keep,
    /// <summary>Clear and hard, with a booklet behind its lid and a printed card behind its tray.</summary>
    Jewel,
}

/// <summary>What is left of the plastic around the printed paper on the front: beside the hinge, at the edge that opens, above and below.</summary>
internal readonly record struct Frame(float Hinge, float Edge, float Top, float Bottom);

/// <summary>A piece of a box that moves when it is opened.</summary>
internal sealed record Leafy(Mesh Shape, Func<float, Matrix4x4> Moves);

/// <summary>The boxes of all consoles, built as the real ones are.</summary>
internal static class Boxmaker
{
    /// <summary>How thick cardboard is, and the plastic of each kind of case.</summary>
    private const float Card = 0.0007f;
    internal static float Wall(BoxStyle s) => s switch { BoxStyle.Clam => 0.0016f, BoxStyle.Keep => 0.0012f, _ => 0.0012f };

    /// <summary>As it stands among hundreds: the same outside with few points.</summary>
    public static Mesh Closed(Kit k)
    {
        var (w, h, t) = (k.Box.X, k.Box.Y, k.Box.Z);
        var m = new Mesh();
        if (k.Kind == BoxKind.Carton) return m.Block(Vector3.Zero, k.Box, 0.0009f, Matter.BoxSide, 2, [Matter.BoxEdge, Matter.Spine, Matter.BoxSide, Matter.BoxSide, Matter.Cover, Matter.BoxBack]);
        if (k.Style == BoxStyle.Jewel)
        {
            var f = k.Frame;
            m.Put(Plate(-w / 2, w / 2, h, 0.0010f, 0.0010f, t / 2, 0, k.Shell, k.Shell, k.Under, Matter.Cover, f, false, false));
            m.Put(Turned(Plate(-w / 2, w / 2, h, 0.0010f, 0.0010f, t / 2, 0, k.Shell, k.Shell, k.Shell, Matter.BoxBack, new(0.0030f, 0.0030f, 0.0030f, 0.0030f), false, false)));
            Ends(m, k);
            return m;
        }
        foreach (var part in new[] { Front(k, false), Back(k, false), Strip(k, false) }) m.Put(part);
        if (k.Tab) m.Put(Hanger(16), 0, h / 2, -t / 2 + 0.0008f);
        return m;
    }

    /// <summary>The same box for whoever holds it and opens it: what stays, and what moves.</summary>
    public static (Mesh Body, Leafy[] Doors) Open(Kit k, Ink ink) => k.Style switch
    {
        BoxStyle.Top or BoxStyle.End => Carton(k),
        BoxStyle.Jewel => Jewel(k, ink),
        _ => Clam(k, ink),
    };

    private static Matrix4x4 About(Vector3 at, Vector3 axis, float angle) => Matrix4x4.CreateTranslation(-at) * Matrix4x4.CreateFromAxisAngle(axis, angle) * Matrix4x4.CreateTranslation(at);
    private static Mesh Turned(Mesh m) => new Mesh().Put(m, Matrix4x4.CreateRotationY(MathF.PI));

    // ---- Cardboard ----

    private static (Mesh, Leafy[]) Carton(Kit k)
    {
        var (w, h, t, end) = (k.Box.X, k.Box.Y, k.Box.Z, k.Style == BoxStyle.End);
        // A folded tube with its bottom: outside, over the edge of the card, and inside down again.
        var (a, b, l) = end ? (t, h, w) : (w, t, h);
        const float r = 0.0009f;
        Vector2[] Line(float inset) => Mesh.Round(a - 2 * inset, b - 2 * inset, Math.Max(r - inset, 0.0003f), 4);
        var rings = new List<(Vector2[], float)>();
        for (var i = 0; i <= 3; i++) { var q = MathF.PI / 2 * i / 3; rings.Add((Line(r * (1 - MathF.Sin(q))), -l / 2 + r * (1 - MathF.Cos(q)))); }
        var outside = rings.Count;
        rings.AddRange([(Line(0), l / 2 - Card), (Line(Card), l / 2 - Card), (Line(Card), -l / 2 + Card)]);
        var tube = new Mesh().Skin(rings, Matter.BoxInner, false, false, i => i < outside ? Matter.Cardboard : Matter.BoxInner);
        tube.Fill(rings[0].Item1, -l / 2, false, Matter.Cardboard).Fill(rings[^1].Item1, -l / 2 + Card, true, Matter.BoxInner);
        var body = Printed(new Mesh().Put(tube, end ? Matrix4x4.CreateRotationY(MathF.PI / 2) : Mesh.Lying), k.Box);

        Matter[] On(int which, Matter m, int narrow) { var f = Enumerable.Repeat(Matter.BoxInner, 6).ToArray(); f[which] = f[narrow] = m; return f; }
        // The small flaps at both sides go in first and come out last.
        var reach = Math.Min(0.030f, (end ? h : w) * 0.36f);
        var low = l / 2 - Card * 1.9f;
        static float Late(float open) => Ease.Soft(open, 0.42f, 1);
        Leafy Dust(int s)
        {
            if (end)
            {
                var y = s * (h / 2 - Card);
                return new(new Mesh().Block(new(low, y - s * reach / 2, 0), new(Card * 0.8f, reach, t - 0.0040f), 0.0002f, Matter.BoxInner, 1), o => About(new(low, y, 0), Vector3.UnitZ, s * 2.15f * Late(o)));
            }
            var x = s * (w / 2 - Card);
            return new(new Mesh().Block(new(x - s * reach / 2, low, 0), new(reach, Card * 0.8f, t - 0.0040f), 0.0002f, Matter.BoxInner, 1), o => About(new(x, low, 0), Vector3.UnitZ, -s * 2.15f * Late(o)));
        }
        // The large one hangs on the back edge, and its tongue goes into the box in front. That is only folded, and lies straight when it is out, or it would stand in the way.
        var (door, tongue) = (new Mesh(), new Mesh());
        static float Straight(float open) => MathF.PI / 2 * 0.97f * Ease.Soft(open, 0.12f, 0.72f);
        if (end)
        {
            door.Block(new(w / 2 - Card / 2, 0, 0), new(Card, h - 0.0003f, t - 0.0002f), 0.0003f, Matter.BoxInner, 2, On(0, Matter.BoxEdge, 0));
            tongue.Block(new(w / 2 - 0.0075f, 0, t / 2 - Card * 1.7f), new(0.0140f, h - 0.0100f, Card * 0.8f), 0.0003f, Matter.BoxInner, 1);
            Matrix4x4 Flap(float o) => About(new(w / 2 - Card / 2, 0, -t / 2 + Card / 2), Vector3.UnitY, o * 1.95f);
            return (body, [new(door, Flap), Dust(1), Dust(-1), new(tongue, o => About(new(w / 2 - Card / 2, 0, t / 2 - Card * 1.7f), Vector3.UnitY, -Straight(o)) * Flap(o))]);
        }
        door.Block(new(0, h / 2 - Card / 2, 0), new(w - 0.0003f, Card, t - 0.0002f), 0.0003f, Matter.BoxInner, 2, On(2, Matter.BoxSide, 2));
        tongue.Block(new(0, h / 2 - 0.0075f, t / 2 - Card * 1.7f), new(w - 0.0100f, 0.0140f, Card * 0.8f), 0.0003f, Matter.BoxInner, 1);
        Matrix4x4 Lid(float o) => About(new(0, h / 2 - Card / 2, -t / 2 + Card / 2), Vector3.UnitX, -o * 1.95f);
        return (body, [new(door, Lid), Dust(1), Dust(-1), new(tongue, o => About(new(0, h / 2 - Card / 2, t / 2 - Card * 1.7f), Vector3.UnitX, Straight(o)) * Lid(o))]);
    }

    /// <summary>Lays what is printed on each side over whatever is cardboard and looks that way.</summary>
    private static Mesh Printed(Mesh m, Vector3 size)
    {
        var half = size / 2;
        for (var i = 0; i < m.Vertices.Count; i++)
        {
            var v = m.Vertices[i];
            if ((int)v.Matter != (int)Matter.Cardboard) continue;
            // All corners of one piece belong to the same side.
            var of = i / 4 * 4;
            var n = Vector3.Zero;
            var whole = i + 4 <= m.Vertices.Count && of + 4 <= m.Vertices.Count && Enumerable.Range(of, 4).All(q => (int)m.Vertices[q].Matter is not (int)Matter.BoxInner);
            if (whole) for (var q = 0; q < 4; q++) n += m.Vertices[of + q].Normal; else n = v.Normal;
            var d = Vector3.Abs(n);
            var side = d.X >= d.Y && d.X >= d.Z ? n.X > 0 ? 0 : 1 : d.Y >= d.Z ? n.Y > 0 ? 2 : 3 : n.Z > 0 ? 4 : 5;
            var (r, u, matter) = side switch
            {
                0 => (-Vector3.UnitZ, Vector3.UnitY, Matter.BoxEdge), 1 => (Vector3.UnitZ, Vector3.UnitY, Matter.Spine), 2 => (Vector3.UnitX, -Vector3.UnitZ, Matter.BoxSide),
                3 => (Vector3.UnitX, Vector3.UnitZ, Matter.BoxSide), 4 => (Vector3.UnitX, Vector3.UnitY, Matter.Cover), _ => (-Vector3.UnitX, Vector3.UnitY, Matter.BoxBack),
            };
            float Along(Vector3 way) => Vector3.Dot(v.At, way) / Math.Abs(Vector3.Dot(half, way)) / 2 + 0.5f;
            m.Vertices[i] = v with { Uv = new(Along(r), 1 - Along(u)), Matter = (int)matter };
        }
        return m;
    }

    // ---- Plastic ----

    /// <summary>
    /// A plate of a case with walls around it. It lies on z = 0 with its open side and looks to +z, where the paper is under its film, a little lower
    /// than the frame around it.
    /// </summary>
    /// <param name="wall">How thick it is. 0 for one that is never seen from inside.</param>
    private static Mesh Plate(float x0, float x1, float h, float r0, float r1, float deep, float wall, Matter shell, Matter lining, Matter film, Matter paper, Frame f, bool slim, bool fine)
    {
        var steps = fine ? 6 : 2;
        // The corners at the hinge are sharper than those at the edge that opens.
        Vector2[] Line(float i)
        {
            var all = new List<Vector2>();
            var (l, r, y) = (x0 + i, x1 - i, h / 2 - i);
            foreach (var (cx, cy, c, start) in new[] { (r, y, Math.Max(r1 - i, 0.0002f), 0), (l, y, Math.Max(r0 - i, 0.0002f), 1), (l, -y, Math.Max(r0 - i, 0.0002f), 2), (r, -y, Math.Max(r1 - i, 0.0002f), 3) })
                for (var s = 0; s <= steps; s++)
                {
                    var q = MathF.PI / 2 * (start + (float)s / steps);
                    all.Add(new(cx - MathF.Sign(cx - (l + r) / 2) * c + c * MathF.Cos(q), cy - MathF.Sign(cy) * c + c * MathF.Sin(q)));
                }
            return [.. all];
        }
        var rings = new List<(Vector2[] Line, float Z)>();
        if (wall > 0) rings.AddRange([(Line(wall), deep - wall), (Line(wall), 0.0001f)]);
        if (fine) rings.Add((Line(0.0003f), 0));
        rings.Add((Line(0), fine ? 0.0003f : 0));
        // The edge is round, the frame is flat for a bit, and then it goes down to the film.
        var (round, flat, step) = slim ? (0.0005f, 0.0003f, 0.0002f) : (0.0010f, 0.0007f, 0.0004f);
        var turns = fine ? 4 : 1;
        for (var i = 0; i <= turns; i++) { var q = MathF.PI / 2 * i / turns; rings.Add((Line(round * (1 - MathF.Cos(q))), deep - round + round * MathF.Sin(q))); }
        if (fine) rings.Add((Line(round + flat), deep));
        rings.Add((Line(round + flat + step * 0.7f), deep - step));
        var under = rings.Count - 1;
        var (px0, px1, py0, py1) = (x0 + f.Hinge, x1 - f.Edge, -h / 2 + f.Bottom, h / 2 - f.Top);
        rings.Add((Mesh.Round(px1 - px0, py1 - py0, 0.0006f, steps, (px0 + px1) / 2, (py0 + py1) / 2), deep - step));
        var m = new Mesh().Skin(rings, shell, false, false, i => i == under ? film : shell);
        if (wall > 0) m.Fill(rings[0].Line, rings[0].Z, false, lining);
        return m.Fill(rings[^1].Line, deep - step, true, paper);
    }

    private static float Corner(Kit k) => k.Style == BoxStyle.Clam ? 0.0030f : 0.0050f;

    private static Mesh Front(Kit k, bool fine)
    {
        var (w, h, t, s) = (k.Box.X, k.Box.Y, k.Box.Z, Wall(k.Style));
        return Plate(-w / 2 + s, w / 2, h, 0.0006f, Corner(k), t / 2 - 0.0001f, fine ? s : 0, k.Shell, k.Lining == Matter.CaseBlack ? Matter.MattBlack : k.Lining, k.Under, Matter.Cover, k.Frame with { Hinge = k.Frame.Hinge - s }, false, fine) is var m ? new Mesh().Put(m, 0, 0, 0.0001f) : null!;
    }
    private static Mesh Back(Kit k, bool fine)
    {
        var (w, h, t, s, f) = (k.Box.X, k.Box.Y, k.Box.Z, Wall(k.Style), k.Frame);
        // Seen from behind, its hinge is on the right.
        var m = Plate(-w / 2, w / 2 - s, h, Corner(k), 0.0006f, t / 2 - 0.0001f, fine ? s : 0, k.Shell, k.Shell, k.Under, Matter.BoxBack, new(f.Edge, f.Hinge - s, f.Top, f.Bottom), false, fine);
        return new Mesh().Put(m, Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(0, 0, -0.0001f));
    }
    /// <summary>The back of the case, between its two hinges.</summary>
    private static Mesh Strip(Kit k, bool fine)
    {
        var (w, h, t, s) = (k.Box.X, k.Box.Y, k.Box.Z, Wall(k.Style));
        var side = Kit.SpineEdge;
        var m = Plate(-t / 2 + 0.0002f, t / 2 - 0.0002f, h, 0.0008f, 0.0008f, s, 0, k.Shell, k.Shell, k.Under, Matter.Spine, new(side, side, k.Frame.Top, k.Frame.Bottom), true, fine);
        if (fine) m.Fill(Mesh.Round(t - 0.0010f, h - 0.0010f, 0.0006f, 2), 0, false, k.Shell);
        return new Mesh().Put(m, Matrix4x4.CreateRotationY(-MathF.PI / 2) * Matrix4x4.CreateTranslation(-w / 2 + s, 0, 0));
    }

    /// <summary>What such a case hangs on in the shop, on top of its back: a flat piece with the hole that every hook fits.</summary>
    private static Mesh Hanger(int around)
    {
        Vector2[] tab = [new(0.0165f, -0.0010f), new(0.0165f, 0.0105f), new(0.0140f, 0.0130f), new(-0.0140f, 0.0130f), new(-0.0165f, 0.0105f), new(-0.0165f, -0.0010f)];
        Vector2[] hole = [new(0.0115f, 0.0042f), new(0.0115f, 0.0066f), new(0.0036f, 0.0068f), new(0.0024f, 0.0092f), new(-0.0024f, 0.0092f), new(-0.0036f, 0.0068f), new(-0.0115f, 0.0066f), new(-0.0115f, 0.0042f)];
        var middle = new Vector2(0, 0.0055f);
        // Both outlines are seen from the middle of the hole, so that each has as many points as the other.
        var ways = tab.Concat(hole).Select(p => MathF.Atan2(p.Y - middle.Y, p.X - middle.X)).Concat(Enumerable.Range(0, around).Select(i => MathF.Tau * i / around - MathF.PI)).Distinct().Order().ToArray();
        Vector2[] Cut(Vector2[] line) => [.. ways.Select(q =>
        {
            var d = new Vector2(MathF.Cos(q), MathF.Sin(q));
            var far = 0f;
            for (var i = 0; i < line.Length; i++)
            {
                var (a, e) = (line[i] - middle, line[(i + 1) % line.Length] - line[i]);
                var c = d.X * e.Y - d.Y * e.X;
                if (MathF.Abs(c) < 1e-9f) continue;
                var (s, u) = ((a.X * e.Y - a.Y * e.X) / c, (a.X * d.Y - a.Y * d.X) / c);
                if (s > 0 && u is > -1e-3f and < 1.001f) far = Math.Max(far, s);
            }
            return middle + d * far;
        })];
        var (o, n) = (Cut(tab), Cut(hole));
        const float z = 0.0006f;
        return new Mesh().Skin([(o, -z), (o, z), (n, z), (n, -z), (o, -z)], Matter.CaseBlack);
    }

    private static (Mesh, Leafy[]) Clam(Kit k, Ink ink)
    {
        var (w, h, t, s) = (k.Box.X, k.Box.Y, k.Box.Z, Wall(k.Style));
        var (body, lid, floor) = (Back(k, true), Front(k, true), -t / 2 + s);
        if (k.Tab) body.Put(Hanger(40), 0, h / 2, -t / 2 + 0.0008f);
        void On(Mesh m, float x, float y, float wide, float high, float z0, float z1, Matter c) => m.Block(new(x, y, (z0 + z1) / 2), new(wide, high, z1 - z0), 0.0003f, c, 1);
        var under = t / 2 - s; // The inside of the lid.
        // Black on black, nobody would see what holds the manual.
        var clip = k.Lining == Matter.CaseBlack ? Matter.PsxKey : k.Lining;
        if (k.Style == BoxStyle.Clam)
        {
            // The cartridge lies between angles at its corners, and a tongue above and below it holds it down.
            var (gw, gh) = k.Sideways ? (k.MediaSize.Y, k.MediaSize.X) : (k.MediaSize.X, k.MediaSize.Y);
            var (x, y, high) = (gw / 2 + 0.0012f, gh / 2 + 0.0012f, Math.Min(0.0105f, k.MediaSize.Z * 0.62f));
            foreach (var (sx, sy) in new[] { (-1, -1), (-1, 1), (1, -1), (1, 1) })
            {
                On(body, sx * x, sy * (y - 0.0090f), 0.0012f, 0.0180f, floor - 0.0002f, floor + high, k.Shell);
                On(body, sx * (x - 0.0080f), sy * y, 0.0160f, 0.0012f, floor - 0.0002f, floor + high, k.Shell);
                // What holds the manual in the lid.
                On(lid, sx > 0 ? w / 2 - s - 0.0035f : -w / 2 + s * 2 + 0.0035f, sy * h * 0.30f, 0.0070f, 0.0110f, under - 0.0034f, under - 0.0024f, clip);
            }
            foreach (var sy in new[] { -1, 1 })
            {
                On(body, 0, sy * (y + 0.0006f), 0.0130f, 0.0014f, floor - 0.0002f, floor + k.MediaSize.Z * 0.90f, k.Shell);
                On(body, 0, sy * (y - 0.0002f), 0.0130f, 0.0030f, floor + k.MediaSize.Z + 0.0008f, floor + k.MediaSize.Z + 0.0020f, k.Shell);
                On(body, 0, sy * (y + 0.0100f), 0.0085f, 0.0085f, floor - 0.0002f, floor + 0.0001f, Matter.Hole);
            }
            if (k.Molded is { } word) ink.Write(body, word, 0x34343A, new(0, -h / 2 + 0.0125f, floor + 0.0002f), Vector3.UnitX, Vector3.UnitY, 0.0034f);
        }
        else
        {
            k.Tray(body, floor);
            // Two clips for the manual.
            foreach (var sy in new[] { -1, 1 })
            {
                On(lid, w / 2 - s - 0.0055f, sy * h * 0.27f, 0.0110f, 0.0150f, under - 0.0030f, under - 0.0021f, clip);
                On(lid, w / 2 - s - 0.0007f, sy * h * 0.27f, 0.0014f, 0.0150f, under - 0.0030f, under + 0.0001f, clip);
            }
        }
        var back = Strip(k, true);
        if (k.Style == BoxStyle.Clam) foreach (var sy in new[] { -1, 1 }) back.Put(new Mesh().Turned(k.Shell, true, false, 16, (0.0030f, 0), (0.0026f, 0.0012f), (0.0012f, 0.0018f)), Matrix4x4.CreateRotationY(MathF.PI / 2) * Matrix4x4.CreateTranslation(-w / 2 + s, sy * h * 0.22f, 0));
        // First the back turns about the one hinge, and the lid with it, and the lid about the other one.
        var (one, two) = (new Vector3(-w / 2 + s, 0, -t / 2 + 0.0004f), new Vector3(-w / 2 + s, 0, t / 2 - 0.0004f));
        Matrix4x4 First(float o) => About(one, Vector3.UnitY, -1.22f * o);
        return (body, [new(back, First), new(lid, o => About(two, Vector3.UnitY, -1.18f * o) * First(o))]);
    }

    /// <summary>The printed edges of the card behind the tray, on both sides of a jewel case.</summary>
    private static void Ends(Mesh m, Kit k)
    {
        var (w, h, t) = (k.Box.X, k.Box.Y, k.Box.Z);
        foreach (var s in new[] { -1, 1 }) m.Quad(new(s * (w / 2 + 0.00012f), 0, -0.0010f), new(0, 0, -s * (t - 0.0040f)), new(0, h - 0.0060f, 0), s < 0 ? Matter.Spine : Matter.BoxEdge);
    }

    private static (Mesh, Leafy[]) Jewel(Kit k, Ink ink)
    {
        var (w, h, t, f) = (k.Box.X, k.Box.Y, k.Box.Z, k.Frame);
        const float lid = 0.0013f;
        // The tray with the card behind it.
        var deep = t - lid - 0.0002f;
        var body = new Mesh().Put(Plate(-w / 2, w / 2, h - 0.0026f, 0.0008f, 0.0008f, deep, 0.0021f, k.Shell, k.Lining, k.Shell, Matter.BoxBack, new(0.0030f, 0.0030f, 0.0017f, 0.0017f), true, true), Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(0, 0, -t / 2 + deep));
        Ends(body, k);
        k.Tray(body, -t / 2 + 0.0021f);
        // The bar beside the hinge is seen through the lid.
        var (x, top) = (-w / 2 + 0.0022f, t / 2 - lid - 0.0010f);
        body.Block(new(x + (f.Hinge - 0.0036f) / 2, 0, (top - t / 2 + 0.0020f) / 2), new(f.Hinge - 0.0036f, h - 0.0060f, top + t / 2 - 0.0020f), 0.0006f, k.Under, 2);
        if (k.Molded is { } word) ink.Write(body, word, 0xE8641E, new(x + (f.Hinge - 0.0036f) / 2, 0, top + 0.0001f), Vector3.UnitY, -Vector3.UnitX, 0.0060f);
        // The lid, drawn over what is behind it, and the booklet in it by itself: its place is empty while somebody reads it.
        var (door, sheet) = (new Mesh(), new Mesh());
        var middle = new Vector3((f.Hinge - f.Edge) / 2, (f.Bottom - f.Top) / 2, t / 2 - lid - 0.0001f);
        sheet.Quad(middle, new(k.Printed.X, 0, 0), new(0, k.Printed.Y, 0), Matter.Cover);
        sheet.Quad(middle - new Vector3(0, 0, 0.0005f), new(-k.Printed.X, 0, 0), new(0, k.Printed.Y, 0), Matter.White);
        door.Block(new(0, 0, t / 2 - lid / 2), new(w, h, lid), 0.0005f, Matter.Clear, 3);
        foreach (var s in new[] { -1, 1 })
        {
            door.Block(new(0, s * (h / 2 - 0.0006f), t / 2 - lid - 0.0030f), new(w - 0.0010f, 0.0011f, 0.0062f), 0.0003f, Matter.Clear, 1);
            foreach (var q in new[] { -0.25f, 0.30f }) door.Block(new(w * q, s * (h / 2 - 0.0045f), t / 2 - lid - 0.0016f), new(0.0110f, 0.0070f, 0.0007f), 0.0003f, Matter.Clear, 1);
        }
        Matrix4x4 Opens(float o) => About(new(-w / 2 + 0.0040f, 0, 0), Vector3.UnitY, -2.30f * o);
        return (body, [new(sheet, Opens), new(door, Opens)]);
    }
}
