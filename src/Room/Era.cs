using System.IO;
using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>Something in the way of the light, as a plain block: for working out how light goes around the room.</summary>
internal readonly record struct Blocker(Vector3 Min, Vector3 Max, Vector3 Colour, Vector3 Glow = default);

/// <summary>A pattern in two colours. The kinds are those in room.hlsl.</summary>
/// <param name="More">For a wall: how high its lower part is, or where its stripes are.</param>
internal readonly record struct Paint(int Kind, uint One, uint Two, float More = 0)
{
    public Vector4 A => new(Renderer.Linear(One), Kind);
    public Vector4 B => new(Renderer.Linear(Two), More);
}

/// <summary>A room as it was in the years of some consoles: its walls, its light, what its furniture is made of, and what lies around in it.</summary>
internal sealed class Era
{
    public required string Id { get; init; }
    public required string[] Systems { get; init; }

    public required Paint Wall, Floor, Rug;
    /// <summary>What looks another way in this room.</summary>
    public Dictionary<Matter, Finish> Finishes { get; init; } = [];

    /// <summary>The strongest light, and where it comes from.</summary>
    public Vector3 Sun, SunColour;
    /// <summary>How much of it has to come through the window, how far apart the slats of its blinds are, and how soft its edges get.</summary>
    public float Through, Slats, Soft = 0.010f;
    /// <summary>What is seen through the window.</summary>
    public Vector3 Sky;
    public Vector3 Lamp;
    /// <summary>The lamp at the ceiling, and those along it that shine on the bookcase.</summary>
    public Vector3 Ceiling, Track;
    public float Stars;
    /// <summary>Small lights that colour what is near them.</summary>
    public (Vector3 At, Vector3 Colour)[] Small = [];
    public float Exposure = 1;

    // ---- What only the other looks of the room have, see Skin.cs ----

    /// <summary>What draws everything made of <see cref="Matter.Own"/> and those after it: the name of its part of skins.hlsl. Null for a plain room.</summary>
    public string? Own;
    /// <summary>What it is built of. Null for the furniture of every room and what <see cref="Dressing"/> has for it.</summary>
    public Func<Ink, Fittings>? Build;
    /// <summary>How its games stand.</summary>
    public Rack Rack = Rack.Plain;
    /// <summary>How the characters walk, stand and sit in it.</summary>
    public Footing Footing = new();
    /// <summary>What each game has around it where there are no boards. Null for a bookcase.</summary>
    public Showcase? Showcase;
    /// <summary>Its lights at a time, in seconds.</summary>
    public Func<float, Live>? Lives;
    /// <summary>Small things that shine and float in it at a time, around whoever looks.</summary>
    public Action<Floating>? Floats;
    /// <summary>The light that comes from far away in a direction. It has no walls then.</summary>
    public Func<Vector3, Vector3>? Far;
    /// <summary>The light under the boards of the bookcase.</summary>
    public Vector3 Strip = new(1.0f, 0.80f, 0.56f);
    /// <summary>What falls over the light of the sun: 1 for waves of water, 2 for the spots of a mirror ball, and how strongly.</summary>
    public (int Kind, float Much) Gobo;
    /// <summary>What the air does to things that are farther away, and how thick it is.</summary>
    public Vector3 Fog;
    public float Thick;
    /// <summary>The colour in which it comes, when somebody chooses it.</summary>
    public Vector3 Comes = new(1.2f, 1.0f, 0.7f);
    /// <summary>How much farther away from the bookcase whoever looks stands, and from where all of it is seen.</summary>
    public float Back;
    public (Vector3 At, Vector3 To) Whole = (new(0.56f, 1.34f, 2.62f), new(0.44f, 0.80f, -0.4f));

    private static Vector3 V(float x, float y, float z) => new(x, y, z);

