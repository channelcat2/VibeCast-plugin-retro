using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace VibeCast.Retro;

/// <summary>
/// What is special about the Wii U: the many kinds of files its games come in, the keys that copies of whole discs are locked with, and the second
/// screen in its controller. Cemu runs them. Nothing here unlocks anything: a key only comes from a file that the person has.
/// </summary>
internal static partial class WiiU
{
    public const string Id = "wiiu";

    // ---- Which game a file is ----

    /// <summary>The console and the four letters of the game, or its long number where only that can be read. Null when it is none, or only an update or an addition to one.</summary>
    public static (string System, string? Serial)? Look(string path)
    {
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".wud" or ".wux" or ".iso": return Disc(path);
            case ".wua": return Archive(path);
            case ".tmd": return Path.GetFileName(path).Equals("title.tmd", StringComparison.OrdinalIgnoreCase) ? Bought(path) : null;
            case ".rpx": return Begins(path, [0x7F, 0x45, 0x4C, 0x46, 1, 2, 1, 0xCA, 0xFE]) ? (Id, Root(path) is { } root ? Letters(root) : null) : null;
            case ".wuhb": return Begins(path, "WUHB"u8) ? (Id, null) : null;
        }
        return null;
    }

    private static byte[] Head(Stream f, long at, int count)
    {
        if (at < 0 || at + count > f.Length) return [];
        var b = new byte[count];
        f.Position = at;
        f.ReadExactly(b);
        return b;
    }
    private static bool Begins(string path, ReadOnlySpan<byte> with) { using var f = DiscFile.Open(path); return Head(f, 0, with.Length).AsSpan().SequenceEqual(with); }

    /// <summary>A copy of a whole disc begins with its number, such as WUP-P-ARDE, which is not locked. In a .wux, equal pieces are there only once, and a list says where each is.</summary>
    private static (string, string?)? Disc(string path)
    {
        using var f = DiscFile.Open(path);
        var head = Head(f, 0, 32);
        if (head.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x57, 0x55, 0x58, 0x30, 0x2E, 0xD0, 0x99, 0x10]))
        {
            var (piece, whole) = (BitConverter.ToUInt32(head, 8), BitConverter.ToInt64(head, 16));
            if (piece is < 0x100 or >= 0x10000000 || whole <= 0 || Head(f, 32, 4) is not { Length: 4 } first) return null;
            var after = 32 + (whole + piece - 1) / piece * 4;
            head = Head(f, (after + piece - 1) / piece * piece + BitConverter.ToUInt32(first) * (long)piece, 32);
        }
        // Another kind of disc in an .iso could begin with anything, so the second sign has to be there as well.
        else if (!Head(f, 0x10000, 4).AsSpan().SequenceEqual((ReadOnlySpan<byte>)[0xCC, 0x54, 0x9E, 0xB9])) return null;
        return head.AsSpan().StartsWith("WUP-"u8) ? (Id, Product(Encoding.ASCII.GetString(head))) : null;
    }

    private static string? Product(string text) => Number().Match(text) is { Success: true } m ? m.Groups[1].Value : null;
    [GeneratedRegex(@"WUP-[A-Z]-([A-Z0-9]{4})")] private static partial Regex Number();

    /// <summary>An archive of Cemu: a folder for each title in it, whose name is its long number. The list of them is at the end, and not packed.</summary>
    private static (string, string?)? Archive(string path)
    {
        using var f = DiscFile.Open(path);
        var foot = Head(f, f.Length - 144, 144);
        if (foot.Length == 0 || BinaryPrimitives.ReadUInt32BigEndian(foot.AsSpan(140)) != 0x169F52D6) return null;
        long At(int part) => BinaryPrimitives.ReadInt64BigEndian(foot.AsSpan(part * 16));
        long Long(int part) => BinaryPrimitives.ReadInt64BigEndian(foot.AsSpan(part * 16 + 8));
        if (Long(2) is not (> 0 and < 64 << 20) || Long(3) is not (>= 16 and < 64 << 20)) return null;
        var (names, tree) = (Head(f, At(2), (int)Long(2)), Head(f, At(3), (int)Long(3)));
        if (names.Length == 0 || tree.Length == 0) return null;
        uint Number(int entry, int field) => BinaryPrimitives.ReadUInt32BigEndian(tree.AsSpan(entry * 16 + field * 4));
        var (from, count) = (Number(0, 1), Number(0, 2));
        for (var i = from; i < from + (long)count && (i + 1) * 16L <= tree.Length; i++)
        {
            var name = (int)(Number((int)i, 0) & 0x7FFFFFFF);
            if (Number((int)i, 0) >> 31 != 0 || name >= names.Length) continue;
            // One byte says how long it is, or two when it is longer than 127.
            var (length, start) = names[name] < 0x80 ? (names[name], name + 1) : name + 1 < names.Length ? (names[name] & 0x7F | names[name + 1] << 7, name + 2) : (0, name);
            if (start + length > names.Length) continue;
            if (Folder().Match(Encoding.ASCII.GetString(names, start, length)) is { Success: true } m && IsGame(Convert.ToUInt64(m.Groups[1].Value, 16))) return (Id, m.Groups[1].Value.ToUpperInvariant());
        }
        return null;
    }
    [GeneratedRegex(@"^([0-9a-fA-F]{16})_v\d+$")] private static partial Regex Folder();

    /// <summary>What was bought in the shop is a folder of locked files, with one that says what they are.</summary>
    private static (string, string?)? Bought(string path)
    {
        using var f = DiscFile.Open(path);
        return Head(f, 0x18C, 8) is { Length: 8 } id && BinaryPrimitives.ReadUInt64BigEndian(id) is var title && IsGame(title) ? (Id, title.ToString("X16")) : null;
    }

    /// <summary>The first half of the number says what it is: a game, one to try out, and not an update (0005000E) or something to add (0005000C).</summary>
    private static bool IsGame(ulong title) => title >> 32 is 0x00050000 or 0x00050002;

    // ---- Games that are folders ----

    /// <summary>The folder of a game whose program is <c>code\name.rpx</c>, or null for a program on its own.</summary>
    public static string? Root(string program) => Path.GetDirectoryName(program) is { } code && Path.GetFileName(code).Equals("code", StringComparison.OrdinalIgnoreCase)
        && Path.GetDirectoryName(code) is { } root && Directory.Exists(Path.Combine(root, "content")) && Directory.Exists(Path.Combine(root, "meta")) ? root : null;

    /// <summary>One file stands for all of a folder, and stays where it is.</summary>
    public static bool IsFolder(string path) => Path.GetExtension(path).ToLowerInvariant() is ".tmd" || Path.GetExtension(path).Equals(".rpx", StringComparison.OrdinalIgnoreCase) && Root(path) is not null;

    /// <summary>What such a game is called, or null when it is no folder.</summary>
    public static string? Called(string path) => (Path.GetExtension(path).ToLowerInvariant() is ".tmd" ? Path.GetDirectoryName(path) : Path.GetExtension(path).Equals(".rpx", StringComparison.OrdinalIgnoreCase) ? Root(path) : null) is { } folder
        ? Meta(folder, "longname_en") ?? (Path.GetFileName(folder) is { Length: > 0 } name ? name : "Wii U") : null;

    private static string? Letters(string root) => Meta(root, "product_code") is { } code ? Product(code) : null;

    private static string? Meta(string root, string what)
    {
        var file = Path.Combine(root, "meta", "meta.xml");
        if (new FileInfo(file) is not { Exists: true, Length: < 1 << 20 }) return null;
        try { return System.Xml.Linq.XDocument.Load(file).Root?.Element(what)?.Value is { } value && Regex.Replace(value, @"\s+", " ").Trim() is { Length: > 0 } text ? text : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Xml.XmlException) { return null; }
    }

    /// <summary>The files of games that are folders, without the one that stands for each: programs and pictures in there are no games of their own.</summary>
    public static HashSet<string> Inner(IReadOnlyCollection<FileInfo> files)
    {
        var stands = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files)
            if (f.Name.Equals("title.tmd", StringComparison.OrdinalIgnoreCase)) stands.TryAdd(f.DirectoryName!, f.FullName);
            else if (f.Extension.Equals(".rpx", StringComparison.OrdinalIgnoreCase) && Root(f.FullName) is { } root) stands.TryAdd(root, f.FullName);
        var inner = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (stands.Count == 0) return inner;
        foreach (var f in files)
            for (var at = f.DirectoryName; at is not null; at = Path.GetDirectoryName(at))
                if (stands.TryGetValue(at, out var one)) { if (!one.Equals(f.FullName, StringComparison.OrdinalIgnoreCase)) inner.Add(f.FullName); break; }
        return inner;
    }

    // ---- Keys ----

    /// <summary>Whether a file is a list of keys as Cemu reads it: one in each line, 32 signs long.</summary>
    public static bool IsKeys(FileInfo file)
    {
        if (!file.Name.Equals("keys.txt", StringComparison.OrdinalIgnoreCase) || file.Length is 0 or > 1 << 20) return false;
        try { return File.ReadLines(file.FullName).Any(l => Line().IsMatch(l)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
    [GeneratedRegex(@"^\s*[0-9a-fA-F]{32}\s*([#;].*)?$")] private static partial Regex Line();

    /// <summary>What to say when a copy of a disc is locked and there is no key at all, or null. Whether one of them fits, only the emulator can tell.</summary>
    public static string? Missing(Retro r, Game g)
    {
        if (g.Console.Id != Id || Path.GetExtension(g.Path).ToLowerInvariant() is not (".wud" or ".wux" or ".iso") || File.Exists(Path.ChangeExtension(g.Path, ".key")) || r.Library.Programs.ContainsKey(Id)) return null;
        if (r.Settings.Folder is { } games && Directory.Exists(games) && new DirectoryInfo(games).EnumerateFiles("keys.txt", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 6, IgnoreInaccessible = true }).FirstOrDefault(IsKeys) is { } now)
        {
            r.Library.Programs[Id] = [now.FullName];
            return null;
        }
        return "This disc image is encrypted, and its key is missing. " + Where;
    }
    public const string Where = "Copy a keys.txt file with the key of your disc to your games folder, or a .key file with the same name next to the game. Then start the game again.";

    /// <summary>Brings the keys to where the emulator looks. Several lists become one.</summary>
    public static void Bring(Retro r, string root)
    {
        if (r.Library.Programs.GetValueOrDefault(Id) is not { Count: > 0 } lists) return;
        var to = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Cemu")).FullName, "keys.txt");
        try { File.WriteAllLines(to, lists.Where(File.Exists).SelectMany(File.ReadLines).Where(l => Line().IsMatch(l)).Distinct()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { r.Host.Log($"The keys of the Wii U can't be copied: {e.Message}"); }
    }

    // ---- The two screens ----

    /// <summary>How the screen of the television and that of the GamePad are shown, by the names of the emulator.</summary>
    public static readonly (string? Id, string Name)[] Screens =
    [
        (null, "TV"), ("GamePad Screen", "GamePad"), ("Picture in Picture", "TV with GamePad in the corner"), ("Side by Side", "Side by side"), ("Top Bottom", "GamePad below the TV"),
    ];

    /// <summary>How many times finer than the console it draws, which mostly did 1280 by 720.</summary>
    public static int Finer(GameSettings s) => Math.Clamp(s.Sharper ?? 2, 1, 3);

    /// <param name="players">How many controllers there are. The first is the GamePad, and each other a Pro Controller.</param>
    public static Dictionary<string, string> Options(GameSettings s, int players) => new()
    {
        // One at a time is enough: which one it is changes while the game runs.
        ["cemu_number_of_screen_layouts"] = "1", ["cemu_screen_layout1"] = s.Screens ?? "Default Screen", ["cemu_next_screen_layout_button"] = "Disabled",
        ["cemu_internal_resolution"] = Finer(s) switch { 1 => "native", 2 => "2x", _ => "3x" },
        ["cemu_gpu_api"] = "OpenGL", ["cemu_async_shader_compile"] = "enabled", ["cemu_console_language"] = "English",
        [Pads] = Math.Clamp(players, 1, 4).ToString(),
    };
    /// <summary>For our own side of the emulator, see <see cref="Apart"/>.</summary>
    public const string Pads = "vibecast_pads";

    /// <summary>Which picture a press of the button brings: the GamePad's, or back to the one before.</summary>
    public static string? Swapped(string? now, string? before) => now == "GamePad Screen" ? before == "GamePad Screen" ? null : before : "GamePad Screen";
}

/// <summary>
/// The touch screen of the GamePad for whoever has a controller of today. Back and the right stick pressed in change between the two screens. While
/// that of the GamePad is seen, the right stick pressed in turns a pointer on and off: the same stick moves it, and A touches.
/// </summary>
internal sealed class GamePadTouch
{
    private const int In = 1 << (int)Button.R3, Back = 1 << (int)Button.Select, Press = 1 << (int)Button.A;
    private bool _in, _taken;
    private string? _screens;

    public bool Pointing { get; private set; }
    public (float X, float Y) At { get; private set; } = (0.5f, 0.5f);

    /// <summary>Takes out of what is held what is not for the game. True when the other screen is wanted.</summary>
    /// <param name="screens">What is shown now, one of <see cref="WiiU.Screens"/>.</param>
    /// <param name="mouse">How far the mouse has moved, and whether its button is down.</param>
    public (bool Swap, bool Down) Look(ref int held, ref (float X, float Y, float OtherX, float OtherY) sticks, string? screens, (int X, int Y, bool Left) mouse)
    {
        // The pointer begins in the middle of the picture it is for.
        if (screens != _screens)
        {
            _screens = screens;
            At = screens switch { "Picture in Picture" => (0.89f, 0.89f), "Side by Side" => (0.9f, 0.9f), "Top Bottom" => (0.5f, 0.85f), _ => (0.5f, 0.5f) };
            if (screens is null) Pointing = false;
        }
        var (now, swap) = ((held & In) != 0, false);
        if (now && !_in)
        {
            swap = (held & Back) != 0;
            _taken = swap || screens is not null;
            if (!swap && screens is not null) Pointing = !Pointing;
        }
        _in = now;
        if (_taken) held &= ~(In | (now ? Back : 0));
        if (!now) _taken = false;
        if (screens is null) return (swap, false);
        var down = mouse.Left;
        var (x, y) = (mouse.X / 1400f, mouse.Y / 790f);
        if (Pointing)
        {
            (x, y) = (x + sticks.OtherX * 0.014f, y + sticks.OtherY * 0.025f);
            sticks = sticks with { OtherX = 0, OtherY = 0 };
            down |= (held & Press) != 0;
            held &= ~Press;
        }
        At = (Math.Clamp(At.X + x, 0, 1), Math.Clamp(At.Y + y, 0, 1));
        return (swap, down);
    }
}
