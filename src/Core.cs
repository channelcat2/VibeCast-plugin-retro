using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace VibeCast.Retro;

/// <summary>The buttons of a controller, in the order libretro numbers them, and named by where they lie on that of the SNES: B is the lowest, A the one at the right.</summary>
internal enum Button { B, Y, Select, Start, Up, Down, Left, Right, A, X, L, R, L2, R2, L3, R3 }

/// <summary>What can be plugged into a port of the SNES.</summary>
internal enum Device { Controller = 1, Mouse = 2, Multitap = 1 | (1 << 8), SuperScope = 4 | (1 << 8) }

/// <summary>
/// An emulator, through the interface of libretro. One runs at a time in the program, and after Load everything must
/// be called from the one thread that called Load.
/// </summary>
internal sealed unsafe class Core
{
    private const uint Joypad = 1, Mouse = 2, Pointer = 6;
    private static readonly Lock One = new();
    private static readonly Dictionary<string, nint> Libraries = [];
    private static nint _library; // Of the game that runs.
    private static Core? _now;

    /// <summary>A picture is there: 32 bits each, blue first. Only good during the call.</summary>
    public delegate void Picture(nint data, int width, int height, int pitch);
    public Picture? OnPicture;
    /// <summary>Sound, left and right in turn, at <see cref="SampleRate"/>.</summary>
    public delegate void Sound(short* data, int frames);
    public Sound? OnSound;
    /// <summary>The buttons each of five players holds, a bit for each <see cref="Button"/>.</summary>
    public readonly int[] Held = new int[5];
    /// <summary>For a mouse: how far it went since the last picture, and its buttons. Taken away once the game has read it.</summary>
    public (int X, int Y, bool Left, bool Right) MouseMove;
    /// <summary>For the Super Scope: where it aims, from 0 to 1, and its buttons.</summary>
    public (float X, float Y, bool Fire, bool Cursor, bool Turbo, bool Pause) Aim = (0.5f, 0.5f, false, false, false, false);
    public bool FastForward;

    public double Fps { get; private set; }
    public int SampleRate { get; private set; }
    public float Aspect { get; private set; }

    private readonly Dictionary<string, nint> _options = [];
    private readonly nint _saves, _system;
    private bool _optionsNew;
    private int _format; // As libretro numbers them: 0 has 15 bits for a point, 1 has 32 and 2 has 16.
    private byte[] _wide = [];
    private More* _more; // While a game is loaded: the same game told in more detail.

    [StructLayout(LayoutKind.Sequential)] private struct Game { public nint Path, Data; public nuint Size; public nint Meta; }
    [StructLayout(LayoutKind.Sequential)] private struct Info { public uint Width, Height, MaxWidth, MaxHeight; public float Aspect; public double Fps, Rate; }
    [StructLayout(LayoutKind.Sequential)] private struct More { public nint Path, Archive, Inside, Folder, Name, Ending, Meta, Data; public nuint Size; public byte InArchive, Stays; }
    [StructLayout(LayoutKind.Sequential)] private struct About { public nint Name, Version, Endings; public byte Path, Pack; }
    [StructLayout(LayoutKind.Sequential)] private struct Variable { public nint Key, Value; }

