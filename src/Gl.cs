using System.Runtime.InteropServices;

namespace VibeCast.Retro;

/// <summary>
/// The graphics card for emulators that draw with OpenGL. They draw into a picture that no window shows, and it is read back when it is done, so
/// that everything after it, such as the filters, works as for the others. Belongs to the thread that made it.
/// </summary>
internal sealed unsafe class Gl : IDisposable
{
    private readonly nint _window, _dc, _context;
    private readonly Dictionary<string, nint> _functions = [];
    private uint _frame, _colour, _depth;
    private int _width, _height;
    private byte[] _pixels = [];

    public uint Frame => _frame;

    private Gl(nint window, nint dc, nint context) => (_window, _dc, _context) = (window, dc, context);

    /// <summary>Null when the graphics card can't do this version.</summary>
    public static Gl? Create(int major, int minor, bool core, Action<string>? log = null)
    {
        // It is never shown. OpenGL only wants some window to belong to.
        var window = CreateWindowExW(0, "STATIC", "", 0x80000000, 0, 0, 16, 16, 0, 0, GetModuleHandleW(0), 0);
        var dc = GetDC(window);
        var d = new Pixels { Size = 40, Version = 1, Flags = 0x25, ColorBits = 32, AlphaBits = 8, DepthBits = 24, StencilBits = 8 };
        nint simple = 0, context = 0;
        try
        {
            if (window == 0 || !SetPixelFormat(dc, ChoosePixelFormat(dc, ref d), ref d)) return null;
            simple = wglCreateContext(dc);
            if (simple == 0 || !wglMakeCurrent(dc, simple)) return null;
            if (major < 3 && !core) (context, simple) = (simple, 0);
            else if (wglGetProcAddress("wglCreateContextAttribsARB") is var make and not 0)
            {
                var wanted = stackalloc int[] { 0x2091, major, 0x2092, minor, 0x9126, core ? 1 : 2, 0 };
                context = ((delegate* unmanaged[Stdcall]<nint, nint, int*, nint>)make)(dc, 0, wanted);
            }
            if (context == 0 || !wglMakeCurrent(dc, context)) return null;
            return new Gl(window, dc, context);
        }
        finally
        {
            if (simple != 0) wglDeleteContext(simple);
            if (context == 0) { wglMakeCurrent(0, 0); ReleaseDC(window, dc); DestroyWindow(window); }
        }
    }

    public nint Find(string name)
    {
        if (_functions.TryGetValue(name, out var f)) return f;
        f = wglGetProcAddress(name);
        // The oldest functions are not told by the driver, but are in the library.
        if (f is >= -1 and <= 3) NativeLibrary.TryGetExport(NativeLibrary.Load("opengl32"), name, out f);
        return _functions[name] = f;
    }

    /// <summary>Makes the picture to draw into, as large as it may ever get.</summary>
    public bool Prepare(int width, int height)
    {
        if (_width >= width && _height >= height) return true;
        Clear();
        (_width, _height) = (width, height);
        uint frame, colour, depth;
        ((delegate* unmanaged[Stdcall]<int, uint*, void>)Find("glGenFramebuffers"))(1, &frame);
        ((delegate* unmanaged[Stdcall]<int, uint*, void>)Find("glGenTextures"))(1, &colour);
        ((delegate* unmanaged[Stdcall]<int, uint*, void>)Find("glGenRenderbuffers"))(1, &depth);
        (_frame, _colour, _depth) = (frame, colour, depth);
        ((delegate* unmanaged[Stdcall]<uint, uint, void>)Find("glBindTexture"))(0xDE1, colour);
        ((delegate* unmanaged[Stdcall]<uint, int, int, int, int, int, uint, uint, nint, void>)Find("glTexImage2D"))(0xDE1, 0, 0x8058, width, height, 0, 0x1908, 0x1401, 0);
        foreach (var name in new uint[] { 0x2800, 0x2801 }) ((delegate* unmanaged[Stdcall]<uint, uint, int, void>)Find("glTexParameteri"))(0xDE1, name, 0x2600);
        ((delegate* unmanaged[Stdcall]<uint, uint, void>)Find("glBindTexture"))(0xDE1, 0);
        ((delegate* unmanaged[Stdcall]<uint, uint, void>)Find("glBindRenderbuffer"))(0x8D41, depth);
        ((delegate* unmanaged[Stdcall]<uint, uint, int, int, void>)Find("glRenderbufferStorage"))(0x8D41, 0x88F0, width, height);
        ((delegate* unmanaged[Stdcall]<uint, uint, void>)Find("glBindRenderbuffer"))(0x8D41, 0);
        Bind(0x8D40, frame);
        ((delegate* unmanaged[Stdcall]<uint, uint, uint, uint, int, void>)Find("glFramebufferTexture2D"))(0x8D40, 0x8CE0, 0xDE1, colour, 0);
        ((delegate* unmanaged[Stdcall]<uint, uint, uint, uint, void>)Find("glFramebufferRenderbuffer"))(0x8D40, 0x821A, 0x8D41, depth);
        var good = ((delegate* unmanaged[Stdcall]<uint, uint>)Find("glCheckFramebufferStatus"))(0x8D40) == 0x8CD5;
        ((delegate* unmanaged[Stdcall]<float, float, float, float, void>)Find("glClearColor"))(0, 0, 0, 1);
        ((delegate* unmanaged[Stdcall]<uint, void>)Find("glClear"))(0x4000);
        return good;
    }

