using System.IO;
using VibeCast.Core;
namespace VibeCast.Retro;

/// <summary>The lines of menus about one game: before it runs, and while it does.</summary>
internal static class GameMenu
{
    public const string Box = "M3 7L12 3L21 7V17L12 21L3 17Z M3 7L12 11L21 7 M12 11V21", Book = "M12 6C10 4.5 6.5 4 3 4.5V19C6.5 18.5 10 19 12 20.5C14 19 17.5 18.5 21 19V4.5C17.5 4 14 4.5 12 6Z M12 6V20.5";
    public const string Star = "M12 2.5L15 9L22 9.8L16.8 14.6L18.2 21.5L12 18L5.8 21.5L7.2 14.6L2 9.8L9 9Z";

    /// <summary>For a game in the list.</summary>
    /// <param name="play">Starts it from a saved place, or from the beginning with null. As a page of its own when this is not said.</param>
    /// <param name="swap">To the other way of showing the games, with its name.</param>
    /// <param name="hold">Takes its box into the hand, or with true its manual. Pages of their own when this is not said.</param>
    public static IEnumerable<MenuItem> For(Retro r, Game g, Action changed, Action<string?>? play = null, MenuItem? swap = null, Action<bool>? hold = null)
    {
        IEnumerable<MenuItem> Papers()
        {
            // In the room they are things, and otherwise a page.
            var how = hold is null ? Then.Leave : Then.Close;
            hold ??= reading => r.Host.Open(new BoxScreen(r, g, reading));
            // The manual lies in the box, so one line is enough for both.
            var manual = r.Papers.HasManual(g);
            if (Room.Kit.All.ContainsKey(g.Console.Id)) yield return new(manual ? "Box and manual" : "Look at the box", () => hold(false), how) { Icon = Box, Help = manual ? "Turn the box around, and read the booklet that is in it." : "From near by, and from all sides." };
            else if (manual) yield return new("Read the manual", () => hold(true), how) { Icon = Book, Help = "The booklet that came with the game." };
        }
        if (g.Theirs)
        {
            yield return new($"Suggest it to {r.Theirs.Host}", () => r.Theirs.Suggest(g)) { Icon = MenuIcons.Play, Help = $"{r.Theirs.Host} hosts the party and opens the games. Then everybody sees and plays it." };
            foreach (var i in Papers()) yield return i;
            if (swap is not null) yield return swap;
            if (r.Theirs.Turn is { } own) yield return own;
            yield break;
        }
        var then = play is null ? Then.Leave : Then.Close;
        play ??= slot => r.Host.Open(new PlayScreen(r, g, slot));
        var saves = r.Saves.Of(g);
        if (saves.When("auto") is not null) yield return new("Continue", () => play("auto"), then) { Icon = MenuIcons.Play, Help = "Where you left it." };
        yield return new(saves.When("auto") is null ? "Play" : "Start from the beginning", () => play(null), then) { Icon = saves.When("auto") is null ? MenuIcons.Play : MenuIcons.Restart, Help = "As if the console was just turned on. What the game itself has saved is there." };
        foreach (var i in Papers()) yield return i;
        if (swap is not null) yield return swap;
        if (r.Theirs.Turn is { } theirs) yield return theirs;
        if (Slots(saves).Any()) yield return new("Load a save", () => r.Host.Open(new SavesScreen(r, g, saves, play)), Then.Leave) { Icon = MenuIcons.Update };
        if (Whose(r, g, changed) is { } whose) yield return whose;
        yield return new("Favourite", () => { var rec = r.Settings.Of(g); rec.Favourite = !rec.Favourite; r.Settings.Save(); changed(); }, Then.Stay) { Icon = Star, On = () => r.Settings.Of(g).Favourite };
        if (FromServer(r, g, changed) is { } server) yield return server;
        yield return new("Settings of this game", () => { }) { Icon = MenuIcons.Settings, Help = "Its picture, its sound, and how the console is set up.", Sub = () => [Filter(r, g, null), Sound(r, g, null, card: g.Console.Id == Dos.Id ? Card(r, g) : null), .. Settings(r, g, null)] };
    }

    /// <summary>Brings a game of the VibeCast server here to stay, or takes it off this PC. Null for one's own.</summary>
    public static MenuItem? FromServer(Retro r, Game g, Action changed) => !r.Shared.Owns(g) ? null
        : r.Shared.Here(g) ? new("Remove from this PC", () => { r.Shared.Keep(g, false); changed(); }) { Icon = MenuIcons.Trash, Value = () => SharedScreen.Bytes(r.Shared.Size(g)), Help = $"It stays on {r.Shared.Title}, and is fetched again when you play it. Your saves stay." }
        : new("Download", () => { r.Shared.Keep(g, true); changed(); }) { Icon = MenuIcons.Update, Value = () => SharedScreen.Bytes(r.Shared.Size(g)), Help = "Brings it to this PC to stay. Without that, it is fetched when you play it." };