    /// <summary>The rooms of the years: each console has the one of its own time.</summary>
    public static readonly Era[] Years =
    [
        // Late afternoon in a den: panels of wood, a thick carpet, and the sun through the blinds.
        new()
        {
            Id = "80s", Systems = ["nes", "sms", "mac", "arcade"],
            Wall = new(1, 0xC9B78C, 0x9B7049, 0.98f), Floor = new(1, 0x8D6440, 0xB99462), Rug = new(1, 0xCDB07A, 0x7A4030),
            Sun = V(-0.74f, 0.385f, 0.56f), SunColour = V(3.3f, 2.35f, 1.42f), Through = 1, Slats = 0.056f, Soft = 0.0042f, Sky = V(2.8f, 2.2f, 1.6f), Lamp = V(0.55f, 0.36f, 0.19f), Ceiling = V(1.2f, 0.98f, 0.72f), Track = V(1.75f, 1.45f, 1.10f), Exposure = 1.30f,
            Finishes = new()
            {
                [Matter.Wood] = new(0x96693F, 0.36f, Kind: 2, Coat: 0.25f), [Matter.DarkWood] = new(0x74502F, 0.42f, Kind: 2, Coat: 0.15f), [Matter.TvShell] = new(0x7D5535, 0.34f, Kind: 2, Coat: 0.3f), [Matter.TvFront] = new(0x6E4A2C, 0.34f, Kind: 2, Coat: 0.3f), [Matter.TvTrim] = new(0x1B1917, 0.36f),
                [Matter.LampFoot] = new(0xB58A45, 0.30f, 1), [Matter.LampShade] = new(0xFFC98A, 0.9f, Kind: 8), [Matter.Cloth] = new(0xA5552A, 0.9f, Kind: 15), [Matter.ClothB] = new(0x6F7A3A, 0.9f, Kind: 15), [Matter.Blind] = new(0xE8DCC0, 0.5f), [Matter.Glass] = new(0xFFD9A0, 0.2f, Kind: 13, Grain: 1.7f), [Matter.Skirting] = new(0x6A4024, 0.4f, Kind: 2),
            },
        },
        // A bedroom after school: bright shapes, a purple carpet, daylight.
        new()
        {
            Id = "early90s", Systems = ["snes", "genesis", "gb", "gg", "dos"],
            Wall = new(2, 0x7FA9A6, 0xDAD6C8, 1.52f), Floor = new(2, 0x8078A0, 0x3FB5AC), Rug = new(2, 0x25223A, 0xD9467A),
            Sun = V(-0.70f, 0.43f, 0.57f), SunColour = V(2.05f, 1.75f, 1.42f), Through = 0.92f, Soft = 0.012f, Sky = V(2.0f, 2.3f, 2.8f), Lamp = V(0.42f, 0.27f, 0.13f), Exposure = 1.18f, Ceiling = V(0.9f, 0.82f, 0.72f), Track = V(1.80f, 1.60f, 1.36f),
            Small = [(V(0.60f, 0.72f, -0.56f), V(0.030f, 0.008f, 0.016f))],
            Finishes = new()
            {
                [Matter.Wood] = new(0xB98A58, 0.40f, Kind: 2, Coat: 0.2f), [Matter.DarkWood] = new(0x94683E, 0.44f, Kind: 2, Coat: 0.1f), [Matter.TvShell] = new(0x1D1D1F, 0.62f, Grain: 0.6f), [Matter.TvFront] = new(0x242427, 0.46f, Grain: 0.4f),
                [Matter.LampFoot] = new(0xC9374A, 0.25f, 0, Coat: 0.6f), [Matter.LampShade] = new(0xFFE0B4, 0.9f, Kind: 8), [Matter.Cloth] = new(0xC23A63, 0.9f, Kind: 15), [Matter.ClothB] = new(0x2C9C96, 0.9f, Kind: 15), [Matter.Blind] = new(0xE9E7E0, 0.5f), [Matter.Glass] = new(0xD6E8FF, 0.2f, Kind: 13, Grain: 1.5f),
            },
        },
        // Late in the evening: dark blue walls with stars, coloured bulbs along the wall.
        new()
        {
            Id = "late90s", Systems = ["n64", "psx", "gbc", "saturn", "dc"],
            Wall = new(3, 0x33477A, 0xFFFFFF, 1.16f), Floor = new(2, 0x3C4250, 0x59627A), Rug = new(3, 0x20222B, 0x7D8AA6),
            Sun = V(-0.40f, 0.86f, 0.62f), SunColour = V(0.98f, 0.76f, 0.54f), Through = 0, Sky = V(0.10f, 0.16f, 0.34f), Lamp = V(0.66f, 0.40f, 0.18f), Ceiling = V(1.2f, 0.92f, 0.62f), Track = V(1.25f, 0.95f, 0.66f), Stars = 1, Exposure = 1.08f,
            Small = [(V(-1.4f, 1.62f, -0.70f), V(0.10f, 0.02f, 0.02f)), (V(-0.55f, 1.60f, -0.70f), V(0.02f, 0.03f, 0.12f)), (V(0.25f, 1.60f, -0.70f), V(0.10f, 0.07f, 0.01f)), (V(0.72f, 0.70f, -0.56f), V(0.04f, 0.01f, 0.03f))],
            Finishes = new()
            {
                [Matter.Wood] = new(0x5C3A28, 0.38f, Kind: 2, Coat: 0.25f), [Matter.DarkWood] = new(0x3C261B, 0.42f, Kind: 2, Coat: 0.2f), [Matter.TvShell] = new(0x1A1A1C, 0.60f, Grain: 0.6f), [Matter.TvFront] = new(0x1E1E21, 0.40f, Grain: 0.4f),
                [Matter.LampFoot] = new(0x9A9DA4, 0.28f, 1), [Matter.LampShade] = new(0xFFD3A2, 0.9f, Kind: 8), [Matter.Cloth] = new(0x2F6B4C, 0.9f, Kind: 15), [Matter.ClothB] = new(0x7A2233, 0.9f, Kind: 15), [Matter.Blind] = new(0x9BA3B5, 0.5f), [Matter.Glass] = new(0x26396E, 0.2f, Kind: 13, Grain: 0.9f),
            },
        },
        // The first years of the new century: silver, black wood, a red wall stripe.
        new()
        {
            Id = "2000s", Systems = ["gba", "gc", "ps2", "xbox", "x360", "ps3", "wii", "wiiu", "nds"],
            Wall = new(4, 0xB9B3A8, 0x8E2F2A, 1.42f), Floor = new(3, 0xB58A5C, 0), Rug = new(0, 0x4A4C52, 0xB9BAC0),
            Sun = V(-0.52f, 0.78f, 0.62f), SunColour = V(1.12f, 0.98f, 0.82f), Through = 0, Sky = V(0.55f, 0.50f, 0.75f), Lamp = V(0.55f, 0.38f, 0.21f), Ceiling = V(1.6f, 1.4f, 1.15f), Track = V(1.45f, 1.27f, 1.04f),
            Finishes = new()
            {
                [Matter.Wood] = new(0x3A2C26, 0.40f, Kind: 2, Coat: 0.2f), [Matter.DarkWood] = new(0x271E1B, 0.45f, Kind: 2, Coat: 0.15f), [Matter.TvShell] = new(0x85888E, 0.42f, 0.35f, Grain: 0.2f), [Matter.TvFront] = new(0x9DA0A6, 0.34f, 0.45f, Grain: 0.15f),
                [Matter.LampFoot] = new(0xB4B7BD, 0.24f, 1), [Matter.LampShade] = new(0xFFE6C8, 0.9f, Kind: 8), [Matter.Cloth] = new(0x35373D, 0.9f, Kind: 15), [Matter.ClothB] = new(0x8E2F2A, 0.9f, Kind: 15), [Matter.Blind] = new(0xD9D6CE, 0.5f), [Matter.Glass] = new(0x6E6690, 0.2f, Kind: 13, Grain: 1.0f),
            },
        },
    ];

