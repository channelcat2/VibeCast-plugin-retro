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

    private static Body Shell(float size) => new(11, 18, (420 / size, 0.045f), (9000 / MathF.Sqrt(size), 0.012f), 0.6f, 0.40f);
    private static Body Console(float size) => new(12, 22, (190 / size, 0.065f), (6800 / MathF.Sqrt(size), 0.014f), 1.7f, 0.25f);
    private static Body Cart(float size) => new(13, 17, (620 / size, 0.036f), (9500, 0.010f), 0.4f, 0.40f);
    private static readonly Body Card = new(14, 14, (240, 0.022f), (5600, 0.007f), 0.8f, 0.9f), Soft = new(15, 17, (420, 0.032f), (7600, 0.010f), 0.9f, 0.45f),
        Jewel = new(16, 20, (900, 0.045f), (11500, 0.013f), 0.0f, 0.40f), Disc = new(17, 14, (640, 0.110f), (9200, 0.035f), 1.0f, 0.15f), Wood = new(18, 14, (92, 0.090f), (1700, 0.020f), 4.6f, 0.10f),
        Board = new(19, 12, (170, 0.060f), (3000, 0.014f), 3.2f, 0.15f), Spring = new(20, 9, (1650, 0.130f), (8800, 0.045f), 1.6f, 0), Pins = new(21, 12, (2400, 0.022f), (10500, 0.007f), 1.0f, 0.5f), Static = new(23, 0, default, default, 0, 1), Glass = new(22, 8, (240, 0.160f), (3900, 0.050f), 5, 0);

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
            case "home": return New(0.24f).Of(Box(kind), t => t.Rub(0, 0.06f, 700, 0.4f, 0.3f).Bounce(0.055f, 0.8f, 0.7f, 3, 0.022f)).Of(Board, t => t.Bounce(0.055f, 1.6f, 1.6f, 3, 0.022f)).Dull(7000).At(-34);
            // Turned round between two hands: air, and a soft touch at its end. No rubbing, which sounds creaky when it comes often.
            case "turn": return New(0.30f).Of(Box(kind), t => t.Hit(0.170f, 1.6f, 0.7f)).Air(t => 480 + 420 * Swell(t, 0, 0.24f), 1.2f, t => 0.6f * Swell(t, 0, 0.24f, 0.45f)).Dull(5200).At(-33, 0.2f);
            // A booklet slides out of its box, or into it.
            case "slide": return New(0.42f).Air(t => 1500 + 1100 * Swell(t, 0, 0.36f), 1.2f, t => 0.7f * Swell(t, 0, 0.36f, 0.45f)).Of(Card, t => t.Hit(0.300f, 1.3f, 0.25f)).Dull(6500).At(-31, 0.15f);
            // A leaf is lifted, goes through the air and lies down.
            case "leaf": return New(0.40f).Air(t => 2700 - 1600 * Swell(t, 0.02f, 0.34f), 1.2f, t => 0.55f * Swell(t, 0, 0.13f, 0.3f) + 0.75f * Swell(t, 0.07f, 0.34f, 0.72f)).Of(Card, t => t.Hit(0.250f, 1.5f, 0.2f)).Dull(7500).At(-31, 0.1f);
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

            case "grab": return New(0.30f).Of(Box(kind), t => t.Hit(0.004f, 1.6f, 1).Hit(0.031f, 1.2f, 0.6f).Rub(0.01f, 0.24f, 420, 0.5f, 0.45f, 0.3f)).Air(700, 0.9f, t => 0.10f * Swell(t, 0.02f, 0.29f)).Dull(8000).At(-28);
            case "open":
                if (kind == "carton") // The tongue rubs its way out, and the flap bends back.
                    return New(0.42f).Of(Card, t => t.Rub(0, 0.15f, 1900, 0.30f, 0.9f, 0.6f).Hit(0.145f, 0.7f, 1.5f).Rub(0.15f, 0.36f, 700, 0.45f, 0.5f, 0.3f)).Air(1500, 0.8f, t => 0.10f * Swell(t, 0.12f, 0.36f, 0.3f)).Dull(9500).At(-24);
                // Its edge springs open, first at one end.
                return New(0.42f).Of(Box(kind), t => t.Hit(0.010f, 0.22f, 1.3f).Hit(0.036f, 0.18f, 1.7f).Bounce(0.042f, 0.4f, 0.5f, 3, 0.016f).Hit(0.335f, 0.8f, 0.5f)).Air(1100, 0.8f, t => 0.05f * Swell(t, 0.03f, 0.3f, 0.3f)).At(-23.5f);
            case "shut":
                if (kind == "carton") return New(0.26f).Of(Card, t => t.Rub(0, 0.10f, 1500, 0.35f, 0.7f, 0.6f).Hit(0.085f, 1.2f, 1.8f).Rub(0.09f, 0.18f, 500, 0.5f, 0.3f)).Dull(8500).At(-26);
                return New(0.28f).Of(Box(kind), t => t.Hit(0.060f, 0.30f, 1.6f).Hit(0.078f, 0.22f, 1.9f).Bounce(0.085f, 0.4f, 0.4f, 2, 0.02f)).At(-24);
            // It lies down on the table: one edge first.
            case "down": return New(0.34f).Of(Wood, t => t.Hit(0.012f, 2.2f, 2.2f).Hit(0.040f, 3.0f, 3.2f)).Of(Box(kind), t => t.Hit(0.012f, 0.9f, 0.8f).Hit(0.040f, 1.1f, 0.9f).Rub(0.04f, 0.12f, 400, 0.6f, 0.3f)).Dull(5000).At(-25, 1.2f);
            case "up": return New(0.24f).Of(Box(kind), t => t.Rub(0, 0.12f, 600, 0.6f, 0.5f).Hit(0.01f, 1.4f, 0.5f)).Of(Wood, t => t.Rub(0, 0.08f, 300, 1.4f, 0.9f).Hit(0.075f, 2.5f, 0.6f)).Dull(4600).At(-29);

            // ---- The game ----

            case "take":
                if (kind == "disc") return New(0.55f).Of(Soft, t => t.Hit(0.030f, 0.28f, 1.6f)).Of(Disc, t => t.Hit(0.031f, 0.35f, 1).Bounce(0.12f, 0.5f, 0.10f, 3, 0.03f)).At(-26);
                return New(0.36f).Of(Card, t => t.Rub(0, 0.26f, 900, 0.5f, 0.5f, 0.45f)).Of(Media(kind), t => t.Rub(0, 0.24f, 500, 0.3f, 0.35f, 0.45f).Bounce(0.225f, 0.35f, 0.7f, 3, 0.018f)).Dull(6500).At(-27);
            case "keep":
                if (kind == "disc") return New(0.45f).Of(Soft, t => t.Hit(0.030f, 0.45f, 1.2f).Hit(0.048f, 0.26f, 1.5f)).Of(Disc, t => t.Hit(0.030f, 0.6f, 0.8f)).At(-26);
                return New(0.34f).Of(Card, t => t.Rub(0, 0.17f, 1000, 0.5f, 0.5f).Hit(0.170f, 1.8f, 2)).Of(Media(kind), t => t.Rub(0, 0.17f, 450, 0.35f, 0.3f).Hit(0.170f, 0.9f, 0.9f)).Dull(5600).At(-27);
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
            case "rub": return New(0.24f).Of(Media(kind), t => t.Rub(0, 0.17f, 1300, 0.25f, 0.6f, 0.62f)).Of(Shell(size), t => t.Rub(0, 0.17f, 700, 0.5f, 0.6f, 0.6f)).Of(Pins, t => t.Rub(0.09f, 0.18f, 1500, 0.10f, 0.22f, 0.7f)).Dull(8000).At(-28 + small);
            // It sits: the contacts take hold, and the shells meet.
            case "seat":
                if (kind == "floppy") // The disk drops, the drive takes hold of it, and its button jumps out.
                    return New(0.34f).Of(Console(size), t => t.Hit(0.010f, 0.6f, 2.2f).Hit(0.052f, 0.7f, 2.8f)).Of(Cart(0.8f), t => t.Hit(0.010f, 0.3f, 0.9f)).Of(Spring, t => t.Hit(0.052f, 0.2f, 0.16f).Bounce(0.066f, 0.2f, 0.06f, 3, 0.02f)).At(-21);
                return New(0.32f).Of(Pins, t => t.Rub(0, 0.022f, 2600, 0.09f, 0.5f)).Of(Console(size), t => t.Hit(0.020f, 0.75f, 2.4f).Hit(0.034f, 1.3f, 1.5f)).Of(Media(kind), t => t.Hit(0.020f, 0.35f, 1.2f).Hit(0.033f, 0.5f, 0.5f)).Of(Spring, t => t.Hit(0.021f, 0.25f, 0.035f)).At(-20.5f + small);
            case "pull": return New(0.34f).Of(Pins, t => t.Rub(0, 0.05f, 2200, 0.09f, 0.5f, 0.7f)).Of(Console(size), t => t.Hit(0.040f, 0.8f, 1.8f).Rub(0.04f, 0.2f, 500, 0.5f, 0.5f, 0.3f)).Of(Media(kind), t => t.Hit(0.041f, 0.3f, 1).Rub(0.04f, 0.20f, 1100, 0.25f, 0.4f, 0.3f)).Of(Spring, t => t.Hit(0.040f, 0.25f, 0.04f)).At(-23.5f + small);
            // An NES holds the cartridge down with a frame on springs, until it catches.
            case "press": return New(0.42f).Of(Spring, t => t.Bounce(0.066f, 0.2f, 0.13f, 4, 0.024f)).Of(Console(size), t => t.Rub(0, 0.05f, 500, 0.7f, 0.5f).Hit(0.062f, 0.6f, 3).Hit(0.079f, 1.1f, 1.6f)).Of(Cart(1), t => t.Hit(0.063f, 0.4f, 0.9f)).At(-20);
            case "loose": return New(0.42f).Of(Console(size), t => t.Hit(0.010f, 0.5f, 1.6f).Hit(0.058f, 0.8f, 2.4f)).Of(Spring, t => t.Hit(0.011f, 0.2f, 0.10f).Bounce(0.058f, 0.2f, 0.14f, 5, 0.030f)).Of(Cart(1), t => t.Bounce(0.059f, 0.4f, 0.8f, 3, 0.03f)).At(-21.5f);
            case "touch": return New(0.24f).Of(Console(size), t => t.Hit(0.010f, 0.9f, 1.6f)).Of(Media(kind), t => t.Hit(0.010f, 0.5f, 0.9f).Bounce(0.024f, 0.5f, 0.3f, 2, 0.02f)).At(-25);

            // ---- Flaps and lids ----

            case "flap": return New(0.30f).Of(Shell(1.2f), t => t.Hit(0.006f, 0.6f, 0.7f).Rub(0.01f, 0.24f, 500, 0.4f, 0.35f)).Dull(6500).At(-29);
            // The catch lets go, and a spring lifts the lid.
            case "lid": return New(0.46f).Of(Shell(size), t => t.Hit(0.005f, 0.35f, 1.2f).Hit(0.034f, 0.3f, 1.9f).Rub(0.05f, 0.40f, 300, 0.5f, 0.3f, 0.35f)).Of(Spring, t => t.Hit(0.035f, 0.2f, 0.09f)).Air(t => 500 + 500 * Swell(t, 0.03f, 0.4f, 0.3f), 1, t => 0.09f * Swell(t, 0.03f, 0.42f, 0.3f)).At(-23);
            // It is all the way up, and swings a little.
            case "stop": return New(0.26f).Of(Shell(size), t => t.Bounce(0.006f, 1.2f, 1.2f, 4, 0.045f)).Of(Console(size), t => t.Hit(0.006f, 1.5f, 1.2f)).Dull(4200).At(-28);
            case "clap": return New(0.32f).Of(Shell(size), t => t.Hit(0.010f, 0.45f, 2).Bounce(0.026f, 0.4f, 0.8f, 3, 0.017f)).Of(Console(size), t => t.Hit(0.010f, 0.9f, 2.6f)).Of(Spring, t => t.Hit(0.027f, 0.2f, 0.04f)).At(-21.5f);

            // ---- Discs ----

            // Three small balls hold it.
            case "hub": return New(0.45f).Of(Shell(size), t => t.Hit(0.008f, 0.30f, 1.3f).Hit(0.021f, 0.24f, 1.8f)).Of(Disc, t => t.Hit(0.008f, 0.5f, 0.6f).Hit(0.021f, 0.3f, 0.9f)).At(-23);
            case "lay": return New(0.35f).Of(Shell(1), t => t.Bounce(0.008f, 0.7f, 1, 4, 0.030f)).Of(Disc, t => t.Bounce(0.008f, 0.6f, 0.7f, 4, 0.030f)).At(-26);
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
                .Of(Static, t => t.Crackle(0.035f, 0.95f, 900, 0.07f, 3.2f, 0.16f)).Air(6200, 0.7f, t => 0.11f * MathF.Exp(-t * 5.5f) * Ease.Soft(t, 0.02f, 0.09f)).Hum(_ => 11800, t => 0.0045f * Ease.Soft(t, 0.05f, 0.3f) * (1 - Ease.Soft(t, 0.5f, 1.45f)), 1).At(-22.5f);
            // It goes over to another signal: a small relay, and a breath of snow that is soon over.
            case "caught": return New(0.55f).Of(Shell(0.8f), t => t.Hit(0.012f, 0.30f, 1.3f).Hit(0.030f, 0.4f, 0.7f)).Air(2600, 0.6f, t => 0.30f * Swell(t, 0.01f, 0.30f, 0.25f)).Air(900, 0.8f, t => 0.12f * Swell(t, 0.02f, 0.40f, 0.3f)).Dull(5200).At(-27);
            // It goes dark: a knock, and the glass gives its charge away.
            case "dark": return New(1.0f).Of(Console(2.2f), t => t.Hit(0.003f, 0.6f, 2.2f).Hit(0.019f, 1.6f, 2.4f)).Hum(t => 150 * MathF.Exp(-t * 7) + 38, t => 0.06f * MathF.Exp(-t * 13), 1, 0.5f, 0.2f).Of(Static, t => t.Crackle(0.02f, 0.75f, 750, 0.07f, 3.0f, 0.14f)).Air(5600, 0.7f, t => 0.10f * MathF.Exp(-t * 8) * Ease.Soft(t, 0, 0.02f)).At(-24);

            // Another console is put on the table.
            case "stand": return New(0.45f).Of(Wood, t => t.Hit(0.010f, 2.0f, 4).Hit(0.044f, 2.4f, 5).Hit(0.071f, 2.2f, 2)).Of(Console(size), t => t.Hit(0.010f, 1.2f, 1.5f).Hit(0.044f, 1.4f, 2).Rub(0.04f, 0.2f, 120, 0.5f, 0.5f, 0.2f)).Dull(4200).At(-26 + small / 2, 0.8f);
            default: throw new ArgumentException($"no sound {name}");
        }
    }
}
