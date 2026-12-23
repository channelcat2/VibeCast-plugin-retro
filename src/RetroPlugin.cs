using VibeCast.Core;
namespace VibeCast.Retro;

/// <summary>Games of old consoles and handhelds as an app of VibeCast.</summary>
public sealed class RetroPlugin : IPlugin
{
    private Retro? _retro;

    public void Start(IPluginHost host)
    {
        var settings = RetroSettings.Load(host.Data, host.Log);
        Core.OnTrouble = said => host.Log($"the emulator says: {said}");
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
        retro.Shelf.Start();
        _ = retro.Art; // Made here, since pages ask for it on several threads.
        // Whoever looks at its page sees it there.
        copy.Ended += () =>
        {
            if (!CopyScreen.Seen) host.Tell(copy.Over ? CopyScreen.Result(copy) : "Copying games stopped", copy.Over ? CopyScreen.Details(copy) : copy.Problem ?? "", copy.Over && copy.All.All(c => c.Done) ? MenuIcons.Check : MenuIcons.About);
        };
        host.AddMenu(() => CopyScreen.Lines(retro));
        host.AddApp(new PluginApp("retro", new Look("Retro games", "Nintendo, Sega and more", Look.Rgb(0x2B1B5A), Look.Rgb(0x7E62C9), Look.Rgb(0xB9A7EE),
            [("M7.5 6H16.5A6.5 6.5 0 1 1 13.2 16.8H10.8A6.5 6.5 0 1 1 7.5 6ZM6.6 9V11.1H4.5V12.9H6.6V15H8.4V12.9H10.5V11.1H8.4V9ZM17 8.6A1.2 1.2 0 1 0 17 11A1.2 1.2 0 1 0 17 8.6M17 13A1.2 1.2 0 1 0 17 15.4A1.2 1.2 0 1 0 17 13M14.8 10.8A1.2 1.2 0 1 0 14.8 13.2A1.2 1.2 0 1 0 14.8 10.8M19.2 10.8A1.2 1.2 0 1 0 19.2 13.2A1.2 1.2 0 1 0 19.2 10.8", 1)]),
            () => new GamesScreen(retro)) { Join = item => Join(retro, item), Takes = (page, item) => page is GamesScreen games && games.Takes(item), With = () => retro.With is not null, Party = () => [Far.ShareMenu.Way(retro)] });
        host.AddSettings(() => Options(retro));
        Room.Baker.Folder = System.IO.Path.Combine(host.Data, "light");
        _ = GetReady(retro);
        retro.Theirs.Changed += () => { if (settings.View == GamesScreen.Room && retro.Theirs.Shown) Room.RoomScreen.Prepare(retro); };
    }

