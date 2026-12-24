using System.IO;
using System.IO.Compression;
using System.Text;
using SDL;
using VibeCast.Core;
using Xunit;
using static SDL.SDL3;

namespace VibeCast.Retro.Tests;

public sealed class PartsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("retro parts ").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void ThePlayStation3IsToldWhoHasAController()
    {
        Assert.Equal(0b1, Runner.Seats([])); // Only a remote.
        Assert.Equal(0b11, Runner.Seats([0, 1]));
        Assert.Equal(0b1001, Runner.Seats([3, -1, 7])); // One that is only for watching, and one too many.
    }

    [Theory]
    [InlineData("Legend of Zelda, The - A Link to the Past (USA) (Rev 1)", "The Legend of Zelda: A Link to the Past", "USA, Rev 1")]
    [InlineData("Super Mario World (USA)", "Super Mario World", "USA")]
    [InlineData("Tetris Attack (USA) (En)", "Tetris Attack", "USA")]
    [InlineData("My_Game (v2) [!]", "My Game", "v2")]
    [InlineData("(Only) Brackets", "(Only) Brackets", "Only")]
    public void Names(string file, string title, string tags) => Assert.Equal((title, tags), Game.Split(file));

    [Fact]
    public void KnownGamesHaveFacts()
    {
        Assert.True(Facts.Of(GameSystem.Snes).Games.Count > 6000);
        var crc = Facts.Of(GameSystem.Snes).Games.First(g => g.Value.Name.StartsWith("Super Bomberman 2 (USA)")).Key;
        var g = Game.Of("x.sfc", null, Convert.ToUInt32(crc, 16), 1);
        Assert.Equal("Super Bomberman 2", g.Title);
        Assert.True(g.Players >= 4);
        Assert.Contains("Bomberman", g.About.Text);
        Assert.Equal('S', g.Letter);
        Assert.NotNull(g.Fact!.Box);
        Assert.Equal(Device.Controller, Fit.Second(g, new(), 2));
        Assert.Equal(Device.Multitap, Fit.Second(g, new(), 3));
        Assert.Equal(Device.Mouse, Fit.Second(g, new() { Port2 = "mouse" }, 3));
        // Every number in the list leads somewhere.
        Assert.All(Facts.Of(GameSystem.Snes).Games.Values, f =>
        {
            Assert.True(f.Text is null || f.Text < Facts.Of(GameSystem.Snes).Texts.Length);
            foreach (var n in new[] { f.Box, f.Scene, f.Opening, f.Logo }) Assert.True(n is null || n < Facts.Of(GameSystem.Snes).Pictures.Length);
        });
    }

    [Theory]
    [InlineData("Mario Paint (Japan, USA)", Device.Mouse, Device.Controller)]
    [InlineData("Super Scope 6 (USA)", Device.Controller, Device.SuperScope)]
    [InlineData("Something Else", Device.Controller, Device.Controller)]
    public void WhatFits(string name, object one, object two)
    {
        var g = Game.Of(name + ".sfc", null, 1, 1);
        Assert.Equal(((Device)one, (Device)two), (Fit.First(g, new()), Fit.Second(g, new(), 5)));
    }

    [Fact]
    public async Task FindsGames()
    {
        var games = Directory.CreateDirectory(Path.Combine(_folder, "games", "in ner")).Parent!.FullName;
        byte[] a = new byte[0x8000], b = new byte[0x8000];
        (a[5], b[5]) = (1, 2);
        File.WriteAllBytes(Path.Combine(games, "B game (USA).sfc"), a);
        File.WriteAllBytes(Path.Combine(games, "in ner", "Same with a header.smc"), [.. new byte[512], .. a]);
        File.WriteAllText(Path.Combine(games, "notes.txt"), "no");
        File.WriteAllText(Path.Combine(games, "broken.zip"), "no");
        using (var z = ZipFile.Open(Path.Combine(games, "in ner", "packed.zip"), ZipArchiveMode.Create))
        {
            using (var s = z.CreateEntry("read me.txt").Open()) s.Write("x"u8);
            using (var s = z.CreateEntry("The A game.sfc").Open()) s.Write(b);
        }
        using (var z = ZipFile.Open(Path.Combine(games, "other.zip"), ZipArchiveMode.Create)) z.CreateEntry("photo.jpg");
        var library = new Library(_folder, _ => { });
        await library.Look(games);
        Assert.Equal(["The A game", "B game"], library.Games.Select(g => g.Title));
        Assert.Null(library.Problem);
        // A second one knows them without reading them, and a missing folder is told.
        var again = new Library(_folder, _ => { });
        await again.Look(games);
        Assert.Equal(library.Games.Select(g => g.Id), again.Games.Select(g => g.Id));
        await again.Look(Path.Combine(_folder, "gone"));
        Assert.NotNull(again.Problem);

        // Packed: unpacked to run, and a save beside it is taken over once.
        var packed = library.Games[0];
        File.WriteAllText(Path.ChangeExtension(packed.Path, ".srm"), "save");
        var saves = new Saves(_folder, packed);
        var (rom, folder) = saves.Prepare(packed, _folder);
        Assert.Equal(b, File.ReadAllBytes(rom));
        var mine = Path.Combine(folder, Path.GetFileNameWithoutExtension(rom) + ".srm");
        Assert.Equal("save", File.ReadAllText(mine));
        File.WriteAllText(mine, "newer");
        saves.Prepare(packed, _folder);
        Assert.Equal("newer", File.ReadAllText(mine));
        // The file was renamed: the save goes along.
        var renamed = packed with { Path = Path.Combine(games, "Other name.sfc"), Inside = null };
        var (_, same) = saves.Prepare(renamed, _folder);
        Assert.Equal("newer", File.ReadAllText(Path.Combine(same, "Other name.srm")));
    }

    [Fact]
    public void KeepsPlaces()
    {
        var saves = new Saves(_folder, Game.Of("x.sfc", null, 7, 1));
        Assert.Null(saves.Read("1"));
        Assert.Throws<InvalidDataException>(() => saves.Write("1", [], null));
        var state = Encoding.UTF8.GetBytes(new string('a', 5000));
        saves.Write("1", state, null);
        Assert.Equal(state, saves.Read("1"));
        Assert.NotNull(saves.When("1"));
        File.WriteAllText(Path.Combine(saves.Folder, "2.state"), "broken");
        Assert.Null(saves.Read("2"));
        saves.Delete("1");
        Assert.Null(saves.When("1"));
    }

    [Fact]
    public void Shapes()
    {
        Assert.Equal(4f / 3, Stills.Shape(256, 224, "tv", false));
        Assert.Equal(256f / 224, Stills.Shape(512, 448, "square", false));
        Assert.Equal(16f / 9, Stills.Shape(640, 480, "tv", false, true));
        Assert.Equal(1.5f, Stills.Shape(240, 160, "tv", true));
        var tv = Stage.Place(3840, 2160, 224, 4f / 3, "tv");
        Assert.Equal((480f, 0f, 2880f, 2160f), tv);
        var whole = Stage.Place(3840, 2160, 224, 4f / 3, "whole");
        Assert.Equal(0, whole.H % 224);
        Assert.Equal(2016, whole.H);
        var square = Stage.Place(1080, 1920, 224, 4f / 3, "square");
        Assert.Equal(1080, square.W);
        Assert.InRange(square.H, 944, 946);
    }

    /// <summary>The picture tube draws as many lines as the console sent, however fine the picture is that the emulator makes.</summary>
    [Fact]
    public void Lines()
    {
        Assert.Equal((224, 256), Stage.GridOf(256, 224));
        Assert.Equal((224, 256), Stage.GridOf(1024, 896)); // Finer tilted ground.
        Assert.Equal((288, 320), Stage.GridOf(320, 288));
        Assert.Equal((240, 320), Stage.GridOf(1280, 960, 240));
        Assert.Equal((480, 640), Stage.GridOf(1280, 960, 480)); // Nintendo 64, every other line at a time.
        Assert.Equal((576, 768), Stage.GridOf(1280, 960, 576));
        Assert.Equal((480, 640), Stage.GridOf(1920, 1440, Fit.LinesOf(1440, 3)));
        Assert.Equal((448, 640), Stage.GridOf(2560, 1792, Fit.LinesOf(1792, 4)));
        Assert.Equal((224, 320), Stage.GridOf(1280, 896, Fit.LinesOf(896, 4)));
        Assert.Equal(480, Fit.LinesOf(1440, 2)); // 720 lines are too many for a television.
        Assert.Equal(0, Fit.LinesOf(960, 0));
    }

    /// <summary>A picture with black edges, in points: a color in the middle.</summary>
    private static unsafe void Look(Edges e, int w, int h, int left, int top, int right, int bottom, int times = 1)
    {
        var p = new byte[w * h * 4];
        for (var y = top; y < h - bottom; y++) p.AsSpan((y * w + left) * 4, (w - left - right) * 4).Fill(120);
        fixed (byte* b = p) for (var i = 0; i < times; i++) e.See(b, w, h);
    }

    [Fact]
    public void FindsBlackEdges()
    {
        var e = new Edges();
        Look(e, 1280, 960, 16, 0, 14, 12, Edges.Often - 1);
        Assert.Null(e.Known); // It may only have been a moment.
        Look(e, 1280, 960, 16, 0, 14, 12);
        Assert.Equal((4, 0, 4, 3), Edges.Whole(e.Now, 240, 320));
        Assert.Equal((8, 0, 7, 6), Edges.Whole(e.Now, 480, 640));
        Look(e, 1280, 960, 60, 60, 60, 60, 100); // A smaller picture hides nothing more.
        Look(e, 1280, 960, 0, 0, 1280, 0, 100); // Nor does a black one.
        Assert.Equal((4, 0, 4, 3), Edges.Whole(e.Now, 240, 320));
        var next = new Edges(e.Known);
        Assert.Equal(e.Now, next.Now);
        Look(next, 1280, 960, 0, 0, 14, 0); // Something is there after all.
        Assert.Equal((0, 0, 4, 0), Edges.Whole(next.Now, 240, 320));
        var film = new Edges();
        Look(film, 1280, 960, 0, 120, 0, 120, 100); // The bars of a wide film are meant.
        Assert.Equal((0, 0, 0, 0), Edges.Whole(film.Now, 240, 320));
        var logo = new Edges();
        Look(logo, 1280, 960, 600, 30, 600, 30, 100); // Something small on black.
        Assert.Equal((0f, 0f, 0f, 0f), logo.Now);
        Assert.Null(new Edges([2, 0, 0, 0]).Known);
    }

    [Fact]
    public unsafe void HidesWhatAGameNeverClears()
    {
        Assert.Null(Fit.Unswept(Game.Of("Star Fox (USA).sfc", null, 1, 1)));
        Assert.Null(Fit.Unswept(Game.Of("Another Game (USA).z64", null, 1, 1)));
        var part = Fit.Unswept(Game.Of("Star Fox 64 (USA) (Rev 1).z64", null, 1, 1))!;
        var e = new Edges(part);
        foreach (var (w, h) in new[] { (320, 240), (1280, 960), (2880, 2160) })
        {
            var p = new byte[w * h * 4];
            Array.Fill(p, (byte)200); // Rubbish everywhere.
            fixed (byte* b = p) { Edges.Sweep(b, w, h, part); e.See(b, w, h); }
            byte At(int x, int y) => p[(y * w + x) * 4];
            var n = w / 40;
            Assert.Equal((0, 0, 0, 0), (At(n - 1, h / 2), At(w - n, h / 2), At(w / 2, n - 1), At(w / 2, h - n)));
            Assert.Equal((200, 200, 200, 200), (At(n, h / 2), At(w - n - 1, h / 2), At(w / 2, n), At(w / 2, h - n - 1)));
        }
        Assert.Equal((8, 8, 8, 8), Edges.Whole(e.Now, 240, 320));
    }

    [Fact]
    public void KnowsWhichGamesLeaveARim()
    {
        float[]? Of(string file) => Fit.Unswept(Game.Of(file, null, 1, 1));
        foreach (var n in new[] { "Super Smash Bros. (USA).z64", "Super Smash Bros. (Europe) (En,Fr,De).z64", "Nintendo All-Star! Dairantou Smash Brothers (Japan).z64" })
            Assert.Equal([10f / 320, 10f / 240, 10f / 320, 10f / 240], Of(n)!);
        Assert.Equal(8f / 320, Of("Lylat Wars (Europe) (En,Fr,De).z64")![0]);
        Assert.Null(Of("Super Mario 64 (USA).z64"));
    }

    /// <summary>A picture whose outermost points are rubbish, or not, and a memory with the limits a game set.</summary>
    private static unsafe Rim Rimmed(int rubbish, int pictures, Rim? rim = null, params (int L, int T, int R, int B)[] limits)
    {
        var (w, h) = (1280, 960);
        var memory = new uint[0x200000];
        for (var i = 0; i < limits.Length; i++)
            (memory[0x40000 * i + 0x1234], memory[0x40000 * i + 0x1235]) = (0xED000000 | (uint)limits[i].L << 14 | (uint)limits[i].T << 2, (uint)limits[i].R << 14 | (uint)limits[i].B << 2);
        var p = new byte[w * h * 4];
        rim ??= new();
        for (var n = 0; n < pictures; n++)
        {
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    var outside = x < rubbish * 4 || y < rubbish * 4 || x >= w - rubbish * 4 || y >= h - rubbish * 4;
                    p.AsSpan((y * w + x) * 4, 4).Fill((byte)(outside ? (x / 4 * 7 + y / 4 * 13 + n % 3 * 90) % 256 : 60 + x / 16 + y / 16));
                }
            fixed (byte* b = p) rim.See(memory, b, w, h);
        }
        return rim;
    }

    [Fact]
    public void FindsARimByItself()
    {
        var rim = Rimmed(10, 70, null, (10, 10, 310, 230), (10, 160, 310, 230));
        Assert.Equal([10f / 320, 10f / 240, 10f / 320, 10f / 240], rim.Found!);
        Assert.NotNull(Rimmed(10, 16, rim).Found); // Nothing while it loads.
        Assert.NotNull(Rimmed(10, 16, rim, (10, 10, 160, 230)).Found);
        // It draws everywhere after all.
        Assert.Null(Rimmed(0, 16, rim, (10, 10, 310, 230), (0, 0, 320, 240)).Found);
        Assert.Equal([20f / 640, 20f / 480, 20f / 640, 20f / 480], Rimmed(10, 70, null, (20, 20, 620, 460)).Found!);
    }

    [Fact]
    public void LeavesAFullPictureAlone()
    {
        Assert.Null(Rimmed(0, 70, null, (10, 10, 310, 230)).Found); // The picture goes on beyond the limit.
        Assert.Null(Rimmed(10, 70, null, (0, 0, 320, 240), (10, 10, 310, 230)).Found); // It may draw there.
        Assert.Null(Rimmed(10, 70, null, (0, 0, 320, 240)).Found);
        Assert.Null(Rimmed(10, 70).Found);
        Assert.Null(Rimmed(10, 70, null, (10, 10, 160, 230)).Found); // Half of a divided picture.
        Assert.Null(Rimmed(10, 70, null, (40, 40, 280, 200)).Found); // Too wide to be a rim.
    }

    [Fact]
    public void ConsolesBeginWithAVividTube()
    {
        FilterChoice Of(string text)
        {
            File.WriteAllText(Path.Combine(_folder, "settings.json"), text);
            return RetroSettings.Load(_folder, _ => { }).Filter;
        }
        Assert.Equal("vivid", RetroSettings.Load(Path.Combine(_folder, "nothing"), _ => { }).Filter.Preset);
        Assert.Equal("vivid", Of("""{ "Filter": { "Filter": "crt", "Preset": "trinitron" } }""").Preset);
        Assert.Equal("vivid", Of("""{ "Filter": { "Filter": "crt", "Preset": "tv" }, "Looks": 1 }""").Preset);
        Assert.Equal("tv", Of("""{ "Filter": { "Filter": "crt", "Preset": "tv" }, "Looks": 2 }""").Preset); // Chosen since.
        Assert.Equal("tv", Of("""{ "Filter": { "Filter": "crt", "Preset": "tv", "Values": { "bend": 0 } }, "Looks": 1 }""").Preset);
        var g = Game.Of("Some Game (USA).sfc", null, 1, 1);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), $$"""{ "Looks": 1, "Games": { "{{g.Id}}": { "Settings": { "Filter": { "Filter": "crt", "Preset": "tv" } } } } }""");
        Assert.Equal("tv", RetroSettings.Load(_folder, _ => { }).FilterFor(g).Preset); // Somebody gave it to this game.
        Assert.Equal("trinitron", Of("""{ "Filter": { "Filter": "crt", "Preset": "trinitron" }, "Looks": 1 }""").Preset); // Chosen since.
        Assert.Equal("trinitron", Of("""{ "Filter": { "Filter": "crt", "Preset": "trinitron", "Values": { "bend": 0 } } }""").Preset);
        Assert.Equal("arcade", Of("""{ "Filter": { "Filter": "crt", "Preset": "arcade" } }""").Preset);
        Assert.Null(Of("""{ "Filter": { } }""").Filter);
    }

    [Fact]
    public void BindsButtons()
    {
        var pad = new Pads.Pretended(0);
        var b = new Binding(pad, [Button.B, Button.A, Button.Up]);
        Assert.False(b.Look([Pad.South])); // Still held from choosing the menu.
        Assert.False(b.Look([]));
        Assert.True(b.Look([Pad.East])); // What was A before. So A gets the button that B had.
        Assert.Equal([Pad.East], b.Bound[Button.B]);
        Assert.Equal([Pad.South], b.Bound[Button.A]);
        Assert.False(b.Look([Pad.East]));
        b.Skip();
        Assert.False(b.Look([]));
        Assert.True(b.Look([Pad.Up]));
        Assert.Contains(Pad.StickUp, b.Bound[Button.Up]);
        Assert.Null(b.Asked);
        pad.Bound = b.Bound;
        pad.Down1.Add(Pad.East);
        Assert.Equal(1 << (int)Button.B, pad.Buttons);
    }

    [Theory]
    [InlineData(Pad.Start, Nav.Escape), InlineData(Pad.North, Nav.Menu), InlineData(Pad.RightTrigger, Nav.Forward), InlineData(Pad.LeftTrigger, Nav.Rewind), InlineData(Pad.OtherLeft, Nav.Previous), InlineData(Pad.OtherRight, Nav.Next)]
    public void OpensMenus(int button, Nav nav)
    {
        var pad = new Pads.Pretended(0);
        pad.Down1.Add(button);
        Assert.Equal([nav], new PadMenu().Next([pad], 0, true));
    }

    [Fact]
    public void LeavesTheLogoToVibeCast()
    {
        var pad = new Pads.Pretended(0);
        pad.Down1.Add(Pad.Guide);
        Assert.Empty(new PadMenu().Next([pad], 0, true)); // Or the press that opens the menu of a game would close it again.
    }

    [Fact]
    public void RepeatsWhileHeld()
    {
        var pad = new Pads.Pretended(0);
        var menu = new PadMenu();
        pad.Down1.Add(Pad.South);
        Assert.Empty(menu.Next([pad], 0, false)); // Held in the game, so it does nothing after it.
        Assert.Empty(menu.Next([pad], 10, true));
        pad.Down1.Clear();
        menu.Next([pad], 20, true);
        pad.Down1.Add(Pad.Down);
        Assert.Equal([Nav.Down], menu.Next([pad], 1000, true));
        Assert.Empty(menu.Next([pad], 1200, true));
        Assert.Equal([Nav.Down], menu.Next([pad], 1400, true));
        Assert.Equal([Nav.Down], menu.Next([pad], 1500, true));
    }

    /// <summary>A controller that SDL itself pretends goes the whole way a real one does.</summary>
    [Fact]
    public unsafe void ReadsControllers()
    {
        var settings = RetroSettings.Load(_folder, _ => { });
        var front = true;
        var pressed = new List<Nav>();
        using var pads = new Pads(settings, () => front, a => { lock (pressed) a(); }, _ => { });
        pads.Pressed += pressed.Add;
        bool Until(Func<bool> so) { for (var i = 0; i < 400; i++) { if (so()) return true; Thread.Sleep(10); } return false; }
        Assert.True(Until(() => SDL_WasInit(SDL_InitFlags.SDL_INIT_GAMEPAD) != 0));
        var before = pads.Count;
        SDL_VirtualJoystickDesc d = default;
        (d.version, d.type, d.naxes, d.nbuttons) = ((uint)sizeof(SDL_VirtualJoystickDesc), (ushort)SDL_JoystickType.SDL_JOYSTICK_TYPE_GAMEPAD, 6, 15);
        var id = SDL_AttachVirtualJoystick(&d);
        Assert.True(id != 0, SDL_GetError());
        try
        {
            Assert.True(Until(() => pads.All.Count == before + 1), "The controller was not found.");
            var pad = pads.All[^1];
            Assert.True(pad.Known);
            var stick = SDL_GetJoystickFromID(id);
            Assert.True(stick is not null);
            void Hold(int b, bool on) => SDL_SetJoystickVirtualButton(stick, b, on);
            int Held() { var h = 0; pads.Read(_ => h = pad.Buttons); return h; }
            Hold(Pad.South, true);
            Assert.True(Until(() => { lock (pressed) return pressed.Contains(Nav.Select); }), "The press did not arrive.");
            Assert.Equal(1 << (int)Button.B, Held());
            // In a game its buttons are not for moving through the pages.
            pads.Taken = true;
            Hold(Pad.South, false);
            lock (pressed) pressed.Clear();
            Hold(Pad.Up, true);
            Hold(Pad.Start, true);
            Assert.Equal(1 << (int)Button.Up | 1 << (int)Button.Start, Held());
            Thread.Sleep(60);
            Assert.Empty(pressed);
            // Another program is in front, so it is let go.
            front = false;
            Assert.True(Until(() => pads.All.Count == 0));
            Assert.True(pads.Count >= 1);
        }
        finally { SDL_DetachVirtualJoystick(id); }
    }

    /// <summary>The filter and the mode are in one menu. Left and Right reach every choice of both, and so do their lists.</summary>
    [Fact]
    public void SoundInOneMenu()
    {
        var (filter, mode) = (SoundFilter.Off, new SoundChoice { Night = true });
        List<MenuItem> Lines() => [.. GameMenu.SoundLines(() => filter, f => filter = f, () => new() { Filter = "crt", Preset = "arcade" }, () => mode, m => mode = m)];
        Assert.Equal(["Sound filter", "Sound mode"], Lines().Take(2).Select(l => l.Label));

        string[] filters = [SoundFilter.Off, SoundFilter.Match, .. SoundFilter.All.Select(f => f.Id)], modes = [SoundMode.Off, .. SoundMode.All.Select(m => m.Id)];
        foreach (var id in filters) { Assert.Equal(id, filter); Lines()[0].Adjust!(1); }
        foreach (var id in modes) { Assert.Equal(id, mode.Mode); Lines()[1].Adjust!(1); }
        Assert.Equal((SoundFilter.Off, SoundMode.Off), (filter, mode.Mode)); // Around once.
        Lines()[0].Adjust!(-1);
        Assert.Equal(filters[^1], filter);

        foreach (var (i, id) in filters.Index()) { Lines()[0].Sub!().ElementAt(i).Do(); Assert.Equal(id, filter); Assert.Equal(i, Lines()[0].Sub!().ToList().FindIndex(c => c.Current)); }
        foreach (var (i, id) in modes.Index()) { Lines()[1].Sub!().ElementAt(i).Do(); Assert.Equal(id, mode.Mode); Assert.Equal(i, Lines()[1].Sub!().ToList().FindIndex(c => c.Current)); }
        Assert.Equal((filters.Length, modes.Length), (Lines()[0].Sub!().Count(), Lines()[1].Sub!().Count()));
        Assert.True(mode.Night); // What goes with a mode stays.
        filter = SoundFilter.Match;
        Assert.Equal(("Match picture filter", "Arcade cabinet"), (Lines()[0].Value!(), Lines()[0].Sub!().ElementAt(1).Value!()));

        Assert.Equal("Standard", GameMenu.SoundSaid(null, new()));
        Assert.Equal("Video tape", GameMenu.SoundSaid("Video tape", new()));
        Assert.Equal("Cinema", GameMenu.SoundSaid(null, new() { Mode = "cinema" }));
        Assert.Equal("Video tape, Cinema", GameMenu.SoundSaid("Video tape", new() { Mode = "cinema" }));
    }

    /// <summary>Every sound filter is about as loud as none, never breaks, and does what its name says.</summary>
    [Fact]
    public void SoundFilters()
    {
        const int rate = 48000;
        static double Loud(ReadOnlySpan<short> s) { double sum = 0; foreach (var v in s) sum += (double)v * v; return Math.Sqrt(sum / s.Length); }
        static short[] Tone(double hz, double much, bool one = false) => [.. Enumerable.Range(0, rate).SelectMany(i => { var v = (short)(Math.Sin(i * 2 * Math.PI * hz / rate) * much); return new[] { v, one ? (short)0 : v }; })];
        foreach (var f in SoundFilter.All)
        {
            // Something like music: chords with overtones, and a beat.
            var music = new short[rate * 4];
            for (var i = 0; i < music.Length / 2; i++)
            {
                var t = i / (double)rate;
                var v = new[] { 110.0, 220, 277, 330, 440, 880, 1320, 2640, 5280 }.Sum(h => Math.Sin(t * 2 * Math.PI * h) * 1500 / Math.Sqrt(h / 110)) * (0.4 + 0.6 * Math.Exp(-(t % 0.5) * 6));
                music[i * 2] = music[i * 2 + 1] = (short)v;
            }
            var before = Loud(music);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            new SoundRun(f, rate).Work(music);
            Assert.True(clock.ElapsedMilliseconds < 600, $"{f.Id} took {clock.ElapsedMilliseconds} ms for two seconds");
            Assert.True(Loud(music) / before is > 0.5 and < 2, $"{f.Id} is {Loud(music) / before:0.00} times as loud");

            var loudest = Tone(440, 32767);
            new SoundRun(f, rate).Work(loudest);
            Assert.Contains(loudest, v => v > 5000);

            var one = Tone(1000, 8000, true);
            new SoundRun(f, rate).Work(one);
            var right = Loud([.. one.Where((_, i) => i % 2 == 1)]) / Loud([.. one.Where((_, i) => i % 2 == 0)]);
            Assert.InRange(right, f.Width == 0 ? 0.95 : 0, f.Width == 1 ? 0.05 : 1.05);

            var (low, middle) = (Tone(f.Low / 3, 6000), Tone(1200, 6000));
            new SoundRun(f, rate).Work(low);
            new SoundRun(f, rate).Work(middle);
            Assert.True(Loud(low) < Loud(middle) / 8, $"{f.Id} lets too much bass through");

            var quiet = new short[rate * 2];
            new SoundRun(f, rate).Work(quiet);
            Assert.True(Loud(quiet) <= 250, $"{f.Id} hisses with {Loud(quiet):0}");
        }
    }

    [Fact]
    public void SoundMatchesThePicture()
    {
        static FilterChoice Of(string? filter, string? preset = null) => new() { Filter = filter, Preset = preset };
        Assert.Null(SoundFilter.Of(new RetroSettings().Sound, Of("crt", "trinitron"))); // Off unless somebody wants it.
        Assert.Equal("stereo", SoundFilter.Of("match", Of("crt", "trinitron"))!.Id);
        Assert.Equal("tv", SoundFilter.Of("match", Of("crt", "tv"))!.Id);
        Assert.Equal("arcade", SoundFilter.Of("match", Of("crt", "arcade"))!.Id);
        Assert.Equal("tape", SoundFilter.Of("match", Of("vhs", "worn"))!.Id);
        Assert.Equal("film", SoundFilter.Of("match", Of("grain", "35"))!.Id);
        Assert.Null(SoundFilter.Of("match", Of(null)));
        Assert.Equal("arcade", SoundFilter.Of("arcade", Of("vhs"))!.Id);
    }

    [Fact]
    public void BoxesAreMadeOnceAndKept()
    {
        // A picture beside a game, standing, on a thread that is not the interface's.
        var file = Path.Combine(_folder, "Tall.sfc");
        File.WriteAllBytes(file, new byte[0x8000]);
        var red = System.Windows.Media.Imaging.BitmapSource.Create(200, 300, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, Enumerable.Repeat(new byte[] { 0, 0, 255, 0 }, 60000).SelectMany(b => b).ToArray(), 800);
        using (var f = File.Create(Path.ChangeExtension(file, ".png"))) new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(red) } }.Save(f);
        using var shelf = new ArtShelf(new ArtShelfTests.Wall(), _folder, () => false, () => false, _ => { }, _ => Task.FromResult<byte[]?>(null));
        using var boxes = new Boxes(_folder, new RetroSettings { Covers = false }, shelf, () => false, _ => { });
        using var there = new ManualResetEventSlim();
        System.Windows.Media.Imaging.BitmapSource? got = null;
        boxes.Ready += (_, p) => { got = p; there.Set(); };
        var g = Game.Of(file, null, 9, 1);
        Assert.Null(boxes.Get(g));
        boxes.Want([g, Game.Of(Path.Combine(_folder, "Plain.sfc"), null, 10, 1)], 292);
        Assert.True(there.Wait(10000));
        Assert.True(got!.IsFrozen);
        Assert.Equal((292, 206), (got.PixelWidth, got.PixelHeight));
        Assert.Same(got, boxes.Get(g));
        var px = new byte[292 * 206 * 4];
        got.CopyPixels(px, 292 * 4, 0);
        Assert.InRange(px[(100 * 292 + 146) * 4 + 2], 245, 255); // The box in the middle,
        Assert.InRange(px[(100 * 292 + 5) * 4 + 2], 150, 180); // and its colours, darker, beside it.
        Assert.Single(Directory.GetFiles(Path.Combine(_folder, "boxes"), "*.jpg"));
    }

    [Fact]
    public void AFilterReachesAsFarAsSomebodyWants()
    {
        Game One(string console, string sum) => Game.Example(GameSystem.Of(console)!, sum);
        var (mario, zelda, metroid, sonic, tetris) = (One("snes", "0000000A"), One("snes", "0000000B"), One("nes", "0000000C"), One("genesis", "0000000D"), One("gb", "0000000E"));
        Game[] all = [mario, zelda, metroid, sonic, tetris];
        var s = new RetroSettings();
        string? Has(Game g) => s.FilterFor(g).Preset ?? s.FilterFor(g).Filter;
        void Pick(Game g, string preset) => s.Of(g).Settings.Filter = new() { Filter = "crt", Preset = preset };
        Assert.Equal((FilterScope.Screen, "vivid", "handheld"), (s.ScopeOf(mario), Has(mario), Has(tetris)));

        Pick(mario, "arcade");
        Assert.Equal((FilterScope.Game, "vivid"), (s.ScopeOf(mario), Has(zelda)));
        s.SpreadFilter(mario, FilterScope.Console);
        Assert.Equal((FilterScope.Console, "arcade", "arcade", "vivid"), (s.ScopeOf(mario), Has(mario), Has(zelda), Has(metroid)));

        // The others on a television get it, but not a console or a game with its own, and no handheld.
        Pick(metroid, "studio");
        Pick(sonic, "old");
        s.SpreadFilter(sonic, FilterScope.Screen);
        Assert.Equal(("old", "studio", "arcade", "handheld"), (Has(sonic), Has(metroid), Has(zelda), Has(tetris)));
        var (consoles, games) = s.Apart(sonic, all);
        Assert.Equal(("snes", metroid), (Assert.Single(consoles).Id, Assert.Single(games)));
        Assert.Empty(s.Apart(tetris, all).Games);

        // From a console with its own it reaches the whole screen, and its own goes, since it would be in the way.
        s.SpreadFilter(zelda, FilterScope.Screen);
        Assert.Equal((FilterScope.Screen, "arcade", "arcade"), (s.ScopeOf(mario), Has(mario), Has(sonic)));

        // Back goes one step at a time.
        Pick(mario, "computer");
        s.SpreadFilter(mario, FilterScope.Console);
        Pick(mario, "studio");
        s.DropFilter(mario);
        Assert.Equal("computer", Has(mario));
        s.DropFilter(mario);
        s.DropFilter(mario);
        Assert.Equal((FilterScope.Screen, "arcade"), (s.ScopeOf(mario), Has(mario)));

        // Kept for one game, it no longer follows.
        s.SpreadFilter(mario, FilterScope.Game);
        s.ConsoleFilters["snes"] = new() { Filter = "vhs" };
        Assert.Equal(("arcade", "vhs"), (Has(mario), Has(zelda)));
        Assert.Equal([mario], s.Apart(zelda, all).Games);

        // No filter at all is a choice as well.
        s.Of(sonic).Settings.Filter = new();
        s.SpreadFilter(sonic, FilterScope.Console);
        Assert.Equal((null, FilterScope.Console), (Has(sonic), s.ScopeOf(sonic)));
    }

    [Fact]
    public void FollowsSmoothly()
    {
        var f = new Follow();
        f.To = 1000;
        double last = 0, step = 0;
        for (var i = 0; i < 240 && !f.Rests; i++)
        {
            f.Step(1 / 120.0);
            Assert.InRange(f.Now, last, 1000);
            Assert.True(f.Now - last < 60 && f.Now - last - step < 30); // No jump, also not at the start.
            (step, last) = (f.Now - last, f.Now);
        }
        Assert.True(f.Rests);
        Assert.Equal(1000, f.Now);
    }

    private sealed class Pretend(string id, params string[] presets) : VideoFilter
    {
        public override string Id => id;
        public override string Name => id.ToUpperInvariant();
        public override string Help => "";
        public override IReadOnlyList<FilterPreset> Presets => [.. presets.Select(p => new FilterPreset(p, p, "", new Dictionary<string, double>()))];
        public override IFilterPass Create(nint device) => throw new NotSupportedException();
    }

    [Fact]
    public void ANameWithOffOrACommaInItStaysWhole()
    {
        VideoFilter[] all = [new Pretend("a", "Office, dim")];
        string Name(FilterChoice c, bool only = false) => GameMenu.FilterName(all, c, only: only);
        Assert.Equal(("Off", "Off"), (Name(new()), Name(new(), true)));
        Assert.Equal(("A", "A"), (Name(new() { Filter = "a" }), Name(new() { Filter = "a" }, true)));
        Assert.Equal(("A, Office, dim", "Office, dim"), (Name(new() { Filter = "a", Preset = "Office, dim" }), Name(new() { Filter = "a", Preset = "Office, dim" }, true)));
    }

    [Fact]
    public void GoesThroughFiltersAndPresets()
    {
        var now = new FilterChoice { Filter = "a", Preset = "two", Values = { ["x"] = 3 } };
        var s = new FilterSteps([new Pretend("a", "one", "two", "three"), new Pretend("b")], () => now, c => now = c, "Off");
        Assert.Equal((1, 3, "A", "two, adjusted"), (s.At, s.Count, s.Name, s.PresetName));
        s.Filter(1);
        Assert.Equal(("b", 0), (now.Filter, s.PresetCount));
        s.Preset(1); // Has none, so nothing happens.
        s.Filter(1);
        Assert.Equal(((string?)null, "Off", 0), (now.Filter, s.Name, s.At));
        s.Filter(1); // Round again, and as it was left.
        Assert.Equal(("a", "two", 3.0), (now.Filter, now.Preset, now.Values["x"]));
        s.Preset(1);
        s.Preset(1);
        Assert.Equal(("one", 0), (now.Preset, now.Values.Count));
        s.Filter(-1);
        s.Undo();
        Assert.Equal(("a", "two", 3.0), (now.Filter, now.Preset, now.Values["x"]));
    }

    // ---- The menu from a controller ----

    private static List<string> Press(string way, string console, params (int From, int To, int Input)[] presses)
    {
        var pad = new Pads.Pretended(0) { For = console };
        var (menu, said, before) = (new MenuButton(), new List<string>(), 0);
        for (var t = 1000; t < 4000; t += 16)
        {
            foreach (var p in presses) if (t - 1000 >= p.From && t - 1000 < p.To) pad.Down1.Add(p.Input); else pad.Down1.Remove(p.Input);
            var held = pad.Buttons;
            if (menu.Look(pad, ref held, way, GameSystem.Of(console)!, t)) said.Add("menu");
            foreach (var b in new[] { Button.Select, Button.Start, Button.B }) if ((held & ~before & 1 << (int)b) != 0) said.Add(b.ToString());
            before = held;
        }
        return said;
    }

    [Fact]
    public void OnlyTheFirstGameSaysHowTheMenuOpens()
    {
        var s = new RetroSettings();
        Assert.True(s.Hints());
        Assert.False(s.Hints());
        Assert.True(new RetroSettings().Hints()); // VibeCast was opened again.
        var off = new RetroSettings { MenuHint = false };
        Assert.False(off.Hints());
        off.MenuHint = true;
        Assert.True(off.Hints()); // Turned on again, the next game says it.
    }

    [Fact]
    public void ControllersOpenTheMenu()
    {
        Assert.Equal(["menu"], Press(MenuButton.Back, "snes", (100, 1500, Pad.Back)));                          // Held: only the menu, and once.
        Assert.Equal(["Select"], Press(MenuButton.Back, "snes", (100, 300, Pad.Back)));                         // A short press is still Select.
        Assert.Equal(["B", "Select"], Press(MenuButton.Back, "snes", (100, 2500, Pad.South), (200, 2000, Pad.Back))); // Together with others it is the game's.
        Assert.Equal(["Select", "B"], Press(MenuButton.Back, "snes", (100, 2000, Pad.Back), (200, 300, Pad.South)));
        Assert.Equal(["Select", "Start", "menu"], Press(MenuButton.None, "snes", (100, 1500, Pad.Back), (110, 1500, Pad.Start)));
        Assert.Contains("menu", Press(MenuButton.Back, "snes", (100, 1500, Pad.Back), (110, 1500, Pad.Start)));
        Assert.Equal(["menu"], Press(MenuButton.None, "gba", (100, 1500, Pad.Guide)));
        Assert.Equal(["Select"], Press(MenuButton.None, "snes", (100, 2500, Pad.Back)));
        Assert.Equal(["menu"], Press(MenuButton.Trigger, "nes", (100, 200, Pad.LeftTrigger)));
        Assert.Equal(["menu"], Press(MenuButton.Stick, "gb", (100, 200, Pad.OtherIn)));
        Assert.Contains("menu", Press(MenuButton.Back, "genesis", (100, 1500, Pad.Back)));
        Assert.Equal("Hold View for the menu", MenuButton.Say(MenuButton.Back, GameSystem.Snes, new Pads.Pretended(0)));
        Assert.Equal("Press Esc for the menu", MenuButton.Say(MenuButton.Back, GameSystem.Snes, null));
    }
}

