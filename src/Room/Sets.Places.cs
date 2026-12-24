using System.Numerics;

namespace VibeCast.Retro.Room;

// The places that games have in the looks that have no boards, see Showcase.
internal static partial class Skins
{
    /// <summary>The middle of the foot of a box, from front to back.</summary>
    private const float Stood = Plan.ShelfFront - 0.046f;
    private static readonly Matrix4x4 AsIs = Matrix4x4.Identity;

    private static Mesh Flat(Mesh m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Matter of)
    {
        var (n, i) = (Vector3.Normalize(Vector3.Cross(b - a, d - a)), m.Vertices.Count);
        foreach (var p in new[] { a, b, c, d }) m.Vertices.Add(new(p, n, new(p.X, p.Y), (int)of));
        m.Indices.AddRange([i, i + 1, i + 2, i, i + 2, i + 3]);
        return m;
    }

    /// <summary>A piece of a wall with an opening in it, and what is seen of its thickness and behind it.</summary>
    /// <param name="low">The lower left corner of the piece, and the upper right one.</param>
    /// <param name="inside">Whether a point belongs to the opening, seen from its middle.</param>
    private static Mesh Opening(Matter wall, Matter within, Matter behind, Vector2 low, Vector2 high, Vector2 mid, Func<Vector2, bool> inside, float front, float deep, Matter rim, float thick)
    {
        const int n = 72;
        var ways = Enumerable.Range(0, n).Select(i => MathF.Tau * i / n)
            .Concat(new[] { low, new(high.X, low.Y), new(low.X, high.Y), high }.Select(p => { var a = MathF.Atan2(p.Y - mid.Y, p.X - mid.X); return a < 0 ? a + MathF.Tau : a; })).Order().ToArray();
        var (edge, outer) = (new List<Vector2>(), new List<Vector2>());
        foreach (var a in ways)
        {
            var (s, c) = MathF.SinCos(a);
            var far = MathF.Min(MathF.Abs(c) < 1e-5f ? 99 : ((c > 0 ? high.X : low.X) - mid.X) / c, MathF.Abs(s) < 1e-5f ? 99 : ((s > 0 ? high.Y : low.Y) - mid.Y) / s);
            var (from, to) = (0f, far);
            for (var i = 0; i < 20; i++) { var h = (from + to) / 2; if (inside(new Vector2(c, s) * h)) from = h; else to = h; }
            edge.Add(mid + new Vector2(c, s) * from);
            outer.Add(mid + new Vector2(c, s) * far);
        }
        var m = new Mesh();
        for (var i = 0; i < edge.Count; i++)
        {
            var (a, b, c, d) = (edge[i], outer[i], outer[(i + 1) % edge.Count], edge[(i + 1) % edge.Count]);
            if (Vector2.DistanceSquared(a, d) < 1e-10f) continue;
            if (Vector2.DistanceSquared(b, c) > 1e-10f) Flat(m, new(a, front), new(b, front), new(c, front), new(d, front), wall);
            Flat(m, new(a, front - deep), new(a, front), new(d, front), new(d, front - deep), within);
        }
        m.Quad(new((low + high) / 2, front - deep), X * (high.X - low.X), Y * (high.Y - low.Y), behind);
        return m.Cord([.. edge.Append(edge[0]).Select(p => new Vector3(p, front + 0.001f))], thick, rim, 6);
    }

    private static Mesh Candle(float high) => Pole(Matter.OwnG, 0, 0, 12, (0.0085f, 0), (0.0078f, 0.004f), (0.0068f, 0.006f), (0.0064f, high), (0.002f, high + 0.001f));

    // ---- Under the sea: a bubble for each ----

