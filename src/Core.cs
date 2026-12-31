using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace VibeCast.Retro;

/// <summary>The buttons of a controller, in the order libretro numbers them, and named by where they lie on that of the SNES: B is the lowest, A the one at the right.</summary>
internal enum Button { B, Y, Select, Start, Up, Down, Left, Right, A, X, L, R, L2, R2, L3, R3,
    /// <summary>No button of any console, but what makes a game go faster while it is held. The emulator never hears of it.</summary>
    Fast }

/// <summary>What can be plugged into a port of the SNES.</summary>
internal enum Device { None = 0, Controller = 1, WiiUPro = 1 | (2 << 8), Mouse = 2, Multitap = 1 | (1 << 8), SuperScope = 4 | (1 << 8), DualShock = 5 | (2 << 8),
    // For DOS: what the buttons of a controller are there. A plain controller is whatever fits the game.
    DosKeys = 1 | (1 << 8), DosMouse = 1 | (2 << 8), DosPad = 1 | (4 << 8), DosJoystick = 1 | (5 << 8) }

/// <summary>
/// An emulator, through the interface of libretro. One runs at a time in the program, and after Load everything must
/// be called from the one thread that called Load. This one runs inside of VibeCast; <see cref="Apart"/> has a program of its own.
/// </summary>
internal unsafe class Core
{
    private const uint Joypad = 1, Mouse = 2, Keyboard = 3, Analog = 5, Pointer = 6;
    /// <summary>Asked for in place of one button: all of them, a bit for each.</summary>
    private const uint AllButtons = 256;
    private static readonly Lock One = new();
    private static readonly Dictionary<string, nint> Libraries = [];
    private static nint _library; // Of the game that runs.
    private static Core? _now;

    /// <summary>
    /// Called again and again while a picture is worked out, for the emulators that run apart: it can change what is held, for the game asks for it only
    /// near the end. Null when what is held has to stay the same for the whole picture.
    /// </summary>
    public Action? Live;
    /// <summary>When the game last asked for the controllers, as <see cref="System.Diagnostics.Stopwatch.GetTimestamp"/> has it. Only known with <see cref="Live"/>, else 0.</summary>
    public long Read { get; private protected set; }

    /// <summary>A picture is there: 32 bits each, blue first. Only good during the call.</summary>
    public delegate void Picture(nint data, int width, int height, int pitch);
    public Picture? OnPicture;
    /// <summary>
    /// When this is there, a picture that the graphics card made may stay on it, and this is called in place of <see cref="OnPicture"/>, with the shared
    /// texture it is in. <see cref="Fetch"/> brings such a picture after all.
    /// </summary>
    public Action<nint, int, int>? OnCard;
    public virtual void Fetch() { }
    /// <summary>The number of the program it runs in, or 0 when that is VibeCast itself.</summary>
    public virtual int Program => 0;
    /// <summary>Sound, left and right in turn, at <see cref="SampleRate"/>.</summary>
    public delegate void Sound(short* data, int frames);
    public Sound? OnSound;
    /// <summary>
    /// The same sound for six speakers, from emulators whose console has real surround: front left and right, middle, bass, rear left and right. It comes
    /// right before the stereo in <see cref="OnSound"/>, and only while somebody listens there.
    /// </summary>
    public Sound? OnWide;
    /// <summary>The buttons each of five players holds, a bit for each <see cref="Button"/>.</summary>
    public readonly int[] Held = new int[5];
    /// <summary>The two sticks of each player, from -1 to 1: left and right, up and down, and the same of the other.</summary>
    public readonly (float X, float Y, float OtherX, float OtherY)[] Sticks = new (float, float, float, float)[5];
    /// <summary>How far each player presses L2 and R2, from 0 to 1. At 0 only <see cref="Held"/> counts, for whatever can't tell.</summary>
    public readonly (float L, float R)[] Triggers = new (float, float)[5];
    /// <summary>Where the remote of each player points, see <see cref="Remote.Aim"/>.</summary>
    public readonly (float X, float Y)[] Points = new (float, float)[5];
    /// <summary>A player's controller shakes this much, from 0 to 1: the strong motor and the weak one.</summary>
    public Action<int, float, float>? OnShake;
    private readonly (float Strong, float Weak)[] _shakes = new (float, float)[5];
    /// <summary>The emulator ran into something it can't go on from. Nothing but <see cref="Close"/> makes sense then.</summary>
    public bool Ended { get; protected set; }
    /// <summary>What each button and stick of the first controller does, in the words of the emulator, where it tells. The key is what is asked for in <see cref="Input"/>.</summary>
    public volatile IReadOnlyDictionary<(uint Device, uint Index, uint Id), string> Named = new Dictionary<(uint, uint, uint), string>();
    private record struct Descriptor(uint Port, uint Device, uint Index, uint Id, nint Text);
    private static Dictionary<(uint, uint, uint), string> Described(Descriptor* d)
    {
        var all = new Dictionary<(uint, uint, uint), string>();
        for (; d->Text != 0; d++) if (d->Port == 0) all[(d->Device, d->Index, d->Id)] = Marshal.PtrToStringUTF8(d->Text) ?? "";
        return all;
    }
    /// <summary>For a mouse: how far it went since the last picture, and its buttons. Taken away once the game has read it.</summary>
    public (int X, int Y, bool Left, bool Right) MouseMove;
    /// <summary>Where a touch screen is touched, seen from the whole picture. Null for consoles without one.</summary>
    public (float X, float Y, bool Down)? Finger;
    /// <summary>For the Super Scope: where it aims, from 0 to 1, and its buttons.</summary>
    public (float X, float Y, bool Fire, bool Cursor, bool Turbo, bool Pause) Aim = (0.5f, 0.5f, false, false, false, false);
    public bool FastForward;
    /// <summary>A bit for each player who has a controller. Only the PlayStation 3 is told: its games ask who is there, and each one there may get a part of the screen.</summary>
    public int Plugged = 1;
    private delegate* unmanaged[Cdecl]<byte, uint, uint, ushort, void> _typed;
    private protected readonly HashSet<uint> _down = [];
    /// <summary>How far a mouse can go in one picture. That of the SNES had only so many bits.</summary>
    private int Farthest => _whole ? 127 : short.MaxValue;
    private bool _whole = true; // False when a saved place has another size each time.
    /// <summary>Goes up with everything done to the game from outside but its buttons: a place, a disc, Reset, other settings.</summary>
    public int Touched { get; protected set; }
    /// <summary>A place was kept on the side, which some emulators notice.</summary>
    public void Touch() => Touched++;

