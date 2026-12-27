using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>
/// The surround that games have themselves. Some consoles gave it out as it is, for six speakers. All others had two channels, and many of their games
/// hid it in those for a receiver with Dolby Surround or Pro Logic II.
/// </summary>
internal static class Around
{
    public const string Auto = "auto", On = "on", Off = "off";

    /// <summary>What the emulators of the consoles with real surround want to hear.</summary>
    private static readonly Dictionary<string, (string Option, string Value)> Real = new()
    {
        [WiiU.Id] = ("cemu_audio_channels", "surround"), ["x360"] = ("xenia_audio_channels", "5.1"), ["ps3"] = ("rpcs3_audio_format", "surround_5_1"),
        ["xbox"] = ("xemu_audio_channels", "5.1"),
    };
    /// <summary>Consoles with games that hide surround in stereo.</summary>
    private static readonly string[] Hiding = ["snes", "genesis", "n64", "psx", "ps2", "gc", Remote.Id, "dc", Arcade.Id, Dos.Id];

    public static bool IsReal(GameSystem s) => Real.ContainsKey(s.Id);
    /// <summary>There can be some, so that there is something to choose.</summary>
    public static bool Possible(GameSystem s) => IsReal(s) || Hiding.Contains(s.Id);

    /// <summary>What was chosen: <see cref="Auto"/>, <see cref="On"/> or <see cref="Off"/>.</summary>
    public static string Of(RetroSettings s, Game g) => s.Games.GetValueOrDefault(g.Id)?.Settings.Surround ?? s.Surround;

    /// <summary>What to do about the sound of a game.</summary>
    /// <param name="Speakers">All speakers are needed, so Windows has to be set to them.</param>
    /// <param name="Six">The emulator is asked for six channels, or the Wii is set to surround.</param>
    public readonly record struct Plan(bool Speakers, bool Six, Audio.Hidden Hidden);

    /// <param name="mode">The sound mode of the game.</param>
    /// <param name="filter">An old speaker is imitated, which had its own sound and nothing around it.</param>
    public static Plan For(RetroSettings s, Game g, SoundChoice mode, bool filter)
    {
        var chosen = Of(s, g);
        if (chosen == Off || !Possible(g.Console)) return new(mode.Surround, false, Audio.Hidden.No);
        if (IsReal(g.Console)) return new(mode.Surround || !filter, true, Audio.Hidden.No);
        if (filter) return new(mode.Surround, false, Audio.Hidden.No);
        // Until some was heard, the game goes out as it came. Then it is remembered, and the next time it begins in surround.
        var known = chosen == On || s.Games.GetValueOrDefault(g.Id)?.Surround == true;
        return new(mode.Surround || known, g.Console.Id == Remote.Id, known ? Audio.Hidden.Yes : Audio.Hidden.Look);
    }

    /// <summary>Asks the emulator for six channels, or for two. The games of a Wii go by the setting of the console.</summary>
    public static Dictionary<string, string> Asked(Dictionary<string, string> options, Game g, bool six)
    {
        if (Real.TryGetValue(g.Console.Id, out var how)) options[how.Option] = six ? how.Value : "stereo";
        if (g.Console.Id == Remote.Id) options[Remote.Heard] = six ? "surround" : "stereo";
        return options;
    }

    public static string Name(string chosen) => chosen switch { On => "On", Off => "Off", _ => "Automatic" };

    /// <summary>The line of the menu, where Left and Right change it and OK shows all.</summary>
    /// <param name="real">For the games of a console with real surround.</param>
    public static MenuItem Line(Func<string> get, Action<string> set, bool? real)
    {
        string[] all = [Auto, On, Off];
        const string inside = "Some games also need Surround in their own sound options.";
        return new("Game surround", () => { })
        {
            Icon = MenuIcons.Surround, Value = () => Name(get()),
            Adjust = way => set(all[(Math.Max(0, Array.IndexOf(all, get())) + way + all.Length) % all.Length]),
            Help = "Plays the game's own surround sound on your surround speakers. " + (real == true ? "Applies the next time you start the game." : inside),
            Sub = () =>
            [
                new("Automatic", () => set(Auto), Then.Stay, get() == Auto) { Radio = true, Help = real == true ? "Plays 5.1 sound when your speakers support it." : "Turns on when a game plays surround sound. " + inside },
                new("On", () => set(On), Then.Stay, get() == On) { Radio = true, Help = real == true ? "Plays 5.1 sound when your speakers support it." : "Always decodes surround (Dolby Pro Logic II), also from plain stereo." },
                new("Off", () => set(Off), Then.Stay, get() == Off) { Radio = true, Help = "Plays the game in stereo." },
            ],
        };
    }
}
