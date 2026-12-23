using System.Numerics;
using VibeCast.Retro.Room;

/// <summary>
/// Photographs a shape in a small studio: follows light through it, ray by ray. Slow, and only for pictures that are made once.
/// The studio is dark with soft lights around it, so that even a black console has bright edges.
/// </summary>
internal sealed class Trace
{
    private readonly struct Tri(Vertex a, Vertex b, Vertex c, int part)
    {
        public readonly Vector3 A = a.At, E1 = b.At - a.At, E2 = c.At - a.At, Na = a.Normal, Nb = b.Normal, Nc = c.Normal;
        public readonly Vector2 Ua = a.Uv, Ub = b.Uv, Uc = c.Uv;
        public readonly int Matter = (int)a.Matter, Part = part;
        public Vector3 Low => Vector3.Min(A, Vector3.Min(A + E1, A + E2));
        public Vector3 High => Vector3.Max(A, Vector3.Max(A + E1, A + E2));
    }
    private struct Box { public Vector3 Low, High; public int First, Count; } // Count 0: First is the left one of two boxes.

    private readonly List<Tri> _tris = [];
    private Tri[] _all = [];
    private Box[] _boxes = [];
    private int _used;
    private readonly byte[] _writing;
    private readonly Func<int, Vector2, Vector3>? _screen;
    public readonly Finish[] Finishes = (Finish[])Matters.All.Clone();

    /// <param name="writing">The sheet with the words, and what the glass of a part shows.</param>
    public Trace(byte[] writing, Func<int, Vector2, Vector3>? screen) => (_writing, _screen) = (writing, screen);

    /// <param name="part">1 and 3 for a glass that shows a picture, 2 for a lamp that is on.</param>
    public void Add(Mesh m, Matrix4x4 at, int part)
    {
        Vertex V(int i) { var v = m.Vertices[i]; return v with { At = Vector3.Transform(v.At, at), Normal = Vector3.Normalize(Vector3.TransformNormal(v.Normal, at)) }; }
        for (var i = 0; i + 2 < m.Indices.Count; i += 3) _tris.Add(new(V(m.Indices[i]), V(m.Indices[i + 1]), V(m.Indices[i + 2]), part));
    }

    public IEnumerable<Vector3> Corners => _tris.SelectMany(t => new[] { t.A, t.A + t.E1, t.A + t.E2 });

    public void Build()
    {
        _all = [.. _tris];
        _boxes = new Box[_all.Length * 2 + 2];
        _used = 1;
        Split(0, 0, _all.Length);
    }

    private void Split(int at, int first, int count)
    {
        var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        var (cl, ch) = (low, high);
        for (var i = first; i < first + count; i++) { var (l, h) = (_all[i].Low, _all[i].High); (low, high) = (Vector3.Min(low, l), Vector3.Max(high, h)); var m = (l + h) / 2; (cl, ch) = (Vector3.Min(cl, m), Vector3.Max(ch, m)); }
        _boxes[at] = new() { Low = low - new Vector3(1e-6f), High = high + new Vector3(1e-6f), First = first, Count = count };
        if (count <= 4) return;
        // Where the two halves are the smallest.
        const int bins = 16;
        var (best, way, cut) = (float.MaxValue, -1, 0f);
        static float Side(Vector3 l, Vector3 h) { var d = Vector3.Max(h - l, Vector3.Zero); return d.X * d.Y + d.Y * d.Z + d.Z * d.X; }
        for (var a = 0; a < 3; a++)
        {
            var wide = ch[a] - cl[a];
            if (wide < 1e-7f) continue;
            var (n, l, h) = (new int[bins], Enumerable.Repeat(new Vector3(float.MaxValue), bins).ToArray(), Enumerable.Repeat(new Vector3(float.MinValue), bins).ToArray());
            for (var i = first; i < first + count; i++) { var (tl, th) = (_all[i].Low, _all[i].High); var b = Math.Min(bins - 1, (int)(((tl[a] + th[a]) / 2 - cl[a]) / wide * bins)); n[b]++; l[b] = Vector3.Min(l[b], tl); h[b] = Vector3.Max(h[b], th); }
            for (var c = 1; c < bins; c++)
            {
                var (nl, nr, ll, lh, rl, rh) = (0, 0, new Vector3(float.MaxValue), new Vector3(float.MinValue), new Vector3(float.MaxValue), new Vector3(float.MinValue));
                for (var b = 0; b < bins; b++) if (b < c) { nl += n[b]; ll = Vector3.Min(ll, l[b]); lh = Vector3.Max(lh, h[b]); } else { nr += n[b]; rl = Vector3.Min(rl, l[b]); rh = Vector3.Max(rh, h[b]); }
                if (nl == 0 || nr == 0) continue;
                var cost = nl * Side(ll, lh) + nr * Side(rl, rh);
                if (cost < best) (best, way, cut) = (cost, a, cl[a] + wide * c / bins);
            }
        }
        if (way < 0) return;
        var left = first;
        for (var i = first; i < first + count; i++) if ((_all[i].Low[way] + _all[i].High[way]) / 2 < cut) { (_all[i], _all[left]) = (_all[left], _all[i]); left++; }
        if (left == first || left == first + count) return;
        var two = _used; _used += 2;
        _boxes[at].First = two; _boxes[at].Count = 0;
        Split(two, first, left - first);
        Split(two + 1, left, first + count - left);
    }