    public double Fps { get; protected set; }
    public int SampleRate { get; protected set; }
    /// <summary>Seconds that the last run waited for the graphics card, of those that run in a program of their own.</summary>
    public double CardTime { get; protected set; }
    public float Aspect { get; protected set; }

    private readonly Dictionary<string, nint> _options = [];
    private readonly nint _saves, _system;
    private string _name = ""; // The library it was started with.
    private nint _own; // Its library, when there are two.
    private bool _optionsNew;
    private int _format; // As libretro numbers them: 0 has 15 bits for a point, 1 has 32 and 2 has 16.
    private byte[] _wide = [];
    private Gl? _gl; // For those that draw with the graphics card.
    private Drawing _drawing;
    private Changer _change;
    private More* _more; // While a game is loaded: the same game told in more detail.

    [StructLayout(LayoutKind.Sequential)] private struct Game { public nint Path, Data; public nuint Size; public nint Meta; }
    [StructLayout(LayoutKind.Sequential)] private struct Info { public uint Width, Height, MaxWidth, MaxHeight; public float Aspect; public double Fps, Rate; }
    [StructLayout(LayoutKind.Sequential)] private struct More { public nint Path, Archive, Inside, Folder, Name, Ending, Meta, Data; public nuint Size; public byte InArchive, Stays; }
    [StructLayout(LayoutKind.Sequential)] private struct About { public nint Name, Version, Endings; public byte Path, Pack; }
    [StructLayout(LayoutKind.Sequential)] private struct Drawing { public int Kind; public nint Begin, Frame, Find; public byte Depth, Stencil, FromBelow; public uint Major, Minor; public byte Keep; public nint End; public byte Debug; }
    [StructLayout(LayoutKind.Sequential)] private struct Changer { public nint Open, IsOpen, Which, Take, Count; }
    [StructLayout(LayoutKind.Sequential)] private struct Variable { public nint Key, Value; }

    private static nint Export(string name) => NativeLibrary.GetExport(_library, name);

    // ---- When an emulator fails: core/guard/guard.c ----

