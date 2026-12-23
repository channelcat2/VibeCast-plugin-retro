using System.Numerics;

namespace VibeCast.Retro.Room;

internal static partial class Skins
{
    /// <summary>A road of light into the sunset of 1986. Table and shelf ride along on it.</summary>
    private static Skin Drive() => One("Sunset drive", "A grid of light that races into a striped sunset, with mountains of wire and palms that go by.", new()
    {
        Id = "drive", Systems = [], Wall = None, Floor = new(0, 0x120A20, 0x120A20), Rug = None, Own = "Drive",
        Sun = V(-0.42f, 0.80f, 0.50f), SunColour = V(1.75f, 1.05f, 1.30f), Lamp = V(0.62f, 0.10f, 0.36f), Ceiling = default, Track = V(1.9f, 1.45f, 1.85f), Strip = V(1.15f, 0.42f, 0.98f), Exposure = 1.12f,
        Comes = V(1.6f, 0.15f, 1.0f), Back = 0.24f, Whole = (V(0.52f, 0.92f, 3.00f), V(0.42f, 0.955f, -0.4f)),
        Far = d => d.Y < 0 ? V(0.10f, 0.02f, 0.10f) : Vector3.Lerp(V(0.95f, 0.18f, 0.32f), V(0.12f, 0.03f, 0.22f), Ease.Clamp(d.Y * 2.4f)) + V(2.6f, 1.0f, 0.5f) * MathF.Pow(Math.Max(0, Vector3.Dot(d, Vector3.Normalize(new(-0.15f, 0.15f, -1)))), 24),
        Lives = t => { var beat = MathF.Pow(0.5f + 0.5f * MathF.Sin(t * MathF.Tau * 0.9f), 3); return new() { Strip = 0.90f + 0.22f * beat, Lamp = 0.9f + 0.2f * beat }; },
        Floats = f =>
        {
            // Sparks that hang in the air, and light that flies by.
            for (var i = 0; i < 90; i++)
            {
                var z = -9 + 12 * Floating.Part(Floating.Chance(i, 1) + f.Time * (0.012f + 0.02f * Floating.Chance(i, 4)));
                var x = -3 + 9 * Floating.Part(Floating.Chance(i, 2) - f.Slid / 9);
                var y = 0.1f + 2.4f * Floating.Chance(i, 3) + 0.08f * MathF.Sin(f.Time * 0.6f + i);
                f.Add(new(x, y, z), 0.004f + 0.007f * Floating.Chance(i, 5), i % 3 == 0 ? new(0.3f, 0.9f, 1.3f) : new(1.4f, 0.35f, 0.7f), 0.5f * (0.5f + 0.5f * MathF.Sin(f.Time * 1.3f + i * 2.4f)));
            }
            for (var i = 0; i < 16; i++)
            {
                var u = Floating.Part(Floating.Chance(i, 6) + f.Time * (0.16f + 0.12f * Floating.Chance(i, 7)));
                var x = -5 + 13 * Floating.Part(Floating.Chance(i, 8) - f.Slid / 13);
                f.Add(new(x, 0.35f + 2.6f * Floating.Chance(i, 9), -30 + 28 * u), 0.012f, i % 2 == 0 ? new(0.3f, 1.0f, 1.4f) : new(1.5f, 0.3f, 1.0f), 0.8f * MathF.Sin(MathF.PI * u), Floating.Streak, 0, 26);
            }
        },
        Finishes = new()
        {
            [Matter.Wood] = Shiny(0x1A1230, 0.16f, 0.6f), [Matter.DarkWood] = Shiny(0x120C22, 0.22f, 0.5f), [Matter.LampFoot] = new(0xE9B7FF, 0.15f, 1, 0), [Matter.Sign] = Lit(0xFF3FB4, 1.7f), [Matter.Strip] = new(0xFF6FD0, 0.9f, Kind: 8),
            [Matter.TvShell] = Shiny(0x241640, 0.30f, 0.3f), [Matter.TvFront] = Shiny(0x2A1A4C, 0.24f, 0.5f), [Matter.TvTrim] = Shiny(0x08060F, 0.2f),
        },
        Build = _ =>
        {
            var f = new Fittings { Shell = Dome().Put(Ground()), Table = Furniture.Table(), Bay = Furniture.OpenBay };
            // Edges of light around the table, and under it.
            const float l = -1.062f, r = 0.762f, front = Plan.TableFront + 0.002f, back = Plan.WallZ + 0.018f;
            f.Props.Add(new(Straight(Matter.OwnD, 0.0045f, new(l, Top - 0.016f, back), new(l, Top - 0.016f, front), new(r, Top - 0.016f, front), new(r, Top - 0.016f, back)), Matrix4x4.Identity, NoShadow: true));
            f.Props.Add(new(Straight(Matter.OwnE, 0.0045f, new(l + 0.03f, 0.082f, back + 0.02f), new(l + 0.03f, 0.082f, front - 0.03f), new(r - 0.03f, 0.082f, front - 0.03f), new(r - 0.03f, 0.082f, back + 0.02f)), Matrix4x4.Identity, NoShadow: true));
            // Along the top of the bookcase too, one piece for each part of it.
            f.Props.Add(new(Straight(Matter.OwnE, 0.005f, new(0, 0, 0), new(Plan.BayStep, 0, 0)), At(Plan.ShelfX, Plan.ShelfHigh + 0.071f, Plan.ShelfFront + 0.012f), NoShadow: true) { InBays = true });
            f.Lamp = NeonPalm();
            // Palms at both sides of the road.
            var palms = new[] { Palm(3), Palm(8), Palm(5) };
            for (var i = 0; i < 16; i++)
            {
                var (k, side) = (i, i % 2);
                f.Props.Add(new(palms[i % 3], At(side == 0 ? -3.3f - 1.2f * Floating.Chance(i, 3) : 7.2f + 1.5f * Floating.Chance(i, 3), 0, 0, 360 * Floating.Chance(i, 1), 0.85f + 0.4f * Floating.Chance(i, 2)), NoShadow: true)
                    { Travel = (t, _) => { var u = Floating.Part(t * 1.3f / 56 + (k / 2 + side * 0.5f) / 8f); return (new(0, 0, -52 + 56 * u), Ease.Soft(u, 0, 0.10f)); } });
            }
            return f;
        },
    });

