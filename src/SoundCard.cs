using System.IO;
using System.IO.Compression;

namespace VibeCast.Retro;

/// <summary>The sound cards that a PC could have in the time of DOS.</summary>
/// <param name="Id">As <see cref="DosText"/> finds them in the questions of a game.</param>
internal sealed record SoundCard(string Id, string Name, string Help, params (string Key, string Value)[] Options)
{
    public static readonly SoundCard[] All =
    [
        new("sb", "Sound Blaster 16", "Nearly every game knows it, for music, voices and noises.", ("sblaster_type", "sb16")),
        new("sbpro", "Sound Blaster Pro", "For older games that stumble over the Sound Blaster 16.", ("sblaster_type", "sbpro2")),
        new("gm", "Sound Canvas", "Music with real instruments, in games that know General MIDI. The Sound Blaster does the rest.", ("midi", Canvas)),
        new("mt32", "Roland MT-32", "The synthesizer for which many adventures around 1990 were composed. The Sound Blaster does the rest.", ("midi", Roland)),
        new("gus", "Gravis Ultrasound", "Plays music with recorded sounds. The game needs the files of the card for it.", ("gus", "true")),
        new("adlib", "AdLib", "Music and simple noises, as before the Sound Blaster.", ("sblaster_type", "none"), ("sblaster_adlib_mode", "opl2")),
        new("gb", "Game Blaster", "An early card with a sound of its own. A few games from around 1988 know it.", ("sblaster_type", "gb")),
        new("tandy", "Tandy", "Three voices, from a PC of the 1980s that was made for games.", ("tandysound", "on")),
        new("speaker", "PC speaker", "No card at all, only the beeps of the PC itself.", ("sblaster_type", "none"), ("sblaster_adlib_mode", "none")),
    ];
    private const string Canvas = "instruments.sf2", Roland = "MT32_CONTROL.ROM", Sounds = "MT32_PCM.ROM";

    public static SoundCard? Of(string? id) => All.FirstOrDefault(c => c.Id == id);

    /// <summary>What the emulator is told. Without a choice it has a Sound Blaster 16, and music for a synthesizer goes nowhere.</summary>
    /// <param name="asked">The game asks for this card itself. With AdLib it then still counts on a Sound Blaster for its voices, as Dune on CD does, and stops without one.</param>
    public static IEnumerable<(string Key, string Value)> For(string? id, bool asked = false) =>
        new[] { ("midi", "disabled"), ("sblaster_type", "sb16"), ("sblaster_adlib_mode", "auto"), ("gus", "false"), ("tandysound", "auto") }.Select(o => ("dosbox_pure_" + o.Item1, (asked && id == "adlib" ? null : Of(id))?.Options.FirstOrDefault(c => c.Key == o.Item1).Value ?? o.Item2));

    /// <summary>Whether everything for it is here. The MT-32 is a computer of its own, whose two files nobody may hand on.</summary>
    /// <param name="folder">Where the emulator looks for such files.</param>
    public static bool Ready(string id, string folder) => id switch
    {
        "gm" => File.Exists(Path.Combine(folder, Canvas)) || File.Exists(Instruments.Windows),
        "mt32" => File.Exists(Path.Combine(folder, Roland)) && File.Exists(Path.Combine(folder, Sounds)),
        _ => true,
    };

    /// <summary>What is missing for a card that isn't ready.</summary>
    public static string Missing(string id) => id == "mt32" ? $"Put {Roland} and {Sounds} into the folder with your games. VibeCast can't bring them along."
        : "Windows on this PC doesn't have its instruments.";

    // ---- In a saved place ----

    private static ReadOnlySpan<byte> Sign => "\0VibeCast card "u8;
    /// <summary>Notes the card in a saved place. A game that goes on from there looks for the one it began with.</summary>
    public static byte[] Mark(byte[] state, string? card) => state.Length == 0 || Of(card) is null ? state : [.. state, .. Sign, .. System.Text.Encoding.ASCII.GetBytes(card!)];
    /// <summary>The place as the emulator gave it, and the card in the PC then.</summary>
    public static (byte[] State, string? Card) Unmark(byte[] state)
    {
        var from = Math.Max(0, state.Length - 32);
        var at = state.AsSpan(from).LastIndexOf(Sign);
        return at < 0 || Of(System.Text.Encoding.ASCII.GetString(state, from + at + Sign.Length, state.Length - from - at - Sign.Length)) is not { } card ? (state, null) : (state[..(from + at)], card.Id);
    }

    // ---- What they need ----

    /// <summary>Makes what a card needs, before a game starts with it.</summary>
    public static void Prepare(string? id, string folder, Action<string> log)
    {
        if (id != "gm" || File.Exists(Path.Combine(folder, Canvas))) return;
        try { Instruments.Convert(Instruments.Windows, Path.Combine(folder, Canvas)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or IndexOutOfRangeException) { log($"the instruments of Windows can't be read: {e.Message}"); }
    }

    /// <summary>Looks for the two files of the MT-32 among the games: beside them, or in one that brought them along, and keeps a copy where the emulator looks. True when they are there now.</summary>
    public static bool Find(string folder, string? games, IEnumerable<string> archives, Action<string> log)
    {
        if (Ready("mt32", folder)) return true;
        bool Take(IReadOnlyList<(string Path, long Size, Func<Stream> Open)> files)
        {
            // The two belong together, so both are from one folder.
            foreach (var c in files.Where(f => f.Size == 0x10000 && Path.GetFileName(f.Path).Equals(Roland, StringComparison.OrdinalIgnoreCase)))
                if (files.FirstOrDefault(f => f.Size == 0x80000 && Path.GetFileName(f.Path).Equals(Sounds, StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(f.Path) == Path.GetDirectoryName(c.Path)) is { Open: { } } p)
                {
                    foreach (var (from, name) in new[] { (p, Sounds), (c, Roland) })
                    {
                        var to = Path.Combine(folder, name);
                        using (var s = from.Open()) using (var o = File.Create(to + ".part")) s.CopyTo(o);
                        File.Move(to + ".part", to, true);
                    }
                    return true;
                }
            return false;
        }
        try
        {
            var how = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 6, IgnoreInaccessible = true };
            if (games is not null && Directory.Exists(games) && Take([.. new DirectoryInfo(games).EnumerateFiles("MT32_*.ROM", how).Select(f => (f.FullName, f.Length, (Func<Stream>)f.OpenRead))])) return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"looking for the MT-32: {e.Message}"); }
        foreach (var path in archives)
            try
            {
                using var zip = ZipFile.OpenRead(path);
                if (Take([.. zip.Entries.Where(e => e.Name.StartsWith("MT32_", StringComparison.OrdinalIgnoreCase)).Select(e => (e.FullName, e.Length, (Func<Stream>)e.Open))])) return true;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { log($"looking for the MT-32 in {Path.GetFileName(path)}: {e.Message}"); }
        return false;
    }
}