public class PadNameTests
{
    [Fact]
    public void Buttons_have_the_names_that_are_printed_on_the_controller()
    {
        var ps5 = new Pads.Pretended(1);
        Assert.Equal("✕", ps5.Say(Button.B));
        Assert.Equal("○", ps5.Say(Button.A));
        Assert.Equal("L1", ps5.Say(Button.L));
        Assert.Equal("Create", ps5.BackName);
        Assert.Equal("Options", ps5.StartName);
        Assert.Equal("Hold the − button for the menu", MenuButton.Say(MenuButton.Back, GameSystem.Snes, new Pads.Pretended(2)));
        Assert.Equal("Bottom button", new Pads.Pretended(3).Say(Button.B)); // Nobody knows what is printed on this one.
    }

    [Fact]
    public void The_Nintendo_64_has_a_layout_of_its_own()
    {
        var pad = new Pads.Pretended(0) { For = "n64", Sticks = true };
        int Held(params int[] inputs) { pad.Down1.Clear(); pad.Down1.UnionWith(inputs); return pad.Buttons; }
        static int Bit(Button b) => 1 << (int)b;
        Assert.Equal(Bit(Button.B), Held(Pad.South)); // A
        Assert.Equal(Bit(Button.Y), Held(Pad.West)); // B
        Assert.Equal(Bit(Button.L2), Held(Pad.LeftTrigger)); // Z
        Assert.Equal(Bit(Button.R), Held(Pad.RightTrigger));
        Assert.Equal(Bit(Button.R), Held(Pad.RightShoulder));
        Assert.Equal((Bit(Button.L3), Bit(Button.R3), Bit(Button.X), Bit(Button.A)), (Held(Pad.OtherLeft), Held(Pad.OtherRight), Held(Pad.OtherUp), Held(Pad.OtherDown))); // The yellow ones.
        Assert.Equal(0, Held(Pad.StickIn, Pad.OtherIn));
        Assert.Equal(0, Held(Pad.StickLeft)); // That is the stick, not the cross.
        Assert.True(pad.Uses(Pad.RightTrigger)); // So it is not fast forward.
        Assert.Equal(MenuButton.Stick, MenuButton.For(MenuButton.Stick, GameSystem.Of("n64")!, pad));

        // What somebody bound for every console stays, but for the two buttons that no other console has.
        pad.Bound = Pad.Usual.ToDictionary(u => u.Key, u => u.Value);
        (pad.Bound[Button.B], pad.Bound[Button.Y]) = ([Pad.West], [Pad.South]);
        Assert.Equal(Bit(Button.Y), Held(Pad.South));
        Assert.Equal(Bit(Button.L3), Held(Pad.OtherLeft));
        // And what they bound for this one stays altogether.
        pad.Own["n64"] = new() { [Button.L3] = [Pad.StickIn] };
        Assert.Equal((Bit(Button.L3), 0), (Held(Pad.StickIn), Held(Pad.OtherLeft)));
        pad.For = "psx";
        Assert.Equal(0, Held(Pad.OtherLeft));
    }

