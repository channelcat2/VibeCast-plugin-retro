using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>What was chosen for one game. Null everywhere means what fits the game by itself.</summary>
internal sealed class GameSettings
{
    public GameSettings Copy() => (GameSettings)MemberwiseClone();
    public FilterChoice? Filter { get; set; }
    /// <summary>"off", "match" for the sound that belongs to the picture, or the name of a sound filter.</summary>
    public string? Sound { get; set; }
    /// <summary>How its sound is spread over the speakers.</summary>
    public SoundChoice? Mode { get; set; }
    /// <summary>The surround of the game itself: one of those in <see cref="Around"/>.</summary>
    public string? Surround { get; set; }
    /// <summary>"tv", "square" or "whole".</summary>
    public string? Shape { get; set; }
    public bool? AllLines { get; set; }
    /// <summary>"pad", "mouse", and for the second port also "multitap" or "scope".</summary>
    public string? Port1 { get; set; }
    public string? Port2 { get; set; }
    /// <summary>For the Wii, what the right stick does: one of <see cref="VibeCast.Retro.Remote.Uses"/>. For DOS see <see cref="DosMouse"/>.</summary>
    public string? Aim { get; set; }
    public int? Ahead { get; set; }
    public int? Sharper { get; set; }
    public int? Faster { get; set; }
    public bool? NoFlicker { get; set; }
    public bool? Blend { get; set; }
    /// <summary>For the Game Boy, one of <see cref="Fit.Shades"/>.</summary>
    public string? Shades { get; set; }
    /// <summary>Colours at full strength, not as pale as a handheld showed them.</summary>
    public bool? Vivid { get; set; }
    /// <summary>For the Nintendo 64, "memory" or "rumble": what is plugged into the controller.</summary>
    public string? Pak { get; set; }
    public int? Volume { get; set; }
    /// <summary>For DOS, the program that starts, and how fast its PC is.</summary>
    public string? Program { get; set; }
    public string? Speed { get; set; }
    /// <summary>For DOS, the sound card in its PC: one of <see cref="SoundCard"/>.</summary>
    public string? Card { get; set; }
    /// <summary>For the Macintosh: "plus" or "ii", the id of the disk it starts from, and what the arrows of a remote are, which DOS has too: one of <see cref="RemotePointer"/>.</summary>
    public string? Machine { get; set; }
    public string? System { get; set; }
    public string? Remote { get; set; }
    /// <summary>How fast a remote moves the mouse of a computer: "slow", "fast", or null for what suits most games.</summary>
    public string? Pointer { get; set; }
    /// <summary>For the PlayStation, whether it starts with the console's own intro. Null for what counts for all games.</summary>
    public bool? Intro { get; set; }
    /// <summary>For the Wii U, which of its two screens are shown: one of <see cref="WiiU.Screens"/>.</summary>
    public string? Screens { get; set; }

    [JsonIgnore] public bool Empty => Filter is null && Sound is null && Mode is null && Surround is null && Shape is null && AllLines is null && Port1 is null && Port2 is null && Ahead is null && Sharper is null && Faster is null && NoFlicker is null && Blend is null && Shades is null && Vivid is null && Pak is null && Volume is null && Intro is null && Program is null && Card is null && Speed is null && Machine is null && System is null && Remote is null && Pointer is null && Screens is null && Aim is null;
}

/// <summary>How far a picture filter reaches.</summary>
internal enum FilterScope { Game, Console, Screen }

/// <summary>What is remembered about one game.</summary>
internal sealed class GameRecord
{
    public DateTime? Played { get; set; }
    public long Seconds { get; set; }
    public bool Favourite { get; set; }
    /// <summary>It was heard that this game hides surround in its stereo sound, see <see cref="Around"/>.</summary>
    public bool? Surround { get; set; }
    public GameSettings Settings { get; set; } = new();
    /// <summary>The black edges of its picture, see <see cref="Retro.Edges"/>. Null while they aren't known.</summary>
    public float[]? Edges { get; set; }
    /// <summary>How many leaves of its manual lay at the left when somebody last read it, and the same for a guide of their own that is a PDF.</summary>
    public int? ManualLeaf { get; set; }
    public int? GuideLeaf { get; set; }
    /// <summary>Where they last were in the guide on the web, and in one of their own.</summary>
    public GuidePlace? Guide { get; set; }
    public GuidePlace? OwnGuide { get; set; }
    /// <summary>The guide on the web was read last, and not the one beside the game.</summary>
    public bool? GuideOnline { get; set; }
    /// <summary>It goes on with the saves of everybody on the VibeCast server. Null for what counts for all games.</summary>
    public bool? Together { get; set; }
    /// <summary>The shared save it goes on with: the id of the server, a slash and its own. Null for one's own saves.</summary>
    public string? Shared { get; set; }
}

