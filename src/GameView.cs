using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace VibeCast.Retro;

/// <summary>The piece of the window that a game draws on. WPF can put nothing of its own over it.</summary>
internal sealed class GameView : HwndHost
{
    private delegate nint NativeProc(nint hwnd, uint msg, nint w, nint l);
    private static readonly NativeProc Proc = DefWindowProcW;
    private static bool _registered;

    /// <summary>The mouse went this far, and holds these buttons.</summary>
    public event Action<int, int, bool, bool>? Mouse;
    private bool _left, _right;
    /// <summary>A click at a place, from -1 to 1 from the left and from below, and a turn of the wheel. For the room.</summary>
    public event Action<float, float>? Clicked;
    /// <summary>The mouse is at that place now.</summary>
    public event Action<float, float>? Moved;
    /// <summary>What is under the mouse can be clicked.</summary>
    public bool Hand { get; set; }
    public event Action<int>? Wheel;
    public event Action? RightClicked;
    public event Action? MiddleClicked;
    /// <summary>The middle button went up again, also when that was outside of the picture.</summary>
    public event Action? MiddleReleased;

    protected override unsafe HandleRef BuildWindowCore(HandleRef parent)
    {
        const string name = "VibeCastGame";
        var instance = GetModuleHandleW(null);
        if (!_registered)
            fixed (char* n = name)
            {
                var wc = new WndClass { Proc = Marshal.GetFunctionPointerForDelegate(Proc), Instance = instance, Background = GetStockObject(4), Name = (nint)n };
                _registered = RegisterClassW(&wc) != 0;
            }
        return new(this, CreateWindowExW(0, name, "", 0x40000000 | 0x02000000, 0, 0, 1, 1, parent.Handle, 0, instance, 0));
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        TakeMouse(false);
        DestroyWindow(hwnd.Handle);
    }

    /// <summary>WPF gives a hidden window no size. What is made ready for this one has to know it before it is seen.</summary>
    public void Measure()
    {
        if (Visibility == Visibility.Visible || PresentationSource.FromVisual(this) is not { CompositionTarget: { } t, RootVisual: { } root } || Handle == 0) return;
        var r = TransformToAncestor(root).TransformBounds(new(RenderSize));
        var (from, to) = (t.TransformToDevice.Transform(r.TopLeft), t.TransformToDevice.Transform(r.BottomRight));
        SetWindowPos(Handle, 0, (int)Math.Round(from.X), (int)Math.Round(from.Y), (int)Math.Round(to.X - from.X), (int)Math.Round(to.Y - from.Y), 0x4 | 0x10); // Not in front of anything, and not to the front.
    }

    /// <summary>Before the other pictures of its page: two of them can lie on each other.</summary>
    public void ToFront() { if (Handle != 0) SetWindowPos(Handle, 0, 0, 0, 0, 0, 0x1 | 0x2 | 0x10); }

    /// <summary>How far the mouse itself moves, also at the edge of the screen.</summary>
    public void TakeMouse(bool on)
    {
        if (on == _taking) return;
        _taking = on;
        (_left, _right) = (false, false);
        RegisterRawInputDevices([new RawDevice { Page = 1, Usage = 2, Flags = on ? 0u : 1u, Target = on ? Handle : 0 }], 1, (uint)Marshal.SizeOf<RawDevice>());
    }
    private bool _taking;

    protected override unsafe nint WndProc(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0xFF && _taking)
        {
            RawMouse m;
            var size = (uint)sizeof(RawMouse);
            if (GetRawInputData(l, 0x10000003, &m, ref size, (uint)(8 + 2 * sizeof(nint))) != uint.MaxValue && m.Type == 0)
            {
                if ((m.Buttons & 1) != 0) _left = true;
                if ((m.Buttons & 2) != 0) _left = false;
                if ((m.Buttons & 4) != 0) _right = true;
                if ((m.Buttons & 8) != 0) _right = false;
                Mouse?.Invoke((m.Flags & 1) == 0 ? m.X : 0, (m.Flags & 1) == 0 ? m.Y : 0, _left, _right);
            }
        }
        else if (msg == 0x20)
        {
            SetCursor(Pointer.Hidden || _taking ? 0 : LoadCursorW(0, Hand ? 32649 : 32512));
            handled = true;
            return 1;
        }
        else if (msg == 0x200)
        {
            Pointer.Moved();
            if (Moved is { } moved && !Pointer.Hidden && GetClientRect(hwnd, out var all)) moved((short)l * 2f / Math.Max(1, all.R) - 1, 1 - (short)(l >> 16) * 2f / Math.Max(1, all.B));
        }
        else if (msg == 0x201 && Clicked is { } clicked && GetClientRect(hwnd, out var r))
        {
            Pointer.Show();
            clicked((short)l * 2f / Math.Max(1, r.R) - 1, 1 - (short)(l >> 16) * 2f / Math.Max(1, r.B));
        }
        else if (msg == 0x204 && RightClicked is { } right) { Pointer.Show(); right(); }
        else if (msg == 0x207 && MiddleClicked is { } middle) { Pointer.Show(); if (MiddleReleased is not null) SetCapture(hwnd); middle(); }
        else if (msg == 0x208 && MiddleReleased is { } released) { ReleaseCapture(); released(); }
        else if (msg == 0x20A && Wheel is { } wheel) { wheel((short)(w >> 16)); handled = true; }
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)] private struct WndClass { public uint Style; public nint Proc; public int Extra, WndExtra; public nint Instance, Icon, Cursor, Background, Menu, Name; }
    [StructLayout(LayoutKind.Sequential)] private struct RawDevice { public ushort Page, Usage; public uint Flags; public nint Target; }
    [StructLayout(LayoutKind.Sequential)] private struct RawMouse { public uint Type, Size; public nint Device, Param; public ushort Flags; public uint Buttons, Raw; public int X, Y; public uint Extra; }
    [DllImport("user32")] private static extern bool RegisterRawInputDevices(RawDevice[] devices, uint count, uint size);
    [DllImport("user32")] private static extern unsafe uint GetRawInputData(nint input, uint what, void* data, ref uint size, uint header);
    private struct Box { public int L, T, R, B; }
    [DllImport("user32")] private static extern bool GetClientRect(nint hwnd, out Box r);
    [DllImport("user32")] private static extern nint SetCapture(nint hwnd);
    [DllImport("user32")] private static extern bool ReleaseCapture();
    [DllImport("user32")] private static extern nint SetCursor(nint cursor);
    [DllImport("user32")] private static extern nint LoadCursorW(nint instance, nint name);
    [DllImport("user32")] private static extern unsafe ushort RegisterClassW(WndClass* wc);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32")] private static extern nint DefWindowProcW(nint hwnd, uint msg, nint w, nint l);
    [DllImport("user32")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32")] private static extern bool DestroyWindow(nint hwnd);
    [DllImport("gdi32")] private static extern nint GetStockObject(int i);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
}