    /// <summary>The choice between one's own saves and those of everybody on the VibeCast server. Null without one.</summary>
    public static MenuItem? Whose(Retro r, Game g, Action changed)
    {
        if (!r.Saves.Offers(g)) return null;
        void Set(bool together) { r.Saves.Choose(g, together); changed(); }
        return new("Saves", () => { })
        {
            Icon = MenuIcons.Save, Value = () => r.Saves.Together(g) ? "Everybody's" : "Yours", Help = "Whether this game goes on with your own saves, or with those that everybody on the server shares.",
            Sub = () =>
            [
                new("Yours", () => Set(false), Then.Stay, !r.Saves.Together(g)) { Radio = true, Help = "Only you play on with these. They are also on every other VibeCast that you use." },
                new("Everybody's", () => Set(true), Then.Stay, r.Saves.Together(g)) { Radio = true, Help = $"Everybody on {r.Saves.Title} plays on with the same saves, from where the last one left the game. Your own stay as they are." },
                MenuItem.Heading("Which games"),
                new("Use this for every game", () => { r.Settings.SavesTogether = r.Saves.Together(g); Set(r.Settings.SavesTogether); foreach (var o in r.Settings.Games.Values) o.Together = null; r.Settings.Save(); changed(); }, Then.Stay)
                    { Icon = MenuIcons.Check, Value = () => r.Settings.SavesTogether == r.Saves.Together(g) && r.Settings.Games.Values.All(o => o.Together is null) ? "It is" : "" },
            ],
        };
    }

    public static IEnumerable<string> Slots(Saves s) => Enumerable.Range(1, Saves.Slots).Select(n => n.ToString()).Where(n => s.When(n) is not null);

    /// <summary>What a filter is called here. A preset of somebody's own can have any name, also one with "Off" or a comma in it.</summary>
    /// <param name="only">Just its preset, when it has one, for where there is little room.</param>
    public static string FilterName(IReadOnlyList<VideoFilter> all, FilterChoice c, string none = "Plain", bool only = false)
    {
        if (all.FirstOrDefault(f => f.Id == c.Filter) is not { } filter) return none;
        var name = FilterMenu.Describe(all, c);
        return only && name.StartsWith(filter.Name + ", ") ? name[(filter.Name.Length + 2)..] : name;
    }
    public static FilterChoice FilterOf(Retro r, Game g) =>
        Shown(r.Settings.FilterFor(g));
    private static FilterChoice Shown(FilterChoice c) => c is { Filter: not Retro.Plain } ? c : new();

    private static string SoundOf(Retro r, Game g) => r.Settings.Games.GetValueOrDefault(g.Id)?.Settings.Sound ?? r.Settings.Sound;
    /// <summary>The sound filter this game has now. Null for none.</summary>
    public static SoundFilter? SoundNow(Retro r, Game g) => SoundFilter.Of(SoundOf(r, g), FilterOf(r, g));
    public static string SoundName(string chosen) => chosen == SoundFilter.Match ? "Match picture filter" : SoundFilter.All.FirstOrDefault(f => f.Id == chosen)?.Name ?? "Off";

    /// <summary>How this game is spread over the speakers.</summary>
    public static SoundChoice ModeOf(Retro r, Game g) => r.Settings.Games.GetValueOrDefault(g.Id)?.Settings.Mode ?? r.Settings.Mode;

    /// <summary>The sound of this game, or of all: the filter and the mode in one menu.</summary>
    /// <param name="speakers">How many Windows has for it, or 0 when that isn't known.</param>
    /// <param name="card">The sound card of a game for DOS, see <see cref="Card"/>.</param>
    public static MenuItem Sound(Retro r, Game g, Action? changed, int speakers = 0, MenuItem? card = null)
    {
        void Done() { r.Settings.Save(); changed?.Invoke(); }
        GameSettings? Own() => r.Settings.Games.GetValueOrDefault(g.Id)?.Settings;
        return new("Sound", () => { })
        {
            Icon = MenuIcons.Sound, Value = () => SoundSaid(SoundNow(r, g)?.Name, ModeOf(r, g)),
            Help = "Sound filter and surround mode. " + (changed is null ? "Changes apply only to this game." : "After a change, the last few seconds play again."),
            Sub = () => SoundLines(() => SoundOf(r, g), id => { r.Settings.Of(g).Settings.Sound = id; Done(); }, () => FilterOf(r, g),
                    () => ModeOf(r, g), c => { r.Settings.Of(g).Settings.Mode = c; Done(); }, speakers)
                .Concat(card is null ? [] : [card])
                .Append(MenuItem.Heading("Apply to"))
                .Append(new("All games", () =>
                {
                    (r.Settings.Sound, r.Settings.Mode) = (SoundOf(r, g), ModeOf(r, g));
                    var own = r.Settings.Of(g).Settings;
                    (own.Sound, own.Mode) = (null, null);
                    Done();
                }, Then.Stay)
                    { Icon = MenuIcons.Check, Help = "Uses this sound filter and mode for all games, except games with their own.", Value = () => Own() is null or { Sound: null, Mode: null } ? "In use" : "" }),
        };
    }