    private static float BubbleOf(Vector3 b) => MathF.Sqrt(b.X * b.X + b.Y * b.Y) / 2 * 1.07f;
    private static Showcase SeaPlaces()
    {
        // One bubble for all sizes, and the edge that keeps the light.
        var ball = Ball(Matter.Clear, 1, 40, 1);
        var rim = new Mesh();
        void Arc(float from, float to, float at, float thick, Matter of) => rim.Cord([.. Enumerable.Range(0, 17).Select(i => { var (s, c) = MathF.SinCos((from + (to - from) * i / 16) * Deg); return new Vector3(c * at, s * at, 0.22f); })], thick, of, 8);
        rim.Put(Ring(Matter.White, new(0, 0, 0.09f), 1, 0.013f, false, 56));
        Arc(112, 158, 0.92f, 0.034f, Matter.Glass); Arc(97, 106, 0.92f, 0.030f, Matter.Glass); Arc(298, 334, 0.94f, 0.016f, Matter.Glass);
        var small = new Mesh();
        foreach (var (x, y, r) in new[] { (0.80f, 0.86f, 0.085f), (0.94f, 0.70f, 0.045f), (0.70f, 1.02f, 0.040f) }) small.Put(Ring(Matter.White, new(x, y, 0.09f), r, 0.008f, false, 24)).Put(Ball(Matter.Glass, r * 0.22f, 8), x - r * 0.45f, y + r * 0.45f, 0.12f);
        var few = new Mesh();
        foreach (var (x, y, r) in new[] { (-0.86f, -0.80f, 0.070f), (-0.98f, -0.64f, 0.036f) }) few.Put(Ring(Matter.White, new(x, y, 0.09f), r, 0.008f, false, 24)).Put(Ball(Matter.Glass, r * 0.22f, 8), x - r * 0.45f, y + r * 0.45f, 0.12f);
        return new()
        {
            Takes = b => new Vector2(2 * BubbleOf(b) + 0.018f),
            Around = (b, _) =>
            {
                var at = Matrix4x4.CreateScale(BubbleOf(b)) * Matrix4x4.CreateTranslation(0, b.Y / 2, 0);
                return [new(rim, at), new(small, at, Only: 0), new(few, at, Only: 1), new(ball, Matrix4x4.CreateScale(0.995f, 0.995f, 0.55f) * at * Matrix4x4.CreateTranslation(0, 0, -0.015f))];
            },
            Stands = (i, _, _, _) => new(0.004f * MathF.Sin(i * 2.3f), 0.007f * MathF.Sin(i * 1.7f), 0, 0, 0, 2.2f * MathF.Sin(i * 3.1f)),
            Star = b => new(0, b.Y / 2 - BubbleOf(b) + 0.014f, 0.045f),
            Sign = new(0, 0.045f, 0),
        };
    }
    /// <summary>Nothing but its sign: a plank that hangs from floats.</summary>
    private static Mesh SeaBay(int rows, float pitch)
    {
        const float mid = Plan.BayStep / 2, z = Plan.ShelfFront + 0.010f;
        var y = Plan.ShelfHigh + 0.077f;
        var m = Box(Matter.DarkWood, mid, y, z, 0.250f, 0.078f, 0.012f, 0.004f);
        foreach (var s in new[] { -1, 1 })
        {
            m.Cord([new(mid + s * 0.105f, y + 0.030f, z + 0.008f), new(mid + s * 0.108f, y + 0.075f, z), new(mid + s * 0.104f, y + 0.120f, z)], 0.0032f, Matter.Cardboard, 6);
            m.Put(Ball(s < 0 ? Matter.Orange : Matter.Teal, 0.030f, 20), mid + s * 0.104f, y + 0.140f, z).Put(Ring(Matter.Cardboard, new(mid + s * 0.104f, y + 0.140f, z), 0.0305f, 0.0028f, true, 24)).Put(Ball(Matter.Cardboard, 0.007f, 8), mid + s * 0.105f, y + 0.030f, z + 0.008f);
        }
        return m;
    }

    // ---- Dragon's keep: niches in the wall of the treasury ----

