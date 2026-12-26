using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>How far a place is from the surface of a shape. Less than 0 is inside.</summary>
internal delegate float Form(Vector3 at);

/// <summary>
/// For what is round everywhere, such as the handles of a controller: shapes that flow into each other are said as distances, and the skin is drawn
/// around them. What is flat or has edges is better made with <see cref="Mesh"/> itself.
/// </summary>
internal static class Clay
{
    /// <summary>Not all of the processor: something is drawn meanwhile.</summary>
    private static readonly ParallelOptions Some = new() { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) };

    // ---- Shapes ----

    public static Form Ball(Vector3 middle, Vector3 size)
    {
        var least = Math.Min(size.X, Math.Min(size.Y, size.Z));
        return p => { var q = (p - middle) / size; var l = q.Length(); return l < 1e-6f ? -least : (l - 1) * l / Math.Max(1e-6f, (q / size).Length()); };
    }

    /// <summary>From one place to another, with a radius at each end.</summary>
    public static Form Bar(Vector3 a, Vector3 b, float ra, float rb)
    {
        var way = b - a;
        var length = way.LengthSquared();
        return p => { var t = Math.Clamp(Vector3.Dot(p - a, way) / length, 0, 1); t = t * t * (3 - 2 * t) * 0.4f + t * 0.6f; return Vector3.Distance(p, a + way * t) - (ra + (rb - ra) * t); };
    }

    /// <summary>A handle: along a smooth curve through these places, each with a radius. It is that much deeper than wide, and smooth all along.</summary>
    public static Form Horn(float deep, params (float X, float Y, float Z, float R)[] way)
    {
        const int each = 4;
        var n = way.Length - 1;
        Vector4 P(int i) { if (i < 0) return 2 * P(0) - P(1); if (i > n) return 2 * P(n) - P(n - 1); var (x, y, z, r) = way[i]; return new(x, y, z / deep, r); }
        // Of each piece what stands before 1, t, t squared and t cubed.
        var pieces = Enumerable.Range(0, n).Select(i => { var (a, b, c, d) = (P(i - 1), P(i), P(i + 1), P(i + 2)); return (A: b, B: 0.5f * (c - a), C: 0.5f * (2 * a - 5 * b + 4 * c - d), D: 0.5f * (3 * b - a - 3 * c + d)); }).ToArray();
        (Vector4 At, Vector4 Way, Vector4 Bend) On(float t) { var i = Math.Clamp((int)t, 0, n - 1); t -= i; var (a, b, c, d) = pieces[i]; return (a + t * (b + t * (c + t * d)), b + t * (2 * c + 3 * t * d), 2 * c + 6 * t * d); }
        var line = Enumerable.Range(0, n * each + 1).Select(i => On((float)i / each).At).ToArray();
        return p =>
        {
            var q = p with { Z = p.Z / deep };
            static Vector3 Of(Vector4 v) => new(v.X, v.Y, v.Z);
            var (least, t) = (float.MaxValue, 0f);
            for (var i = 0; i < line.Length; i++) if (Vector3.Distance(q, Of(line[i])) - line[i].W is var d && d < least) (least, t) = (d, (float)i / each);
            // Far from its skin that is near enough.
            if (least > 0.02f) return least * 0.9f;
            // From the nearest of those to the nearest of all.
            var (from, to) = (Math.Max(0, t - 1f / each), Math.Min(n, t + 1f / each));
            var (away, far) = (Vector3.UnitZ, least);
            for (var k = 0; ; k++)
            {
                var (at, on, bend) = On(t);
                away = q - Of(at);
                var l = Math.Max(1e-6f, away.Length());
                (away, far) = (away / l, l - at.W);
                if (k == 3) break;
                var slope = -Vector3.Dot(away, Of(on)) - on.W;
                var side = Vector3.Dot(away, Of(on));
                var curve = (Of(on).LengthSquared() - side * side) / l - Vector3.Dot(away, Of(bend)) - bend.W;
                t = Math.Clamp(curve > 1e-5f ? t - slope / curve : t - MathF.Sign(slope) * 0.05f, from, to);
            }
            // The steepness of what was pressed flat, so that it is a distance again.
            return far / (away with { Z = away.Z / deep }).Length();
        };
    }

    /// <summary>The line on the skin of a shape where its two halves meet: from its back once around it, and nothing where the cable is.</summary>
    /// <param name="height">How high the seam is at a place.</param>
    /// <param name="back">Somewhere behind it.</param>
    public static Mesh Seam(Form f, Func<Vector2, float> height, float back, float wide, Matter m, float free = 0.005f)
    {
        float F(Vector2 q) => f(new(q, height(q)));
        (float Far, Vector2 Slope) Skin(Vector2 q) { const float e = 0.0003f; var far = F(q); return (far, new Vector2(F(q + new Vector2(e, 0)) - far, F(q + new Vector2(0, e)) - far) / e); }
        Vector2 Onto(Vector2 q, int times) { for (var k = 0; k < times; k++) { var (far, g) = Skin(q); q -= g * far / Math.Max(0.05f, g.LengthSquared()); } return q; }
        var at = new Vector2(0, back);
        for (var k = 0; k < 200 && F(at) > 0.0001f; k++) at.Y -= F(at) * 0.6f;
        var way = new List<(Vector3 At, Vector3 Out)>();
        for (var i = 0; i < 700; i++)
        {
            at = Onto(at, i == 0 ? 6 : 2);
            if (i > 14 && Math.Abs(at.X) < 0.0010f && at.Y > 0) break;
            var p = new Vector3(at, height(at));
            way.Add((p, Normal(f, p)));
            var g = Vector2.Normalize(Skin(at).Slope);
            at += new Vector2(-g.Y, g.X) * 0.0018f;
        }
        var mesh = new Mesh();
        for (var i = 0; i < way.Count; i++)
        {
            var ((a, na), (b, nb)) = (way[i], way[(i + 1) % way.Count]);
            if (a.Y > 0 && Math.Abs(a.X) < free || Vector3.Distance(a, b) is > 0.006f or < 1e-6f) continue;
            // The skin itself is only as fine as its pieces, so this lies a little over it.
            var up = Vector3.Normalize(Vector3.Cross(na + nb, b - a)) * wide / 2;
            var first = mesh.Vertices.Count;
            foreach (var (p, n) in new[] { (a - up, na), (b - up, nb), (b + up, nb), (a + up, na) }) mesh.Vertices.Add(new(p + n * 0.00012f, n, default, (int)m));
            var turned = Vector3.Dot(Vector3.Cross(b - a, 2 * up), na) < 0;
            mesh.Indices.AddRange(turned ? [first, first + 2, first + 1, first, first + 3, first + 2] : [first, first + 1, first + 2, first, first + 2, first + 3]);
        }
        return mesh;
    }

    public static Form Block(Vector3 middle, Vector3 size, float round) => p =>
    {
        var q = Vector3.Abs(p - middle) - size / 2 + new Vector3(round);
        return Vector3.Max(q, Vector3.Zero).Length() + Math.Min(Math.Max(q.X, Math.Max(q.Y, q.Z)), 0) - round;
    };

    /// <summary>How far a place is from an outline that goes counterclockwise.</summary>
    public static Func<Vector2, float> Line(Vector2[] line)
    {
        static float Away(Vector2 p, Vector2 a, Vector2 b) { var (e, w) = (b - a, p - a); return (w - e * Math.Clamp(Vector2.Dot(w, e) / Math.Max(1e-12f, e.LengthSquared()), 0, 1)).LengthSquared(); }
        bool Inside(Vector2 p)
        {
            var inside = false;
            for (int i = 0, j = line.Length - 1; i < line.Length; j = i++) if (line[i].Y > p.Y != line[j].Y > p.Y && p.X < (line[j].X - line[i].X) * (p.Y - line[i].Y) / (line[j].Y - line[i].Y) + line[i].X) inside = !inside;
            return inside;
        }
        // A map says for each small square which edges can be the nearest there, and whether all of it is inside or outside. So only a few are looked at.
        const float cell = 0.004f, half = cell * 0.7072f;
        var low = line.Aggregate(Vector2.Min) - new Vector2(0.024f);
        var size = line.Aggregate(Vector2.Max) + new Vector2(0.024f) - low;
        var (nx, ny) = ((int)(size.X / cell) + 1, (int)(size.Y / cell) + 1);
        var map = new (int[] Edges, int Side)[nx * ny];
        Parallel.For(0, ny, Some, y =>
        {
            var far = new float[line.Length];
            for (var x = 0; x < nx; x++)
            {
                var p = low + new Vector2(x + 0.5f, y + 0.5f) * cell;
                for (var i = 0; i < line.Length; i++) far[i] = MathF.Sqrt(Away(p, line[i], line[(i + 1) % line.Length]));
                var least = far.Min();
                map[y * nx + x] = ([.. Enumerable.Range(0, line.Length).Where(i => far[i] <= least + 2 * half + 1e-5f)], least <= half + 1e-5f ? 0 : Inside(p) ? -1 : 1);
            }
        });
        var all = Enumerable.Range(0, line.Length).ToArray();
        return p =>
        {
            var (x, y) = ((int)MathF.Floor((p.X - low.X) / cell), (int)MathF.Floor((p.Y - low.Y) / cell));
            var (edges, side) = x >= 0 && y >= 0 && x < nx && y < ny ? map[y * nx + x] : (all, 1);
            var least = float.MaxValue;
            foreach (var i in edges) least = Math.Min(least, Away(p, line[i], line[i + 1 == line.Length ? 0 : i + 1]));
            return (side == 0 ? Inside(p) ? -1 : 1 : side) * MathF.Sqrt(least);
        };
    }

    public static Func<Vector2, float> Ring(float radius, float x, float y) => p => Vector2.Distance(p, new(x, y)) - radius;

    /// <summary>An outline between a bottom and a top that may be different everywhere, with round edges.</summary>
    public static Form Loaf(Vector2[] line, Func<Vector2, float> bottom, Func<Vector2, float> top, float round, float under = 0) => Loaf(Line(line), bottom, top, round, under);
    public static Form Loaf(Func<Vector2, float> side, Func<Vector2, float> bottom, Func<Vector2, float> top, float round, float under = 0)
    {
        var low = under > 0 ? under : round;
        return p =>
        {
            var q = new Vector2(p.X, p.Y);
            var (d, up, down) = (side(q), p.Z - top(q), bottom(q) - p.Z);
            static float Both(float a, float b, float r) { var (x, y) = (Math.Max(a + r, 0), Math.Max(b + r, 0)); return Math.Min(Math.Max(a, b), -r) + (x > 0 || y > 0 ? MathF.Sqrt(x * x + y * y) : 0); }
            return Math.Max(Both(d, up, round), Both(d, down, low));
        };
    }

    // ---- Together ----

    /// <summary>They flow into each other over this width.</summary>
    public static Form Join(float soft, params Form[] all) => p =>
    {
        var d = all[0](p);
        for (var i = 1; i < all.Length; i++) { var e = all[i](p); var h = Math.Max(soft - Math.Abs(d - e), 0) / soft; d = Math.Min(d, e) - h * h * soft / 4; }
        return d;
    };

    /// <summary>The first without the others.</summary>
    public static Form Cut(float soft, Form from, params Form[] all) => p =>
    {
        var d = from(p);
        foreach (var f in all) { var e = -f(p); var h = Math.Max(soft - Math.Abs(d - e), 0) / soft; d = Math.Max(d, e) + h * h * soft / 4; }
        return d;
    };

    /// <summary>The same on both sides.</summary>
    public static Form Twice(Form f) => p => f(p with { X = Math.Abs(p.X) });

    public static Vector3 Normal(Form f, Vector3 p, float e = 0.0003f)
    {
        // From the four corners of a small tetrahedron.
        var (a, b, c, d) = (f(p + new Vector3(e, -e, -e)), f(p + new Vector3(-e, -e, e)), f(p + new Vector3(-e, e, -e)), f(p + new Vector3(e, e, e)));
        var n = new Vector3(a - b - c + d, -a - b + c + d, -a + b - c + d);
        return n.LengthSquared() < 1e-16f ? Vector3.UnitZ : Vector3.Normalize(n);
    }

    /// <summary>Where something stands that is put on a shape from above.</summary>
    /// <param name="tilt">How much it leans with the surface, from 0 to 1.</param>
    public static Matrix4x4 On(Form f, float x, float y, float lift = 0, float tilt = 1)
    {
        var p = new Vector3(x, y, 0.08f);
        for (var i = 0; i < 200 && f(p) is var d && d > 0.00002f; i++) p.Z -= d * 0.7f;
        var z = Vector3.Normalize(Vector3.Lerp(Vector3.UnitZ, Normal(f, p, 0.0012f), tilt));
        var right = Vector3.Normalize(Vector3.UnitX - z * z.X);
        var up = Vector3.Cross(z, right);
        p += z * lift;
        return new(right.X, right.Y, right.Z, 0, up.X, up.Y, up.Z, 0, z.X, z.Y, z.Z, 0, p.X, p.Y, p.Z, 1);
    }

    // ---- The skin ----

    /// <summary>The skin of a shape within these bounds, from pieces of about this size.</summary>
    public static Mesh Cast(Form f, Vector3 low, Vector3 high, float grid, Func<Vector3, Matter> of)
    {
        var size = high - low;
        var (nx, ny, nz) = ((int)(size.X / grid) + 2, (int)(size.Y / grid) + 2, (int)(size.Z / grid) + 2);
        var d = new float[nx * ny * nz];
        int At(int x, int y, int z) => (z * ny + y) * nx + x;
        Vector3 P(float x, float y, float z) => low + new Vector3(x, y, z) * grid;
        // Most of the room is far from the skin, and is passed over in larger steps.
        const int b = 4;
        var (bx, by) = ((nx + b - 1) / b, (ny + b - 1) / b);
        var near = new bool[bx * by * ((nz + b - 1) / b)];
        Parallel.For(0, (nz + b - 1) / b, Some, layer =>
        {
            var z = layer * b;
            for (var y = 0; y < ny; y += b)
                for (var x = 0; x < nx; x += b)
                {
                    var far = f(P(x + b / 2f, y + b / 2f, z + b / 2f));
                    var skip = Math.Abs(far) > grid * b * 1.25f;
                    near[(layer * by + y / b) * bx + x / b] = !skip;
                    if (skip) { for (var k = z; k < Math.Min(nz, z + b); k++) for (var j = y; j < Math.Min(ny, y + b); j++) for (var i = x; i < Math.Min(nx, x + b); i++) d[At(i, j, k)] = far; continue; }
                    // The same once more in the pieces that are near.
                    for (var k = z; k < Math.Min(nz, z + b); k += 2)
                        for (var j = y; j < Math.Min(ny, y + b); j += 2)
                            for (var i = x; i < Math.Min(nx, x + b); i += 2)
                            {
                                far = f(P(i + 0.5f, j + 0.5f, k + 0.5f));
                                skip = Math.Abs(far) > grid * 2;
                                for (var w = k; w < Math.Min(nz, k + 2); w++) for (var v = j; v < Math.Min(ny, j + 2); v++) for (var u = i; u < Math.Min(nx, i + 2); u++) d[At(u, v, w)] = skip ? far : f(P(u, v, w));
                            }
                }
        });
        var m = new Mesh();
        var places = new List<Vector3>();
        var numbers = new int[d.Length];
        Span<float> c = stackalloc float[8];
        for (var z = 0; z < nz - 1; z++)
            for (var y = 0; y < ny - 1; y++)
                for (var x = 0; x < nx - 1; x++)
                {
                    // The skin only runs through pieces that are near it.
                    if (x % b == 0 && !near[(z / b * by + y / b) * bx + x / b]) { x += b - 1; continue; }
                    var inside = 0;
                    for (var i = 0; i < 8; i++) { c[i] = d[At(x + (i & 1), y + (i >> 1 & 1), z + (i >> 2))]; if (c[i] < 0) inside++; }
                    if (inside is 0 or 8) continue;
                    var (sum, count) = (Vector3.Zero, 0);
                    for (var i = 0; i < 8; i++)
                        for (var axis = 1; axis < 8; axis <<= 1)
                            if ((i & axis) == 0 && c[i] < 0 != c[i | axis] < 0)
                            {
                                var t = c[i] / (c[i] - c[i | axis]);
                                sum += new Vector3((i & 1) + (axis == 1 ? t : 0), (i >> 1 & 1) + (axis == 2 ? t : 0), (i >> 2) + (axis == 4 ? t : 0));
                                count++;
                            }
                    sum /= count;
                    places.Add(P(x + sum.X, y + sum.Y, z + sum.Z));
                    numbers[At(x, y, z)] = places.Count;
                }
        var normals = new Vector3[places.Count];
        var skin = places.ToArray();
        Parallel.For(0, skin.Length, Some, n =>
        {
            skin[n] -= Normal(f, skin[n]) * Math.Clamp(f(skin[n]), -grid, grid);
            normals[n] = Normal(f, skin[n]);
        });
        var made = new Dictionary<(int, Matter), int>();
        int Point(int n, Matter matter)
        {
            if (made.TryGetValue((n, matter), out var at)) return at;
            m.Vertices.Add(new(skin[n], normals[n], default, (int)matter));
            return made[(n, matter)] = m.Vertices.Count - 1;
        }
        void Four(int e, int g, int h, int i, bool turned)
        {
            if (e == 0 || g == 0 || h == 0 || i == 0) return;
            var (q, r, s, t) = (e - 1, g - 1, h - 1, i - 1);
            var matter = of((skin[q] + skin[r] + skin[s] + skin[t]) / 4);
            var (v0, v1, v2, v3) = (Point(q, matter), Point(r, matter), Point(s, matter), Point(t, matter));
            m.Indices.AddRange(turned ? [v0, v2, v1, v0, v3, v2] : [v0, v1, v2, v0, v2, v3]);
        }
        for (var z = 1; z < nz - 1; z++)
            for (var y = 1; y < ny - 1; y++)
                for (var x = 1; x < nx - 1; x++)
                {
                    var a = d[At(x, y, z)] < 0;
                    if (a != d[At(x + 1, y, z)] < 0) Four(numbers[At(x, y - 1, z - 1)], numbers[At(x, y, z - 1)], numbers[At(x, y, z)], numbers[At(x, y - 1, z)], !a);
                    if (a != d[At(x, y + 1, z)] < 0) Four(numbers[At(x - 1, y, z - 1)], numbers[At(x - 1, y, z)], numbers[At(x, y, z)], numbers[At(x, y, z - 1)], !a);
                    if (a != d[At(x, y, z + 1)] < 0) Four(numbers[At(x - 1, y - 1, z)], numbers[At(x, y - 1, z)], numbers[At(x, y, z)], numbers[At(x - 1, y, z)], !a);
                }
        return m;
    }

    public static Mesh Cast(Form f, Vector3 low, Vector3 high, float grid, Matter m) => Cast(f, low, high, grid, _ => m);
}
