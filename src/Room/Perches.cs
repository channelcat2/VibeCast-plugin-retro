using System.Numerics;

namespace VibeCast.Retro.Room;

/// <summary>How the characters get about in a room, see World.People.cs. What is not said is as in every room.</summary>
internal sealed record Footing
{
    /// <summary>They float in the water or in the air, and need nothing to stand on.</summary>
    public bool Floats { get; init; }
    /// <summary>How far before the front of the shelf they walk.</summary>
    public float Aisle { get; init; } = 0.26f;
    /// <summary>How high the ground is at x and z of the room, before the shelf and before the table. Null for a floor at 0.</summary>
    public Func<float, float, float>? Ground { get; init; }
    /// <summary>What they stand and sit on. Null for a lift, a stool and a cushion in what the room is made of.</summary>
    public Func<Perches.Set>? Perch { get; init; }
}

/// <summary>What the characters stand on before a high shelf, and what they sit on before the screen: a foot, a post of any height, a small deck and a round seat, in what each room is made of.</summary>
internal static class Perches
{
    /// <summary>The foot begins at the floor and the post is 1 high. The top of the deck and of the seat is at 0.</summary>
    internal sealed record Set(Mesh Foot, Mesh Post, Mesh Deck, Mesh Seat, Mesh Pillow);
    public const float DeckWide = 0.110f, SeatWide = 0.085f;

    public static Set Of(Era e)
    {
        if (e.Footing.Perch is { } own) return own();
        var (hard, trim, soft, glow) = e.Own switch
        {
            "Drive" => (Matter.Chrome, Matter.MattBlack, Matter.Pink, Matter.GlowPink),
            "Arcade" => (Matter.Chrome, Matter.MattBlack, Matter.Red, Matter.GlowGold),
            "Orbit" => (Matter.Silver, Matter.SteelGrey, Matter.Navy, Matter.GlowBlue),
            "Sea" => (Matter.Gold, Matter.Cream, Matter.Pink, Matter.Gold),
            "City" => (Matter.MattBlack, Matter.Chrome, Matter.Violet, Matter.GlowPink),
            "Machine" => (Matter.Gold, Matter.Brown, Matter.Orange, Matter.Gold),
            "Keep" => (Matter.DarkWood, Matter.LampFoot, Matter.Red, Matter.Gold),
            "Pixels" => (Matter.Lime, Matter.Brown, Matter.Red, Matter.Yellow),
            "Haunted" => (Matter.DarkWood, Matter.LampFoot, Matter.Violet, Matter.Gold),
            _ => e.Id switch
            {
                "80s" => (Matter.DarkWood, Matter.Gold, Matter.Orange, Matter.Gold), "early90s" => (Matter.Wood, Matter.LampFoot, Matter.Teal, Matter.Wood),
                "late90s" => (Matter.Silver, Matter.MattBlack, Matter.Navy, Matter.Silver), _ => (Matter.Chrome, Matter.MattBlack, Matter.Red, Matter.Chrome),
            },
        };
        // Everything there is made of blocks.
        if (e.Own == "Pixels")
        {
            static Mesh Box(Matter m, float y, float w, float h) => new Mesh().Block(new(0, y, 0), new(w, h, w), 0, m, 1);
            return new(Box(trim, 0.012f, 0.18f, 0.024f), Box(hard, 0.5f, 0.045f, 1), Box(trim, -0.014f, 0.22f, 0.028f).Put(Box(hard, -0.003f, 0.224f, 0.008f)), Box(soft, -0.018f, 0.15f, 0.036f), Box(soft, -0.016f, 0.15f, 0.032f));
        }
        static Mesh Round(Matter m, params (float R, float Y)[] line) => new Mesh().Put(new Mesh().Turned(m, true, true, 36, line), Mesh.Lying);
        var foot = Round(trim, (0.092f, 0), (0.095f, 0.006f), (0.088f, 0.013f), (0.030f, 0.020f), (0.016f, 0.032f));
        var post = Round(hard, (0.0095f, 0), (0.0095f, 1));
        var deck = Round(hard, (0.030f, -0.030f), (DeckWide - 0.012f, -0.020f), (DeckWide, -0.015f), (DeckWide, -0.004f), (DeckWide - 0.005f, 0)).Put(Round(glow, (DeckWide + 0.0015f, -0.012f), (DeckWide + 0.0015f, -0.007f)));
        var seat = Round(hard, (0.020f, -0.050f), (0.060f, -0.040f), (0.072f, -0.036f), (0.072f, -0.030f)).Put(Round(soft, (0.070f, -0.034f), (0.080f, -0.029f), (SeatWide, -0.018f), (0.081f, -0.007f), (0.068f, -0.001f), (0.040f, 0.001f), (0.001f, 0)));
        var pillow = Round(soft, (0.060f, -0.032f), (0.078f, -0.028f), (SeatWide, -0.018f), (0.080f, -0.007f), (0.068f, -0.001f), (0.040f, 0.001f), (0.001f, 0));
        return new(foot, post, deck, seat, pillow);
    }
}