    private static Showcase KeepPlaces() => new()
    {
        Takes = b => new(b.X + 0.085f, b.Y + 0.107f),
        Around = (b, step) =>
        {
            const float front = 0.050f, sill = 0.030f, arch = 0.075f;
            var (half, up) = (b.X / 2 + 0.024f, b.Y / 2 - 0.012f);
            var wall = Opening(Matter.OwnC, Matter.OwnC, Matter.OwnC, new(-step.X / 2, -sill), new(step.X / 2, step.Y - sill), new(0, b.Y / 2),
                p => MathF.Abs(p.X) < half && p.Y > -b.Y / 2 && (p.Y < up || p.X * p.X / (half * half) + (p.Y - up) * (p.Y - up) / (arch * arch) < 1), front, 0.180f, Matter.Gold, 0.0030f);
            wall.Put(Box(Matter.OwnC, 0, -0.012f, front + 0.002f, b.X + 0.076f, 0.022f, 0.026f, 0.004f));
            // Coins along the edge, and another treasure in each: candles, a goblet, or precious stones.
            var coin = new Mesh().Turned(Matter.Gold, true, true, 12, (0.0085f, -0.0012f), (0.0085f, 0.0012f));
            Mesh Coins(int seed, int many)
            {
                var m = new Mesh();
                for (var i = 0; i < many; i++)
                    m.Put(coin, Matrix4x4.CreateRotationX(MathF.PI / 2 + 0.6f * (Floating.Chance(i, seed) - 0.5f)) * Matrix4x4.CreateRotationZ(0.6f * (Floating.Chance(i, seed + 1) - 0.5f))
                        * Matrix4x4.CreateTranslation((Floating.Chance(i, seed + 2) - 0.5f) * (b.X + 0.030f), 0.003f + 0.004f * Floating.Chance(i, seed + 3), 0.032f + 0.022f * Floating.Chance(i, seed + 4)));
                return m;
            }
            Mesh Lit(float x, float high) => new Mesh().Put(Candle(high), x, 0, 0.036f).Put(Ball(Matter.LampBulb, 0.0052f, 10, 1.9f), x, high + 0.011f, 0.036f);
            var side = b.X / 2 + 0.012f;
            var goblet = new Mesh().Turned(Matter.Gold, true, true, 16, (0.009f, 0), (0.008f, 0.002f), (0.0022f, 0.005f), (0.0020f, 0.016f), (0.0085f, 0.021f), (0.0105f, 0.030f), (0.0098f, 0.038f), (0.0085f, 0.037f), (0.0070f, 0.026f));
            var gems = Coins(60, 6);
            foreach (var (x, z, of, r) in new[] { (0f, 0.036f, Matter.GlowRed, 0.0075f), (-0.014f, 0.042f, Matter.GlowBlue, 0.0062f), (-0.006f, 0.048f, Matter.GlowGreen, 0.0055f) }) gems.Put(Ball(of, r, 6, 0.8f), side + x - 0.002f, r * 0.8f, z);
            return
            [
                new(wall, AsIs, Always: true),
                new(Coins(10, 12).Put(Lit(side, 0.046f)).Put(Lit(-side, 0.030f)), AsIs, Only: 0),
                new(Coins(30, 15).Put(Lit(-side, 0.042f)).Put(goblet, Upright * Matrix4x4.CreateTranslation(side - 0.002f, 0, 0.040f)), AsIs, Only: 1),
                new(gems.Put(Lit(-side, 0.036f)), AsIs, Only: 2),
            ];
        },
        Star = _ => new(0, -0.012f, 0.0665f),
        Sign = new(0, 0, 0.004f),
    };
    private static Mesh KeepBay(int rows, float pitch)
    {
        const float w = Plan.BayStep, z = Stood - 0.035f, deep = 0.19f, low = Plan.ShelfLow - 0.030f, high = Plan.ShelfHigh - 0.030f;
        // A foot of stone, a beam on top with the teeth of a tower, and half a column where two parts meet.
        var m = Box(Matter.OwnC, w / 2, low / 2, z, w, low, deep + 0.020f).Put(Box(Matter.OwnC, w / 2, high + 0.055f, z, w, 0.110f, deep + 0.008f)).Put(Box(Matter.OwnC, w / 2, high + 0.118f, z, w, 0.018f, deep + 0.040f));
        for (var i = 0; i < 5; i++) m.Put(Box(Matter.OwnC, w * (i + 0.5f) / 5, high + 0.160f, z + 0.060f, w / 5 * 0.56f, 0.070f, 0.080f, 0.004f));
        return m.Put(KeepEnd(rows, pitch));
    }
    private static Mesh KeepEnd(int rows, float pitch) =>
        Pole(Matter.OwnC, 0, Stood + 0.050f, 20, (0.034f, 0), (0.034f, 0.075f), (0.027f, 0.085f), (0.021f, 0.105f), (0.019f, 0.70f), (0.021f, 1.27f), (0.028f, 1.29f), (0.033f, 1.31f), (0.033f, Plan.ShelfHigh + 0.10f))
            .Put(Ring(Matter.Gold, new(0, 1.285f, Stood + 0.050f), 0.0265f, 0.0030f, true, 24)).Put(Ring(Matter.Gold, new(0, 0.090f, Stood + 0.050f), 0.0265f, 0.0030f, true, 24));

    // ---- Pixel land: a block of gold under each, on steps of bricks ----

