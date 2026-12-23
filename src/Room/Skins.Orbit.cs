using System.Numerics;

namespace VibeCast.Retro.Room;

internal static partial class Skins
{
    /// <summary>The radius of the ring on which the games go around.</summary>
    private const float Station = 1.15f;
    /// <summary>The last level of every shooter: a station in space.</summary>
    private static Skin Orbit() => One("Orbit", "The deck of a space station, over a planet with rings. Rocks tumble by, and small ships race past.", new()
    {
        Id = "orbit", Systems = [], Wall = None, Floor = new(0, 0x3A3F4A, 0x3A3F4A), Rug = None, Own = "Orbit",
        Sun = Vector3.Normalize(new(0.42f, 0.66f, 0.52f)), SunColour = V(2.0f, 1.72f, 1.50f), Lamp = V(0.10f, 0.34f, 0.52f), Ceiling = default, Track = V(1.10f, 1.25f, 1.55f), Strip = V(0.40f, 0.95f, 1.30f), Exposure = 1.10f,
        Comes = V(0.35f, 1.0f, 1.9f), Back = 0.24f, Whole = (V(1.30f, 1.60f, 3.70f), V(0.36f, 0.72f, 0.0f)),
        Far = d => V(0.035f, 0.045f, 0.075f) + V(0.55f, 0.34f, 0.20f) * MathF.Pow(Math.Max(0, Vector3.Dot(d, Vector3.Normalize(new(-6.5f, 11, -46)))), 5) + V(0.30f, 0.34f, 0.42f) * MathF.Pow(Math.Max(0, d.Y), 2),
        Lives = t => new() { Lamp = 0.9f + 0.1f * MathF.Sin(t * 17), Strip = 0.95f + 0.05f * MathF.Sin(t * 1.4f) },
        Floats = f =>
        {
            // Dust in the light of the sun, without weight.
            for (var i = 0; i < 70; i++)
                f.Add(new(-2.2f + 6 * Floating.Part(Floating.Chance(i, 1) + 0.004f * f.Time - f.Slid / 6), 0.1f + 2.2f * Floating.Part(Floating.Chance(i, 2) + 0.003f * f.Time * (Floating.Chance(i, 5) - 0.5f)), -2.1f + 3 * Floating.Chance(i, 3)), 0.002f + 0.003f * Floating.Chance(i, 4), new(0.8f, 0.9f, 1.1f), 0.35f * (0.5f + 0.5f * MathF.Sin(f.Time * 0.8f + i * 1.9f)));
            // Rocks that burn up.
            for (var i = 0; i < 3; i++)
            {
                var (n, u) = (MathF.Floor(f.Time / 7 + i * 0.37f), Floating.Part(f.Time / 7 + i * 0.37f) * 6);
                if (u < 1) f.Add(new(-22 + 44 * Floating.Chance((int)n, i) + 9 * u, 15 - 6 * u + 6 * Floating.Chance((int)n, i + 4), -42), 0.05f, new(1.0f, 0.9f, 0.8f), 2.5f * MathF.Sin(MathF.PI * u), Floating.Streak, -0.58f, 34);
            }
        },
        Finishes = new()
        {
            [Matter.Chrome] = new(0xC8CED8, 0.20f, 0.5f, 0), [Matter.Cloth] = new(0xE0662A, 0.75f, 0, 0),
            [Matter.Wood] = Shiny(0xA0A7B4, 0.26f, 0.4f), [Matter.DarkWood] = Shiny(0x59616F, 0.32f, 0.4f), [Matter.LampFoot] = new(0x9AA2B0, 0.25f, 1, 0), [Matter.Sign] = Lit(0x49D4FF, 1.2f), [Matter.Strip] = new(0x9FEAFF, 0.9f, Kind: 8),
            [Matter.TvShell] = Shiny(0xD5D8DF, 0.30f, 0.4f), [Matter.TvFront] = Shiny(0xE2E4EA, 0.24f, 0.5f), [Matter.TvTrim] = Shiny(0x23262D, 0.25f),
        },
        Rack = new() { Curl = -1 / Station, Hovers = (i, t) => new(0, 0.007f + 0.0045f * MathF.Sin(t * 0.9f + i * 1.7f), 0, 0, 1.6f * MathF.Sin(t * 0.6f + i * 2.3f)) },
        Build = ink =>
        {
            var f = new Fittings { Shell = Dome(), Table = OrbitTable(), Tv = OrbitTv(ink), Bay = (r, p) => Rack.Along(OrbitBay(r, p), -1 / Station), BayEnd = OrbitEnd };
            const float edge = -2.42f, front = 4.5f, every = 2.766f;
            f.Shell.Quad(new(0, 0, (edge + front) / 2), X * 160, -Z * (front - edge), Matter.OwnB).Quad(new(0, -0.09f, edge), -X * 160, Y * 0.18f, Matter.OwnC);
            // Ribs that bend over the deck, with a light along each.
            var rib = new Mesh();
            var way = Mesh.Curve(12, new(0, -0.3f, edge - 0.10f), new(0, 0.9f, edge - 0.34f), new(0, 1.9f, edge - 0.10f), new(0, 2.62f, edge + 0.75f), new(0, 2.95f, edge + 2.2f), new(0, 3.0f, 1.6f));
            for (var i = 0; i < way.Count - 1; i++)
            {
                var (a, b) = (way[i], way[i + 1]);
                var turn = MathF.Atan2(b.Z - a.Z, b.Y - a.Y);
                rib.Put(Box(Matter.OwnC, 0, 0, 0, 0.13f, Vector3.Distance(a, b) + 0.012f, 0.16f, 0.012f), Matrix4x4.CreateRotationX(turn) * Matrix4x4.CreateTranslation((a + b) / 2));
            }
            foreach (var s in new[] { -0.045f, 0.045f }) rib.Put(new Mesh().Cord([.. way.Select((p, i) => { var b = way[Math.Min(i + 1, way.Count - 1)] - way[Math.Max(i - 1, 0)]; var in_ = Vector3.Normalize(Vector3.Cross(X, b)); return p + in_ * 0.083f + X * s; })], 0.006f, Matter.OwnD, 6));
            f.Props.Add(new(rib, At(0.90f, 0, 0), NoShadow: true) { Every = every });
            var rail = new Mesh();
            foreach (var (y, r) in new[] { (0.30f, 0.014f), (0.58f, 0.022f) }) rail.Cord([new(0, y, 0), new(every, y, 0)], r, Matter.OwnC, 10);
            for (var i = 0; i < 3; i++) rail.Put(Box(Matter.OwnC, every * (i + 0.5f) / 3, 0.29f, 0, 0.035f, 0.58f, 0.035f, 0.004f));
            f.Props.Add(new(rail, At(0.90f, 0, edge + 0.07f), NoShadow: true) { Every = every });
            f.Props.Add(new(Ball(Matter.OwnE, 0.022f, 12), At(0.90f + every / 2, 0.62f, edge + 0.07f), NoShadow: true) { Every = every });
            f.Props.Add(new(new Mesh().Quad(new(0, 1.35f, edge - 0.02f), X * 160, Y * 2.7f, Matter.OwnSeenB), Matrix4x4.Identity, NoShadow: true) { Every = 1000 });
            // Rocks that tumble.
            var rocks = new[] { Rock(3, Matter.OwnF), Rock(6, Matter.OwnF), Rock(11, Matter.OwnF) };
            for (var i = 0; i < 30; i++)
            {
                float C(int k) => Floating.Chance(i, 40 + k);
                var (z, size, speed, turn) = (-7 - 26 * C(1) * C(1), 0.10f + 1.1f * C(2) * C(2) * C(2), 0.05f + 0.25f * C(3), Vector3.Normalize(new(C(4) - 0.5f, C(5) - 0.5f, C(6) - 0.5f)));
                var (x, y, quick) = (C(7) * 40, -2.2f + 0.40f * (C(8) - 0.32f) * (3 - z), 0.12f + 0.5f * C(9));
                f.Props.Add(new(rocks[i % 3], Matrix4x4.Identity, NoShadow: true) { Every = 40, Moves = t => Matrix4x4.CreateScale(size) * Matrix4x4.CreateFromAxisAngle(turn, t * quick) * Matrix4x4.CreateTranslation(x + speed * t, y + 2.2f, z) });
            }
            // Two ships, and one that comes the other way.
            var ship = Ship();
            foreach (var (x, y, z, speed, size, tint, lean) in new[] { (0f, 2.3f, -9f, 5.5f, 0.9f, V(0.85f, 0.10f, 0.08f), 0.25f), (-1.3f, 2.0f, -10f, 5.5f, 0.9f, V(0.85f, 0.10f, 0.08f), 0.25f), (30f, 3.4f, -17f, -7.5f, 1.4f, V(0.10f, 0.35f, 0.85f), -0.2f), (12f, 0.9f, -13f, 3.1f, 1.2f, V(0.85f, 0.60f, 0.08f), 0.1f) })
                f.Props.Add(new(ship, Matrix4x4.Identity, NoShadow: true) { Every = 58, Tint = tint, Moves = t => Matrix4x4.CreateScale(size) * Matrix4x4.CreateRotationX(0.35f * MathF.Sin(t * 0.7f + x)) * Matrix4x4.CreateRotationZ(0.06f * MathF.Cos(t * 0.5f + x)) * Matrix4x4.CreateRotationY(speed < 0 ? MathF.PI + lean : lean) * Matrix4x4.CreateTranslation(x + speed * t, y + 0.5f * MathF.Sin(t * 0.5f + x), z) });
            // The planet as a picture of light, in the place of the lamp.
            f.Lamp = new Mesh().Put(new Mesh().Turned(Matter.LampFoot, true, true, 40, (0.085f, 0), (0.085f, 0.014f), (0.070f, 0.024f), (0.045f, 0.026f)), Upright).Put(new Mesh().Turned(Matter.OwnD, true, false, 30, (0.040f, 0.026f), (0.030f, 0.032f)), Upright);
            f.Props.Add(new(Ball(Matter.OwnSeen, 0.092f, 40), Matrix4x4.CreateRotationZ(0.35f) * At(-0.80f, Top + 0.235f, -0.47f), NoShadow: true) { Moves = t => Matrix4x4.CreateRotationY(t * 0.4f) });
            var beam = new Mesh();
            for (var i = 0; i < 24; i++)
            {
                var (a, b) = (MathF.Tau * i / 24, MathF.Tau * (i + 1) / 24);
                var n = beam.Vertices.Count;
                foreach (var (w, r, y, u) in new[] { (a, 0.03f, 0.03f, 0f), (b, 0.03f, 0.03f, 0f), (b, 0.10f, 0.20f, 1f), (a, 0.10f, 0.20f, 1f) }) beam.Vertices.Add(new(new(MathF.Cos(w) * r, y, MathF.Sin(w) * r), new(MathF.Cos(w), 0, MathF.Sin(w)), new(0, u), (int)Matter.OwnSeenB));
                beam.Indices.AddRange([n, n + 1, n + 2, n, n + 2, n + 3]);
            }
            f.Props.Add(new(beam, At(-0.80f, Top, -0.47f), NoShadow: true) { Tint = V(1, 1, 1) });
            f.Props.Add(new(OrbitSeat(), At(-0.42f, 0, 1.50f), NoShadow: true));
            return f;
        },
    });