    [Theory]
    [InlineData("nes", true, true), InlineData("sms", true, true), InlineData("genesis", true, true), InlineData("gb", true, true), InlineData("gg", true, true), InlineData("snes", true, true), InlineData("gbc", true, true), InlineData("gba", true, true)]
    [InlineData("n64", true, false), InlineData("gc", true, false), InlineData("mac", true, false)]
    [InlineData("psx", false, false), InlineData("ps2", false, false), InlineData("ps3", false, false), InlineData("xbox", false, false), InlineData("x360", false, false), InlineData("dos", false, false)]
    public void The_right_stick_pressed_in_is_fast_forward_where_no_game_needs_it(string console, bool stick, bool trigger)
    {
        var pad = new Pads.Pretended(0) { For = console, Sticks = GameSystem.Of(console)!.Sticks };
        bool Fast(int input) { pad.Down1.Clear(); pad.Down1.Add(input); return pad.Holds(Button.Fast); }
        Assert.Equal((stick, trigger, false), (Fast(Pad.OtherIn), Fast(Pad.RightTrigger), Fast(Pad.StickIn)));
        // Buttons bound for every console before there was a choice change nothing about it, though the other consoles' own are among them.
        pad.Bound = Enum.GetValues<Button>().Where(b => b != Button.Fast).ToDictionary(b => b, b => Pad.Usual[b]);
        Assert.Equal((stick, false), (Fast(Pad.OtherIn), Fast(Pad.StickIn)));
        Assert.Equal(0, pad.Buttons & 1 << (int)Button.Fast);
        // The menu comes first where it was given the same button.
        pad.Bound = [];
        pad.MenuWith = () => MenuButton.Stick;
        Assert.False(Fast(Pad.OtherIn));
        Assert.Equal(trigger, Fast(Pad.RightTrigger));
    }

