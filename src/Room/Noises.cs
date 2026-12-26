namespace VibeCast.Retro.Room;

/// <summary>What the things of one console are, for the ear.</summary>
/// <param name="Box">carton, case or jewel.</param>
/// <param name="Media">cart, small, disc or floppy.</param>
/// <param name="Way">How a game gets in: slot, press, lid, tray, pull or drive.</param>
/// <param name="Size">1 is a console as large as a Super Nintendo. A larger one sounds deeper.</param>
/// <param name="Power">What turns it on: slide, push, small or soft.</param>
/// <param name="Reset">The same for its reset button.</param>
/// <param name="Runs">What turns in it while it is on, one of <see cref="Drive.All"/>, or nothing.</param>
internal sealed record Voice(string Box, string Media, string Way, float Size, string Power, string Reset, string Runs = "")
{
    public static readonly Dictionary<string, Voice> All = new()
    {
        ["nes"] = new("carton", "cart", "press", 1.15f, "push", "push"), ["snes"] = new("carton", "cart", "slot", 1, "slide", "slide"), ["n64"] = new("carton", "cart", "slot", 1.1f, "slide", "push"),
        ["genesis"] = new("case", "cart", "slot", 0.95f, "slide", "push"), ["sms"] = new("case", "cart", "slot", 1.05f, "push", "push"),
        ["gb"] = new("carton", "small", "slot", 0.5f, "small", "small"), ["gbc"] = new("carton", "small", "slot", 0.47f, "small", "small"), ["gba"] = new("carton", "small", "slot", 0.45f, "small", "small"), ["gg"] = new("carton", "small", "slot", 0.58f, "small", "small"),
        ["psx"] = new("jewel", "disc", "lid", 0.95f, "push", "push", "cd"), ["gc"] = new("case", "disc", "lid", 0.9f, "push", "push", "mini"),
        ["ps2"] = new("case", "disc", "tray", 1.1f, "soft", "soft", "dvd"), ["xbox"] = new("case", "disc", "tray", 1.4f, "soft", "soft", "disk"), ["x360"] = new("case", "disc", "tray", 1.2f, "soft", "soft", "dvd"), ["ps3"] = new("case", "disc", "pull", 1.4f, "soft", "soft", "slot"),
        ["wii"] = new("case", "disc", "pull", 1.0f, "soft", "push", "slot"),
        ["wiiu"] = new("case", "disc", "pull", 1.0f, "soft", "soft", "slot"),
        ["dos"] = new("carton", "floppy", "drive", 1.7f, "push", "push", "pc"),
        ["arcade"] = new("case", "cart", "slot", 1.6f, "soft", "push"),
        ["dc"] = new("jewel", "disc", "lid", 0.9f, "push", "push", "giga"),
        ["mac"] = new("carton", "floppy", "drive", 1.2f, "push", "push", "floppy"),
    };
    /// <summary>A console that nobody thought of here still makes some sound.</summary>
    public static Voice Of(Kit k) => k is Kits.DosDisc ? All[k.Id] with { Media = "disc", Way = "tray" } : All.GetValueOrDefault(k.Id) ?? new(k.Kind == BoxKind.Case ? "case" : "carton", "cart", "slot", 1, "push", "push");
}

/// <summary>
/// All sounds of the room, by name. What is said after the dot is the kind of thing, and after the colon how large it is in percent, such as
/// "seat.cart:115". Nothing is recorded: they are worked out from what things are made of and how they touch.
/// </summary>
internal static class Noises
{
    /// <summary>So many different takes there are of each, so that no two in a row are the same.</summary>
    public const int Takes = 3;

    // ---- What things are made of ----