    private void Bind(uint kind, uint frame) => ((delegate* unmanaged[Stdcall]<uint, uint, void>)Find("glBindFramebuffer"))(kind, frame);
    private int Get(uint what) { int v; ((delegate* unmanaged[Stdcall]<uint, int*, void>)Find("glGetIntegerv"))(what, &v); return v; }

    /// <summary>What was drawn, blue first, from the lowest line on. Leaves everything as the emulator had it.</summary>
    public byte[] Read(int width, int height)
    {
        (width, height) = (Math.Min(width, _width), Math.Min(height, _height));
        if (_pixels.Length != width * height * 4) _pixels = new byte[width * height * 4];
        var set = (delegate* unmanaged[Stdcall]<uint, int, void>)Find("glPixelStorei");
        var (frame, buffer, row, align) = (Get(0x8CAA), Get(0x88ED), Get(0xD02), Get(0xD05));
        Bind(0x8CA8, _frame);
        ((delegate* unmanaged[Stdcall]<uint, uint, void>)Find("glBindBuffer"))(0x88EB, 0);
        set(0xD02, 0);
        set(0xD05, 4);
        fixed (byte* p = _pixels) ((delegate* unmanaged[Stdcall]<int, int, int, int, uint, uint, byte*, void>)Find("glReadPixels"))(0, 0, width, height, 0x80E1, 0x1401, p);
        set(0xD02, row);
        set(0xD05, align);
        ((delegate* unmanaged[Stdcall]<uint, uint, void>)Find("glBindBuffer"))(0x88EB, (uint)buffer);
        Bind(0x8CA8, (uint)frame);
        return _pixels;
    }

    private void Clear()
    {
        if (_frame == 0) return;
        var (frame, colour, depth) = (_frame, _colour, _depth);
        ((delegate* unmanaged[Stdcall]<int, uint*, void>)Find("glDeleteFramebuffers"))(1, &frame);
        ((delegate* unmanaged[Stdcall]<int, uint*, void>)Find("glDeleteTextures"))(1, &colour);
        ((delegate* unmanaged[Stdcall]<int, uint*, void>)Find("glDeleteRenderbuffers"))(1, &depth);
        _frame = 0;
    }

    public void Dispose()
    {
        Clear();
        wglMakeCurrent(0, 0);
        wglDeleteContext(_context);
        ReleaseDC(_window, _dc);
        DestroyWindow(_window);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Pixels
    {
        public ushort Size, Version; public uint Flags; public byte Type, ColorBits, R, Rs, G, Gs, B, Bs, AlphaBits, As, AccumBits, Ar, Ag, Ab, Aa, DepthBits, StencilBits, Aux, Layer, Reserved; public uint Mask, Visible, Damage;
    }
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32")] private static extern nint GetDC(nint window);
    [DllImport("user32")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("kernel32")] private static extern nint GetModuleHandleW(nint name);
    [DllImport("gdi32")] private static extern int ChoosePixelFormat(nint dc, ref Pixels d);
    [DllImport("gdi32")] private static extern bool SetPixelFormat(nint dc, int format, ref Pixels d);
    [DllImport("opengl32")] private static extern nint wglCreateContext(nint dc);
    [DllImport("opengl32")] private static extern bool wglDeleteContext(nint context);
    [DllImport("opengl32")] private static extern bool wglMakeCurrent(nint dc, nint context);
    [DllImport("opengl32", CharSet = CharSet.Ansi)] private static extern nint wglGetProcAddress(string name);
}