    private static Showcase PixelPlaces()
    {
        const float s = 0.40f, tall = 0.066f;
        // Blocks have their size in the shader: they are made as large as that, and then small.
        var rows = new Dictionary<int, Mesh>();
        Mesh Bricks(int n)
        {
            if (rows.TryGetValue(n, out var m)) return m;
            m = new();
            for (var i = 0; i < n; i++) m.Put(Box(Matter.OwnC, (i + 0.5f) * s, -s / 2, 0, s, s, s));
            return rows[n] = m;
        }
        var gold = Box(Matter.OwnC, s / 2, -s / 2, s / 2, s, s, s);
        var coin = new Mesh();
        // Every third has a coin beside it.
        foreach (var (y, half) in new[] { (0, 1), (1, 2), (2, 2), (3, 2), (4, 2), (5, 1) }) coin.Put(Box(Matter.Yellow, 0, (y + 0.5f) * 0.0065f, 0, half * 0.013f, 0.0065f, 0.0065f)).Put(Box(Matter.White, 0, (y + 0.5f) * 0.0065f, 0, y is 0 or 5 ? 0 : 0.0045f, 0.0066f, 0.0075f));
        return new()
        {
            Takes = b => new(b.X + 0.085f, b.Y + 0.118f),
            Around = (b, step) =>
            {
                var n = (int)MathF.Ceiling(step.X / tall);
                return
                [
                    new(Bricks(n), Matrix4x4.CreateScale(step.X / (n * s), tall / s, 0.105f / s) * Matrix4x4.CreateTranslation(-step.X / 2, 0, -0.008f), new(1 / 8f, 0, 0)),
                    new(gold, Matrix4x4.CreateScale(0.074f / s) * Matrix4x4.CreateTranslation(-0.037f, 0.002f, -0.018f), new(2 / 8f, 0, 0)),
                    new(coin, Matrix4x4.CreateTranslation(b.X / 2 + 0.024f, 0.012f, 0.020f), Only: 1),
                ];
            },
            Stands = (_, _, column, _) => new(0, 0.018f * (column % 3), 0, 0, 0),
            Star = _ => new(0.064f, -0.033f, 0.047f),
            Sign = new(0, 0.036f, 0),
        };
    }
    private static Mesh PixelBay(int rows, float pitch)
    {
        const float mid = Plan.BayStep / 2, c = 0.042f, z = Stood + 0.010f;
        var (m, y) = (new Mesh(), Plan.ShelfHigh + 0.068f);
        // An island in the air that carries the sign, with a flag on it.
        for (var i = 0; i < 6; i++)
        {
            var x = mid + (i - 2.5f) * c;
            m.Put(Box(i % 3 == 1 ? Matter.PadGreen : Matter.Lime, x, y + 0.034f, z, c - 0.001f, 0.014f, 0.112f)).Put(Box(i % 2 == 0 ? Matter.DarkWood : Matter.Brown, x, y - 0.006f, z, c - 0.001f, 0.066f, 0.104f));
            if (i is > 0 and < 5) m.Put(Box(i % 2 == 0 ? Matter.Brown : Matter.DarkWood, x, y - 0.050f, z, c - 0.001f, 0.022f, 0.070f));
        }
        m.Put(Box(Matter.White, mid - 0.085f, y + 0.131f, z, 0.010f, 0.18f, 0.010f));
        for (var i = 0; i < 4; i++) m.Put(Box(Matter.Red, mid - 0.071f + i * 0.018f, y + 0.180f, z, 0.018f, 0.072f - i * 0.018f, 0.008f));
        return m;
    }

    // ---- Haunted night: a stone for each, on a hill of old walls ----

