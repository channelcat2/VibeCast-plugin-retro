using System.IO;
using System.Text;

namespace VibeCast.Retro;

/// <summary>
/// The controllers of the Wii, played with a controller of today. Pointing, tilting and swinging all go by the right stick: one of them by itself,
/// and another while the right shoulder button is held. Where the remote points is kept here, since it stays there when the stick is let go.
/// The emulator reads from a file what each button is on the remote and on what is plugged into it.
/// </summary>
internal static class Remote
{
    public const string Id = "wii";
    /// <summary>The settings in which the kind and the use of the right stick travel to where the emulator is started.</summary>
    public const string Kind = "vibecast_remote", Stick = "vibecast_right_stick", Count = "vibecast_remotes";
    public const string Nunchuk = "nunchuk", Upright = "upright", Sideways = "sideways", Classic = "classic", Cube = "gamecube";
    public const string Point = "point", Swing = "swing", Tilt = "tilt";

    public static readonly (string Id, string Name)[] Kinds = [(Nunchuk, "Wii Remote and Nunchuk"), (Upright, "Wii Remote"), (Sideways, "Wii Remote, held sideways"), (Classic, "Classic Controller"), (Cube, "GameCube controller")];
    public static readonly (string Id, string Name)[] Uses = [(Point, "Pointer"), (Swing, "Swing"), (Tilt, "Tilt")];

    // What the games themselves were best played with, by the start of their names. All others get the remote with the Nunchuk.
    private static readonly string[] Cubes = ["Super Smash Bros. Brawl", "Fire Emblem: Radiant Dawn", "Dragon Ball Z: Budokai Tenkaichi"],
        Classics = ["Mario Kart Wii", "Xenoblade", "The Last Story", "Tatsunoko vs. Capcom", "Monster Hunter", "Sonic Colo", "Sonic Unleashed", "Muramasa", "Oboro Muramasa", "Pandora's Tower", "GoldenEye 007", "Mortal Kombat", "Naruto Shippuden: Clash of Ninja", "Naruto: Clash of Ninja", "The King of Fighters", "Metal Slug Anthology", "SNK Arcade Classics", "Super Mario All-Stars", "Pro Evolution Soccer"],
        Across = ["New Super Mario Bros. Wii", "Donkey Kong Country Returns", "Kirby's Epic Yarn", "Kirby's Return to Dream Land", "Kirby's Adventure Wii", "Super Paper Mario", "Metroid: Other M", "Punch-Out!!", "Wario Land: Shake It", "Wario Land: The Shake Dimension", "Excite Truck", "Excitebots", "Sonic and the Secret Rings", "Bit.Trip", "Klonoa", "Mario & Sonic at the Olympic Winter Games"],
        Alone = ["Wii Sports", "Wii Play", "Wii Party", "Mario Party", "WarioWare", "Rhythm Heaven", "Beat the Beat", "Boom Blox", "Big Brain Academy", "Zack & Wiki", "Kororinpa", "Marble Saga", "Super Monkey Ball", "Dragon Quest Swords", "The House of the Dead", "Trauma Team", "Elebits", "Eledees", "Carnival Games", "Mercury Meltdown", "Endless Ocean"],
        Swinging = ["Wii Sports", "The Legend of Zelda: Skyward Sword", "Red Steel 2", "Dragon Quest Swords"],
        Tilting = ["Kororinpa", "Marble Saga", "Super Monkey Ball", "Mercury Meltdown", "Excite Truck", "Excitebots", "Sonic and the Secret Rings"];
    private static bool Is(Game g, string[] names) => names.Any(n => g.Title.StartsWith(n, StringComparison.OrdinalIgnoreCase));

    public static string KindFor(Game g) => Is(g, Cubes) ? Cube : Is(g, Classics) ? Classic : Is(g, Across) ? Sideways : Is(g, Alone) ? Upright : Nunchuk;
    public static string UseFor(Game g) => Is(g, Swinging) ? Swing : Is(g, Tilting) ? Tilt : Point;
    public static string KindOf(Game g, GameSettings s) => Kinds.Any(k => k.Id == s.Port1) ? s.Port1! : KindFor(g);
    public static string UseOf(Game g, GameSettings s) => Uses.Any(u => u.Id == s.Aim) ? s.Aim! : UseFor(g);
    /// <summary>Whether the right stick, or a mouse, can point at the screen at all.</summary>
    public static bool Points(string kind) => kind is Nunchuk or Upright or Sideways;