    /// <summary>The sound card in the PC of a game for DOS.</summary>
    /// <param name="inside">The one in the PC that runs. Null when none does.</param>
    /// <param name="again">Turns that PC on again, with the card that is chosen.</param>
    public static MenuItem Card(Retro r, Game g, Func<string?>? inside = null, Action? again = null)
    {
        string? Now() => r.Settings.Games.GetValueOrDefault(g.Id)?.Settings.Card;
        void Set(string? to) { r.Settings.Of(g).Settings.Card = to; r.Settings.Save(); }
        var folder = ConsoleFiles.Folder(r, g.Console);
        MenuItem One(SoundCard c, bool offered) => new(c.Name, () => Set(c.Id), Then.Stay, Now() == c.Id)
        {
            Radio = true, Value = () => SoundCard.Ready(c.Id, folder) ? offered ? "Offered" : "" : c.Id == "mt32" ? "Needs two files" : "Not on this PC",
            Help = SoundCard.Ready(c.Id, folder) ? c.Help : SoundCard.Missing(c.Id),
        };
        IEnumerable<MenuItem> All()
        {
            if (!SoundCard.Ready("mt32", folder)) _ = Task.Run(() => FindCard(r));
            yield return new("Automatic", () => Set(null), Then.Stay, Now() is null) { Radio = true, Help = "The best that the game offers when it starts. With one it doesn't offer, it may stay silent." };
            var asked = SoundCard.All.Where(c => g.Cards.Contains(c.Id) || c.Id == "sbpro" && g.Cards.Contains("sb")).ToList();
            // Without headings between them, since only neighbours take the mark from each other.
            foreach (var c in asked) yield return One(c, true);
            foreach (var c in SoundCard.All.Except(asked)) yield return One(c, false);
            if (again is not null)
            {
                yield return MenuItem.Heading("In this game");
                yield return new("Start the game again with it", again, Then.Close) { Icon = MenuIcons.Restart, Value = () => inside?.Invoke() == Now() ? "It has it" : "", Help = "What the game itself has saved stays. The rest is lost." };
            }
            else if (Dos.Setup(g) is { } setup)
            {
                yield return MenuItem.Heading("In the game");
                yield return new("Set up its sound", () => r.Host.Open(new PlayScreen(r, g, null) { Program = setup }), Then.Leave) { Icon = MenuIcons.Settings, Value = () => Path.GetFileName(setup), Help = "Starts the program that came with the game for that. Your saves stay." };
            }
        }
        return new("Sound card", () => { }) { Icon = MenuIcons.Chip, Sub = All, Value = () => SoundCard.Of(Now())?.Name ?? "Automatic", Help = "Counts when the game begins. A place you continue from has the card it was saved with." };
    }

    /// <summary>Looks among the games for DOS on this PC for the files of the MT-32, which some bring along.</summary>
    internal static bool FindCard(Retro r)
    {
        var dos = GameSystem.Of(Dos.Id)!;
        lock (Finding) return SoundCard.Find(ConsoleFiles.Folder(r, dos), r.Settings.Folder, r.Library.Games.Where(g => g.Console == dos && File.Exists(g.Path)).Select(g => g.Path), r.Host.Log);
    }
    private static readonly Lock Finding = new();

    /// <summary>What is on, in few words. "Off" when nothing is.</summary>
    /// <param name="filter">What the filter is called here. Null without one.</param>
    public static string SoundSaid(string? filter, SoundChoice mode) => filter is null ? mode.Name : mode.Active ? $"{filter}, {mode.Name}" : filter;

