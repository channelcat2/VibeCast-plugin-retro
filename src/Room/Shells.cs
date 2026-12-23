using System.Collections.Concurrent;
using System.IO;
using System.Reflection;

namespace VibeCast.Retro.Room;

/// <summary>What the cartridge of a game looks like: one of the <see cref="Kit.Forms"/> of its console, and the colour of its plastic as 0xRRGGBB.</summary>
internal readonly record struct Shell(string Form, uint Colour);

/// <summary>
/// Most cartridges of a console are the same, but some came in a shell of another colour or shape. They were found in photographs of the American ones, and
/// are named as in the lists of known games, up to the first bracket.
/// </summary>
internal static class Shells
{
    private static readonly Dictionary<string, uint> Usual = new()
    {
        ["snes"] = 0x858389, ["nes"] = 0x86858A, ["n64"] = 0x7C7D82, ["gb"] = 0x93908F, ["gbc"] = 0x2E323A, ["gba"] = 0x3B3A3E,
        ["genesis"] = 0x1C1C1F, ["sms"] = 0x1F1F22, ["gg"] = 0x232326, ["arcade"] = 0x202024, ["dos"] = 0x1C1C1F, ["mac"] = 0xB9B5A8,
    };

    private const uint Black = 0x1C1C1F, Red = 0xB3211F, Gold = 0xB08A3A, Yellow = 0xE2B81C, Green = 0x2E6E38, Lime = 0x6DB02C, Blue = 0x24489E;

    private static readonly Dictionary<string, (uint Colour, string Names)[]> Coloured = new()
    {
        ["n64"] =
        [
            (Black, "Power Rangers - Lightspeed Rescue|ECW Hardcore Revolution|Fighter Destiny 2|Road Rash 64|Scooby-Doo! - Classic Creep Capers|Tony Hawk's Pro Skater 3|Rugrats in Paris - The Movie|Aidyn Chronicles - The First Mage|Armorines - Project S.W.A.R.M.|Batman Beyond - Return of the Joker|Battlezone - Rise of the Black Dogs|Madden NFL 2002|Rally Challenge 2000|Nuclear Strike 64|Tom Clancy's Rainbow Six|Turok - Rage Wars|Turok 2 - Seeds of Evil|Turok 3 - Shadow of Oblivion|WWF No Mercy|WWF WrestleMania 2000"),
            (Red, "Jeremy McGrath Supercross 2000|All-Star Baseball 2001|NBA Jam 2000|NFL Quarterback Club 2001|Rocket - Robot on Wheels|Spider-Man"),
            (Gold, "Legend of Zelda, The - Majora's Mask|Pokemon Stadium 2"),
            (Yellow, "Donkey Kong 64|Earthworm Jim 3D|Tony Hawk's Pro Skater 2"),
            (Lime, "Rayman 2 - The Great Escape"),
            (Green, "Army Men - Air Combat|Army Men - Sarge's Heroes|Army Men - Sarge's Heroes 2|BattleTanx - Global Assault"),
            (Blue, "Hydro Thunder|Tony Hawk's Pro Skater|WCW Backstage Assault|Madden NFL 2001|007 - The World Is Not Enough|Bassmasters 2000"),
        ],
        ["snes"] = [(Red, "Doom|Spider-Man - Venom - Maximum Carnage"), (Black, "Killer Instinct")],
        ["nes"] = [(Gold, "Legend of Zelda, The|Zelda II - The Adventure of Link")],
        ["gb"] = [(0xB62A2C, "Pokemon - Red Version"), (0x2C4F9E, "Pokemon - Blue Version"), (Yellow, "Pokemon - Yellow Version - Special Pikachu Edition|Donkey Kong Land|Donkey Kong Land 2|Donkey Kong Land III")],
        ["gbc"] =
        [
            (0xB89038, "Pokemon - Gold Version"), (0xA9ACB3, "Pokemon - Silver Version"), (0xD8641E, "Bionic Commando - Elite Forces"), (Blue, "Ghosts'n Goblins"),
            (0x7FB4D6, "Pokemon - Crystal Version"), (0x4FA05A, "Yu-Gi-Oh! - Dark Duel Stories"), (0xD98FB4, "Kirby - Tilt 'n' Tumble"),
        ],
        ["gba"] =
        [
            (0xC23A40, "Pokemon - Ruby Version"), (0x355FC0, "Pokemon - Sapphire Version"), (0x2F9F62, "Pokemon - Emerald Version"), (0xC8452A, "Pokemon - FireRed Version"), (0x6FB03C, "Pokemon - LeafGreen Version"),
            (0x7F8690, "Boktai - The Sun Is in Your Hand"), (0x5B4030, "Drill Dozer"), (0x57A83C, "Yoshi Topsy-Turvy"), (0x4F83C8, "Hamtaro - Rainbow Rescue"), (0x70747C, "Beyblade G-Revolution"),
        ],
        ["genesis"] = [(Red, "Spider-Man and Venom - Maximum Carnage|Spider-Man - Venom - Maximum Carnage")],
    };

