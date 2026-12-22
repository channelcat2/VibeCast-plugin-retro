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
        if (file.Length != 512 << 10) return null;
        try
        {
            using var f = file.OpenRead();
            var head = new byte[0x140];
            f.ReadExactly(head);
            return head.AsSpan(1, 4).SequenceEqual((ReadOnlySpan<byte>)[0, 8, 0x3C, 0x3F]) || head.AsSpan(0x12C).StartsWith("PS compatible"u8) ? "psx" : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Where the emulators look for them. Those that were found are copied there first, since that folder is not on a drive that may be gone.</summary>
    public static string Folder(Retro r)
    {
        var folder = Directory.CreateDirectory(Path.Combine(r.Host.Data, "console")).FullName;
        foreach (var from in r.Library.Programs.Values.SelectMany(p => p))
            try { if (Path.Combine(folder, Path.GetFileName(from).ToLowerInvariant()) is var to && !File.Exists(to)) File.Copy(from, to); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { r.Host.Log($"{Path.GetFileName(from)} can't be copied: {e.Message}"); }
        return folder;
    }
}
