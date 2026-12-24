using System.Numerics;
using System.Runtime.InteropServices;

namespace VibeCast.Retro.Room;

[StructLayout(LayoutKind.Sequential)]
internal struct Vertex(Vector3 at, Vector3 normal, Vector2 uv, float matter)
{
    public Vector3 At = at, Normal = normal;
    public Vector2 Uv = uv;
    /// <summary>The number of a <see cref="Matter"/>.</summary>
    public float Matter = matter;
    public const int Size = 36;
}

/// <summary>
/// A shape that is made of numbers and not read from a file. Everything in the room is built here, in metres, with x to the right, y up and z
/// towards whoever looks. Triangles go counterclockwise when seen from outside.
/// </summary>
internal sealed class Mesh
{
    private List<Vertex>? _points = [];
    private List<int>? _corners = [];
    private (byte[] Points, byte[] Corners)? _pressed;
    private WeakReference<Tuple<List<Vertex>, List<int>>>? _lately;
    public List<Vertex> Vertices => _points ?? Again().Item1;
    public List<int> Indices => _corners ?? Again().Item2;
    /// <summary>How many there are of both, which is known without unpacking anything.</summary>
    public (int Points, int Corners) Count { get => _points is null ? field : (_points.Count, _corners!.Count); private set; }

    /// <summary>
    /// It is finished, and only looked at when it goes to the graphics card. All shapes of the room are hundreds of megabytes, so until then they are pressed together.
    /// Whoever does look at one gets it as it was.
    /// </summary>
    public Mesh Press()
    {
        if (_points is not { } points || _corners is not { } corners) return this;
        Count = (points.Count, corners.Count);
        _pressed = (Pressed.Of<Vertex>(CollectionsMarshal.AsSpan(points)), Pressed.Of<int>(CollectionsMarshal.AsSpan(corners)));
        (_points, _corners) = (null, null);
        return this;
    }
    private Tuple<List<Vertex>, List<int>> Again()
    {
        if (_lately is { } l && l.TryGetTarget(out var had)) return had;
        var (points, corners) = (new List<Vertex>(), new List<int>());
        CollectionsMarshal.SetCount(points, Count.Points);
        CollectionsMarshal.SetCount(corners, Count.Corners);
        CopyTo(CollectionsMarshal.AsSpan(points), CollectionsMarshal.AsSpan(corners));
        var both = Tuple.Create(points, corners);
        _lately = new(both);
        return both;
    }
    /// <summary>All of it to where there is room for just that.</summary>
    public void CopyTo(Span<Vertex> points, Span<int> corners)
    {
        if (_pressed is { } p) { Pressed.Open(p.Points, points); Pressed.Open(p.Corners, corners); return; }
        CollectionsMarshal.AsSpan(_points).CopyTo(points);
        CollectionsMarshal.AsSpan(_corners).CopyTo(corners);
    }

    private int Add(Vector3 p, Vector3 n, Vector2 uv, Matter m) { Vertices.Add(new(p, n, uv, (int)m)); return Vertices.Count - 1; }
    private void Tri(int a, int b, int c) { Indices.Add(a); Indices.Add(b); Indices.Add(c); }

    /// <summary>A flat piece with a picture on it. Right and up are its whole width and height.</summary>
    public Mesh Quad(Vector3 middle, Vector3 right, Vector3 up, Matter m, float u0 = 0, float v0 = 0, float u1 = 1, float v1 = 1)
    {
        var n = Vector3.Normalize(Vector3.Cross(right, up));
        var a = Add(middle - right / 2 - up / 2, n, new(u0, v1), m);
        Add(middle + right / 2 - up / 2, n, new(u1, v1), m);
        Add(middle + right / 2 + up / 2, n, new(u1, v0), m);
        Add(middle - right / 2 + up / 2, n, new(u0, v0), m);
        Tri(a, a + 1, a + 2);
        Tri(a, a + 2, a + 3);
        return this;
    }

    /// <summary>A leaf of paper with two pages, 1 wide from x = 0 and 1 high. It is bent where it is drawn, see room.hlsl.</summary>
    public static Mesh Paper()
    {
        const int steps = 28;
        var m = new Mesh();
        for (var i = 0; i < steps; i++)
        {
            var (a, b) = ((float)i / steps, (i + 1f) / steps);
            m.Quad(new((a + b) / 2, 0, 0), new(b - a, 0, 0), Vector3.UnitY, Matter.PageFront, a, 0, b, 1);
            m.Quad(new((a + b) / 2, 0, 0), new(a - b, 0, 0), Vector3.UnitY, Matter.PageBack, 1 - b, 0, 1 - a, 1);
        }
        return m;
    }

