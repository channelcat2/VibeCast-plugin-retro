using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;
using Xunit.Abstractions;

namespace VibeCast.Retro.Tests;

/// <summary>
/// Runs the real emulators with games that may be shared freely, such as the 240p Test Suites: RETRO_ROMS names a folder with them.
/// Without one, these only check what needs no game.
/// </summary>
[Collection("One emulator at a time")]
public unsafe class CoreTests(ITestOutputHelper say) : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("retro ü ").FullName;
    private readonly HashSet<string> _strays = Core.Strays = []; // See FarTests.An_emulator_calls_on_the_stack_of_its_thread.
    public void Dispose()
    {
        Core.Strays = null;
        Directory.Delete(_folder, true);
        Assert.Empty(_strays);
    }

    public static TheoryData<string> Roms()
    {
        var all = new TheoryData<string>();
        if (Environment.GetEnvironmentVariable("RETRO_ROMS") is { } f) foreach (var r in Directory.GetFiles(f).Where(f => VibeCast.Retro.Library.IsGame(f) && !f.Contains("Brightness") && !f.EndsWith(".bin"))) all.Add(r);
        if (all.Count == 0) all.Add("");
        return all;
    }

    private byte[] _picture = [];
    private (int W, int H) _size;
    private long _sound, _loud;

    private Core? Load(string rom, GameSettings? settings = null, Device two = Device.Controller)
    {
        var game = Game.Of(rom, null, 0, 0);
        var core = Core.Load(Path.Combine(AppContext.BaseDirectory, game.Console.Library), rom, _folder, _folder, Fit.Options(game, settings ?? new()), Device.Controller, two);
        if (core is null) return null;
        core.OnPicture = (data, w, h, pitch) =>
        {
            _size = (w, h);
            if (_picture.Length != w * h * 4) _picture = new byte[w * h * 4];
            for (var y = 0; y < h; y++) Marshal.Copy(data + y * pitch, _picture, y * w * 4, w * 4);
        };
        core.OnSound = (data, frames) => { _sound += frames; for (var i = 0; i < frames * 2; i++) _loud = Math.Max(_loud, Math.Abs((int)data[i])); };
        return core;
    }

    /// <summary>These ended the whole program, or kept it busy forever. Afterwards a good game has to run in the same program.</summary>
    [Theory]
    [InlineData("md")]
    [InlineData("z64")]
    public void A_damaged_game_ends_alone_and_the_next_one_runs(string kind)
    {
        var rom = new byte[0x40000];
        new Random(5).NextBytes(rom);
        if (kind == "z64") { rom = new byte[0x100000]; new byte[] { 0x80, 0x37, 0x12, 0x40, 0, 0, 0, 0x0F, 0x80, 0, 4, 0 }.CopyTo(rom, 0); for (var i = 0x40; i < 0x1000; i += 8) { rom[i] = 0x10; rom[i + 2] = rom[i + 3] = 0xFF; } }
        else { rom.AsSpan(0, 0x200).Clear(); new byte[] { 0, 0xFF, 0, 0, 0xF5, 0x8B, 0x41, 0x86 }.CopyTo(rom, 0); "SEGA GENESIS    "u8.CopyTo(rom.AsSpan(0x100)); }
        var bad = Path.Combine(_folder, "bad." + kind);
        File.WriteAllBytes(bad, rom);
        // Goes round in a circle: a branch to itself.
        var good = new byte[0x20000];
        new byte[] { 0, 0xFF, 0, 0, 0, 0, 2, 0 }.CopyTo(good, 0);
        "SEGA GENESIS    "u8.CopyTo(good.AsSpan(0x100));
        good[0x200] = 0x60; good[0x201] = 0xFE;
        var fine = Path.Combine(_folder, "good.md");
        File.WriteAllBytes(fine, good);
        var before = Core.Longest;
        Core.Longest = 2;
        try
        {
            for (var n = 0; n < 2; n++)
            {
                Core? core = null;
                var t = new Thread(() =>
                {
                    core = Load(bad);
                    if (core is null) return;
                    for (var i = 0; i < 600 && !core.Ended; i++) core.Run();
                    core.Close();
                });
                t.Start();
                Assert.True(t.Join(60_000));
                Assert.True(core!.Ended);
                t = new Thread(() =>
                {
                    core = Load(fine)!;
                    for (var i = 0; i < 60 && !core.Ended; i++) core.Run();
                    if (!core.Ended) core.Close(); else core = null;
                });
                t.Start();
                Assert.True(t.Join(60_000));
                Assert.NotNull(core);
            }
        }
        finally { Core.Longest = before; }
    }

    /// <summary>What an emulator can do wrong, each as machine code: it reads where nothing is, divides by zero, fills the stack, and runs into nonsense.</summary>
    [Theory]
    [InlineData(new byte[] { 0x31, 0xC0, 0x48, 0x8B, 0x00, 0xC3 }, 0xC0000005)]
    [InlineData(new byte[] { 0x31, 0xC9, 0x31, 0xD2, 0x31, 0xC0, 0xF7, 0xF1, 0xC3 }, 0xC0000094)]
    [InlineData(new byte[] { 0xE8, 0xFB, 0xFF, 0xFF, 0xFF, 0xC3 }, 0xC00000FD)]
    [InlineData(new byte[] { 0x0F, 0x0B }, 0xC000001D)]
    [InlineData(new byte[] { 0x48, 0x8D, 0x41, 0x01, 0xC3 }, 0)]
    public void The_guard_comes_back_from_a_crash(byte[] code, uint why)
    {
        var library = NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, "retro_guard.dll"));
        ((delegate* unmanaged[Cdecl]<nint, void>)NativeLibrary.GetExport(library, "guard_watch"))(NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, "blastem_libretro.dll")));
        var call = (delegate* unmanaged[Cdecl]<nint, nint, nint, nint, nint, nint*, nuint*, uint>)NativeLibrary.GetExport(library, "guard_call");
        var at = VirtualAlloc(0, 4096, 0x3000, 0x40);
        Marshal.Copy(code, 0, at, code.Length);
        var said = new uint[3];
        nint result = 0;
        var t = new Thread(() =>
        {
            nint r = 0;
            nuint where = 0;
            for (var i = 0; i < said.Length; i++) said[i] = call(at, 41, 0, 0, 0, &r, &where);
            result = r;
        }, 1 << 20);
        t.Start();
        Assert.True(t.Join(10_000));
        Assert.All(said, s => Assert.Equal(why, s));
        if (why == 0) Assert.Equal(42, result);
    }
    /// <summary>A game that waits for a slow disk or for shaders is no hanging one: only the emulator's own code counts.</summary>
    [Fact]
    public void Waiting_does_not_count_as_hanging()
    {
        var library = NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, "retro_guard.dll"));
        var me = (delegate* unmanaged[Cdecl]<nint>)NativeLibrary.GetExport(library, "guard_me");
        var busy = (delegate* unmanaged[Cdecl]<nint, int>)NativeLibrary.GetExport(library, "guard_busy");
        var free = (delegate* unmanaged[Cdecl]<nint, int>)NativeLibrary.GetExport(library, "guard_free");
        var call = (delegate* unmanaged[Cdecl]<nint, nint, nint, nint, nint, nint*, nuint*, uint>)NativeLibrary.GetExport(library, "guard_call");
        ((delegate* unmanaged[Cdecl]<nint, void>)NativeLibrary.GetExport(library, "guard_watch"))(NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, "blastem_libretro.dll")));
        var at = VirtualAlloc(0, 4096, 0x3000, 0x40);
        Marshal.Copy(new byte[] { 0xEB, 0xFE }, 0, at, 2); // Goes round in a circle.
        var sleep = NativeLibrary.GetExport(NativeLibrary.Load("kernel32"), "Sleep");
        foreach (var (what, hangs) in new[] { (sleep, false), (at, true) })
        {
            nint work = 0;
            var why = 1u;
            var t = new Thread(() =>
            {
                nint r = 0;
                nuint where = 0;
                Volatile.Write(ref work, me());
                why = call(what, 1500, 0, 0, 0, &r, &where);
            });
            t.Start();
            while (Volatile.Read(ref work) == 0) Thread.Sleep(1);
            Thread.Sleep(300);
            for (var i = 0; i < 20; i++) Assert.Equal(hangs, busy(work) != 0);
            Assert.Equal(hangs, free(work) != 0);
            Assert.True(t.Join(10_000));
            Assert.Equal(hangs ? 0xE0000E12 : 0, why);
        }
    }

    [DllImport("kernel32")] private static extern nint VirtualAlloc(nint at, nuint size, uint how, uint protect);

    /// <summary>Kirby's Pinball Land and others with an MBC2 read their save right away, which ended the whole program.</summary>
    [Fact]
    public void A_cartridge_with_an_MBC2_reads_its_small_memory()
    {
        var rom = new byte[0x8000];
        new byte[] { 0x00, 0xC3, 0x50, 0x01, 0xCE, 0xED, 0x66, 0x66 }.CopyTo(rom, 0x100);
        rom[0x147] = 6;
        // Opens the memory, writes a 5 there, and reads it again and again.
        new byte[] { 0x3E, 0x0A, 0xEA, 0x00, 0x00, 0x3E, 0x05, 0xEA, 0x00, 0xA0, 0xFA, 0x00, 0xA0, 0xEA, 0x00, 0xC0, 0x18, 0xF8 }.CopyTo(rom, 0x150);
        var sum = 0;
        for (var i = 0x134; i < 0x14D; i++) sum = sum - rom[i] - 1;
        rom[0x14D] = (byte)sum;
        var file = Path.Combine(_folder, "small.gb");
        File.WriteAllBytes(file, rom);
        var core = Load(file)!;
        for (var i = 0; i < 30; i++) core.Run();
        var kept = core.Memory(2)[0]; // What it read, in the memory of the console.
        core.Close();
        Assert.Equal(5, kept & 15);
    }

    [Theory, InlineData(false, "GM MK-1229 -00"), InlineData(true, "GM MK-1229 -00"), InlineData(false, "GM G-7001  -00"), InlineData(false, "GM MK-1079 -00")]
    public void Virtua_Racing_is_known_by_its_number(bool mixed, string number)
    {
        var plain = new byte[16384];
        System.Text.Encoding.ASCII.GetBytes(number).CopyTo(plain, 0x180);
        var rom = plain;
        if (mixed)
        {
            rom = new byte[512 + 16384];
            for (var i = 0; i < plain.Length; i++) rom[512 + (i % 2 == 0 ? 8192 : 0) + i / 2] = plain[i];
        }
        var file = Path.Combine(_folder, "racing.md");
        File.WriteAllBytes(file, rom);
        Assert.Equal(!number.Contains("1079"), Core.NeedsSvp(file));
        if (Core.NeedsSvp(file)) Assert.Null(Load(file));
    }

    /// <summary>Continuing the next day: the emulator that reads the state is not the one that wrote it.</summary>
    [Theory, MemberData(nameof(Roms))]
    public void Another_run_of_the_emulator_reads_what_was_saved(string rom)
    {
        if (rom == "") return;
        byte[] state;
        var first = Load(rom)!;
        for (var i = 0; i < 90; i++) first.Run();
        state = first.Save();
        first.Close();
        Assert.NotEmpty(state);
        var next = Load(rom)!;
        var there = false;
        for (var i = 0; i < 60 && !(there = next.Restore(state)); i++) next.Run();
        for (var i = 0; i < 10; i++) next.Run();
        next.Close();
        Assert.True(there);
    }

    /// <summary>As in VibeCast, where each game has a thread of its own.</summary>
    [Fact]
    public void Games_follow_each_other_on_threads_of_their_own()
    {
        var games = ((IEnumerable<object[]>)Roms()).Select(r => (string)r[0]).Where(r => r != "").ToList();
        foreach (var from in games.Concat(games))
        {
            Exception? wrong = null;
            var ran = false;
            var thread = new Thread(() =>
            {
                try
                {
                    var core = Load(from)!;
                    for (var i = 0; i < 60 && !core.Ended; i++) core.Run();
                    core.Close();
                    ran = true;
                }
                catch (Exception e) { wrong = e; }
            });
            thread.Start();
            Assert.True(thread.Join(20_000), from);
            Assert.Null(wrong);
            Assert.True(ran);
        }
    }

    private void Shot(string name)
    {
        if (Environment.GetEnvironmentVariable("VIBECAST_SHOTS") is not { } to) return;
        using var f = File.Create(Path.Combine(to, name));
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(BitmapSource.Create(_size.W, _size.H, 96, 96, PixelFormats.Bgr32, null, _picture, _size.W * 4)) } };
        png.Save(f);
    }

    [Fact]
    public void A_file_that_is_no_game_is_refused()
    {
        var file = Path.Combine(_folder, "no game.sfc");
        File.WriteAllBytes(file, new byte[100]);
        Assert.Null(Load(file));
        Assert.Null(Load(Path.Combine(_folder, "missing.sfc")));
    }

    [Theory, MemberData(nameof(Roms))]
    public void A_game_runs_saves_and_goes_back_and_another_one_can_follow(string from)
    {
        if (from == "") return;
        var rom = Path.Combine(_folder, "Spiel – ゲーム" + Path.GetExtension(from)); // Names are not only English.
        if (Game.Of(from, null, 0, 0).Console.Discs) rom = from; // It names other files beside it.
        else File.Copy(from, rom);
        var console = Game.Of(rom, null, 0, 0).Console;
        for (var round = 0; round < 2; round++)
        {
            (_sound, _loud) = (0, 0);
            var core = Load(rom, round == 0 ? null : new() { Ahead = 1, AllLines = true, Faster = 200, NoFlicker = true, Shades = "DMG Green", Vivid = true }, round == 1 && console == GameSystem.Snes ? Device.Multitap : Device.Controller)!;
            Assert.NotNull(core);
            try
            {
            Assert.InRange(core.Fps, 59, 61);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < 400 && !core.Ended; i++) core.Run();
            // Some games ask for more than an emulator can do. Then only the game ends, and the next one runs.
            if (core.Ended) { say.WriteLine($"{console.Name}: the emulator gave it up"); continue; }
            say.WriteLine($"{console.Name}: 400 pictures in {clock.ElapsedMilliseconds} ms, {_size.W}x{_size.H}, aspect {core.Aspect:0.000}, {core.Fps:0.000} a second, {_sound} samples of {core.SampleRate}, loudest {_loud}, remembers {core.Memory(Core.Cartridge).Length} and {core.Memory(Core.Clock).Length}");
            Shot($"{console.Id}{round}.png");
            Assert.True(_picture.Distinct().Count() > 1, "The picture is empty.");
            // A Nintendo 64 is silent until a game starts its sound.
            if (console.Id != "n64" || _sound > 0) Assert.InRange(_sound / 400.0, core.SampleRate / core.Fps * 0.97, core.SampleRate / core.Fps * 1.03);

            var state = core.Save();
            var before = _picture.ToArray();
            Assert.NotEmpty(state);
            var changed = false;
            for (var i = 0; i < 240; i++)
            {
                var press = i is > 10 and < 14 ? Button.Down : i is > 60 and < 66 ? Button.Start : i is > 120 and < 126 ? Button.A : i is > 160 and < 166 ? Button.B : (Button?)null;
                core.Held[0] = press is { } b ? console.Wire(1 << (int)b) : 0;
                core.Run();
                changed |= !before.AsSpan().SequenceEqual(_picture);
            }
            Shot($"{console.Id}{round}b.png");
            Assert.True(changed, "Buttons do nothing.");
            Assert.True(core.Restore(state));
            for (var i = 0; i < 3; i++) core.Run();
            var there = _picture.ToArray();
            // The same again from the same place.
            Assert.True(core.Restore(state));
            for (var i = 0; i < 3; i++) core.Run();
            var apart = there.Zip(_picture).Count(p => p.First != p.Second);
            Assert.True(apart == 0, $"{apart} bytes of {there.Length} are others after going back.");
            clock.Restart();
            var fast = Array.Empty<byte>();
            for (var i = 0; i < 100; i++) { var size = core.Save(ref fast); core.Restore(fast, size); }
            say.WriteLine($"   a state has {state.Length >> 10} KB, keeping and going back take {clock.ElapsedMilliseconds / 100.0:0.00} ms");
            Assert.False(core.Restore(state[..^5]));
            }
            finally { core.Close(); }
        }
        say.WriteLine("   files: " + string.Join(", ", Directory.GetFiles(_folder).Select(Path.GetFileName)));
    }

    // ---- The intro of the PlayStation ----

    /// <summary>A starting program made for this: its intro is a red picture, and what it does after that a blue one. Not a line of Sony's is in it.</summary>
    internal static byte[] Starter(char region)
    {
        var all = new byte[512 << 10];
        void At(int at, params uint[] code) { foreach (var c in code) { BitConverter.TryWriteBytes(all.AsSpan(at), c); at += 4; } }
        static uint[] Show(uint colour)
        {
            var code = new List<uint> { 0x3C091F80 }; // lui t1, 0x1F80
            foreach (var (to, what) in new (uint, uint)[] { (0x1814, 0), (0x1814, 0x08000001), (0x1814, 0x06C60260), (0x1814, 0x07040010), (0x1814, 0x03000000), (0x1810, 0x02000000 | colour), (0x1810, 0), (0x1810, 0x00F00140) })
                code.AddRange([0x3C0A0000 | what >> 16, 0x354A0000 | what & 0xFFFF, 0xAD2A0000 | to]); // lui t2, ori t2, sw t2 to the graphics chip
            return [.. code, 0x1000FFFF, 0]; // and wait forever
        }
        At(0, 0x3C080013, 0x3508243F, // How every one begins.
            0x3C08BFC0, 0x35080400, 0x3C09A003, 0x240A0040, // from 0x400 to where the intro belongs, 64 words
            0x8D0B0000, 0, 0xAD2B0000, 0x25080004, 0x254AFFFF, 0x1540FFFA, 0x25290004,
            0x3C1FBFC0, 0x37FF0300, 0x3C088003, 0x01000008, 0); // comes back to 0x300, and goes to the intro
        At(0x300, Show(0xFF0000));
        At(0x400, Show(0x0000FF));
        (all[0x7FF51], all[0x7FF52]) = ((byte)' ', (byte)region);
        return all;
    }

    [Fact]
    public void The_intro_of_the_PlayStation_shows_only_when_asked_for()
    {
        File.WriteAllBytes(Path.Combine(_folder, "scph.bin"), Starter('A'));
        var disc = Path.Combine(_folder, "game.iso");
        File.WriteAllBytes(disc, DiscTests.Disc("PSX.EXE", "", false));
        var game = Game.Of(disc, null, 0, 0, of: GameSystem.Of("psx"));
        string Seen(Core core)
        {
            for (var i = 0; i < 30; i++) core.Run();
            var at = (_size.H / 2 * _size.W + _size.W / 2) * 4;
            return _picture[at + 2] > 200 && _picture[at] < 50 ? "intro" : _picture[at] > 200 && _picture[at + 2] < 50 ? "game" : $"{_picture[at + 2]}, {_picture[at + 1]}, {_picture[at]}";
        }
        Core Begin(bool intro)
        {
            var core = Core.Load(Path.Combine(AppContext.BaseDirectory, game.Console.Library), disc, _folder, _folder, Fit.Options(game, new(), 1, intro), Device.Controller, Device.Controller)!;
            core.OnPicture = (data, w, h, pitch) => { _size = (w, h); _picture = new byte[w * h * 4]; for (var y = 0; y < h; y++) Marshal.Copy(data + y * pitch, _picture, y * w * 4, w * 4); };
            return core;
        }
        var core = Begin(true);
        try { Assert.Equal("intro", Seen(core)); } finally { core.Close(); }
        core = Begin(false);
        try
        {
            Assert.Equal("game", Seen(core));
            var state = core.Save();
            // Pressing Reset, after it was turned on in the settings.
            core.Options(Fit.Options(game, new(), 1, true));
            core.Reset();
            Assert.Equal("intro", Seen(core));
            // Going on from a save never shows it.
            Assert.True(core.Restore(state));
            Assert.Equal("game", Seen(core));
            core.Options(Fit.Options(game, new(), 1, false));
            core.Reset();
            Assert.Equal("game", Seen(core));
        }
        finally { core.Close(); }
    }

    // ---- Lines of the Nintendo 64 ----

    /// <summary>A program that only tells the console how to send its picture, and waits. It stands where the console looks first, in the head of the cartridge.</summary>
    private static byte[] Sender(bool europe, bool every)
    {
        var rom = new byte[0x101000];
        var at = 0;
        void Put(uint v) { System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(at), v); at += 4; }
        Put(0x80371240); Put(0xF); Put(0x80000400); Put(0x1444);
        rom[0x3E] = (byte)(europe ? 'P' : 'E');
        at = 0x40;
        Put(0x3C08A440); // Where the part that sends pictures listens.
        void Tell(uint where, uint what) { Put(0x3C090000 | what >> 16); Put(0x35290000 | what & 0xFFFF); Put(0xAD090000 | where); }
        Tell(0, 0x3206u | (every ? 0x40u : 0)); Tell(4, 0x200000); Tell(8, 320); Tell(12, 2); Tell(20, europe ? 0x0404233Au : 0x03E52239); Tell(24, (europe ? 0x271u : 0x20D) - (every ? 1u : 0));
        Tell(28, europe ? 0x00150C69u : 0xC15); Tell(32, europe ? 0x0C6F0C6Eu : 0x0C150C15); Tell(36, europe ? 0x00800300u : 0x006C02EC); Tell(40, europe ? 0x005F0239u : 0x002501FF); Tell(44, 0x000E0204); Tell(48, 0x200); Tell(52, 0x400);
        Put(0x1000FFFF); Put(0); // Around and around.
        return rom;
    }

    [Theory, InlineData(false, false, 240), InlineData(false, true, 480), InlineData(true, false, 288), InlineData(true, true, 576)]
    public void The_Nintendo_64_says_how_many_lines_it_sends(bool europe, bool every, int lines)
    {
        var rom = Path.Combine(_folder, "Sender.z64");
        File.WriteAllBytes(rom, Sender(europe, every));
        var core = Load(rom)!;
        Assert.NotNull(core);
        try
        {
            for (var i = 0; i < 10; i++) core.Run();
            Assert.Equal(lines, core.Lines);
        }
        finally { core.Close(); }
    }

    // ---- Cartridges with a battery ----

    /// <summary>The smallest games there can be: each adds one to the first byte its cartridge remembers, and stops.</summary>
    private static byte[] Counter(string console)
    {
        var rom = new byte[console == "nes" ? 16 + 0x4000 + 0x2000 : 0x10000];
        void Put(int at, string hex) => Convert.FromHexString(hex.Replace(" ", "")).CopyTo(rom, at);
        void Say(int at, string text) => System.Text.Encoding.ASCII.GetBytes(text).CopyTo(rom, at);
        switch (console)
        {
            case "gb" or "gbc": Put(0x100, "00 C3 50 01 CE ED 66 66"); Put(0x147, "03 01 02"); if (console == "gbc") rom[0x143] = 0xC0; Put(0x150, "3E 0A EA 00 00 21 00 A0 34 18 FE"); break;
            case "nes": Put(0, "4E 45 53 1A 01 01 02 00"); Put(16, "EE 00 60 4C 03 C0"); Put(16 + 0x3FFC, "00 C0"); break;
            case "sms" or "gg": Put(0, "F3 31 F0 DF 3E 08 32 FC FF 21 00 80 34 18 FE"); Say(0x7FF0, "TMR SEGA"); rom[0x7FFF] = (byte)(console == "gg" ? 0x6C : 0x4C); break;
            case "genesis": Put(0, "00 FF 00 00 00 00 02 00"); Say(0x100, "SEGA MEGA DRIVE "); Say(0x1B0, "RA"); Put(0x1B2, "F8 20 00 20 00 01 00 20 3F FF"); Say(0x1F0, "JUE"); Put(0x200, "52 39 00 20 00 01 60 FE"); break;
            case "gba": Put(0, "2E 00 00 EA"); rom[0xB2] = 0x96; Put(0xC0, "0E 04 A0 E3 00 10 D0 E5 01 10 81 E2 00 10 C0 E5 FE FF FF EA"); Say(0x100, "SRAM_V113"); break;
        }
        return rom;
    }

    [Theory, InlineData("gb"), InlineData("gbc"), InlineData("nes"), InlineData("sms"), InlineData("gg"), InlineData("genesis"), InlineData("gba")]
    public void Cartridges_remember(string id)
    {
        var console = GameSystem.Of(id)!;
        var rom = Path.Combine(_folder, "Counter" + console.Endings[0]);
        File.WriteAllBytes(rom, Counter(id));
        var kept = Path.Combine(_folder, "kept");
        var seen = new List<byte>();
        for (var round = 0; round < 3; round++)
        {
            var core = Load(rom)!;
            Assert.NotNull(core);
            try
            {
                var battery = new Battery(kept, say.WriteLine);
                battery.Give(core);
                for (var i = 0; i < 30; i++) core.Run();
                battery.Keep(core);
            }
            finally { core.Close(); }
            Assert.True(File.Exists(kept + ".srm"), "Nothing was written down.");
            var now = File.ReadAllBytes(kept + ".srm");
            seen.Add(now[id == "genesis" ? 1 : 0]); // The Genesis has its memory on every other byte.
            say.WriteLine($"{console.Name}: {now.Length} bytes, starting {Convert.ToHexString(now[..8])}");
            // Emulators that keep files of their own must not be the ones that remembered.
            foreach (var f in Directory.GetFiles(_folder)) if (f != rom && !f.StartsWith(kept)) { say.WriteLine("   also wrote " + Path.GetFileName(f)); File.Delete(f); }
        }
        Assert.Equal((byte)(seen[0] + 1), seen[1]);
        Assert.Equal((byte)(seen[1] + 1), seen[2]);
    }
}
