namespace VibeCast.Retro.Room;

/// <summary>A melody without its rhythm, for that comes from whoever walks along the shelf.</summary>
/// <param name="Game">The game of the console that it stands for.</param>
/// <param name="Notes">As they are heard, 69 is the A of a tuning fork.</param>
internal sealed record Tune(string Name, string Game, int[] Notes);

/// <summary>
/// What the games of a console sing while somebody goes along them: every step is the next note of a tune for one of its best known games. Each time
/// somebody comes to a console it is another one. Where such a game plays an old melody that belongs to everybody, as Tetris does, it is that one. For the
/// others there are tunes of our own.
/// </summary>
internal sealed class Tunes(Random chance)
{
    /// <summary>The lowest and the highest note there is. All of them are made before they are needed.</summary>
    public const int Low = 65, High = 89;

    // ---- The old melodies ----

    private static readonly Dictionary<string, Tune> Known = new()
    {
        ["korobeiniki"] = Of("Korobeiniki", "", "e5 b4 c5 d5 c5 b4 a4 a4 c5 e5 d5 c5 b4 b4 c5 d5 e5 c5 a4 a4 d5 f5 a5 g5 f5 e5 c5 e5 d5 c5 b4 b4 c5 d5 e5 c5 a4 a4"),
        ["sugarplum"] = Of("Tchaikovsky, Dance of the Sugar Plum Fairy", "", "g5 e5 g5 f#5 d#5 e5 d5 d5 d5 c#5 c#5 c#5 c5 c5 c5 b4 e5 c5 e5 b4"),
        ["toreador"] = Of("Bizet, Toreador Song", "", "c5 d5 c5 a4 a4 a4 g4 a4 bb4 a4 bb4 g4 c5 a4 f4 d4 g4 c4"),
        ["valkyries"] = Of("Wagner, Ride of the Valkyries", "", "b4 f#4 b4 d5 b4 d5 b4 d5 f#5 d5 f#5 d5 f#5 a5 a4 d5 a4 d5 f#5"),
        ["sakura"] = Of("Sakura Sakura", "", "a4 a4 b4 a4 a4 b4 a4 b4 c5 b4 a4 b4 a4 f4 e4 c4 e4 f4 e4 e4 c4 b3 a4 b4 c5 b4 a4 b4 a4 f4 e4 c4 e4 f4 e4 e4 c4 b3"),
        ["cancan"] = Of("Offenbach, Can-Can", "", "c5 d5 f5 e5 d5 g5 g5 g5 a5 e5 f5 d5 d5 d5 f5 e5 d5 c5 c6 b5 a5 g5 f5 e5 d5"),
        ["swanlake"] = Of("Tchaikovsky, Swan Lake", "", "f#5 b4 c#5 d5 e5 f#5 d5 f#5 d5 f#5 b4 d5 b4 g4 d5 b4"),
        ["nachtmusik"] = Of("Mozart, Eine kleine Nachtmusik", "", "g4 d4 g4 d4 g4 d4 g4 b4 d5 c5 a4 c5 a4 c5 a4 f#4 a4 d4"),
        ["toccata"] = Of("Bach, Toccata and Fugue in D minor", "", "a5 g5 a5 g5 f5 e5 d5 c#5 d5 a4 g4 a4 e4 f4 c#4 d4"),
        ["moonlight"] = Of("Beethoven, Moonlight Sonata", "", "g#4 c#5 e5 g#4 c#5 e5 g#4 c#5 e5 g#4 c#5 e5 a4 c#5 e5 a4 c#5 e5 a4 d5 f#5 a4 d5 f#5 g#4 c5 f#5 g#4 c#5 e5 g#4 c#5 d#5 f#4 c5 d#5 e4 g#4 c#5"),
        ["greensleeves"] = Of("Greensleeves", "", "a4 c5 d5 e5 f5 e5 d5 b4 g4 a4 b4 c5 a4 a4 g#4 a4 b4 g#4 e4 a4 c5 d5 e5 f5 e5 d5 b4 g4 a4 b4 c5 b4 a4 g#4 f#4 g#4 a4 a4"),
        ["danube"] = Of("Strauss, The Blue Danube", "", "d4 d4 f#4 a4 a4 a5 a5 f#5 f#5 d4 d4 f#4 a4 a4 a5 a5 g5 g5 c#4 c#4 e4 b4 b4 b5 b5 g5 g5 c#4 c#4 e4 b4 b4 b5 b5 f#5 f#5"),
        ["yankee"] = Of("Yankee Doodle", "", "c5 c5 d5 e5 c5 e5 d5 g4 c5 c5 d5 e5 c5 b4 c5 c5 d5 e5 f5 e5 d5 c5 b4 g4 a4 b4 c5 c5"),
        ["kalinka"] = Of("Kalinka", "", "e5 d5 b4 c5 d5 b4 c5 d5 c5 b4 a4"),
    };

