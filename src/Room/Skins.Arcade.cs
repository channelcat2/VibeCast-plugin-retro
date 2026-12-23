using System.Numerics;

namespace VibeCast.Retro.Room;

internal static partial class Skins
{
    /// <summary>The arcade at the mall, late in the evening. Nobody else is there, and all the machines play by themselves.</summary>
    private static Skin Arcade() => One("Midnight arcade", "Rows of machines that play by themselves, neon, a carpet under black light, and a ball of mirrors.", new()
    {
        Id = "arcade", Systems = [], Wall = None, Floor = new(0, 0x0B0920, 0x0B0920), Rug = None, Own = "Arcade",
        Sun = V(-0.30f, 0.82f, 0.48f), SunColour = V(1.95f, 1.44f, 2.46f), Lamp = V(0.36f, 0.13f, 0.62f), Ceiling = default, Track = V(3.12f, 2.48f, 3.36f), Strip = V(0.45f, 0.80f, 1.25f), Exposure = 1.15f, Gobo = (2, 0.85f),
        Fog = V(0.040f, 0.010f, 0.075f), Thick = 0.02f, Comes = V(0.9f, 0.25f, 1.7f), Back = 0.24f, Whole = (V(0.50f, 1.12f, 3.00f), V(0.42f, 1.02f, -0.4f)),
        Small = [(V(-0.8f, 1.1f, -1.6f), V(0.5f, 0.1f, 0.4f)), (V(1.2f, 1.1f, -1.6f), V(0.1f, 0.35f, 0.5f))],
        Far = d => d.Y > 0.5f ? V(0.05f, 0.03f, 0.09f) : V(0.20f, 0.07f, 0.30f) + (d.Z < 0 ? V(0.10f, 0.12f, 0.20f) : default),
        Lives = t => new() { Sun = 1, Strip = 0.94f + 0.06f * MathF.Sin(t * 2.1f), Lamp = 0.75f + 0.35f * MathF.Sin(t * 9.1f) * MathF.Sin(t * 3.7f + 1), Moving = new(0.35f + 2.4f * MathF.Sin(t * 0.5f), 1.9f, -0.9f), MovingColour = Colour(t * 0.045f) * 0.55f },
        Floats = f =>
        {
            // Dust in the light, and rays of the ball of mirrors.
            for (var i = 0; i < 60; i++)
                f.Add(new(-2.2f + 6 * Floating.Part(Floating.Chance(i, 2) + f.Time * 0.004f - f.Slid / 6), 0.3f + 2 * Floating.Part(Floating.Chance(i, 3) + f.Time * 0.006f * (0.5f + Floating.Chance(i, 6))), -1.6f + 2.4f * Floating.Chance(i, 4)), 0.003f + 0.003f * Floating.Chance(i, 5), Colour(Floating.Chance(i, 7)), 0.35f * (0.5f + 0.5f * MathF.Sin(f.Time * 0.9f + i * 1.7f)));
        },
        Finishes = new()
        {
            [Matter.TvShell] = Shiny(0x5A4B86, 0.34f, 0.4f), [Matter.TvFront] = Shiny(0x6C5A9C, 0.28f, 0.5f), [Matter.Wood] = Shiny(0x342A55, 0.20f, 0.5f), [Matter.DarkWood] = Shiny(0x251D40, 0.26f, 0.4f), [Matter.LampFoot] = new(0x2A2830, 0.3f, 0.6f, 0), [Matter.Sign] = Lit(0x35D6FF, 1.3f), [Matter.Strip] = new(0x8FE6FF, 0.9f, Kind: 8),
        },
        Build = ink =>
        {
            var f = new Fittings { Table = Furniture.Table(), Bay = Furniture.OpenBay };
            const float wall = -2.72f, high = 2.72f, front = 3.9f, far = 60;
            f.Shell = new Mesh().Quad(new(0, high / 2, wall), X * 2 * far, Y * high, Matter.Own).Quad(new(0, high / 2, front), -X * 2 * far, Y * high, Matter.Own)
                .Quad(new(0, high, (wall + front) / 2), X * 2 * far, Z * (front - wall), Matter.Own).Quad(new(0, 0, (wall + front) / 2), X * 2 * far, -Z * (front - wall), Matter.OwnB);
            string[] names = ["VOID RAIDERS", "TURBO COAST", "HUNGRY HEX", "ROCKFALL", "WALLBANGER", "GEM TOWER"];
            for (var i = 0; i < names.Length; i++)
                f.Props.Add(new(Machine(ink, names[i]), At(-0.96f + i * 0.98f, 0, -2.10f, i % 3 - 1), NoShadow: true) { Every = names.Length * 0.98f, Tint = new(i / 8f, 0, 0) });
            // Edges of the table and the bookcase.
            const float l = -1.062f, r = 0.762f, edge = Plan.TableFront + 0.002f, back = Plan.WallZ + 0.018f;
            f.Props.Add(new(Straight(Matter.OwnH, 0.004f, new(l, Top - 0.016f, back), new(l, Top - 0.016f, edge), new(r, Top - 0.016f, edge), new(r, Top - 0.016f, back)), Matrix4x4.Identity, NoShadow: true));
            f.Props.Add(new(Straight(Matter.OwnG, 0.0045f, default, new(Plan.BayStep, 0, 0)), At(Plan.ShelfX, Plan.ShelfHigh + 0.071f, Plan.ShelfFront + 0.012f), NoShadow: true) { InBays = true });
            // Signs on the wall above the machines.
            var tint = new Vector3(0.95f);
            const float up = 2.24f, along = 11.76f;
            f.Props.Add(new(Glowing("ARCADE", Matter.OwnG, 0.34f, 0.013f), At(0.05f, up, wall + 0.05f), NoShadow: true) { Every = along, Tint = tint });
            f.Props.Add(new(Glowing("PLAY", Matter.OwnH, 0.26f, 0.011f), At(4.0f, up, wall + 0.05f), NoShadow: true) { Every = along });
            f.Props.Add(new(Bolt(Matter.OwnG), At(-1.55f, up, wall + 0.05f, 0, 0.9f), NoShadow: true) { Every = along });
            f.Props.Add(new(Stick(), At(2.30f, up - 0.02f, wall + 0.05f), NoShadow: true) { Every = along });
            f.Props.Add(new(Bolt(Matter.OwnH), At(5.9f, up, wall + 0.05f, 0, 0.9f), NoShadow: true) { Every = along, Tint = tint });
            f.Props.Add(new(Glowing("NITE", Matter.OwnG, 0.30f, 0.012f), At(8.1f, up, wall + 0.05f), NoShadow: true) { Every = along });
            // The ball of mirrors.
            f.Props.Add(new(Ball(Matter.OwnI, 0.17f, 44), At(0.62f, 2.02f, -1.15f), NoShadow: true) { Every = along / 2, Moves = t => Matrix4x4.CreateRotationY(t * 0.45f) });
            f.Props.Add(new(new Mesh().Cord([new(0, 0.17f, 0), new(0, 0.75f, 0)], 0.004f, Matter.TvTrim, 6), At(0.62f, 2.02f, -1.15f), NoShadow: true) { Every = along / 2 });
            // A ball of lightning in the place of the lamp.
            f.Lamp = new Mesh().Put(new Mesh().Turned(Matter.TvTrim, true, true, 40, (0.085f, 0), (0.085f, 0.015f), (0.060f, 0.075f), (0.050f, 0.082f)), Upright).Put(Ball(Matter.TvTrim, 0.014f, 16), 0, 0.185f, 0).Put(new Mesh().Cord([new(0, 0.08f, 0), new(0, 0.18f, 0)], 0.004f, Matter.TvTrim, 8));
            f.Props.Add(new(Ball(Matter.OwnSeen, 0.105f, 48), At(-0.80f, Top + 0.185f, -0.47f), NoShadow: true));
            return f;
        },
    });