    /// <summary>These are clear, so that their board is seen.</summary>
    private static readonly HashSet<string> Clear = [.. "Pokemon - Ruby Version|Pokemon - Sapphire Version|Pokemon - Emerald Version|Boktai - The Sun Is in Your Hand|Hamtaro - Rainbow Rescue|Beyblade G-Revolution".Split('|')];

    private static readonly HashSet<string> Tengen = [.. "After Burner|Alien Syndrome|Fantasy Zone|Gauntlet|Klax|Ms. Pac-Man|Pac-Man|Pac-Mania|R.B.I. Baseball|R.B.I. Baseball 2|R.B.I. Baseball 3|Road Runner|Rolling Thunder|Shinobi|Skull & Crossbones|Super Sprint|Tetris|Toobin'|Vindicators|Indiana Jones and the Temple of Doom|Hard Drivin'".Split('|')];

    /// <summary>Accolade and Ballistic had their own cartridge as well.</summary>
    private static readonly HashSet<string> Accolade = [.. "Al Michaels Announces HardBall III|Ballz 3D|Barkley Shut Up and Jam 2|Barkley Shut Up and Jam!|Beyond Zero Tolerance|Brett Hull Hockey '95|Bubsy II|Bubsy in - Claws Encounters of the Furred Kind|Combat Cars|Double Dragon|Duel, The - Test Drive II|HardBall '94|HardBall '95|HardBall!|Ishido - The Way of Stones|Jack Nicklaus' Power Challenge Golf|Mike Ditka Power Football|Onslaught|Pele II - World Tournament Soccer|Pele!|Star Control|Stormlord|Summer Challenge|Super Off Road|Turrican|Universal Soldier|Unnecessary Roughness '95|WarpSpeed|Winter Challenge|Zero Tolerance".Split('|')];

    /// <summary>The games of Electronic Arts and a few others that came in its tall cartridge.</summary>
    private static readonly Lazy<HashSet<string>> Tall = new(() =>
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("media.tall.txt")!;
        using var r = new StreamReader(s);
        return [.. r.ReadToEnd().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
    });

    private static readonly ConcurrentDictionary<(string, string, string), Shell> Known = [];

    /// <summary>What is known of the cartridge of a game.</summary>
    public static Shell Of(Game g) => Known.GetOrAdd((g.Console.Id, g.Fact?.Name ?? g.File, g.Tags), k => Of(k.Item1, k.Item2));

    internal static Shell Of(string system, string name)
    {
        var bracket = name.IndexOf(" (", StringComparison.Ordinal);
        var (title, tags) = bracket < 0 ? (name.Trim(), "") : (name[..bracket].Trim(), name[bracket..]);
        var usual = Usual.GetValueOrDefault(system);
        var colour = (Coloured.GetValueOrDefault(system) ?? []).Where(c => c.Names.Split('|').Contains(title, StringComparer.OrdinalIgnoreCase)).Select(c => c.Colour).FirstOrDefault();
        var american = tags.Contains("USA") || tags.Contains("World") || tags.Length == 0;
        // Those of the other regions were nearly always the usual ones.
        if (!american && system is "n64" or "nes" or "genesis") colour = 0;
        var form = system switch
        {
            "snes" when !american => "round",
            "nes" when american && Tengen.Contains(title) && (title != "Tetris" || tags.Contains("Tengen") || tags.Contains("Unl")) && (title is not "Pac-Man" and not "Ms. Pac-Man" and not "Gauntlet" || !tags.Contains("Namco")) => "tengen",
            "genesis" when american && Accolade.Contains(title) => "accolade",
            "genesis" when Tall.Value.Contains(title) => "tall",
            // Gold and silver play on both, and have the shape for that.
            "gbc" when tags.Contains("GB Compatible") => "black",
            "gba" when Clear.Contains(title) => "clear",
            _ => "",
        };
        if (colour == 0) colour = form switch { "tengen" => 0x1F1F22, "black" => 0x28282C, "round" when !american => 0x92909A, _ => usual };
        return new(form, colour);
    }
}