    [Fact]
    public void Somebodys_own_buttons_come_before_fast_forward()
    {
        var pad = new Pads.Pretended(0) { For = "snes" };
        pad.Own["snes"] = new(Pad.Usual.Where(u => u.Key != Button.Fast)) { [Button.L] = [Pad.OtherIn] };
        Assert.Equal([Pad.RightTrigger], pad.InputsOf(Button.Fast));
        pad.Own["snes"][Button.R] = [Pad.RightTrigger];
        Assert.Equal("not assigned", pad.Say(Button.Fast));
    }

    [Fact]
    public void Fast_forward_can_be_bound()
    {
        static Dictionary<Button, int[]> Bind(Pad pad, Button b, int to) { var all = new Binding(pad, [b]); all.Look([]); Assert.True(all.Look([to])); return all.Bound; }
        var pad = new Pads.Pretended(0);
        Assert.False(Bind(pad, Button.B, Pad.East).ContainsKey(Button.Fast)); // It stays what it is by itself.
        // For every console: it gives way where a console needs the button, whose own binding is left alone.
        pad.Bound = Bind(pad, Button.Fast, Pad.StickIn);
        Assert.Equal([Pad.StickIn], pad.InputsOf(Button.Fast));
        Assert.Equal([Pad.StickIn], pad.InputsOf(Button.L3));
        pad.For = "psx";
        Assert.Empty(pad.InputsOf(Button.Fast));
        // For one: whoever wants it more than the button of the console can have that.
        pad.Own["psx"] = Bind(pad, Button.Fast, Pad.OtherIn);
        Assert.Equal([Pad.OtherIn], pad.InputsOf(Button.Fast));
        Assert.Empty(pad.InputsOf(Button.R3));
        pad.For = "n64";
        Assert.Equal([Pad.StickIn], pad.InputsOf(Button.Fast));
    }