    /// <summary>A bright colour: once around for each whole number.</summary>
    private static Vector3 Colour(float h) { float C(float o) => Ease.Clamp(MathF.Abs(Floating.Part(h + o) * 6 - 3) - 1); return new(C(0), C(2f / 3), C(1f / 3)); }

    private static Mesh Bolt(Matter m) => Straight(m, 0.011f, new(0.05f, 0.20f, 0), new(-0.09f, -0.02f, 0), new(0.00f, -0.02f, 0), new(-0.05f, -0.20f, 0), new(0.10f, 0.05f, 0), new(0.01f, 0.05f, 0), new(0.05f, 0.20f, 0));
    private static Mesh Stick()
    {
        var ring = Enumerable.Range(0, 25).Select(i => { var (s, c) = MathF.SinCos(MathF.Tau * i / 24); return new Vector3(c * 0.062f, 0.14f + s * 0.062f, 0); }).ToArray();
        return Straight(Matter.OwnG, 0.011f, ring).Put(Straight(Matter.OwnH, 0.011f, new(0, 0.078f, 0), new(0, -0.09f, 0))).Put(Straight(Matter.OwnH, 0.011f, new(-0.15f, -0.18f, 0), new(-0.13f, -0.09f, 0), new(0.13f, -0.09f, 0), new(0.15f, -0.18f, 0), new(-0.15f, -0.18f, 0)));
    }