    /// <summary>
    /// What a console may sing: a tune for each of its best known games. The old ones are what really plays in that game. All others were written for this
    /// room, in the mood of the game that is named with them, and are not its music: that belongs to somebody, so none of it may come in here.
    /// </summary>
    internal static readonly Dictionary<string, Tune[]> Games = new()
    {
        ["nes"] =
        [
            Old("sugarplum", "Tetris"), Old("valkyries", "Punch-Out!!"), Old("sakura", "Punch-Out!!"),
            Of("a hop over the hills", "Super Mario Bros.", "g4 c5 d#5 e5 c5 a4 c5 g4 f4 a4 d5 f5 e5 d5 b4 g4 a4 b4 c5 e5 g5 f#5 g5 c5"),
            Of("setting out with a sword", "The Legend of Zelda", "d4 a4 g4 a4 c5 a4 d5 c5 a4 f4 g4 a4 d4 e4 f4 c5 bb4 a4 g4 a4 f4 e4 d4"),
            Of("a stroll across the map", "Super Mario Bros. 3", "e5 c5 d5 a4 c5 g4 a4 bb4 b4 c5 e5 g5 a5 g5 e5 c5 d5 e5 d5 a4 b4 c5"),
            Of("running at the fortress", "Mega Man 2", "e4 b4 e5 d5 e5 b4 g4 a4 b4 d5 b4 a4 g4 e4 g4 a4 c5 e5 d5 c5 b4 a4 b4 e5"),
            Of("candles in the hall", "Castlevania", "a4 e5 d#5 e5 c5 a4 g#4 b4 d5 f5 e5 d5 c5 b4 a4 e4 g#4 a4 c5 b4 g#4 a4"),
            Of("alone under the ground", "Metroid", "e4 b4 a#4 f4 e4 g4 c5 b4 f#4 a4 d#5 d5 a4 g#4 c5 b4 f4 e4"),
            Of("into the jungle", "Contra", "a4 c5 e5 d#5 e5 g5 e5 d5 c5 a4 g4 a4 c5 d5 eb5 d5 c5 a4 e4 g4 a4"),
            Of("a skip through the clouds", "Kirby's Adventure", "c5 e5 g5 a5 f5 d5 e5 c5 d5 b4 g4 a4 c5 f5 e5 g5 c6 b5 g5 a5 f5 d5 c5"),
        ],
        ["snes"] =
        [
            Old("korobeiniki", "Tetris & Dr. Mario"),
            Of("a ride on a dinosaur", "Super Mario World", "f5 c5 d5 a4 c5 f4 g4 a4 bb4 d5 g5 f5 e5 c5 d5 e5 g5 f5 a4 c5 f5"),
            Of("rain over the castle", "A Link to the Past", "a4 d5 e5 f5 a5 g5 e5 c5 d5 a4 f4 g4 a4 bb4 d5 c5 a4 g4 e4 f4 d4"),
            Of("deep in the caves", "Super Metroid", "d4 eb4 a4 g4 d4 f4 bb4 a4 eb4 g4 c#5 d5 a4 ab4 f4 eb4 d4"),
            Of("adrift under water", "Donkey Kong Country", "e5 b4 g4 d5 a4 f#4 c5 g4 e4 b4 d5 f#5 g5 d5 b4 a4 c5 e5 b5 a5 f#5 d5 e5"),
            Of("a wind from another time", "Chrono Trigger", "e4 a4 c5 b4 e5 d5 g4 b4 a4 f4 c5 e5 d5 a4 b4 g#4 a4 e5 g5 f5 d5 e5"),
            Of("the next opponent", "Street Fighter II", "b4 e5 d5 b4 a4 b4 g4 a4 b4 d5 e5 g5 f#5 d5 e5 b4 a4 g4 a4 b4 d5 b4 e4"),
            Of("the green light", "Super Mario Kart", "c5 c5 g4 a4 c5 d5 eb5 e5 g5 e5 c5 a5 g5 e5 d5 f5 d5 b4 g4 b4 c5"),
            Of("a road above the clouds", "Mega Man X", "e5 g5 a5 e5 d5 b4 d5 e5 c5 d5 b4 g4 a4 b4 e5 d5 f#5 g5 b5 a5 f#5 d5 e5"),
        ],
        ["n64"] =
        [
            Old("korobeiniki", "The New Tetris"),
            Of("over the bridge and up the hill", "Super Mario 64", "g4 b4 d5 e5 d5 b4 c5 a4 f#4 a4 d5 c5 b4 g4 e4 g4 c5 e5 d5 f#5 g5 b4 a4 g4"),
            Of("a song on a small flute", "Ocarina of Time", "a4 e5 c5 d5 a4 e5 g5 f5 d5 c5 g4 c5 b4 e4 g4 a4 c5 e5 b5 a5 f5 g5 e5"),
            Of("a quiet way in", "GoldenEye 007", "d5 a4 c5 ab4 g4 d4 f4 g4 bb4 d5 c#5 a4 f5 e5 c#5 d5 bb4 a4 g4 ab4 a4 d4"),
            Of("the last lap", "Mario Kart 64", "c5 e5 f5 f#5 g5 e5 c5 d5 a4 c5 bb4 g4 a4 b4 d5 f5 e5 g5 bb5 a5 g5 d5 c5"),
            Of("everybody comes on stage", "Super Smash Bros.", "g4 c5 g5 f5 d5 e5 c5 a4 d5 a5 g5 e5 f5 d5 bb4 c5 d5 f5 g5 b4 c5"),
            Of("a bear, a bird and a banjo", "Banjo-Kazooie", "c4 g4 e4 g4 f#4 c5 a4 f#4 g4 eb4 c4 e4 f4 ab4 c5 b4 g4 d5 c5 g4 e4 c4"),
            Of("the squadron takes off", "Star Fox 64", "c4 g4 c5 d5 eb5 d5 bb4 g4 ab4 c5 f5 eb5 d5 bb4 c5 g4 f4 g4 ab4 bb4 c5"),
        ],
        ["genesis"] =
        [
            Of("green hills, very fast", "Sonic the Hedgehog", "e5 d5 g5 e5 a4 c5 d5 b4 g4 a4 e5 f5 e5 d5 c5 e5 g5 a5 b5 g5 e5 d5 a4 c5"),
            Of("through the pipes", "Sonic the Hedgehog 2", "a4 a4 c5 a4 d5 c5 e5 d5 a5 g5 e5 g5 d5 c5 a4 g4 f4 a4 c5 f5 e5 d5 e5 a4"),
            Of("a club at night", "Streets of Rage 2", "f5 eb5 c5 bb4 c5 f4 ab4 bb4 c5 eb5 ab5 g5 eb5 f5 c5 bb4 ab4 f4 g4 bb4 eb5 db5 c5 f4"),
            Of("a march with an axe", "Golden Axe", "d4 d4 a4 g4 a4 bb4 a4 f4 g4 e4 c4 d4 f4 a4 d5 c5 bb4 g4 a4 f4 e4 c#4 d4"),
            Of("over the roofs", "Shinobi III", "a4 bb4 d5 e5 d5 bb4 a4 f4 a4 e4 f4 a4 bb4 a4 d5 f5 e5 d5 bb4 a4 f4 e4"),
            Of("between the planets", "Phantasy Star IV", "e5 a4 b4 c5 g5 f#5 d5 e5 b4 c5 a4 f4 g4 a4 b4 d5 c5 e5 a5 g#5 b4 a4"),
            Of("a call in the open sea", "Ecco the Dolphin", "d5 a4 e5 c5 g4 d5 b4 f#4 a4 e4 g4 d5 f#5 e5 a5 g5 d5 b4 a4 e5 d5"),
        ],
        ["sms"] =
        [
            Of("on the way to the lake", "Alex Kidd in Miracle World", "c5 e5 g4 c5 d5 f5 a4 d5 e5 g5 f5 d5 b4 c5 a4 f4 g4 b4 d5 g5 e5 c5"),
            Of("a small dragon goes to the beach", "Wonder Boy III", "g4 d5 c5 d5 bb4 g4 a4 c5 f5 d5 eb5 d5 c5 a4 bb4 d5 g5 f#5 a4 c5 bb4 g4"),
            Of("the first dungeon", "Phantasy Star", "a4 e5 f5 e5 b4 c5 g4 a4 e4 f4 a4 d5 c5 b4 g#4 e4 b4 d5 c5 a4"),
            Of("rings over the water", "Sonic the Hedgehog", "g5 e5 c5 d5 g4 b4 c5 a4 f5 d5 b4 e5 c5 a4 g4 c5 d5 e5 a5 g5 f5 d5 c5"),
            Of("the road along the coast", "OutRun", "e5 f#5 g5 b4 d5 e5 c5 a4 b4 g4 a4 c5 e5 g5 f#5 d5 a5 g5 e5 b4 d5 e5"),
            Of("a shop in the sky", "Fantasy Zone", "c5 a4 f4 a4 c5 d5 f5 d5 bb4 g4 bb4 e5 d5 c5 a4 c5 g5 f5 e5 c5 d5 g4 f4"),
        ],
        ["gg"] =
        [
            Of("three times around the loop", "Sonic: Triple Trouble", "d5 f#5 a5 g5 e5 c#5 d5 a4 b4 d5 g5 f#5 d5 e5 b4 a4 c#5 e5 d5"),
            Of("jewels from an old temple", "Columns", "e5 c5 b4 a4 g#4 b4 e4 a4 c5 f5 e5 d5 b4 c5 a4 d5 g#4 b4 a4 e4"),
            Of("five ninjas", "The G.G. Shinobi", "e5 f5 a5 b5 a5 f5 e5 c5 b4 c5 e5 a4 b4 c5 f5 e5 b4 g4 a4"),
            Of("the army gathers", "Shining Force", "c4 f4 a4 bb4 c5 a4 d5 c5 f4 g4 bb4 eb5 d5 bb4 c5 a4 g4 e4 f4"),
            Of("a mouse in a storybook", "Land of Illusion", "g4 e5 d5 c5 b4 d5 g4 f5 e5 d#5 e5 a5 g5 c5 a4 b4 d5 f5 e5 c5"),
            Of("a star with long arms", "Ristar", "a5 e5 c#5 e5 f#5 d5 b4 d5 e5 g#5 b4 c#5 a4 f#4 b4 d5 c#5 e5 a5"),
        ],
        ["gb"] =
        [
            Old("korobeiniki", "Tetris"), Old("toreador", "Tetris"), Old("cancan", "Super Mario Land"),
            Of("the road out of town", "Pokémon Red and Blue", "d5 g4 b4 d5 e5 c5 a4 f#4 a4 d5 c5 b4 g4 e4 a4 c5 e5 d5 f#5 g5 d5 g4"),
            Of("pyramids and a small submarine", "Super Mario Land", "c5 g4 a4 e5 d5 b4 g4 f5 e5 c5 a4 d5 c5 b4 a4 g4 b4 d5 g5 c5"),
            Of("an egg on a mountain", "Link's Awakening", "e5 b4 c#5 e5 a5 g#5 f#5 c#5 e5 b4 a4 g#4 b4 e4 f#4 a4 d#5 c#5 e5"),
            Of("a meadow in the morning", "Kirby's Dream Land", "c5 f5 e5 g5 f5 a5 c6 bb5 g5 e5 c5 d5 f5 bb4 d5 c5 e5 g5 f5"),
            Of("further down", "Metroid II", "a4 b4 d#5 a4 g#4 c5 f#5 f5 c5 b4 e4 a#4 a4 d5 g#4 f4 e4"),
            Of("up the girders", "Donkey Kong", "c4 e4 a4 g4 e4 c4 f4 a4 d5 c5 a4 f4 g4 bb4 b4 d5 f5 e5 c5 g4 a4 b4 c5"),
        ],
        ["gbc"] =
        [
            Of("a new region", "Pokémon Gold and Silver", "g4 c5 b4 c5 d5 g5 e5 c5 a4 d5 c#5 d5 f5 a5 g5 e5 f5 d5 b4 a4 g4 c5"),
            Of("the leaves turn", "Oracle of Seasons", "b4 e5 g5 f#5 e5 c#5 d5 a4 b4 g4 f#4 a4 c5 e5 d5 b4 a4 f#4 e4"),
            Of("coins in the pocket", "Super Mario Bros. Deluxe", "c5 e4 g4 a4 c5 g4 d#5 e5 d5 f5 a4 b4 d5 g5 f5 d5 a5 g5 f#5 f5 b4 c5"),
            Of("a greedy walk", "Wario Land 3", "c4 c4 eb4 f4 f#4 g4 c5 bb4 g4 eb4 f4 ab4 d4 f4 b3 d4 g4 f#4 g4 c4"),
            Of("a dance in the desert", "Shantae", "d5 eb5 f#5 g5 f#5 eb5 d5 c5 eb5 d5 a4 bb4 c5 d5 g5 a5 bb5 a5 g5 f#5 eb5 d5"),
            Of("the king sends for a hero", "Dragon Warrior III", "f4 a4 c5 f5 e5 d5 bb4 g4 c5 a4 d5 g4 bb4 e4 g4 c5 bb4 a4 f4"),
        ],
        ["gba"] =
        [
            Of("trumpets by the sea", "Pokémon Ruby and Sapphire", "c5 g5 f5 d5 eb5 c5 bb4 d5 f5 bb5 g5 eb5 f5 c5 ab4 bb4 c5 eb5 d5 g4 c5"),
            Of("something else is on the station", "Metroid Fusion", "c4 db4 g4 f#4 c4 eb4 a4 ab4 f4 c5 b4 e4 g4 db5 c5 g4 db4 c4"),
            Of("as small as a thumb", "The Minish Cap", "g4 a4 d5 b4 g5 f#5 d5 e5 c5 a4 b4 g4 c5 e5 a5 g5 d5 f#5 e5 a4 c5 b4 g4"),
            Of("up to the lighthouse", "Golden Sun", "d5 a4 bb4 f5 e5 c5 d5 g4 a4 d5 e5 f5 a5 g5 bb5 a5 e5 f5 c#5 e5 d5"),
            Of("the general's own march", "Advance Wars", "e4 g4 a4 a4 b4 a4 g4 e4 g4 d5 d5 e5 d5 b4 a4 b4 c5 b4 g4 f#4 d4 e4"),
            Of("banners in the wind", "Fire Emblem", "eb5 g5 f5 bb4 c5 ab4 bb4 g5 ab5 f5 d5 eb5 g4 ab4 c5 f5 eb5 d5 bb4 ab4 f4 g4 eb4"),
            Of("a castle in the eclipse", "Aria of Sorrow", "a5 g#5 e5 f5 d5 b4 c5 a4 e5 a4 d5 f5 b4 e5 g#4 b4 d5 c5 a4"),
        ],
        ["psx"] =
        [
            Old("moonlight", "Resident Evil"),
            Of("the city of steel", "Final Fantasy VII", "b4 f#5 e5 d5 a4 b4 g4 d5 c#5 e5 a5 g5 f#5 d5 e5 b4 c#5 a#4 b4"),
            Of("crates on the beach", "Crash Bandicoot", "a4 a4 c5 a4 e5 eb5 d5 a4 g4 a4 c5 f5 e5 c5 d5 b4 g#4 b4 a4 e4"),
            Of("snow over the base", "Metal Gear Solid", "e4 f#4 g4 d5 c5 b4 f#4 g4 e4 c4 e4 b4 a4 c5 f#5 e5 d#5 b4 c5 a4 f#4 e4"),
            Of("a waltz of the dead", "Symphony of the Night", "c5 g4 eb5 d5 ab4 g4 f5 eb5 b4 d5 c5 g5 f#5 c5 eb5 ab5 g5 f5 d5 b4 c5"),
            Of("out of the garage", "Gran Turismo", "e5 e5 g5 a5 bb5 a5 g5 e5 d5 e5 b4 d5 e5 a5 c6 b5 a5 g5 d5 e5"),
            Of("two minutes in a warehouse", "Tony Hawk's Pro Skater", "a4 e5 d5 c#5 d5 e5 f#5 d5 a4 b4 c#5 e5 a5 g#5 e5 f#5 d5 e5 a4"),
            Of("gliding over the meadows", "Spyro the Dragon", "f#5 b4 c#5 e5 d5 a4 c5 b4 g4 f#4 a4 d5 g5 e5 f#5 c#5 d5 b5 a5 f#5 e5 b4"),
            Of("the bell rings", "Tekken 3", "c5 c5 eb5 c5 f5 eb5 g4 bb4 c5 gb5 f5 eb5 c5 bb4 g4 ab4 bb4 eb5 d5 c5"),
        ],
        ["gc"] =
        [
            Old("moonlight", "Resident Evil"),
            Of("the curtain goes up", "Super Smash Bros. Melee", "f4 c5 bb4 c5 f5 eb5 c5 d5 bb4 f5 g5 ab5 g5 eb5 f5 c5 db5 bb4 g4 ab4 f4"),
            Of("a jig on a small boat", "The Wind Waker", "d5 b4 g4 a4 b4 d5 e5 g5 e5 d5 b4 c5 a4 f#4 a4 d5 f#5 e5 c5 a4 g4"),
            Of("two on one kart", "Mario Kart: Double Dash!!", "g4 c5 e5 d5 bb4 c5 a4 f4 a4 d5 f5 e5 c#5 e5 a5 g5 f#5 g5 e5 b4 c5"),
            Of("whistling in the dark", "Luigi's Mansion", "e4 g4 b4 a#4 b4 g4 f#4 c5 a4 f#4 g4 e4 d#4 f#4 a4 c5 b4 g4 d#4 e4"),
            Of("through the visor", "Metroid Prime", "d4 a4 e4 bb4 a4 f4 c#5 d5 a4 g#4 e4 c5 b4 f4 a4 eb4 d4"),
            Of("an island holiday", "Super Mario Sunshine", "e5 g5 a5 c#5 e5 f#5 d5 b4 a4 b4 d5 g#5 f#5 e5 c#5 d5 b4 g#4 a4"),
            Of("a hundred small helpers", "Pikmin", "c5 d5 g4 e5 c5 a4 f5 d5 g4 b4 c5 e5 a5 g5 d5 e5 a4 b4 c5"),
        ],
        ["ps2"] =
        [
            Of("slowly down the boulevard", "San Andreas", "g5 f5 d5 f5 g5 bb5 g5 d5 c5 d5 f5 c5 bb4 g4 a4 bb4 d5 f5 eb5 d5 g4"),
            Of("a piano by the ruins", "Final Fantasy X", "b4 g4 e5 d5 g4 f#5 e5 b4 c5 g5 a4 e5 d5 a4 f#4 b4 a4 c5 g4 d5 b4"),
            Of("falling through the stained glass", "Kingdom Hearts", "c5 eb5 bb4 ab4 g4 c5 g5 f5 eb5 bb4 d5 c5 ab4 f4 bb4 ab5 g5 d5 eb5 b4 c5"),
            Of("a horse and a wide plain", "Shadow of the Colossus", "d5 c#5 a4 f5 e5 a4 g5 bb4 a4 d5 a5 g#5 e5 f5 c#5 d5 f4 g4 e4 d4"),
            Of("drums below the mountain", "God of War", "d4 d4 eb4 d4 a4 ab4 f4 d4 g4 bb4 a4 c#5 d5 eb5 bb4 a4 f4 eb4 d4"),
            Of("the pit wall", "Gran Turismo 3", "a4 g4 a4 c5 d5 d#5 e5 a5 g5 e5 d5 c5 d5 a4 c5 g4 e4 g4 a4"),
            Of("gadgets and bolts", "Ratchet & Clank", "f4 ab4 b4 c5 eb5 c5 gb4 f4 bb4 db5 e5 f5 c5 ab4 g4 e4 f4"),
        ],
        ["xbox"] =
        [
            Of("voices in a stone hall", "Halo", "d4 f4 d4 c4 d4 a4 g4 f4 g4 d4 c5 a4 bb4 g4 a4 f4 c4 e4 d4"),
            Of("a guitar over the city", "Halo 2", "e5 b4 e5 g5 d5 a4 b4 d5 f#5 e5 a5 b5 g5 f#5 d5 c5 b4 a4 e5"),
            Of("a music box in the village", "Fable", "g4 bb4 eb5 d5 f#4 a4 d5 c5 eb5 g5 f5 d5 bb4 c5 g4 ab4 c5 f#4 g4"),
            Of("an old order", "Knights of the Old Republic", "c4 f4 ab4 g4 c5 db5 c5 ab4 eb5 db5 bb4 f4 g4 ab4 f5 e5 c5 db5 g4 f4"),
            Of("a blade is drawn", "Ninja Gaiden", "e4 f4 b4 c5 b4 f4 e4 a4 b4 e5 f5 e5 c5 b4 a4 f4 b4 a4 f4 e4"),
            Of("off the ship", "Morrowind", "a4 g5 e5 f5 c5 d5 a4 b4 c5 g4 e4 f4 a4 e5 d5 f5 b4 c5 a4"),
        ],
        ["x360"] =
        [
            Of("the fight is nearly over", "Halo 3", "b4 d5 b4 f#5 e5 a4 c#5 d5 g5 f#5 b5 a5 e5 f#5 d5 g4 a4 c#5 b4"),
            Of("behind the sandbags", "Gears of War", "c4 g4 ab4 g4 eb4 f4 c4 c5 b4 g4 ab4 f4 d4 eb4 c4 b3 d4 c4"),
            Of("snow and dragons", "Skyrim", "d4 g4 a4 bb4 f4 g4 d5 c5 a4 bb4 g4 eb4 f4 c5 d5 f5 eb5 bb4 a4 g4"),
            Of("the map of the galaxy", "Mass Effect 2", "g4 c5 g4 d5 g4 eb5 ab4 f5 ab4 eb5 bb4 d5 bb4 g5 c5 f5 eb5 b4 c5"),
            Of("the first evening", "Minecraft", "f#5 c#5 a4 e5 b4 f#4 d5 a4 c#5 g#5 f#5 b4 e5 d5 a4 e4 f#4 b4 a4"),
            Of("a lonely ride", "Red Dead Redemption", "d5 f5 a4 c5 g4 a4 d5 e5 f5 c5 a5 g5 d5 f5 bb4 a4 c5 e4 g4 d4"),
        ],
        ["ps3"] =
        [
            Of("a train in the mountains", "Uncharted 2", "a4 f4 g4 d5 bb4 c5 a4 e5 f5 d4 g4 f5 e5 d5 bb4 c5 g4 a4 e4 f4 a4 d4"),
            Of("a guitar in an empty town", "The Last of Us", "e4 b4 g4 a4 e4 c5 b4 f#4 g4 d4 e4 g4 d5 b4 c5 a4 e4 f#4 e4"),
            Of("made of cardboard and wool", "LittleBigPlanet", "c5 a4 c5 f5 d5 c5 g4 a4 e5 d5 bb4 d5 g5 f5 a5 c5 e5 g5 f5"),
            Of("an old soldier", "Metal Gear Solid 4", "a4 f4 e4 c5 b4 e5 d5 a4 c5 g5 f5 d5 e5 a5 g#5 e5 f5 b4 c5 a4"),
            Of("fog in the doorway", "Demon's Souls", "d4 f4 e4 bb4 a4 c#5 d5 g#4 a4 f4 g4 eb4 d4 c#4 e4 d4"),
            Of("across the sand", "Journey", "e5 b4 d5 f#5 e5 a4 g4 b4 e4 a5 g5 e5 f#5 c#5 d5 b4 g4 f#4 e4"),
        ],
        ["wii"] =
        [
            Of("a sunny court", "Wii Sports", "f#5 a4 d5 e5 a5 g5 f#5 e5 b4 c#5 d5 b5 a5 f#5 g5 e5 c#5 a4 d5"),
            Of("from star to star", "Super Mario Galaxy", "g4 e5 d5 c5 g5 a5 f5 c5 b4 a4 f5 e5 d5 b5 a5 g5 e5 c5 d5 f5 b4 c5"),
            Of("twelve on the grid", "Mario Kart Wii", "a4 d5 f#5 g5 a5 f#5 d5 b4 e5 g5 f#5 c#5 e5 a4 c5 b4 d5 g5 a5 c#5 d5"),
            Of("a wolf at dusk", "Twilight Princess", "e5 a4 g5 f#5 e5 b4 d5 c5 a4 f4 g4 d5 c5 e5 a5 b5 g5 e5 f#5 d#5 e5"),
            Of("a choir for a fight", "Super Smash Bros. Brawl", "c5 f5 c5 ab4 bb4 db5 c5 eb5 ab5 g5 eb5 f5 db5 bb4 c5 e5 g5 f5"),
            Of("barrels in the jungle", "Donkey Kong Country Returns", "a4 c5 d5 a4 f4 g4 a4 d5 f5 e5 c5 a4 bb4 d5 g5 f5 d5 c5 g4 a4 d4"),
        ],
        ["wiiu"] =
        [
            Of("a brass band on the track", "Mario Kart 8", "c5 f5 a5 g5 eb5 f5 c5 d5 bb4 g4 bb4 eb5 d5 f5 g5 a5 c6 b5 g5 e5 f5"),
            Of("ink on the walls", "Splatoon", "e4 e4 bb4 a4 e4 g4 a4 b4 d5 c#5 a4 b4 e5 eb5 d5 b4 g4 a4 f#4 e4"),
            Of("four of them, and a cat suit", "Super Mario 3D World", "g4 a4 c5 eb5 e5 a5 g5 e5 c5 d5 f5 f#5 a5 g5 d5 b4 e5 d5 a4 b4 c5"),
            Of("a few keys of a piano", "Breath of the Wild", "e5 b5 a5 e5 f#5 c#5 b4 e5 g#5 f#5 b4 a4 c#5 e5 d#5 b4 e5"),
            Of("the great meeting", "Super Smash Bros. for Wii U", "d4 a4 d5 e5 f5 c5 bb4 g4 a4 e5 g5 f5 d5 a5 bb5 a5 g5 e5 c5 d5"),
            Of("blocks on squared paper", "Super Mario Maker", "e5 c5 a4 bb4 b4 g5 e5 d5 a4 d5 f5 e5 b4 c5 g4 f#4 g4 d5 c5"),
        ],
        ["dc"] =
        [
            Of("away from the whale", "Sonic Adventure", "e5 g5 e5 d5 g5 a5 c6 b5 g5 d5 f5 e5 c5 a4 bb4 d5 g4 b4 c5"),
            Of("against the traffic", "Crazy Taxi", "e5 e5 d5 b4 e5 g5 g#5 a5 e5 c#5 d5 f#5 a5 g5 d5 b4 g#4 b4 e5"),
            Of("snow in the harbor town", "Shenmue", "e5 d5 a4 b4 g4 e4 a4 b4 d5 g5 e5 f#5 d5 b4 a4 d5 b4 g4 a4 e4"),
            Of("the stage of history", "Soulcalibur", "a4 d5 c5 e5 f5 d5 a5 g5 c5 bb4 d5 f5 e5 a4 c#5 e5 g5 bb5 a5 d5"),
            Of("paint and skates", "Jet Set Radio", "d5 d5 c5 a4 d5 f5 f#5 a5 f5 d5 g4 a4 c5 b4 a4 f4 g4 ab4 a4 d5"),
            Of("a ship above the clouds", "Skies of Arcadia", "bb4 f5 d5 eb5 g5 c6 bb5 f5 g5 d5 c5 eb5 ab5 g5 f5 a4 c5 bb4"),
        ],
        ["arcade"] =
        [
            Old("toccata", "Gyruss"), Old("nachtmusik", "Mario Bros."), Old("kalinka", "Tetris"),
            Of("around the corner", "Pac-Man", "c5 g4 e4 g4 ab4 eb5 c5 b4 g4 d5 f5 e5 c#5 d5 a4 bb4 b4 c5"),
            Of("the first ladder", "Donkey Kong", "g4 c5 c5 e5 d5 c5 a4 g4 e4 f4 a4 d5 b4 g4 c5"),
            Of("they come in formation", "Galaga", "c5 d5 g5 e5 a5 f#5 g5 d5 b4 e5 c5 a4 f5 d5 bb4 c5 g4 b4 c5"),
            Of("a red car and the sea", "Out Run", "a4 c#5 e5 f#5 c#5 d5 b5 a5 f#5 e5 b4 d5 c#5 g#4 a4 f#4 b4 e5 d5 g#4 a4"),
            Of("two small dragons", "Bubble Bobble", "e5 c5 f5 d5 g5 e5 a4 c5 b4 g4 d5 f5 e5 a5 g5 d5 f5 b4 c5"),
            Of("a very small tank", "Metal Slug", "g4 g4 c5 b4 c5 eb5 d5 g4 ab4 c5 f5 eb5 d5 b4 g4 c5"),
        ],
        ["dos"] =
        [
            Old("greensleeves", "King's Quest"), Old("swanlake", "Loom"), Old("danube", "Elite"), Old("cancan", "Lemmings"),
            Of("the door opens", "Doom", "e4 e4 g4 e4 bb4 a4 e4 f4 e4 b4 c5 bb4 g4 f#4 a4 eb4 e4"),
            Of("a tavern on the island", "The Secret of Monkey Island", "a4 c5 e5 d5 a4 b4 d5 c5 g4 e4 f4 a4 c5 e5 g5 f5 d5 b4 e5 g#4 a4"),
            Of("the base is ready", "Command & Conquer", "d4 f4 g4 ab4 g4 d4 c5 d5 bb4 g4 f4 ab4 a4 c5 d5 f4 d4"),
            Of("sunglasses on", "Duke Nukem 3D", "e4 g4 f#4 e4 bb4 b4 d5 b4 g4 a4 f4 f#4 c5 b4 g4 d#4 e4"),
            Of("ships in the fog", "Warcraft II", "d4 g4 bb4 a4 d5 c5 bb4 f4 g4 eb4 g4 c5 d5 f#4 a4 bb4 c5 g4"),
            Of("a pogo stick on Mars", "Commander Keen", "f4 a4 d5 c5 a4 bb4 g4 e4 c5 b4 c5 eb5 d5 bb4 f5 e5 g4 a4 f4"),
            Of("a light in the cornfield", "X-COM", "c4 eb4 b3 c4 gb4 f4 c4 ab4 g4 d4 eb4 a4 ab4 e4 f4 b3 c4"),
        ],
        ["mac"] =
        [
            Old("toccata", "Dark Castle"), Old("yankee", "The Oregon Trail"), Old("swanlake", "Loom"), Old("cancan", "Lemmings"),
            Of("an empty library", "Myst", "d4 a4 g#4 d5 c5 f4 e4 bb4 a4 c#4 g4 f4 d4 a4 e5 d5 a4 c#5 d4"),
            Of("the lights of the ship go out", "Marathon", "e4 b4 d5 a4 c5 g4 b4 f#4 g4 e5 d5 g5 f#5 b4 c5 a4 d5 b4 e4"),
            Of("a mayor who likes jazz", "SimCity 2000", "c5 eb5 g5 bb5 a5 g5 e5 c5 d5 f5 ab5 g5 d5 b4 e5 eb5 d5 bb4 a4 g4 c5"),
            Of("an hour in the palace", "Prince of Persia", "a4 bb4 c#5 d5 e5 d5 bb4 c#5 a4 g4 bb4 a4 f4 e4 g4 a4 d5 f5 e5 c#5 d5"),
            Of("a shuttle of one's own", "Escape Velocity", "g4 d5 a5 g5 e5 c5 f5 d5 a4 bb4 f5 e5 c5 g4 a4 c5 b4 d5 g4"),
            Of("on the trail", "Where in the World Is Carmen Sandiego?", "e4 g4 b4 d5 c#5 a4 g4 bb4 a4 e4 c5 b4 f#4 a4 d#5 e5 g5 f#5 b4 e4"),
        ],
    };