    private static Mesh Ship()
    {
        var m = new Mesh();
        // Its nose is at +x.
        m.Put(new Mesh().Turned(Matter.OwnG, true, true, 14, (0.055f, 0), (0.075f, 0.10f), (0.070f, 0.45f), (0.030f, 0.85f), (0.004f, 1.0f)), Matrix4x4.CreateRotationY(90 * Deg) * Matrix4x4.CreateTranslation(-0.48f, 0, 0));
        m.Put(Ball(Matter.OwnG, 0.050f, 14), Matrix4x4.CreateScale(2.4f, 1, 0.9f) * Matrix4x4.CreateTranslation(0.10f, 0.045f, 0));
        foreach (var s in new[] { -1, 1 })
        {
            var wing = Slab(Matter.OwnG, 0.018f, new(-0.42f, 0), new(0.18f, 0), new(-0.18f, 0.42f), new(-0.40f, 0.42f));
            m.Put(wing, Matrix4x4.CreateRotationX(s * (90 - 14) * Deg) * Matrix4x4.CreateTranslation(0, -0.01f, 0));
            m.Put(new Mesh().Turned(Matter.OwnG, true, true, 12, (0.030f, 0), (0.036f, 0.05f), (0.030f, 0.30f), (0.006f, 0.36f)), Matrix4x4.CreateRotationY(90 * Deg) * Matrix4x4.CreateTranslation(-0.50f, 0.03f, s * 0.17f));
        }
        return m;
    }
}