    /// <summary>How far one line of stones is behind the one below it.</summary>
    private const float Terrace = 0.105f;
    private static Showcase HauntedPlaces() => new()
    {
        Takes = b => new(b.X + 0.095f, b.Y + 0.110f),
        Around = (b, _) =>
        {
            var (half, high) = (b.X / 2 + 0.024f, b.Y + 0.018f);
            Mesh Stone(Vector2[] top) => new Mesh().Put(Slab(Matter.OwnC, 0.034f, [new(-half, -0.03f), new(half, -0.03f), .. top]), 0, 0, -0.040f).Put(Box(Matter.OwnC, 0, -0.004f, -0.012f, 2 * half + 0.030f, 0.020f, 0.095f, 0.004f));
            Vector2 On(float x, float y) => new(x * half, high + y);
            // Round, with shoulders, and one that is pointed.
            Vector2[] round = [.. Enumerable.Range(0, 17).Select(i => { var (s, c) = MathF.SinCos(MathF.PI * i / 16); return On(c, s * 0.044f); })];
            Vector2[] shoulders = [On(1, 0), On(0.94f, 0.010f), On(0.72f, 0.012f), .. Enumerable.Range(0, 13).Select(i => { var (s, c) = MathF.SinCos(MathF.PI * i / 12); return On(0.62f * c, 0.014f + 0.032f * s); }), On(-0.72f, 0.012f), On(-0.94f, 0.010f), On(-1, 0)];
            Vector2[] pointed = [On(1, 0), On(0.80f, 0.020f), On(0.50f, 0.036f), On(0.20f, 0.045f), On(0, 0.048f), On(-0.20f, 0.045f), On(-0.50f, 0.036f), On(-0.80f, 0.020f), On(-1, 0)];
            Mesh Lit(Mesh m, float x, float h) => m.Put(Pole(Matter.White, x, 0.028f, 12, (0.0085f, 0.004f), (0.0070f, 0.008f), (0.0066f, h), (0.002f, h + 0.001f))).Put(Ball(Matter.LampBulb, 0.0052f, 10, 1.9f), x, h + 0.011f, 0.028f);
            var face = Pumpkin(Matter.OwnE, 33);
            return
            [
                new(Lit(Stone(round), half + 0.004f, 0.036f), AsIs, Only: 0),
                new(Lit(Lit(Stone(shoulders), -half - 0.002f, 0.030f), -half + 0.012f, 0.018f), AsIs, Only: 1),
                new(Lit(Stone(pointed), -half - 0.002f, 0.040f), AsIs, Only: 2),
                new(face, Matrix4x4.CreateScale(0.11f) * Matrix4x4.CreateTranslation(half + 0.008f, 0.006f, 0.030f), Only: 2),
            ];
        },
        Stands = (i, row, _, rows) => new(0, 0, -Terrace * (rows - 1 - row), 0, 0, 1.6f * MathF.Sin(i * 2.7f)),
        Star = b => new(0, b.Y + 0.036f, -0.0215f),
        Sign = new(0, 0.075f, -0.55f),
    };
    private static Mesh HauntedBay(int rows, float pitch)
    {
        const float w = Plan.BayStep;
        var m = new Mesh();
        Mesh[] rocks = [Rock(3, Matter.OwnC, 16), Rock(8, Matter.OwnC, 16), Rock(14, Matter.OwnC, 16)];
        for (var i = 0; i < rows; i++)
        {
            var (y, z) = (Plan.ShelfHigh - (i + 1) * pitch - 0.008f, Stood - Terrace * (rows - 1 - i));
            m.Put(Box(Matter.OwnG, w / 2, (y - 0.012f) / 2, z - 0.055f, w, y - 0.012f, 0.17f));
            // A wall without mortar below each line, and grass that hangs over it.
            var courses = Math.Max(1, (int)MathF.Round(MathF.Min(pitch, y) / 0.066f));
            for (var c = 0; c < courses; c++) for (var k = 0; k < 7; k++)
            {
                var n = i * 31 + c * 7 + k;
                m.Put(rocks[n % 3], Matrix4x4.CreateScale(0.168f, 0.115f, 0.085f + 0.03f * Floating.Chance(n, 3)) * Matrix4x4.CreateTranslation((k + 0.5f * (c % 2) + 0.25f) * w / 7, y - 0.036f - 0.066f * c, z + 0.020f));
            }
            for (var k = 0; k < 40; k++)
            {
                var x = w * (k + Floating.Chance(k, i)) / 40;
                m.Cord([new(x, y - 0.004f, z + 0.060f), new(x + 0.012f * (Floating.Chance(k, 40 + i) - 0.5f), y + 0.012f + 0.020f * Floating.Chance(k, 41 + i), z + 0.066f)], 0.0011f, Matter.PadGreen, 3);
            }
        }
        // The sign hangs in an arch of iron behind the last line.
        var (back, foot, up) = (Plan.ShelfFront - 0.55f, Plan.ShelfHigh - pitch - 0.02f, Plan.ShelfHigh + 0.107f);
        foreach (var s in new[] { -1, 1 })
            m.Cord([new(w / 2 + s * 0.140f, foot, back), new(w / 2 + s * 0.140f, up + 0.040f, back)], 0.0060f, Matter.OwnG, 8).Put(Ball(Matter.OwnG, 0.012f, 12), w / 2 + s * 0.140f, up + 0.048f, back)
                .Cord([new(w / 2 + s * 0.080f, up + 0.030f, back + 0.018f), new(w / 2 + s * 0.080f, up + 0.075f, back)], 0.0020f, Matter.OwnG, 5);
        return m.Cord([.. Enumerable.Range(0, 17).Select(i => { var (s, c) = MathF.SinCos(MathF.PI * i / 16); return new Vector3(w / 2 + c * 0.140f, up + 0.036f + s * 0.060f, back); })], 0.0050f, Matter.OwnG, 8);
    }

