using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace VibeCast.Retro;

/// <summary>How a picture of a game is put on the screen.</summary>
internal sealed record Showing(VideoFilter Filter, IReadOnlyDictionary<string, double> Values, string Shape, int White);

/// <summary>Draws the pictures of a game on a window, through a filter. Used by one thread.</summary>
internal sealed unsafe class Stage : IDisposable
{
    private readonly nint _window;
    private readonly bool _hdr;
    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly IDXGISwapChain3 _chain;
    private readonly nint _free;
    private readonly float _peak = 600;
    private ID3D11RenderTargetView? _target;
    private ID3D11Texture2D? _picture;
    private ID3D11ShaderResourceView? _view;
    private (int W, int H) _pictureSize, _size;
    private (VideoFilter Of, IFilterPass Pass)? _filter;
    private long _number;

    public (int W, int H) Size => _size;
    /// <summary>Words over the picture, and how strong they are, from 0 to 1.</summary>
    public (Words? Words, float Strength) Say { get; set; }
    private Hint? _hint;
    public bool HasPicture => _picture is not null;
    public bool Hdr => _hdr;

    public Stage(nint window, bool hdr)
    {
        (_window, _hdr) = (window, hdr);
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0], out _device!, out _context!).CheckError();
        using var dxgi = _device.QueryInterface<IDXGIDevice1>();
        using var adapter = dxgi.GetAdapter();
        using var factory = adapter.GetParent<IDXGIFactory2>();
        _size = Client();
        var d = new SwapChainDescription1
        {
            Width = (uint)_size.W, Height = (uint)_size.H, Format = hdr ? Format.R10G10B10A2_UNorm : Format.B8G8R8A8_UNorm, BufferCount = 2, BufferUsage = Usage.RenderTargetOutput, SampleDescription = new(1, 0),
            SwapEffect = SwapEffect.FlipDiscard, Scaling = Scaling.Stretch, AlphaMode = AlphaMode.Ignore, Flags = SwapChainFlags.FrameLatencyWaitableObject,
        };
        using var chain = factory.CreateSwapChainForHwnd(_device, window, d);
        factory.MakeWindowAssociation(window, WindowAssociationFlags.IgnoreAll);
        _chain = chain.QueryInterface<IDXGISwapChain3>();
        _chain.MaximumFrameLatency = 1;
        _free = _chain.FrameLatencyWaitableObject;
        if (!hdr) return;
        _chain.SetColorSpace1(ColorSpaceType.RgbFullG2084NoneP2020);
        try
        {
            using var output = _chain.GetContainingOutput();
            using var six = output.QueryInterfaceOrNull<IDXGIOutput6>();
            if (six is not null && six.Description1.MaxLuminance is > 100 and var most) _peak = most;
        }
        catch (SharpGen.Runtime.SharpGenException) { } // The window is on no screen just now.
    }

    private (int W, int H) Client()
    {
        GetClientRect(_window, out var r);
        return (Math.Max(8, r.R), Math.Max(8, r.B));
    }

    /// <summary>Waits until the screen has taken the last picture, so that the next one is made as late as it can be.</summary>
    public void Wait() => WaitForSingleObjectEx(_free, 100, true);

    public void Take(nint data, int width, int height, int pitch)
    {
        if (_picture is null || _pictureSize != (width, height))
        {
            _view?.Dispose();
            _picture?.Dispose();
            _picture = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8X8_UNorm, (uint)width, (uint)height, 1, 1, BindFlags.ShaderResource, ResourceUsage.Dynamic, CpuAccessFlags.Write));
            _view = _device.CreateShaderResourceView(_picture);
            _pictureSize = (width, height);
        }
        var map = _context.Map(_picture, 0, MapMode.WriteDiscard);
        for (var y = 0; y < height; y++) Buffer.MemoryCopy((byte*)data + y * pitch, (byte*)map.DataPointer + y * map.RowPitch, map.RowPitch, width * 4);
        _context.Unmap(_picture, 0);
    }

    /// <summary>Where a picture of this shape goes, in pixels.</summary>
    internal static (float X, float Y, float W, float H) Place(int width, int height, int lines, float aspect, string shape, int columns = 256)
    {
        if (shape == "square") aspect = (float)columns / lines;
        var h = Math.Min(height, width / aspect);
        // In whole steps every line is exactly as high as the next.
        if (shape == "whole" && h >= lines) h = MathF.Floor(h / lines) * lines;
        var w = h * aspect;
        return (MathF.Round((width - w) / 2), MathF.Round((height - h) / 2), MathF.Round(w), MathF.Round(h));
    }

    /// <summary>The lines a console would have sent for a picture of this height, which may be a finer one.</summary>
    internal static int LinesOf(int height) => height <= 256 ? height : height is > 400 and <= 480 ? height : height % 239 == 0 ? 239 : height % 240 == 0 ? 240 : 224;

    /// <summary>Draws the last picture and shows it at the next refresh, or some refreshes later. False when the graphics card is gone.</summary>
    public bool Show(Showing how, float aspect, double time, int refreshes)
    {
        if (_picture is null || _view is null) return true;
        var size = Client();
        if (_target is null || size != _size)
        {
            _target?.Dispose();
            _target = null;
            if (size != _size)
            {
                _context.ClearState();
                _context.Flush();
                if (_chain.ResizeBuffers(0, (uint)size.W, (uint)size.H, Format.Unknown, SwapChainFlags.FrameLatencyWaitableObject).Failure) return false;
                _size = size;
            }
            using var back = _chain.GetBuffer<ID3D11Texture2D>(0);
            _target = _device.CreateRenderTargetView(back);
        }
        if (_filter?.Of != how.Filter)
        {
            _filter?.Pass.Dispose();
            _filter = (how.Filter, how.Filter.Create(_device.NativePointer));
        }
        var lines = LinesOf(_pictureSize.H);
        var columns = _pictureSize.W < 512 ? _pictureSize.W : _pictureSize.H <= 480 ? 512 : 256;
        var (x, y, w, h) = Place(_size.W, _size.H, lines > 256 ? lines / 2 : lines, aspect > 0 ? aspect : (float)columns / lines, how.Shape, columns >= 512 ? columns / 2 : columns);
        var frame = new FilterFrame
        {
            Context = _context.NativePointer, Source = _view.NativePointer, SourceWidth = _pictureSize.W, SourceHeight = _pictureSize.H, SourceW = _pictureSize.W, SourceH = _pictureSize.H,
            Target = _target.NativePointer, TargetWidth = _size.W, TargetHeight = _size.H, X = x, Y = y, W = w, H = h, From = FrameColour.Sdr, To = _hdr ? FrameColour.Pq : FrameColour.Sdr,
            WhiteNits = how.White, PeakNits = _peak, Lines = lines, Columns = columns, Time = time, Number = _number++,
        };
        _filter!.Value.Pass.Draw(frame, how.Values);
        if (Say.Words != _hint?.Of) { _hint?.Dispose(); _hint = Say.Words is null ? null : new Hint(_device, Say.Words); }
        _hint?.Draw(_context, _target, _size.W, _size.H, Say.Strength, _hdr, how.White);
        return !_chain.Present((uint)refreshes, PresentFlags.None).Failure;
    }

    /// <summary>How often the screen under the window is drawn each second.</summary>
    public static double RefreshOf(nint window)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        var mode = new Mode { Size = (ushort)Marshal.SizeOf<Mode>() };
        return GetMonitorInfoW(MonitorFromWindow(window, 2), ref info) && EnumDisplaySettingsW(info.Name, -1, ref mode) && mode.Frequency > 1
            ? mode.Frequency % 10 == 9 || mode.Frequency == 23 ? (mode.Frequency + 1) / 1.001 : mode.Frequency : 60; // Windows says 59 for 59.94.
    }

    public void Dispose()
    {
        _hint?.Dispose();
        _filter?.Pass.Dispose();
        _target?.Dispose();
        _view?.Dispose();
        _picture?.Dispose();
        _context.ClearState();
        _context.Flush();
        CloseHandle(_free);
        _chain.Dispose();
        _context.Dispose();
        _device.Dispose();
    }

    private struct Box { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct MonitorInfo { public int Size; public Box All, Work; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Mode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        public ushort Spec, Driver, Size, Extra; public uint Fields; public int X, Y; public uint Orientation, FixedOutput; public short Color, Duplex, YResolution, TtOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form;
        public ushort LogPixels; public uint Bits, Width, Height, DisplayFlags, Frequency, IcmMethod, IcmIntent, Media, Dither, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }
    [DllImport("user32")] private static extern bool GetClientRect(nint hwnd, out Box r);
    [DllImport("user32")] private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettingsW(string name, int mode, ref Mode m);
    [DllImport("kernel32")] private static extern uint WaitForSingleObjectEx(nint handle, uint ms, bool alertable);
    [DllImport("kernel32")] private static extern bool CloseHandle(nint handle);
}
