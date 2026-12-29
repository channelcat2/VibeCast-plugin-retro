using VibeCast.Core;
namespace VibeCast.Retro;

/// <summary>Games of old consoles and handhelds as an app of VibeCast.</summary>
public sealed class RetroPlugin : IPlugin
{
    private Retro? _retro;

    public void Start(IPluginHost host)
    {
        host.AddPermissions(new("Retro games", [new(Shared.Permission, "Use the retro library", "See and play the games on the server.") { Covers = ["games"] }]));
        var settings = RetroSettings.Load(host.Data, host.Log);
        settings.Use(host.Profile is null ? null : host.ProfileData, host.Log);
        // The settings show whether there are headphones, and Windows takes a moment to say it the first time.
        _ = Task.Run(Room.Output.Ask);
        // Some say the same again and again, up to a few times a second. Once in ten minutes is enough.
        var told = new System.Collections.Concurrent.ConcurrentDictionary<string, long>();
        Core.OnTrouble = said =>
        {
            var (what, now) = (Core.Untimed(said), Environment.TickCount64);
            if (told.TryGetValue(what, out var last) && now - last < 600_000) return;
            if (told.Count > 1000) told.Clear();
            told[what] = now;
            host.Log($"the emulator says: {said}");
        };
        var pads = new Pads(settings, () => host.InFront, host.Later, host.Log);
        pads.Pressed += host.Press;
        var retro = _retro = new Retro(host, settings, new Library(host.Data, host.Log), pads);
        retro.Shared.Pictures += retro.Boxes.Again;
        retro.Shared.Leaving = retro.Unpacked.Forget;
        _ = retro.Borrowed; // Clears what is left from a party before.
        var copy = retro.Shared.Copy;
        copy.Playing = () => host.Playing;
        copy.Brought += p => retro.Shelf.Bring(p.Art ?? []);
        retro.Shelf.Games = () => retro.Shared.Theirs;
        retro.Shared.Changed += retro.Shelf.Wake;
        retro.Shelf.Manual = retro.Papers.ForServer;
        (retro.Shelf.Quiet, retro.Shelf.Idle) = (() => host.Quiet, () => host.Idle);
        retro.Shelf.Start();
        retro.Saves.Shares.Tells += (title, text) => host.Tell(title, text, MenuIcons.People);
        _ = retro.Art; // Made here, since pages ask for it on several threads.
        // Whoever looks at its page sees it there.
        copy.Ended += () =>
        {
            if (!CopyScreen.Seen) host.Tell(copy.Over ? CopyScreen.Result(copy) : "Copying games stopped", copy.Over ? CopyScreen.Details(copy) : copy.Problem ?? "", copy.Over && copy.All.All(c => c.Done) ? MenuIcons.Check : MenuIcons.About);
        };
        host.AddMenu(() => CopyScreen.Lines(retro));
        host.AddApp(new PluginApp("retro", new Look("Retro games", "Nintendo, Sega and more", Look.Rgb(0x2B1B5A), Look.Rgb(0x7E62C9), Look.Rgb(0xB9A7EE),
            [("M7.5 6H16.5A6.5 6.5 0 1 1 13.2 16.8H10.8A6.5 6.5 0 1 1 7.5 6ZM6.6 9V11.1H4.5V12.9H6.6V15H8.4V12.9H10.5V11.1H8.4V9ZM17 8.6A1.2 1.2 0 1 0 17 11A1.2 1.2 0 1 0 17 8.6M17 13A1.2 1.2 0 1 0 17 15.4A1.2 1.2 0 1 0 17 13M14.8 10.8A1.2 1.2 0 1 0 14.8 13.2A1.2 1.2 0 1 0 14.8 10.8M19.2 10.8A1.2 1.2 0 1 0 19.2 13.2A1.2 1.2 0 1 0 19.2 10.8", 1)]),
            () => new GamesScreen(retro)) { Join = item => Join(retro, item), Takes = (page, item) => page is GamesScreen games && games.Takes(item), With = () => retro.With is not null, Follow = (page, sees) => page is GamesScreen games && games.Follow(sees), Games = () => Offered(retro), Party = () => retro.PartyLines?.Invoke() ?? [Far.ShareMenu.Way(retro)] });
        host.AddSettings(() => Options(retro));
        Room.Baker.Folder = System.IO.Path.Combine(host.Data, "light");
        _ = GetReady(retro);
        host.ProfileChanged += () =>
        {
            settings.Use(host.Profile is null ? null : host.ProfileData, host.Log);
            retro.Saves.Rebind();
            if (settings.View == GamesScreen.Room && retro.Library.Looked && retro.Games.Count > 0) Room.RoomScreen.Prepare(retro);
        };
        retro.Theirs.Changed += () => { if (settings.View == GamesScreen.Room && retro.Theirs.Shown) Room.RoomScreen.Prepare(retro); };
    }

