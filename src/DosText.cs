using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace VibeCast.Retro;

/// <summary>
/// The texts that start games for DOS. Collections begin a game with one that asks for the sound card and sometimes for the version. It is followed
/// here line by line, as DOS does it, to know which keys lead to the game: a remote has none.
/// </summary>
internal static partial class DosText
{
    /// <summary>What such a text led to.</summary>
    /// <param name="Keys">The answers to its questions.</param>
    /// <param name="Asked">Whether there was a question.</param>
    /// <param name="Program">The game, when it was found among the files.</param>
    /// <param name="Sure">Every question was understood and the way led to a program.</param>
    /// <param name="Cards">The sound cards that could be chosen, by their ids in <see cref="Cards"/>.</param>
    internal sealed record Way(string Keys, bool Asked, string? Program, bool Sure, IReadOnlyList<string> Cards);

    [GeneratedRegex(@"^choice\b(.*)$", RegexOptions.IgnoreCase)] private static partial Regex Choice();
    [GeneratedRegex(@"/c\s*:?\s*([a-z0-9]+)", RegexOptions.IgnoreCase)] private static partial Regex ChoiceKeys();
    [GeneratedRegex(@"^if\s+(not\s+)?errorlevel[\s=]+(\d+)\s+(.+)$", RegexOptions.IgnoreCase)] private static partial Regex Level();
    [GeneratedRegex(@"^goto[\s:]+(\S+)", RegexOptions.IgnoreCase)] private static partial Regex Goto();
    [GeneratedRegex(@"^(cd|chdir)\s*(.*)$", RegexOptions.IgnoreCase)] private static partial Regex Into();
    [GeneratedRegex(@"^(call\s+|lh\s+|loadhigh\s+)+", RegexOptions.IgnoreCase)] private static partial Regex Before();
    [GeneratedRegex(@"(?<![A-Za-z0-9])[A-Za-z0-9](?![A-Za-z0-9])")] private static partial Regex Lone();
    [GeneratedRegex(@"network|multi-?\s?play|modem|\bquit\b|\bexit\b|set-?up|settings|install|editor|\bedit\b|\bhelp\b|read\s?me|manual|renewal|\bhost\b|\bjoin\b|credits|\bdemo\b", RegexOptions.IgnoreCase)] private static partial Regex NotTheGame();