    // ---- Inside the machine: chips that hold each in a frame of light ----

    private static Showcase MachinePlaces() => new()
    {
        Takes = b => new(b.X + 0.095f, b.Y + 0.105f),
        Around = (b, _) =>
        {
            var half = b.X / 2 + 0.013f;
            var m = Box(Matter.Piano, 0, -0.018f, 0, b.X * 0.8f, 0.016f, 0.075f, 0.003f);
            for (var i = 0; i < 10; i++) m.Put(Box(Matter.OwnD, (i - 4.5f) * b.X * 0.075f, -0.021f, 0.041f, 0.006f, 0.008f, 0.010f, 0.001f));
            m.Put(Box(Matter.OwnH, 0, -0.009f, 0, b.X * 0.66f, 0.002f, 0.016f));
            m.Put(Straight(Matter.OwnH, 0.0024f, new(-half, 0, -0.012f), new(half, 0, -0.012f), new(half, b.Y + 0.018f, -0.012f), new(-half, b.Y + 0.018f, -0.012f), new(-half, 0, -0.012f)));
            return [new(m, AsIs), new(new Mesh().Quad(new(0, b.Y / 2 + 0.03f, -0.036f), X * (b.X + 0.10f), Y * (b.Y + 0.12f), Matter.OwnSeen), AsIs, new(0.5f, 0, 0))];
        },
        Stands = (_, _, _, _) => new(0, 0.008f, 0, 0, 0),
        Star = _ => new(0, -0.018f, 0.0475f),
    };
    private static Mesh MachineBay(int rows, float pitch)
    {
        const float w = Plan.BayStep;
        var m = MachineEnd(rows, pitch);
        // A board under each line, with its lines of gold.
        for (var i = 0; i < rows; i++)
        {
            var y = Plan.ShelfHigh - (i + 1) * pitch - 0.024f;
            m.Put(Box(Matter.DarkWood, w / 2, y, Stood - 0.008f, w, 0.008f, 0.130f)).Put(Box(Matter.LampFoot, w / 2, y, Stood + 0.057f, w, 0.0034f, 0.003f));
            for (var k = 0; k < 14; k++) m.Put(Box(Matter.LampFoot, w * (k + 0.5f) / 14, y + 0.0043f, Stood + 0.048f, 0.022f, 0.0008f, 0.012f));
        }
        m.Put(Box(Matter.DarkWood, w / 2, Plan.ShelfHigh + 0.032f, Plan.ShelfFront + 0.012f, 0.30f, 0.084f, 0.008f, 0.003f)).Put(Box(Matter.LampFoot, w / 2, Plan.ShelfHigh + 0.032f, Stood - 0.008f, w, 0.006f, 0.006f));
        for (var i = 0; i < 12; i++) m.Put(Box(Matter.LampFoot, w / 2 + (i - 5.5f) * 0.022f, Plan.ShelfHigh + 0.077f, Plan.ShelfFront + 0.012f, 0.010f, 0.010f, 0.005f));
        return m;
    }
    private static Mesh MachineEnd(int rows, float pitch) => new Mesh().Cord([new(0, 0, Stood - 0.008f), new(0, Plan.ShelfHigh + 0.045f, Stood - 0.008f)], 0.0065f, Matter.LampFoot, 10).Put(Box(Matter.DarkWood, 0, 0.012f, Stood - 0.008f, 0.09f, 0.024f, 0.14f, 0.004f));

    // ---- Sunset drive: a wall of light boxes beside the road ----

