using System.IO;
using VibeCast.Core;
namespace VibeCast.Retro;

/// <summary>The lines of menus about one game: before it runs, and while it does.</summary>
internal static class GameMenu
{
    public const string Box = "M3 7L12 3L21 7V17L12 21L3 17Z M3 7L12 11L21 7 M12 11V21", Book = "M12 6C10 4.5 6.5 4 3 4.5V19C6.5 18.5 10 19 12 20.5C14 19 17.5 18.5 21 19V4.5C17.5 4 14 4.5 12 6Z M12 6V20.5";
    /// <summary>As many buttons as the card of a running game has room for.</summary>
    public const int Most = 8;
    public const string Star = "M12 2.5L15 9L22 9.8L16.8 14.6L18.2 21.5L12 18L5.8 21.5L7.2 14.6L2 9.8L9 9Z";

    private const string Disc = "M12 2.5A9.5 9.5 0 1 0 12 21.5A9.5 9.5 0 1 0 12 2.5Z M12 9A3 3 0 1 0 12 15A3 3 0 1 0 12 9Z", Cartridge = "M4 3H20V17H18V21H6V17H4Z M7.5 6.5H16.5V12.5H7.5Z";
    /// <summary>What its games are on, as an icon.</summary>
    private static string Shape(Room.Kit kit) => kit.Medium == "disc" ? Disc : Cartridge;

    /// <summary>For a game in the list.</summary>
    /// <param name="play">Starts it from a saved place, or from the beginning with null. As a page of its own when this is not said.</param>
    /// <param name="swap">The line for the themes.</param>
    /// <param name="hold">Takes its box into the hand, its manual or what it comes on. Only said where no button does it: everywhere else these have one, or are on the page of the game.</param>
    public static IEnumerable<MenuItem> For(Retro r, Game g, Action changed, Action<string?>? play = null, MenuItem? swap = null, Action<Wish>? hold = null)
    {
        IEnumerable<MenuItem> Papers()
        {
            if (hold is null) yield break;
            var how = Then.Close;
            // The manual lies in the box, so one line is enough for both.
            var manual = r.Papers.HasManual(g);
            if (Room.Kit.All.ContainsKey(g.Console.Id)) yield return new(manual ? "Box and manual" : "View box", () => hold(Wish.Box), how) { Icon = Box, Help = manual ? "See the box from every side and read the original manual." : "See the box from every side." };
            if (Room.Kit.Of(g) is { } kit) yield return new($"View {kit.Medium}", () => hold(Wish.Game), how) { Icon = Shape(kit), Help = $"See the {kit.Medium} up close." };
            else if (manual) yield return new("View manual", () => hold(Wish.Manual), how) { Icon = Book, Help = "Read the original manual." };
        }
        if (g.Theirs)
        {
            yield return new("Add to queue", () => r.Theirs.Suggest(g)) { Icon = MenuIcons.Plus, Help = $"{r.Theirs.Host} hosts the party. The game starts on their PC when its turn comes." };
            foreach (var i in Papers()) yield return i;
            if (swap is not null) yield return swap;
            if (r.Theirs.Turn is { } own) yield return own;
            yield break;
        }
        var then = play is null ? Then.Leave : Then.Close;
        play ??= slot => r.Host.Open(new PlayScreen(r, g, slot));
        var saves = r.Saves.Of(g);
        yield return new("Favourite", () => { var rec = r.Settings.Of(g); rec.Favourite = !rec.Favourite; r.Settings.Save(); changed(); }, Then.Stay) { Icon = Star, On = () => r.Settings.Of(g).Favourite };
        // OK plays it, and goes on where they left off. Only the way back to the beginning needs a line.
        if (saves.When("auto") is not null || saves.Shared) yield return new("Start over", () => { Anew(r, g); play(null); }, then) { Icon = MenuIcons.Restart, Help = "Starts from the title screen. In-game saves are kept." };
        foreach (var i in Papers()) yield return i;
        yield return Guide(r, g);
        if (swap is not null) yield return swap;
        if (r.Theirs.Turn is { } theirs) yield return theirs;
        if (HasSaves(r, g)) yield return new("Saves", () => r.Host.Open(SavesScreen.Before(r, g, play)), Then.Leave)
            { Icon = MenuIcons.Save, Value = () => r.Saves.Shares.Line(g) is { } id ? r.Saves.Shares.NameOf(g, id) ?? "" : "", Help = r.Saves.Shareable(g) ? "Play, share and manage saves." : "Play and manage saves." };
        if (Whose(r, g, changed) is { } whose) yield return whose;
        if (FromServer(r, g, changed) is { } server) yield return server;
        var card = g.Console.Id == Dos.Id && !Myst.Is(g) ? Card(r, g) : null;
        if (card is not null) yield return card;
        yield return new("Game settings", () => { }) { Icon = MenuIcons.Settings, Help = "Picture, sound and console settings for this game.", Sub = () => [Filter(r, g, null), Sound(r, g, null), .. Settings(r, g, null, card)] };
    }