    /// <summary>A block with round edges.</summary>
    /// <param name="faces">What is on each side, in the order right, left, top, bottom, front, back. Null for the same everywhere.</param>
    public Mesh Block(Vector3 middle, Vector3 size, float round, Matter m, int steps = 3, Matter[]? faces = null)
    {
        var h = size / 2;
        round = Math.Min(round, Math.Min(h.X, Math.Min(h.Y, h.Z)) * 0.999f);
        if (round <= 0) steps = 0;
        for (var f = 0; f < 6; f++)
        {
            var (n, r, u) = f switch
            {
                0 => (Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY), 1 => (-Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY), 2 => (Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ),
                3 => (-Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ), 4 => (Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY), _ => (-Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitY),
            };
            var (hr, hu, hn) = (Math.Abs(Vector3.Dot(h, r)), Math.Abs(Vector3.Dot(h, u)), Math.Abs(Vector3.Dot(h, n)));
            float[] Along(float half)
            {
                if (steps == 0) return [-half, half];
                var all = new float[2 * steps + 2];
                for (var i = 0; i <= steps; i++)
                {
                    var t = round * MathF.Tan(MathF.PI / 4 * i / steps);
                    all[steps + 1 + i] = half - round + t;
                    all[steps - i] = -(half - round + t);
                }
                return all;
            }
            var (xs, ys) = (Along(hr), Along(hu));
            var first = Vertices.Count;
            foreach (var y in ys)
                foreach (var x in xs)
                {
                    var p = r * x + u * y + n * hn;
                    var inner = Vector3.Clamp(p, -h + new Vector3(round), h - new Vector3(round));
                    var way = round > 0 ? Vector3.Normalize(p - inner) : n;
                    Add(middle + (round > 0 ? inner + way * round : p), way, new(x / hr / 2 + 0.5f, 0.5f - y / hu / 2), faces?[f] ?? m);
                }
            for (var y = 0; y < ys.Length - 1; y++)
                for (var x = 0; x < xs.Length - 1; x++)
                {
                    var a = first + y * xs.Length + x;
                    Tri(a, a + 1, a + xs.Length + 1);
                    Tri(a, a + xs.Length + 1, a + xs.Length);
                }
        }
        return this;
    }

    /// <summary>The outline of a rectangle with round corners, counterclockwise, in the plane of x and y.</summary>
    public static Vector2[] Round(float width, float height, float radius, int steps = 6, float x = 0, float y = 0)
    {
        radius = Math.Clamp(radius, 0.00001f, Math.Min(width, height) / 2);
        var all = new List<Vector2>();
        for (var c = 0; c < 4; c++)
        {
            var (cx, cy) = c switch { 0 => (1, 1), 1 => (-1, 1), 2 => (-1, -1), _ => (1, -1) };
            for (var i = 0; i <= steps; i++)
            {
                var a = MathF.PI / 2 * (c + (float)i / steps);
                all.Add(new(x + cx * (width / 2 - radius) + radius * MathF.Cos(a), y + cy * (height / 2 - radius) + radius * MathF.Sin(a)));
            }
        }
        return [.. all];
    }

    public static Vector2[] Circle(float radius, int steps = 32, float x = 0, float y = 0) =>
        [.. Enumerable.Range(0, steps).Select(i => new Vector2(x + radius * MathF.Cos(MathF.Tau * i / steps), y + radius * MathF.Sin(MathF.Tau * i / steps)))];

    /// <summary>
    /// A skin over outlines that lie one behind the other, each with as many points as the next. Where the skin turns by less than 40 degrees it is
    /// round, elsewhere it has an edge.
    /// </summary>
    /// <param name="open">Where it has a hole: between a ring and the next, from a point to the next.</param>
    public Mesh Skin(IReadOnlyList<(Vector2[] Line, float Z)> rings, Matter m, bool front = false, bool back = false, Func<int, Matter>? each = null, Func<int, int, bool>? open = null)
    {
        var n = rings[0].Line.Length;
        Vector3 At(int ring, int i) => new(rings[ring].Line[(i + n) % n], rings[ring].Z);
        // The rings go from back to front.
        Vector3 Facet(int ring, int i)
        {
            var (a, b, c, d) = (At(ring, i), At(ring, i + 1), At(ring + 1, i + 1), At(ring + 1, i));
            var v = Vector3.Cross(c - a, d - b);
            return v.LengthSquared() < 1e-16f ? Vector3.Zero : Vector3.Normalize(v);
        }
        var facets = new Vector3[rings.Count - 1, n];
        for (var r = 0; r < rings.Count - 1; r++) for (var i = 0; i < n; i++) facets[r, i] = Facet(r, i);
        Vector3 Smooth(int facetRing, int facetI, int ring, int i)
        {
            var own = facets[facetRing, (facetI + n) % n];
            var sum = Vector3.Zero;
            for (var r = ring - 1; r <= ring; r++)
                for (var k = i - 1; k <= i; k++)
                    if (r >= 0 && r < rings.Count - 1 && facets[r, (k + n) % n] is var f && Vector3.Dot(f, own) > 0.77f) sum += f;
            return sum.LengthSquared() < 1e-12f ? (own == Vector3.Zero ? Vector3.UnitZ : own) : Vector3.Normalize(sum);
        }
        for (var r = 0; r < rings.Count - 1; r++)
            for (var i = 0; i < n; i++)
            {
                if (facets[r, i] == Vector3.Zero || open?.Invoke(r, i) == true) continue;
                var matter = each?.Invoke(r) ?? m;
                var (u0, u1) = ((float)i / n, (i + 1f) / n);
                var a = Add(At(r, i), Smooth(r, i, r, i), new(u0, r), matter);
                Add(At(r, i + 1), Smooth(r, i, r, i + 1), new(u1, r), matter);
                Add(At(r + 1, i + 1), Smooth(r, i, r + 1, i + 1), new(u1, r + 1), matter);
                Add(At(r + 1, i), Smooth(r, i, r + 1, i), new(u0, r + 1), matter);
                Tri(a, a + 1, a + 2);
                Tri(a, a + 2, a + 3);
            }
        if (front) Fill(rings[^1].Line, rings[^1].Z, true, each?.Invoke(rings.Count - 2) ?? m);
        if (back) Fill(rings[0].Line, rings[0].Z, false, each?.Invoke(0) ?? m);
        return this;
    }