    /// <summary>The filter and the mode, each in a line where Left and Right go through them and OK shows all, and what goes with any of them.</summary>
    /// <param name="get">"off", "match" or the name of a sound filter.</param>
    /// <param name="picture">The picture filter that "match" goes with. Null where every game has its own.</param>
    /// <param name="speakers">How many Windows has for it, or 0 when that isn't known.</param>
    public static IEnumerable<MenuItem> SoundLines(Func<string> get, Action<string> set, Func<FilterChoice>? picture, Func<SoundChoice> mode, Action<SoundChoice> setMode, int speakers = 0)
    {
        string[] all = [SoundFilter.Off, SoundFilter.Match, .. SoundFilter.All.Select(f => f.Id)];
        yield return new("Sound filter", () => { })
        {
            Icon = MenuIcons.Sound, Value = () => SoundName(get()),
            Adjust = way => set(all[(Math.Max(0, Array.IndexOf(all, get())) + way + all.Length) % all.Length]),
            Help = "Simulates old speakers. Left and Right change it. OK shows the full list.",
            Sub = () => all.Select(id => new MenuItem(SoundName(id), () => set(id), Then.Stay, id == SoundFilter.Off ? SoundName(get()) == "Off" : get() == id)
            {
                Radio = true, Value = id == SoundFilter.Match && picture is not null ? () => SoundFilter.For(picture())?.Name ?? "None" : null,
                Help = id == SoundFilter.Off ? "Plays the original sound." : id == SoundFilter.Match ? "Follows the picture filter. A television picture gets television sound." : SoundFilter.All.First(f => f.Id == id).Help,
            }),
        };
        // The mode is the first of them.
        foreach (var (at, line) in SoundMenu.Short(mode, setMode).Index())
            yield return at > 0 ? line : line with
            {
                Label = "Sound mode", Icon = SoundMenu.Icon,
                Help = speakers is 1 or 2 ? "Windows is set to stereo. For surround, set up 5.1 or 7.1 in the Windows sound settings." : "Plays the game on your surround speakers. Left and Right change it. OK shows the full list.",
                // The lines below it are in the list before this one already.
                Sub = () => SoundMenu.Build(mode, setMode, "Plays the original stereo sound.").TakeWhile(i => i.Radio),
            };
    }

    private static void SetFilter(Retro r, Game g, FilterChoice? c, Action? changed) { r.Settings.Of(g).Settings.Filter = c; r.Settings.Save(); changed?.Invoke(); }

    /// <summary>For going through the filters of this game while it runs.</summary>
    public static FilterSteps Steps(Retro r, Game g, Action changed)
    {
        // Until another one was tried, a game without a filter of its own stays that way.
        var own = r.Settings.Of(g).Settings.Filter;
        var first = FilterOf(r, g);
        return new(r.Filters, () => FilterOf(r, g), c => SetFilter(r, g, own is null && Same(c, first) ? null : c, changed), "Plain");
        static bool Same(FilterChoice a, FilterChoice b) => a.Filter == b.Filter && a.Preset == b.Preset && a.Values.Count == b.Values.Count && a.Values.All(v => b.Values.TryGetValue(v.Key, out var o) && o == v.Value);
    }

    /// <summary>The filter for this game, or for all.</summary>
    /// <param name="live">Tries them while the game goes on. Null when none runs.</param>
    public static MenuItem Filter(Retro r, Game g, Action? changed, Action? live = null) => new("Picture filter", () => { })
    {
        Icon = FilterMenu.Icon, Value = () => FilterName(r.Filters, FilterOf(r, g), only: true), Help = "How the picture looks. Chosen here, it is for this game. Then you can give it to all games of the console, or to every console with such a screen.",
        Sub = () => (live is null ? [] : new[] { new MenuItem("Try them while you play", live) { Icon = MenuIcons.Play, Help = "The game goes on. Up and Down change the filter, Left and Right its preset." } })
            .Concat(FilterMenu.Build(r.Filters, () => FilterOf(r, g), c => SetFilter(r, g, c, changed), "Plain"))
            .Concat(Reach(r, g, changed)),
    };

    /// <summary>What all consoles with the screen of this one are called.</summary>
    internal static string Screens(GameSystem s) => s.Computer ? "All computers" : s.Handheld ? "All handhelds" : s.Flat ? "All flat screens" : "All picture tubes";