    private static T Call<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(_library, name));
    private static nint Export(string name) => NativeLibrary.GetExport(_library, name);

    private Core(string saves, string system, IReadOnlyDictionary<string, string> options)
    {
        (_saves, _system) = (Marshal.StringToCoTaskMemUTF8(saves), Marshal.StringToCoTaskMemUTF8(system));
        foreach (var (k, v) in options) _options[k] = Marshal.StringToCoTaskMemUTF8(v);
    }

    /// <summary>Starts a game. Null when the file is not a game that works. Waits for another one that is still ending.</summary>
    public static Core? Load(string library, string rom, string saves, string system, IReadOnlyDictionary<string, string> options, Device one, Device two)
    {
        // The emulators say yes to nearly anything. The smallest cartridges had 8 KB, and those of the SNES 32.
        if (new FileInfo(rom) is not { Exists: true } file || file.Length < (library.Contains("bsnes") ? 0x8000 : 0x1000)) return null;
        One.Enter();
        var core = new Core(saves, system, options);
        var started = false;
        try
        {
            if (!Libraries.TryGetValue(library, out _library)) Libraries[library] = _library = NativeLibrary.Load(library);
            _now = core;
            ((delegate* unmanaged[Cdecl]<nint, void>)Export("retro_set_environment"))((nint)(delegate* unmanaged[Cdecl]<uint, nint, byte>)&Environment);
            Plain("retro_init");
            ((delegate* unmanaged[Cdecl]<nint, void>)Export("retro_set_video_refresh"))((nint)(delegate* unmanaged[Cdecl]<nint, uint, uint, nuint, void>)&Video);
            ((delegate* unmanaged[Cdecl]<nint, void>)Export("retro_set_audio_sample"))((nint)(delegate* unmanaged[Cdecl]<short, short, void>)&AudioOne);
            ((delegate* unmanaged[Cdecl]<nint, void>)Export("retro_set_audio_sample_batch"))((nint)(delegate* unmanaged[Cdecl]<short*, nuint, nuint>)&Audio);
            ((delegate* unmanaged[Cdecl]<nint, void>)Export("retro_set_input_poll"))((nint)(delegate* unmanaged[Cdecl]<void>)&Poll);
            ((delegate* unmanaged[Cdecl]<nint, void>)Export("retro_set_input_state"))((nint)(delegate* unmanaged[Cdecl]<uint, uint, uint, uint, short>)&Input);
            About about = default;
            ((delegate* unmanaged[Cdecl]<About*, void>)Export("retro_get_system_info"))(&about);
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
                    started = ((delegate* unmanaged[Cdecl]<Game*, byte>)Export("retro_load_game"))(&game) != 0;
                    core._more = null;
                    foreach (var s in new[] { folder, name, ending }) Marshal.FreeCoTaskMem(s);
                }
            }
            finally { Marshal.FreeCoTaskMem(path); }
            if (!started) { Plain("retro_deinit"); return null; }
            core.Plug(0, one);
            core.Plug(1, two);
            core.Measure();
            return core;
        }
        finally { if (!started) core.Free(); }
    }

    private static void Plain(string name) => ((delegate* unmanaged[Cdecl]<void>)Export(name))();

    private void Measure()
    {
        Info info;
        ((delegate* unmanaged[Cdecl]<Info*, void>)Export("retro_get_system_av_info"))(&info);
        (Fps, SampleRate, Aspect) = (info.Fps, (int)Math.Round(info.Rate), info.Aspect);
    }

    public void Plug(int port, Device device) => ((delegate* unmanaged[Cdecl]<uint, uint, void>)Export("retro_set_controller_port_device"))((uint)port, (uint)device);
    /// <summary>Emulates one picture.</summary>
    public void Run() => ((delegate* unmanaged[Cdecl]<void>)Export("retro_run"))();
    public void Reset() => Plain("retro_reset");

    /// <summary>Changes the settings of the emulator. It reads them before the next picture.</summary>
    public void Options(IReadOnlyDictionary<string, string> options)
    {
        foreach (var (k, v) in options)
        {
            if (_options.TryGetValue(k, out var old)) { if (Marshal.PtrToStringUTF8(old) == v) continue; Marshal.FreeCoTaskMem(old); }
            _options[k] = Marshal.StringToCoTaskMemUTF8(v);
            _optionsNew = true;
        }
    }

    public byte[] Save()
    {
        var data = new byte[((delegate* unmanaged[Cdecl]<nuint>)Export("retro_serialize_size"))()];
        fixed (byte* p = data) return ((delegate* unmanaged[Cdecl]<byte*, nuint, byte>)Export("retro_serialize"))(p, (nuint)data.Length) != 0 ? data : [];
    }

    public bool Restore(byte[] data)
    {
        // A shorter one would make the emulator read past its end.
        if (data.Length != (int)((delegate* unmanaged[Cdecl]<nuint>)Export("retro_serialize_size"))()) return false;
        fixed (byte* p = data) return ((delegate* unmanaged[Cdecl]<byte*, nuint, byte>)Export("retro_unserialize"))(p, (nuint)data.Length) != 0;
    }

    /// <summary>The same without making anything anew, for every picture. The size, or 0 when it did not work.</summary>
    public int Save(ref byte[] into)
    {
        var size = (int)((delegate* unmanaged[Cdecl]<nuint>)Export("retro_serialize_size"))();
        if (into.Length < size) into = new byte[size];
        fixed (byte* p = into) return size > 0 && ((delegate* unmanaged[Cdecl]<byte*, nuint, byte>)Export("retro_serialize"))(p, (nuint)size) != 0 ? size : 0;
    }
    public void Restore(byte[] data, int size) { fixed (byte* p = data) ((delegate* unmanaged[Cdecl]<byte*, nuint, byte>)Export("retro_unserialize"))(p, (nuint)size); }

    public const uint Cartridge = 0, Clock = 1;
    /// <summary>What the cartridge remembers, or its clock. It lies in the emulator, and is only good until the next picture. Empty when it has none.</summary>
    public Span<byte> Memory(uint which)
    {
        var size = ((delegate* unmanaged[Cdecl]<uint, nuint>)Export("retro_get_memory_size"))(which);
        var data = size == 0 ? 0 : ((delegate* unmanaged[Cdecl]<uint, nint>)Export("retro_get_memory_data"))(which);
        return data == 0 || size > 64 << 20 ? default : new((void*)data, (int)size);
    }

    /// <summary>Ends the game, which writes down what it saved.</summary>
    public void Close()
    {
        Plain("retro_unload_game");
        Plain("retro_deinit");
        Free();
    }

    private void Free()
    {
        _now = null;
        foreach (var v in _options.Values.Append(_saves).Append(_system)) Marshal.FreeCoTaskMem(v);
        _options.Clear();
        One.Exit();
    }

    // ---- What the emulator calls ----

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static byte Environment(uint what, nint data)
    {
        if (_now is not { } c) return 0;
        switch (what)
        {
            case 3: *(byte*)data = 1; return 1; // It may say that a picture is the same as the last.
            case 9: *(nint*)data = c._system; return 1;
            case 10: c._format = *(int*)data; return (byte)(c._format is 1 or 2 ? 1 : 0);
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
            case 27: *(nint*)data = (nint)(delegate* unmanaged[Cdecl]<int, nint, void>)&Say; return 1;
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
        if (data is 0 or -1 || _now is not { OnPicture: { } show } c) return;
        var (w, h) = ((int)width, (int)height);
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
    private static nuint Audio(short* data, nuint frames) { _now?.OnSound?.Invoke(data, (int)frames); return frames; }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static void AudioOne(short left, short right)
    {
        var both = stackalloc short[] { left, right };
        _now?.OnSound?.Invoke(both, 1);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static void Poll() { }

    /// <summary>Some emulators need somebody to talk to. What they say has holes, and what belongs in them can't be had here, so nobody listens.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static void Say(int level, nint text) { }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static short Input(uint port, uint device, uint index, uint id)
    {
        if (_now is not { } c) return 0;
        switch (device & 0xFF)
        {
            case Joypad: return (short)(port < c.Held.Length && id < 16 ? (c.Held[port] >> (int)id) & 1 : 0);
            case Mouse:
                var m = c.MouseMove;
                switch (id)
                {
                    case 0: c.MouseMove.X = 0; return (short)Math.Clamp(m.X, -127, 127);
                    case 1: c.MouseMove.Y = 0; return (short)Math.Clamp(m.Y, -127, 127);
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