    /// <summary>A small palm made of light tubes, in the place of a lamp.</summary>
    private static Mesh NeonPalm()
    {
        var m = new Mesh();
        m.Put(new Mesh().Turned(Matter.LampFoot, true, true, 40, (0.075f, 0), (0.075f, 0.010f), (0.062f, 0.018f), (0.010f, 0.022f)), Mesh.Lying);
        m.Put(Tube(Matter.OwnF, 0.0055f, new(0, 0.02f, 0), new(0.012f, 0.14f, 0), new(0.004f, 0.27f, 0), new(-0.022f, 0.40f, 0)));
        Vector3 top = new(-0.022f, 0.40f, 0);
        foreach (var (x, y, bow) in new[] { (0.150f, 0.020f, 0.085f), (0.125f, -0.090f, 0.075f), (0.085f, 0.105f, 0.060f), (-0.150f, 0.015f, 0.085f), (-0.120f, -0.095f, 0.075f), (-0.080f, 0.105f, 0.060f) })
            m.Put(Tube(y > 0.05f ? Matter.OwnE : Matter.OwnD, 0.0045f, top, top + new Vector3(x * 0.5f, y * 0.5f + bow, 0), top + new Vector3(x, y, 0)));
        return m;
    }

    private static Mesh Palm(int seed)
    {
        var m = new Mesh();
        var chance = new Random(seed);
        float Any(float a, float b) => a + (b - a) * (float)chance.NextDouble();
        var (lean, high) = (Any(-0.5f, 0.5f), Any(3.0f, 3.9f));
        var way = Mesh.Curve(8, new(0, -0.05f, 0), new(lean * 0.25f, high * 0.4f, 0), new(lean * 0.7f, high * 0.75f, 0.1f), new(lean * 1.1f, high, 0.1f));
        for (var i = 0; i < way.Count - 1; i++) m.Cord([way[i], way[i + 1] + Y * 0.02f], Ease.Mix(0.11f, 0.055f, (float)i / way.Count), Matter.OwnC, 9);
        var top = way[^1];
        for (var i = 0; i < 13; i++)
        {
            var turn = i * 2.399f + Any(-0.2f, 0.2f);
            var (out_, far, rise) = (new Vector3(MathF.Cos(turn), 0, MathF.Sin(turn)), Any(1.05f, 1.5f), Any(0.15f, 0.65f));
            var bow = Enumerable.Range(0, 15).Select(k => { var u = k / 14f; return top + out_ * far * u + Y * (rise * u * 1.6f - (rise + Any(0.95f, 1.0f)) * u * u); }).ToList();
            var across = Vector3.Cross(out_, Y);
            m.Put(Blade(bow, u => 0.012f, across, Matter.OwnC));
            // Its leaflets hang down on both sides.
            for (var k = 1; k < 14; k++)
            {
                var (u, at) = (k / 14f, bow[k]);
                var length = 0.40f * MathF.Pow(MathF.Sin(MathF.PI * (0.12f + 0.85f * u)), 0.6f);
                foreach (var s in new[] { -1, 1 }) m.Put(Blade([at, at + across * s * length * 0.55f + out_ * length * 0.30f - Y * length * 0.12f, at + across * s * length * 0.85f + out_ * length * 0.55f - Y * length * 0.60f], q => 0.022f * (1 - q) + 0.002f, out_, Matter.OwnC));
            }
        }
        return m;
    }
}