    static Era()
    {
        // The back of the bookcase is of the same wood.
        foreach (var e in Years) e.Finishes[Matter.Panel] = e.Finishes[Matter.Wood] with { Rough = 0.62f, Coat = 0 };
    }

    /// <summary>All rooms there are.</summary>
    public static IEnumerable<Era> All => Skin.All.SelectMany(s => s.Rooms);

    // ---- What the room is like without its things ----

    public const float Left = -2.15f, Front = 2.95f, High = 2.50f, Beyond = 0.98f;
    public static readonly Vector3 WindowAt = new(Left, 1.52f, 1.28f);
    public const float WindowHalfWide = 1.22f, WindowHalfHigh = 0.70f;

    /// <summary>The large things as blocks, for the light.</summary>
    public List<Blocker> Blocks(float end)
    {
        Vector3 C(Matter m) => Renderer.Linear((Finishes.TryGetValue(m, out var f) ? f : Matters.All[(int)m]).Colour);
        var (wood, dark) = (C(Matter.Wood) * 0.9f, C(Matter.DarkWood) * 0.9f);
        return
        [
            new(V(-1.06f, 0.49f, -0.78f), V(0.76f, 0.52f, 0.13f), wood),
            new(V(-1.05f, 0.10f, -0.78f), V(-0.45f, 0.49f, 0.11f), dark), new(V(0.15f, 0.10f, -0.78f), V(0.75f, 0.49f, 0.11f), dark),
            new(V(-0.35f, 0.54f, -0.60f), V(0.35f, 1.10f, -0.22f), C(Matter.TvFront)),
            // Between the boards it is bright from the strips.
            new(V(Plan.ShelfX, 0.10f, -0.79f), V(end, 1.36f, -0.60f), V(0.22f, 0.18f, 0.16f), Strip * V(0.30f, 0.281f, 0.259f)),
            new(V(Plan.ShelfX, 1.36f, -0.79f), V(end, 1.43f, -0.545f), wood), new(V(Plan.ShelfX, 0, -0.79f), V(end, 0.10f, -0.56f), wood),
            // A couch behind whoever looks.
            .. Own is not null ? [] : new Blocker[] { new(V(-0.9f, 0, 2.0f), V(1.2f, 0.42f, 2.8f), C(Matter.Cloth)), new(V(-0.9f, 0.42f, 2.6f), V(1.2f, 0.82f, 2.85f), C(Matter.Cloth)) },
        ];
    }
}