    /// <summary>A flat piece with this outline, which goes counterclockwise.</summary>
    public Mesh Fill(Vector2[] line, float z, bool front, Matter m, Vector2[]? like = null)
    {
        var (low, high) = (line.Aggregate(Vector2.Min), line.Aggregate(Vector2.Max));
        var size = Vector2.Max(high - low, new(1e-6f));
        var first = Vertices.Count;
        foreach (var p in line) Add(new(p, z), front ? Vector3.UnitZ : -Vector3.UnitZ, new((p.X - low.X) / size.X, 1 - (p.Y - low.Y) / size.Y), m);
        // An outline that was pushed inwards may cross itself at a small corner. It is cut up like the one it came from.
        line = like ?? line;
        // Ears are cut off one after the other until nothing is left.
        var left = Enumerable.Range(0, line.Length).ToList();
        static double Cross(Vector2 a, Vector2 b, Vector2 c) => ((double)b.X - a.X) * ((double)c.Y - a.Y) - ((double)b.Y - a.Y) * ((double)c.X - a.X);
        // Points on the line that an ear is cut along are in the way as well, unless nothing else is left.
        var loose = false;
        // Only corners that point inwards can lie in an ear. They never come to be, but some go when a neighbour does.
        bool Inwards(int i) => Cross(line[left[(i + left.Count - 1) % left.Count]], line[left[i]], line[left[(i + 1) % left.Count]]) < 1e-12f;
        var inwards = new HashSet<int>(Enumerable.Range(0, left.Count).Where(Inwards));
        for (var guard = 0; left.Count > 2 && guard < 20000; guard++)
        {
            var cut = false;
            for (var i = 0; i < left.Count; i++)
            {
                var (ia, ib, ic) = (left[(i + left.Count - 1) % left.Count], left[i], left[(i + 1) % left.Count]);
                var (a, b, c) = (line[ia], line[ib], line[ic]);
                var area = Cross(a, b, c);
                if (area < -1e-12f) continue;
                if (area > 1e-12f && inwards.Any(k => k != ia && k != ib && k != ic && Cross(a, b, line[k]) > 1e-12f && Cross(b, c, line[k]) > 1e-12f && Cross(c, a, line[k]) > (loose || line[k] == a || line[k] == c ? 1e-12f : -1e-12f))) continue;
                if (area > 1e-12f) { if (front) Tri(first + ia, first + ib, first + ic); else Tri(first + ia, first + ic, first + ib); }
                left.RemoveAt(i);
                inwards.Remove(ib);
                if (left.Count > 2) foreach (var j in new[] { (i + left.Count - 1) % left.Count, i % left.Count }) if (!Inwards(j)) inwards.Remove(left[j]);
                cut = true;
                break;
            }
            if (!cut && loose) break;
            loose = !cut;
        }
        return this;
    }

    /// <summary>One outline for a surface with holes: it goes to each hole, around that and back the same way.</summary>
    /// <param name="holes">Counterclockwise like the outline, all inside of it and none in another.</param>
    public static Vector2[] Holed(Vector2[] line, IEnumerable<Vector2[]> holes)
    {
        static double Side(Vector2 a, Vector2 b, Vector2 c) => ((double)b.X - a.X) * ((double)c.Y - a.Y) - ((double)b.Y - a.Y) * ((double)c.X - a.X);
        static bool Crosses(Vector2 a, Vector2 b, Vector2 c, Vector2 d) => a != c && a != d && b != c && b != d && Side(a, b, c) * Side(a, b, d) <= 0 && Side(c, d, a) * Side(c, d, b) <= 0;
        var left = holes.Select(h => h.Reverse().ToArray()).ToList();
        while (left.Count > 0)
        {
            // The shortest way to one of them that goes through nothing.
            (int I, int H, int J) way = (-1, 0, 0);
            var least = float.MaxValue;
            for (var h = 0; h < left.Count; h++) for (var j = 0; j < left[h].Length; j++) for (var i = 0; i < line.Length; i++)
            {
                var far = Vector2.DistanceSquared(line[i], left[h][j]);
                if (far >= least) continue;
                var (a, b) = (line[i], left[h][j]);
                bool Through(Vector2[] of) { for (var k = 0; k < of.Length; k++) if (Crosses(a, b, of[k], of[(k + 1) % of.Length])) return true; return false; }
                // At a point that is there twice, only one of the two sides looks at the hole.
                var (p, q) = (line[(i + line.Length - 1) % line.Length], line[(i + 1) % line.Length]);
                var sees = Side(p, a, q) >= 0 ? Side(a, q, b) >= 0 && Side(p, a, b) >= 0 : Side(a, q, b) >= 0 || Side(p, a, b) >= 0;
                if (!sees || Through(line) || left.Any(Through)) continue;
                (way, least) = ((i, h, j), far);
            }
            if (way.I < 0) throw new InvalidOperationException("A hole that nothing leads to.");
            var hole = left[way.H];
            line = [.. line[..(way.I + 1)], .. hole[way.J..], .. hole[..(way.J + 1)], .. line[way.I..]];
            left.RemoveAt(way.H);
        }
        return line;
    }

