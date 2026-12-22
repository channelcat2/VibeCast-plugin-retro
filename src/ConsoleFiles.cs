using System.IO;

namespace VibeCast.Retro;

/// <summary>
/// The program a console starts with, which later ones have inside them. It belongs to its maker, so it is never fetched or brought along: whoever
/// has one puts it into the folder with the games, where it is found by what is in it, whatever its name is.
/// </summary>
internal static class ConsoleFiles
{
    /// <summary>The console a file is the starting program of, or null.</summary>
    public static string? Of(FileInfo file)
    {
        // Cartridges can be as large, but .bin is anything.
        if (file.Length is not (512 << 10 or >= 4 << 20 and <= 8 << 20) || GameSystem.OfFile(file.Name) is not null && !file.Extension.Equals(".bin", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            using var f = file.OpenRead();
            var head = new byte[512 << 10];
            f.ReadExactly(head);
            if (file.Length == head.Length) return head.AsSpan(1, 4).SequenceEqual((ReadOnlySpan<byte>)[0, 8, 0x3C, 0x3F]) || head.AsSpan(0x12C).StartsWith("PS compatible"u8) ? "psx" : null;
            // A list of what is in it, which begins with these two.
            var at = head.AsSpan().IndexOf("RESET\0\0\0\0\0"u8);
            return at >= 0 && at % 16 == 0 && head.AsSpan(at + 16).StartsWith("ROMDIR\0"u8) ? "ps2" : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Where the emulator of a console looks for what it needs. Starting programs that were found are copied there first, since that folder is not on a drive that may be gone.</summary>
    public static string Folder(Retro r, GameSystem of)
    {
        if (of.Id == "gc") return r.Host.Folder; // It has free ones of its own, which come with the plugin.
        if (!of.Discs) return r.Host.Data;
        var root = Directory.CreateDirectory(Path.Combine(r.Host.Data, "console")).FullName;
        var folder = Directory.CreateDirectory(of.Id == "ps2" ? Path.Combine(root, "pcsx2", "bios") : root).FullName;
        foreach (var from in r.Library.Programs.GetValueOrDefault(of.Id) ?? [])
            try { if (Path.Combine(folder, Path.GetFileName(from).ToLowerInvariant()) is var to && !File.Exists(to)) File.Copy(from, to); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { r.Host.Log($"{Path.GetFileName(from)} can't be copied: {e.Message}"); }
        return root;
    }

    /// <summary>What to say when the console can't start without its program and there is none, or null.</summary>
    public static string? Missing(Retro r, GameSystem of)
    {
        if (of.Id != "ps2" || Has(r, of)) return null;
        // It may have been put there just now.
        if (r.Settings.Folder is { } games && Directory.Exists(games))
            foreach (var file in new DirectoryInfo(games).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 6, IgnoreInaccessible = true }))
                if (Of(file) == of.Id) { (r.Library.Programs.TryGetValue(of.Id, out var p) ? p : r.Library.Programs[of.Id] = []).Add(file.FullName); return null; }
        return "One file is missing: the PlayStation 2's own starting program, often called its BIOS. It is 4 MB large and belongs to Sony, so it can't come with VibeCast. " +
            "Copy the one from your console into the folder with your games, under any name, and start this game again.";
    }

    public static bool Has(Retro r, GameSystem of) => r.Library.Programs.ContainsKey(of.Id)
        || new DirectoryInfo(Path.Combine(r.Host.Data, "console", "pcsx2", "bios")) is { Exists: true } kept && kept.EnumerateFiles().Any(f => Of(f) == of.Id);
}
