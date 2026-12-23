using System.Numerics;

namespace VibeCast.Retro.Room;

internal static partial class Skins
{
    /// <summary>A flat on the ninetieth floor, in a year that games always thought would come sooner.</summary>
    private static Skin City() => One("Neon rain", "A flat high over a city at night. Rain runs down the window, cars fly past, and the signs never sleep.", new()
    {
        Id = "city", Systems = [], Wall = None, Floor = new(0, 0x1C1A24, 0x1C1A24), Rug = None, Own = "City",
        Sun = Vector3.Normalize(new(-0.46f, 0.70f, 0.52f)), SunColour = V(1.05f, 0.62f, 1.25f), Lamp = V(0.62f, 0.13f, 0.34f), Ceiling = default, Track = V(1.55f, 1.25f, 1.70f), Strip = V(1.05f, 0.34f, 0.85f), Exposure = 1.10f,
        Comes = V(1.5f, 0.20f, 1.1f), Back = 0.24f, Whole = (V(0.50f, 1.12f, 3.00f), V(0.42f, 1.04f, -0.4f)),
        Small = [(V(0.3f, 0.10f, -1.1f), V(0.05f, 0.45f, 0.60f))],
        Far = d => d.Z < -0.2f ? V(0.34f, 0.12f, 0.36f) + V(0.10f, 0.20f, 0.26f) * Ease.Clamp(-d.Y + 0.4f) : V(0.05f, 0.03f, 0.07f),
        Lives = t =>
        {
            // The signs outside take turns, and there is lightning now and then.
            var flash = Floating.Part(t / 17) > 0.90f && Floating.Chance((int)(t * 13), 1) > 0.5f ? 1.2f : 0;
            return new() { Sun = 0.85f + 0.15f * MathF.Sin(t * 0.7f) + flash, Lamp = 0.9f + 0.1f * MathF.Sin(t * 1.1f), Moving = new(-1.6f + 5.5f * Floating.Part(t * 0.11f), 1.5f, -1.1f), MovingColour = Vector3.Lerp(V(1.0f, 0.12f, 0.5f), V(0.1f, 0.7f, 1.0f), 0.5f + 0.5f * MathF.Sin(t * 0.5f)) * (0.42f * MathF.Sin(MathF.PI * Floating.Part(t * 0.11f))) };
        },
        Floats = f =>
        {
            for (var i = 0; i < 40; i++)
                f.Add(new(-2.2f + 6 * Floating.Part(Floating.Chance(i, 1) + 0.005f * f.Time - f.Slid / 6), 0.3f + 1.9f * Floating.Part(Floating.Chance(i, 2) - 0.004f * f.Time), -1.1f + 2.2f * Floating.Chance(i, 3)), 0.002f + 0.002f * Floating.Chance(i, 4), i % 2 == 0 ? new(1.2f, 0.4f, 0.9f) : new(0.4f, 0.9f, 1.2f), 0.30f * (0.5f + 0.5f * MathF.Sin(f.Time + i * 1.9f)));
            // Petals fall from the little tree.
            for (var i = 0; i < 9; i++)
            {
                var u = Floating.Part(Floating.Chance(i, 11) + f.Time * 0.09f);
                f.Add(new(-0.80f + 0.22f * (Floating.Chance(i, 12) - 0.5f) + 0.05f * MathF.Sin(f.Time * 1.3f + i), Top + 0.36f - 0.35f * u, -0.45f + 0.16f * (Floating.Chance(i, 13) - 0.5f)), 0.0045f, new(1.6f, 0.45f, 0.9f), MathF.Sin(MathF.PI * u), Floating.Square, f.Time + i, 0.6f);
            }
        },
        Finishes = new()
        {
            [Matter.Wood] = Shiny(0x2B2734, 0.24f, 0.5f), [Matter.DarkWood] = Shiny(0x1B1823, 0.30f, 0.4f), [Matter.LampFoot] = new(0x37333F, 0.4f, 0.3f, 0), [Matter.Sign] = Lit(0xFF4FA8, 1.4f), [Matter.Strip] = new(0xFF8AD6, 0.9f, Kind: 8),
            [Matter.TvShell] = Shiny(0x3A3546, 0.34f, 0.3f), [Matter.TvFront] = Shiny(0x4A4458, 0.28f, 0.4f), [Matter.Pot] = Shiny(0x2C5A66, 0.22f, 0.6f),
        },
        Build = _ =>
        {
            var f = new Fittings { Table = Furniture.Table(), Bay = Furniture.OpenBay };
            const float glass = -1.32f, high = 2.55f, front = 3.9f, every = 1.844f;
            f.Shell = new Mesh().Quad(new(0, high / 2, glass), X * 120, Y * high, Matter.Own).Quad(new(0, 0, (glass + front) / 2), X * 120, -Z * (front - glass), Matter.OwnB)
                .Quad(new(0, high, (glass + front) / 2), X * 120, Z * (front - glass), Matter.OwnC).Quad(new(0, high / 2, front), -X * 120, Y * high, Matter.OwnC);
            var frame = Box(Matter.OwnC, 0, high / 2, 0.02f, 0.055f, high, 0.10f, 0.006f).Put(Box(Matter.OwnC, every / 2, 0.045f, 0.02f, every, 0.09f, 0.12f, 0.006f)).Put(Box(Matter.OwnC, every / 2, high - 0.05f, 0.02f, every, 0.10f, 0.12f, 0.006f)).Put(Box(Matter.OwnC, every / 2, 1.86f, 0.01f, every, 0.035f, 0.06f, 0.004f));
            f.Props.Add(new(frame, At(0.46f, 0, glass), NoShadow: true) { Every = every });
            // Light along the foot of the window, and along the ceiling.
            f.Props.Add(new(Straight(Matter.OwnE, 0.008f, default, new(every, 0, 0)), At(0.46f, 0.10f, glass + 0.085f), NoShadow: true) { Every = every });
            f.Props.Add(new(Straight(Matter.OwnD, 0.008f, default, new(every, 0, 0)), At(0.46f, high - 0.115f, glass + 0.085f), NoShadow: true) { Every = every });
            // A sign hangs in one of the windows.
            f.Props.Add(new(Glowing("GAME", Matter.OwnD, 0.20f, 0.0085f).Put(Glowing("ON", Matter.OwnE, 0.20f, 0.0085f), 0, -0.29f, 0), At(-0.46f, 1.66f, glass + 0.07f), NoShadow: true) { Every = every * 5, Tint = new(0.95f) });
            const float l = -1.062f, r = 0.762f, rim = Plan.TableFront + 0.002f, back = Plan.WallZ + 0.018f;
            f.Props.Add(new(Straight(Matter.OwnE, 0.004f, new(l + 0.03f, 0.082f, back + 0.02f), new(l + 0.03f, 0.082f, rim - 0.03f), new(r - 0.03f, 0.082f, rim - 0.03f), new(r - 0.03f, 0.082f, back + 0.02f)), Matrix4x4.Identity, NoShadow: true));
            f.Props.Add(new(Straight(Matter.OwnD, 0.0045f, default, new(Plan.BayStep, 0, 0)), At(Plan.ShelfX, Plan.ShelfHigh + 0.071f, Plan.ShelfFront + 0.012f), NoShadow: true) { InBays = true });
            f.Lamp = Bonsai();
            return f;
        },
    });