    private static float In(in Box b, Vector3 o, Vector3 k, float far)
    {
        var (p, q) = ((b.Low - o) * k, (b.High - o) * k);
        var (lo, hi) = (Vector3.Min(p, q), Vector3.Max(p, q));
        var (n, f) = (Math.Max(Math.Max(lo.X, lo.Y), Math.Max(lo.Z, 0)), Math.Min(Math.Min(hi.X, hi.Y), Math.Min(hi.Z, far)));
        return n <= f ? n : float.MaxValue;
    }

    private int Hit(Vector3 o, Vector3 d, out float far, out float u, out float v)
    {
        (far, u, v) = (float.MaxValue, 0, 0);
        var hit = -1;
        var k = new Vector3(1 / (Math.Abs(d.X) < 1e-9f ? 1e-9f : d.X), 1 / (Math.Abs(d.Y) < 1e-9f ? 1e-9f : d.Y), 1 / (Math.Abs(d.Z) < 1e-9f ? 1e-9f : d.Z));
        Span<int> open = stackalloc int[96];
        var n = 0;
        open[n++] = 0;
        while (n > 0)
        {
            ref readonly var b = ref _boxes[open[--n]];
            if (In(b, o, k, far) == float.MaxValue) continue;
            if (b.Count == 0)
            {
                var (p, q) = (In(_boxes[b.First], o, k, far), In(_boxes[b.First + 1], o, k, far));
                var near = p <= q ? 0 : 1;
                if (Math.Max(p, q) < float.MaxValue) open[n++] = b.First + 1 - near;
                if (Math.Min(p, q) < float.MaxValue) open[n++] = b.First + near;
                continue;
            }
            for (var i = b.First; i < b.First + b.Count; i++)
            {
                ref readonly var t = ref _all[i];
                var pv = Vector3.Cross(d, t.E2);
                var det = Vector3.Dot(t.E1, pv);
                if (Math.Abs(det) < 1e-16f) continue;
                var tv = o - t.A;
                var a = Vector3.Dot(tv, pv) / det;
                if (a is < 0 or > 1) continue;
                var qv = Vector3.Cross(tv, t.E1);
                var c = Vector3.Dot(d, qv) / det;
                if (c < 0 || a + c > 1) continue;
                var l = Vector3.Dot(t.E2, qv) / det;
                if (l <= 1e-6f || l >= far) continue;
                (far, u, v, hit) = (l, a, c, i);
            }
        }
        return hit;
    }

    // ---- The studio ----

