using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;

namespace VibeCast.Retro.Room;

/// <summary>From where a console by itself is seen best, in degrees, how bright, and how high its picture is against the others.</summary>
internal sealed record View(float Yaw = -28, float Pitch = 32, float Bright = 1, float High = 1)
{
    private static readonly Dictionary<string, View> Known = new()
    {
        ["gb"] = new(-24, 12), ["gbc"] = new(-24, 12), ["gba"] = new(-20, 16), ["gg"] = new(-20, 16, 1.5f), ["mac"] = new(-30, 16), ["dos"] = new(-28, 18), ["arcade"] = new(-34, 14, 1.15f),
        ["genesis"] = new(Bright: 1.7f), ["sms"] = new(Bright: 1.5f), ["n64"] = new(Pitch: 28, Bright: 1.7f), ["ps2"] = new(34, 16, 1.8f), ["xbox"] = new(Bright: 1.7f), ["x360"] = new(Bright: 0.8f), ["ps3"] = new(Pitch: 26, Bright: 1.7f), ["wiiu"] = new(Pitch: 26, Bright: 1.1f), ["gc"] = new(-32, 28, 1.15f), ["wii"] = new(-34, 16, 1.0f),
        ["lately"] = new(-22, 14, 1.1f), ["favourites"] = new(-22, 12, 1.2f),
    };
    public static View Of(string id) => Known.GetValueOrDefault(id) ?? new();
}

/// <summary>What a part of a console is, for whoever shows it by itself.</summary>
internal enum Shows { Plain, Screen, Led, Sign }

/// <summary>A corner of a <see cref="Showpiece"/>, with its colour in it.</summary>
/// <param name="Look">How it shines, how much light it gives, how much it is metal, and what is drawn there: 0 nothing, 1 writing, 2 a screen, 3 the sign of an arcade machine.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct Corner(Vector3 At, Vector3 Normal, Vector2 Uv, Vector3 Colour, Vector4 Look) { public const int Size = 60; }

/// <summary>
/// A console by itself, without its controllers and what it stands on, in one piece that can be drawn without the game room. It stands on 0 around
/// its middle, and seen from its best side it is at most 1 wide and 0.95 high.
/// </summary>
/// <param name="Writing">How many indices at the end are only words that lie on it.</param>
/// <param name="Middle">How high its middle is.</param>
/// <param name="Port">Where the cable of a controller is plugged into its front. Null for one without cables.</param>
/// <param name="Foot">How far its lowest point is below that where it is seen from its best side.</param>
internal sealed record Showpiece(string Id, Corner[] Corners, int[] Order, int Writing, byte[] Ink, View View, float Middle, float Foot, Vector3? Port)
{
    public const int InkSize = 1024;
    private const float Highest = 0.95f;
    private static readonly ConcurrentDictionary<string, Lazy<Task<Showpiece?>>> Made = [];

    /// <summary>Makes it away from everything else the first time, which takes up to a second. Null for a console without a model.</summary>
    public static Task<Showpiece?> Of(string id) => Made.GetOrAdd(id, i => new(() =>
    {
        var done = new TaskCompletionSource<Showpiece?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var t = new Thread(() => { try { done.SetResult(Kit.All.ContainsKey(i) ? Make(i) : null); } catch (Exception) { done.SetResult(null); } }) { IsBackground = true, Name = "Showpiece", Priority = ThreadPriority.BelowNormal };
        t.SetApartmentState(ApartmentState.STA); // For painting the words on it.
        t.Start();
        return done.Task;
    })).Value;

