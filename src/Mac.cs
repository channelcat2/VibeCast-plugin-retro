using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace VibeCast.Retro;

/// <summary>
/// Games for the first Macintosh computers, on images of their disks. Such a computer starts from a disk with its system. When a game has none, one
/// from the folder with the games goes in first. What the computer itself starts with, its ROM, comes from whoever has one, see <see cref="ConsoleFiles"/>.
/// </summary>
internal static partial class Mac
{
    public const string Id = "mac";
    /// <summary>What the ROMs of the two are called in <see cref="Library.Programs"/>.</summary>
    public const string Plus = "mac", Second = "mac ii";
    private const string PlusCore = "minivmac_plus_libretro.dll", SecondCore = "minivmac_ii_libretro.dll";
    public static bool IsCore(string library) => Path.GetFileName(library).StartsWith("minivmac_", StringComparison.Ordinal);

    /// <summary>What is on a disk.</summary>
    /// <param name="Starts">It has a system that the Mac can start with.</param>
    /// <param name="First">It is written in the way of the very first ones, before there were folders.</param>
    internal sealed record Volume(string Name, bool Starts, bool First, long Size);

    /// <summary>The disk in a file, which can be a copy of nothing but the disk, one made with Disk Copy, or one of a whole hard disk or CD. Null when it is none of a Mac.</summary>
    public static Volume? Look(Stream f)
    {
        f = Flat(f);
        if (Place(f) is not var (from, length) || Part(f, from) is not { } boot || Part(f, from + 1024) is not { } about) return null;
        var first = about[0] == 0xD2 && about[1] == 0xD7;
        if (!first && !(about[0] == 'B' && about[1] == 'D') || about[36] is 0 or > 27) return null;
        // The later kind of disk, which none of these can read, says so in here.
        if (!first && about.AsSpan(0x7C).StartsWith("H+"u8)) return null;
        // The number of the folder with the system, where disks have folders.
        var starts = boot[0] == 'L' && boot[1] == 'K' && (first || BinaryPrimitives.ReadUInt32BigEndian(about.AsSpan(0x5C)) != 0);
        return new(Encoding.Latin1.GetString(about, 37, about[36]), starts, first, length);
    }
    /// <summary>A copy of a CD as it is read has 2352 bytes for each 2048. This leaves out the others.</summary>
    internal static Stream Flat(Stream f)
    {
        if (f is Sectors || f.Length < 2352 || Part(f, 0) is not { } head || !head.AsSpan().StartsWith((ReadOnlySpan<byte>)[0, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 0])) return f;
        return head[15] switch { 1 => new Sectors(f, 16), 2 => new Sectors(f, 24), _ => f };
    }
    private sealed class Sectors(Stream from, int before) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => from.Length / 2352 * 2048;
        public override long Position { get; set; }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = (int)Math.Min(Math.Min(count, 2048 - Position % 2048), Length - Position);
            if (n <= 0) return 0;
            from.Position = Position / 2048 * 2352 + before + Position % 2048;
            n = from.Read(buffer, offset, n);
            Position += n;
            return n;
        }
        public override long Seek(long offset, SeekOrigin origin) => Position = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => Position + offset, _ => Length + offset };
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool all) { if (all) from.Dispose(); }
    }
    /// <summary>The disk that a list of the tracks of a CD is about, or the file itself.</summary>
    public static string Track(string path) => path.EndsWith(".cue", StringComparison.OrdinalIgnoreCase) ? DiscFile.Tracks(path).FirstOrDefault(t => File.Exists(t) && Look(t) is not null)
        ?? Directory.EnumerateFiles(Path.GetDirectoryName(path)!).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".img" or ".bin" or ".iso").OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault(f => Look(f) is not null) ?? path : path;
    /// <summary>Where the disk itself begins in a file.</summary>
    internal static long? Begin(Stream f) => Place(f)?.From;
    private static (long From, long Length)? Place(Stream f)
    {
        if (f.Length < 2048) return null;
        var head = Part(f, 0)!;
        if (head[0x52] == 1 && head[0x53] == 0 && head[0] < 64 && BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(0x40)) is >= 2048 and var data && data % 512 == 0 && 84L + data + BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(0x44)) <= f.Length) return (84, data);
        for (int i = 1, count = 1; i <= count && i < 64 && Part(f, i * 512L) is { } part && part.AsSpan().StartsWith("PM\0\0"u8); i++)
        {
            count = (int)Math.Min(64, BinaryPrimitives.ReadUInt32BigEndian(part.AsSpan(4)));
            if (part.AsSpan(48).StartsWith("Apple_HFS\0"u8)) return (BinaryPrimitives.ReadUInt32BigEndian(part.AsSpan(8)) * 512L, BinaryPrimitives.ReadUInt32BigEndian(part.AsSpan(12)) * 512L);
        }
        return (0, f.Length);
    }
    private static byte[]? Part(Stream f, long at) { var b = new byte[512]; if (at < 0 || at + 512 > f.Length) return null; f.Position = at; return f.ReadAtLeast(b, 512, false) == 512 ? b : null; }
    public static Volume? Look(string path)
    {
        try { using var f = DiscFile.Open(path); return Look(f); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
    /// <summary>The disks that are only on the server, looked at once.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Path, string Id), Volume?> Afar = new();
    private static Volume? LookAfar(Game g, string path)
    {
        try { return Afar.GetOrAdd((path, g.Id), _ => { if (Packed.Inside(path) is not null) return Packed.Volume(path); using var f = DiscFile.Open(path); return Look(f); }); }
        catch (Exception e) when (Shared.IsTrouble(e) || e is InvalidDataException) { return null; }
    }

    /// <summary>Copies of disks are called in many ways, often with the version and the number of the disk.</summary>
    public static Fact? Known(Facts facts, string name)
    {
        name = Game.Split(DiscFile.Part(name).Name.Replace('_', ' ')).Title.Trim();
        return facts.Like(name) ?? (Version().Replace(name, "") is { Length: > 1 } bare && bare != name ? facts.Like(bare) : null);
    }
    [GeneratedRegex(@"[\s-]+(v ?\d+(\.\d+)*|\d+\.\d+(\.\d+)*)[a-z]?$", RegexOptions.IgnoreCase)] private static partial Regex Version();

    // ---- ROMs ----

    /// <summary>Which of the two a file is the ROM of. Each begins with a sum of all that is in it.</summary>
    public static string? Rom(FileInfo file)
    {
        if (file.Length is not (128 << 10 or 256 << 10)) return null;
        try
        {
            using var f = file.OpenRead();
            var head = new byte[4];
            f.ReadExactly(head);
            return (file.Length >> 10, BinaryPrimitives.ReadUInt32BigEndian(head)) switch
            {
                (128, 0x4D1EEEE1 or 0x4D1EEAE1 or 0x4D1F8172) => Plus,
                (256, 0x9779D2C4 or 0x97221136) => Second,
                _ => null,
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static string Folder(string data) => Path.Combine(data, "console", "mac");
    private static string RomFile(string data, bool second) => Path.Combine(Folder(data), second ? "macii.rom" : "macplus.rom");
    /// <summary>Copies the ROMs that were found to where the emulator takes them from.</summary>
    public static string Bring(Retro r)
    {
        Directory.CreateDirectory(Folder(r.Host.Data));
        foreach (var second in (ReadOnlySpan<bool>)[false, true])
            if (RomFile(r.Host.Data, second) is var to && !File.Exists(to) && r.Library.Programs.GetValueOrDefault(second ? Second : Plus)?.FirstOrDefault(File.Exists) is { } from)
                try { File.Copy(from, to + ".new", true); File.Move(to + ".new", to); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { r.Host.Log($"{Path.GetFileName(from)} can't be copied: {e.Message}"); }
        return Folder(r.Host.Data);
    }
    public static bool Has(Retro r, bool second) => r.Library.Programs.ContainsKey(second ? Second : Plus) || File.Exists(RomFile(r.Host.Data, second));

    public const string NoRom = "A Macintosh ROM file is required. Use the ROM of a Macintosh Plus (128 KB) for black-and-white games, of a Macintosh II (256 KB) for colour games, or both. "
        + "It belongs to Apple, so it isn't included with VibeCast. Copy the ROM from your Mac to your games folder under any name, then start the game again.";
    public const string NoSystem = "This game needs a Macintosh startup disk. Copy a disk image with an installed System 6 or System 7, such as a .dsk, .img or .hda file, to your games folder. "
        + "It is used automatically for every game without its own system. The installer disks of System 7 don't work.";

    // ---- Which Mac, and which disks ----

    /// <summary>Whether a game fits the Macintosh II, with its colours. The very first games were written for one screen only, and those on floppy disks with a system of their own for one that the later Mac doesn't know.</summary>
    internal static bool Later(Game g, Volume? disk) => Year(g) is { } year ? year >= 1988 : disk is not { First: true } and not { Starts: true, Size: <= 800 << 10 };
    /// <summary>Of a game whose year is not known, the name of its file may say it.</summary>
    private static int? Year(Game g) => g.Fact?.Year ?? Year(g.Title + " " + g.Tags) ?? Year(g.File);
    private static int? Year(string name) => Years().Match(name) is { Success: true } m ? int.Parse(m.Value) : null;
    [GeneratedRegex(@"\b(19[89]\d)\b")] private static partial Regex Years();
    [GeneratedRegex(@"system|start ?up|mac ?os|boot|finder", RegexOptions.IgnoreCase)] private static partial Regex Startup();

    /// <param name="Second">On a Macintosh II, or else on a Macintosh Plus.</param>
    /// <param name="Disks">The one it starts from comes first.</param>
    /// <param name="Packed">The game whose archive the first disk is still in.</param>
    /// <param name="From">What the first disk belongs to, when it is not the game itself. It may only be on the server yet.</param>
    internal sealed record Setup(bool Second, IReadOnlyList<string> Disks, Game? Packed = null, Game? From = null)
    {
        public string Library => Second ? SecondCore : PlusCore;
        /// <summary>The program that is opened right away, or null for the desktop.</summary>
        public MacApps.App? Opens(Game g, GameSettings s) => From is null && Startup().IsMatch(g.Title) && s.Program is null ? null : MacApps.Of(g, s, From is null ? Disks : Disks.Skip(1));
    }
    /// <summary>The programs on the disks of a game, as far as they can be read without waiting: not in an archive and not only on the server.</summary>
    internal static List<MacApps.App> Programs(Game g) => Startup().IsMatch(g.Title) ? [] : MacApps.Sort((g.Discs.Count > 1 ? g.Discs : [g.Path])
        .Where(d => Packed.Inside(d) is null && !d.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase) && File.Exists(d)).Select(Track).SelectMany(MacApps.On), g.Title);

    /// <param name="all">Everything in the folder, among which there may be a disk with a system.</param>
    /// <returns>Null when there is no system.</returns>
    public static Setup? Decide(Game g, GameSettings s, IReadOnlyList<string> disks, IEnumerable<Game> all, bool plus, bool second)
    {
        var own = disks.Select(d => (Path: d, Volume: Look(d))).ToList();
        var later = second && (!plus || (s.Machine is { } wish ? wish == "ii" : Later(g, own.FirstOrDefault().Volume)));
        if (own.Any(d => d.Volume?.Starts == true)) return new(later, [.. own.OrderBy(d => d.Volume?.Starts == true ? 0 : 1).Select(d => d.Path)]);
        var others = all.Where(o => o.Id != g.Id && o.Console.Id == Id).ToList();
        return (Startups(Systems(others), s.System) ?? Startups(Systems(others, true), s.System)) is { } it ? new(later, [it.Path, .. disks], Packed.Inside(it.Path) is null ? null : it.Game, it.Game) : null;
    }

    /// <summary>The same for a game that is about to be played.</summary>
    /// <param name="unpacked">Where its disks are, when they were in an archive.</param>
    public static Setup? Plan(Retro r, Game g, GameSettings s, IReadOnlyList<string>? unpacked) =>
        Decide(g, s, [.. (unpacked ?? (g.Discs.Count > 1 ? g.Discs : [g.Path])).SelectMany(d => d.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase) ? DiscFile.Listed(d) : [d]).Select(Track)], r.Library.Games, Has(r, false), Has(r, true));

    /// <summary>Disks that a Mac can start with. The one with the newest system is likely the largest.</summary>
    /// <param name="wish">The id of the one that was chosen.</param>
    private static (Game Game, string Path, Volume Volume)? Startups(List<(Game Game, string Path, Volume Volume)> all, string? wish) => all.Count == 0 ? null : all.OrderBy(d => d.Game.Id == wish ? 0 : 1).ThenBy(d => Startup().IsMatch(d.Game.Title) || Startup().IsMatch(d.Volume.Name) ? 0 : 1).ThenByDescending(d => d.Volume.Size).First();
    /// <param name="far">Looks at every disk on the server. Otherwise only at those that are called like one with a system, which is quick.</param>
    public static List<(Game Game, string Path, Volume Volume)> Systems(IEnumerable<Game> all, bool far = false) =>
        [.. all.Where(o => o.Console.Id == Id).SelectMany(o => (o.Discs.Count > 1 ? o.Discs : [o.Inside is { } i ? Packed.At(o.Path, i) : o.Path]).Select(p => (Game: o, Path: p)))
            .SelectMany(d => d.Path.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase) ? DiscFile.Listed(d.Path).Select(p => (d.Game, Path: p)) : [d])
            // Those in archives and on the server take longer to look at, so there only the name counts first.
            .Select(d => (d.Game, d.Path, Here: File.Exists(Packed.File(d.Path)), Inside: Packed.Inside(d.Path)))
            .Where(d => d is { Here: true, Inside: null } || far && !d.Here && d.Inside is null || Startup().IsMatch(d.Inside ?? "") || Startup().IsMatch(d.Game.Title))
            .Select(d => (d.Game, d.Path, Volume: (!d.Here ? LookAfar(d.Game, d.Path) : d.Inside is null ? Look(d.Path) : Packed.Volume(d.Path))!)).Where(d => d.Volume is { Starts: true })];

    /// <summary>The disks of all other games on this PC. Those in archives come last, and each is unpacked only when somebody gets that far.</summary>
    public static IEnumerable<string> Others(Retro r, Game but, CancellationToken ct)
    {
        foreach (var d in Loose(r.Library.Games, but)) yield return d;
        foreach (var o in r.Library.Games.Where(o => o.Console.Id == Id && o.Id != but.Id && File.Exists(o.Path) && Unpacked.Needs(o)).OrderBy(o => o.Path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(o => new FileInfo(o.Path).Length))
        {
            IReadOnlyList<string> disks = [];
            try { disks = r.Unpacked.Open(o, null, ct).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { yield break; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { r.Host.Log($"{o.Title} was not looked through: {e.Message}"); }
            foreach (var d in disks) yield return Track(d);
        }
    }
    /// <summary>Those that are not in an archive.</summary>
    public static IEnumerable<string> Loose(IEnumerable<Game> all, Game but) => all.Where(o => o.Console.Id == Id && o.Id != but.Id).SelectMany(o => o.Discs.Count > 1 ? o.Discs : [o.Inside is { } i ? Packed.At(o.Path, i) : o.Path])
        .Where(d => Packed.Inside(d) is null && !d.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase) && File.Exists(d)).Select(Track);

    /// <summary>What to start. The disks are written into a list, in their order.</summary>
    public static string List(string folder, IReadOnlyList<string> disks)
    {
        var list = Path.Combine(folder, "disks.m3u");
        File.WriteAllLines(list, disks);
        return list;
    }

    /// <summary>How often the speed of the first Macs is doubled for a game, by its year. Games with music or in 3D need the faster Macs of their time, and older ones may run too fast on those.</summary>
    internal static string Speed(Game g) => Year(g) switch { null => g.Size <= 801 << 10 ? "0" : g.Size <= 10 << 20 ? "1" : "2", < 1990 => "0", < 1993 => "1", < 1995 => "2", _ => "3" };

    public static Dictionary<string, string> Options(Game g, GameSettings s) => new()
    {
        ["mac_speed"] = s.Speed is "0" or "1" or "2" or "3" or "4" ? s.Speed : Speed(g), ["mac_cross"] = s.Port1 == "pointer" ? "pointer" : "keys",
    };
    /// <summary>The same and where its ROM is.</summary>
    /// <param name="opens">The program to open without the desktop.</param>
    public static Dictionary<string, string> Options(Game g, GameSettings s, string data, bool second, MacApps.App? opens = null) =>
        new(Options(g, s)) { ["mac_rom"] = RomFile(data, second), ["mac_open"] = opens is null ? "" : MacApps.Wish(opens, second ? Colours(opens.Kind) : 0) };

    /// <summary>How many bits a point has for a game that can't start with the colours the Mac comes with. 0 leaves them.</summary>
    /// <param name="kind">Glider 4 stops with 16 colours, and Cap'n Magneto knows only black and white. Both ask otherwise.</param>
    internal static int Colours(string kind) => kind is "GLID" or "GWCM" ? 1 : 0;

    // ---- A remote control ----

    /// <summary>Numbers that no key has, by which the emulator moves the mouse: up, down, left, right, its button, and its button held down until the next time.</summary>
    private const uint Pointer = 500;
    public static uint? Of(Nav key, GameSettings s) => key switch
    {
        Nav.Up => s.Remote == "keys" ? 273 : Pointer, Nav.Down => s.Remote == "keys" ? 274 : Pointer + 1, Nav.Left => s.Remote == "keys" ? 276 : Pointer + 2, Nav.Right => s.Remote == "keys" ? 275 : Pointer + 3,
        Nav.Select => Pointer + 4, Nav.PlayPause or Nav.Play => Pointer + 5, Nav.PageUp => DosKeys.Escape, Nav.PageDown => DosKeys.Enter, _ => null,
    };
}