    private static Body Shell(float size) => new(11, 28, (380 / size, 0.070f), (9000 / MathF.Sqrt(size), 0.014f), 0.4f, 0.35f, (255 / size, 0.09f, 0.35f));
    private static Body Console(float size) => new(12, 32, (165 / size, 0.090f), (6800 / MathF.Sqrt(size), 0.016f), 1.2f, 0.25f, (118 / size, 0.12f, 0.35f));
    private static Body Cart(float size) => new(13, 27, (540 / size, 0.055f), (9500, 0.012f), 0.2f, 0.35f, (335 / size, 0.07f, 0.35f));
    private static readonly Body Card = new(14, 24, (200, 0.045f), (5600, 0.009f), 0.4f, 1.1f, (128, 0.08f, 0.35f), (212, 0.06f, 0.3f)), Soft = new(15, 26, (340, 0.045f), (7600, 0.011f), 0.5f, 0.45f, (192, 0.065f, 0.35f)),
        Jewel = new(16, 30, (800, 0.055f), (11500, 0.015f), -0.2f, 0.38f, (385, 0.055f, 0.3f)), Disc = new(17, 14, (640, 0.110f), (9200, 0.035f), 1.0f, 0.15f), Wood = new(18, 20, (92, 0.110f), (1900, 0.024f), 3.2f, 0.12f, (121, 0.12f, 0.4f)),
        Board = new(19, 18, (165, 0.080f), (3000, 0.017f), 2.4f, 0.15f), Spring = new(20, 9, (1650, 0.130f), (8800, 0.045f), 1.6f, 0), Pins = new(21, 12, (2400, 0.022f), (10500, 0.007f), 1.0f, 0.5f), Static = new(23, 0, default, default, 0, 1), Glass = new(22, 8, (240, 0.160f), (3900, 0.050f), 5, 0);

    private static readonly Body Coin = new(27, 9, (2350, 0.085f), (8200, 0.030f), 0.5f, 0.1f);
    private static Body Box(string kind) => kind switch { "case" => Soft, "jewel" => Jewel, _ => Card };
    private static Body Media(string kind) => kind switch { "disc" => Disc, "small" => Cart(0.55f), "floppy" => Cart(0.8f), _ => Cart(1) };

