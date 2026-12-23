using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>How bright the lights of a room are at a moment, against what they are most of the time, and one light that moves.</summary>
internal record struct Live()
{
    public float Sun = 1, Lamp = 1, Track = 1, Strip = 1;
    public Vector3 Moving, MovingColour;
}

/// <summary>Where the small shining things of a room go: around whoever looks.</summary>
internal sealed class Floating(List<Mote> to)
{
    public const int Most = 1024;
    public const float Soft = 0, Ring = 1, Square = 2, Streak = 3, Flake = 4;
    public float Time, Slid;
    public Vector3 Eye;
    /// <summary>What was seen at x is there now: it goes along with the bookcase.</summary>
    public float Here(float x) => x - Slid;
    public void Add(Vector3 at, float size, Vector3 colour, float strength, float shape = Soft, float turn = 0, float along = 1)
    {
        if (to.Count < Most && strength > 0.002f) to.Add(new() { At = at, Size = size, Colour = colour, Strength = strength, Shape = shape, Turn = turn, Along = along });
    }
    /// <summary>A number from 0 to 1 that belongs to a thing, always the same.</summary>
    public static float Chance(int i, int which) { var h = (uint)(i * 73856093 ^ which * 19349663 ^ 0x5bd1e995); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; h *= 2654435761; h ^= h >> 16; return (h & 0xFFFFFF) / 16777216f; }
    public static float Part(float x) => x - MathF.Floor(x);
}

/// <summary>What a room is built of, when it is not the furniture of every room. Null is for nothing there.</summary>
internal sealed class Fittings
{
    public Mesh? Shell, Side, Table, Lamp;
    /// <summary>The television without its glass. Null for the one of every room.</summary>
    public Mesh? Tv;
    /// <summary>One board of a wheel, see <see cref="Rack.Roll"/>, and what comes down to the game in focus, from its top.</summary>
    public Mesh? Board, Claw;
    /// <summary>One part of the bookcase with this many boards, and its right end.</summary>
    public Func<int, float, Mesh> Bay = Furniture.Bay, BayEnd = Furniture.BayEnd;
    public List<Prop> Props = [];
}

/// <summary>A whole look of the game room: the place it is in, its light, its furniture and what moves in it. One for all consoles, or one for the years of each.</summary>
/// <param name="About">A sentence for the settings.</param>
internal sealed record Skin(string Id, string Name, string About, Era[] Rooms)
{
    /// <summary>The first is what the room has when nobody chose.</summary>
    public static readonly Skin[] All = [new("years", "Through the years", "A room from the time of each console, from a den in the eighties to a flat in the two-thousands.", Era.Years), .. Skins.All];

    public static Skin Of(string? id) => All.FirstOrDefault(s => s.Id == id) ?? All[0];
    public Era For(Kit k) => Rooms.Length == 1 ? Rooms[0] : Rooms.FirstOrDefault(e => e.Systems.Contains(k.Id)) ?? Rooms[1];
    /// <summary>Its games are in one long line, see <see cref="Rack.Flow"/>.</summary>
    public bool Line => Rooms[0].Rack.Flow;
    /// <summary>The one after it, or before it.</summary>
    public Skin Next(int by) => All[((Array.IndexOf(All, this) + by) % All.Length + All.Length) % All.Length];
}