    /// <summary>What a line that can be chosen says about the sound, the most telling first. One with two in it goes by the first.</summary>
    private static readonly (string Card, Regex Says)[] Says =
    [
        ("mt32", new(@"mt-?\s?32|roland|cm-?32|lapc", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("gm", new(@"sound\s*canvas|sc-?55|general\s*midi|\bmidi\b|wave\s?blaster|\bawe", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("gus", new(@"gravis|ultra\s*sound|\bgus\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("gb", new(@"game\s*blaster|\bcms\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("sb", new(@"sound\s*blaster|\bsb\s?(16|pro)?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("cd", new(@"\bcd[\s-]*(music|audio)", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("adlib", new(@"ad-?lib|\bopl", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("tandy", new(@"tandy", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        ("speaker", new(@"speaker", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
    ];
    /// <summary>How good each is without anything else that would be needed for it. The music of a CD comes with the voices and noises of a Sound Blaster.</summary>
    private static readonly Dictionary<string, int> Good = new() { ["sb"] = 20, ["cd"] = 18, ["adlib"] = 12, ["gb"] = 6, ["tandy"] = 5, ["speaker"] = 4, ["gus"] = 3, ["gm"] = -10, ["mt32"] = -12 };

    internal static string? Card(string line) => Says.FirstOrDefault(s => s.Says.IsMatch(line)).Card;

    /// <summary>How much a line is the one to choose.</summary>
    private static int Worth(string line, string? card)
    {
        var said = Card(line);
        var all = said is null ? 0 : said == card ? 100 : Good[said];
        if (NotTheGame().IsMatch(line)) all -= 200;
        // Of two that sound alike: a CD has the voices, and 256 colours are more than 16.
        if (Regex.IsMatch(line, @"\bcd\b", RegexOptions.IgnoreCase)) all += 3;
        if (Regex.IsMatch(line, @"\bvga\b", RegexOptions.IgnoreCase)) all += 2;
        if (Regex.IsMatch(line, @"\b([ec]ga|floppy|older|hacked|3dfx|voodoo|glide)\b", RegexOptions.IgnoreCase)) all -= 2;
        return all;
    }

    /// <summary>Follows a text from its first line.</summary>
    /// <param name="file">Where it lies among the files.</param>
    /// <param name="drive">The folder that is the drive, or null when all the files are.</param>
    /// <param name="card">The sound card that is wanted, or null for the best that needs nothing else.</param>
    internal static Way Follow(IReadOnlyList<Dos.Piece> files, Dos.Piece file, string? drive, string? card = null)
    {
        var there = new Dictionary<string, Dos.Piece>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files) there.TryAdd(f.Path, f);
        var folders = files.SelectMany(f => Ups(f.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var root = drive ?? "";
        var (keys, asked, sure, cards) = (new StringBuilder(), false, true, new List<string>());
        // Another drive is a CD, and what is on it is not known here.
        var (at, other, level) = (Up(file.Path), false, 0);
        var lines = Lines(file);
        var back = new Stack<(string[] Lines, int Next)>();
        var said = new List<string>();
        var i = 0;
        for (var steps = 0; steps < 2000; steps++)
        {
            if (i >= lines.Length) { if (back.Count == 0) break; (lines, i) = back.Pop(); continue; }
            var line = lines[i++].Trim().TrimStart('@').Trim();
            if (line.Length == 0 || line[0] == ':') continue;
            if (Level().Match(line) is { Success: true } l)
            {
                if (level >= int.Parse(l.Groups[2].Value) == l.Groups[1].Success) continue;
                line = l.Groups[3].Value.Trim().TrimStart('@');
            }
            // What depends on files or on names set before is left out.
            else if (line.StartsWith("if ", StringComparison.OrdinalIgnoreCase)) continue;
            if (Regex.Match(line, @"^echo[\s.:](.*)$", RegexOptions.IgnoreCase) is { Success: true } e) { said.Add(e.Groups[1].Value.Trim()); continue; }
            if (line.Equals("cls", StringComparison.OrdinalIgnoreCase)) { said.Clear(); continue; }
            if (Choice().Match(line) is { Success: true } c)
            {
                asked = true;
                if (ChoiceKeys().Match(c.Groups[1].Value) is not { Success: true } k) { sure = false; break; }
                var can = k.Groups[1].Value.ToUpperInvariant();
                var options = new List<(int Index, string Line)>();
                foreach (var s in said)
                    if (Lone().Matches(s).Select(m => can.IndexOf(char.ToUpperInvariant(m.Value[0]))).FirstOrDefault(n => n >= 0, -1) is >= 0 and var n && options.All(o => o.Index != n)) options.Add((n, s));
                cards.AddRange(options.Where(o => !NotTheGame().IsMatch(o.Line)).Select(o => Card(o.Line)).OfType<string>());
                if (options.Count == 0 || options.MaxBy(o => Worth(o.Line, card)) is var best && Worth(best.Line, card) <= -100) { sure = false; break; }
                keys.Append(char.ToLowerInvariant(can[best.Index]));
                level = best.Index + 1;
                said.Clear();
                continue;
            }
            if (line.Equals("pause", StringComparison.OrdinalIgnoreCase) || line.StartsWith("pause ", StringComparison.OrdinalIgnoreCase)) { keys.Append(' '); continue; }
            if (Goto().Match(line) is { Success: true } g)
            {
                i = Array.FindIndex(lines, x => x.TrimStart().StartsWith(':') && x.TrimStart()[1..].Trim().Split(' ')[0].Equals(g.Groups[1].Value, StringComparison.OrdinalIgnoreCase));
                if (i < 0) i = lines.Length;
                continue;
            }
            if (Regex.IsMatch(line, "^[a-z]:$", RegexOptions.IgnoreCase)) { other = char.ToLowerInvariant(line[0]) != 'c'; continue; }
            if (line.Equals("exit", StringComparison.OrdinalIgnoreCase)) break;
            var call = Before().Match(line).Length;
            line = line[call..].Trim();
            if (Into().Match(line) is { Success: true } d && (d.Groups[2].Value.Length == 0 || line[2] is ' ' or '\\' or '.' || line.StartsWith("chdir", StringComparison.OrdinalIgnoreCase)))
            {
                if (!other && Join(root, at, d.Groups[2].Value.Trim()) is { } to && (to == root || folders.Contains(to))) at = to;
                continue;
            }
            var word = line.Split(' ', '\t')[0];
            if (word.ToLowerInvariant() is "rem" or "echo" or "echo." or "set" or "path" or "prompt" or "copy" or "del" or "erase" or "ren" or "rename" or "md" or "mkdir" or "rd" or "rmdir" or "type" or "break" or "ver" or "vol" or "date" or "time" or "shift"
                or "config" or "mount" or "imgmount" or "cycles" or "mixer" or "mem" or "keyb" or "loadfix" or "core" or "attrib" or "mode" or "rescan" or "choice" or "cls" or "for" or "xcopy" or "move" or "subst") continue;
            if (other) return new(keys.ToString(), asked, null, sure, cards);
            if (Find(there, root, at, word) is not { } next) continue;
            if (!next.Path.EndsWith(".bat", StringComparison.OrdinalIgnoreCase)) return new(keys.ToString(), asked, next.Path, sure, cards);
            if (back.Count > 8) break;
            // Without "call" nothing comes back from it.
            if (call > 0) back.Push((lines, i)); else back.Clear();
            (lines, i) = (Lines(next), 0);
        }
        return new(keys.ToString(), asked, null, false, cards);
    }

    private static string[] Lines(Dos.Piece f) => Dos.Text(f).Split('\n');
    private static string Up(string path) => path.LastIndexOf('\\') is >= 0 and var at ? path[..at] : "";
    private static IEnumerable<string> Ups(string path) { while ((path = Up(path)).Length > 0) yield return path; }

    /// <summary>Where a way leads, from the folder one is in. Null when it leaves the drive.</summary>
    private static string? Join(string root, string at, string way)
    {
        way = way.Trim('"').Replace('/', '\\');
        if (way.Length > 1 && way[1] == ':') { if (char.ToLowerInvariant(way[0]) != 'c') return null; way = way[2..]; }
        if (way.StartsWith('\\')) at = root;
        foreach (var part in way.Split('\\', StringSplitOptions.RemoveEmptyEntries))
            if (part == ".") { }
            else if (part == "..") at = at == root ? root : Up(at);
            else at = at.Length == 0 ? part : at + "\\" + part;
        return at;
    }

    private static Dos.Piece? Find(Dictionary<string, Dos.Piece> there, string root, string at, string word)
    {
        if (Join(root, at, word) is not { } path) return null;
        if (Path.GetExtension(path).Length > 0) return Dos.IsProgram(path) ? there.GetValueOrDefault(path) : null;
        foreach (var ending in new[] { ".com", ".exe", ".bat" }) if (there.TryGetValue(path + ending, out var f)) return f;
        return null;
    }
}