    private const uint Left = 0xE0000E11; // It wanted to end the program.
    private static delegate* unmanaged[Cdecl]<nint, void> _watch, _leave;
    private static delegate* unmanaged[Cdecl]<nint, nint, nint, nint, nint, nint*, nuint*, uint> _guarded;
    private static delegate* unmanaged[Cdecl]<nint> _me;
    private static delegate* unmanaged[Cdecl]<nint, int> _free, _inside;
    private const uint Stuck = 0xE0000E12;
    /// <summary>A picture that keeps the emulator itself busy for this long will never come, in seconds. A slow disk, or shaders that are made, don't count.</summary>
    internal static int Longest = 15;
    private nint _thread; // For _free.
    private int _busy; // The number of the picture that is worked out now. 0 between them.
    private Timer? _watcher;
    /// <summary>Its library is in a state nobody knows, and must not be used again.</summary>
    private bool _broken;
    /// <summary>The libraries that stay loaded and unused since they failed, and how many copies of them were made.</summary>
    private static readonly Dictionary<string, int> Spoiled = [];

    /// <summary>
    /// For tests: which calls came on another stack than the one the thread began with. An emulator that switches between stacks has to go back first,
    /// see core/bridge.c and core/patches/bsnes.patch. .NET reads the stack when it cleans up memory, and otherwise it damages the memory or ends the program.
    /// </summary>
    internal static HashSet<string>? Strays;
    [ThreadStatic] private static nint _home;
    private static nint Stack(void* at) { nint* about = stackalloc nint[6]; return VirtualQuery(at, about, 48) == 0 ? 0 : about[1]; }
    [DllImport("kernel32")] private static extern nuint VirtualQuery(void* at, void* about, nuint size);
    private static void Came(string call)
    {
        if (Strays is not { } all || _home == 0) return; // Or on a thread of the emulator's own, which is fine.
        var here = 0;
        if (Stack(&here) != _home) lock (all) all.Add(call);
    }

    /// <summary>Calls the emulator. When it fails, <see cref="Ended"/> is true from then on, and nothing is called any more: a damaged game must not take VibeCast along.</summary>
    private nint Do(nint function, nint a = 0, nint b = 0, nint c = 0, nint d = 0)
    {
        if (_broken) return 0;
        nint result = 0;
        nuint where = 0;
        if (Strays is not null) _home = Stack(&result);
        var why = _guarded(function, a, b, c, d, &result, &where);
        if (why == 0) return result;
        (_broken, Ended) = (true, true);
        OnTrouble?.Invoke(why == Left ? "The emulator wanted to end the program, and was stopped." : why == Stuck ? $"The emulator hung (at {(nint)where - _library:X})." : $"The emulator crashed ({why:X8} at {(nint)where - _library:X}).");
        return 0;
    }
    private nint Do(string name, nint a = 0, nint b = 0) => Do(Export(name), a, b);
    private bool Yes(string name, nint a = 0, nint b = 0) => (byte)Do(name, a, b) != 0; // They only set the lowest byte.

    /// <summary>Some games that are damaged keep the emulator busy forever, with no picture coming. DOS may take its time, since it reads whole archives.</summary>
    private void Watch()
    {
        if (!_whole) return;
        _thread = _me();
        // It is counted in looks, not by the clock, which goes on while the PC sleeps.
        var (last, looks) = (0, 0);
        var unwanted = Unwanted;
        _watcher = new(_ =>
        {
            var now = Volatile.Read(ref _busy);
            if (now == 0 || now != last) { (last, looks) = (now, 0); return; }
            looks = _inside(_thread) != 0 ? looks + 1 : Math.Max(0, looks - 2);
            if (looks >= (unwanted?.Invoke() == true ? 2 : Longest)) _free(_thread);
        }, null, 1000, 1000);
    }

