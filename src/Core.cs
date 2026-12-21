using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace VibeCast.Retro;

/// <summary>The buttons of a SNES controller, in the order libretro numbers them.</summary>
internal enum Button { B, Y, Select, Start, Up, Down, Left, Right, A, X, L, R }

/// <summary>What can be plugged into a port of the SNES.</summary>
internal enum Device { Controller = 1, Mouse = 2, Multitap = 1 | (1 << 8), SuperScope = 4 | (1 << 8) }

/// <summary>
/// The emulator bsnes, through the interface of libretro. There is one of it in the program, and after Load everything must
/// be called from the one thread that called Load.
/// </summary>
internal sealed unsafe class Core
{
    private const uint Joypad = 1, Mouse = 2, Pointer = 6;
    private static readonly Lock One = new();
    private static nint _library;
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

    [StructLayout(LayoutKind.Sequential)] private struct Game { public nint Path, Data; public nuint Size; public nint Meta; }
    [StructLayout(LayoutKind.Sequential)] private struct Info { public uint Width, Height, MaxWidth, MaxHeight; public float Aspect; public double Fps, Rate; }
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
        // The emulator says yes to anything. The smallest cartridges had 32 KB.
        if (new FileInfo(rom) is not { Exists: true, Length: >= 0x8000 }) return null;
        One.Enter();
        var core = new Core(saves, system, options);
        var started = false;
        try
        {
            if (_library == 0) _library = NativeLibrary.Load(library);
            _now = core;
            ((delegate* unmanaged[Cdecl]<nint, void>)Export("retro_set_environment"))((nint)(delegate* unmanaged[Cdecl]<uint, nint, byte>)&Environment);
            ((delegate* unmanaged[Cdecl]<nint, void>)Export("retro_set_video_refresh"))((nint)(delegate* unmanaged[Cdecl]<nint, uint, uint, nuint, void>)&Video);
            ((delegate* unmanaged[Cdecl]<nint, void>)Export("retro_set_audio_sample"))((nint)(delegate* unmanaged[Cdecl]<short, short, void>)&AudioOne);
            ((delegate* unmanaged[Cdecl]<nint, void>)Export("retro_set_audio_sample_batch"))((nint)(delegate* unmanaged[Cdecl]<short*, nuint, nuint>)&Audio);
            ((delegate* unmanaged[Cdecl]<nint, void>)Export("retro_set_input_poll"))((nint)(delegate* unmanaged[Cdecl]<void>)&Poll);
            ((delegate* unmanaged[Cdecl]<nint, void>)Export("retro_set_input_state"))((nint)(delegate* unmanaged[Cdecl]<uint, uint, uint, uint, short>)&Input);
            Plain("retro_init");
            var path = Marshal.StringToCoTaskMemUTF8(rom);
            try
            {
                var game = new Game { Path = path };
                started = ((delegate* unmanaged[Cdecl]<Game*, byte>)Export("retro_load_game"))(&game) != 0;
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
            case 9: *(nint*)data = c._system; return 1;
            case 10: return (byte)(*(int*)data == 1 ? 1 : 0); // XRGB8888.
            case 15:
                var v = (Variable*)data;
                if (v->Key == 0 || !c._options.TryGetValue(Marshal.PtrToStringUTF8(v->Key)!, out var value)) return 0;
                v->Value = value;
                return 1;
            case 17:
                *(byte*)data = (byte)(c._optionsNew ? 1 : 0);
                c._optionsNew = false;
                return 1;
            case 31: *(nint*)data = c._saves; return 1;
            case 37: c.Aspect = ((Info*)data)->Aspect; return 1;
            case 49 | 0x10000: *(byte*)data = (byte)(c.FastForward ? 1 : 0); return 1;
            default: return 0;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static void Video(nint data, uint width, uint height, nuint pitch) { if (data != 0) _now?.OnPicture?.Invoke(data, (int)width, (int)height, (int)pitch); }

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

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static short Input(uint port, uint device, uint index, uint id)
    {
        if (_now is not { } c) return 0;
        switch (device & 0xFF)
        {
            case Joypad: return (short)(port < c.Held.Length && id < 12 ? (c.Held[port] >> (int)id) & 1 : 0);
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