    /// <summary>What somebody else runs, or a game that somebody asked the host for. In the room it is seen how the game is put into its console, unless it has run for a while.</summary>
    private static Screen Join(Retro retro, PartyItem item)
    {
        if (Far.HostGames.IdOf(item) is { } id)
            return retro.Settings.View == GamesScreen.Room && retro.Theirs.Fresh(item) && Room.RoomScreen.Knows(retro.Theirs.Games, id) ? new GamesScreen(retro, item) : new Far.FarScreen(retro, item);
        if (retro.Library.Looked && retro.Library.Games.Any(g => g.Id == item.Key)) return new GamesScreen(retro, item);
        retro.Host.Tell($"Can't open {item.Title}", "It is not in your games any more.", MenuIcons.About);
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
        string Apart(GameSystem of) => GameSystem.All.Where(c => RetroSettings.SameScreen(c, of) && s.ConsoleFilters.ContainsKey(c.Id)).Select(c => c.Name).ToList() is { Count: > 0 } own ? $" With a filter of their own now: {string.Join(", ", own)}." : "";
        yield return new("Games", MenuIcons.Folder, "Folder with your games", () => (s.Folder is null ? "" : $"{s.Folder}. ") + $"One folder for all consoles. Games are told by the ending of their files, also in .zip files and in folders inside it: {GameSystem.Files}. Games of the PlayStation can be in .7z files too.")
            { Value = () => s.Folder is null ? "Choose" : System.IO.Path.GetFileName(s.Folder.TrimEnd('\\')) is { Length: > 0 } n ? n : s.Folder, Do = () => r.Host.Open(new FolderScreen(r)) };
        yield return new("Games", MenuIcons.Wifi, "Games from the VibeCast server", () => "Games that lie on a server, for everybody who is connected to it. They are fetched when you play them. Here you download them ahead, see how much room they take, and copy your own there.")
            { Value = () => !r.Shared.Joined ? "Not connected" : !s.Shared ? "Hidden" : r.Shared.Title, Do = () => r.Host.Open(new SharedScreen(r)) };
        yield return new("Games", MenuIcons.Save, "Room for unpacked discs", () => $"Games of the PlayStation in .zip and .7z files are unpacked the first time you play them, and start at once from then on. When this is full, those not played for the longest time go first. The archives and your saves stay. {SharedScreen.Bytes(r.Unpacked.Used())} are used now.")
        {
            Value = () => s.DiscRoom is { } n ? $"{n} GB" : "No limit", Choices = () => [.. Rooms.Select(n => n is null ? "No limit" : $"{n} GB")], At = () => Math.Max(0, Array.IndexOf(Rooms, s.DiscRoom)), Pick = i => { s.DiscRoom = Rooms[i]; s.Save(); },
        };
        yield return new("Games", MenuIcons.Rows, "How games are shown", () => GamesScreen.Views.First(v => v.Id == s.View).Help)
        {
            Value = () => GamesScreen.Views.First(v => v.Id == s.View).Name, Choices = () => [.. GamesScreen.Views.Select(v => v.Name)],
            At = () => GamesScreen.Views.ToList().FindIndex(v => v.Id == s.View), Pick = i => { s.View = GamesScreen.Views[i].Id; s.Save(); },
        };
        yield return new("Games", MenuIcons.Screen, "Look of the game room", () => Room.Skin.Of(s.RoomSkin).About + " In the room itself, its menu lets you walk through all of them.")
        {
            Value = () => Room.Skin.Of(s.RoomSkin).Name, Choices = () => [.. Room.Skin.All.Select(k => k.Name)],
            At = () => Math.Max(0, Array.FindIndex(Room.Skin.All, k => k.Id == s.RoomSkin)), Pick = i => { s.RoomSkin = Room.Skin.All[i].Id; s.Save(); },
        };
        yield return new("Games", MenuIcons.Film, "Boxes and pictures from the internet", () => "Gets the box and two pictures of each known game from the collection of libretro on GitHub. They are fetched once, about 250 MB for 800 games, and kept much smaller. The game room also gets the real label or disc print of the games you come to, from the LaunchBox Games Database. A picture beside a game, with the same name, comes first. A VibeCast server keeps them for everybody, and what it has comes from there. Off, nothing is fetched.")
            { On = () => s.Covers, Do = () => { s.Covers = !s.Covers; s.Save(); r.Boxes.Again(); } };
        yield return new("Games", MenuIcons.People, "Games in a party", () => Far.ShareMenu.Ways[s.Netplay ? 1 : 0].Help)
        {
            Value = () => Far.ShareMenu.Ways[s.Netplay ? 1 : 0].Name, Choices = () => [.. Far.ShareMenu.Ways.Select(w => w.Name)], At = () => s.Netplay ? 1 : 0, Pick = i => r.Netplay(i == 1),
        };
        yield return new("Controllers", MenuIcons.Pad, "Controllers", () => "Who plays with which, what their buttons do, and a place to try them.") { Value = () => Pieces.Count(r.Pads).Split('.')[0], Do = () => r.Host.Open(new PadsScreen(r)) };
        yield return new("Controllers", MenuIcons.Remote, "Controllers move through VibeCast", () => "All of VibeCast can be used with a controller, not only the games. The lower button is OK, the right one is Back.")
            { On = () => s.PadsMove, Do = () => { s.PadsMove = !s.PadsMove; s.Save(); } };
        yield return new("Controllers", MenuIcons.Pad, "Controllers shake", () => "In games that know it, on the PlayStation, PlayStation 2, Nintendo 64, GameCube, Xbox and PlayStation 3. For the Nintendo 64, the Rumble Pak has to be chosen in the settings of the game.")
            { On = () => s.Shakes, Do = () => { s.Shakes = !s.Shakes; s.Save(); } };
        yield return new("Controllers", MenuIcons.Play, "Say how the menu opens", () => "The first game you play after opening VibeCast says for a moment which button opens its menu, such as “Hold View for the menu”. Off, no game says it. The button works all the same.")
            { On = () => s.MenuHint, Do = () => { s.MenuHint = !s.MenuHint; s.Save(); } };
        yield return new("Games", MenuIcons.Play, "PlayStation intro", () => "A game of the PlayStation starts the way it did on the console, with Sony's logo and sound. When you continue from a save, it is left out. " + (ConsoleFiles.Has(r, GameSystem.Of("psx")!) ? "Each game can be without it, in its own settings."
            : "It is part of the console's own starting program, often called the BIOS, which is missing: a file of 512 KB, mostly called scph1001.bin or similar. It belongs to Sony, so it is not included. Put the one from your console into the folder with your games, not inside a .zip file. Until then, games start without the intro."))
            { On = () => s.Intro, Do = () => { s.Intro = !s.Intro; s.Save(); } };
        yield return new("Games", MenuIcons.Chip, "Starting programs of consoles", () => "Later consoles have a program of their own inside, which starts the games. It belongs to its maker, so it is not included. The PlayStation 2 needs it: 4 MB, often called the BIOS. The PlayStation works without, since the emulator has its own, but a few games and the intro want the real one: 512 KB. The Xbox needs two: one of 512 bytes from its chip, and its BIOS in the changed version for emulators, with Complex, 4627 or Xbox in its name. Put the files from your consoles into the folder with your games, the others under any name.")
            { Value = () => $"PlayStation 2: {(ConsoleFiles.Has(r, GameSystem.Of("ps2")!) ? "found" : "missing")}, PlayStation: {(ConsoleFiles.Has(r, GameSystem.Of("psx")!) ? "found" : "built in")}, Xbox: {(ConsoleFiles.Has(r, GameSystem.Of("xbox")!) ? "found" : "missing")}, PlayStation 3: {(ConsoleFiles.Has(r, GameSystem.Of("ps3")!) ? "found" : "missing")}", Do = () => { } };
        yield return new("Picture", FilterMenu.Icon, "Picture filter for consoles", () => "For everything that was played on a television. Its presets and parts are in the menu of a game, where you see what they do. A console or a game can have another one." + Apart(GameSystem.Snes))
        {
            Value = () => GameMenu.FilterName(r.Filters, s.Filter),
            Choices = () => [.. r.Filters.Select(f => f.Name).Prepend("Plain")],
            At = () => r.Filters.ToList().FindIndex(f => f.Id == s.Filter.Filter) + 1,
            Pick = i => { s.Filter = i == 0 ? new() : new() { Filter = r.Filters[i - 1].Id, Preset = r.Filters[i - 1].Id == "crt" ? RetroSettings.FirstLook : r.Filters[i - 1].Presets.FirstOrDefault()?.Id }; s.Save(); },
        };
        yield return new("Picture", FilterMenu.Icon, "Picture filter for computers", () => "For DOS. Its monitor had finer dots than a television, so that text could be read." + Apart(GameSystem.Of("dos")!))
        {
            Value = () => GameMenu.FilterName(r.Filters, s.Monitor),
            Choices = () => [.. r.Filters.Select(f => f.Name).Prepend("Plain")],
            At = () => r.Filters.ToList().FindIndex(f => f.Id == s.Monitor.Filter) + 1,
            Pick = i => { s.Monitor = i == 0 ? new() : new() { Filter = r.Filters[i - 1].Id, Preset = r.Filters[i - 1].Id == "crt" ? "computer" : r.Filters[i - 1].Presets.FirstOrDefault()?.Id }; s.Save(); },
        };
        yield return new("Picture", FilterMenu.Icon, "Picture filter for handhelds", () => "For the Game Boy and others with a screen of their own." + Apart(GameSystem.Of("gb")!))
        {
            Value = () => GameMenu.FilterName(r.Filters, s.Handheld),
            Choices = () => [.. r.Filters.Select(f => f.Name).Prepend("Plain")],
            At = () => r.Filters.ToList().FindIndex(f => f.Id == s.Handheld.Filter) + 1,
            Pick = i => { s.Handheld = i == 0 ? new() : new() { Filter = r.Filters[i - 1].Id, Preset = r.Filters[i - 1].Presets.FirstOrDefault()?.Id }; s.Save(); },
        };
        string[] sounds = [SoundFilter.Off, SoundFilter.Match, .. SoundFilter.All.Select(f => f.Id)];
        yield return new("Sound", MenuIcons.Sound, "Sound filter for every game", () => "Makes games sound as through an old loudspeaker. “Match the picture” goes with the picture filter: a television sounds like a television. Each game can have another one.")
        {
            Value = () => GameMenu.SoundName(s.Sound), Choices = () => [.. sounds.Select(GameMenu.SoundName)], At = () => Math.Max(0, Array.IndexOf(sounds, s.Sound)), Pick = i => { s.Sound = sounds[i]; s.Save(); },
        };
        string[] modes = [SoundMode.Off, .. SoundMode.All.Select(m => m.Id)];
        yield return new("Sound", SoundMenu.Icon, "Sound mode for every game", () => "Fills your surround speakers with games in stereo or mono. Each game can have another one, and clearer voices or Night, in its menu. Windows has to be set up for 5.1 or 7.1.")
        {
            Value = () => s.Mode.Name, Choices = () => [.. modes.Select(m => SoundMode.Of(m)?.Name ?? "Off")], At = () => Math.Max(0, Array.IndexOf(modes, s.Mode.Mode)), Pick = i => { s.Mode = s.Mode with { Mode = modes[i] }; s.Save(); },
        };
        yield return new("Sound", MenuIcons.Sound, "Sounds of the game room", () => "Boxes, cartridges, discs and consoles sound like what they are made of. In the background there is what one hears through the window of each room, very quietly.")
        {
            Value = () => Room.Foley.Ways.FirstOrDefault(w => w.Id == s.RoomSound).Name ?? "On", Choices = () => [.. Room.Foley.Ways.Select(w => w.Name)],
            At = () => Math.Max(0, Array.FindIndex(Room.Foley.Ways, w => w.Id == s.RoomSound)), Pick = i => { s.RoomSound = Room.Foley.Ways[i].Id; s.Save(); },
        };
        yield return new("Picture", MenuIcons.Sun, "Use HDR for games", () => r.Host.Hdr.Supported
            ? "Switches the screen to HDR while you play. The dots of the picture tube can then shine as bright as real ones, so the picture is not darker for having them. When Windows is in HDR already, this happens by itself."
            : "The screen says that it can't show HDR.")
            { On = () => s.Hdr, Do = () => { s.Hdr = !s.Hdr; s.Save(); } };
        int[] nits = [150, 200, 250, 300, 400, 500];
        yield return new("Picture", MenuIcons.Sun, "Brightness in HDR", () => "How bright white is, in nits. A picture tube had about 150, and a bright room wants more.")
            { Value = () => $"{s.White} nits", Choices = () => [.. nits.Select(n => $"{n} nits")], At = () => Array.IndexOf(nits, s.White), Pick = i => { s.White = nits[i]; s.Save(); } };
        yield return new("About", MenuIcons.About, "Where it all comes from", () => "The emulators are bsnes by Near, Mesen by Sour, BlastEm by Mike Pavone and Gearsystem by Ignacio Sanchez, Mupen64Plus with GLideN64 by Sergey Lipskiy, PCSX ReARMed by notaz, LRPS2 from PCSX2, Dolphin, and DOSBox Pure by Bernhard Schelling, made from DOSBox, under the GPL 2 or 3, and mGBA by Jeffrey Pfau, under the MPL 2, each with its contributors. SharpCompress by Adam Hathcock, under the MIT licence, unpacks games. What is known about games is from libretro-database and Wikipedia, under CC BY-SA 4.0. The boxes are from libretro-thumbnails, the labels of cartridges and the prints of discs from the LaunchBox Games Database. All of them belong to their makers.") { Do = () => { } };
    }
}