    /// <summary>The button that gives the right stick its other use.</summary>
    public const Button Other = Button.R;

    /// <summary>The settings for the emulator. A game for one gets only one remote, since the others would be asked to be put away.</summary>
    public static IEnumerable<KeyValuePair<string, string>> Options(Game g, GameSettings s)
    {
        var kind = KindOf(g, s);
        yield return new(Kind, kind);
        yield return new(Stick, UseOf(g, s));
        yield return new(Count, g is { PlayersKnown: true, Players: 1 } ? "1" : "4");
        yield return new("dolphin_wiimote_default_device", kind == Cube ? "gamecube" : "upright");
        // The pointer comes from here. All else about the remote is in the file.
        yield return new("dolphin_ir_mode", "2");
        yield return new("dolphin_save_load_settings", "enabled");
        yield return new("dolphin_hotkey_sideways_toggle", "Disabled");
        yield return new("dolphin_hotkey_upright_toggle", "Disabled");
        yield return new("dolphin_widescreen", "enabled");
        yield return new("dolphin_enable_rumble", "enabled");
    }

    /// <summary>What the console had, as the emulator is told: the GameCube's controller has its letters in other places.</summary>
    public static int Wire(int held, string? kind) => kind == Cube ? GameSystem.Of("gc")!.Wire(held) : GameSystem.Of(Id)!.Wire(held);

    /// <summary>Where a remote points now. The stick moves it, so that it stays where it is when that is let go.</summary>
    /// <param name="at">From -1 to 1, right and down.</param>
    /// <param name="held">The buttons that are held.</param>
    /// <param name="fps">Pictures in a second.</param>
    public static (float X, float Y) Aim((float X, float Y) at, float x, float y, int held, string? kind, string? use, double fps)
    {
        if (kind is null || !Points(kind) || use == Point == ((held & 1 << (int)Other) != 0)) return at;
        // Slowly for what is small, and over the whole screen in less than a second.
        var far = MathF.Min(1, MathF.Sqrt(x * x + y * y));
        var by = 2.6f * MathF.Pow(far, 0.8f) / (float)Math.Clamp(fps, 20, 120);
        return (Math.Clamp(at.X + x * by, -1, 1), Math.Clamp(at.Y + y * by, -1, 1));
    }

    /// <summary>The file for the emulator, with a part for each of the four remotes.</summary>
    public static string Write(string kind, string use)
    {
        var all = new StringBuilder();
        for (var i = 0; i < 4; i++)
        {
            all.Append($"[Wiimote{i + 1}]\nSource = 1\nDevice = Libretro/{i}/Joypad\nExtension/Attach MotionPlus = True\n");
            foreach (var (name, what) in Lines(kind, use, i)) all.Append(name).Append(" = ").Append(what).Append('\n');
        }
        return all.ToString();
    }