    /// <summary>Brings a game of the VibeCast server here to stay, or takes it off this PC. Null for one's own.</summary>
    public static MenuItem? FromServer(Retro r, Game g, Action changed) => !r.Shared.Owns(g) ? null
        : r.Shared.Here(g) ? new("Remove from this PC", () => { r.Shared.Keep(g, false); changed(); }) { Icon = MenuIcons.Trash, Value = () => SharedScreen.Bytes(r.Shared.Size(g)), Help = $"The game stays on {r.Shared.Title} and downloads again when you play it. Your saves are kept." }
        : new("Download", () => { r.Shared.Keep(g, true); changed(); }) { Icon = MenuIcons.Update, Value = () => SharedScreen.Bytes(r.Shared.Size(g)), Help = "Keeps the game on this PC. Otherwise it downloads when you play it." };

    /// <summary>The page of the saves has something to show: saves, or those that others share.</summary>
    public static bool HasSaves(Retro r, Game g) => r.Saves.Own(g) is var own && (Slots(own).Any() || own.When("auto") is not null) || r.Saves.Shares.Supported && r.Saves.Offers(g);

    /// <summary>Starting over belongs to one's own saves. A shared one stays as it is, and so does where somebody was in their own.</summary>
    public static void Anew(Retro r, Game g)
    {
        if (r.Saves.Shares.Line(g) is null) return;
        var own = r.Saves.Own(g);
        if (own.When("auto") is not null && own.Free() is { } free) own.Copy("auto", own, free);
        r.Saves.Shares.Use(g, null);
    }

    /// <summary>The choice between one's own saves and those of everybody, on an older VibeCast server. Null without one.</summary>
    public static MenuItem? Whose(Retro r, Game g, Action changed)
    {
        if (!r.Saves.Offers(g) || r.Saves.Shares.Supported) return null;
        void Set(bool together) { r.Saves.Choose(g, together); changed(); }
        return new("Saves", () => { })
        {
            Icon = MenuIcons.Save, Value = () => r.Saves.Together(g) ? "Shared" : "Personal", Help = "Use your own saves, or saves shared with everyone on the server.",
            Sub = () =>
            [
                new("Personal", () => Set(false), Then.Stay, !r.Saves.Together(g)) { Radio = true, Help = "Only you use these saves. They sync to your other devices." },
                new("Shared", () => Set(true), Then.Stay, r.Saves.Together(g)) { Radio = true, Help = $"Everyone on {r.Saves.Title} uses the same saves and continues from the latest one. Your personal saves are kept." },
                MenuItem.Heading("Apply to"),
                new("All games", () => { r.Settings.SavesTogether = r.Saves.Together(g); Set(r.Settings.SavesTogether); foreach (var o in r.Settings.Games.Values) o.Together = null; r.Settings.Save(); changed(); }, Then.Stay)
                    { Icon = MenuIcons.Check, Value = () => r.Settings.SavesTogether == r.Saves.Together(g) && r.Settings.Games.Values.All(o => o.Together is null) ? "In use" : "" },
            ],
        };
    }

    public static IEnumerable<string> Slots(Saves s) => Enumerable.Range(1, Saves.Slots).Select(n => n.ToString()).Where(n => s.When(n) is not null);

    /// <summary>What a filter is called here. A preset of somebody's own can have any name, also one with "Off" or a comma in it.</summary>
    /// <param name="only">Just its preset, when it has one, for where there is little room.</param>
    public static string FilterName(IReadOnlyList<VideoFilter> all, FilterChoice c, string none = "Off", bool only = false)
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

    /// <summary>What to do about the surround this game has itself.</summary>
    public static Around.Plan AroundOf(Retro r, Game g) => Around.For(r.Settings, g, ModeOf(r, g), SoundNow(r, g) is not null);

    /// <summary>How this game is spread over the speakers.</summary>
    public static SoundChoice ModeOf(Retro r, Game g) => r.Settings.Games.GetValueOrDefault(g.Id)?.Settings.Mode ?? r.Settings.Mode;

