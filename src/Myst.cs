using System.IO;
using System.IO.Hashing;
using System.Text;

namespace VibeCast.Retro;

/// <summary>
/// Myst for Windows, which stands among the games for DOS. ScummVM plays it from its files, so it needs neither Windows nor what came with it. It is a
/// folder with everything from the CD, or the same in a .zip, which is unpacked the first time.
/// </summary>
internal static class Myst
{
    public const string Library = "scummvm_libretro.dll", Fact = "MYST";
    private const string Data = "MYST.DAT";
    /// <summary>One for each part of the game. Without any of these it would stop somewhere.</summary>
    private static readonly string[] Parts = ["CHANNEL.DAT", "CREDITS.DAT", "DUNNY.DAT", "INTRO.DAT", "MECHAN.DAT", Data, "SELEN.DAT", "STONE.DAT"];

    /// <summary>The game is known by its file here instead of by a program.</summary>
    public static bool Is(Game g) => g.Console.Id == Dos.Id && g.Programs is [var one] && IsData(one);
    public static bool IsData(string path) => Path.GetFileName(path).Equals(Data, StringComparison.OrdinalIgnoreCase);
    /// <summary>It has to be unpacked before it can start.</summary>
    public static bool IsPacked(Game g) => Is(g) && Packed.Is(g.Path);
    /// <summary>The file it starts with, as <see cref="Unpacked"/> looks for it.</summary>
    public static string Disc(Game g) => Packed.At(g.Path, g.Programs[0].Replace('\\', '/'));

    /// <summary>What these files are when Myst is among them, or null.</summary>
    public static Dos.Found? Look(IReadOnlyList<Dos.Piece> files)
    {
        foreach (var f in files.Where(f => IsData(f.Path)).OrderBy(f => f.Path.Count(c => c == '\\')))
        {
            using (var s = f.Open())
            {
                var head = new byte[4];
                if (s.ReadAtLeast(head, 4, false) < 4 || !head.AsSpan().SequenceEqual("MHWK"u8)) continue;
            }
            // The same game with or without what a shop put around it.
            var folder = Path.GetDirectoryName(f.Path) ?? "";
            var parts = files.Where(p => p.Path.EndsWith(".dat", StringComparison.OrdinalIgnoreCase) && (Path.GetDirectoryName(p.Path) ?? "").Equals(folder, StringComparison.OrdinalIgnoreCase))
                .Select(p => $"{Path.GetFileName(p.Path).ToUpperInvariant()}:{p.Size}").Order(StringComparer.Ordinal);
            return new(Crc32.HashToUInt32(Encoding.UTF8.GetBytes(string.Join('|', parts))), files.Sum(p => p.Size), [f.Path], Fact);
        }
        return null;
    }

    /// <summary>Why it can't be played from there, or null when all is there.</summary>
    /// <param name="rom">Its file on the drive.</param>
    public static string? Missing(string rom)
    {
        var folder = Path.GetDirectoryName(rom)!;
        return Parts.Where(p => !File.Exists(Path.Combine(folder, p))).ToList() is { Count: > 0 } gone
            ? $"This copy of Myst is incomplete. Missing: {string.Join(", ", gone)}. Copy all files from the CD to the game's folder." : null;
    }

    /// <summary>What the emulator writes for itself.</summary>
    public static string Folder(Retro r) => Directory.CreateDirectory(Path.Combine(r.Host.Data, "console", "scummvm")).FullName;

    public static readonly (string? Id, string Name)[] Speeds = [("slow", "Slow"), (null, "Normal"), ("fast", "Fast")];

    public static Dictionary<string, string> Options(GameSettings s)
    {
        var all = new Dictionary<string, string>
        {
            ["scummvm_pointer_device"] = "mouse", ["scummvm_mouse_speed"] = "1.0", ["scummvm_gamepad_cursor_speed"] = s.Speed switch { "slow" => "1.0", "fast" => "2.5", _ => "1.5" }, ["scummvm_gamepad_cursor_acceleration_time"] = "0.3",
            ["scummvm_analog_response"] = "quadratic", ["scummvm_analog_deadzone"] = "10", ["scummvm_mouse_fine_control_speed_reduction"] = "4", ["scummvm_framerate"] = "60 Hz", ["scummvm_samplerate"] = "48000 Hz", ["scummvm_video_hw_acceleration"] = "disabled",
        };
        // The number keys are what the game is told to listen to, besides its own.
        foreach (var (button, does) in new[]
        {
            ("up", "RETROKE_UP"), ("down", "RETROKE_DOWN"), ("left", "RETROKE_LEFT"), ("right", "RETROKE_RIGHT"), ("lu", "RETROKE_UP"), ("ld", "RETROKE_DOWN"), ("ll", "RETROKE_LEFT"), ("lr", "RETROKE_RIGHT"),
            ("b", "RETROKE_LEFT_BUTTON"), ("r", "RETROKE_LEFT_BUTTON"), ("r2", "RETROKE_LEFT_BUTTON"), ("l", "RETROKE_FINE_CONTROL"), ("l2", "RETROKE_FINE_CONTROL"),
            ("a", "RETROK_ESCAPE"), ("y", "RETROK_F9"), ("x", "RETROK_F8"), ("select", "RETROK_F8"), ("start", "RETROK_F5"),
            ("l3", "---"), ("r3", "---"), ("ru", "---"), ("rd", "---"), ("rl", "---"), ("rr", "---"),
        }) all["scummvm_mapper_" + button] = does;
        return all;
    }

    /// <summary>What a button of a remote does. Those that move the pointer are numbers that no key has, the same as for the Mac.</summary>
    public static uint? Of(Nav key) => key == Nav.PageDown ? F5 : Mac.Of(key, new());
    private const uint F5 = 286;

    /// <summary>What the buttons do, for whoever looks for it in the menu.</summary>
    public static IEnumerable<MenuItem> Controls()
    {
        static MenuItem Line(string does, string how) => new(does, () => { }, Then.Stay) { Value = () => how };
        yield return MenuItem.Heading("Controller");
        yield return Line("Move the pointer", "Left stick or D-pad");
        yield return Line("Click, or hold to drag", "Bottom button");
        yield return Line("Move more slowly", "Hold left shoulder button");
        yield return Line("Skip video", "Right button");
        yield return Line("Drop page", "Left button");
        yield return Line("Show map (Masterpiece Edition)", "Top button");
        yield return Line("Myst options", "Start");
        yield return MenuItem.Heading("Remote");
        yield return Line("Move the pointer", "Arrows");
        yield return Line("Click", "OK");
        yield return Line("Drag", "Hold OK, or press Play. Press OK to drop");
        yield return Line("Skip video", "Page up");
        yield return Line("Myst options", "Page down");
    }
}