    private static IEnumerable<(string, string)> Lines(string kind, string use, int port)
    {
        static string B(Button b) => b switch { Button.Select => "`Select`", Button.Start => "`Start`", _ => $"`{b}`" };
        string A(string axis) => $"`Libretro/{port}/Analog:{axis}`";
        string While(bool held, string what) => (held ? "" : "!") + B(Other) + " & " + what;
        var classic = kind == Classic;
        yield return ("Options/Sideways Wiimote", kind == Sideways ? "True" : "False");
        yield return ("Rumble/Motor", "`Rumble`");
        yield return ("Buttons/Home", B(Button.R3));
        yield return ("Extension", kind switch { Nunchuk => "Nunchuk", Classic => "Classic", _ => "None" });
        if (classic)
        {
            // The letters of this one lie as they do on the Super Nintendo's, which is also how the emulator has them.
            foreach (var b in new[] { Button.A, Button.B, Button.X, Button.Y }) yield return ("Classic/Buttons/" + b, B(b));
            yield return ("Classic/Buttons/ZL", B(Button.L));
            yield return ("Classic/Buttons/ZR", B(Button.R));
            yield return ("Classic/Buttons/-", B(Button.Select));
            yield return ("Classic/Buttons/+", B(Button.Start));
            yield return ("Classic/Buttons/Home", B(Button.R3));
            // How far they are pressed counts, and all the way is the click at the end, as on the GameCube.
            foreach (var (t, a) in new[] { ("L", "Trigger0+"), ("R", "Trigger1+") })
            {
                yield return ("Classic/Triggers/" + t, A(a));
                yield return ($"Classic/Triggers/{t}-Analog", A(a));
            }
            foreach (var d in new[] { "Up", "Down", "Left", "Right" }) yield return ("Classic/D-Pad/" + d, $"`{d}`");
            foreach (var (stick, n) in new[] { ("Left Stick", 0), ("Right Stick", 1) }) foreach (var line in Way("Classic/" + stick, "Up", "Down", n)) yield return line;
            yield break;
        }

        var (one, two, shake) = kind switch
        {
            Sideways => (B(Button.Y), B(Button.B), $"{B(Button.L)} | {B(Button.L2)} | {B(Button.R2)}"),
            Upright => (B(Button.X), B(Button.A), $"{B(Button.Y)} | {B(Button.L2)}"),
            _ => (B(Button.L3), B(Button.A), B(Button.Y)),
        };
        yield return ("Buttons/1", one);
        yield return ("Buttons/2", two);
        yield return ("Buttons/A", kind == Sideways ? B(Button.A) : B(Button.B));
        yield return ("Buttons/B", kind == Sideways ? B(Button.X) : B(Button.R2));
        yield return ("Buttons/-", B(Button.Select));
        yield return ("Buttons/+", B(Button.Start));
        foreach (var axis in "XYZ") yield return ("Shake/" + axis, shake);
        // Without a Nunchuk the left stick is free, and most hands go there first.
        foreach (var (d, axis) in new[] { ("Up", "Y0-"), ("Down", "Y0+"), ("Left", "X0-"), ("Right", "X0+") }) yield return ("D-Pad/" + d, $"`{d}`" + (kind == Nunchuk ? "" : $" | ({A(axis)} > 0.5)"));

        // The one use by itself, the other with the button. When it swings or tilts by itself, it points with the button.
        if (use == Swing) foreach (var (name, what) in Way("Swing", "Up", "Down", 1)) yield return (name, While(false, what));
        else foreach (var (name, what) in Way("Tilt", "Forward", "Backward", 1)) yield return (name, While(use == Point, what));
        if (kind != Nunchuk) yield break;
        yield return ("Nunchuk/Buttons/C", B(Button.L));
        yield return ("Nunchuk/Buttons/Z", B(Button.L2));
        foreach (var axis in "XYZ") yield return ("Nunchuk/Shake/" + axis, B(Button.X));
        foreach (var line in Way("Nunchuk/Stick", "Up", "Down", 0)) yield return line;

        IEnumerable<(string, string)> Way(string group, string up, string down, int stick) =>
            [($"{group}/{up}", A($"Y{stick}-")), ($"{group}/{down}", A($"Y{stick}+")), ($"{group}/Left", A($"X{stick}-")), ($"{group}/Right", A($"X{stick}+"))];
    }

    /// <summary>Two names of the setting for the kind mean the same here, since all of it is in the file. Going from one to the other has that read again.</summary>
    public static void Turn(Dictionary<string, string> options, bool other)
    {
        if (options.TryGetValue(Kind, out var kind)) options["dolphin_wiimote_default_device"] = kind == Cube ? "gamecube" : other ? "motionplus" : "upright";
    }

    /// <summary>Puts it where the emulator looks, for a game with these settings.</summary>
    public static void Place(string saves, IReadOnlyDictionary<string, string> options)
    {
        var file = Path.Combine(saves, "User", "Config", "WiimoteNew.ini");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, Write(options[Kind], options.GetValueOrDefault(Stick, Point)));
    }
}