    /// <summary>The parts of a console that is switched on: without its controllers and their plugs, and handhelds without what they stand on.</summary>
    public static List<(Mesh Shape, Matrix4x4 At, Shows What)> Parts(string id, Ink ink)
    {
        var all = Kit.All[id].Console(ink).ToList();
        if (all.FindIndex(p => p.Cable) is >= 0 and var cable) all = all[..cable];
        if (Kit.All[id] is Kits.Handheld) all = all[..^2];
        if (id == "arcade") all = all[..^2]; // The coin and the stool.
        List<(Mesh, Matrix4x4, Shows)> parts = [.. all.Where(p => !p.Pad && !p.Plug && !p.Shape.Vertices.Any(v => (Matter)(int)v.Matter == Matter.PadBlack))
            .Select(p => (p.Shape, p.Moves?.Invoke(new(1, 0, 0)) ?? Matrix4x4.Identity, p.Screen ? Shows.Screen : p.Named ? Shows.Sign : p.Led ? Shows.Led : Shows.Plain))];
        if (id != "ps2") return parts;
        // This one stands, on its blue foot.
        return [.. parts.Select(p => (p.Item1, p.Item2 * Matrix4x4.CreateRotationZ(MathF.PI / 2), p.Item3)), (new Mesh().Block(new(-0.039f, -0.1560f, 0), new(0.110f, 0.010f, 0.150f), 0.003f, Matter.PadBlue, 3), Matrix4x4.Identity, Shows.Plain)];
    }

    /// <summary>Where the cable of a controller goes into a console, or null when its controllers have none, or it is all one piece.</summary>
    internal static Vector3? Socket(string id)
    {
        if (id == "arcade") return new(0, 0.30f, 0.33f); // The joysticks of somebody who sits before it.
        if (Kit.All[id] is Kits.Handheld or Kits.Wii || Kit.All[id].Console(new Ink(InkSize)).FirstOrDefault(p => p.Cable) is not { } cable) return null;
        // Each ends there. The last ring of its line is around that.
        const int around = 10;
        var at = cable.Shape.Vertices.TakeLast(around).Aggregate(Vector3.Zero, (sum, v) => sum + v.At) / around;
        return id == "ps2" ? Vector3.Transform(at, Matrix4x4.CreateRotationZ(MathF.PI / 2)) : at;
    }

    private static Showpiece Make(string id)
    {
        var ink = new Ink(InkSize);
        var view = View.Of(id);
        var corners = new List<Corner>();
        var (solid, words) = (new List<int>(), new List<int>());
        foreach (var (shape, at, what) in Parts(id, ink))
        {
            var first = corners.Count;
            foreach (var v in shape.Vertices)
            {
                var matter = (Matter)(int)v.Matter;
                var f = Matters.All[(int)matter];
                var drawn = what switch { Shows.Screen => 2, Shows.Sign => 3, _ => matter == Matter.Decal ? 1 : 0 };
                var glow = what == Shows.Led || f.Kind is 8 or 13 ? 1 : 0;
                corners.Add(new(Vector3.Transform(v.At, at), Vector3.Normalize(Vector3.TransformNormal(v.Normal, at)), v.Uv, Renderer.Linear(f.Colour), new(Math.Clamp(1 - f.Rough + f.Coat * 0.3f, 0, 1), glow, f.Metal, drawn)));
            }
            for (var i = 0; i < shape.Indices.Count; i += 3) (corners[first + shape.Indices[i]].Look.W == 1 ? words : solid).AddRange([first + shape.Indices[i], first + shape.Indices[i + 1], first + shape.Indices[i + 2]]);
        }
        // Seen from its best side it fits exactly.
        var seen = Matrix4x4.CreateRotationY(view.Yaw * MathF.PI / 180) * Matrix4x4.CreateRotationX(view.Pitch * MathF.PI / 180);
        var (low, high, least, most) = (new Vector3(float.MaxValue), new Vector3(float.MinValue), new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var c in corners)
        {
            var p = Vector3.Transform(c.At, seen);
            (low, high, least, most) = (Vector3.Min(low, c.At), Vector3.Max(high, c.At), Vector3.Min(least, p), Vector3.Max(most, p));
        }
        var size = Math.Min(1 / (most.X - least.X), Highest / (most.Y - least.Y));
        var foot = new Vector3((low.X + high.X) / 2, low.Y, (low.Z + high.Z) / 2);
        var middle = Vector3.Transform(new Vector3(foot.X, (low.Y + high.Y) / 2, foot.Z), seen).Y;
        return new(id, [.. corners.Select(c => c with { At = (c.At - foot) * size })], [.. solid, .. words], words.Count, ink.Finish(), view, (high.Y - low.Y) * size / 2, (middle - least.Y) * size, Socket(id) is { } port ? (port - foot) * size : null);
    }
}