    /// <summary>A small old tree in a bowl. Its leaves shine.</summary>
    private static Mesh Bonsai()
    {
        var m = new Mesh();
        m.Put(new Mesh().Turned(Matter.Pot, false, true, 40, (0.070f, 0.004f), (0.088f, 0.020f), (0.094f, 0.048f), (0.098f, 0.052f), (0.092f, 0.054f), (0.086f, 0.044f)), Upright);
        m.Put(new Mesh().Fill(Mesh.Circle(0.088f, 28), 0.045f, true, Matter.Hole), Upright);
        var chance = new Random(12);
        float Any(float a, float b) => a + (b - a) * (float)chance.NextDouble();
        void Limb(Vector3[] p, float from, float to) { var w = Mesh.Curve(7, p); for (var i = 0; i < w.Count - 1; i++) m.Cord([w[i], w[i + 1]], Ease.Mix(from, to, (float)i / w.Count), Matter.LampFoot, 9); }
        void Cloud(Vector3 at, float wide)
        {
            for (var i = 0; i < 60; i++)
            {
                var (a, k) = (i * 2.399f, MathF.Sqrt((i + 0.5f) / 60));
                var p = at + new Vector3(MathF.Cos(a) * k * wide, 0.35f * wide * MathF.Sqrt(1 - k * k) + Any(-0.006f, 0.006f), MathF.Sin(a) * k * wide * 0.75f);
                var way = Vector3.Normalize(new(MathF.Cos(a) * k + Any(-0.4f, 0.4f), Any(0.2f, 0.9f), MathF.Sin(a) * k + Any(-0.4f, 0.4f)));
                m.Put(Blade([p, p + way * 0.010f, p + way * 0.022f], u => 0.0075f * MathF.Sin(MathF.PI * (0.15f + 0.75f * u)), Vector3.Cross(way, Z), Matter.OwnF));
            }
        }
        Limb([new(0.01f, 0.04f, 0), new(-0.03f, 0.10f, 0.01f), new(0.03f, 0.18f, 0), new(-0.01f, 0.27f, -0.01f), new(0.02f, 0.33f, 0)], 0.017f, 0.006f);
        Limb([new(0.02f, 0.17f, 0), new(0.07f, 0.20f, 0.01f), new(0.115f, 0.215f, 0.01f)], 0.008f, 0.004f);
        Limb([new(0.0f, 0.22f, 0), new(-0.06f, 0.245f, 0.01f), new(-0.10f, 0.265f, 0.015f)], 0.007f, 0.004f);
        Cloud(new(0.115f, 0.215f, 0.01f), 0.060f);
        Cloud(new(-0.10f, 0.265f, 0.015f), 0.062f);
        Cloud(new(0.02f, 0.335f, 0), 0.080f);
        return m;
    }
}