    /// <summary>A machine as they stood there: from its side it looks like all of them did.</summary>
    private static Mesh Machine(Ink ink, string name)
    {
        var m = new Mesh();
        const float w = 0.70f, h = w / 2 - 0.011f;
        Vector2[] side = [new(-0.46f, 0), new(0.30f, 0), new(0.30f, 0.80f), new(0.44f, 0.86f), new(0.44f, 0.95f), new(0.13f, 1.06f), new(0.20f, 1.55f), new(0.36f, 1.60f), new(0.36f, 1.83f), new(-0.46f, 1.83f)];
        foreach (var s in new[] { -1, 1 })
        {
            m.Put(Slab(Matter.OwnC, 0.022f, side), Matrix4x4.CreateRotationY(-90 * Deg) * Matrix4x4.CreateTranslation(s * h, 0, 0));
            // A rim of light along its front.
            m.Put(Straight(s < 0 ? Matter.OwnG : Matter.OwnH, 0.006f, [.. side.Skip(1).Take(8).Select(p => new Vector3(s * h, p.Y, p.X))]));
        }
        void Face(Vector2 a, Vector2 b, Matter of, float wide = w - 0.044f) => m.Quad(new(0, (a.Y + b.Y) / 2, (a.X + b.X) / 2), X * wide, new Vector3(0, b.Y - a.Y, b.X - a.X), of);
        Face(new(0.27f, 0), new(0.27f, 0.80f), Matter.OwnC);
        Face(new(0.27f, 0.80f), new(0.42f, 0.86f), Matter.OwnC);
        Face(new(0.42f, 0.86f), new(0.42f, 0.94f), Matter.OwnC);
        Face(new(0.42f, 0.94f), new(0.11f, 1.05f), Matter.OwnC);
        Face(new(0.11f, 1.05f), new(0.16f, 1.55f), Matter.TvTrim);
        Face(new(0.118f, 1.075f), new(0.165f, 1.53f), Matter.OwnE, 0.58f);
        Face(new(0.33f, 1.60f), new(0.16f, 1.55f), Matter.TvTrim);
        Face(new(0.33f, 1.60f), new(0.33f, 1.82f), Matter.OwnD);
        m.Quad(new(0, 1.825f, -0.05f), X * w, -Z * 0.82f, Matter.OwnC);
        ink.Write(m, name, 0x0A0612, new(0, 1.71f, 0.3315f), X, Y, name.Length > 9 ? 0.088f : 0.105f, font: "Arial Black, Arial", slanted: true);
        // A stick and buttons for two.
        var lean = Matrix4x4.CreateRotationX(-MathF.PI / 2 + 0.34f);
        foreach (var x in new[] { -0.17f, 0.17f })
        {
            m.Put(new Mesh().Cord([new(x - 0.07f, 0.99f, 0.27f), new(x - 0.07f, 1.055f, 0.29f)], 0.006f, Matter.Chrome, 8)).Put(Ball(Matter.OwnF, 0.018f, 14), x - 0.07f, 1.065f, 0.293f);
            for (var i = 0; i < 4; i++) m.Put(new Mesh().Turned(Matter.OwnF, true, false, 14, (0.016f, 0), (0.016f, 0.010f), (0.011f, 0.015f)), lean * Matrix4x4.CreateTranslation(x + 0.02f + i % 2 * 0.055f, 0.992f - i / 2 * 0.018f, 0.265f + i / 2 * 0.05f));
        }
        return m;
    }
}