    [Fact]
    public void A_picture_lights_what_is_held()
    {
        var pad = new Pads.Pretended(1);
        pad.Down1.Add(Pad.South);
        pad.Down1.Add(Pad.LeftTrigger);
        Assert.Equal(1u | 1u << 15, pad.Lit);
    }

    [Fact]
    public void SomeGamesOfTheNintendo64AreKeptAtTheirPace()
    {
        static Game Of(string name) => Game.Of(name, null, 1, 1);
        Assert.Equal(2, Fit.Even(Of("Beetle Adventure Racing! (U) [!].z64")));
        Assert.Equal(1, Fit.Even(Of("F-Zero X (U) [!].z64")));
        Assert.Equal("2", Fit.Options(Of("Beetle Adventure Racing! (U) [!].z64"), new())["vibecast_even"]);
        // Both settings only go together: with the faster processor alone these games stop at the start.
        foreach (var tanx in new[] { "BattleTanx (U) [!].z64", "BattleTanx - Global Assault (U) (!).n64" })
            Assert.Equal(("600", "1"), (Fit.Options(Of(tanx), new())["vibecast_on"], Fit.Options(Of(tanx), new())["mupen64plus-CountPerOp"]));
        Assert.Equal(("0", "0"), (Fit.Options(Of("F-Zero X (U) [!].z64"), new())["vibecast_on"], Fit.Options(Of("F-Zero X (U) [!].z64"), new())["mupen64plus-CountPerOp"]));
        Assert.Equal("True", Fit.Options(Of("N64 1080 Snowboarding (JU).z64"), new())["mupen64plus-EnableTexCoordBounds"]);
        Assert.Equal("False", Fit.Options(Of("Super Mario 64 (USA).z64"), new())["mupen64plus-EnableTexCoordBounds"]);
    }
}