    /// <summary>The outline pushed inwards, or outwards when negative.</summary>
    public static Vector2[] Inset(Vector2[] line, float by)
    {
        var n = line.Length;
        var all = new Vector2[n];
        for (var i = 0; i < n; i++)
        {
            Vector2 Side(Vector2 a, Vector2 b) { var d = b - a; return d.LengthSquared() < 1e-14f ? Vector2.Zero : Vector2.Normalize(new(-d.Y, d.X)); }
            var (j, k) = ((i + n - 1) % n, (i + 1) % n);
            for (var g = 0; g < n && Side(line[j], line[i]) == Vector2.Zero; g++) j = (j + n - 1) % n;
            for (var g = 0; g < n && Side(line[i], line[k]) == Vector2.Zero; g++) k = (k + 1) % n;
            var (a, b) = (Side(line[j], line[i]), Side(line[i], line[k]));
            var mid = a + b;
            mid = mid.LengthSquared() < 1e-6f ? a : Vector2.Normalize(mid);
            all[i] = line[i] + mid * by / Math.Max(0.35f, Vector2.Dot(mid, a));
        }
        return all;
    }

    /// <summary>An outline made thick, with round edges at the front and at the back. It is centred on z = 0.</summary>
    public Mesh Plate(Vector2[] line, float thick, float round, Matter m, int steps = 3, Matter? face = null)
    {
        round = Math.Min(round, thick / 2);
        var rings = new List<(Vector2[], float)>();
        for (var i = 0; i <= steps; i++) { var a = MathF.PI / 2 * i / steps; rings.Add((Inset(line, round * (1 - MathF.Sin(a))), -thick / 2 + round * (1 - MathF.Cos(a)))); }
        for (var i = steps; i >= 0; i--) { var a = MathF.PI / 2 * i / steps; rings.Add((Inset(line, round * (1 - MathF.Sin(a))), thick / 2 - round * (1 - MathF.Cos(a)))); }
        Skin(rings, m);
        Fill(rings[0].Item1, -thick / 2, false, m, line);
        return Fill(rings[^1].Item1, thick / 2, true, face ?? m, line);
    }

    /// <summary>A round thing about the z axis, by its radius at each depth, from back to front.</summary>
    public Mesh Turned(Matter m, bool front, bool back, int around, params (float Radius, float Z)[] line) =>
        Skin([.. line.Select(l => (Circle(Math.Max(l.Radius, 0.00001f), around), l.Z))], m, front, back);

    /// <summary>A round cord along a line of points.</summary>
    public Mesh Cord(IReadOnlyList<Vector3> way, float radius, Matter m, int around = 10)
    {
        var up = Vector3.UnitY;
        var first = Vertices.Count;
        for (var i = 0; i < way.Count; i++)
        {
            var d = Vector3.Normalize(way[Math.Min(i + 1, way.Count - 1)] - way[Math.Max(i - 1, 0)]);
            var side = Vector3.Cross(up, d);
            side = side.LengthSquared() < 1e-6f ? Vector3.UnitX : Vector3.Normalize(side);
            var top = Vector3.Normalize(Vector3.Cross(d, side));
            up = top;
            for (var k = 0; k < around; k++)
            {
                var n = side * MathF.Cos(MathF.Tau * k / around) + top * MathF.Sin(MathF.Tau * k / around);
                Add(way[i] + n * radius, n, new((float)k / around, i), m);
            }
        }
        for (var i = 0; i < way.Count - 1; i++)
            for (var k = 0; k < around; k++)
            {
                var (a, b) = (first + i * around + k, first + i * around + (k + 1) % around);
                Tri(a, b, b + around);
                Tri(a, b + around, a + around);
            }
        return this;
    }

    /// <summary>A disc, seen from its printed side: the picture around the hole, and the side that is read behind it.</summary>
    /// <param name="back">The side that is read: silver, or black for the first PlayStation.</param>
    public Mesh Disc(float radius, float hole, float thick, Matter back = Matter.DiscSilver)
    {
        const int n = 72;
        void Ring(float outer, float inner, float z, bool front, Matter m)
        {
            var first = Vertices.Count;
            foreach (var r in new[] { outer, inner })
                foreach (var p in Circle(r, n)) Add(new(p, z), front ? Vector3.UnitZ : -Vector3.UnitZ, new(0.5f + p.X / radius * 0.5f, 0.5f - p.Y / radius * 0.5f), m);
            for (var i = 0; i < n; i++)
            {
                var (a, b) = (first + i, first + (i + 1) % n);
                if (front) { Tri(a, b, b + n); Tri(a, b + n, a + n); } else { Tri(a, b + n, b); Tri(a, a + n, b + n); }
            }
        }
        // The print goes to the hole. What it leaves free there is in its picture.
        var (label, hub) = (radius - 0.0010f, hole + 0.0100f);
        Ring(radius, label, thick / 2, true, Matter.DiscEdge);
        Ring(label, hole, thick / 2, true, Matter.Label);
        Ring(radius, hub + 0.004f, -thick / 2, false, back);
        Ring(hub + 0.004f, hole, -thick / 2, false, Matter.DiscEdge);
        Skin([(Circle(radius, n), -thick / 2), (Circle(radius, n), thick / 2)], Matter.DiscEdge);
        return Skin([(Circle(hole, n), thick / 2), (Circle(hole, n), -thick / 2)], Matter.DiscEdge);
    }