    /// <summary>The sound of this game, or of all: the filter and the mode in one menu.</summary>
    /// <param name="speakers">How many Windows has for it, or 0 when that isn't known.</param>
    /// <param name="card">The sound card of a game for DOS, see <see cref="Card"/>.</param>
    public static MenuItem Sound(Retro r, Game g, Action? changed, int speakers = 0)
    {
        void Done() { r.Settings.Save(); changed?.Invoke(); }
        bool OwnSound() => r.Settings.Games.GetValueOrDefault(g.Id)?.Settings is { } own && (own.Sound is not null || own.Mode is not null || own.Surround is not null);
        return new("Sound", () => { })
        {
            Icon = MenuIcons.Sound, Value = () => SoundSaid(SoundNow(r, g)?.Name, ModeOf(r, g)),
            Help = "Sound filter and surround mode. " + (changed is null ? "Changes apply only to this game." : "After a change, the last few seconds play again."),
            Sub = () => SoundLines(() => SoundOf(r, g), id => { r.Settings.Of(g).Settings.Sound = id; Done(); }, () => FilterOf(r, g),
                    () => ModeOf(r, g), c => { r.Settings.Of(g).Settings.Mode = c; Done(); }, speakers,
                    Around.Possible(g.Console) ? Around.Line(() => Around.Of(r.Settings, g), c => { r.Settings.Of(g).Settings.Surround = c; Done(); }, Around.IsReal(g.Console)) : null)
                .Append(new("Applies to", () => { }, Then.Stay)
                {
                    Icon = MenuIcons.Pad, Value = () => OwnSound() ? "This game" : "All games", Help = "Which games use this sound filter and mode. OK shows how to use them for more or fewer games.",
                    Sub = () =>
                    [
                        new("This game", () => { var own = r.Settings.Of(g).Settings; (own.Sound, own.Mode, own.Surround) = (SoundOf(r, g), ModeOf(r, g), Around.Of(r.Settings, g)); Done(); }, Then.Stay, OwnSound()) { Radio = true, Help = "Other games keep their sound." },
                        new("All games", () =>
                        {
                            (r.Settings.Sound, r.Settings.Mode, r.Settings.Surround) = (SoundOf(r, g), ModeOf(r, g), Around.Of(r.Settings, g));
                            var own = r.Settings.Of(g).Settings;
                            (own.Sound, own.Mode, own.Surround) = (null, null, null);
                            Done();
                        }, Then.Stay, !OwnSound()) { Radio = true, Help = "Games with their own sound filter or mode keep it." },
                    ],
                }),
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
            Radio = true, Value = () => SoundCard.Ready(c.Id, folder) ? offered ? "Supported" : "" : c.Id == "mt32" ? "Files required" : "Not available",
            Help = SoundCard.Ready(c.Id, folder) ? c.Help : SoundCard.Missing(c.Id),
        };
        IEnumerable<MenuItem> All()
        {
            if (!SoundCard.Ready("mt32", folder)) _ = Task.Run(() => FindCard(r));
            yield return new("Automatic", () => Set(null), Then.Stay, Now() is null) { Radio = true, Help = "Uses the best sound card the game supports. With an unsupported card, there may be no sound." };
            var all = SoundCard.All.Where(c => SoundCard.Works(g, c.Id) || Now() == c.Id).ToList();
            var asked = all.Where(c => g.Cards.Contains(c.Id) || c.Id == "sbpro" && g.Cards.Contains("sb")).ToList();
            // Without headings between them, since only neighbours take the mark from each other.
            foreach (var c in asked) yield return One(c, true);
            foreach (var c in all.Except(asked)) yield return One(c, false);
            if (again is not null)
            {
                yield return MenuItem.Heading("This game");
                yield return new("Restart game to apply", again, Then.Close) { Icon = MenuIcons.Restart, Value = () => inside?.Invoke() == Now() ? "In use" : "", Help = "Unsaved progress will be lost." };
            }
            else if (Dos.Setup(g) is { } setup)
            {
                yield return MenuItem.Heading("Game setup");
                yield return new("Open sound setup", () => r.Host.Open(new PlayScreen(r, g, null) { Program = setup }), Then.Leave) { Icon = MenuIcons.Settings, Value = () => Path.GetFileName(setup), Help = "Runs the game's own setup program. Saves are kept." };
            }
        }
        return new("Sound card", () => { }) { Icon = MenuIcons.Chip, Sub = All, Value = () => SoundCard.Of(Now())?.Name ?? "Automatic", Help = "Applies the next time you start the game. Save states keep the sound card they were saved with." };
    }

    /// <summary>Looks among the games for DOS on this PC for the files of the MT-32, which some bring along.</summary>
    internal static bool FindCard(Retro r)
    {
        var dos = GameSystem.Of(Dos.Id)!;
        lock (Finding) return SoundCard.Find(ConsoleFiles.Folder(r, dos), r.Settings.Folder, r.Library.Games.Where(g => g.Console == dos && File.Exists(g.Path)).Select(g => g.Path), r.Host.Log);
    }
    private static readonly Lock Finding = new();

    /// <summary>What is on, in few words. "Standard" when nothing is.</summary>
    /// <param name="filter">What the filter is called here. Null without one.</param>
    public static string SoundSaid(string? filter, SoundChoice mode) => filter is null ? mode.Name : mode.Active ? $"{filter}, {mode.Name}" : filter;

    /// <summary>The filter and the mode, each in a line where Left and Right go through them and OK shows all, and what goes with any of them.</summary>
    /// <param name="get">"off", "match" or the name of a sound filter.</param>
    /// <param name="picture">The picture filter that "match" goes with. Null where every game has its own.</param>
    /// <param name="speakers">How many Windows has for it, or 0 when that isn't known.</param>
    public static IEnumerable<MenuItem> SoundLines(Func<string> get, Action<string> set, Func<FilterChoice>? picture, Func<SoundChoice> mode, Action<SoundChoice> setMode, int speakers = 0, MenuItem? around = null)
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
        if (around is not null) yield return around;
        // The mode is the first of them.
        foreach (var (at, line) in SoundMenu.Short(mode, setMode).Index())
            yield return at > 0 ? line : line with
            {
                Label = "Sound mode", Icon = SoundMenu.Icon,
                Help = speakers is 1 or 2 ? "The sound output is in stereo. Surround requires a TV or receiver that supports 5.1 or 7.1, and Automatic surround output in Settings > Sound." : "Plays the game on your surround speakers. Left and Right change it. OK shows the full list.",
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
        return new(r.Filters, () => FilterOf(r, g), c => SetFilter(r, g, own is null && Same(c, first) ? null : c, changed), "Off");
        static bool Same(FilterChoice a, FilterChoice b) => a.Filter == b.Filter && a.Preset == b.Preset && a.Values.Count == b.Values.Count && a.Values.All(v => b.Values.TryGetValue(v.Key, out var o) && o == v.Value);
    }