    /// <summary>Works out one of them. The same name and take is always the same sound.</summary>
    public static float[] Make(string name, int take)
    {
        var colon = name.IndexOf(':');
        var size = colon < 0 ? 1 : int.Parse(name[(colon + 1)..]) / 100f;
        var word = colon < 0 ? name : name[..colon];
        var dot = word.IndexOf('.');
        var (what, kind) = dot < 0 ? (word, "") : (word[..dot], word[(dot + 1)..]);
        var seed = take * 7919;
        foreach (var c in name) seed = unchecked(seed * 31 + c);
        Making New(float seconds) => new(seed, seconds);
        float Swell(float t, float from, float to, float peak = 0.5f) => Making.Swell(t, from, to, peak);
        // A small thing is quieter than a large one.
        var small = Math.Clamp(8 * MathF.Log2(size), -7, 2);

        switch (what)
        {
            // ---- At the shelf ----

            // Another one is back in its row.
            case "home": return New(0.36f).Of(Box(kind), t => t.Rub(0, 0.075f, 700, 0.6f, 0.55f, 0.6f).Settle(0.058f, 0.045f, 4, 1.6f, 0.8f)).Of(Board, t => t.Settle(0.060f, 0.040f, 3, 2.4f, 1.6f)).Dull(6875).At(-34);
            // Turned round between two hands: it goes along the fingers, and lies in them again.
            case "turn": return New(0.36f).Of(Box(kind), t => t.Hit(0.012f, 2.4f, 0.25f).Rub(0.02f, 0.19f, 300, 0.9f, 0.35f).Settle(0.170f, 0.05f, 4, 2.2f, 0.7f)).Air(t => 420 + 380 * Swell(t, 0, 0.24f), 0.9f, t => 0.4f * Swell(t, 0, 0.25f, 0.45f)).Dull(6000).At(-33);
            // A booklet slides out of its box, or into it.
            case "slide": return New(0.46f).Of(Static, t => t.Rub(0, 0.33f, 900, 0.13f, 1.6f, 0.42f)).Of(Card, t => t.Settle(0.300f, 0.05f, 3, 1.4f, 0.04f)).Air(t => 1300 + 900 * Swell(t, 0, 0.36f), 1, t => 0.35f * Swell(t, 0, 0.36f, 0.45f)).Dull(7000).At(-31, 0.4f);
            // A leaf is lifted, goes through the air and lies down.
            case "leaf": return New(0.44f).Air(t => 2500 - 1500 * Swell(t, 0.02f, 0.34f), 0.9f, t => 0.5f * Swell(t, 0, 0.13f, 0.3f) + 0.65f * Swell(t, 0.07f, 0.34f, 0.72f)).Of(Static, t => t.Rub(0.01f, 0.30f, 900, 0.18f, 0.5f, 0.35f)).Of(Card, t => t.Settle(0.250f, 0.06f, 4, 1.4f, 0.05f)).Dull(7000).At(-31, 0.1f);
            // The thin metal of a disk scrapes along until it is open, and its spring snaps it back.
            case "shutter" when kind == "open": return New(0.24f).Of(Pins, t => t.Rub(0, 0.10f, 2600, 0.25f, 0.5f, 0.6f).Hit(0.105f, 0.4f, 0.6f)).Of(Cart(0.8f), t => t.Hit(0.105f, 0.7f, 0.8f)).Dull(9000).At(-29);
            case "shutter": return New(0.20f).Of(Pins, t => t.Rub(0, 0.035f, 3600, 0.25f, 0.4f, 0.7f).Hit(0.038f, 0.25f, 1.0f)).Of(Cart(0.8f), t => t.Bounce(0.038f, 0.5f, 1.3f, 2, 0.016f)).Dull(10000).At(-26);
            // A step along the shelf is a small soft note. Here the number is not a size but the note, and all takes are alike.
            case "note":
            {
                var pitch = 440 * MathF.Pow(2, (MathF.Round(size * 100) - 69) / 12);
                float Ring(float t, float seconds) => MathF.Exp(-t / seconds) * (0.5f - 0.5f * MathF.Cos(MathF.PI * Math.Min(1, t / 0.003f)));
                return New(0.30f).Hum(_ => pitch, t => Ring(t, 0.034f), 1).Hum(_ => pitch * 2, t => 0.16f * Ring(t, 0.017f), 1).Hum(_ => pitch / 2, t => 0.5f * Ring(t, 0.027f), 1).At(-34, 0);
            }

            // ---- The box ----

            // Fingers close around it one after the other, and it slides out from between its neighbours.
            case "grab": return New(0.40f).Of(Box(kind), t => t.Hit(0.005f, 1.9f, 0.6f).Settle(0.026f, 0.03f, 3, 1.5f, 0.5f).Rub(0.03f, 0.25f, 650, 0.6f, 0.8f, 0.35f)).Of(Board, t => t.Rub(0.03f, 0.20f, 220, 1.5f, 0.3f, 0.3f)).Air(t => 380 + 300 * Swell(t, 0.05f, 0.34f), 0.8f, t => 0.12f * Swell(t, 0.05f, 0.34f)).Dull(7000).At(-28);
            case "open":
                if (kind == "carton") // The tongue rubs its way out, and the flap bends back.
                    return New(0.50f).Of(Card, t => t.Rub(0, 0.155f, 1500, 0.40f, 1.1f, 0.68f).Settle(0.145f, 0.025f, 3, 1.8f, 1.2f).Rub(0.16f, 0.38f, 600, 0.7f, 0.7f, 0.3f).Settle(0.22f, 0.15f, 4, 3, 0.35f)).Air(1100, 0.7f, t => 0.08f * Swell(t, 0.12f, 0.38f, 0.3f)).Dull(8500).At(-25);
                // Its edge springs open, first at one end.
                return New(0.52f).Of(Box(kind), t => t.Rub(0, 0.02f, 700, 0.5f, 0.4f).Hit(0.012f, 0.55f, 1.2f).Settle(0.036f, 0.022f, 4, 0.6f, 1.6f).Rub(0.06f, 0.33f, 260, 0.8f, 0.45f, 0.3f).Settle(0.335f, 0.04f, 3, 2, 0.8f)).Air(800, 0.7f, t => 0.07f * Swell(t, 0.03f, 0.32f, 0.3f)).Dull(8500).At(-24.5f);
            case "shut":
                if (kind == "carton") return New(0.38f).Of(Card, t => t.Rub(0, 0.10f, 1100, 0.45f, 0.9f, 0.6f).Settle(0.085f, 0.03f, 4, 2.2f, 1.5f).Rub(0.09f, 0.20f, 500, 0.6f, 0.45f, 0.3f)).Dull(7500).At(-27);
                return New(0.40f).Of(Box(kind), t => t.Rub(0, 0.06f, 300, 0.8f, 0.4f, 0.7f).Settle(0.060f, 0.014f, 3, 0.8f, 1.5f).Settle(0.078f, 0.040f, 4, 0.6f, 1.6f)).Air(600, 0.8f, t => 0.06f * Swell(t, 0, 0.09f, 0.7f)).Dull(8000).At(-25);
            // It lies down on the table: one edge first.
            case "down": return New(0.46f).Of(Wood, t => t.Settle(0.012f, 0.012f, 2, 3, 1.8f).Settle(0.040f, 0.035f, 4, 3.6f, 2.8f)).Of(Box(kind), t => t.Settle(0.012f, 0.012f, 2, 1.8f, 0.8f).Settle(0.040f, 0.040f, 4, 1.8f, 1.1f).Rub(0.045f, 0.16f, 450, 0.8f, 0.5f, 0.3f)).Dull(4200).At(-26, 0.5f);
            case "up": return New(0.36f).Of(Box(kind), t => t.Hit(0.008f, 2.4f, 0.6f).Rub(0, 0.15f, 600, 0.8f, 0.7f, 0.4f)).Of(Wood, t => t.Rub(0, 0.10f, 300, 1.8f, 1).Settle(0.072f, 0.03f, 3, 3, 0.7f)).Air(420, 0.8f, t => 0.10f * Swell(t, 0.04f, 0.30f)).Dull(4200).At(-29);

            // ---- The game ----

            case "take":
                if (kind == "disc") return New(0.55f).Of(Box("case"), t => t.Hit(0.014f, 2, 0.5f).Settle(0.030f, 0.012f, 3, 0.6f, 1.4f)).Of(Disc, t => t.Hit(0.031f, 0.6f, 0.8f).Settle(0.10f, 0.10f, 4, 0.9f, 0.10f)).Dull(9000).At(-27);
                return New(0.42f).Of(Card, t => t.Rub(0, 0.27f, 900, 0.6f, 0.8f, 0.45f)).Of(Media(kind), t => t.Rub(0, 0.25f, 500, 0.5f, 0.55f, 0.45f).Settle(0.225f, 0.045f, 4, 1.1f, 0.6f)).Dull(5600).At(-28);
            case "keep":
                if (kind == "disc") return New(0.48f).Of(Soft, t => t.Settle(0.030f, 0.014f, 3, 0.9f, 1.2f).Hit(0.050f, 0.6f, 1.3f)).Of(Disc, t => t.Hit(0.030f, 0.9f, 0.6f)).Dull(8500).At(-27);
                return New(0.44f).Of(Card, t => t.Rub(0, 0.18f, 900, 0.6f, 0.8f, 0.45f).Settle(0.170f, 0.030f, 4, 2.4f, 1.5f)).Of(Media(kind), t => t.Rub(0, 0.18f, 450, 0.5f, 0.5f).Settle(0.170f, 0.035f, 3, 1.6f, 0.8f)).Dull(6500).At(-28);
            case "blow":
            {
                // Two breaths, as they are in the play: they begin with the lips, and the edge of the cartridge whistles a little.
                var length = World.BlowTo - World.BlowFrom;
                float Breath(float t) => Math.Max(0, World.Breath(World.BlowFrom + t));
                return New(length + 0.10f).Air(t => 420 + 240 * Breath(t), 0.7f, t => 0.9f * Breath(t)).Air(t => 1250 + 500 * Breath(t) + 90 * MathF.Sin(t * 37), 2.2f, t => 0.55f * MathF.Pow(Breath(t), 1.6f) * (0.86f + 0.14f * MathF.Sin(t * 53 + 2 * MathF.Sin(t * 19))))
                    .Air(5200, 0.8f, t => 0.30f * MathF.Pow(Breath(t), 2.2f)).Dull(8500).At(-21.5f, 0);
            }

            // ---- Into the console, and out ----

            // Down between the walls of the slot, and over its contacts.
            case "rub": return New(0.30f).Of(Media(kind), t => t.Hit(0.006f, 1.4f, 0.35f).Rub(0, 0.18f, 1000, 0.45f, 0.9f, 0.62f).Settle(0.05f, 0.11f, 4, 1.2f, 0.18f)).Of(Shell(size), t => t.Rub(0, 0.18f, 700, 0.7f, 0.8f, 0.6f)).Of(Pins, t => t.Rub(0.09f, 0.18f, 1200, 0.14f, 0.20f, 0.7f)).Dull(6500).At(-28.5f + small);
            // It sits: the contacts take hold, and the shells meet.
            case "seat":
                if (kind == "floppy") // The disk drops, the drive takes hold of it, and its button jumps out.
                    return New(0.34f).Of(Console(size), t => t.Hit(0.010f, 0.6f, 2.2f).Hit(0.052f, 0.7f, 2.8f)).Of(Cart(0.8f), t => t.Hit(0.010f, 0.3f, 0.9f)).Of(Spring, t => t.Hit(0.052f, 0.2f, 0.16f).Bounce(0.066f, 0.2f, 0.06f, 3, 0.02f)).At(-21);
                return New(0.42f).Of(Pins, t => t.Rub(0, 0.024f, 2200, 0.12f, 0.4f)).Of(Console(size), t => t.Settle(0.020f, 0.010f, 2, 1.3f, 2.2f).Settle(0.034f, 0.030f, 3, 2, 1.3f)).Of(Media(kind), t => t.Settle(0.020f, 0.008f, 2, 0.8f, 1.1f).Settle(0.033f, 0.030f, 4, 1, 0.5f)).Of(Spring, t => t.Hit(0.021f, 0.4f, 0.02f)).Dull(8500).At(-21.5f + small);
            case "pull": return New(0.44f).Of(Pins, t => t.Rub(0, 0.05f, 1800, 0.12f, 0.4f, 0.7f)).Of(Console(size), t => t.Settle(0.040f, 0.022f, 3, 1.4f, 1.7f).Rub(0.04f, 0.23f, 500, 0.7f, 0.8f, 0.3f)).Of(Media(kind), t => t.Settle(0.041f, 0.018f, 3, 0.8f, 0.9f).Rub(0.04f, 0.23f, 900, 0.45f, 0.8f, 0.3f)).Of(Spring, t => t.Hit(0.040f, 0.4f, 0.02f)).Dull(8000).At(-24.5f + small);
            // An NES holds the cartridge down with a frame on springs, until it catches.
            case "press": return New(0.50f).Of(Spring, t => t.Settle(0.066f, 0.06f, 4, 0.4f, 0.07f)).Of(Console(size), t => t.Rub(0, 0.055f, 500, 0.9f, 0.8f).Settle(0.062f, 0.010f, 2, 1.1f, 2.6f).Settle(0.079f, 0.035f, 3, 1.8f, 1.5f)).Of(Cart(1), t => t.Settle(0.063f, 0.03f, 4, 0.9f, 0.9f)).Dull(8500).At(-21);
            case "loose": return New(0.52f).Of(Console(size), t => t.Hit(0.010f, 0.9f, 1.5f).Settle(0.058f, 0.05f, 4, 1.4f, 2.1f)).Of(Spring, t => t.Hit(0.011f, 0.4f, 0.05f).Settle(0.058f, 0.10f, 4, 0.4f, 0.07f)).Of(Cart(1), t => t.Settle(0.059f, 0.07f, 5, 0.9f, 0.8f)).Dull(8500).At(-22.5f);
            case "touch": return New(0.34f).Of(Console(size), t => t.Settle(0.010f, 0.025f, 3, 1.6f, 1.5f)).Of(Media(kind), t => t.Settle(0.010f, 0.045f, 4, 1, 0.8f)).Dull(7000).At(-26);

            // ---- Flaps and lids ----

            case "flap": return New(0.38f).Of(Shell(1.2f), t => t.Hit(0.006f, 1.3f, 0.7f).Rub(0.01f, 0.26f, 500, 0.7f, 0.6f, 0.4f).Settle(0.22f, 0.04f, 3, 1.6f, 0.4f)).Dull(5200).At(-29);
            // The catch lets go, and a spring lifts the lid.
            case "lid": return New(0.52f).Of(Shell(size), t => t.Hit(0.005f, 0.8f, 1).Settle(0.034f, 0.016f, 3, 0.6f, 1.6f).Rub(0.05f, 0.42f, 300, 0.8f, 0.5f, 0.35f)).Of(Console(size), t => t.Hit(0.034f, 1.2f, 1.1f)).Of(Spring, t => t.Hit(0.035f, 0.4f, 0.045f)).Air(t => 420 + 380 * Swell(t, 0.03f, 0.4f, 0.3f), 0.9f, t => 0.08f * Swell(t, 0.03f, 0.42f, 0.3f)).Dull(8500).At(-24);
            // It is all the way up, and swings a little.
            case "stop": return New(0.36f).Of(Shell(size), t => t.Settle(0.006f, 0.12f, 5, 2, 1.2f)).Of(Console(size), t => t.Settle(0.006f, 0.05f, 3, 2.4f, 1.1f)).Dull(3800).At(-28, 0.4f);
            case "clap": return New(0.42f).Of(Shell(size), t => t.Settle(0.010f, 0.012f, 3, 0.9f, 1.7f).Settle(0.026f, 0.04f, 4, 0.8f, 0.8f)).Of(Console(size), t => t.Settle(0.010f, 0.025f, 3, 1.6f, 2.4f)).Of(Spring, t => t.Hit(0.027f, 0.4f, 0.02f)).Air(380, 0.9f, t => 0.08f * Swell(t, 0, 0.06f, 0.2f)).Dull(8000).At(-22.5f);

            // ---- Discs ----

            // Three small balls hold it.
            case "hub": return New(0.48f).Of(Shell(size), t => t.Hit(0.008f, 0.6f, 1.2f).Settle(0.021f, 0.010f, 3, 0.5f, 1.6f)).Of(Disc, t => t.Hit(0.008f, 0.9f, 0.5f).Hit(0.021f, 0.6f, 0.7f)).Dull(9500).At(-24);
            case "lay": return New(0.42f).Of(Shell(1), t => t.Settle(0.008f, 0.08f, 5, 1.2f, 1)).Of(Disc, t => t.Settle(0.008f, 0.08f, 5, 0.9f, 0.6f)).Dull(8500).At(-27);
            // A small motor, its gears, and the end of the way.
            case "trayout": case "trayin":
            {
                var end = what == "trayout" ? 0.44f : 0.27f;
                float Fast(float t) => Ease.Soft(t, 0, 0.07f) * (1 - 0.35f * Ease.Soft(t, end - 0.08f, end));
                float On(float t) => t < end ? Ease.Soft(t, 0, 0.03f) : MathF.Exp(-(t - end) * 90);
                return New(end + 0.30f).Hum(t => 118 + 92 * Fast(t), t => 0.030f * On(t), 1, 0.5f, 0.7f, 0.3f, 0.35f, 0.15f, 0.2f).Of(Console(size), t => t.Teeth(0.005f, end, u => 240 + 330 * Fast(u), 0.35f, _ => 0.14f).Rub(0, end, 500, 0.6f, 0.35f).Hit(0.004f, 0.6f, 0.9f).Hit(end, 0.8f, 2.7f).Hit(end + 0.022f, 0.9f, 1.3f))
                    .Of(Shell(1), t => t.Teeth(0.01f, end, u => 120 + 165 * Fast(u), 0.25f, _ => 0.08f).Hit(end, 0.4f, 1)).Air(2600, 1.2f, t => 0.035f * On(t) * Fast(t)).At(-23.5f);
            }
            // Rollers take the disc out of the hand, or bring it back.
            case "draw": case "give":
            {
                const float end = 0.40f;
                float On(float t) => t < end ? Ease.Soft(t, 0, 0.05f) : MathF.Exp(-(t - end) * 60);
                return New(0.72f).Hum(t => 150 + (what == "draw" ? 70 : -30) * Ease.Soft(t, 0, 0.3f), t => 0.034f * On(t), 1, 0.4f, 0.5f, 0.2f, 0.2f).Of(Console(size), t => t.Teeth(0.01f, end, _ => 390, 0.45f, _ => 0.10f).Rub(0, end, 600, 0.6f, 0.35f).Hit(end + 0.02f, 1.0f, 2.2f).Hit(end + 0.06f, 0.8f, 1.2f)).Of(Disc, t => t.Rub(0, 0.3f, 300, 0.4f, 0.10f)).Dull(5200).At(-25.5f);
            }
            // What turns in it gets up to its speed, and stops again. See Drive for what is heard between the two.
            case "spin": return Drive.All[kind].Start(New(2.7f), size);
            case "spun": return Drive.All[kind].Stop(New(1.5f), size);

            // ---- A PC ----

            // Its fan and its hard disk, the beep that all is well, and the drive that looks for its first track.
            case "pc":
            {
                float Fast(float t) => Ease.Soft(t, 0, 1.1f);
                float On(float t) => Ease.Soft(t, 0, 0.5f) * (1 - Ease.Soft(t, 1.7f, 3.0f));
                return New(3.05f).Air(t => 180 + 330 * Fast(t), 0.9f, t => 0.26f * On(t)).Hum(t => 20 + 100 * Fast(t), t => 0.030f * On(t), 1, 0.4f, 0.25f).Hum(t => 60 + 420 * Fast(t), t => 0.006f * On(t), 1, 0.5f, 0.3f)
                    .Hum(_ => 896, t => 0.060f * Ease.Soft(t, 0.72f, 0.723f) * (1 - Ease.Soft(t, 0.90f, 0.905f)), 1, 0, 0.33f, 0, 0.2f, 0, 0.14f)
                    .Hum(t => 150 + 40 * Ease.Soft(t, 1.10f, 1.34f), t => 0.045f * Swell(t, 1.08f, 1.36f) + 0.035f * Swell(t, 1.46f, 1.62f), 1, 0.6f, 0.4f, 0.2f).Of(Console(size), t => t.Hit(1.36f, 1.2f, 0.9f)).Dull(4600).At(-30, 0.2f);
            }
            case "pcoff": return New(1.3f).Air(t => 150 + 360 * MathF.Exp(-t * 2.4f), 0.9f, t => 0.26f * MathF.Exp(-t * 2.6f)).Hum(t => 20 + 100 * MathF.Exp(-t * 2), t => 0.03f * MathF.Exp(-t * 2.6f), 1, 0.4f, 0.25f).Dull(4200).At(-32, 0);

            // ---- An arcade machine ----

            // A coin goes over the edge of the slot, rolls down a way of metal inside, and falls to the others.
            case "coin": return New(0.95f).Of(Coin, t => t.Hit(0.160f, 0.30f, 0.30f).Bounce(0.300f, 0.35f, 0.22f, 3, 0.035f).Hit(0.440f, 0.35f, 0.20f).Bounce(0.600f, 0.5f, 0.42f, 4, 0.034f))
                .Of(Console(1.6f), t => t.Hit(0.165f, 0.8f, 0.9f).Hit(0.302f, 1.0f, 0.8f).Hit(0.442f, 1.0f, 0.7f).Hit(0.602f, 1.4f, 2.0f)).Air(1500, 0.9f, t => 0.05f * Swell(t, 0.19f, 0.58f)).Dull(6800).At(-27, 0.4f);

            // ---- Switches ----

            case "on": case "off":
            {
                var up = what == "off" ? 0.9f : 1;
                return kind switch
                {
                    // It slides over a bump and stops hard.
                    "slide" => New(0.22f).Of(Shell(0.6f), t => t.Rub(0, 0.030f, 1800, 0.25f, 0.5f, 0.6f).Hit(0.024f, 0.22f, 1 * up).Hit(0.041f, 0.18f, 2.2f)).Of(Console(size), t => t.Hit(0.041f, 0.6f, 2.4f * up)).Of(Spring, t => t.Hit(0.025f, 0.15f, 0.03f)).At(-21.5f),
                    "small" => New(0.13f).Of(Shell(0.32f), t => t.Rub(0, 0.016f, 2200, 0.16f, 0.4f, 0.6f).Hit(0.012f, 0.14f, 0.9f).Hit(0.022f, 0.13f, 1.8f * up)).Of(Shell(size), t => t.Hit(0.022f, 0.4f, 1)).At(-25.5f),
                    "soft" => New(0.16f).Of(Shell(0.45f), t => t.Hit(0.006f, 0.30f, 0.9f).Hit(0.019f, 0.20f, 1.3f * up)).Of(Console(size), t => t.Hit(0.019f, 0.9f, 0.9f)).At(-26),
                    // Down until it catches, or out of it again.
                    _ => New(0.24f).Of(Shell(0.6f), t => t.Hit(0.004f, 0.6f, 0.7f).Hit(0.030f, 0.20f, 2.2f * up).Hit(0.064f, 0.35f, what == "on" ? 0.9f : 1.5f)).Of(Console(size), t => t.Hit(0.030f, 0.6f, 2.5f * up).Hit(0.064f, 0.9f, 0.8f)).Of(Spring, t => t.Hit(0.031f, 0.15f, 0.06f).Hit(0.065f, 0.2f, 0.03f)).At(-21.5f),
                };
            }

            // ---- The television ----

            // A deep knock from the coil, the glass crackles as it charges, and a very high whistle that dies away.
            case "tube": return New(1.5f).Of(Console(2.2f), t => t.Hit(0.004f, 0.5f, 1.6f).Hit(0.030f, 1.8f, 3)).Hum(t => 60 - 6 * t, t => 0.06f * MathF.Exp(-t * 8) * Ease.Soft(t, 0.02f, 0.04f), 1, 0.55f, 0.3f, 0.12f).Of(Glass, t => t.Hit(0.030f, 1.5f, 0.6f))
                .Of(Static, t => t.Crackle(0.035f, 0.95f, 900, 0.07f, 3.2f, 0.16f)).Air(6200, 0.7f, t => 0.11f * MathF.Exp(-t * 5.5f) * Ease.Soft(t, 0.02f, 0.09f)).Hum(_ => 11800, t => 0.0045f * Ease.Soft(t, 0.05f, 0.3f) * (1 - Ease.Soft(t, 0.5f, 1.45f)), 1).At(-22.5f, 1.8f);
            // It goes over to another signal: a small relay, and a breath of snow that is soon over.
            case "caught": return New(0.55f).Of(Shell(0.8f), t => t.Hit(0.012f, 0.30f, 1.3f).Hit(0.030f, 0.4f, 0.7f)).Air(2600, 0.6f, t => 0.30f * Swell(t, 0.01f, 0.30f, 0.25f)).Air(900, 0.8f, t => 0.12f * Swell(t, 0.02f, 0.40f, 0.3f)).Dull(5200).At(-27, 1.8f);
            // It goes dark: a knock, and the glass gives its charge away.
            case "dark": return New(1.0f).Of(Console(2.2f), t => t.Hit(0.003f, 0.6f, 2.2f).Hit(0.019f, 1.6f, 2.4f)).Hum(t => 150 * MathF.Exp(-t * 7) + 38, t => 0.06f * MathF.Exp(-t * 13), 1, 0.5f, 0.2f).Of(Static, t => t.Crackle(0.02f, 0.75f, 750, 0.07f, 3.0f, 0.14f)).Air(5600, 0.7f, t => 0.10f * MathF.Exp(-t * 8) * Ease.Soft(t, 0, 0.02f)).At(-24, 1.8f);

            // Another console is put on the table.
            case "stand": return New(0.52f).Of(Wood, t => t.Settle(0.010f, 0.015f, 2, 3, 3.5f).Settle(0.044f, 0.05f, 4, 3.6f, 4.5f)).Of(Console(size), t => t.Settle(0.010f, 0.015f, 2, 2, 1.4f).Settle(0.044f, 0.05f, 4, 2.2f, 1.9f).Rub(0.04f, 0.22f, 200, 0.9f, 0.6f, 0.2f)).Dull(3800).At(-26 + small / 2, 0.4f);
            default: throw new ArgumentException($"no sound {name}");
        }
    }
}