    /// <summary>How far behind the middle of the boxes the wall is. The widest cartridge still fits between them.</summary>
    private const float DriveWall = 0.078f;
    private static Showcase DrivePlaces() => new()
    {
        Takes = b => new(b.X + 0.100f, b.Y + 0.112f),
        Around = (b, _) =>
        {
            var half = b.X / 2 + 0.022f;
            // A window full of light in the wall, a thin ledge of glass that the box stands on, and a frame of neon.
            var m = new Mesh().Quad(new(0, b.Y / 2, 0.003f - DriveWall), X * 2 * half, Y * (b.Y + 0.042f), Matter.OwnI);
            m.Put(Box(Matter.Wood, 0, -0.0055f, (0.030f - DriveWall) / 2, 2 * half - 0.010f, 0.010f, DriveWall + 0.026f, 0.002f)).Put(Box(Matter.OwnD, 0, -0.0055f, 0.0300f, 2 * half - 0.016f, 0.0036f, 0.0024f));
            Vector3 On(float x, float y) => new(x, y, 0.006f - DriveWall);
            m.Put(Straight(Matter.OwnD, 0.0030f, On(-half, -0.021f), On(half, -0.021f), On(half, b.Y + 0.021f), On(-half, b.Y + 0.021f), On(-half, -0.021f)));
            // The other colour goes around two of its corners.
            foreach (var s in new[] { -1, 1 })
            {
                var y = s < 0 ? -0.030f : b.Y + 0.030f;
                m.Put(Straight(Matter.OwnE, 0.0022f, On(s * (half + 0.009f), y - s * b.Y * 0.55f), On(s * (half + 0.009f), y), On(s * (half + 0.009f - b.X * 0.55f), y)));
            }
            foreach (var x in new[] { -0.3f, 0.3f }) m.Cord([new(x * b.X, b.Y + 0.034f, -DriveWall), new(x * b.X, b.Y + 0.050f, 0.004f), new(x * b.X, b.Y + 0.045f, 0.026f)], 0.0024f, Matter.Chrome, 6).Put(Ball(Matter.Chrome, 0.0075f, 10, 0.7f), x * b.X, b.Y + 0.044f, 0.028f);
            return [new(m, AsIs)];
        },
        Star = _ => new(0, -0.0065f, 0.0330f),
        Sign = new(0, 0.030f, 0.004f),
    };
    private static Mesh DriveBay(int rows, float pitch)
    {
        const float w = Plan.BayStep, wall = Stood - DriveWall, low = 0.070f, high = Plan.ShelfHigh + 0.008f, up = high + 0.116f, lip = Stood + 0.030f;
        var m = new Mesh();
        // The wall itself, a foot that light runs along, and a head that sticks out a little.
        // It has only the sides that can be seen: what lies behind the picture of it would be drawn for nothing.
        m.Quad(new(w / 2, (low + high) / 2, wall), X * w, Y * (high - low), Matter.OwnH).Quad(new(w / 2, up / 2, wall - 0.058f), -X * w, Y * up, Matter.DarkWood).Quad(new(w / 2, up, wall - 0.029f), X * w, -Z * 0.058f, Matter.DarkWood);
        m.Put(Box(Matter.Wood, w / 2, low / 2 + 0.006f, (wall + lip) / 2, w, low - 0.012f, lip - wall)).Put(Box(Matter.Wood, w / 2, (high + up) / 2, (wall + lip) / 2, w, up - high, lip - wall));
        void Line(Matter of, float y, float r, float z) => m.Cord([new(0, y, z), new(w, y, z)], r, of, 8);
        Line(Matter.OwnE, 0.010f, 0.0050f, lip + 0.002f); Line(Matter.OwnD, low - 0.004f, 0.0036f, lip); Line(Matter.OwnE, high + 0.003f, 0.0036f, lip); Line(Matter.OwnD, up, 0.0062f, lip - 0.002f);
        // Stripes in the colours of the evening, on both sides of the name. That is on a sign with an arrow, as those of motels.
        var y = Plan.ShelfHigh + 0.062f;
        foreach (var (x, wide) in new[] { (0.155f, 0.260f), (w - 0.128f, 0.206f) })
            for (var i = 0; i < 4; i++) m.Put(Box(i == 0 ? Matter.OwnF : i == 1 ? Matter.Orange : i == 2 ? Matter.OwnD : Matter.Violet, x, y + 0.026f - i * 0.0175f, lip + 0.001f, wide, 0.0085f - i * 0.0012f, 0.003f));
        m.Put(Box(Matter.DarkWood, w / 2, y, Plan.ShelfFront + 0.012f, 0.246f, 0.082f, 0.016f, 0.006f)).Put(Box(Matter.Chrome, w / 2, y, (lip + Plan.ShelfFront) / 2 + 0.002f, 0.20f, 0.030f, Plan.ShelfFront - lip + 0.010f));
        const float front = Plan.ShelfFront + 0.014f;
        return m.Put(Straight(Matter.OwnE, 0.0036f, new(w / 2 - 0.131f, y - 0.049f, front), new(w / 2 - 0.131f, y + 0.049f, front), new(w / 2 + 0.131f, y + 0.049f, front), new(w / 2 + 0.185f, y, front), new(w / 2 + 0.131f, y - 0.049f, front), new(w / 2 - 0.131f, y - 0.049f, front))).Put(DriveEnd(rows, pitch));
    }
    /// <summary>What stands between two parts, with light along its edge. It is thinner than the room that the places leave between them.</summary>
    private static Mesh DriveEnd(int rows, float pitch)
    {
        const float back = Stood - DriveWall - 0.058f, lip = Stood + 0.016f, up = Plan.ShelfHigh + 0.124f;
        return Box(Matter.Wood, 0, up / 2, (back + lip) / 2, 0.012f, up, lip - back).Cord([new(0, 0.072f, lip), new(0, Plan.ShelfHigh + 0.004f, lip)], 0.0050f, Matter.OwnD, 8);
    }