    /// <summary>The filter for this game, or for all.</summary>
    /// <param name="live">Tries them while the game goes on. Null when none runs.</param>
    public static MenuItem Filter(Retro r, Game g, Action? changed, Action? live = null) => new("Picture filter", () => { })
    {
        Icon = FilterMenu.Icon, Value = () => FilterName(r.Filters, FilterOf(r, g), only: true), Help = "Changes how the picture looks. Applies to this game, or to more games under Applies to.",
        Sub = () => (live is null ? [] : new[] { new MenuItem("Live preview", live) { Icon = MenuIcons.Play, Help = "Try filters while you play. Up and Down change the filter, Left and Right the preset." } })
            .Concat(FilterMenu.Build(r.Filters, () => FilterOf(r, g), c => SetFilter(r, g, c, changed), "Off"))
            .Concat(Reach(r, g, changed)),
    };

    /// <summary>Everything that changes how a running game looks and sounds, as one button of its menu.</summary>
    public static MenuItem Filters(Retro r, Game g, Action? changed, Action? live, MenuItem sound) => Filter(r, g, changed, live) is var picture ? picture with
    {
        Label = "Filters", Help = "Picture and sound filters.", Sub = () => [.. picture.Sub!(), MenuItem.Heading("Sound"), sound],
    } : picture;

    public const string Map = "M9 4L3 6.5V20L9 17.5L15 20L21 17.5V4L15 6.5Z M9 4V17.5 M15 6.5V20";
    /// <summary>What there is to read and look at about a game that runs: one button, with a card of its own when there is more than the guide.</summary>
    /// <param name="over">Holds it over the game, see <see cref="HeldOver"/>: the box, the manual, or a file with a guide.</param>
    public static MenuItem Books(Retro r, Game g, Action<Wish, string?> over)
    {
        void Look(Wish what) { if (HeldOver.Can(g)) over(what, null); else r.Host.Open(new BoxScreen(r, g, what, tells: false)); }
        List<MenuItem> all = [];
        if (r.Papers.HasManual(g)) all.Add(new("Manual", () => Look(Wish.Manual), Then.Leave) { Icon = Book, Help = "The original manual, at the page you last read." });
        if (Room.Kit.All.ContainsKey(g.Console.Id)) all.Add(new("Box", () => Look(Wish.Box), Then.Leave) { Icon = Box, Help = "See the box from every side." });
        all.Add(Guide(r, g, over));
        // From the pages of a PDF there is no way to the web.
        if (GuideScreen.IsPdf(Papers.OwnGuide(g))) all.Add(new(GuideScreen.Site, () => GuideScreen.Open(r, g, site: true), Then.Leave) { Icon = Map, Help = "The guide on the web, at the page you last read." });
        return all.Count == 1 ? all[0] : new(r.Papers.HasManual(g) ? "Manual & guide" : "Box & guide", () => { }) { Icon = Book, Help = "The manual, the box and a game guide.", Sub = () => all };
    }
    /// <summary>The guide, at the place where somebody last was in it.</summary>
    public static MenuItem Guide(Retro r, Game g, Action<Wish, string?>? over = null) => new("Game guide", () => GuideScreen.Open(r, g, over: over), Then.Leave) { Icon = Map, Help = Papers.OwnGuide(g) is null ? $"Opens {GuideScreen.Site} at the page you last read." : "Opens your guide at the page you last read." };

    /// <summary>What all consoles with the screen of this one are called.</summary>
    internal static string Screens(GameSystem s) => s.Computer ? "All computers" : s.Handheld ? "All handhelds" : s.Flat ? "All HD consoles" : "All CRT consoles";

