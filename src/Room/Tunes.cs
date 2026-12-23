namespace VibeCast.Retro.Room;

/// <summary>A melody without its rhythm, for that comes from whoever walks along the shelf.</summary>
/// <param name="Notes">As they are heard, 69 is the A of a tuning fork.</param>
internal sealed record Tune(string Name, int[] Notes);

/// <summary>
/// What the games of a console sing while somebody goes along them: every step is the next note of a tune from one of its games. Each time somebody
/// comes to a console it is another one. All of these are old: folk songs, and music of composers whose works belong to everybody by now. Many games
/// used them, and only those are here, for music that was written for a game belongs to somebody.
/// </summary>
internal sealed class Tunes(Random chance)
{
    /// <summary>The lowest and the highest note there is. All of them are made before they are needed.</summary>
    public const int Low = 65, High = 89;

    // ---- The melodies ----

    private static readonly Dictionary<string, Tune> Known = new()
    {
        ["korobeiniki"] = Of("Korobeiniki", "e5 b4 c5 d5 c5 b4 a4 a4 c5 e5 d5 c5 b4 b4 c5 d5 e5 c5 a4 a4 d5 f5 a5 g5 f5 e5 c5 e5 d5 c5 b4 b4 c5 d5 e5 c5 a4 a4"),
        ["sugarplum"] = Of("Tchaikovsky, Dance of the Sugar Plum Fairy", "g5 e5 g5 f#5 d#5 e5 d5 d5 d5 c#5 c#5 c#5 c5 c5 c5 b4 e5 c5 e5 b4"),
        ["toreador"] = Of("Bizet, Toreador Song", "c5 d5 c5 a4 a4 a4 g4 a4 bb4 a4 bb4 g4 c5 a4 f4 d4 g4 c4"),
        ["habanera"] = Of("Bizet, Habanera", "d5 c#5 c5 c5 c5 b4 bb4 a4 a4 g#4 g4 f4 g4 f4 e4 f4 g4 f4 e4 d4"),
        ["valkyries"] = Of("Wagner, Ride of the Valkyries", "b4 f#4 b4 d5 b4 d5 b4 d5 f#5 d5 f#5 d5 f#5 a5 a4 d5 a4 d5 f#5"),
        ["sakura"] = Of("Sakura Sakura", "a4 a4 b4 a4 a4 b4 a4 b4 c5 b4 a4 b4 a4 f4 e4 c4 e4 f4 e4 e4 c4 b3 a4 b4 c5 b4 a4 b4 a4 f4 e4 c4 e4 f4 e4 e4 c4 b3"),
        ["marseillaise"] = Of("La Marseillaise", "d4 d4 d4 g4 g4 a4 a4 d5 b4 g4 g4 b4 g4 e4 c5 a4 f#4 g4 g4 a4 b4 b4 b4 c5 b4 b4 a4 a4 b4 c5 c5 c5 d5 c5 b4"),
        ["cancan"] = Of("Offenbach, Can-Can", "c5 d5 f5 e5 d5 g5 g5 g5 a5 e5 f5 d5 d5 d5 f5 e5 d5 c5 c6 b5 a5 g5 f5 e5 d5"),
        ["turca"] = Of("Mozart, Turkish March", "b4 a4 g#4 a4 c5 d5 c5 b4 c5 e5 f5 e5 d#5 e5 b5 a5 g#5 a5 b5 a5 g#5 a5 c6"),
        ["mountain"] = Of("She'll Be Coming 'Round the Mountain", "d4 e4 g4 g4 g4 g4 e4 d4 b3 d4 g4 g4 a4 b4 b4 b4 b4 d5 b4 a4 g4 a4 d5 c5 b4 b4 b4 b4 a4 g4 g4 g4 e4 e4 e4 e4"),
        ["london"] = Of("London Bridge Is Falling Down", "g4 a4 g4 f4 e4 f4 g4 d4 e4 f4 e4 f4 g4 g4 a4 g4 f4 e4 f4 g4 d4 g4 e4 c4"),
        ["swanlake"] = Of("Tchaikovsky, Swan Lake", "f#5 b4 c#5 d5 e5 f#5 d5 f#5 d5 f#5 b4 d5 b4 g4 d5 b4"),
        ["pachelbel"] = Of("Pachelbel, Canon in D", "f#5 e5 d5 c#5 b4 a4 b4 c#5 d5 c#5 b4 a4 g4 f#4 g4 e4 d4 f#4 a4 g4 f#4 d4 f#4 e4 d4 b3 d4 a4 g4 b4 a4 g4"),
        ["nachtmusik"] = Of("Mozart, Eine kleine Nachtmusik", "g4 d4 g4 d4 g4 d4 g4 b4 d5 c5 a4 c5 a4 c5 a4 f#4 a4 d4"),
        ["minuet"] = Of("Petzold, Minuet in G", "d5 g4 a4 b4 c5 d5 g4 g4 e5 c5 d5 e5 f#5 g5 g4 g4 c5 d5 c5 b4 a4 b4 c5 b4 a4 g4 f#4 g4 a4 b4 g4 a4"),
        ["toccata"] = Of("Bach, Toccata and Fugue in D minor", "a5 g5 a5 g5 f5 e5 d5 c#5 d5 a4 g4 a4 e4 f4 c#4 d4"),
        ["moonlight"] = Of("Beethoven, Moonlight Sonata", "g#4 c#5 e5 g#4 c#5 e5 g#4 c#5 e5 g#4 c#5 e5 a4 c#5 e5 a4 c#5 e5 a4 d5 f#5 a4 d5 f#5 g#4 c5 f#5 g#4 c#5 e5 g#4 c#5 d#5 f#4 c5 d#5 e4 g#4 c#5"),
        ["elise"] = Of("Beethoven, Für Elise", "e5 d#5 e5 d#5 e5 b4 d5 c5 a4 c4 e4 a4 b4 e4 g#4 b4 c5 e4 e5 d#5 e5 d#5 e5 b4 d5 c5 a4 c4 e4 a4 b4 e4 c5 b4 a4"),
        ["joy"] = Of("Beethoven, Ode to Joy", "e4 e4 f4 g4 g4 f4 e4 d4 c4 c4 d4 e4 e4 d4 d4 e4 e4 f4 g4 g4 f4 e4 d4 c4 c4 d4 e4 d4 c4 c4"),
        ["fifth"] = Of("Beethoven, Symphony No. 5", "g4 g4 g4 eb4 f4 f4 f4 d4 g4 g4 g4 eb4 ab4 ab4 ab4 g4 eb5 eb5 eb5 c5 g4 g4 g4 d4 ab4 ab4 ab4 g4 f5 f5 f5 d5"),
        ["mountainking"] = Of("Grieg, In the Hall of the Mountain King", "b3 c#4 d4 e4 f#4 d4 f#4 f4 c#4 f4 e4 c4 e4 b3 c#4 d4 e4 f#4 d4 f#4 b4 a4 f#4 d4 f#4 a4"),
        ["tell"] = Of("Rossini, William Tell Overture", "d4 d4 d4 d4 d4 d4 g4 a4 b4 d4 d4 d4 d4 d4 g4 b4 b4 a4 f#4 d4"),
        ["bumblebee"] = Of("Rimsky-Korsakov, Flight of the Bumblebee", "e6 d#6 d6 c#6 d6 c#6 c6 b5 c6 b5 a#5 a5 g#5 g5 f#5 f5 e5 d#5 d5 c#5 d5 c#5 c5 b4"),
        ["newworld"] = Of("Dvořák, From the New World", "e4 g4 g4 e4 d4 c4 d4 e4 g4 e4 d4 e4 g4 g4 e4 d4 c4 d4 e4 d4 c4 c4"),
        ["swanee"] = Of("Foster, Old Folks at Home", "e5 d5 c5 e5 d5 c5 c6 a5 c6 g5 e5 c5 d5 e5 d5 c5 e5 d5 c5 c6 a5 c6 g5 e5 c5 d5 d5 c5"),
        ["susanna"] = Of("Foster, Oh! Susanna", "c5 d5 e5 g5 g5 a5 g5 e5 c5 d5 e5 e5 d5 c5 d5 c5 d5 e5 g5 g5 a5 g5 e5 c5 d5 e5 e5 d5 d5 c5"),
        ["greensleeves"] = Of("Greensleeves", "a4 c5 d5 e5 f5 e5 d5 b4 g4 a4 b4 c5 a4 a4 g#4 a4 b4 g#4 e4 a4 c5 d5 e5 f5 e5 d5 b4 g4 a4 b4 c5 b4 a4 g#4 f#4 g#4 a4 a4"),
        ["turkey"] = Of("Turkey in the Straw", "b4 a4 g4 a4 g4 d4 b3 c4 d4 e4 d4 b3 d4 g4 a4 b4 b4 b4 a4 g4 a4"),
        ["battlehymn"] = Of("Battle Hymn of the Republic", "g4 g4 g4 f4 e4 g4 c5 d5 e5 e5 e5 d5 c5 c5 b4 a4 a4 a4 b4 c5 b4 c5 a4 g4 a4 g4 e4 g4"),
        ["auld"] = Of("Auld Lang Syne", "c4 f4 f4 f4 a4 g4 f4 g4 a4 f4 f4 a4 c5 d5 d5 c5 a4 a4 f4 g4 f4 g4 a4 f4 d4 d4 c4 f4"),
        ["godsave"] = Of("My Country, 'Tis of Thee", "g4 g4 a4 f#4 g4 a4 b4 b4 c5 b4 a4 g4 a4 g4 f#4 g4"),
        ["saints"] = Of("When the Saints Go Marching In", "c4 e4 f4 g4 c4 e4 f4 g4 c4 e4 f4 g4 e4 c4 e4 d4 e4 e4 d4 c4 c4 e4 g4 g4 f4 e4 f4 g4 e4 c4 d4 c4"),
        ["spring"] = Of("Vivaldi, Spring", "e5 g#5 g#5 g#5 f#5 e5 b5 b5 a5 g#5 g#5 g#5 f#5 e5 b5 b5 a5 g#5 a5 b5 a5 g#5 f#5"),
        ["danube"] = Of("Strauss, The Blue Danube", "d4 d4 f#4 a4 a4 a5 a5 f#5 f#5 d4 d4 f#4 a4 a4 a5 a5 g5 g5 c#4 c#4 e4 b4 b4 b5 b5 g5 g5 c#4 c#4 e4 b4 b4 b5 b5 f#5 f#5"),
        ["yankee"] = Of("Yankee Doodle", "c5 c5 d5 e5 c5 e5 d5 g4 c5 c5 d5 e5 c5 b4 c5 c5 d5 e5 f5 e5 d5 c5 b4 g4 a4 b4 c5 c5"),
        ["jupiter"] = Of("Holst, Jupiter", "e4 g4 a4 c5 b4 g4 c5 d5 c5 b4 a4 b4 a4 g4 e4 e4 g4 a4 c5 b4 g4 c5 d5 e5 e5 e5 d5 c5 d5 c5 g4"),
        ["nocturne"] = Of("Chopin, Nocturne in E flat", "bb4 g5 f5 g5 f5 eb5 bb4 g5 c5 c6 g5 bb5 ab5 g5 f5"),
        ["prelude"] = Of("Bach, Prelude in C", "c4 e4 g4 c5 e5 g4 c5 e5 c4 d4 a4 d5 f5 a4 d5 f5 b3 d4 g4 d5 f5 g4 d5 f5 c4 e4 g4 c5 e5 g4 c5 e5 c4 e4 a4 e5 a5 a4 e5 a5 c4 d4 f#4 a4 d5 f#4 a4 d5 b3 d4 g4 d5 g5 g4 d5 g5"),
        ["twinkle"] = Of("Twinkle, Twinkle, Little Star", "c4 c4 g4 g4 a4 a4 g4 f4 f4 e4 e4 d4 d4 c4 g4 g4 f4 f4 e4 e4 d4 g4 g4 f4 f4 e4 e4 d4"),
        ["bingo"] = Of("Bingo", "d4 g4 g4 d4 d4 e4 e4 d4 d4 g4 g4 a4 a4 b4 g4 b4 b4 c5 c5 c5 a4 a4 b4 b4 b4 g4 g4 a4 a4 a4 g4 f#4 d4 e4 f#4 g4"),
        ["spider"] = Of("Itsy Bitsy Spider", "g4 c5 c5 c5 d5 e5 e5 e5 d5 c5 d5 e5 c5 e5 e5 f5 g5 g5 f5 e5 f5 g5 e5 c5 c5 d5 e5 e5 d5 c5 d5 e5 c5"),
        ["entertainer"] = Of("Joplin, The Entertainer", "d4 d#4 e4 c5 e4 c5 e4 c5 c5 d5 d#5 e5 c5 d5 e5 b4 d5 c5"),
        ["grace"] = Of("Amazing Grace", "d4 g4 b4 g4 b4 a4 g4 e4 d4 d4 g4 b4 g4 b4 a4 d5 b4 d5 b4 d5 b4 g4 d4 e4 g4 g4 e4 d4 d4 g4 b4 g4 b4 a4 g4"),
        ["jingle"] = Of("Jingle Bells", "e4 e4 e4 e4 e4 e4 e4 g4 c4 d4 e4 f4 f4 f4 f4 f4 e4 e4 e4 e4 d4 d4 e4 d4 g4"),
        ["fugue"] = Of("Bach, Little Fugue in G minor", "g4 d5 bb4 a4 g4 bb4 a4 g4 f#4 a4 d4 g4 d4 a4 d4 bb4 a4 g4 a4 d4 g4 d4 g4 a4 d4 a4 bb4 a4 g4 a4 d4"),
        ["sailor"] = Of("Drunken Sailor", "a4 a4 a4 a4 a4 a4 a4 d4 f4 a4 g4 g4 g4 g4 g4 g4 g4 c4 e4 g4 a4 a4 a4 a4 a4 a4 a4 b4 c5 d5 c5 a4 g4 e4 d4 d4"),
        ["funeral"] = Of("Chopin, Funeral March", "a4 a4 a4 a4 c5 b4 b4 a4 a4 g#4 a4"),
        ["kalinka"] = Of("Kalinka", "e5 d5 b4 c5 d5 b4 c5 d5 c5 b4 a4"),
    };

