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

    public static Form Block(Vector3 middle, Vector3 size, float round) => p =>
    {
        var q = Vector3.Abs(p - middle) - size / 2 + new Vector3(round);
        return Vector3.Max(q, Vector3.Zero).Length() + Math.Min(Math.Max(q.X, Math.Max(q.Y, q.Z)), 0) - round;
    };

    /// <summary>How far a place is from an outline that goes counterclockwise.</summary>
    public static Func<Vector2, float> Line(Vector2[] line) => p =>
    {
        var (least, inside) = (float.MaxValue, false);
        for (int i = 0, j = line.Length - 1; i < line.Length; j = i++)
        {
            var (e, w) = (line[j] - line[i], p - line[i]);
            var d = w - e * Math.Clamp(Vector2.Dot(w, e) / Math.Max(1e-12f, e.LengthSquared()), 0, 1);
            least = Math.Min(least, d.LengthSquared());
            if (line[i].Y > p.Y != line[j].Y > p.Y && p.X < (line[j].X - line[i].X) * (p.Y - line[i].Y) / (line[j].Y - line[i].Y) + line[i].X) inside = !inside;
        }
        return inside ? -MathF.Sqrt(least) : MathF.Sqrt(least);
    };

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
        var n = new Vector3(f(p with { X = p.X + e }) - f(p with { X = p.X - e }), f(p with { Y = p.Y + e }) - f(p with { Y = p.Y - e }), f(p with { Z = p.Z + e }) - f(p with { Z = p.Z - e }));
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
        Parallel.For(0, (nz + b - 1) / b, layer =>
        {
            var z = layer * b;
            for (var y = 0; y < ny; y += b)
                for (var x = 0; x < nx; x += b)
                {
                    var far = f(P(x + b / 2f, y + b / 2f, z + b / 2f));
                    var skip = Math.Abs(far) > grid * b * 1.25f;
                    for (var k = z; k < Math.Min(nz, z + b); k++) for (var j = y; j < Math.Min(ny, y + b); j++) for (var i = x; i < Math.Min(nx, x + b); i++) d[At(i, j, k)] = skip ? far : f(P(i, j, k));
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
        Parallel.For(0, skin.Length, n =>
        {
            for (var i = 0; i < 2; i++) skin[n] -= Normal(f, skin[n]) * Math.Clamp(f(skin[n]), -grid, grid) * 0.9f;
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