    /// <summary>Which games have the filter that is on: this one, all of its console, or all consoles with such a screen.</summary>
    private static IEnumerable<MenuItem> Reach(Retro r, Game g, Action? changed)
    {
        var s = r.Settings;
        void Done() { s.Save(); changed?.Invoke(); }
        string Name(FilterChoice c) => FilterName(r.Filters, Shown(c), only: true);
        MenuItem To(string label, string icon, FilterScope scope, string help) => new(label, () => { s.SpreadFilter(g, scope); Done(); }, Then.Stay)
        {
            Icon = icon, Help = help,
            // The others say what they have, so that it is clear what choosing them replaces.
            Value = () => s.ScopeOf(g) == scope ? "In use" : scope == FilterScope.Screen ? Name(s.ScreenFilter(g.Console)) : scope == FilterScope.Console && s.ConsoleFilters.GetValueOrDefault(g.Console.Id) is { } c ? Name(c) : "",
        };
        yield return MenuItem.Heading("Use this filter for");
        yield return To("Only this game", MenuIcons.Pad, FilterScope.Game, "It keeps this filter, whatever the others get.");
        yield return To($"All {g.Console.Name} games", MenuIcons.Chip, FilterScope.Console, "Also those you add later. Other consoles stay as they are, and so do games with a filter of their own.");
        if (GameSystem.All.Count(o => RetroSettings.SameScreen(o, g.Console)) > 1)
            yield return To(Screens(g.Console), MenuIcons.Screen, FilterScope.Screen, "Every console with such a screen, except those with a filter of their own: " + string.Join(", ", GameSystem.All.Where(o => RetroSettings.SameScreen(o, g.Console)).Select(o => o.Name)) + ".");
        yield return new("With their own filter", () => { }) { Icon = MenuIcons.Rows, Value = () => Count(s.Apart(g, r.Games)), Help = "Those that don't follow the choice in use. They can follow it too.", Sub = () => Followers(r, g, Name, Done) };
        yield return new("Back to the usual one", () => { s.DropFilter(g); Done(); }, Then.Stay)
        {
            Icon = MenuIcons.Restart, Help = "Forgets the choice in use, so that the next one below it counts.",
            Value = () => s.ScopeOf(g) switch { FilterScope.Game => Name(s.FilterFor(g, FilterScope.Console)), FilterScope.Console => Name(s.ScreenFilter(g.Console)), _ => "It is" },
        };
    }

    private static string Count((List<GameSystem> Consoles, List<Game> Games) a)
    {
        static string N(int n, string one) => n == 0 ? "" : n == 1 ? $"1 {one}" : $"{n:N0} {one}s";
        return string.Join(", ", new[] { N(a.Consoles.Count, "console"), N(a.Games.Count, "game") }.Where(t => t.Length > 0)) is { Length: > 0 } text ? text : "None";
    }

    /// <summary>The consoles and games with a filter of their own. Choosing one lets it follow.</summary>
    private static IEnumerable<MenuItem> Followers(Retro r, Game g, Func<FilterChoice, string> name, Action done)
    {
        var s = r.Settings;
        var (consoles, games) = s.Apart(g, r.Games);
        if (consoles.Count + games.Count == 0) { yield return new(s.ScopeOf(g) == FilterScope.Game ? "This filter is only for this game" : "All of them follow", () => { }, Then.Stay) { Icon = MenuIcons.Check }; yield break; }
        yield return new("Let all of them follow", () => { foreach (var c in consoles) s.ConsoleFilters.Remove(c.Id); foreach (var o in games) s.Of(o).Settings.Filter = null; done(); }, Then.Stay)
            { Icon = MenuIcons.Check, Value = () => Count(s.Apart(g, r.Games)) is var n and not "None" ? n : "Done", Help = "They forget their own filter and get the one in use here." };
        foreach (var c in consoles)
            yield return new(c.Name, () => { s.ConsoleFilters.Remove(c.Id); done(); }, Then.Stay) { Icon = MenuIcons.Chip, Value = () => s.ConsoleFilters.GetValueOrDefault(c.Id) is { } own ? name(own) : "Follows", Help = "OK lets every game of it follow." };
        foreach (var o in games)
            yield return new(o.Title, () => { s.Of(o).Settings.Filter = null; done(); }, Then.Stay) { Icon = MenuIcons.Pad, Value = () => s.OwnFilter(o) is { } own ? name(own) : "Follows", Help = $"{o.Console.Name}. OK lets it follow." };
    }