/// <summary>
/// Everything the plugin remembers, in settings.json of its data folder. What is [Personal] is that of the profile in use. The first profile has its own
/// in the same file, and each other one in a file in its own folder, of which only that is read.
/// </summary>
internal sealed class RetroSettings
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Converters = { new JsonStringEnumConverter() } };
    private readonly Lock _writing = new();
    private string? _file;

    public string? Folder { get; set; }
    public bool Covers { get; set; } = true;
    /// <summary>The games of the VibeCast server are in the list, when there is one.</summary>
    public bool Shared { get; set; } = true;
    /// <summary>How many GB of them may stay on this PC. Null for all.</summary>
    public int? SharedRoom { get; set; } = 50;
    /// <summary>How fast games went to the server the last time, in bytes a second.</summary>
    public double? CopySpeed { get; set; }
    /// <summary>How many GB discs may take that were unpacked from archives. Null for any number.</summary>
    public int? DiscRoom { get; set; } = 20;
    /// <summary>Those that were downloaded to stay, by <see cref="Game.Id"/>.</summary>
    public HashSet<string> Kept { get; set; } = [];
    /// <summary>What <see cref="GameRecord.Together"/> is for games without a choice.</summary>
    [Personal] public bool SavesTogether { get; set; }
    /// <summary>Whoever used this VibeCast last on the server, for when that is away.</summary>
    [Personal] public string? Person { get; set; }
    /// <summary>The server that was seen to know <see cref="Shares"/>, for when it is away. Until then games go on with the one set of everybody.</summary>
    [Personal] public string? ShareServer { get; set; }
    /// <summary>The folder below "people" with the saves of a profile that isn't the first one, once it is decided.</summary>
    [Personal] public string? SavesIn { get; set; }
    /// <summary>The person who has the saves in the folder "games", and the server that knows them.</summary>
    public string? SavesOf { get; set; }
    public string? SavesServer { get; set; }
    /// <summary>In a party everybody runs the game themselves, and only the buttons are shared. Off, it is streamed.</summary>
    [Personal] public bool Netplay { get; set; }
    /// <summary>Others in the party may go on with a streamed game on their PC when it is their turn.</summary>
    [Personal] public bool TakeOver { get; set; } = true;
    /// <summary>The people of a shared game are beside its picture, with what they press.</summary>
    [Personal] public bool Beside { get; set; } = true;
    public bool PadsMove { get; set; } = true;
    /// <summary>The characters of whoever is here walk around in the game room.</summary>
    [Personal] public bool Walkers { get; set; } = true;
    /// <summary>Games of the PlayStation start with the console's own intro, when its starting program is there.</summary>
    [Personal] public bool Intro { get; set; } = true;
    /// <summary>Controllers shake when a game wants it.</summary>
    [Personal] public bool Shakes { get; set; } = true;
    /// <summary>One of <see cref="MenuButton.Ways"/>: what opens the menu in a game, besides the button in the middle and Start with Select.</summary>
    [Personal] public string MenuWith { get; set; } = MenuButton.Back;
    /// <summary>How large the letters of game guides are, in percent.</summary>
    [Personal] public int GuideSize { get; set; } = 100;
    /// <summary>The first game since VibeCast was opened says how its menu opens.</summary>
    [Personal] public bool MenuHint { get; set; } = true;
    private bool _hinted;
    /// <summary>True for the game that says it now, so once. On the interface thread.</summary>
    public bool Hints() => MenuHint && !_hinted && (_hinted = true);
    /// <summary>Switches the screen to HDR for a game, so that the filter has light to spare.</summary>
    public bool Hdr { get; set; }
    /// <summary>How bright white is then, in nits.</summary>
    public int White { get; set; } = 250;
    /// <summary>For every game of a console without one of its own.</summary>
    [Personal] public FilterChoice Filter { get; set; } = new() { Filter = "crt", Preset = FirstLook };
    /// <summary>The preset of the picture tube that consoles begin with.</summary>
    internal const string FirstLook = "vivid";
    /// <summary>Which first look it began with. Before 1 that was a Trinitron, before 2 the living room television.</summary>
    [Personal] public int Looks { get; set; }
    /// <summary>The same for handhelds, which had no picture tube.</summary>
    [Personal] public FilterChoice Handheld { get; set; } = new() { Filter = "handheld" };
    /// <summary>The same for consoles made for flat screens.</summary>
    [Personal] public FilterChoice Flat { get; set; } = new();
    /// <summary>And for computers, which had a monitor with finer dots.</summary>
    [Personal] public FilterChoice Monitor { get; set; } = new() { Filter = "crt", Preset = "computer" };
    /// <summary>Consoles that have another one than the rest with their kind of screen, by <see cref="GameSystem.Id"/>.</summary>
    [Personal] public Dictionary<string, FilterChoice> ConsoleFilters { get; set; } = [];

    /// <summary>What counts for all consoles with the screen of this one.</summary>
    public FilterChoice ScreenFilter(GameSystem s) => s.Computer ? Monitor : s.Handheld ? Handheld : s.Flat ? Flat : Filter;
    private void ScreenFilter(GameSystem s, FilterChoice to) { if (s.Computer) Monitor = to; else if (s.Handheld) Handheld = to; else if (s.Flat) Flat = to; else Filter = to; }
    /// <summary>Both were looked at on the same kind of screen.</summary>
    public static bool SameScreen(GameSystem a, GameSystem b) => (a.Computer, a.Handheld, a.Flat) == (b.Computer, b.Handheld, b.Flat);

    /// <summary>What decides the filter of a game: its own, else that of its console, else that of the kind of screen.</summary>
    public FilterScope ScopeOf(Game g) => OwnFilter(g) is not null ? FilterScope.Game : ConsoleFilters.ContainsKey(g.Console.Id) ? FilterScope.Console : FilterScope.Screen;
    public FilterChoice? OwnFilter(Game g) => Games.GetValueOrDefault(g.Id)?.Settings.Filter;
    /// <summary>The filter at that place or, where there is none, at the next wider one.</summary>
    public FilterChoice FilterFor(Game g, FilterScope from = FilterScope.Game) =>
        (from == FilterScope.Game ? OwnFilter(g) : null) ?? (from != FilterScope.Screen ? ConsoleFilters.GetValueOrDefault(g.Console.Id) : null) ?? ScreenFilter(g.Console);

    /// <summary>Gives the filter this game has now to all that the scope says. Nothing narrower is left in its way for this game; others keep what is their own.</summary>
    public void SpreadFilter(Game g, FilterScope to)
    {
        var now = FilterFor(g).Copy();
        if (to == FilterScope.Game) { Of(g).Settings.Filter = now; return; }
        if (OwnFilter(g) is not null) Of(g).Settings.Filter = null;
        if (to == FilterScope.Console) { ConsoleFilters[g.Console.Id] = now; return; }
        ConsoleFilters.Remove(g.Console.Id);
        ScreenFilter(g.Console, now);
    }

    /// <summary>Takes away what decides now, so that the next wider choice counts. The widest one stays.</summary>
    public void DropFilter(Game g)
    {
        if (OwnFilter(g) is not null) Of(g).Settings.Filter = null;
        else ConsoleFilters.Remove(g.Console.Id);
    }

    /// <summary>The consoles and games that don't follow the choice this game follows, since they have their own.</summary>
    public (List<GameSystem> Consoles, List<Game> Games) Apart(Game g, IEnumerable<Game> all) => ScopeOf(g) switch
    {
        FilterScope.Game => ([], []),
        FilterScope.Console => ([], [.. all.Where(o => o.Console == g.Console && OwnFilter(o) is not null)]),
        _ => ([.. GameSystem.All.Where(s => SameScreen(s, g.Console) && ConsoleFilters.ContainsKey(s.Id))], [.. all.Where(o => SameScreen(o.Console, g.Console) && OwnFilter(o) is not null)]),
    };
    /// <summary>The console whose games are shown, or null for all.</summary>
    [Personal] public string? Shown { get; set; }
    /// <summary>How the games are shown: <see cref="GamesScreen.List"/> or <see cref="GamesScreen.Room"/>.</summary>
    [Personal] public string View { get; set; } = GamesScreen.Room;
    /// <summary>What is heard in the game room: one of <see cref="Room.Foley.Ways"/>.</summary>
    [Personal] public string RoomSound { get; set; } = Room.Foley.All;
    /// <summary>For a sound output, by its id: one of <see cref="Room.Output.Ways"/>. One that isn't here goes by what Windows says. Never changed, only replaced, for other threads look.</summary>
    public Dictionary<string, string> Headphones { get; set; } = [];
    public string? WearsOn(string output) => Headphones.GetValueOrDefault(output);
    /// <summary>The look of the game room: one of <see cref="Room.Skin.All"/>.</summary>
    [Personal] public string RoomSkin { get; set; } = Room.Skin.All[0].Id;
    [Personal] public string Sound { get; set; } = SoundFilter.Off;
    [Personal] public SoundChoice Mode { get; set; } = new();
    [Personal] public string Surround { get; set; } = Around.Auto;
    /// <summary>By the kind of controller. For one console only, its id follows after a slash.</summary>
    public Dictionary<string, Dictionary<Button, int[]>> Bindings { get; set; } = [];
    /// <summary>By <see cref="Game.Id"/>.</summary>
    [Personal] public Dictionary<string, GameRecord> Games { get; set; } = [];

    public static RetroSettings Load(string folder, Action<string> log)
    {
        var file = Path.Combine(folder, "settings.json");
        RetroSettings? s = null;
        try { if (File.Exists(file)) s = JsonSerializer.Deserialize<RetroSettings>(File.ReadAllText(file), Json); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            log($"settings.json can't be read: {e.Message}");
            try { File.Copy(file, file + ".bad", true); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        }
        s ??= new();
        // Whoever never changed the look has the one that consoles begin with now. Those of single games and consoles were chosen, and stay.
        if (s.Looks < 2 && s.Filter is { Filter: "crt", Values.Count: 0 } && (s.Filter.Preset == "tv" || s.Looks < 1 && s.Filter.Preset == "trinitron")) s.Filter = new() { Filter = "crt", Preset = FirstLook };
        s.Looks = 2;
        s._file = file;
        return s;
    }

    public GameRecord Of(Game g) => Games.TryGetValue(g.Id, out var r) ? r : Games[g.Id] = new();

    /// <summary>What belongs to the first profile while another one is in use, with the file of the one in use.</summary>
    private RetroSettings? _first;
    private string? _own;

    /// <summary>Another profile is in use from now on. On the interface thread.</summary>
    /// <param name="folder">Where that profile keeps its own, or null for the first one.</param>
    public void Use(string? folder, Action<string> log)
    {
        var own = folder is null ? null : Path.Combine(folder, "settings.json");
        if (own == _own) return;
        Save();
        if (_first is null) { _first = new() { _file = _file }; Copy(this, _first, true); }
        Copy(folder is null ? _first : Load(folder, log), this, true);
        _own = own;
        if (own is null) _first = null;
    }

    private static readonly System.Reflection.PropertyInfo[] All = [.. typeof(RetroSettings).GetProperties().Where(p => p.CanWrite && p.CanRead)];
    private static void Copy(RetroSettings from, RetroSettings to, bool personal)
    {
        foreach (var p in All) if (Attribute.IsDefined(p, typeof(PersonalAttribute)) == personal) p.SetValue(to, p.GetValue(from));
    }

    /// <summary>On the interface thread.</summary>
    public void Save()
    {
        if (_first is null) { Write(_file); return; }
        Copy(this, _first, false);
        _first.Write(_file);
        Write(_own);
    }

    private void Write(string? file)
    {
        if (file is null) return;
        var text = JsonSerializer.Serialize(this, Json);
        lock (_writing)
            try
            {
                File.WriteAllText(file + ".new", text);
                File.Move(file + ".new", file, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