    private static Tune Old(string tune, string game) => Known[tune] with { Game = game };

    /// <summary>Reads notes such as "c#5 bb4", and lifts or lowers all of them into the middle of what there is.</summary>
    private static Tune Of(string name, string game, string notes)
    {
        var all = notes.Split(' ').Select(n => "c d ef g a b".IndexOf(n[0]) + (n.Length < 3 ? 0 : n[1] == '#' ? 1 : -1) + (n[^1] - '0' + 1) * 12).ToArray();
        var by = (Low + High) / 2 - (all.Min() + all.Max()) / 2;
        return new(name, game, [.. all.Select(n => n + by)]);
    }

    /// <summary>All that a console may sing.</summary>
    public static IReadOnlyList<Tune> For(string console) => Games.GetValueOrDefault(console) ?? Games["gb"];

    // ---- One after the other ----

    private readonly Dictionary<string, Queue<Tune>> _next = [];
    private readonly Dictionary<string, Tune> _last = [];
    private Tune? _now;
    private int _at;

    public Tune? Now => _now;

    /// <summary>Somebody comes to a console: another tune, and none a second time before all of them were heard.</summary>
    public void Enter(string console)
    {
        if (!_next.TryGetValue(console, out var next)) _next[console] = next = [];
        if (next.Count == 0)
        {
            var all = For(console).ToArray();
            chance.Shuffle(all);
            if (all.Length > 1 && _last.GetValueOrDefault(console) == all[0]) (all[0], all[^1]) = (all[^1], all[0]);
            foreach (var t in all) next.Enqueue(t);
        }
        (_now, _at) = (_last[console] = next.Dequeue(), 0);
    }

    /// <summary>The next note, and after the last one the first again.</summary>
    public int Note() => _now is { } t ? t.Notes[_at++ % t.Notes.Length] : (Low + High) / 2;
}