    /// <summary>The library, or a copy of it when it failed before: Windows gives the same one again while it is loaded.</summary>
    private static nint Open(string library)
    {
        if (_watch is null)
        {
            var guard = NativeLibrary.Load(Path.Combine(Path.GetDirectoryName(typeof(Core).Assembly.Location)!, "retro_guard.dll"));
            _guarded = (delegate* unmanaged[Cdecl]<nint, nint, nint, nint, nint, nint*, nuint*, uint>)NativeLibrary.GetExport(guard, "guard_call");
            _leave = (delegate* unmanaged[Cdecl]<nint, void>)NativeLibrary.GetExport(guard, "guard_leave");
            _me = (delegate* unmanaged[Cdecl]<nint>)NativeLibrary.GetExport(guard, "guard_me");
            _free = (delegate* unmanaged[Cdecl]<nint, int>)NativeLibrary.GetExport(guard, "guard_free");
            _inside = (delegate* unmanaged[Cdecl]<nint, int>)NativeLibrary.GetExport(guard, "guard_busy");
            _watch = (delegate* unmanaged[Cdecl]<nint, void>)NativeLibrary.GetExport(guard, "guard_watch");
        }
        if (Libraries.TryGetValue(library, out var there)) return there;
        var from = library;
        if (Spoiled.TryGetValue(library, out var copies))
        {
            var folder = Path.Combine(Path.GetTempPath(), "VibeCast emulators");
            // Those of earlier times. The ones that are in use stay.
            if (Directory.Exists(folder)) foreach (var old in Directory.GetFiles(folder)) try { File.Delete(old); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            Directory.CreateDirectory(folder);
            from = Path.Combine(folder, $"{System.Environment.ProcessId}-{copies}-{Path.GetFileName(library)}");
            File.Copy(library, from, true);
        }
        var loaded = NativeLibrary.Load(from);
        _watch(loaded);
        return Libraries[library] = loaded;
    }

    protected Core() { }
    private Core(string saves, string system, IReadOnlyDictionary<string, string> options)
    {
        (_saves, _system) = (Marshal.StringToCoTaskMemUTF8(saves), Marshal.StringToCoTaskMemUTF8(system));
        foreach (var (k, v) in options) _options[k] = Marshal.StringToCoTaskMemUTF8(v);
    }

    /// <summary>For the thread that starts one: whether it is still wanted, since some take minutes.</summary>
    [ThreadStatic] public static Func<bool>? Unwanted;
    /// <summary>How long it may take, in seconds.</summary>
    [ThreadStatic] public static int Patience;

    /// <summary>Virtua Racing for the Genesis has a processor of its own, the SVP. BlastEm doesn't have it, and ends the whole program when the game asks for it.</summary>
    internal static bool NeedsSvp(string rom)
    {
        try
        {
            using var f = File.OpenRead(rom);
            var all = new byte[512 + 16384];
            var there = f.ReadAtLeast(all, all.Length, false);
            if (there < 0x200) return false;
            // The number of the game. In a .smd file, the bytes at odd places come first, and then those between them.
            var plain = System.Text.Encoding.Latin1.GetString(all, 0x180, 16);
            var mixed = string.Concat(Enumerable.Range(0x180, 16).Select(i => (char)all[512 + (i % 2 == 0 ? 8192 : 0) + i / 2]));
            return new[] { plain, mixed }.Any(n => n.Contains("MK-1229") || n.Contains("G-7001"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Starts a game. Null when the file is not a game that works. Waits for another one that is still ending.</summary>
    public static Core? Load(string library, string rom, string saves, string system, IReadOnlyDictionary<string, string> options, Device one, Device two)
    {
        // The emulators say yes to nearly anything. The smallest cartridges had 8 KB, and those of the SNES 32. For a disc the file only names others.
        if (new FileInfo(Dos.Bare(rom)) is not { Exists: true } file || file.Length < (library.Contains("bsnes") ? 0x8000 : library.Contains("pcsx") || library.Contains("rpcs3") || library.Contains("cemu") || library.Contains("dosbox") || library.Contains("flycast") || rom.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase) ? 1 : 0x1000)) return null;
        if (library.Contains("blastem") && NeedsSvp(rom)) return null;
        if (Apart.Wants(library)) return Apart.Start(library, rom, saves, system, options, one, two);
        // A game that hangs would never leave its place.
        if (!One.TryEnter(10_000)) throw new InvalidOperationException("The game before this one never ended.");
        var core = new Core(saves, system, options) { _whole = !library.Contains("dosbox") };
        var started = false;
        try
        {
            _library = Open(library);
            _now = core;
            core.Do("retro_set_environment", (nint)(delegate* unmanaged[Cdecl]<uint, nint, byte>)&Environment);
            core.Do("retro_init");
            core.Do("retro_set_video_refresh", (nint)(delegate* unmanaged[Cdecl]<nint, uint, uint, nuint, void>)&Video);
            core.Do("retro_set_audio_sample", (nint)(delegate* unmanaged[Cdecl]<short, short, void>)&AudioOne);
            core.Do("retro_set_audio_sample_batch", (nint)(delegate* unmanaged[Cdecl]<short*, nuint, nuint>)&Audio);
            core.Do("retro_set_input_poll", (nint)(delegate* unmanaged[Cdecl]<void>)&Poll);
            core.Do("retro_set_input_state", (nint)(delegate* unmanaged[Cdecl]<uint, uint, uint, uint, short>)&Input);
            About about = default;
            core.Do("retro_get_system_info", (nint)(&about));
            var path = Marshal.StringToCoTaskMemUTF8(rom);
            try
            {
                // Some open the file themselves, others want what is in it.
                var data = about.Path != 0 || library.Contains("bsnes") ? null : File.ReadAllBytes(rom);
                fixed (byte* p = data)
                {
                    var game = new Game { Path = path, Data = (nint)p, Size = (nuint)(data?.Length ?? 0) };
                    var (folder, name, ending) = (Marshal.StringToCoTaskMemUTF8(Path.GetDirectoryName(rom)), Marshal.StringToCoTaskMemUTF8(Path.GetFileNameWithoutExtension(rom)), Marshal.StringToCoTaskMemUTF8(Path.GetExtension(rom).TrimStart('.').ToLowerInvariant()));
                    var more = new More { Path = path, Folder = folder, Name = name, Ending = ending, Data = (nint)p, Size = game.Size };
                    core._more = data is null ? null : &more;
                    started = core.Yes("retro_load_game", (nint)(&game));
                    core._more = null;
                    foreach (var s in new[] { folder, name, ending }) Marshal.FreeCoTaskMem(s);
                }
            }
            finally { Marshal.FreeCoTaskMem(path); }
            if (!started) { core.Do("retro_deinit"); core.Forget(library); return null; }
            core.Plug(0, one);
            core.Plug(1, two);
            if (library.Contains("pcsx")) for (var i = 2; i < 5; i++) core.Plug(i, two);
            (core._own, core._name) = (_library, library);
            core.Measure();
            if (core._gl is not null) core.Do(core._drawing.Begin);
            core.Watch();
            if (core._broken) { started = false; core.Forget(library); return null; }
            return core;
        }
        finally { if (!started) core.Free(); }
    }

    /// <summary>
    /// A second one of the same game beside this one, on the same thread, from a copy of the emulator: it keeps what it knows in its library, so
    /// one library is one console. Before anything is done with either of them, <see cref="Use"/> says which it is. Closed before the first.
    /// </summary>
    public Core? Twin(string library, string rom, string saves, string system, IReadOnlyDictionary<string, string> options, Device one, Device two)
    {
        var copy = Path.Combine(saves, "twin", Path.GetFileName(library));
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        if (!Libraries.ContainsKey(copy)) File.Copy(library, copy, true);
        Core? twin = null;
        try { twin = Load(copy, rom, saves, system, options, one, two); return twin; }
        finally { if (twin is null) Use(); }
    }
    public void Use() { if (_own != 0) (_library, _now) = (_own, this); }

    private void Measure()
    {
        Info info = default;
        Do("retro_get_system_av_info", (nint)(&info));
        if (_broken) return;
        (Fps, SampleRate, Aspect) = (info.Fps, (int)Math.Round(info.Rate), info.Aspect);
        if (_gl is not null && !_gl.Prepare((int)info.MaxWidth, (int)info.MaxHeight)) throw new InvalidOperationException("Not enough graphics memory.");
    }

    public virtual void Plug(int port, Device device) { Touched++; Do("retro_set_controller_port_device", port, (nint)device); }
    /// <summary>Emulates one picture.</summary>
    public virtual void Run()
    {
        Ran++;
        Volatile.Write(ref _busy, Ran);
        Do("retro_run");
        Volatile.Write(ref _busy, 0);
    }
    /// <summary>How many it has worked out since it was turned on or reset.</summary>
    public int Ran { get; private set; }
    /// <summary>A key of a keyboard, by the number SDL gave it.</summary>
    public virtual void Type(uint key, bool down)
    {
        if (_typed is null || !(down ? _down.Add(key) : _down.Remove(key))) return;
        Do((nint)_typed, down ? 1 : 0, (nint)key, down && key is >= 32 and < 127 ? (nint)key : 0);
    }
    /// <summary>Lets go of every key.</summary>
    public void Untype() { foreach (var k in _down.ToList()) Type(k, false); }
    public virtual void Reset() { Touched++; Ran = 0; Do("retro_reset"); }
    /// <summary>How many lines the console sends just now, from the emulators that say so. Else 0.</summary>
    public virtual int Lines => NativeLibrary.TryGetExport(_library, "retro_console_lines", out var f) ? (int)Do(f) : 0;

    /// <summary>Changes the settings of the emulator. It reads them before the next picture.</summary>
    public virtual void Options(IReadOnlyDictionary<string, string> options)
    {
        foreach (var (k, v) in options)
        {
            if (_options.TryGetValue(k, out var old)) { if (Marshal.PtrToStringUTF8(old) == v) continue; Marshal.FreeCoTaskMem(old); }
            _options[k] = Marshal.StringToCoTaskMemUTF8(v);
            _optionsNew = true;
            Touched++;
        }
    }

    /// <summary>Which disc is in it, from 0. Another one is put in by opening the lid, taking it and closing the lid.</summary>
    public virtual int Disc
    {
        get => _change.Which == 0 ? 0 : (int)Do(_change.Which);
        set
        {
            if (_change.Take == 0 || value == Disc || value < 0 || value >= Discs) return;
            Touched++;
            Do(_change.Open, 1);
            Do(_change.Take, value);
            Do(_change.Open, 0);
        }
    }

    public virtual int Discs => _change.Count == 0 ? 0 : (int)Do(_change.Count);

    public virtual int StateSize => (int)Do("retro_serialize_size");
    public virtual byte[] Save()
    {
        var data = new byte[Do("retro_serialize_size")];
        fixed (byte* p = data) return Yes("retro_serialize", (nint)p, data.Length) ? data : [];
    }

    public virtual bool Restore(byte[] data)
    {
        // A shorter one would make the emulator read past its end.
        if (data.Length == 0 || _whole && data.Length != (int)Do("retro_serialize_size")) return false;
        Touched++;
        fixed (byte* p = data) return Yes("retro_unserialize", (nint)p, data.Length);
    }

    /// <summary>The same without making anything anew, for every picture. The size, or 0 when it did not work.</summary>
    public virtual int Save(ref byte[] into)
    {
        var size = (int)Do("retro_serialize_size");
        if (into.Length < size) into = new byte[size];
        fixed (byte* p = into) return size > 0 && Yes("retro_serialize", (nint)p, size) ? size : 0;
    }
    public virtual void Restore(byte[] data, int size) { fixed (byte* p = data) Do("retro_unserialize", (nint)p, size); }

    public const uint Cartridge = 0, Clock = 1;
    /// <summary>What the cartridge remembers, or its clock. It lies in the emulator, and is only good until the next picture. Empty when it has none.</summary>
    public virtual Span<byte> Memory(uint which)
    {
        var size = Do("retro_get_memory_size", (nint)which);
        var data = size == 0 ? 0 : Do("retro_get_memory_data", (nint)which);
        return data == 0 || size > 64 << 20 ? default : new((void*)data, (int)size);
    }

    /// <summary>Ends the game, which writes down what it saved.</summary>
    public virtual void Close()
    {
        // The one for DOS ends when somebody quits the game, which is no failure, and writes the last saves only here.
        if (!Ended || !_whole)
        {
            if (_gl is not null && _drawing.End != 0) Do(_drawing.End);
            Do("retro_unload_game");
            Do("retro_deinit");
        }
        // Nobody knows in what state one is that gave up. And that of the Nintendo 64 remembers the thread of its first game. So the next game gets a new one.
        // That for DOS can't start a second time at all.
        if (Ended || _gl is not null || !_whole) Forget(_name);
        Free();
    }

    private void Forget(string library)
    {
        Libraries.Remove(library);
        // What it does at its end could fail as well, and threads of its own may still be in it. So it just stays.
        if (_broken) { _leave(_library); Spoiled[library] = Spoiled.GetValueOrDefault(library) + 1; }
        else NativeLibrary.Free(_library);
    }

    private void Free()
    {
        if (_watcher is { } w) using (var over = new ManualResetEvent(false)) if (w.Dispose(over)) over.WaitOne();
        _watcher = null;
        _now = null;
        _gl?.Dispose();
        _gl = null;
        foreach (var v in _options.Values.Append(_saves).Append(_system)) Marshal.FreeCoTaskMem(v);
        _options.Clear();
        One.Exit();
    }

    // ---- What the emulator calls ----

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static byte Environment(uint what, nint data)
    {
        Came("asked");
        if (_now is not { } c) return 0;
        switch (what)
        {
            case 3: *(byte*)data = 1; return 1; // It may say that a picture is the same as the last.
            case 9: *(nint*)data = c._system; return 1;
            case 10: c._format = *(int*)data; return (byte)(c._format is 1 or 2 ? 1 : 0);
            case 11: c.Named = Described((Descriptor*)data); return 1;
            case 12: c._typed = *(delegate* unmanaged[Cdecl]<byte, uint, uint, ushort, void>*)data; return 1;
            case 13: c._change = Marshal.PtrToStructure<Changer>(data); return 1;
            case 58: c._change = Marshal.PtrToStructure<Changer>(data); return 1; // The same with more after it.
            case 7: c.Ended = true; return 1; // The emulator gave the game up.
            case 14:
                // OpenGL: 1 of any kind, 3 only what is new. It is made at once, because the emulator may ask for more right after.
                var d = (Drawing*)data;
                if (d->Kind is not (1 or 3)) return 0;
                c._gl ??= Gl.Create((int)Math.Max(d->Major, d->Kind == 3 ? 3 : 1), (int)d->Minor, d->Kind == 3);
                if (c._gl is null) return 0;
                d->Frame = (nint)(delegate* unmanaged[Cdecl]<nuint>)&FrameNow;
                d->Find = (nint)(delegate* unmanaged[Cdecl]<nint, nint>)&Find;
                c._drawing = *d;
                return 1;
            case 23: *(nint*)data = (nint)(delegate* unmanaged[Cdecl]<uint, int, ushort, byte>)&Shake; return 1;
            case 15:
                var v = (Variable*)data;
                if (v->Key == 0 || !c._options.TryGetValue(Marshal.PtrToStringUTF8(v->Key)!, out var value)) { v->Value = 0; return 0; }
                v->Value = value;
                return 1;
            case 16:
                // What can be set, as "What it is; the usual|another". Whatever nobody chose is as usual.
                for (v = (Variable*)data; v->Key != 0; v++)
                    if (Marshal.PtrToStringUTF8(v->Key) is { } key && !c._options.ContainsKey(key) && Marshal.PtrToStringUTF8(v->Value) is { } all && all.IndexOf("; ") is >= 0 and var at)
                        c._options[key] = Marshal.StringToCoTaskMemUTF8(all[(at + 2)..].Split('|')[0]);
                return 1;
            case 17:
                *(byte*)data = (byte)(c._optionsNew ? 1 : 0);
                c._optionsNew = false;
                return 1;
            case 27: *(nint*)data = (nint)(delegate* unmanaged[Cdecl]<int, nint, nint, nint, nint, nint, void>)&Say; return 1;
            case 31: *(nint*)data = c._saves; return 1;
            case 32: var i = (Info*)data; (c.Fps, c.SampleRate, c.Aspect) = (i->Fps, (int)Math.Round(i->Rate), i->Aspect); return 1;
            case 37: c.Aspect = ((Info*)data)->Aspect; return 1;
            case 66: if (c._more is null) return 0; *(More**)data = c._more; return 1;
            case 49 | 0x10000: *(byte*)data = (byte)(c.FastForward ? 1 : 0); return 1;
            default: return 0;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static void Video(nint data, uint width, uint height, nuint pitch)
    {
        Came("picture");
        if (data == 0 || _now is not { OnPicture: { } show } c) return;
        var (w, h) = ((int)width, (int)height);
        if (data == -1)
        {
            if (c._gl is null || w * h == 0) return;
            fixed (byte* p = c._gl.Read(w, h)) if (c._drawing.FromBelow != 0) show((nint)p + (h - 1) * w * 4, w, h, -w * 4); else show((nint)p, w, h, w * 4);
            return;
        }
        if (c._format == 1) { show(data, w, h, (int)pitch); return; }
        if (c._wide.Length < w * h * 4) c._wide = new byte[w * h * 4];
        fixed (byte* wide = c._wide)
        {
            for (var y = 0; y < h; y++)
            {
                var from = (ushort*)(data + y * (nint)pitch);
                var to = (uint*)wide + y * w;
                for (var x = 0; x < w; x++)
                {
                    uint p = from[x];
                    // The highest bits again as the lowest, so that white is white.
                    var (r, g, b) = c._format == 2 ? (p >> 11, p >> 5 & 63, p & 31) : (p >> 10 & 31, p >> 5 & 31, p & 31);
                    g = c._format == 2 ? g << 2 | g >> 4 : g << 3 | g >> 2;
                    to[x] = (r << 3 | r >> 2) << 16 | g << 8 | (b << 3 | b >> 2);
                }
            }
            show((nint)wide, w, h, w * 4);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static nuint Audio(short* data, nuint frames) { Came("sound"); _now?.OnSound?.Invoke(data, (int)frames); return frames; }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static void AudioOne(short left, short right)
    {
        Came("sound");
        var both = stackalloc short[] { left, right };
        _now?.OnSound?.Invoke(both, 1);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static void Poll() => Came("poll");

    private static short Far(float v) => (short)(Math.Clamp(v, -1, 1) * 32767);

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static nuint FrameNow() { Came("frame"); return _now?._gl?.Frame ?? 0; }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static nint Find(nint name) { Came("find"); return _now?._gl?.Find(Marshal.PtrToStringUTF8(name)!) ?? 0; }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static byte Shake(uint port, int which, ushort strength)
    {
        Came("shake");
        if (_now is not { } c || port >= c._shakes.Length) return 0;
        ref var s = ref c._shakes[port];
        var before = s;
        if (which == 0) s.Strong = strength / 65535f; else s.Weak = strength / 65535f;
        if (s != before) c.OnShake?.Invoke((int)port, s.Strong, s.Weak);
        return 1;
    }

    /// <summary>What the emulators complain about, for the log.</summary>
    public static Action<string>? OnTrouble;
    /// <summary>What an emulator said, without the time that some put in front, such as 56:46:035.</summary>
    internal static string Untimed(string said) => System.Text.RegularExpressions.Regex.Replace(said, @"^\s*\d+:\d+:\d+\s+", "");
    /// <summary>From how grave on: 0 for everything, 2 for warnings, 3 for errors.</summary>
    public static int Least = 2;

    /// <summary>
    /// What they say has holes, and what belongs in them follows, as numbers and texts. More than four, or numbers with a point, can't be had
    /// this way, and then the holes stay.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static void Say(int level, nint text, nint a, nint b, nint c, nint d)
    {
        Came("log");
        if (OnTrouble is not { } tell || level < Least || text == 0) return;
        var said = Marshal.PtrToStringUTF8(text)!;
        var holes = System.Text.RegularExpressions.Regex.Matches(said, "%[^%a-zA-Z]*([a-zA-Z]+)");
        if (holes.Count is > 0 and <= 4 && !holes.Any(h => h.Groups[1].Value[0] is 'f' or 'g' or 'e' or 'F'))
        {
            var all = stackalloc byte[1024];
            _snprintf(all, 1023, text, a, b, c, d);
            said = Marshal.PtrToStringUTF8((nint)all)!;
        }
        tell(said.Trim());
    }
    [DllImport("msvcrt", CallingConvention = CallingConvention.Cdecl)] private static extern int _snprintf(byte* to, nuint size, nint text, nint a, nint b, nint c, nint d);

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static short Input(uint port, uint device, uint index, uint id)
    {
        Came("buttons");
        if (_now is not { } c) return 0;
        switch (device & 0xFF)
        {
            case Joypad when id == AllButtons: return (short)(port < c.Held.Length ? c.Held[port] & 0xFFFF : 0);
            case Joypad: return (short)(port < c.Held.Length && id < 16 ? (c.Held[port] >> (int)id) & 1 : 0);
            case Keyboard: return (short)(c._down.Contains(id) ? 1 : 0);
            case Analog:
                if (port >= c.Sticks.Length) return 0;
                var s = c.Sticks[port];
                // The third is how far a button is pressed.
                return index switch { 0 => Far(id == 0 ? s.X : s.Y), 1 => Far(id == 0 ? s.OtherX : s.OtherY), _ => id switch { (uint)Button.L2 => c.Triggers[port].L, (uint)Button.R2 => c.Triggers[port].R, _ => 0 } is > 0 and var far ? Far(far)
                    : (short)(id < 16 && (c.Held[port] >> (int)id & 1) != 0 ? 32767 : 0) };
            case Mouse:
                var m = c.MouseMove;
                switch (id)
                {
                    case 0: c.MouseMove.X = 0; return (short)Math.Clamp(m.X, -c.Farthest, c.Farthest);
                    case 1: c.MouseMove.Y = 0; return (short)Math.Clamp(m.Y, -c.Farthest, c.Farthest);
                    case 2: return (short)(m.Left ? 1 : 0);
                    case 3: return (short)(m.Right ? 1 : 0);
                }
                return 0;
            case Pointer:
                // The emulator takes the Super Scope from a touch screen: one finger fires, two are its Cursor button, three Turbo, four Pause.
                var a = c.Aim;
                var fingers = a.Pause ? 4 : a.Turbo ? 3 : a.Cursor ? 2 : a.Fire ? 1 : 0;
                return id switch { 0 => (short)((Math.Clamp(a.X, 0, 1) * 2 - 1) * 32767), 1 => (short)((Math.Clamp(a.Y, 0, 1) * 2 - 1) * 32767), 2 => (short)(fingers > 0 ? 1 : 0), 3 => (short)fingers, _ => 0 };
            default: return 0;
        }
    }
}