    /// <summary>A soft line through these points.</summary>
    public static List<Vector3> Curve(int steps, params Vector3[] p)
    {
        var all = new List<Vector3>();
        for (var i = 0; i < p.Length - 1; i++)
        {
            var (a, b, c, d) = (p[Math.Max(0, i - 1)], p[i], p[i + 1], p[Math.Min(p.Length - 1, i + 2)]);
            for (var s = 0; s < steps; s++)
            {
                var t = (float)s / steps;
                all.Add(0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t));
            }
        }
        all.Add(p[^1]);
        return all;
    }

    /// <summary>Adds another shape, put where it belongs.</summary>
    public Mesh Put(Mesh other, Matrix4x4 where)
    {
        var first = Vertices.Count;
        foreach (var v in other.Vertices) Vertices.Add(v with { At = Vector3.Transform(v.At, where), Normal = Vector3.Normalize(Vector3.TransformNormal(v.Normal, where)) });
        foreach (var i in other.Indices) Indices.Add(first + i);
        return this;
    }
    public Mesh Put(Mesh other) => Put(other, Matrix4x4.Identity);
    public Mesh Put(Mesh other, float x, float y, float z) => Put(other, Matrix4x4.CreateTranslation(x, y, z));

    /// <summary>Cuts triangles until none of them is wider than this along x, so that they can be bent.</summary>
    public Mesh Cut(float most)
    {
        var left = new Stack<(int, int, int)>();
        for (var i = 0; i < Indices.Count; i += 3) left.Push((Indices[i], Indices[i + 1], Indices[i + 2]));
        Indices.Clear();
        var halves = new Dictionary<(int, int), int>();
        int Half(int a, int b)
        {
            var key = a < b ? (a, b) : (b, a);
            if (halves.TryGetValue(key, out var h)) return h;
            var (p, q) = (Vertices[a], Vertices[b]);
            var n = p.Normal + q.Normal;
            return halves[key] = Add((p.At + q.At) / 2, n.LengthSquared() < 1e-8f ? p.Normal : Vector3.Normalize(n), (p.Uv + q.Uv) / 2, (Matter)(int)p.Matter);
        }
        float Wide(int a, int b) => MathF.Abs(Vertices[a].At.X - Vertices[b].At.X);
        while (left.Count > 0)
        {
            var (a, b, c) = left.Pop();
            var (ab, bc, ca) = (Wide(a, b), Wide(b, c), Wide(c, a));
            if (MathF.Max(ab, MathF.Max(bc, ca)) <= most) { Tri(a, b, c); continue; }
            // Always the widest side, so that whoever shares it cuts it at the same point.
            if (bc >= ab && bc >= ca) (a, b, c) = (b, c, a); else if (ca >= ab) (a, b, c) = (c, a, b);
            var h = Half(a, b);
            left.Push((a, h, c));
            left.Push((h, b, c));
        }
        return this;
    }

    /// <summary>Bends everything. The normals follow.</summary>
    public Mesh Bend(Func<Vector3, Vector3> how)
    {
        const float e = 0.0005f;
        for (var i = 0; i < Vertices.Count; i++)
        {
            var v = Vertices[i];
            var side = Vector3.Normalize(Vector3.Cross(v.Normal, Math.Abs(v.Normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
            var up = Vector3.Cross(v.Normal, side);
            var (a, b) = (how(v.At + side * e) - how(v.At - side * e), how(v.At + up * e) - how(v.At - up * e));
            Vertices[i] = v with { At = how(v.At), Normal = Vector3.Normalize(Vector3.Cross(a, b)) };
        }
        return this;
    }

    /// <summary>Makes one that lies on its back stand up: what was z becomes y, and what was up points away.</summary>
    public static readonly Matrix4x4 Lying = Matrix4x4.CreateRotationX(-MathF.PI / 2);
}

/// <summary>What something is made of. The numbers are those in room.hlsl, and Matters.All says how each looks.</summary>
internal enum Matter
{
    Wall, Floor, Wood, DarkWood, Rug, Skirting, Cover, Spine, BoxSide, BoxBack, Inside, Label, Tube, TvShell, TvFront, TvTrim, Rubber, Metal, Gold, Hole,
    Led, SnesLight, SnesDark, SnesPurple, SnesPale, CartGrey, NesLight, NesDark, NesRed, NesBlack, GenBlack, GenGloss, GenRed, SmsBlack, SmsRed, CaseBlack, CaseWhite,
    DmgGrey, DmgDark, DmgMagenta, DmgGlass, GbcShell, GbaShell, GbaGlass, GgShell, GgGlass, GbCart, ButtonGrey, ButtonWhite, Decal, LampShade, LampFoot, Cable, Sign, Leaf, Pot, Cardboard, Board, White, LampBulb, GbcCart, Panel, Strip, Star,
    N64Shell, N64Grey, N64Cart, PadYellow, PadBlue, PadGreen, PsxGrey, PsxDark, DiscBack, DiscEdge, Jewel,
    Cloth, ClothB, Blind, Glass, Wax, GlowRed, GlowGreen, GlowBlue, GlowGold, GlowPink, Red, Orange, Yellow, Lime, Teal, Navy, Violet, Pink, Cream, Paper, Silver, Chrome, Brown, Leather, Ceiling, BallOrange, Guitar, LedGreen, BoxEdge, PageFront, PageBack,
    // Drawn by the room they are in, see skins.hlsl. The last ones are seen through.
    Own, OwnB, OwnC, OwnD, OwnE, OwnF, OwnG, OwnH, OwnI, OwnSeen, OwnSeenB,
    PsxKey, PadBlack, MattBlack, Piano, Smoke, GridBlue, SteelGrey, Beige, Gem, Mint,
    // Boxes: raw card, black plastic under film, the bar in a jewel case, clear plastic that is seen through, and that of a whole case.
    BoxInner, CaseFilm, Ribbed, Clear, ClearCase, XboxCase, TrayCard, Marquee, DiscSilver,
    // Cartridges: dull, glossy and clear plastic, each in the colour of the game, and the board in them.
    Cart, CartGloss, CartClear, Circuit, PrintDark, PrintGrey, PrintBlack, PrintPale, Bolt, Pad, CartSilver, CartWhite, Magnetic, Shutter, WiiUCase,
    Count,
}

/// <param name="Kind">0 plain, 1 grained plastic, 2 wood, 3 plaster, 4 cloth, 5 cover, 6 spine, 7 picture tube, 8 light, 9 writing, 10 label, 11 side of a box, 12 floor boards, 16 page, 17 and 18 what a room draws itself, 19 ribs, 20 clear plastic, 21 film over a case, 22 a sign with the sticker of a game on it and lamps behind, 23 the side of a disc that is read.</param>
/// <param name="Grain">How rough the surface is to the eye, as small bumps.</param>
internal readonly record struct Finish(uint Colour, float Rough, float Metal = 0, int Kind = 1, float Grain = 0.25f, float Coat = 0);

internal static class Matters
{
    /// <summary>How many the shaders have places for, two for each in Finishes.</summary>
    internal const int Room = 256;

    public static readonly Finish[] All = Make();

    private static Finish[] Make()
    {
        if ((int)Matter.Count > Room) throw new InvalidOperationException("More materials than the shaders have places for, see Finishes in room.hlsl.");
        var all = new Finish[(int)Matter.Count];
        void Is(Matter m, Finish f) => all[(int)m] = f;
        Is(Matter.Wall, new(0x6F7B78, 0.72f, Kind: 14)); Is(Matter.Floor, new(0x6E5038, 0.45f, Kind: 12)); Is(Matter.Wood, new(0x7B5638, 0.42f, Kind: 2)); Is(Matter.DarkWood, new(0x523626, 0.48f, Kind: 2));
        Is(Matter.Rug, new(0x54252A, 0.98f, Kind: 4)); Is(Matter.Skirting, new(0xD8D2C4, 0.5f)); Is(Matter.Cover, new(0xFFFFFF, 0.34f, Kind: 5)); Is(Matter.Spine, new(0xFFFFFF, 0.36f, Kind: 6));
        Is(Matter.BoxSide, new(0xFFFFFF, 0.42f, Kind: 11)); Is(Matter.BoxBack, new(0xFFFFFF, 0.42f, Kind: 11)); Is(Matter.Inside, new(0xA8937A, 0.95f, Kind: 0)); Is(Matter.Label, new(0xFFFFFF, 0.30f, Kind: 10));
        Is(Matter.Tube, new(0x15181A, 0.05f, Kind: 7)); Is(Matter.TvShell, new(0x1D1D1F, 0.62f, Grain: 0.6f)); Is(Matter.TvFront, new(0x242427, 0.46f, Grain: 0.4f)); Is(Matter.TvTrim, new(0x0C0C0D, 0.30f));
        Is(Matter.Rubber, new(0x17171A, 0.75f)); Is(Matter.Metal, new(0xB9BCC2, 0.32f, 1)); Is(Matter.Gold, new(0xE8B860, 0.28f, 1, 0)); Is(Matter.Hole, new(0x050506, 0.9f, Kind: 0)); Is(Matter.Led, new(0xFF2A18, 0.3f, Kind: 8));
        Is(Matter.SnesLight, new(0xA19FA6, 0.50f)); Is(Matter.SnesDark, new(0x6F6D76, 0.52f)); Is(Matter.SnesPurple, new(0x5B4B9B, 0.40f)); Is(Matter.SnesPale, new(0x9E97C6, 0.40f)); Is(Matter.CartGrey, new(0x858489, 0.55f));
        Is(Matter.NesLight, new(0xA8A6A1, 0.52f)); Is(Matter.NesDark, new(0x4A4949, 0.52f)); Is(Matter.NesRed, new(0xA9211C, 0.4f)); Is(Matter.NesBlack, new(0x1B1B1C, 0.42f));
        Is(Matter.GenBlack, new(0x19191B, 0.50f, Grain: 0.5f)); Is(Matter.GenGloss, new(0x0D0D0F, 0.14f, Grain: 0)); Is(Matter.GenRed, new(0xB01C1C, 0.4f)); Is(Matter.SmsBlack, new(0x1C1C1E, 0.42f)); Is(Matter.SmsRed, new(0xB5211B, 0.35f));
        Is(Matter.CaseBlack, new(0x1A1A1D, 0.34f, Grain: 0.35f)); Is(Matter.CaseWhite, new(0xDADADA, 0.35f)); Is(Matter.DmgGrey, new(0xA3A097, 0.48f)); Is(Matter.DmgDark, new(0x5C5B66, 0.34f)); Is(Matter.DmgMagenta, new(0x8E1F56, 0.32f));
        Is(Matter.DmgGlass, new(0x5A5966, 0.12f, Grain: 0)); Is(Matter.GbcShell, new(0x3B9FA6, 0.28f, Coat: 0.4f)); Is(Matter.GbaShell, new(0x4B449C, 0.30f, Coat: 0.4f)); Is(Matter.GbaGlass, new(0x111116, 0.08f, Grain: 0));
        Is(Matter.GgShell, new(0x1C1D21, 0.45f)); Is(Matter.GgGlass, new(0x0C0C10, 0.08f, Grain: 0)); Is(Matter.GbCart, new(0x7A7978, 0.5f)); Is(Matter.GbcCart, new(0x34343A, 0.35f)); Is(Matter.ButtonGrey, new(0x4C4C52, 0.45f)); Is(Matter.ButtonWhite, new(0xCFCFD2, 0.4f));
        Is(Matter.Decal, new(0xFFFFFF, 0.5f, Kind: 9)); Is(Matter.LampShade, new(0xFFD9A0, 0.9f, Kind: 8)); Is(Matter.LampBulb, new(0xFFE2B4, 0.9f, Kind: 8)); Is(Matter.LampFoot, new(0xA98A58, 0.42f, 1)); Is(Matter.Cable, new(0x121214, 0.55f)); Is(Matter.Sign, new(0xC9A25A, 0.3f, 1));
        Is(Matter.Leaf, new(0x2F5A2C, 0.45f, Grain: 0.5f)); Is(Matter.Pot, new(0x9A5A3C, 0.8f)); Is(Matter.Cardboard, new(0xA98C68, 0.9f, Kind: 0)); Is(Matter.Board, new(0x1E4D2B, 0.35f)); Is(Matter.White, new(0xE6E4DE, 0.5f));
        Is(Matter.Panel, new(0x4A4E57, 0.85f, Kind: 3)); Is(Matter.Strip, new(0xFFDCA8, 0.9f, Kind: 8)); Is(Matter.Star, new(0xFFC23A, 0.30f, 0.25f, 0, Coat: 0.5f));
        Is(Matter.Cloth, new(0x888888, 0.92f, Kind: 15)); Is(Matter.ClothB, new(0x888888, 0.92f, Kind: 15)); Is(Matter.Blind, new(0xE0DCD0, 0.5f)); Is(Matter.Glass, new(0xFFFFFF, 0.2f, Kind: 13, Grain: 2)); Is(Matter.Wax, new(0xFF5030, 0.2f, 1, 13, 1.0f));
        Is(Matter.GlowRed, new(0xFF1808, 0.3f, Kind: 13, Grain: 5)); Is(Matter.GlowGreen, new(0x28FF50, 0.3f, Kind: 13, Grain: 3)); Is(Matter.GlowBlue, new(0x2050FF, 0.3f, Kind: 13, Grain: 6)); Is(Matter.GlowGold, new(0xFFB030, 0.3f, Kind: 13, Grain: 5)); Is(Matter.GlowPink, new(0xFF30A0, 0.3f, Kind: 13, Grain: 5));
        Is(Matter.Red, new(0xB3201F, 0.38f)); Is(Matter.Orange, new(0xD9621B, 0.40f)); Is(Matter.Yellow, new(0xE0B11F, 0.40f)); Is(Matter.Lime, new(0x5DA72E, 0.40f)); Is(Matter.Teal, new(0x1E8E8C, 0.40f)); Is(Matter.Navy, new(0x24376F, 0.42f)); Is(Matter.Violet, new(0x5B3591, 0.40f)); Is(Matter.Pink, new(0xD5447F, 0.40f));
        Is(Matter.Cream, new(0xCFC4A8, 0.55f)); Is(Matter.Paper, new(0xDCD7CA, 0.80f, Kind: 0)); Is(Matter.Silver, new(0x9EA1A7, 0.32f, 0.6f, 1, 0.1f)); Is(Matter.Chrome, new(0xD8DADF, 0.12f, 1, 0)); Is(Matter.Brown, new(0x5A3A24, 0.5f)); Is(Matter.Leather, new(0x2A211D, 0.45f, Grain: 0.7f)); Is(Matter.Ceiling, new(0xD9D5CB, 0.9f, Kind: 3)); Is(Matter.Guitar, new(0xC98A4A, 0.22f, Kind: 2, Coat: 0.5f)); Is(Matter.BallOrange, new(0xB9551F, 0.6f, Grain: 0.9f));
        Is(Matter.N64Shell, new(0x303136, 0.42f, Grain: 0.35f)); Is(Matter.N64Grey, new(0x8E8D90, 0.42f)); Is(Matter.N64Cart, new(0x77787C, 0.50f)); Is(Matter.PadYellow, new(0xE3AE1E, 0.32f)); Is(Matter.PadBlue, new(0x2147A6, 0.32f)); Is(Matter.PadGreen, new(0x1F8A4C, 0.32f));
        Is(Matter.PsxGrey, new(0x97979A, 0.50f)); Is(Matter.PsxDark, new(0x5E5E63, 0.50f)); Is(Matter.DiscBack, new(0x0B0B12, 0.10f, 0.35f, 23, Coat: 0.8f)); Is(Matter.DiscSilver, new(0x8E9098, 0.16f, 0.75f, 23, Coat: 0.8f)); Is(Matter.DiscEdge, new(0x9A9DA6, 0.18f, 0.8f, 0)); Is(Matter.Jewel, new(0x3A3B40, 0.12f, Kind: 0, Coat: 0.6f));
        Is(Matter.LedGreen, new(0x28FF60, 0.3f, Kind: 8)); Is(Matter.BoxEdge, new(0xFFFFFF, 0.42f, Kind: 11)); Is(Matter.PageFront, new(0xEDEAE0, 0.55f, Kind: 16)); Is(Matter.PageBack, new(0xEDEAE0, 0.55f, Kind: 16));
        for (var m = Matter.Own; m <= Matter.OwnSeenB; m++) Is(m, new(0xFFFFFF, 0.6f, Kind: m >= Matter.OwnSeen ? 18 : 17));
        Is(Matter.PsxKey, new(0x35363B, 0.42f)); Is(Matter.PadBlack, new(0x28282C, 0.36f, Grain: 0.4f)); Is(Matter.MattBlack, new(0x28282B, 0.48f, Grain: 0.5f)); Is(Matter.Piano, new(0x08080A, 0.10f, Kind: 0, Coat: 0.5f)); Is(Matter.Smoke, new(0x2C2D33, 0.10f, Kind: 0, Coat: 0.6f));
        Is(Matter.GridBlue, new(0x2A62C8, 0.30f)); Is(Matter.SteelGrey, new(0xAEB0B6, 0.45f)); Is(Matter.Beige, new(0xB9B3A0, 0.55f)); Is(Matter.Gem, new(0x2C9A2E, 0.14f, Coat: 0.7f)); Is(Matter.Mint, new(0x8FA9A2, 0.45f));
        Is(Matter.BoxInner, new(0xB7AFA0, 0.92f, Kind: 0)); Is(Matter.CaseFilm, new(0x0E0E10, 0.40f, Kind: 21, Coat: 1)); Is(Matter.Ribbed, new(0x121214, 0.34f, Kind: 19, Coat: 0.8f)); Is(Matter.Clear, new(0xE4EAEE, 0.06f, Kind: 20, Coat: 1));
        Is(Matter.ClearCase, new(0x767E84, 0.10f, Kind: 21, Coat: 1)); Is(Matter.XboxCase, new(0x246E1A, 0.16f, Kind: 21, Coat: 0.9f)); Is(Matter.TrayCard, new(0xE2E0DA, 0.45f, Kind: 21, Coat: 0.8f));
        Is(Matter.Marquee, new(0xFFFFFF, 0.24f, Kind: 22)); Is(Matter.WiiUCase, new(0x0A6E9E, 0.18f, Kind: 21, Coat: 0.9f));
        Is(Matter.Cart, new(0x858489, 0.55f, Kind: 25, Grain: 1.0f)); Is(Matter.CartGloss, new(0x151517, 0.30f, Kind: 25, Grain: 0.22f)); Is(Matter.Shutter, new(0xC2C5CA, 0.30f, 0.5f, 1, 0.12f)); Is(Matter.Magnetic, new(0x33251E, 0.24f, 0.4f, 0)); Is(Matter.CartWhite, new(0xC9CAC6, 0.50f, Kind: 25, Grain: 0.7f)); Is(Matter.CartSilver, new(0x9A9CA2, 0.50f, Kind: 25, Grain: 1.0f)); Is(Matter.CartClear, new(0x50555E, 0.12f, Kind: 26)); Is(Matter.Circuit, new(0x164A2C, 0.34f, Kind: 24));
        Is(Matter.Pad, new(0xC79A3E, 0.30f, 0.40f, 0)); Is(Matter.Bolt, new(0x6B675E, 0.36f, 0.35f)); Is(Matter.PrintDark, new(0x2B2B30, 0.42f, Kind: 0)); Is(Matter.PrintGrey, new(0x57555B, 0.42f, Kind: 0)); Is(Matter.PrintBlack, new(0x0E0E10, 0.36f, Kind: 0)); Is(Matter.PrintPale, new(0x9C9AA0, 0.48f, Kind: 0));
        return all;
    }
}