    /// <param name="changed">Takes the new settings into a running game. Null when none runs.</param>
    public static IEnumerable<MenuItem> Settings(Retro r, Game g, Action? changed)
    {
        var s = r.Settings.Of(g).Settings;
        void Now() { r.Settings.Save(); changed?.Invoke(); }
        MenuItem Choice<T>(string name, string icon, string help, (T Value, string Name)[] all, Func<T> get, Action<T> set) => new(name, () => { }, Then.Stay)
        {
            Icon = icon, Help = help, Value = () => all.FirstOrDefault(a => Equals(a.Value, get()), all[0]).Name,
            Adjust = way => { var at = Array.FindIndex(all, a => Equals(a.Value, get())); set(all[(Math.Max(0, at) + way + all.Length) % all.Length].Value); Now(); },
        };
        var tap = Fit.Port2(g) == "multitap" ? "Automatic: up to five" : Fit.Port2(g) == "scope" ? "Automatic: Super Scope" : "Automatic: controller";
        var (of, super) = (g.Console, g.Console == GameSystem.Snes);
        if (of.Handheld) yield return Choice("Size", MenuIcons.Screen, "In whole steps, every point of its small screen becomes a square of the same size.", [((string?)null, "As large as fits"), ("whole", "Whole steps")], () => s.Shape, v => s.Shape = v);
        else if (of.Computer) yield return Choice("Shape", MenuIcons.Screen, "A monitor stretched most pictures to its own shape. In whole steps, every line is equally high.",
            [((string?)null, "Monitor"), ("whole", "Monitor, whole steps"), ("square", "Square points")], () => s.Shape, v => s.Shape = v);
        else yield return Choice("Shape", MenuIcons.Screen, "A television made the picture a little wider. In whole steps, every line is equally high.",
            [((string?)null, "Television"), ("whole", "Television, whole steps"), ("square", "Square points")], () => s.Shape, v => s.Shape = v);
        if (super || of.Id == "nes") yield return Choice("Top and bottom edge", MenuIcons.Full, "A television hid the outermost lines, which often hold nothing or rubbish.", [(false, "Hidden"), (true, "Shown")], () => s.AllLines == true, v => s.AllLines = v ? true : null);
        if (of.Id == "n64") yield return Choice("Black edges", MenuIcons.Full, "This console leaves a few lines black around its picture, which a television hid. They are found by themselves.", [(false, "Hidden"), (true, "Shown")], () => s.AllLines == true, v => s.AllLines = v ? true : null);
        yield return Choice("Volume", MenuIcons.Sound, "Of this game only.", [.. new[] { 25, 50, 75, 100, 125, 150, 200 }.Select(v => (v, $"{v} %"))], () => s.Volume ?? 100, v => s.Volume = v == 100 ? null : v);
        if (of.Id == Dos.Id)
        {
            if (g.Programs.Count > 1) yield return Choice("Starts with", MenuIcons.Play, "The program that begins the game. Counts from the next start.", [((string?)null, "Automatic: " + g.Programs[0]), .. g.Programs.Select(p => ((string?)p, p))], () => s.Program, v => s.Program = v);
            yield return Choice("Speed of the PC", MenuIcons.Chip, "Old games can run too fast on a newer PC, and late ones too slowly on an old one. Automatic goes by the year of the game.",
                [((string?)null, "Automatic"), ("315", "1981: 8088"), ("1320", "1984: 286"), ("4720", "1987: 386"), ("7800", "1989: fast 386"), ("13400", "1990: 486"), ("26800", "1992: fast 486"), ("77000", "1995: Pentium"), ("200000", "1997: Pentium II"), ("max", "As fast as it can")], () => s.Speed, v => s.Speed = v);
            yield return Choice("Controller", MenuIcons.Pad, "What its buttons do. For many games the right keys are known. The left stick pressed in always brings the keyboard on the screen.",
                [((string?)null, "Automatic, for this game"), ("keys", "Arrow keys and others"), ("mouse", "The mouse"), ("gravis", "Gamepad of a PC"), ("joystick", "Joystick")], () => s.Port1, v => s.Port1 = v);
        }
        if (of.Id == Mac.Id)
        {
            if (Mac.Has(r, false) && Mac.Has(r, true)) yield return Choice("Which Mac", MenuIcons.Chip, "The Macintosh Plus of 1986 has a small screen in black and white, and the Macintosh II of 1987 a larger one with 256 colours. Automatic goes by the year of the game and its disk. Counts from the next start of the game.",
                [((string?)null, "Automatic"), ("plus", "Macintosh Plus"), ("ii", "Macintosh II")], () => s.Machine, v => s.Machine = v);
            yield return Choice("Speed of the Mac", MenuIcons.Clock, "Late games and large ones run better on a faster Mac. Early ones can become too fast.",
                [((string?)null, "As it was"), ("1", "Twice as fast"), ("2", "4 times"), ("3", "8 times"), ("4", "16 times")], () => s.Speed, v => s.Speed = v);
            yield return Choice("Cross of the controller", MenuIcons.Pad, "The left stick always moves the mouse, and the lowest button clicks.", [((string?)null, "Arrow keys"), ("pointer", "Moves the mouse")], () => s.Port1, v => s.Port1 = v);
            yield return Choice("Arrows of a remote", MenuIcons.Pad, "OK clicks. Play holds the button of the mouse down until it is pressed again, which menus of a Mac need.", [((string?)null, "Move the mouse"), ("keys", "Arrow keys")], () => s.Remote, v => s.Remote = v);
            if (Mac.Systems(r.Library.Games) is { Count: > 1 } all) yield return Choice("Starts from", MenuIcons.Folder, "The disk with the system, for a game that has none itself. Counts from the next start of the game.",
                [((string?)null, "Automatic"), .. all.DistinctBy(d => d.Game.Id).Select(d => ((string?)d.Game.Id, d.Game.Title))], () => s.System, v => s.System = v);
        }
        if (!of.Solid && !of.Computer) yield return Choice("Answers sooner", MenuIcons.Clock, "Works out pictures ahead, so that a press shows earlier than on the console. One is good for most games. With too many, movements skip.",
            [(0, "Off"), (1, "1 picture"), (2, "2 pictures"), (3, "3 pictures")], () => s.Ahead ?? 0, v => s.Ahead = v == 0 ? null : v);
        if (super) yield return Choice("Finer tilted ground", MenuIcons.Sun, "Draws ground and maps that tilt and turn with more points, as in racing games. The console could not.", [(1, "As on the console"), (2, "Twice as fine"), (4, "4 times"), (8, "8 times")], () => s.Sharper ?? 1, v => s.Sharper = v == 1 ? null : v);
        if (of.Id == "n64") yield return Choice("Fineness", MenuIcons.Sun, "How many points figures and landscapes are drawn with. Counts from the next start of the game.",
            [(1, "As on the console"), (3, "3 times"), (4, "4 times"), (6, "6 times"), (9, "9 times")], () => s.Sharper ?? 4, v => s.Sharper = v == 4 ? null : v);
        if (of.Id == "psx") yield return Choice("Fineness", MenuIcons.Sun, "Figures and landscapes with twice as many points each way. A few games get wrong lines or gaps from it.",
            [(1, "As on the console"), (2, "Twice as fine")], () => s.Sharper ?? 1, v => s.Sharper = v == 1 ? null : v);
        if (of.Id == "gc") yield return Choice("Fineness", MenuIcons.Sun, "How many points figures and landscapes are drawn with. More want a stronger graphics card.",
            [(1, "As on the console"), (2, "Twice as fine"), (3, "3 times"), (4, "4 times"), (6, "6 times"), (8, "8 times")], () => s.Sharper ?? 3, v => s.Sharper = v == 3 ? null : v);
        if (of.Id == "dc") yield return Choice("Fineness", MenuIcons.Sun, "How many points figures and landscapes are drawn with. More want a stronger graphics card. Counts from the next start of the game.",
            [(1, "As on the console"), (2, "Twice as fine"), (3, "3 times"), (4, "4 times"), (6, "6 times")], () => s.Sharper ?? 3, v => s.Sharper = v == 3 ? null : v);
        if (of.Id == "xbox") yield return Choice("Fineness", MenuIcons.Sun, "How many points figures and landscapes are drawn with. More want a stronger graphics card. Counts from the next start of the game.",
            [(1, "As on the console"), (2, "Twice as fine"), (3, "3 times"), (4, "4 times"), (6, "6 times")], () => s.Sharper ?? 3, v => s.Sharper = v == 3 ? null : v);
        if (of.Id == "ps3") yield return Choice("Fineness", MenuIcons.Sun, "How many points figures and landscapes are drawn with. More want a stronger graphics card. Counts from the next start of the game.",
            [(1, "As on the console"), (2, "Twice as fine"), (3, "3 times"), (4, "4 times")], () => s.Sharper ?? 2, v => s.Sharper = v == 2 ? null : v);
        if (of.Id == "ps2") yield return Choice("Fineness", MenuIcons.Sun, "How many points figures and landscapes are drawn with. More want a stronger graphics card. Counts from the next start of the game.",
            [(1, "As on the console"), (2, "Twice as fine"), (4, "4 times"), (8, "8 times")], () => s.Sharper ?? 4, v => s.Sharper = v == 4 ? null : v);
        if (of.Id == "psx") yield return Choice("PlayStation intro", MenuIcons.Play, ConsoleFiles.Has(r, of) ? "The start of the console, before the game. Leave it out when a game doesn't get past it." : "The start of the console, before the game. It is in the console's own starting program, which is missing: see the settings of Retro games.",
            [((bool?)null, r.Settings.Intro ? "As for all games: on" : "As for all games: off"), (true, "On"), (false, "Off")], () => s.Intro, v => s.Intro = v);
        if (of.Id == "psx") yield return Choice("Controller", MenuIcons.Pad, "Early games only know the one without sticks. The left stick is the cross then.",
            [((string?)null, Fit.Sticks(g, new()) ? "Automatic: with sticks" : "Automatic: without sticks"), ("sticks", "With sticks"), ("pad", "Without sticks")], () => s.Port1, v => s.Port1 = v);
        if (of.Id == "n64") yield return Choice("In the controller", MenuIcons.Pad, "What is plugged into it. Some games save on the first, and those that shake want the second.",
            [((string?)null, "Controller Pak, to save"), ("rumble", "Rumble Pak, to shake")], () => s.Pak, v => s.Pak = v);
        if (super || of.Id is "nes" or "genesis") yield return Choice("Faster console", MenuIcons.Chip, "Takes away the slowness when much is on the screen. A few games run wrong with it.", [(100, "As it was"), (150, "1.5 times"), (200, "Twice"), (300, "3 times"), (400, "4 times")], () => s.Faster ?? 100, v => s.Faster = v == 100 ? null : v);
        if (super || of.Id is "nes" or "sms" or "gg") yield return Choice("Less flicker", MenuIcons.Film, "The console could only draw so many figures side by side, and left out the rest in turns. This draws all.", [(false, "Off"), (true, "On")], () => s.NoFlicker == true, v => s.NoFlicker = v ? true : null);
        if (of.Id == "gb") yield return Choice("Colours", MenuIcons.Sun, "The Game Boy only knew four shades. These are those of its different screens, and colours that later handhelds gave it.", Fit.Shades, () => s.Shades, v => s.Shades = v);
        if (of.Id is "gbc" or "gba") yield return Choice("Colours", MenuIcons.Sun, "Its screen showed colours paler than they are, and games were painted for that.", [(false, "As on its screen"), (true, "Full strength")], () => s.Vivid == true, v => s.Vivid = v ? true : null);
        if (of.Emulator == "mgba") yield return Choice("Mix pictures", MenuIcons.Film, "The slow screen mixed each picture with the last. Some games make things half transparent with it, which flicker otherwise.", [(false, "Off"), (true, "On")], () => s.Blend == true, v => s.Blend = v ? true : null);
        if (super) yield return Choice("Mix fine columns", MenuIcons.Rows, "A few games draw every other column in another colour, and trust the television to mix them, for water or fog.",
            [((bool?)null, Fit.Blend(g) ? "Automatic: on" : "Automatic: off"), (true, "On"), (false, "Off")], () => s.Blend, v => s.Blend = v);
        if (super) yield return MenuItem.Heading("What is plugged in");
        if (super) yield return Choice("First port", MenuIcons.Pad, "The mouse of your PC becomes the one of the console. A controller's stick can move it too.",
            [((string?)null, Fit.Port1(g) == "mouse" ? "Automatic: mouse" : "Automatic: controller"), ("pad", "Controller"), ("mouse", "Mouse")], () => s.Port1, v => s.Port1 = v);
        if (super) yield return Choice("Second port", MenuIcons.Pad, "Automatic plugs in the adapter for five players as soon as three controllers are there. The Super Scope aims with the mouse or a stick.",
            [((string?)null, tap), ("pad", "Controller"), ("multitap", "Five players"), ("mouse", "Mouse"), ("scope", "Super Scope")], () => s.Port2, v => s.Port2 = v);
        yield return new("Reset to defaults", () => { r.Settings.Of(g).Settings = new() { Filter = s.Filter, Sound = s.Sound, Mode = s.Mode, Card = s.Card }; Now(); }, Then.Close) { Icon = MenuIcons.Restart, Help = "Resets the settings of this game. The picture filter and the sound settings aren't changed." };
    }

    /// <summary>Who plays with which controller.</summary>
    public static IEnumerable<MenuItem> Controllers(Retro r, GameSystem of)
    {
        yield return MenuItem.Heading(Pieces.Count(r.Pads));
        foreach (var p in r.Pads.All)
            yield return new(p.Title, () => { }, Then.Stay) { Icon = MenuIcons.Pad, Value = () => $"Player {p.Player + 1}", Adjust = way => r.Pads.Seat(p, (p.Player + way + 5) % 5), Help = "Left and Right give it to another player." };
        yield return new("Assign buttons", () => r.Host.Open(new PadsScreen(r, of)), Then.Leave) { Icon = MenuIcons.Settings };
    }
}