    /// <summary>Which games have the filter that is on: this one, all of its console, or all consoles with such a screen.</summary>
    private static IEnumerable<MenuItem> Reach(Retro r, Game g, Action? changed)
    {
        var s = r.Settings;
        void Done() { s.Save(); changed?.Invoke(); }
        string Name(FilterChoice c) => FilterName(r.Filters, Shown(c), only: true);
        string Said(FilterScope scope) => scope switch { FilterScope.Game => "This game", FilterScope.Console => $"All {g.Console.Name} games", _ => Screens(g.Console) };
        MenuItem To(FilterScope scope, string help) => new(Said(scope), () => { s.SpreadFilter(g, scope); Done(); }, Then.Stay, s.ScopeOf(g) == scope)
        {
            Radio = true, Help = help,
            // The others say what they have, so that it is clear what choosing them replaces.
            Value = () => s.ScopeOf(g) == scope ? "" : scope == FilterScope.Screen ? Name(s.ScreenFilter(g.Console)) : scope == FilterScope.Console && s.ConsoleFilters.GetValueOrDefault(g.Console.Id) is { } c ? Name(c) : "",
        };
        yield return new("Applies to", () => { }, Then.Stay)
        {
            Icon = MenuIcons.Pad, Value = () => Said(s.ScopeOf(g)), Help = "Which games use this filter. OK shows how to use it for more or fewer games.",
            Sub = () => new[]
            {
                To(FilterScope.Game, "Other games keep their filter."),
                To(FilterScope.Console, "Includes games you add later. Games with a custom filter keep it."),
                To(FilterScope.Screen, "Applies to these consoles, unless they have a custom filter: " + string.Join(", ", GameSystem.All.Where(o => RetroSettings.SameScreen(o, g.Console)).Select(o => o.Name)) + "."),
            }.Take(GameSystem.All.Count(o => RetroSettings.SameScreen(o, g.Console)) > 1 ? 3 : 2),
        };
        yield return new("Custom filters", () => { }) { Icon = MenuIcons.Rows, Value = () => Count(s.Apart(g, r.Games)), Help = "Consoles and games with a different filter.", Sub = () => Followers(r, g, Name, Done) };
        yield return new("Reset filter", () => { s.DropFilter(g); Done(); }, Then.Stay)
        {
            Icon = MenuIcons.Restart, Help = "Removes this choice. The filter set for the console or for all consoles like it is used instead.",
            Value = () => s.ScopeOf(g) switch { FilterScope.Game => $"To {Name(s.FilterFor(g, FilterScope.Console))}", FilterScope.Console => $"To {Name(s.ScreenFilter(g.Console))}", _ => "–" },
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
        if (consoles.Count + games.Count == 0) { yield return new(s.ScopeOf(g) == FilterScope.Game ? "This filter applies to this game only" : "No custom filters", () => { }, Then.Stay) { Icon = MenuIcons.Check }; yield break; }
        yield return new("Reset all to default", () => { foreach (var c in consoles) s.ConsoleFilters.Remove(c.Id); foreach (var o in games) s.Of(o).Settings.Filter = null; done(); }, Then.Stay)
            { Icon = MenuIcons.Check, Value = () => Count(s.Apart(g, r.Games)) is var n and not "None" ? n : "Done", Help = "Removes all custom filters and uses the current filter." };
        foreach (var c in consoles)
            yield return new(c.Name, () => { s.ConsoleFilters.Remove(c.Id); done(); }, Then.Stay) { Icon = MenuIcons.Chip, Value = () => s.ConsoleFilters.GetValueOrDefault(c.Id) is { } own ? name(own) : "Default", Help = "Press OK to reset to default." };
        foreach (var o in games)
            yield return new(o.Title, () => { s.Of(o).Settings.Filter = null; done(); }, Then.Stay) { Icon = MenuIcons.Pad, Value = () => s.OwnFilter(o) is { } own ? name(own) : "Default", Help = $"{o.Console.Name}. Press OK to reset to default." };
    }

    /// <param name="changed">Takes the new settings into a running game. Null when none runs.</param>
    /// <param name="card">The line for the sound card of a game for DOS, see <see cref="Card"/>. It comes first, since that is where people look when a game is silent.</param>
    public static IEnumerable<MenuItem> Settings(Retro r, Game g, Action? changed, MenuItem? card = null)
    {
        if (card is not null) yield return card;
        var s = r.Settings.Of(g).Settings;
        void Now() { r.Settings.Save(); changed?.Invoke(); }
        MenuItem Choice<T>(string name, string icon, string help, (T Value, string Name)[] all, Func<T> get, Action<T> set) => new(name, () => { }, Then.Stay)
        {
            Icon = icon, Help = help, Value = () => all.FirstOrDefault(a => Equals(a.Value, get()), all[0]).Name,
            Adjust = way => { var at = Array.FindIndex(all, a => Equals(a.Value, get())); set(all[(Math.Max(0, at) + way + all.Length) % all.Length].Value); Now(); },
        };
        MenuItem PointerSpeed() => Choice("Pointer speed", MenuIcons.Pad, "How fast the arrows of a remote move the mouse while you hold them. A short press is always a small step.", [((string?)null, "Standard"), ("slow", "Slow"), ("fast", "Fast")], () => s.Pointer, v => s.Pointer = v);
        var tap = Fit.Port2(g) == "multitap" ? "Automatic: multitap" : Fit.Port2(g) == "scope" ? "Automatic: Super Scope" : "Automatic: controller";
        var (of, super) = (g.Console, g.Console == GameSystem.Snes);
        if (of.Handheld || Myst.Is(g)) yield return Choice("Scaling", MenuIcons.Screen, "Integer scaling keeps every pixel the same size, for a sharper picture.", [((string?)null, "Fit to screen"), ("whole", "Integer")], () => s.Shape, v => s.Shape = v);
        else if (of.Computer) yield return Choice("Aspect ratio", MenuIcons.Screen, "4:3 is how a monitor showed the game. Integer scaling keeps every line the same height.",
            [((string?)null, "4:3"), ("whole", "4:3, integer scaling"), ("square", "Square pixels")], () => s.Shape, v => s.Shape = v);
        else if (of.Id == Remote.Id) yield return Choice("Aspect ratio", MenuIcons.Screen, "Automatic is 16:9 for games that support it, and 4:3 for the others.",
            [((string?)null, "Automatic"), ("whole", "Automatic, integer scaling"), ("square", "Square pixels")], () => s.Shape, v => s.Shape = v);
        else yield return Choice("Aspect ratio", MenuIcons.Screen, "4:3 is how a TV showed the game. Integer scaling keeps every line the same height.",
            [((string?)null, "4:3"), ("whole", "4:3, integer scaling"), ("square", "Square pixels")], () => s.Shape, v => s.Shape = v);
        if (super || of.Id == "nes") yield return Choice("Overscan", MenuIcons.Full, "The top and bottom edges, which TVs didn't show. They are often empty or contain glitches.", [(false, "Hidden"), (true, "Shown")], () => s.AllLines == true, v => s.AllLines = v ? true : null);
        if (of.Id == "n64") yield return Choice("Black borders", MenuIcons.Full, "Crops the black borders that some games have. TVs didn't show them.", [(false, "Hidden"), (true, "Shown")], () => s.AllLines == true, v => s.AllLines = v ? true : null);
        yield return Choice("Volume", MenuIcons.Sound, "The volume of this game only.", [.. new[] { 25, 50, 75, 100, 125, 150, 200 }.Select(v => (v, $"{v} %"))], () => s.Volume ?? 100, v => s.Volume = v == 100 ? null : v);
        if (Myst.Is(g)) yield return Choice("Pointer speed", MenuIcons.Pad, "How fast the controller moves the pointer.", Myst.Speeds, () => s.Speed, v => s.Speed = v);
        else if (of.Id == Dos.Id)
        {
            if (g.Programs.Count > 1) yield return Choice("Startup program", MenuIcons.Play, "The program that starts the game. Applies the next time you start the game.", [((string?)null, "Automatic: " + g.Programs[0]), .. g.Programs.Select(p => ((string?)p, p))], () => s.Program, v => s.Program = v);
            yield return Choice("CPU speed", MenuIcons.Chip, "Older games can run too fast on a newer PC, and newer games too slowly on an older one. Automatic uses the game's release year.",
                [((string?)null, "Automatic"), ("315", "1981: 8088"), ("1320", "1984: 286"), ("4720", "1987: 386"), ("7800", "1989: fast 386"), ("13400", "1990: 486"), ("26800", "1992: fast 486"), ("77000", "1995: Pentium"), ("200000", "1997: Pentium II"), ("max", "Maximum")], () => s.Speed, v => s.Speed = v);
            yield return Choice("Controller", MenuIcons.Pad, "Choose what the controller acts as. Press the left stick to open the on-screen keyboard.",
                [((string?)null, "Automatic"), ("keys", "Keyboard"), ("mouse", "Mouse"), ("gravis", "Gravis GamePad"), ("joystick", "Joystick")], () => s.Port1, v => s.Port1 = v);
            yield return Choice("Right stick", MenuIcons.Pad, "The right trigger clicks, the left one right-clicks. If the game uses them, the shoulder buttons do.",
                [((string?)null, "Automatic"), (DosMouse.Mouse, "Mouse"), (DosMouse.Keys, "Keyboard")], () => s.Aim, v => s.Aim = v);
            yield return Choice("Remote arrows", MenuIcons.Pad, "As a mouse, OK clicks and Back right-clicks. Hold OK to drag, and press it again to drop. Input opens the menu.",
                [((string?)null, RemotePointer.Clicks(g) ? "Automatic: mouse" : "Automatic: arrow keys"), (RemotePointer.Mouse, "Mouse"), (RemotePointer.MouseOnly, "Mouse, Back opens the menu"), (RemotePointer.Keys, "Arrow keys")], () => s.Remote, v => s.Remote = v);
            yield return PointerSpeed();
        }
        if (of.Id == Mac.Id)
        {
            if (Mac.Has(r, false) && Mac.Has(r, true)) yield return Choice("Mac model", MenuIcons.Chip, "The Macintosh Plus (1986) has a small black-and-white screen. The Macintosh II (1987) has a larger screen with 256 colours. Automatic chooses based on the game. Applies the next time you start the game.",
                [((string?)null, "Automatic"), ("plus", "Macintosh Plus"), ("ii", "Macintosh II")], () => s.Machine, v => s.Machine = v);
            var programs = Mac.Programs(g);
            var likely = MacApps.Likely(programs, g.Title);
            yield return Choice("Startup program", MenuIcons.Play, "The program that opens when you start the game. Choose the Mac desktop to use other files on the disk. Applies the next time you start the game.",
                [((string?)null, programs.Count == 0 ? "Automatic" : "Automatic: " + (likely?.Title ?? "Mac desktop")), .. programs.Where(p => p != likely).Select(p => ((string?)p.Path, p.Title)), (MacApps.Desktop, "Mac desktop")], () => s.Program, v => s.Program = v);
            yield return Choice("CPU speed", MenuIcons.Clock, "Newer games run better at a higher speed. Older games may run too fast. Automatic uses the game's release year.",
                [((string?)null, "Automatic"), ("0", "Original"), ("1", "2 times"), ("2", "4 times"), ("3", "8 times"), ("4", "16 times")], () => s.Speed, v => s.Speed = v);
            yield return Choice("D-pad", MenuIcons.Pad, "The left stick always moves the mouse, and the bottom button clicks.", [((string?)null, "Arrow keys"), ("pointer", "Mouse")], () => s.Port1, v => s.Port1 = v);
            yield return Choice("Remote arrows", MenuIcons.Pad, "OK clicks. Hold OK to drag or open a Mac menu, and press it again to let go.", [((string?)null, "Mouse"), ("keys", "Arrow keys")], () => s.Remote, v => s.Remote = v);
            yield return PointerSpeed();
            if (Mac.Systems(r.Library.Games) is { Count: > 1 } all) yield return Choice("Startup disk", MenuIcons.Folder, "The system disk for games that don't include one. Applies the next time you start the game.",
                [((string?)null, "Automatic"), .. all.DistinctBy(d => d.Game.Id).Select(d => ((string?)d.Game.Id, d.Game.Title))], () => s.System, v => s.System = v);
        }
        if (!of.Solid && !of.Computer) yield return Choice("Run-ahead", MenuIcons.Clock, "Reduces input lag. 1 frame works well for most games. Higher values can make movement skip.",
            [(0, "Off"), (1, "1 frame"), (2, "2 frames"), (3, "3 frames")], () => s.Ahead ?? 0, v => s.Ahead = v == 0 ? null : v);
        if (super) yield return Choice("Mode 7 resolution", MenuIcons.Sun, "Sharpens rotating and tilted backgrounds, such as the tracks in racing games.", [(1, "Original"), (2, "2 times"), (4, "4 times"), (8, "8 times")], () => s.Sharper ?? 1, v => s.Sharper = v == 1 ? null : v);
        if (of.Id == "n64") yield return Choice("Rendering resolution", MenuIcons.Sun, "Higher values make 3D graphics sharper. Applies the next time you start the game.",
            [(1, "Original"), (3, "3 times"), (4, "4 times"), (6, "6 times"), (9, "9 times")], () => s.Sharper ?? 4, v => s.Sharper = v == 4 ? null : v);
        if (of.Id == "psx") yield return Choice("Rendering resolution", MenuIcons.Sun, "Higher values make 3D graphics sharper. Can cause glitches in a few games.",
            [(1, "Original"), (2, "2 times")], () => s.Sharper ?? 1, v => s.Sharper = v == 1 ? null : v);
        if (of.Id is "gc" or Remote.Id) yield return Choice("Rendering resolution", MenuIcons.Sun, "Higher values make 3D graphics sharper but need a faster graphics card.",
            [(1, "Original"), (2, "2 times"), (3, "3 times"), (4, "4 times"), (6, "6 times"), (8, "8 times")], () => s.Sharper ?? 3, v => s.Sharper = v == 3 ? null : v);
        if (of.Id == Remote.Id)
        {
            yield return Choice("Controller", MenuIcons.Pad, "Choose what your controller acts as. Not every game supports every type.",
                [((string?)null, "Automatic: " + Remote.Kinds.First(k => k.Id == Remote.KindFor(g)).Name), .. Remote.Kinds.Select(k => ((string?)k.Id, k.Name))], () => s.Port1, v => s.Port1 = v);
            if (Remote.Points(Remote.KindOf(g, s))) yield return Choice("Right stick", MenuIcons.Pad, "What the right stick does with the Wii Remote. Hold the right shoulder button to tilt instead, or to point when this is set to Swing or Tilt.",
                [((string?)null, "Automatic: " + Remote.Uses.First(u => u.Id == Remote.UseFor(g)).Name), .. Remote.Uses.Select(u => ((string?)u.Id, u.Name))], () => s.Aim, v => s.Aim = v);
        }
        if (of.Id == "dc") yield return Choice("Rendering resolution", MenuIcons.Sun, "Higher values make 3D graphics sharper but need a faster graphics card. Applies the next time you start the game.",
            [(1, "Original"), (2, "2 times"), (3, "3 times"), (4, "4 times"), (6, "6 times")], () => s.Sharper ?? 3, v => s.Sharper = v == 3 ? null : v);
        if (of.Id == "xbox") yield return Choice("Rendering resolution", MenuIcons.Sun, "Higher values make 3D graphics sharper but need a faster graphics card. Applies the next time you start the game.",
            [(1, "Original"), (2, "2 times"), (3, "3 times"), (4, "4 times"), (6, "6 times")], () => s.Sharper ?? 3, v => s.Sharper = v == 3 ? null : v);
        if (of.Id == "ps3") yield return Choice("Rendering resolution", MenuIcons.Sun, "Higher values make 3D graphics sharper but need a faster graphics card. Applies the next time you start the game.",
            [(1, "Original"), (2, "2 times"), (3, "3 times"), (4, "4 times")], () => s.Sharper ?? 2, v => s.Sharper = v == 2 ? null : v);
        if (of.Id == "x360") yield return Choice("Rendering resolution", MenuIcons.Sun, "Higher values make 3D graphics sharper but need a faster graphics card. Can cause glitches in a few games. Applies the next time you start the game.",
            [(1, "Original"), (2, "2 times"), (3, "3 times")], () => s.Sharper ?? 2, v => s.Sharper = v == 2 ? null : v);
        if (of.Id == WiiU.Id) yield return Choice("Screen layout", MenuIcons.Screen, "The Wii U shows a second picture on the GamePad. Press View and the right stick together to switch to it and back while you play. Press the right stick there to use the touchscreen.", WiiU.Screens, () => s.Screens, v => s.Screens = v);
        if (of.Id == WiiU.Id) yield return Choice("Rendering resolution", MenuIcons.Sun, "Higher values make 3D graphics sharper but need a faster graphics card. Applies the next time you start the game.",
            [(1, "Original (720p)"), (2, "2 times (1440p)"), (3, "3 times (4K)")], () => s.Sharper ?? 2, v => s.Sharper = v == 2 ? null : v);
        if (of.Id == "ps2") yield return Choice("Rendering resolution", MenuIcons.Sun, "Higher values make 3D graphics sharper but need a faster graphics card. Applies the next time you start the game.",
            [(1, "Original"), (2, "2 times"), (4, "4 times"), (8, "8 times")], () => s.Sharper ?? 4, v => s.Sharper = v == 4 ? null : v);
        if (of.Id == "psx") yield return Choice("PlayStation intro", MenuIcons.Play, ConsoleFiles.Has(r, of) ? "Plays the console's startup screen before the game. Turn it off if the game doesn't start." : "Plays the console's startup screen before the game. Needs a BIOS file, which is missing. See the settings of Retro games.",
            [((bool?)null, r.Settings.Intro ? "Default (on)" : "Default (off)"), (true, "On"), (false, "Off")], () => s.Intro, v => s.Intro = v);
        if (of.Id == "psx") yield return Choice("Controller", MenuIcons.Pad, "Early games only support the digital controller. The left stick then works as the D-pad.",
            [((string?)null, Fit.Sticks(g, new()) ? "Automatic: analog" : "Automatic: digital"), ("sticks", "Analog"), ("pad", "Digital")], () => s.Port1, v => s.Port1 = v);
        if (of.Id == "n64") yield return Choice("Controller accessory", MenuIcons.Pad, "Some games save to the Controller Pak. The Rumble Pak adds vibration.",
            [((string?)null, "Controller Pak (saves)"), ("rumble", "Rumble Pak (vibration)")], () => s.Pak, v => s.Pak = v);
        if (super || of.Id is "nes" or "genesis") yield return Choice("Overclock", MenuIcons.Chip, "Reduces slowdown in busy scenes. Can cause problems in a few games.", [(100, "Original"), (150, "1.5 times"), (200, "2 times"), (300, "3 times"), (400, "4 times")], () => s.Faster ?? 100, v => s.Faster = v == 100 ? null : v);
        if (super || of.Id is "nes" or "sms" or "gg") yield return Choice("Reduce sprite flicker", MenuIcons.Film, "Removes the console's limit on how many sprites it can draw on a line.", [(false, "Off"), (true, "On")], () => s.NoFlicker == true, v => s.NoFlicker = v ? true : null);
        if (of.Id == "gb") yield return Choice("Colours", MenuIcons.Sun, "The colour palette for original Game Boy games.", Fit.Shades, () => s.Shades, v => s.Shades = v);
        if (of.Id is "gbc" or "gba") yield return Choice("Colours", MenuIcons.Sun, "The original screen showed paler colours, and games were designed for it.", [(false, "Original screen"), (true, "Vivid")], () => s.Vivid == true, v => s.Vivid = v ? true : null);
        if (of.Emulator == "mgba") yield return Choice("Frame blending", MenuIcons.Film, "Simulates the slow original screen. Fixes flicker in games that use it for transparency.", [(false, "Off"), (true, "On")], () => s.Blend == true, v => s.Blend = v ? true : null);
        if (super) yield return Choice("Blend columns", MenuIcons.Rows, "Smooths the striped pattern that a few games use for transparent water or fog.",
            [((bool?)null, Fit.Blend(g) ? "Automatic: on" : "Automatic: off"), (true, "On"), (false, "Off")], () => s.Blend, v => s.Blend = v);
        if (super) yield return MenuItem.Heading("Controller ports");
        if (super) yield return Choice("Port 1", MenuIcons.Pad, "Your PC mouse works as the console's mouse. A controller stick can move it too.",
            [((string?)null, Fit.Port1(g) == "mouse" ? "Automatic: mouse" : "Automatic: controller"), ("pad", "Controller"), ("mouse", "Mouse")], () => s.Port1, v => s.Port1 = v);
        if (super) yield return Choice("Port 2", MenuIcons.Pad, "Automatic connects the five-player adapter when three or more controllers are connected. Aim the Super Scope with the mouse or a stick.",
            [((string?)null, tap), ("pad", "Controller"), ("multitap", "Multitap (5 players)"), ("mouse", "Mouse"), ("scope", "Super Scope")], () => s.Port2, v => s.Port2 = v);
        yield return new("Reset to defaults", () => { r.Settings.Of(g).Settings = new() { Filter = s.Filter, Sound = s.Sound, Mode = s.Mode, Card = s.Card }; Now(); }, Then.Close) { Icon = MenuIcons.Restart, Help = "Resets the settings of this game. The picture filter and the sound settings aren't changed." };
    }

    /// <summary>Who plays with which controller.</summary>
    public static IEnumerable<MenuItem> Controllers(Retro r, GameSystem of, Far.Sharing? shared = null)
    {
        yield return MenuItem.Heading(Pieces.Count(r.Pads));
        if (shared is { Ordered: true } && r.Host.Server.Me is { } me)
            foreach (var p in r.Pads.All)
                yield return new(p.Title, () => { }, Then.Stay) { Icon = MenuIcons.Pad, Value = () => Far.ShareMenu.PlaceSaid(shared.PlaceOf(me.Id, shared.SlotOf(p.Player)), Math.Min(5, of.Players)), Adjust = way => shared.Move(me.Id, shared.SlotOf(p.Player), way), Help = "Left and Right change the player, for all games of this party." };
        else foreach (var p in r.Pads.All)
            yield return new(p.Title, () => { }, Then.Stay) { Icon = MenuIcons.Pad, Value = () => $"Player {p.Player + 1}", Adjust = way => r.Pads.Seat(p, (p.Player + way + 5) % 5), Help = "Left and Right change the player." };
        yield return new("Assign buttons", () => r.Host.Open(new PadsScreen(r, of)), Then.Leave) { Icon = MenuIcons.Settings };
    }
}
