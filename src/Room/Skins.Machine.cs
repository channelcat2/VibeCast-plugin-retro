using System.Numerics;

namespace VibeCast.Retro.Room;

internal static partial class Skins
{
    /// <summary>The radius of the wheel on which the games turn.</summary>
    private const float Drum = 0.40f;
    /// <summary>Where the games really happen.</summary>
    private static Skin Machine() => One("Inside the machine", "As small as an electron, on the board of a console: chips like houses, light that runs through copper, and a fan as large as a wheel at the fair.", new()
    {
        Id = "machine", Systems = [], Wall = None, Floor = new(0, 0x0E3A26, 0x0E3A26), Rug = None, Own = "Machine",
        Sun = Vector3.Normalize(new(-0.44f, 0.78f, 0.46f)), SunColour = V(1.35f, 1.75f, 1.60f), Lamp = V(0.12f, 0.50f, 0.24f), Ceiling = default, Track = V(1.15f, 1.50f, 1.40f), Strip = V(0.40f, 1.20f, 0.62f), Exposure = 1.10f,
        Comes = V(0.25f, 1.6f, 0.75f), Back = 0.24f, Whole = (V(1.30f, 1.60f, 3.70f), V(0.36f, 0.72f, 0.0f)),
        Far = d => d.Y < 0 ? V(0.02f, 0.10f, 0.06f) : Vector3.Lerp(V(0.03f, 0.22f, 0.19f), V(0.03f, 0.06f, 0.09f), Ease.Clamp(d.Y * 2)) + V(0.35f, 0.45f, 0.42f) * MathF.Pow(Math.Max(0, d.Y), 4),
        Lives = t => { var beat = MathF.Pow(0.5f + 0.5f * MathF.Sin(t * 2.6f), 6); return new() { Strip = 0.88f + 0.3f * beat, Lamp = 0.7f + 0.6f * beat, Moving = new(-3 + 7 * Floating.Part(t * 0.21f), 0.25f, -1.2f), MovingColour = V(0.12f, 0.75f, 0.55f) * MathF.Sin(MathF.PI * Floating.Part(t * 0.21f)) }; },
        Floats = f =>
        {
            // Bits: they rise from the chips and fly along over the board.
            for (var i = 0; i < 120; i++)
            {
                var u = Floating.Part(Floating.Chance(i, 1) + f.Time * (0.05f + 0.06f * Floating.Chance(i, 2)));
                var x = -3 + 9 * Floating.Part(Floating.Chance(i, 3) - f.Slid / 9);
                f.Add(new(x, 0.05f + 2.6f * u, -5 + 5.6f * Floating.Chance(i, 4)), 0.006f + 0.008f * Floating.Chance(i, 5), i % 4 == 0 ? new(1.5f, 0.7f, 0.1f) : i % 4 == 1 ? new(0.2f, 0.9f, 1.4f) : new(0.2f, 1.4f, 0.5f), 0.55f * MathF.Sin(MathF.PI * u) * (Floating.Chance((int)(f.Time * 5) + i, 6) > 0.12f ? 1 : 0.1f), Floating.Square);
            }
            for (var i = 0; i < 18; i++)
            {
                var u = Floating.Part(Floating.Chance(i, 11) + f.Time * (0.12f + 0.10f * Floating.Chance(i, 12)));
                var left = i % 2 == 0;
                f.Add(new(left ? -9 + 20 * u : 11 - 20 * u, 1.4f + 1.9f * Floating.Chance(i, 13), -6.5f + 3 * Floating.Chance(i, 14)), 0.010f, i % 3 == 0 ? new(1.6f, 0.7f, 0.1f) : new(0.2f, 1.3f, 1.2f), 0.9f * MathF.Sin(MathF.PI * u), Floating.Streak, left ? 0 : MathF.PI, 30);
            }
        },
        Finishes = new()
        {
            [Matter.Silver] = new(0xB4BCC2, 0.30f, 0.5f, 0), [Matter.Orange] = new(0xD97A45, 0.25f, 0.5f, 0), [Matter.Cloth] = new(0x3A8F68, 0.80f, 0, 0),
            [Matter.Wood] = Shiny(0x2C463D, 0.26f, 0.5f), [Matter.DarkWood] = Shiny(0x1E312B, 0.32f, 0.4f), [Matter.LampFoot] = new(0xE8B95C, 0.24f, 0.45f, 0), [Matter.Sign] = new(0xE8C06A, 0.22f, 1), [Matter.Strip] = new(0x8CFFB8, 0.9f, Kind: 8),
            [Matter.TvShell] = Shiny(0x2C3A36, 0.34f, 0.3f), [Matter.TvFront] = Shiny(0x374843, 0.28f, 0.4f),
        },
        Rack = new() { Roll = 1 / Drum },
        Build = ink =>
        {
            var f = new Fittings { Shell = Dome().Put(Ground()), Table = MachineTable(ink), Tv = MachineTv(ink), Board = MachineBoard(), Bay = (_, _) => MachineBay(Drum), BayEnd = (_, _) => new() };
            f.Props.Add(new(MachineSeat(), At(-0.42f, 0, 1.50f), NoShadow: true));
            const float every = 13.2f;
            void Many(Mesh m, float x, float y, float z, Vector3 tint, float yaw = 0, float size = 1) => f.Props.Add(new(m, At(x, y, z, yaw, size), NoShadow: true) { Every = every, Tint = tint });
            var flat = Chip(1.0f, 0.13f, 1.0f, 12, true);
            var tall = Chip(1.0f, 1.0f, 0.22f, 9, false);
            foreach (var (x, z, size, k) in new[] { (-0.10f, -2.0f, 1.0f, 1f), (2.3f, -1.75f, 0.8f, 0.5f), (4.8f, -2.2f, 1.2f, 0f), (7.4f, -1.8f, 0.9f, 1f), (9.9f, -2.3f, 1.1f, 0.5f), (1.3f, -4.9f, 1.9f, 0.5f), (6.2f, -5.4f, 2.2f, 1f), (10.8f, -5.0f, 1.7f, 0f) }) Many(flat, x, 0, z, new(k, 0, 0), 0, size);
            foreach (var (x, z, size, k) in new[] { (-2.2f, -3.3f, 1.25f, 0.5f), (-0.75f, -3.6f, 1.5f, 1f), (3.6f, -3.5f, 1.4f, 1f), (5.1f, -3.4f, 1.1f, 0.5f), (8.6f, -3.6f, 1.5f, 0f) }) Many(tall, x, 0, z, new(k, 0, 0), 0, size);
            // Condensers stand in rows.
            var can = new Mesh().Put(new Mesh().Turned(Matter.OwnF, true, true, 32, (0.095f, 0.02f), (0.10f, 0.03f), (0.10f, 0.05f), (0.094f, 0.06f), (0.10f, 0.07f), (0.10f, 0.40f), (0.092f, 0.41f)), Upright);
            for (var i = 0; i < 22; i++) Many(can, -2.4f + i * 0.6f + 0.16f * Floating.Chance(i, 1), 0, -1.25f - 1.6f * Floating.Chance(i, 2) - (i % 5 == 0 ? 2.4f : 0), i % 3 == 0 ? V(0.02f, 0.06f, 0.35f) : i % 3 == 1 ? V(0.05f, 0.05f, 0.06f) : V(0.32f, 0.03f, 0.04f), 40, 0.7f + 1.1f * Floating.Chance(i, 3));
            var led = new Mesh().Put(new Mesh().Turned(Matter.OwnE, true, true, 18, (0.026f, 0.02f), (0.026f, 0.05f), (0.019f, 0.066f), (0.006f, 0.073f)), Upright);
            for (var i = 0; i < 34; i++) Many(led, -2.5f + i * 0.39f, 0, -1.0f - 1.5f * Floating.Chance(i, 5), new(i % 3 / 2f, Floating.Chance(i, 6), 0));
            var ray = new Mesh().Quad(new(0, 0.9f, 0), X * 0.34f, Y * 1.8f, Matter.OwnSeen);
            foreach (var (x, z, k) in new[] { (-0.10f, -2.0f, 1f), (4.8f, -2.2f, 0f), (9.9f, -2.3f, 0.5f), (1.3f, -4.9f, 0.5f), (6.2f, -5.4f, 1f) }) Many(ray, x, 0.05f, z, new(k, 0, 0), 0, z < -4 ? 2.2f : 1);
            // The fan.
            var fan = new Mesh();
            for (var i = 0; i < 9; i++)
            {
                var blade = new Mesh();
                const int n = 8, k = 5;
                for (var a = 0; a <= n; a++) for (var b = 0; b <= k; b++)
                {
                    var (u, w) = ((float)a / n, (float)b / k);
                    var (r, turn) = (0.24f + 0.70f * u, 0.10f + 0.50f * w + 0.30f * u * u);
                    blade.Vertices.Add(new(new(MathF.Cos(turn) * r, MathF.Sin(turn) * r, 0.16f * (w - 0.5f) + 0.05f * u), Vector3.Normalize(new(-0.5f * MathF.Sin(turn) * -1, -0.5f * MathF.Cos(turn), 1)), new(u, w), (int)Matter.OwnG));
                }
                for (var a = 0; a < n; a++) for (var b = 0; b < k; b++) { var q = a * (k + 1) + b; blade.Indices.AddRange([q, q + k + 1, q + 1, q + 1, q + k + 1, q + k + 2]); }
                fan.Put(Both(blade), Matrix4x4.CreateRotationZ(MathF.Tau * i / 9));
            }
            fan.Put(new Mesh().Turned(Matter.OwnG, true, true, 40, (0.27f, -0.10f), (0.27f, 0.08f), (0.22f, 0.13f), (0.05f, 0.15f)));
            var ring = new Mesh().Cord([.. Enumerable.Range(0, 97).Select(i => { var (s, c) = MathF.SinCos(MathF.Tau * i / 96); return new Vector3(c, s, 0.08f); })], 0.014f, Matter.OwnH, 8);
            for (var i = 0; i < 4; i++) ring.Put(Box(Matter.OwnG, 0, 1.02f, -0.02f, 0.07f, 0.16f, 0.16f, 0.01f), Matrix4x4.CreateRotationZ(MathF.PI * (i / 2f + 0.25f)));
            foreach (var (x, z, size) in new[] { (0.75f, -8.2f, 2.5f), (7.4f, -8.8f, 2.9f) })
            {
                f.Props.Add(new(fan, At(x, 2.1f, z, 0, size), NoShadow: true) { Every = every, Moves = t => Matrix4x4.CreateRotationZ(-t * 1.9f) });
                f.Props.Add(new(ring, At(x, 2.1f, z, 0, size), NoShadow: true) { Every = every });
            }
            // A light on a wire in the place of the lamp.
            f.Lamp = new Mesh().Put(new Mesh().Turned(Matter.TvTrim, true, true, 40, (0.07f, 0), (0.07f, 0.02f), (0.055f, 0.03f)), Upright);
            foreach (var s in new[] { -0.022f, 0.022f }) f.Lamp.Put(new Mesh().Cord([new(s, 0.02f, 0), new(s, 0.21f, 0)], 0.005f, Matter.LampFoot, 8));
            f.Props.Add(new(new Mesh().Put(new Mesh().Turned(Matter.OwnE, true, true, 40, (0.062f, 0.21f), (0.062f, 0.225f), (0.052f, 0.228f), (0.052f, 0.31f), (0.044f, 0.345f), (0.025f, 0.365f), (0.004f, 0.372f)), Upright), At(-0.80f, Top, -0.47f), NoShadow: true) { Tint = new(0.5f, 0.1f, 0) });
            return f;
        },
    });

    /// <summary>A chip with its legs: lying on the board, or standing on its edge as those for memory do.</summary>
    private static Mesh Chip(float w, float h, float d, int legs, bool around)
    {
        var m = Box(Matter.OwnC, 0, (around ? 0.05f : 0.08f) + h / 2, 0, w, h, d, 0.012f);
        for (var i = 0; i < legs; i++)
        {
            var x = (i + 0.5f) / legs * (w - 0.08f) - (w - 0.08f) / 2;
            foreach (var s in new[] { -1, 1 })
            {
                var leg = Box(Matter.OwnD, 0, 0.055f, 0, 0.028f, 0.09f, 0.014f).Put(Box(Matter.OwnD, 0, 0.010f, 0.03f, 0.028f, 0.014f, 0.07f));
                m.Put(leg, Matrix4x4.CreateRotationY(s > 0 ? 0 : MathF.PI) * Matrix4x4.CreateTranslation(x, 0, s * (d / 2 + 0.008f)));
                if (around) m.Put(leg, Matrix4x4.CreateRotationY(s * MathF.PI / 2) * Matrix4x4.CreateTranslation(s * (w / 2 + 0.008f), 0, x));
            }
        }
        return m;
    }
}
