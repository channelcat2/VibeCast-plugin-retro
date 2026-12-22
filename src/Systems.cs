using System.Windows.Media;

namespace VibeCast.Retro;

/// <summary>A console or handheld whose games can be played: how its files are told, which emulator runs them and what its controller has.</summary>
internal sealed record GameSystem(string Id, string Name, string Emulator, string Collection, params string[] Endings)
{
    /// <summary>No file of a game is larger.</summary>
    public long Largest { get; init; } = 16 << 20;
    /// <summary>How many can play at most.</summary>
    public int Players { get; init; } = 2;
    /// <summary>It had a screen of its own, and no television.</summary>
    public bool Handheld { get; init; }
    /// <summary>The emulator leaves it to us to write down what a cartridge remembers.</summary>
    public bool Hands { get; init; } = true;
    /// <summary>What is printed on its buttons, by where they lie on a controller of today.</summary>
    public required IReadOnlyDictionary<Button, string> Buttons { get; init; }
    /// <summary>Buttons that the emulator wants in another place than the hand does.</summary>
    public IReadOnlyDictionary<Button, Button> Wires { get; init; } = new Dictionary<Button, Button>();
    public Color Colour { get; init; }

    public string Library => Emulator + "_libretro.dll";
    public bool Has(Button b) => Buttons.ContainsKey(b);

    /// <summary>The held buttons as the emulator wants them. Buttons this console never had do nothing.</summary>
    public int Wire(int held)
    {
        var all = 0;
        for (var i = 0; i < 16; i++)
            if ((held & (1 << i)) != 0 && Has((Button)i)) all |= 1 << (int)Wires.GetValueOrDefault((Button)i, (Button)i);
        return all;
    }

    private static Dictionary<Button, string> Cross(params (Button Button, string Name)[] more)
    {
        var all = new Dictionary<Button, string> { [Button.Up] = "Up", [Button.Down] = "Down", [Button.Left] = "Left", [Button.Right] = "Right" };
        foreach (var (b, n) in more) all[b] = n;
        return all;
    }

    private static readonly Dictionary<Button, string> Two = Cross((Button.B, "B"), (Button.A, "A"), (Button.Start, "Start"), (Button.Select, "Select"));

    public static GameSystem Snes { get; } = new("snes", "Super Nintendo", "bsnes", "Nintendo - Super Nintendo Entertainment System", ".sfc", ".smc", ".fig", ".swc")
    {
        Players = 5, Hands = false, Colour = Look.Rgb(0x7E62C9),
        Buttons = Cross((Button.B, "B"), (Button.A, "A"), (Button.Y, "Y"), (Button.X, "X"), (Button.L, "L"), (Button.R, "R"), (Button.Start, "Start"), (Button.Select, "Select")),
    };

    /// <summary>In the order they came out.</summary>
    public static IReadOnlyList<GameSystem> All { get; } =
    [
        new("nes", "Nintendo (NES)", "mesen", "Nintendo - Nintendo Entertainment System", ".nes", ".unf", ".unif") { Players = 4, Buttons = Two, Colour = Look.Rgb(0xC9423C) },
        new("sms", "Master System", "gearsystem", "Sega - Master System - Mark III", ".sms") { Buttons = Cross((Button.B, "1"), (Button.A, "2"), (Button.Start, "Pause")), Colour = Look.Rgb(0xD0503A) },
        new("genesis", "Genesis", "blastem", "Sega - Mega Drive - Genesis", ".md", ".gen", ".smd", ".bin")
        {
            Buttons = Cross((Button.Y, "A"), (Button.B, "B"), (Button.A, "C"), (Button.L, "X"), (Button.X, "Y"), (Button.R, "Z"), (Button.Start, "Start"), (Button.Select, "Mode")),
            // The emulator has A lowest, B at the right and C on the shoulder. Here the three lie side by side, as on the console's own.
            Wires = new Dictionary<Button, Button> { [Button.Y] = Button.B, [Button.B] = Button.A, [Button.A] = Button.R, [Button.L] = Button.Y, [Button.R] = Button.L }, Colour = Look.Rgb(0x3C6FC4),
        },
        new("gb", "Game Boy", "mgba", "Nintendo - Game Boy", ".gb") { Players = 1, Handheld = true, Buttons = Two, Colour = Look.Rgb(0x7D9440) },
        new("gg", "Game Gear", "gearsystem", "Sega - Game Gear", ".gg") { Players = 1, Handheld = true, Buttons = Cross((Button.B, "1"), (Button.A, "2"), (Button.Start, "Start")), Colour = Look.Rgb(0x4C5A78) },
        Snes,
        new("gbc", "Game Boy Color", "mgba", "Nintendo - Game Boy Color", ".gbc") { Players = 1, Handheld = true, Buttons = Two, Colour = Look.Rgb(0x2FA6A0) },
        new("gba", "Game Boy Advance", "mgba", "Nintendo - Game Boy Advance", ".gba")
        {
            Players = 1, Handheld = true, Largest = 64 << 20, Colour = Look.Rgb(0x5B4FC2),
            Buttons = Cross((Button.B, "B"), (Button.A, "A"), (Button.L, "L"), (Button.R, "R"), (Button.Start, "Start"), (Button.Select, "Select")),
        },
    ];

    public static GameSystem? Of(string id) => All.FirstOrDefault(s => s.Id == id);
    /// <summary>By the ending of a file, or null when it is no game.</summary>
    public static GameSystem? OfFile(string file) { var e = System.IO.Path.GetExtension(file).ToLowerInvariant(); return All.FirstOrDefault(s => s.Endings.Contains(e)); }
    /// <summary>For sentences about the files that are found.</summary>
    public static string Files => string.Join(", ", All.Select(s => $"{s.Name} ({s.Endings[0]})"));
}