/// <summary>
/// Works out how light goes around in a room: for a grid of places, what comes there from all sides, after it left a window or a lamp and went from
/// wall to wall. It takes a moment on some threads of the processor, once for each room.
/// </summary>
internal static class Baker
{
    /// <summary>For red, green and blue, for each place: a direction, and how much there is from everywhere.</summary>
    internal sealed record Grid(Vector4[][] Light, int X, int Y, int Z, Vector3 Min, Vector3 Size);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Era, float), Task<Grid>> Known = [];

    /// <param name="early">Nobody waits for it yet, so it leaves more of the computer to others.</param>
    public static Task<Grid> For(Era e, float end, bool early = false)
    {
        var which = (e, MathF.Round(end, 2));
        if (!early) _awaited = which;
        return Known.GetOrAdd(which, k => Task.Run(() => Make(k.Item1, k.Item2, early)));
    }
    /// <summary>The one somebody waits for.</summary>
    private static (Era, float)? _awaited;
    /// <summary>Where it is kept from one start of VibeCast to the next. Null keeps nothing.</summary>
    public static string? Folder { get; set; }

    private static Grid Make(Era era, float end, bool early)
    {
        // Another build may have another room, so each has its own.
        var build = typeof(Baker).Module.ModuleVersionId.ToString("N")[..12];
        var file = Folder is { } f ? Path.Combine(f, $"{build}-{era.Id}-{end.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}.light") : null;
        if (Read(file) is { } kept) return kept;
        var grid = Work(era, end, Math.Max(1, early ? Environment.ProcessorCount / 2 : Environment.ProcessorCount));
        if (file is not null)
            try
            {
                Directory.CreateDirectory(Folder!);
                foreach (var old in Directory.GetFiles(Folder!, "*.light")) if (!Path.GetFileName(old).StartsWith(build)) File.Delete(old);
                Write(file, grid);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return grid;
    }

    internal static void Write(string file, Grid g)
    {
        var body = new MemoryStream();
        using (var w = new BinaryWriter(body, System.Text.Encoding.UTF8, true))
        {
            foreach (var n in new[] { g.X, g.Y, g.Z }) w.Write(n);
            foreach (var v in new[] { g.Min, g.Size }) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
            foreach (var c in g.Light) w.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(c.AsSpan()));
        }
        var part = $"{file}.{Guid.NewGuid():N}";
        using (var o = File.Create(part)) { o.Write(BitConverter.GetBytes(System.IO.Hashing.XxHash64.HashToUInt64(body.ToArray()))); o.Write(body.ToArray()); }
        File.Move(part, file, true);
    }

    /// <summary>Null when there is none, or when it is damaged.</summary>
    internal static Grid? Read(string? file)
    {
        if (file is null || !File.Exists(file)) return null;
        try
        {
            var all = File.ReadAllBytes(file);
            if (all.Length < 44 || BitConverter.ToUInt64(all) != System.IO.Hashing.XxHash64.HashToUInt64(all.AsSpan(8))) return null;
            using var r = new BinaryReader(new MemoryStream(all, 8, all.Length - 8));
            var (x, y, z) = (r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
            var (min, size) = (new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
            var light = new Vector4[3][];
            for (var c = 0; c < 3; c++) { light[c] = new Vector4[x * y * z]; r.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(light[c].AsSpan())); }
            return new(light, x, y, z, min, size);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OverflowException) { return null; }
    }

    /// <summary>On several threads that give way to everything else: pictures and sound go on beside it. While somebody waits for it, one of them does not, for it has to come to an end.</summary>
    private static void Share(int count, int threads, Func<bool> awaited, Action<int> each)
    {
        var next = -1;
        var all = Enumerable.Range(0, threads).Select(k => new Thread(() =>
        {
            while (Interlocked.Increment(ref next) is var i && i < count)
            {
                if (k == 0) Thread.CurrentThread.Priority = awaited() ? ThreadPriority.Normal : ThreadPriority.BelowNormal;
                each(i);
            }
        }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Room light" }).ToList();
        foreach (var t in all) t.Start();
        foreach (var t in all) t.Join();
    }

    private static Grid Work(Era era, float end, int threads)
    {
        var right = end + Era.Beyond;
        var (low, high) = (new Vector3(Era.Left, 0, Plan.WallZ), new Vector3(right, Era.High, Era.Front));
        var blocks = era.Blocks(end).ToArray();
        const float step = 0.19f;
        var size = high - low;
        int nx = (int)MathF.Ceiling(size.X / step) + 1, ny = (int)MathF.Ceiling(size.Y / step) + 1, nz = (int)MathF.Ceiling(size.Z / step) + 1;
        var each = new Vector3(size.X / (nx - 1), size.Y / (ny - 1), size.Z / (nz - 1));
        var sun = Vector3.Normalize(era.Sun);
        var lamp = Renderer.LampAt;
        Vector3 Avg(Paint p, float two) => Vector3.Lerp(Renderer.Linear(p.One), Renderer.Linear(p.Two), two);
        var wall = era.Wall.Kind == 1 ? Avg(era.Wall, 0.45f) : Avg(era.Wall, era.Wall.Kind == 3 ? 0 : 0.08f);
        var ground = Avg(era.Floor, 0.12f) * 0.75f;
        var above = new Vector3(0.72f, 0.70f, 0.66f);

        bool Free(Vector3 o, Vector3 d, float far)
        {
            foreach (ref readonly var b in blocks.AsSpan())
            {
                var (p, q) = ((b.Min - o) / d, (b.Max - o) / d);
                var (n, f) = (Vector3.Min(p, q), Vector3.Max(p, q));
                var (a, z) = (Math.Max(n.X, Math.Max(n.Y, n.Z)), Math.Min(f.X, Math.Min(f.Y, f.Z)));
                if (z > Math.Max(a, 0) && a < far && a > 0.002f) return false;
            }
            return true;
        }
        Vector3 Direct(Vector3 at, Vector3 n)
        {
            var sum = Vector3.Zero;
            at += n * 0.004f;
            var nl = Vector3.Dot(n, sun);
            if (nl > 0)
            {
                var part = 1 - era.Through;
                var t = (Era.Left - at.X) / sun.X;
                if (era.Through > 0 && sun.X < 0 && at + sun * t is var w && Math.Abs(w.Z - Era.WindowAt.Z) < Era.WindowHalfWide && Math.Abs(w.Y - Era.WindowAt.Y) < Era.WindowHalfHigh) part += era.Through * (era.Slats > 0 ? 0.52f : 0.9f);
                if (part > 0.01f && Free(at, sun, 9)) sum += era.SunColour * nl * part;
            }
            var l = lamp - at;
            var dd = l.LengthSquared();
            var d = MathF.Sqrt(dd);
            l /= d;
            nl = Vector3.Dot(n, l);
            if (nl > 0 && Free(at, l, d))
            {
                var side = MathF.Sqrt(l.X * l.X + l.Z * l.Z) / Math.Max(Math.Abs(l.Y), 1e-3f) / (l.Y < 0 ? Renderer.ShadeUp : Renderer.ShadeDown);
                sum += era.Lamp * nl * (side < 1 ? 1 : Renderer.ShadeThrough) / (dd + 0.02f);
            }
            l = new(0, 2.36f - at.Y, 0.95f - at.Z);
            d = l.Length();
            nl = Vector3.Dot(n, l) / d + Math.Abs(n.X) * 0.32f;
            if (nl > 0 && Free(at, l / d + new Vector3(1e-5f), d)) sum += era.Track * nl / (0.35f + d);
            foreach (var (p, c) in era.Small) { l = p - at; dd = l.LengthSquared(); nl = Vector3.Dot(n, l) / MathF.Sqrt(dd); if (nl > 0) sum += c * nl / (dd + 0.01f); }
            return sum;
        }

        var ways = new Vector3[224];
        for (var i = 0; i < ways.Length; i++)
        {
            var y = 1 - (i + 0.5f) * 2 / ways.Length;
            var (s, c) = MathF.SinCos(i * 2.3999632f + 0.37f);
            var r = MathF.Sqrt(1 - y * y);
            ways[i] = new(c * r + 1e-5f, y + 1e-5f, s * r + 1e-5f);
        }
        Vector4[][] now = null!;
        var inside = new bool[nx * ny * nz];
        Vector3 Take(Vector3 at, Vector3 n)
        {
            if (now is null) return Vector3.Zero;
            var p = Vector3.Clamp((at + n * 0.10f - low) / each, Vector3.Zero, new(nx - 1.001f, ny - 1.001f, nz - 1.001f));
            var i = (int)(p.X + 0.5f) + nx * ((int)(p.Y + 0.5f) + ny * (int)(p.Z + 0.5f));
            var q = new Vector4(n, 1);
            return Vector3.Max(Vector3.Zero, new(Vector4.Dot(now[0][i], q), Vector4.Dot(now[1][i], q), Vector4.Dot(now[2][i], q)));
        }
        Vector3 See(Vector3 o, Vector3 d)
        {
            var (a, b) = ((low - o) / d, (high - o) / d);
            var f = Vector3.Max(a, b);
            var far = Math.Min(f.X, Math.Min(f.Y, f.Z));
            Vector3 n, colour, shine = default;
            var at = o + d * far;
            if (far == f.X)
            {
                n = new(-MathF.Sign(d.X), 0, 0); colour = wall;
                if (d.X < 0 && Math.Abs(at.Z - Era.WindowAt.Z) < Era.WindowHalfWide && Math.Abs(at.Y - Era.WindowAt.Y) < Era.WindowHalfHigh) shine = era.Sky * (era.Slats > 0 ? 0.55f : 1);
            }
            else if (far == f.Y)
            {
                n = new(0, -MathF.Sign(d.Y), 0); colour = d.Y > 0 ? above : ground;
                if (d.Y > 0 && Vector2.Distance(new(at.X, at.Z), new(0.4f, 1.0f)) < 0.42f) shine = era.Ceiling * 3;
            }
            else { n = new(0, 0, -MathF.Sign(d.Z)); colour = wall; }
            var free = era.Far is not null && (far != f.Y || d.Y > 0);
            foreach (ref readonly var k in blocks.AsSpan())
            {
                var (p, q) = ((k.Min - o) / d, (k.Max - o) / d);
                var (m, z) = (Vector3.Min(p, q), Vector3.Max(p, q));
                var (near, end_) = (Math.Max(m.X, Math.Max(m.Y, m.Z)), Math.Min(z.X, Math.Min(z.Y, z.Z)));
                if (near < 0.001f || near > end_ || near >= far) continue;
                far = near;
                n = near == m.X ? new(-MathF.Sign(d.X), 0, 0) : near == m.Y ? new(0, -MathF.Sign(d.Y), 0) : new(0, 0, -MathF.Sign(d.Z));
                (colour, shine, free) = (k.Colour, k.Glow, false);
            }
            if (free) return era.Far!(d);
            at = o + d * far;
            return shine + colour * (Direct(at, n) + Take(at, n));
        }

        for (var round = 0; round < 3; round++)
        {
            var next = new[] { new Vector4[nx * ny * nz], new Vector4[nx * ny * nz], new Vector4[nx * ny * nz] };
            Share(ny * nz, threads, () => _awaited == (era, MathF.Round(end, 2)), line =>
            {
                for (var x = 0; x < nx; x++)
                {
                    var (y, z) = (line % ny, line / ny);
                    var at = Vector3.Clamp(low + new Vector3(x, y, z) * each, low + new Vector3(0.03f), high - new Vector3(0.03f));
                    var i = x + nx * line;
                    foreach (var b in blocks) if (Vector3.Clamp(at, b.Min, b.Max) == at) inside[i] = true;
                    if (inside[i]) continue;
                    Vector3 all = default, r = default, g = default, bl = default;
                    foreach (var d in ways)
                    {
                        var c = See(at, d);
                        all += c;
                        (r, g, bl) = (r + d * c.X, g + d * c.Y, bl + d * c.Z);
                    }
                    var one = 1f / ways.Length;
                    foreach (var (p, c) in era.Small)
                    {
                        var l = p - at; var dd = l.LengthSquared(); l /= MathF.Sqrt(dd);
                        var k = c / (dd + 0.02f) / one;
                        all += k * 0.25f;
                        (r, g, bl) = (r + l * k.X * 0.25f, g + l * k.Y * 0.25f, bl + l * k.Z * 0.25f);
                    }
                    (next[0][i], next[1][i], next[2][i]) = (new(r * 2 * one, all.X * one), new(g * 2 * one, all.Y * one), new(bl * 2 * one, all.Z * one));
                }
            });
            // Places inside of things take after those around them, so that nothing dark leaks out.
            var done = (bool[])inside.Clone();
            for (var again = 0; again < 4; again++)
            {
                var was = (bool[])done.Clone();
                for (var z = 0; z < nz; z++) for (var y = 0; y < ny; y++) for (var x = 0; x < nx; x++)
                {
                    var i = x + nx * (y + ny * z);
                    if (!was[i]) continue;
                    var n = 0;
                    var sum = new Vector4[3];
                    for (var a = 0; a < 27; a++)
                    {
                        var (X, Y, Z) = (x + a % 3 - 1, y + a / 3 % 3 - 1, z + a / 9 - 1);
                        if (X < 0 || Y < 0 || Z < 0 || X >= nx || Y >= ny || Z >= nz) continue;
                        var j = X + nx * (Y + ny * Z);
                        if (was[j]) continue;
                        n++;
                        for (var c = 0; c < 3; c++) sum[c] += next[c][j];
                    }
                    if (n == 0) continue;
                    for (var c = 0; c < 3; c++) next[c][i] = sum[c] / n;
                    done[i] = false;
                }
            }
            now = next;
        }
        return new(now, nx, ny, nz, low, size);
    }
}
