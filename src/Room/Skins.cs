using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>The other looks of the game room. Each is one place for all consoles, with a file of its own here and one beside room.hlsl, which draws what only it has.</summary>
internal static partial class Skins
{
    public static readonly Skin[] All = [Drive()];

    private static Vector3 X => Vector3.UnitX;
    private static Vector3 Y => Vector3.UnitY;
    private static Vector3 Z => Vector3.UnitZ;
    private const float Top = Plan.TableY, Deg = MathF.PI / 180;
    private static Vector3 V(float x, float y, float z) => new(x, y, z);
    private static Matrix4x4 At(float x, float y, float z, float yaw = 0, float size = 1) => Matrix4x4.CreateScale(size) * Matrix4x4.CreateRotationY(yaw * Deg) * Matrix4x4.CreateTranslation(x, y, z);
    private static Skin One(string name, string about, Era e) => new(e.Id, name, about, [e]);
    private static Paint None => new(0, 0x101010, 0x101010);

    // ---- What several of them are built with ----

    /// <summary>Something far away on all sides, seen from inside. Its light is worked out from the direction in which it is.</summary>
    private static Mesh Dome(Matter m = Matter.Own, float far = 90)
    {
        var r = new Mesh();
        const int n = 40, k = 20;
        for (var j = 0; j <= k; j++) for (var i = 0; i <= n; i++)
        {
            var (s, c) = MathF.SinCos(MathF.Tau * i / n);
            var (up, on) = MathF.SinCos(MathF.PI * j / k - MathF.PI / 2);
            var way = new Vector3(c * on, up, s * on);
            r.Vertices.Add(new(way * far, -way, new((float)i / n, (float)j / k), (int)m));
        }
        for (var j = 0; j < k; j++) for (var i = 0; i < n; i++) { var a = j * (n + 1) + i; r.Indices.AddRange([a, a + 1, a + n + 2, a, a + n + 2, a + n + 1]); }
        return r;
    }
    private static Mesh Ground(Matter m = Matter.OwnB, float far = 85, float y = 0) => new Mesh().Quad(new(0, y, 0), X * 2 * far, -Z * 2 * far, m);

    /// <summary>A tube of light along a line, with round ends.</summary>
    private static Mesh Tube(Matter m, float radius, params Vector3[] way) => new Mesh().Cord(Mesh.Curve(10, way), radius, m, 10);
    private static Mesh Straight(Matter m, float radius, params Vector3[] way)
    {
        var r = new Mesh();
        for (var i = 0; i < way.Length - 1; i++) r.Cord([way[i], way[i + 1]], radius, m, 8);
        return r;
    }

    /// <summary>The same shape seen from both sides.</summary>
    private static Mesh Both(Mesh m)
    {
        var (n, c) = (m.Vertices.Count, m.Indices.Count);
        for (var i = 0; i < n; i++) m.Vertices.Add(m.Vertices[i] with { Normal = -m.Vertices[i].Normal });
        for (var i = 0; i < c; i += 3) m.Indices.AddRange([m.Indices[i] + n, m.Indices[i + 2] + n, m.Indices[i + 1] + n]);
        return m;
    }

    /// <summary>A strip along a line, as wide as it is said at each point.</summary>
    private static Mesh Blade(IReadOnlyList<Vector3> way, Func<float, float> wide, Vector3 across, Matter m)
    {
        var r = new Mesh();
        for (var i = 0; i < way.Count; i++)
        {
            var u = (float)i / (way.Count - 1);
            var along = Vector3.Normalize(way[Math.Min(i + 1, way.Count - 1)] - way[Math.Max(i - 1, 0)]);
            var side = Vector3.Normalize(across - along * Vector3.Dot(across, along));
            var n = Vector3.Cross(side, along);
            r.Vertices.Add(new(way[i] - side * wide(u), Vector3.Normalize(n - side * 0.5f), new(0, u), (int)m));
            r.Vertices.Add(new(way[i] + side * wide(u), Vector3.Normalize(n + side * 0.5f), new(1, u), (int)m));
        }
        for (var i = 0; i < way.Count - 1; i++) { var a = i * 2; r.Indices.AddRange([a, a + 1, a + 3, a, a + 3, a + 2]); }
        return Both(r);
    }

    private static Finish Shiny(uint colour, float rough = 0.2f, float coat = 0.4f, float metal = 0) => new(colour, rough, metal, 0, 0, coat);
    private static Finish Lit(uint colour, float much) => new(colour, 0.3f, 0, 13, much);
}