    /// <summary>Which of them belong to a console, and the game that had each of them there.</summary>
    internal static readonly Dictionary<string, (string Tune, string Game)[]> Games = new()
    {
        ["nes"] = [("sugarplum", "Tetris"), ("toreador", "Tetris"), ("kalinka", "Tetris of Tengen"), ("valkyries", "Punch-Out!!"), ("marseillaise", "Punch-Out!!"), ("sakura", "Punch-Out!!"), ("nachtmusik", "Mario Bros."), ("bumblebee", "Donkey Kong 3"), ("toccata", "The Battle of Olympus"), ("fifth", "Crash 'n the Boys"), ("spring", "Crash 'n the Boys"), ("pachelbel", "Might and Magic"), ("godsave", "StarTropics"), ("auld", "Ghostbusters II"), ("cancan", "Little Ninja Brothers"), ("joy", "Die Hard"), ("danube", "Elite"), ("turca", "Captain Comic")],
        ["snes"] = [("korobeiniki", "Tetris & Dr. Mario"), ("newworld", "EarthBound"), ("saints", "Star Fox"), ("entertainer", "Donkey Kong Country 2"), ("turca", "Final Fantasy V"), ("twinkle", "Mario Paint"), ("moonlight", "Earthworm Jim 2"), ("cancan", "Lemmings"), ("valkyries", "King Arthur's World"), ("joy", "The Hunt for Red October"), ("mountainking", "The Ren & Stimpy Show"), ("tell", "Gokujou Parodius"), ("bumblebee", "Gokujou Parodius"), ("toreador", "Gokujou Parodius"), ("sakura", "Gokujou Parodius"), ("yankee", "Gokujou Parodius"), ("minuet", "Jikkyou Oshaberi Parodius")],
        ["n64"] = [("korobeiniki", "The New Tetris"), ("kalinka", "The New Tetris"), ("toccata", "Donkey Kong 64"), ("bumblebee", "Robotron 64"), ("moonlight", "Shadow Man")],
        ["genesis"] = [("moonlight", "Earthworm Jim 2"), ("toccata", "Fantasia"), ("joy", "Olympic Gold"), ("bumblebee", "Aero the Acro-Bat"), ("sailor", "Pirates! Gold"), ("jingle", "James Pond 2"), ("cancan", "Pac-Attack"), ("turca", "Lemmings"), ("london", "Lemmings"), ("mountain", "Lemmings")],
        ["sms"] = [("cancan", "Lemmings"), ("turca", "Lemmings"), ("london", "Lemmings"), ("mountain", "Lemmings"), ("jingle", "James Pond 2")],
        ["gg"] = [("cancan", "Pac-Attack"), ("joy", "Pengo"), ("turca", "Lemmings"), ("london", "Lemmings"), ("mountain", "Lemmings")],
        ["gb"] = [("korobeiniki", "Tetris"), ("toreador", "Tetris"), ("cancan", "Super Mario Land"), ("moonlight", "Dr. Franken"), ("prelude", "Dr. Franken"), ("mountainking", "Tiny Toon Adventures"), ("danube", "Game Boy Camera"), ("fifth", "Game Boy Camera"), ("turca", "Lemmings"), ("london", "Lemmings")],
        ["gbc"] = [("korobeiniki", "Tetris"), ("danube", "Game Boy Camera"), ("cancan", "Lemmings"), ("turca", "Lemmings"), ("london", "Lemmings"), ("mountain", "Lemmings")],
        ["gba"] = [("korobeiniki", "Tetris Worlds"), ("toccata", "Phoenix Wright: Justice for All"), ("fifth", "Mother 3"), ("mountainking", "Manic Miner"), ("jingle", "Jumping Barnabe")],
        ["psx"] = [("moonlight", "Resident Evil"), ("susanna", "Final Fantasy VII"), ("grace", "Wild 9"), ("tell", "Point Blank"), ("danube", "Gex: Enter the Gecko"), ("bumblebee", "Return Fire"), ("mountainking", "Return Fire"), ("valkyries", "Return Fire"), ("habanera", "Sexy Parodius"), ("elise", "Sexy Parodius"), ("nachtmusik", "Sexy Parodius"), ("fifth", "Sexy Parodius"), ("cancan", "Lemmings"), ("turca", "Lemmings"), ("london", "Lemmings"), ("mountain", "Lemmings"), ("pachelbel", "Lemmings")],
        ["gc"] = [("nachtmusik", "Dance Dance Revolution: Mario Mix"), ("turca", "Dance Dance Revolution: Mario Mix"), ("toreador", "Dance Dance Revolution: Mario Mix"), ("swanee", "Dance Dance Revolution: Mario Mix"), ("twinkle", "Dance Dance Revolution: Mario Mix"), ("bingo", "Donkey Konga"), ("spider", "Donkey Konga"), ("moonlight", "Resident Evil"), ("danube", "Barnyard"), ("valkyries", "Barnyard"), ("jingle", "The Polar Express")],
        ["ps2"] = [("danube", "Crash Twinsanity"), ("bumblebee", "Crash Twinsanity"), ("elise", "Dance Dance Revolution Extreme"), ("spring", "Dance Dance Revolution Extreme"), ("valkyries", "Barnyard"), ("jingle", "The Polar Express")],
        ["xbox"] = [("danube", "Crash Twinsanity"), ("bumblebee", "Crash Twinsanity"), ("moonlight", "Return to Castle Wolfenstein"), ("elise", "Return to Castle Wolfenstein")],
        ["x360"] = [("jupiter", "Catherine"), ("fugue", "Catherine"), ("tell", "Catherine"), ("nocturne", "Eternal Sonata"), ("newworld", "Catherine"), ("funeral", "Catherine"), ("joy", "Peggle")],
        ["ps3"] = [("jupiter", "Catherine"), ("fugue", "Catherine"), ("tell", "Catherine"), ("nocturne", "Eternal Sonata"), ("newworld", "Catherine"), ("funeral", "Catherine"), ("joy", "Peggle")],
        ["arcade"] = [("toccata", "Gyruss"), ("nachtmusik", "Mario Bros."), ("yankee", "Frogger"), ("susanna", "Kangaroo"), ("kalinka", "Tetris")],
        // No list says which games had any of them here. These are only well known.
        ["wii"] = [("nachtmusik", ""), ("turca", ""), ("twinkle", ""), ("joy", ""), ("spring", ""), ("nocturne", "")],
        ["wiiu"] = [("elise", ""), ("joy", ""), ("turca", ""), ("entertainer", ""), ("jingle", "")],
        ["dc"] = [("bumblebee", ""), ("mountainking", ""), ("danube", ""), ("jupiter", ""), ("spring", "")],
        ["dos"] = [("greensleeves", "King's Quest"), ("turkey", "King's Quest"), ("sailor", "King's Quest III"), ("swanlake", "Loom"), ("moonlight", "Thexder"), ("danube", "Elite"), ("valkyries", "Full Throttle"), ("mountainking", "Manic Miner"), ("marseillaise", "Civilization"), ("battlehymn", "Civilization"), ("joy", "Civilization"), ("cancan", "Lemmings"), ("turca", "Lemmings"), ("london", "Lemmings"), ("mountain", "Lemmings")],
        ["mac"] = [("toccata", "Dark Castle"), ("yankee", "The Oregon Trail"), ("swanlake", "Loom"), ("pachelbel", "Anyone for Cards?"), ("marseillaise", "Civilization"), ("battlehymn", "Civilization"), ("joy", "Civilization"), ("cancan", "Lemmings"), ("turca", "Lemmings"), ("london", "Lemmings"), ("mountain", "Lemmings")],
    };

    /// <summary>Reads notes such as "c#5 bb4", and lifts or lowers all of them into the middle of what there is.</summary>
    private static Tune Of(string name, string notes)
    {
        var all = notes.Split(' ').Select(n => "c d ef g a b".IndexOf(n[0]) + (n.Length < 3 ? 0 : n[1] == '#' ? 1 : -1) + (n[^1] - '0' + 1) * 12).ToArray();
        var by = (Low + High) / 2 - (all.Min() + all.Max()) / 2;
        return new(name, [.. all.Select(n => n + by)]);
    }

    /// <summary>All that a console may sing.</summary>
    public static IReadOnlyList<Tune> For(string console) => [.. (Games.GetValueOrDefault(console) ?? Games["gb"]).Select(g => Known[g.Tune])];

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