    /// <summary>The games, for those who look for something to play in the whole of VibeCast.</summary>
    private static List<AppGame> Offered(Retro retro) =>
        [.. retro.Games.Where(g => !g.Theirs).Select(g => new AppGame(g.Id, g.Title, () => new GamesScreen(retro, new("", PartyItem.Game, g.Id, g.Title, null, "")))
        {
            Detail = g.Console.Name, About = g.Fact is null ? "" : g.About.Text ?? "", Credit = g.About.Article is null ? "" : "Wikipedia, CC BY-SA 4.0", Players = g.Fact?.Players, Rating = ct => retro.Ratings.Of(g.Console.Id, g.About.Article, ct), Genre = g.Fact?.Genre ?? "", Year = g.Fact?.Year, Played = retro.Settings.Games.GetValueOrDefault(g.Id)?.Played,
            Picture = async (width, ct) =>
            {
                try { return await retro.Boxes.Load(g, width, ct); }
                catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or NotSupportedException or System.IO.FileFormatException or ArgumentException) { return null; }
            },
        })];

    /// <summary>What somebody else runs, or a game that somebody asked the host for. In the room it is seen how the game is put into its console, unless it has run for a while.</summary>
    private static Screen Join(Retro retro, PartyItem item)
    {
        if (Far.HostGames.IdOf(item) is { } id)
            return retro.Settings.View == GamesScreen.Room && retro.Theirs.Fresh(item) && Room.RoomScreen.Knows(retro.Theirs.Games, id) ? new GamesScreen(retro, item) : new Far.FarScreen(retro, item);
        if (retro.Library.Looked && retro.Library.Games.Any(g => g.Id == item.Key)) return new GamesScreen(retro, item);
        retro.Host.Tell($"Couldn't open {item.Title}", "It's no longer in your games.", MenuIcons.About);
        return new GamesScreen(retro);
    }

    /// <summary>Once VibeCast has started and nobody waits for anything, what the first visit needs is made ready.</summary>
    private static async Task GetReady(Retro retro)
    {
        await Task.Delay(3500);
        if (retro.Settings.Folder is null && !retro.Shared.Joined) return;
        if (!retro.Library.Looked) await retro.Library.Look(retro.Settings.Folder);
        if (retro.Settings.View == GamesScreen.Room && retro.Games.Count > 0) retro.Host.Later(() => Room.RoomScreen.Prepare(retro));
    }

    public void Stop()
    {
        _retro?.Pads.Dispose();
        _retro?.Boxes.Dispose();
        _retro?.Shared.Dispose();
        _retro?.Shelf.Dispose();
        _retro?.Saves.Dispose();
        _retro?.Theirs.Dispose();
        _retro?.Borrowed.Dispose();
        _retro = null;
    }

    private static readonly int?[] Rooms = [5, 10, 20, 50, 100, null];

    private static IEnumerable<Option> Options(Retro r)
    {
        var s = r.Settings;
        // Otherwise it would seem that a choice here does nothing for them.
        string Apart(GameSystem of) => GameSystem.All.Where(c => RetroSettings.SameScreen(c, of) && s.ConsoleFilters.ContainsKey(c.Id)).Select(c => c.Name).ToList() is { Count: > 0 } own ? $" Custom filter: {string.Join(", ", own)}." : "";
        yield return new("Games", MenuIcons.Folder, "Games folder", () => (s.Folder is null ? "" : $"{s.Folder}. ") + $"Use one folder for all consoles. Subfolders and .zip files are included. Supported files: {GameSystem.Files}. PlayStation games can also be in .7z files.")
            { Value = () => s.Folder is null ? "Choose" : System.IO.Path.GetFileName(s.Folder.TrimEnd('\\')) is { Length: > 0 } n ? n : s.Folder, Do = () => r.Host.Open(new FolderScreen(r)) };
        yield return new("Games", MenuIcons.Wifi, "Server games", () => "Play games stored on a VibeCast server. They download when you play them. You can also download them in advance, manage storage and add your own games.")
            { Value = () => !r.Shared.Joined ? "Not connected" : !r.Shared.Allowed ? "Not allowed" : !s.Shared ? "Hidden" : r.Shared.Title, Do = () => r.Host.Open(new SharedScreen(r)) };
        yield return new("Games", MenuIcons.Save, "Storage for unpacked discs", () => $"PlayStation games in .zip and .7z files are unpacked the first time you play them, so they start faster later. When this limit is reached, the least recently played games are removed. The original files and your saves are kept. {SharedScreen.Bytes(r.Unpacked.Used())} used.")
        {
            Value = () => s.DiscRoom is { } n ? $"{n} GB" : "No limit", Choices = () => [.. Rooms.Select(n => n is null ? "No limit" : $"{n} GB")], At = () => Math.Max(0, Array.IndexOf(Rooms, s.DiscRoom)), Pick = i => { s.DiscRoom = Rooms[i]; s.Save(); },
        };
        yield return new("Games", MenuIcons.Screen, "Theme", () => Room.Themes.All[Room.Themes.Of(s)].About)
        {
            Value = () => Room.Themes.All[Room.Themes.Of(s)].Name, Choices = () => [.. Room.Themes.All.Select(k => k.Name)],
            At = () => Room.Themes.Of(s), Pick = i => Room.Themes.Keep(s, Room.Themes.All[i]),
        };
        yield return new("Games", MenuIcons.Film, "Download artwork", () => "Downloads box art and screenshots from libretro on GitHub (about 250 MB for 800 games), labels and disc art from the LaunchBox Games Database, and ratings of games you win in Play for it from Wikidata. To use your own picture, put it next to the game with the same name. If you use a VibeCast server, artwork is shared through it.")
            { On = () => s.Covers, Do = () => { s.Covers = !s.Covers; s.Save(); r.Boxes.Again(); } };
        yield return new("Games", MenuIcons.People, "Party games", () => Far.ShareMenu.Ways[s.Netplay ? 1 : 0].Help)
        {
            Value = () => Far.ShareMenu.Ways[s.Netplay ? 1 : 0].Name, Choices = () => [.. Far.ShareMenu.Ways.Select(w => w.Name)], At = () => s.Netplay ? 1 : 0, Pick = i => r.Netplay(i == 1),
        };
        yield return new("Controllers", MenuIcons.Pad, "Controllers", () => "Assign players and buttons, and test your controllers.") { Value = () => Pieces.Count(r.Pads).Split('.')[0], Do = () => r.Host.Open(new PadsScreen(r)) };
        yield return new("Controllers", MenuIcons.Remote, "Navigate VibeCast", () => "Use a controller in all of VibeCast, not only in games. The bottom button is OK and the right button is Back.")
            { On = () => s.PadsMove, Do = () => { s.PadsMove = !s.PadsMove; s.Save(); } };
        yield return new("Controllers", MenuIcons.Pad, "Vibration", () => "For supported games on PlayStation, PlayStation 2, PlayStation 3, Nintendo 64, GameCube, Wii, Wii U, Xbox and Xbox 360. For Nintendo 64, choose the Rumble Pak in the game's settings.")
            { On = () => s.Shakes, Do = () => { s.Shakes = !s.Shakes; s.Save(); } };
        yield return new("Controllers", MenuIcons.Play, "Show menu button hint", () => "Briefly shows which button opens the menu when you start your first game, such as “Hold View for the menu”.")
            { On = () => s.MenuHint, Do = () => { s.MenuHint = !s.MenuHint; s.Save(); } };
        yield return new("Games", MenuIcons.Play, "PlayStation intro", () => "Plays the original startup screen before PlayStation games. Skipped when you continue from a save. " + (ConsoleFiles.Has(r, GameSystem.Of("psx")!) ? "You can turn it off for individual games in Game settings."
            : "Needs the PlayStation BIOS, which is missing (512 KB, usually named scph1001.bin). It belongs to Sony, so it isn't included. Copy the BIOS from your console to your games folder, not inside a .zip file. Until then, games start without the intro."))
            { On = () => s.Intro, Do = () => { s.Intro = !s.Intro; s.Save(); } };
        yield return new("Games", MenuIcons.Chip, "BIOS files", () => "Some consoles need BIOS files, which belong to their makers and aren't included. Copy them from your consoles to your games folder.\n\nPlayStation 2: BIOS (4 MB), required.\nPlayStation: BIOS (512 KB), only needed for the intro and a few games.\nXbox: boot ROM (512 bytes) and a BIOS for emulators with Complex, 4627 or Xbox in its name, both required.\nPlayStation 3: system software, downloaded from Sony when you first start a game.\nWii U: keys.txt with the keys of your discs, only needed for .wud and .wux files.")
            { Value = () => $"PlayStation 2: {(ConsoleFiles.Has(r, GameSystem.Of("ps2")!) ? "found" : "missing")}, PlayStation: {(ConsoleFiles.Has(r, GameSystem.Of("psx")!) ? "found" : "built in")}, Xbox: {(ConsoleFiles.Has(r, GameSystem.Of("xbox")!) ? "found" : "missing")}, PlayStation 3: {(ConsoleFiles.Has(r, GameSystem.Of("ps3")!) ? "found" : "missing")}", Do = () => { } };
        yield return new("Picture", FilterMenu.Icon, "Console picture filter", () => "The default filter for consoles that were played on a TV. To choose presets, customize it or set a different filter for a console or game, open the menu while you play." + Apart(GameSystem.Snes))
        {
            Value = () => GameMenu.FilterName(r.Filters, s.Filter),
            Choices = () => [.. r.Filters.Select(f => f.Name).Prepend("Off")],
            At = () => r.Filters.ToList().FindIndex(f => f.Id == s.Filter.Filter) + 1,
            Pick = i => { s.Filter = i == 0 ? new() : new() { Filter = r.Filters[i - 1].Id, Preset = r.Filters[i - 1].Id == "crt" ? RetroSettings.FirstLook : r.Filters[i - 1].Presets.FirstOrDefault()?.Id }; s.Save(); },
        };
        yield return new("Picture", FilterMenu.Icon, "Computer picture filter", () => "The default filter for DOS games." + Apart(GameSystem.Of("dos")!))
        {
            Value = () => GameMenu.FilterName(r.Filters, s.Monitor),
            Choices = () => [.. r.Filters.Select(f => f.Name).Prepend("Off")],
            At = () => r.Filters.ToList().FindIndex(f => f.Id == s.Monitor.Filter) + 1,
            Pick = i => { s.Monitor = i == 0 ? new() : new() { Filter = r.Filters[i - 1].Id, Preset = r.Filters[i - 1].Id == "crt" ? "computer" : r.Filters[i - 1].Presets.FirstOrDefault()?.Id }; s.Save(); },
        };
        yield return new("Picture", FilterMenu.Icon, "Handheld picture filter", () => "The default filter for Game Boy and other handhelds." + Apart(GameSystem.Of("gb")!))
        {
            Value = () => GameMenu.FilterName(r.Filters, s.Handheld),
            Choices = () => [.. r.Filters.Select(f => f.Name).Prepend("Off")],
            At = () => r.Filters.ToList().FindIndex(f => f.Id == s.Handheld.Filter) + 1,
            Pick = i => { s.Handheld = i == 0 ? new() : new() { Filter = r.Filters[i - 1].Id, Preset = r.Filters[i - 1].Presets.FirstOrDefault()?.Id }; s.Save(); },
        };
        yield return new("Sound", MenuIcons.Sound, "Sound for all games", () => "The sound filter simulates old speakers. The sound mode plays games on your surround speakers, if Windows is set up for 5.1 or 7.1. You can choose a different sound for each game in its menu.")
        {
            Value = () => GameMenu.SoundSaid(s.Sound == SoundFilter.Off ? null : GameMenu.SoundName(s.Sound), s.Mode),
            Do = () => r.Host.ShowMenu(() => GameMenu.SoundLines(() => s.Sound, id => { s.Sound = id; s.Save(); }, null, () => s.Mode, c => { s.Mode = c; s.Save(); }, around: Around.Line(() => s.Surround, c => { s.Surround = c; s.Save(); }, null)), "Sound for all games"),
        };
        yield return new("Sound", MenuIcons.Sound, "Game room sounds", () => "Plays sound effects and quiet background sounds in the game room.")
        {
            Value = () => Room.Foley.Ways.FirstOrDefault(w => w.Id == s.RoomSound).Name ?? "On", Choices = () => [.. Room.Foley.Ways.Select(w => w.Name)],
            At = () => Math.Max(0, Array.FindIndex(Room.Foley.Ways, w => w.Id == s.RoomSound)), Pick = i => { s.RoomSound = Room.Foley.Ways[i].Id; s.Save(); },
        };
        // Windows is asked on another thread, as when the plugin started. The answer may be a moment old.
        _ = Task.Run(Room.Output.Ask);
        int Wears() => Math.Max(0, Array.FindIndex(Room.Output.Ways, w => w.Id == (Room.Output.Last is { } o ? s.WearsOn(o.Id) : null)));
        yield return new("Sound", MenuIcons.Sound, "Spatial audio for headphones", () => "Game room sounds come from in front of you, follow what moves and sound like the place your theme shows. Automatic turns this on when Windows detects headphones. If yours are connected to a DAC, amplifier or speaker jack, choose On."
            + (Room.Output.Last is { } o ? $" For {o.Name}, Automatic is {(o.Phones ? "on" : "off")}. VibeCast remembers your choice for each output." : ""))
        {
            Value = () => Room.Output.Ways[Wears()].Name, Choices = () => [.. Room.Output.Ways.Select(w => w.Name)], At = Wears,
            Pick = i => { if (Room.Output.Last is not { } o) return; s.Headphones = new(s.Headphones) { [o.Id] = Room.Output.Ways[i].Id }; s.Save(); },
        };
        yield return new("Picture", MenuIcons.Sun, "Use HDR for games", () => r.Host.Hdr.Supported
            ? "Turns on HDR while you play, so CRT filters look brighter. If HDR is already on in Windows, it's always used."
            : "This display doesn't support HDR.")
            { On = () => s.Hdr, Do = () => { s.Hdr = !s.Hdr; s.Save(); } };
        int[] nits = [150, 200, 250, 300, 400, 500];
        yield return new("Picture", MenuIcons.Sun, "HDR brightness", () => "The brightness of white, in nits. CRTs reached about 150. Use a higher value in bright rooms.")
            { Value = () => $"{s.White} nits", Choices = () => [.. nits.Select(n => $"{n} nits")], At = () => Array.IndexOf(nits, s.White), Pick = i => { s.White = nits[i]; s.Save(); } };
        yield return new("About", MenuIcons.About, "Credits", () => "The emulators are bsnes by Near, Mesen by Sour, BlastEm by Mike Pavone and Gearsystem by Ignacio Sanchez, Mupen64Plus with GLideN64 by Sergey Lipskiy, PCSX ReARMed by notaz, LRPS2 from PCSX2, Dolphin, and DOSBox Pure by Bernhard Schelling, made from DOSBox, and ScummVM, under the GPL 2 or 3, and mGBA by Jeffrey Pfau, under the MPL 2, each with its contributors. SharpCompress by Adam Hathcock, under the MIT licence, unpacks games. What is known about games is from libretro-database and Wikipedia, under CC BY-SA 4.0. The boxes are from libretro-thumbnails, the labels of cartridges and the prints of discs from the LaunchBox Games Database. All of them belong to their makers.") { Do = () => { } };
    }
}
