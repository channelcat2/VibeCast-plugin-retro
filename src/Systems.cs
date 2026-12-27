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
    /// <summary>It was made for flat screens with many lines, so its picture is shown plainly at first.</summary>
    public bool Flat { get; init; }
    /// <summary>A computer with a keyboard, a mouse and a monitor.</summary>
    public bool Computer { get; init; }
    /// <summary>The emulator leaves it to us to write down what a cartridge remembers.</summary>
    public bool Hands { get; init; } = true;
    /// <summary>Its controllers have sticks, so that those don't stand for the cross.</summary>
    public bool Sticks { get; init; }
    /// <summary>Its triggers tell how far they are pressed, and the emulator asks for that. The PlayStation 2 is not among them: there the lightest touch already counts as a press.</summary>
    public bool Triggers { get; init; }
    /// <summary>Its games come on discs. The emulator reads the file by itself.</summary>
    public bool Discs { get; init; }
    /// <summary>What it draws is made of surfaces in space, which can be drawn finer than it did.</summary>
    public bool Solid { get; init; }
    /// <summary>Its emulator runs in a program of its own. All that such a console holds is a lot, so it is only written down when the game is paused or left.</summary>
    public bool Apart { get; init; }
    /// <summary>Its emulator can keep a moment and go back to it. Without that there is only what the games save by themselves.</summary>
    public bool Moments { get; init; } = true;
    /// <summary>How many seconds it may take until a game is there. Some translate all of a game into the language of this computer first.</summary>
    public int Patience { get; init; } = 60;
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
        // Its games are folders or .zip files, see Dos. The buttons are what the emulator makes of them in a game that it doesn't know.
        new("dos", "DOS PC", "dosbox_pure", "DOS", ".dosz")
        {
            Sticks = true, Hands = false, Computer = true, Largest = 4L << 30, Colour = Look.Rgb(0xB8AE94),
            Buttons = Cross((Button.B, "Ctrl"), (Button.A, "Alt"), (Button.Y, "Shift"), (Button.X, "Space"), (Button.L, "1"), (Button.R, "2"), (Button.L2, "Right click"), (Button.R2, "Click"), (Button.L3, "Keys"), (Button.R3, "F2"), (Button.Start, "Enter"), (Button.Select, "Esc")),
        },
        // Its games are .zip files with names that the emulator knows, see Arcade. The ending is only for those that are looked at without a file.
        new(Arcade.Id, "Arcade", "mame", "MAME", ".mame")
        {
            Players = 4, Sticks = true, Hands = false, Apart = true, Largest = 1L << 30, Patience = 90, Colour = Look.Rgb(0xE0457B),
            Buttons = Cross((Button.B, "1"), (Button.A, "2"), (Button.Y, "3"), (Button.X, "4"), (Button.L, "5"), (Button.R, "6"), (Button.L2, "Brake"), (Button.R2, "Gas"), (Button.Start, "Start"), (Button.Select, "Coin")),
        },
        new("nes", "Nintendo (NES)", "mesen", "Nintendo - Nintendo Entertainment System", ".nes", ".unf", ".unif") { Players = 4, Buttons = Two, Colour = Look.Rgb(0xC9423C) },
        // One of two emulators runs it, see Mac. The keys are pressed by the emulator itself. Nobody collected its boxes, so those of the same games for DOS are shown.
        new(Mac.Id, "Macintosh", "minivmac_ii", "DOS", ".dsk", ".img", ".image", ".dc42", ".hfv", ".hda", ".toast", ".cdr")
        {
            Players = 1, Sticks = true, Discs = true, Hands = false, Computer = true, Apart = true, Largest = 2L << 30, Colour = Look.Rgb(0xD9D2BE),
            Buttons = Cross((Button.B, "Click"), (Button.A, "Space"), (Button.Y, "Hold"), (Button.X, "Tab"), (Button.L, "Shift"), (Button.R, "Option"), (Button.L2, "⌘"), (Button.R2, "Click"), (Button.Start, "Return"), (Button.Select, "Esc")),
        },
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
        new("psx", "PlayStation", "pcsx_rearmed", "Sony - PlayStation", ".cue", ".chd", ".pbp", ".m3u")
        {
            Players = 5, Sticks = true, Discs = true, Solid = true, Largest = 2L << 30, Colour = Look.Rgb(0x8A93A6),
            Buttons = Cross((Button.B, "✕"), (Button.A, "○"), (Button.Y, "□"), (Button.X, "△"), (Button.L, "L1"), (Button.R, "R1"), (Button.L2, "L2"), (Button.R2, "R2"), (Button.L3, "L3"), (Button.R3, "R3"), (Button.Start, "Start"), (Button.Select, "Select")),
        },
        new("n64", "Nintendo 64", "mupen64plus_next", "Nintendo - Nintendo 64", ".z64", ".n64", ".v64")
        {
            Players = 4, Sticks = true, Solid = true, Largest = 128 << 20, Colour = Look.Rgb(0x3F8F5B),
            Buttons = Cross((Button.B, "A"), (Button.Y, "B"), (Button.A, "C▼"), (Button.X, "C▲"), (Button.L2, "Z"), (Button.L, "L"), (Button.R, "R"), (Button.L3, "C◀"), (Button.R3, "C▶"), (Button.Start, "Start")),
            // The right stick is all four of the yellow buttons as well. The emulator has two of them on the shoulders, whose own work is elsewhere.
            Wires = new Dictionary<Button, Button> { [Button.L] = Button.Select, [Button.R] = Button.R2, [Button.L3] = Button.L, [Button.R3] = Button.R },
        },
        // The emulator has a free starting program of its own. A disc is packed, or it is a few files that a .gdi lists.
        new("dc", "Dreamcast", "flycast", "Sega - Dreamcast", ".gdi", ".chd", ".cdi", ".cue", ".m3u")
        {
            Players = 4, Sticks = true, Triggers = true, Discs = true, Solid = true, Hands = false, Apart = true, Largest = 2L << 30, Colour = Look.Rgb(0xD9702E),
            Buttons = Cross((Button.B, "A"), (Button.A, "B"), (Button.Y, "X"), (Button.X, "Y"), (Button.L2, "L"), (Button.R2, "R"), (Button.Start, "Start")),
        },
        new("ps2", "PlayStation 2", "pcsx2", "Sony - PlayStation 2", ".iso", ".cso", ".zso", ".elf", ".chd", ".cue", ".m3u")
        {
            Players = 5, Sticks = true, Discs = true, Solid = true, Hands = false, Apart = true, Largest = 9L << 30, Colour = Look.Rgb(0x2F4FA8),
            Buttons = Cross((Button.B, "✕"), (Button.A, "○"), (Button.Y, "□"), (Button.X, "△"), (Button.L, "L1"), (Button.R, "R1"), (Button.L2, "L2"), (Button.R2, "R2"), (Button.L3, "L3"), (Button.R3, "R3"), (Button.Start, "Start"), (Button.Select, "Select")),
        },
        new("xbox", "Xbox", "xemu", "Microsoft - Xbox", ".iso", ".xiso")
        {
            Players = 4, Sticks = true, Triggers = true, Discs = true, Solid = true, Hands = false, Apart = true, Largest = 9L << 30, Colour = Look.Rgb(0x5FA024),
            Buttons = Cross((Button.B, "A"), (Button.A, "B"), (Button.Y, "X"), (Button.X, "Y"), (Button.L, "White"), (Button.R, "Black"), (Button.L2, "L"), (Button.R2, "R"), (Button.L3, "L3"), (Button.R3, "R3"), (Button.Start, "Start"), (Button.Select, "Back")),
        },
        new("ps3", "PlayStation 3", "rpcs3", "Sony - PlayStation 3", ".iso", ".sfb", ".sfo")
        {
            Players = 5, Sticks = true, Discs = true, Solid = true, Hands = false, Apart = true, Moments = false, Flat = true, Patience = 3600, Largest = 60L << 30, Colour = Look.Rgb(0x3A3F4B),
            Buttons = Cross((Button.B, "✕"), (Button.A, "○"), (Button.Y, "□"), (Button.X, "△"), (Button.L, "L1"), (Button.R, "R1"), (Button.L2, "L2"), (Button.R2, "R2"), (Button.L3, "L3"), (Button.R3, "R3"), (Button.Start, "Start"), (Button.Select, "Select")),
        },
        // The emulator needs nothing of the console. A download from its shop is a file without an ending, see DiscFile.Ending.
        new("x360", "Xbox 360", "xenia_edge", "Microsoft - Xbox 360", ".iso", ".xex", ".zar", DiscFile.Download, ".m3u")
        {
            Players = 4, Sticks = true, Discs = true, Solid = true, Hands = false, Apart = true, Moments = false, Flat = true, Patience = 300, Largest = 10L << 30, Colour = Look.Rgb(0x8DB83A),
            Buttons = Cross((Button.B, "A"), (Button.A, "B"), (Button.Y, "X"), (Button.X, "Y"), (Button.L, "LB"), (Button.R, "RB"), (Button.L2, "LT"), (Button.R2, "RT"), (Button.L3, "L3"), (Button.R3, "R3"), (Button.Start, "Start"), (Button.Select, "Back")),
        },
        // What is on its discs is told by the files, see WiiU. Buttons are where they lie on the controller of the console, which the emulator goes by as well.
        new(WiiU.Id, "Wii U", "cemu", "Nintendo - Wii U", ".wua", ".wux", ".wud", ".rpx", ".wuhb", ".tmd")
        {
            Players = 4, Sticks = true, Discs = true, Solid = true, Hands = false, Apart = true, Moments = false, Flat = true, Patience = 300, Largest = 60L << 30, Colour = Look.Rgb(0x1B9CC4),
            Buttons = Cross((Button.B, "B"), (Button.A, "A"), (Button.Y, "Y"), (Button.X, "X"), (Button.L, "L"), (Button.R, "R"), (Button.L2, "ZL"), (Button.R2, "ZR"), (Button.L3, "L3"), (Button.R3, "R3"), (Button.Start, "+"), (Button.Select, "−")),
        },
        new("gc", "GameCube", "dolphin", "Nintendo - GameCube", ".rvz", ".iso", ".gcm", ".ciso", ".gcz", ".dol", ".m3u")
        {
            Players = 4, Sticks = true, Triggers = true, Discs = true, Solid = true, Hands = false, Apart = true, Largest = 2L << 30, Colour = Look.Rgb(0x6A5ACD),
            Buttons = Cross((Button.B, "A"), (Button.Y, "B"), (Button.A, "X"), (Button.X, "Y"), (Button.L2, "L"), (Button.R2, "R"), (Button.R, "Z"), (Button.Start, "Start")),
            // A is the large one that the thumb lies on, with B at its left, X at its right and Y above. The emulator goes by the letters.
            Wires = new Dictionary<Button, Button> { [Button.B] = Button.A, [Button.Y] = Button.B, [Button.A] = Button.X, [Button.X] = Button.Y },
        },
        new(Remote.Id, "Wii", "dolphin", "Nintendo - Wii", ".wbfs", ".rvz", ".iso", ".wia", ".wad", ".ciso", ".gcz", ".dol", ".m3u")
        {
            Players = 4, Sticks = true, Triggers = true, Discs = true, Solid = true, Hands = false, Apart = true, Largest = 9L << 30, Colour = Look.Rgb(0x35B4DC),
            // Of the remote with the Nunchuk. What they are on the others is in Remote.
            Buttons = Cross((Button.B, "A"), (Button.R2, "B"), (Button.L2, "Z"), (Button.L, "C"), (Button.Y, "Shake"), (Button.X, "Shake Nunchuk"), (Button.A, "2"), (Button.L3, "1"), (Button.R, "Tilt"), (Button.R3, "Home"), (Button.Start, "+"), (Button.Select, "−")),
        },
    ];

    public static GameSystem? Of(string id) => All.FirstOrDefault(s => s.Id == id);
    /// <summary>By the ending of a file, or null when it is no game. Several consoles have discs with the same ending, and only what is in them tells which one it is.</summary>
    public static GameSystem? OfFile(string file) { var e = DiscFile.Ending(file); return All.FirstOrDefault(s => s.Endings.Contains(e)); }
    /// <summary>How large a file with this ending can be, or -1 when it is no game.</summary>
    public static long Room(string file) { var e = DiscFile.Ending(file); return All.Where(s => s.Endings.Contains(e)).Select(s => s.Largest).DefaultIfEmpty(-1).Max(); }
    /// <summary>For sentences about the files that are found.</summary>
    public static string Files => string.Join(", ", All.Select(s => $"{s.Name} ({(s.Id == Dos.Id ? "a folder, .zip or .iso" : s.Id == Arcade.Id ? ".zip" : s.Endings[0])})"));
}
