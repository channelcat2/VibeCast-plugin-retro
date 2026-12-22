using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace VibeCast.Retro;

/// <summary>Reads what a disc image is, without unpacking or loading it.</summary>
internal static partial class DiscFile
{
    /// <summary>The console a disc is for, and the number that is printed on it, such as SLUS-00594. Null when it is for none we know.</summary>
    public static (string System, string? Serial)? Look(string path)
    {
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".m3u": return Listed(path).FirstOrDefault(File.Exists) is { } first && !first.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase) ? Look(first) : null;
            case ".cue": return Tracks(path).FirstOrDefault() is { } bin && File.Exists(bin) ? Look(bin) : null;
            case ".pbp": return ("psx", Packed(path));
            case ".chd": return Whole(path) ? ("psx", null) : null; // What is in it is packed. The name has to do.
        }
        using var disc = new Image(path);
        if (disc.Find("SYSTEM.CNF") is { } start && Encoding.ASCII.GetString(start) is var text)
        {
            if (Boots().Match(text) is not { Success: true } m) return null;
            var name = Name().Match(m.Groups[2].Value.ToUpperInvariant());
            return (m.Groups[1].Value == "2" ? "ps2" : "psx", name.Success ? $"{name.Groups[1].Value}-{name.Groups[2].Value}{name.Groups[3].Value}" : null);
        }
        return disc.Find("PSX.EXE") is not null ? ("psx", null) : null;
    }

    [GeneratedRegex(@"BOOT(2?)\s*=\s*cdrom0?:\\*(\S+)", RegexOptions.IgnoreCase)] private static partial Regex Boots();
    [GeneratedRegex(@"([A-Z]{4})[_-](\d{3})\.?(\d{2})")] private static partial Regex Name();
    [GeneratedRegex(@"^\s*FILE\s+(?:""([^""]+)""|(\S+))", RegexOptions.IgnoreCase | RegexOptions.Multiline)] private static partial Regex Lines();

    private static bool Whole(string path) { using var f = File.OpenRead(path); var b = new byte[8]; return f.ReadAtLeast(b, 8, false) == 8 && b.AsSpan().SequenceEqual("MComprHD"u8); }

    /// <summary>The files a .cue is made of, in their order.</summary>
    public static IEnumerable<string> Tracks(string cue) => Lines().Matches(File.ReadAllText(cue)).Select(m => Beside(cue, m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value));

    /// <summary>The discs in a .m3u.</summary>
    public static IEnumerable<string> Listed(string list) => File.ReadAllLines(list).Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#').Select(l => Beside(list, l));

    // Names in such files come from anywhere, and some hold what no path can.
    private static string Beside(string file, string name) { try { return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, name)); } catch (ArgumentException) { return ""; } }

    private static string? Packed(string pbp)
    {
        using var f = File.OpenRead(pbp);
        var head = new byte[16];
        if (f.ReadAtLeast(head, 16, false) < 16 || !head.AsSpan().StartsWith("\0PBP"u8)) return null;
        var (from, to) = (BitConverter.ToUInt32(head, 8), BitConverter.ToUInt32(head, 12));
        if (to <= from || to - from > 1 << 16) return null;
        var about = new byte[to - from];
        f.Position = from;
        f.ReadExactly(about);
        return Regex.Match(Encoding.ASCII.GetString(about), @"([A-Z]{4})(\d{5})\0") is { Success: true } m ? $"{m.Groups[1].Value}-{m.Groups[2].Value}" : null;
    }

    /// <summary>A CD or DVD as a file, either only what is on it or with everything around each piece of it.</summary>
    private sealed class Image : IDisposable
    {
        private readonly FileStream _file;
        private readonly int _size = 2048, _skip;

        public Image(string path)
        {
            _file = File.OpenRead(path);
            var head = new byte[16];
            if (_file.ReadAtLeast(head, 16, false) == 16 && head.AsSpan(0, 12).SequenceEqual((ReadOnlySpan<byte>)[0, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 0])) (_size, _skip) = (2352, head[15] == 2 ? 24 : 16);
        }

        private byte[]? Read(long sector, int count = 1)
        {
            var all = new byte[count * 2048];
            for (var i = 0; i < count; i++)
            {
                _file.Position = (sector + i) * _size + _skip;
                if (_file.ReadAtLeast(all.AsSpan(i * 2048, 2048), 2048, false) < 2048) return null;
            }
            return all;
        }

        /// <summary>The first 2 KB of a file in the outermost folder.</summary>
        public byte[]? Find(string name)
        {
            if (Read(16) is not { } about || !about.AsSpan(1, 5).SequenceEqual("CD001"u8)) return null;
            var (at, size) = (BitConverter.ToUInt32(about, 158), BitConverter.ToInt32(about, 166));
            if (size is <= 0 or > 1 << 20 || Read(at, (size + 2047) / 2048) is not { } folder) return null;
            for (var i = 0; i < folder.Length - 33;)
            {
                int length = folder[i];
                if (length == 0) { i = (i / 2048 + 1) * 2048; continue; } // No entry goes over the end of a sector.
                if (i + 33 + folder[i + 32] <= folder.Length && Encoding.ASCII.GetString(folder, i + 33, folder[i + 32]).Split(';')[0].Equals(name, StringComparison.OrdinalIgnoreCase)) return Read(BitConverter.ToUInt32(folder, i + 2));
                i += length;
            }
            return null;
        }

        public void Dispose() => _file.Dispose();
    }

    /// <summary>"Final Fantasy VII (USA) (Disc 2)" is number 2 of "Final Fantasy VII (USA)".</summary>
    public static (string Name, int Number) Part(string name)
    {
        var m = Regex.Match(name, @"\s*[\(\[]Dis[ck] (\d+)(?: of \d+)?[\)\]]", RegexOptions.IgnoreCase);
        return m.Success ? (name.Remove(m.Index, m.Length), int.Parse(m.Groups[1].Value)) : (name, 0);
    }
}