    private static float Soft(float x, float a, float b) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }

    /// <summary>The light from a direction. The camera is towards z.</summary>
    private static Vector3 Studio(Vector3 d)
    {
        var c = Vector3.Lerp(new(0.10f, 0.11f, 0.14f), new(0.42f, 0.45f, 0.52f), Soft(d.Y, -0.6f, 0.9f));
        // A large soft light above and to the left, a cool one behind, and a warm strip at the right.
        static float Lamp(Vector3 d, Vector3 at, float inner, float outer) => Soft(Vector3.Dot(d, Vector3.Normalize(at)), outer, inner);
        c += new Vector3(5.6f, 5.3f, 4.9f) * Lamp(d, new(-0.62f, 0.95f, 0.55f), 0.94f, 0.84f);
        c += new Vector3(3.6f, 4.2f, 5.4f) * Lamp(d, new(0.30f, 0.55f, -1.0f), 0.93f, 0.80f);
        c += new Vector3(2.6f, 2.2f, 1.8f) * Lamp(d, new(1.0f, 0.22f, 0.20f), 0.95f, 0.88f);
        c += new Vector3(1.5f, 1.8f, 2.4f) * Lamp(d, new(-1.0f, 0.15f, -0.35f), 0.95f, 0.88f);
        c += new Vector3(0.55f, 0.55f, 0.55f) * Lamp(d, new(0.10f, 0.30f, 1.0f), 0.95f, 0.70f);
        return c;
    }

    private static Vector3 Any(Vector3 n, Random r) // more towards n, as rough things shine
    {
        while (true)
        {
            var p = new Vector3(r.NextSingle() * 2 - 1, r.NextSingle() * 2 - 1, r.NextSingle() * 2 - 1);
            var l = p.LengthSquared();
            if (l is > 1 or < 1e-6f) continue;
            var d = n + p / MathF.Sqrt(l);
            if (d.LengthSquared() > 1e-6f) return Vector3.Normalize(d);
        }
    }

    private (Vector3 Light, float Cover) Follow(Vector3 o, Vector3 d, Random r)
    {
        var (light, left) = (Vector3.Zero, Vector3.One);
        var seen = false;
        for (var (bounce, through) = (0, 0); bounce < 6 && through < 24;)
        {
            var h = Hit(o, d, out var far, out var u, out var v);
            if (h < 0) return seen ? (light + left * Studio(d), 1) : (Vector3.Zero, 0);
            ref readonly var t = ref _all[h];
            var at = o + d * far;
            var n = Vector3.Normalize(t.Na * (1 - u - v) + t.Nb * u + t.Nc * v);
            var flat = Vector3.Normalize(Vector3.Cross(t.E1, t.E2));
            if (Vector3.Dot(flat, n) < 0) flat = -flat;
            if (Vector3.Dot(flat, d) > 0) (flat, n) = (-flat, -n);
            if (Vector3.Dot(n, d) > -0.01f) n = Vector3.Normalize(n - d * (Vector3.Dot(n, d) + 0.01f));
            var uv = t.Ua * (1 - u - v) + t.Ub * u + t.Uc * v;
            var f = Finishes[t.Matter];
            var colour = Renderer.Linear(f.Colour);
            if (f.Kind == 9)
            {
                const int size = Renderer.WritingSize;
                var (x, y) = (Math.Clamp((int)(uv.X * size), 0, size - 1), Math.Clamp((int)(uv.Y * size), 0, size - 1));
                var p = (y * size + x) * 4;
                var a = _writing[p + 3] / 255f;
                if (r.NextSingle() >= a) { o = at + d * 2e-5f; through++; continue; }
                colour = Renderer.Linear((uint)(Math.Min(255, _writing[p + 2] / a) * 65536) & 0xFF0000 | (uint)(Math.Min(255, _writing[p + 1] / a) * 256) & 0xFF00 | (uint)Math.Min(255, _writing[p] / a));
            }
            seen = true;
            var shows = t.Part is 1 or 3;
            if (shows) light += left * _screen!(t.Part, uv);
            else if (t.Part == 2 || f.Kind is 8 or 13) light += left * colour * 2.4f;
            // A mirror for some of it, more at a slant, and the rest goes everywhere.
            var cos = Math.Max(0, -Vector3.Dot(n, d));
            var bare = Vector3.Lerp(new(0.04f), colour, f.Metal);
            var mirror = bare + (Vector3.One - bare) * MathF.Pow(1 - cos, 5) * (1 - 0.6f * f.Rough);
            var rough = shows ? 0.08f : f.Rough;
            if (f.Coat > 0 && r.NextSingle() < 0.5f) rough = 0.08f;
            var chance = Math.Clamp((mirror.X + mirror.Y + mirror.Z) / 3, 0.08f, 0.95f);
            if (f.Metal > 0.95f) chance = 1;
            o = at + flat * 1e-5f;
            if (r.NextSingle() < chance)
            {
                left *= mirror / chance;
                var way = Vector3.Reflect(d, n);
                d = Vector3.Normalize(way + (Any(way, r) - way) * rough * rough * 0.9f);
                if (Vector3.Dot(d, flat) <= 0) d = Vector3.Normalize(d - flat * (Vector3.Dot(d, flat) * 1.02f - 0.001f));
            }
            else
            {
                left *= (Vector3.One - mirror) * colour * (1 - f.Metal) / (1 - chance);
                if (shows) left *= 0.1f;
                d = Any(n, r);
                if (Vector3.Dot(d, flat) <= 0) d = Vector3.Reflect(d, flat);
            }
            bounce++;
            var most = Math.Max(left.X, Math.Max(left.Y, left.Z));
            if (most < 0.004f) break;
        }
        return (light, seen ? 1 : 0);
    }

    /// <summary>The picture, not premultiplied, fitted closely around the shape.</summary>
    /// <param name="yaw">How far it is turned, and from how high it is seen, in degrees.</param>
    /// <param name="high">How high the picture is, or lower when it would be wider than wide.</param>
    public (byte[] Bgra, int W, int H) Picture(float yaw, float pitch, int wide, int high, int rays, float bright)
    {
        var turn = Matrix4x4.CreateRotationY(yaw * MathF.PI / 180) * Matrix4x4.CreateRotationX(pitch * MathF.PI / 180);
        for (var i = 0; i < _tris.Count; i++)
        {
            var t = _tris[i];
            Vertex V(Vector3 p, Vector3 n, Vector2 uv) => new(Vector3.Transform(p, turn), Vector3.TransformNormal(n, turn), uv, t.Matter);
            _tris[i] = new(V(t.A, t.Na, t.Ua), V(t.A + t.E1, t.Nb, t.Ub), V(t.A + t.E2, t.Nc, t.Uc), t.Part);
        }
        Build();
        var (low, top) = (_boxes[0].Low, _boxes[0].High);
        var middle = (low + top) / 2;
        // From rather far away, so that nothing is bent.
        var eye = middle + Vector3.UnitZ * (top - low).Length() * 4.2f;
        var (x0, x1, y0, y1) = (float.MaxValue, float.MinValue, float.MaxValue, float.MinValue);
        foreach (var c in Corners) { var p = c - eye; var (x, y) = (p.X / -p.Z, p.Y / -p.Z); (x0, x1, y0, y1) = (Math.Min(x0, x), Math.Max(x1, x), Math.Min(y0, y), Math.Max(y1, y)); }
        var step = Math.Max((x1 - x0) / (wide - 4), (y1 - y0) / (high - 4));
        var (w, h) = ((int)Math.Ceiling((x1 - x0) / step) + 4, (int)Math.Ceiling((y1 - y0) / step) + 4);
        var all = new byte[w * h * 4];
        Parallel.For(0, h, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, y =>
        {
            var r = new Random(y * 7919 + 1);
            for (var x = 0; x < w; x++)
            {
                var (sum, cover) = (Vector3.Zero, 0f);
                for (var s = 0; s < rays; s++)
                {
                    var (px, py) = (x + r.NextSingle(), y + r.NextSingle());
                    var d = Vector3.Normalize(new((x0 + x1) / 2 + (px - w / 2f) * step, (y0 + y1) / 2 - (py - h / 2f) * step, -1));
                    var (l, c) = Follow(eye, d, r);
                    if (c == 0) continue;
                    sum += Vector3.Min(l, new(12));
                    cover++;
                }
                if (cover == 0) continue;
                var v = Tone(sum / cover * bright);
                var p = (y * w + x) * 4;
                (all[p], all[p + 1], all[p + 2], all[p + 3]) = ((byte)(v.Z * 255 + 0.5f), (byte)(v.Y * 255 + 0.5f), (byte)(v.X * 255 + 0.5f), (byte)(cover / rays * 255 + 0.5f));
            }
        });
        return (all, w, h);
    }

    private static Vector3 Tone(Vector3 c)
    {
        // Bright parts fade out softly and keep their colour.
        static float One(float x) { x = x < 0.6f ? x : 0.6f + 0.4f * (1 - MathF.Exp(-(x - 0.6f) / 0.4f)); return MathF.Pow(Math.Clamp(x, 0, 1), 1 / 2.2f); }
        return new(One(c.X), One(c.Y), One(c.Z));
    }
}
