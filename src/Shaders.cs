using System.IO;

namespace VibeCast.Retro;

/// <summary>
/// The little programs of the graphics card that the emulator of the Nintendo 64 makes for each way in which a game mixes colours. Making one takes longer
/// than a picture may, so they are kept, and made before the game begins the next time. For well-known games there is a list of them with the plugin, so
/// that the first time is as smooth as the next. A list only has the ways of mixing, as numbers, and nothing of the game.
/// </summary>
internal static class Shaders
{
    public static Dictionary<string, string> Named(GameSystem console, Dictionary<string, string> options, string data, string plugin)
    {
        if (console.Id != "n64") return options;
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(data, "shaders", "n64")).FullName;
            var into = Directory.CreateDirectory(Path.Combine(folder, "shaders")).FullName; // The emulator adds this name.
            var known = Path.Combine(plugin, "n64-shaders");
            if (Directory.Exists(known))
                foreach (var list in Directory.GetFiles(known, "*.keys"))
                    if (Path.Combine(into, Path.GetFileName(list)) is var there && !File.Exists(there)) File.Copy(list, there);
            options["vibecast_shaders"] = folder;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Then they are made while playing.
        return options;
    }
}