    // ---- Orbit: pods in the hull of the tower ----

    private static Showcase OrbitPlaces() => new()
    {
        Takes = b => new(b.X + 0.085f, b.Y + 0.098f),
        Around = (b, step) =>
        {
            const float front = 0.040f, corner = 0.032f;
            var (half, high) = (b.X / 2 + 0.018f, b.Y / 2 + 0.015f);
            var m = Opening(Matter.Wood, Matter.DarkWood, Matter.TvTrim, new(-step.X / 2, -0.034f), new(step.X / 2, step.Y - 0.034f), new(0, b.Y / 2),
                p => new Vector2(MathF.Max(0, MathF.Abs(p.X) - half + corner), MathF.Max(0, MathF.Abs(p.Y) - high + corner)).Length() < corner, front, 0.090f, Matter.OwnD, 0.0040f);
            m.Put(Box(Matter.OwnD, 0, b.Y + 0.004f, -0.044f, b.X * 0.8f, 0.004f, 0.004f));
            // What it says about itself, and its handle.
            m.Put(Box(Matter.GlowGold, half - 0.016f, -0.0255f, front, 0.010f, 0.0036f, 0.003f)).Put(Box(Matter.OwnD, half - 0.031f, -0.0255f, front, 0.010f, 0.0036f, 0.003f)).Put(Box(Matter.TvTrim, -half + 0.036f, -0.0255f, front, 0.052f, 0.0046f, 0.003f));
            foreach (var s in new[] { -1, 1 }) m.Put(Box(Matter.TvTrim, s * (step.X / 2 - 0.0012f), step.Y / 2 - 0.034f, front, 0.0016f, step.Y, 0.0012f)).Put(Ball(Matter.LampFoot, 0.0030f, 8, 0.5f), s * (step.X / 2 - 0.010f), b.Y + 0.030f, front);
            return [new(m, AsIs, Always: true)];
        },
        Star = _ => new(0, -0.0255f, 0.042f),
        Sign = new(0, 0.016f, 0),
    };
    private static Mesh OrbitBay(int rows, float pitch)
    {
        const float w = Plan.BayStep, z = Stood - 0.030f, low = Plan.ShelfLow - 0.034f, high = Plan.ShelfHigh - 0.034f;
        var m = Box(Matter.Wood, w / 2, low / 2, z, w, low, 0.180f).Put(Box(Matter.Wood, w / 2, high + 0.080f, z, w, 0.160f, 0.170f));
        foreach (var y in new[] { low - 0.004f, high + 0.006f, high + 0.154f }) m.Put(Box(Matter.OwnD, w / 2, y, z + 0.091f, w, 0.005f, 0.006f));
        for (var i = 0; i < 6; i++) if (i is < 2 or > 3) m.Put(Box(i % 2 == 0 ? Matter.TvTrim : Matter.LampFoot, w * (i + 0.5f) / 6, high + 0.080f, z + 0.085f, 0.085f, 0.050f, 0.004f, 0.002f));
        return m;
    }
}
