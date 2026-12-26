using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace VibeCast.Retro;

/// <summary>A picture as it was on the screen: four bytes for each point, blue first, or ten bits for each colour in HDR, red first.</summary>
internal sealed record Still(byte[] Pixels, int Width, int Height, bool Hdr)
{
    /// <summary>The same on a screen that is wider: with black beside it, as the page of a game has there.</summary>
    public Still Wide(float aspect)
    {
        var wide = (int)MathF.Round(Height * aspect);
        if (wide <= Width + 2) return this;
        var all = new byte[wide * Height * 4];
        for (var y = 0; y < Height; y++) Pixels.AsSpan(y * Width * 4, Width * 4).CopyTo(all.AsSpan((y * wide + (wide - Width) / 2) * 4));
        return new(all, wide, Height, Hdr);
    }
}

/// <summary>How a picture of a game is put on the screen.</summary>
internal sealed record Showing(VideoFilter Filter, IReadOnlyDictionary<string, double> Values, string Shape, int White)
{
    /// <summary>Its black edges are left out. See <see cref="Retro.Edges"/>.</summary>
    public bool NoEdges { get; init; }
}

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
    private int _lines;
    private (float Left, float Top, float Right, float Bottom) _edges;
    /// <summary>Those that were used, for making one takes longer than a picture lasts.</summary>
    private readonly Dictionary<VideoFilter, IFilterPass> _filters = [];
    private long _number;

    public (int W, int H) Size => _size;
    /// <summary>Words over the picture, and how strong they are, from 0 to 1.</summary>
    public (Words? Words, float Strength) Say { get; set; }
    private Hint? _hint;
    /// <summary>The people beside a shared game, and what each player holds.</summary>
    public (Far.SideView? View, Far.Held[]? Held) Sides { get; set; }
    private Hint? _sides;
    /// <summary>The game goes over to somebody else's PC.</summary>
    public Far.Passing? Passing { get; set; }
    private Far.PassingPainter? _passing;
    private AvatarPainter? _painter;
    private Room.ShowpiecePainter? _gears;
    private Far.GearPose? _gear;
    private readonly Far.Cord _cord = new();
    private Far.CordPainter? _cords;
    /// <summary>The graphics card can't draw the characters, so icons take their place.</summary>
    internal static bool Faceless { get; private set; }
    public ID3D11Device Device => _device;
    public ID3D11DeviceContext Context => _context;
    public ID3D11RenderTargetView? Target => _target;
    private Room.Sheet? _tube;
    public bool HasPicture => _view is not null;
    public bool Hdr => _hdr;

    /// <param name="room">For the game room: one more picture may wait there, which hides small delays. See <see cref="Ahead"/>.</param>
    public Stage(nint window, bool hdr, bool room = false)
    {
        (_window, _hdr) = (window, hdr);
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0], out _device!, out _context!).CheckError();
        using var dxgi = _device.QueryInterface<IDXGIDevice1>();
        using var adapter = dxgi.GetAdapter();
        using var factory = adapter.GetParent<IDXGIFactory2>();
        _size = Client();
        var d = new SwapChainDescription1
        {
            Width = (uint)_size.W, Height = (uint)_size.H, Format = hdr ? Format.R10G10B10A2_UNorm : Format.B8G8R8A8_UNorm, BufferCount = room ? 3u : 2u, BufferUsage = Usage.RenderTargetOutput, SampleDescription = new(1, 0),
            SwapEffect = SwapEffect.FlipDiscard, Scaling = Scaling.Stretch, AlphaMode = AlphaMode.Ignore, Flags = SwapChainFlags.FrameLatencyWaitableObject,
        };
        using var chain = factory.CreateSwapChainForHwnd(_device, window, d);
        factory.MakeWindowAssociation(window, WindowAssociationFlags.IgnoreAll);
        _chain = chain.QueryInterface<IDXGISwapChain3>();
        _chain.MaximumFrameLatency = (uint)(_ahead = room ? 2 : 1);
        _free = _chain.FrameLatencyWaitableObject;
        _turns = new(ms => WaitForSingleObjectEx(_free, ms, false) == 0);
        _done = Done.On(_device, _context);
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

    private int _ahead;
    /// <summary>How many pictures may wait for the screen. For a game it is 1, so that it answers at once.</summary>
    public int Ahead
    {
        set
        {
            if (_ahead == value) return;
            _chain.MaximumFrameLatency = (uint)value;
            _turns.Drop(_ahead - value); // The place that is gone has to be used up.
            _ahead = value;
        }
    }

    /// <summary>Makes a filter ready, so that it can start in the middle of a movement.</summary>
    public unsafe void Warm(Showing how)
    {
        if (_view is null)
        {
            var black = new byte[256 * 224 * 4];
            fixed (byte* p = black) Take((nint)p, 256, 224, 256 * 4);
        }
        Tube(how, 4f / 3, 0, true);
    }

    private (int W, int H) Client()
    {
        GetClientRect(_window, out var r);
        return (Math.Max(8, r.R), Math.Max(8, r.B));
    }

    /// <summary>How much memory of the graphics card is left for more, as Windows gives it out among all programs. Null when it does not say.</summary>
    public long? Spare
    {
        get
        {
            using var dxgi = _device.QueryInterface<IDXGIDevice1>();
            using var adapter = dxgi.GetAdapter();
            using var three = adapter.QueryInterfaceOrNull<IDXGIAdapter3>();
            if (three is null) return null;
            var m = three.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local);
            return m.Budget == 0 ? null : (long)m.Budget - (long)m.CurrentUsage;
        }
    }

    /// <summary>
    /// Waits until the screen has taken the last picture, so that the next one is made as late as it can be. Whoever does not is made to wait
    /// when the picture is shown: see <see cref="Retro.Turns"/>.
    /// </summary>
    public void Wait() => _turns.Take();
    private readonly Turns _turns;
    /// <summary>How often pictures stood in line for the screen, and the line had to be ended.</summary>
    public int Lines => _turns.Ended;

    /// <summary>The driver gives back what it only kept for the next time. By whoever draws, between two pictures.</summary>
    public void Rest()
    {
        _context.ClearState();
        _context.Flush();
        using var dxgi = _device.QueryInterfaceOrNull<IDXGIDevice3>();
        dxgi?.Trim();
    }

    /// <param name="lines">How many the console sent, when that is known. A finer picture does not tell.</param>
    /// <param name="edges">How much of each side is black, as a part of the picture.</param>
    public void Take(nint data, int width, int height, int pitch, int lines = 0, (float, float, float, float) edges = default)
    {
        (_lines, _edges) = (lines, edges);
        if (_borrowed) (_view, _borrowed, _pictureSize) = (null, false, default);
        if (_picture is null || _pictureSize != (width, height) || _copied)
        {
            _view?.Dispose();
            _picture?.Dispose();
            _copied = false;
            _picture = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8X8_UNorm, (uint)width, (uint)height, 1, 1, BindFlags.ShaderResource, ResourceUsage.Dynamic, CpuAccessFlags.Write));
            _view = _device.CreateShaderResourceView(_picture);
            _pictureSize = (width, height);
        }
        var map = _context.Map(_picture, 0, MapMode.WriteDiscard);
        for (var y = 0; y < height; y++) Buffer.MemoryCopy((byte*)data + y * pitch, (byte*)map.DataPointer + y * map.RowPitch, map.RowPitch, width * 4);
        _context.Unmap(_picture, 0);
    }

    private bool _copied; // The picture is one that this graphics card copies, and not one from memory.
    private ID3D11Texture2D? _shared;
    private IDXGIKeyedMutex? _turn;
    private (nint Place, int W, int H) _sharedIs;
    /// <summary>A picture that the program of an emulator left on the graphics card. False when it can't be had there.</summary>
    public bool Take(nint place, int width, int height, int lines, (float, float, float, float) edges)
    {
        try
        {
            if (_shared is null || _sharedIs != (place, width, height))
            {
                _turn?.Dispose();
                _shared?.Dispose();
                (_shared, _turn) = (null, null);
                _shared = _device.OpenSharedResource<ID3D11Texture2D>(place);
                _turn = _shared.QueryInterface<IDXGIKeyedMutex>();
                _sharedIs = (place, width, height);
            }
            if (_borrowed) (_view, _borrowed, _pictureSize) = (null, false, default);
            if (_picture is null || _pictureSize != (width, height) || !_copied || _picture.Description.Format != _shared.Description.Format)
            {
                _view?.Dispose();
                _picture?.Dispose();
                (_view, _picture, _pictureSize) = (null, null, default);
                _picture = _device.CreateTexture2D(new Texture2DDescription(_shared.Description.Format, (uint)width, (uint)height, 1, 1, BindFlags.ShaderResource));
                _view = _device.CreateShaderResourceView(_picture);
                (_pictureSize, _copied) = ((width, height), true);
            }
            _turn!.AcquireSync(0, 100);
            _context.CopyResource(_picture, _shared);
            _turn.ReleaseSync(0);
        }
        catch (SharpGen.Runtime.SharpGenException) { return false; }
        (_lines, _edges) = (lines, edges);
        return true;
    }

    private bool _borrowed;
    /// <summary>A picture that the graphics card made itself, in place of one of a game. It belongs to whoever gave it, and has to be there until another one comes.</summary>
    public void Take(ID3D11ShaderResourceView picture, int width, int height)
    {
        if (!_borrowed) { _view?.Dispose(); _picture?.Dispose(); _picture = null; }
        (_view, _borrowed, _pictureSize, _lines, _edges) = (picture, true, (width, height), 0, default);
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

    /// <summary>The lines a console would have sent for a picture of this height, which may be a finer one. 288 and 576 are those of Europe.</summary>
    internal static int LinesOf(int height) => height <= 288 ? height : height is > 400 and <= 480 or 576 ? height : height % 239 == 0 ? 239 : height % 240 == 0 ? 240 : 224;

    /// <summary>Draws the last picture and shows it at the next refresh, or some refreshes later. False when the graphics card is gone.</summary>
    public bool Show(Showing how, float aspect, double time, int refreshes)
    {
        if (_view is null) return true;
        if (!Fit()) return false;
        var (x, y, w, h) = Where(how, aspect);
        var people = Sides.View is { } who && Draw(who, Sides.Held); // First, for they leave nothing set.
        _gear = people ? Stand(Sides.View!) : null;
        var back = Over(how, aspect, time);
        if (back == 0) Filter(how, time, _target!, _size.W, _size.H, (x, y, w, h), _hdr ? FrameColour.Pq : FrameColour.Sdr);
        if (Say.Words != _hint?.Of) { _hint?.Dispose(); _hint = Say.Words is null ? null : new Hint(_device, Say.Words); }
        _hint?.Draw(_context, _target!, _size.W, _size.H, Say.Strength * (1 - back), _hdr, how.White);
        if (Sides.View?.Sheet != _sides?.Of) { _sides?.Dispose(); _sides = Sides.View is { } v ? new Hint(_device, v.Sheet) : null; }
        if (_sides is not null) Beside(Sides.View!, how.White, people, back);
        _done?.Mark();
        if (Wanted is { } wanted) { Wanted = null; wanted.TrySetResult(Copy()); }
        return Present(refreshes);
    }

    /// <summary>Somebody wants the next picture as it is on the screen, with all that is over it and beside it.</summary>
    public TaskCompletionSource<Still?>? Wanted { get; set; }
    private Still? Copy()
    {
        try
        {
            using var from = _target!.Resource.QueryInterface<ID3D11Texture2D>();
            var d = from.Description;
            using var read = _device.CreateTexture2D(new Texture2DDescription(d.Format, d.Width, d.Height, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
            _context.CopyResource(read, from);
            var map = _context.Map(read, 0, MapMode.Read);
            try
            {
                var all = GC.AllocateUninitializedArray<byte>((int)(d.Width * d.Height * 4));
                for (var y = 0; y < d.Height; y++) new ReadOnlySpan<byte>((byte*)map.DataPointer + y * map.RowPitch, (int)d.Width * 4).CopyTo(all.AsSpan(y * (int)d.Width * 4));
                return new(all, (int)d.Width, (int)d.Height, _hdr);
            }
            finally { _context.Unmap(read, 0); }
        }
        catch (SharpGen.Runtime.SharpGenException) { return null; }
    }

    private readonly Done? _done;
    /// <summary>How long the graphics card went on with the last picture after the processor was through with it, in seconds. Null when there is nothing new.</summary>
    public double? Carded() => _done?.Took();

    /// <summary>Draws how the game goes over to somebody else, and how far back its picture is meanwhile. 0 when it is as always.</summary>
    private float Over(Showing how, float aspect, double time)
    {
        var now = Far.Entrance.Now;
        if (Passing is not { } passing || passing.Over(now) || Faceless) { _passing?.Dispose(); _passing = null; return 0; }
        try
        {
            if (_passing?.Of != passing) { _passing?.Dispose(); _passing = null; _passing = new(_device, _context, passing); }
            var back = passing.Out(now);
            if (back <= 0) return 0;
            _passing.Prepare(_size.W, _size.H, Where(how, aspect).X);
            if (Tube(how, aspect, time, true) is not { } game) return 0;
            _passing.Draw(_context, _target!, _size.W, _size.H, game, _hdr, how.White);
            return Math.Max(back, 0.0001f);
        }
        catch (Exception e) when (e is COMException or DllNotFoundException or EntryPointNotFoundException or InvalidOperationException) { Passing = null; return 0; }
    }

    private readonly List<AvatarShot> _shots = [];
    private int _wide, _high;

    /// <summary>The characters of the people, one beside the other in a picture of their own. They press what is pressed.</summary>
    private bool Draw(Far.SideView view, Far.Held[]? held)
    {
        if (Faceless) return false;
        _shots.Clear();
        (_wide, _high) = (0, 0);
        foreach (var p in view.Panels)
        {
            if (p.Who is null) continue;
            if (p.Player >= 0)
            {
                var now = held is not null && p.Player < held.Length ? held[p.Player] : default;
                lock (p.Who) p.Who.Press(now.Buttons, now.X, now.Y, now.OtherX, now.OtherY);
            }
            _shots.Add(new(p.Who, _wide, 0, p.At.W, p.At.H, p.Player < 0 ? AvatarFrame.Whole : AvatarFrame.Bust, p.Right ? 0.3f : -0.3f, 0.35f));
            _wide += p.At.W;
            _high = Math.Max(_high, p.At.H);
        }
        if (_shots.Count == 0) return false;
        try
        {
            _painter ??= new(_device.NativePointer, _context.NativePointer);
            _painter.Draw(_shots, _wide, _high, System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency);
            return true;
        }
        catch (Exception e) when (e is COMException or DllNotFoundException or EntryPointNotFoundException) { Faceless = true; return false; }
    }

    /// <summary>The console beside whoever runs the game, in a picture of its own. Null when there is none.</summary>
    private Far.GearPose? Stand(Far.SideView view)
    {
        if (view.Gear is not { } gear || _noGear) return null;
        var (now, begun) = (Far.Entrance.Now, gear.Since);
        // It comes only when it is its turn, after whoever it stands beside.
        if (now < begun && gear.From is null) return null;
        try
        {
            _gears ??= new(_device, _context);
            var pose = gear.Now(now);
            return _gears.Draw(pose, now) ? pose : null;
        }
        // The game goes on without it.
        catch (Exception e) when (e is COMException or SharpGen.Runtime.SharpGenException or DllNotFoundException or EntryPointNotFoundException or InvalidOperationException) { _noGear = true; return null; }
    }
    private bool _noGear;

    /// <summary>In the lower corners: in the black beside the picture, or over its edges when there is none.</summary>
    private void Beside(Far.SideView view, float white, bool people, float back)
    {
        var (at, now, shot, pad, sinks) = (0, Far.Entrance.Now, 0, (Far.Tip?)null, 0f);
        _sides!.Begin(_context, _target!);
        foreach (var p in view.Panels)
        {
            var (x, y) = (p.Right ? _size.W - p.X - p.From.W : p.X, _size.H - p.Up - p.From.H);
            // What is below the place is cut off, for somebody else may sit there.
            var low = Math.Max(p.Moves?.Below(now) ?? 0, Math.Min(1, back * 1.6)); // The large ones take their place while a game goes over.
            var below = (int)Math.Round((low <= 0 ? low : Math.Max(0, low - Far.Entrance.Slump) / (1 - Far.Entrance.Slump)) * p.From.H);
            var slump = Math.Max(0, (int)Math.Round(low * p.From.H) - below);
            y += below;
            if (p.Who is not null)
            {
                if (people) _sides.Put(_context, _painter!.Picture, _wide, _high, x + p.At.X, y + p.At.Y + slump, new(at, 0, p.At.W, Math.Min(p.At.H, p.From.H - below - p.At.Y) - slump), _hdr, white);
                // The cable goes along with the hands. Those who only look on have none in them.
                if (people && p.Person == _cord.Owner && p.Player >= 0 && AvatarPainter.Cord(_shots[shot]) is var (end, way)) pad = new(end + new System.Numerics.Vector2(x + p.At.X - at, y + p.At.Y + slump), way);
                if (p.Person == _cord.Owner) sinks = (float)Math.Max(0, low - Far.Entrance.Slump);
                at += p.At.W;
                shot++;
            }
            _sides.Put(_context, x, y, p.From with { H = p.From.H - Math.Max(0, below) }, 1, _hdr, white);
        }
        if (_gear is { } gear && back < 0.6f)
        {
            // It goes down with its owner, but not while it is in the air.
            var low = Math.Max(gear.Lands ? view.With?.Below(now) ?? 0 : 0, back * 1.6);
            var below = (float)Math.Max(low, 0) * 3 * gear.Size;
            _gears!.Put(_sides, gear, _size.H, below, _hdr, white);
            _sides.End(_context);
            Plug(view.Gear!, gear, pad, below, 1 - 4 * sinks, white, now);
            return;
        }
        _sides.End(_context);
    }

    /// <summary>The cable from the console to the controller of its owner.</summary>
    private void Plug(Far.Gear gear, Far.GearPose pose, Far.Tip? pad, float below, float solid, float white, double now)
    {
        _cord.Step(now, gear.Owner, gear.Stands(now), pose.Lands, pad);
        if (_cord.Reach <= 0 || Room.ShowpiecePainter.Port(pose, _size.H, below) is not { } port) return;
        var line = _cord.Line(port, _size.H - pose.Up + below, pose.Size / (float)Far.Crowd.GearWide);
        if (line.Length > 0) (_cords ??= new(_device)).Draw(_context, _target!, line, solid, _hdr, white);
    }

    public bool Present(int refreshes)
    {
        _turns.Take();
        if (_chain.Present((uint)refreshes, PresentFlags.None).Failure) return false;
        _turns.Used();
        if (Asked != 0) (_asked[_chain.LastPresentCount % 16], Asked) = ((_chain.LastPresentCount, Asked), 0);
        return true;
    }

    /// <summary>When the controllers were read for the picture that comes next, as a <see cref="System.Diagnostics.Stopwatch"/> counts.</summary>
    public long Asked { get; set; }
    private readonly (uint Number, long At)[] _asked = new (uint, long)[16];
    private (uint Number, long At) _told;

    /// <summary>
    /// How long it took from the controllers to the refresh that showed what they did, in seconds, for one of the last pictures, and how long after the
    /// picture before it that was, when this is known. Null when there is nothing new.
    /// </summary>
    public (double Took, double? After)? Answered()
    {
        if (_chain.GetFrameStatistics(out var s).Failure || s.PresentCount == _told.Number) return null;
        double Seconds(long from) => (s.SyncQPCTime - from) / (double)System.Diagnostics.Stopwatch.Frequency;
        double? after = s.PresentCount == _told.Number + 1 && _told.At != 0 ? Seconds(_told.At) : null;
        _told = (s.PresentCount, s.SyncQPCTime);
        var (number, at) = _asked[s.PresentCount % 16];
        return number == s.PresentCount && at != 0 && s.SyncQPCTime > at ? (Seconds(at), after) : null;
    }

    /// <summary>For a game that shows a picture every so many seconds: ends the line when pictures have to stand in one although only one may wait.</summary>
    public void Hurry(double took, double period) { if (_ahead == 1) _turns.Watch(took, period); }

    /// <summary>
    /// The last picture through the filter as light, where 1 is 80 nits, exactly as large as it is on the screen: for the glass of a television
    /// that comes nearer until it is the screen. With where it goes there.
    /// </summary>
    public (ID3D11ShaderResourceView View, float X, float Y, float W, float H)? Tube(Showing how, float aspect, double time, bool draw)
    {
        if (_view is null || !Fit()) return null;
        var (x, y, w, h) = Where(how, aspect);
        var fresh = _tube is null || (_tube.Width, _tube.Height) != ((int)w, (int)h);
        if (fresh)
        {
            _tube?.Dispose();
            _tube = new(_device, Math.Max(1, (int)w), Math.Max(1, (int)h), Format.R16G16B16A16_Float, mips: true);
        }
        if (draw || fresh)
        {
            Filter(_hdr ? how : how with { White = 80 }, time, _tube!.Target, _tube.Width, _tube.Height, (0, 0, w, h), FrameColour.Linear);
            _context.ClearState();
            _context.GenerateMips(_tube.View!);
        }
        return (_tube!.View!, x, y, w, h);
    }

    /// <summary>Makes the pictures of the chain as large as the window. False when the graphics card is gone.</summary>
    public bool Fit()
    {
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
        return true;
    }

    private (int Lines, int Columns) Grid() => GridOf(_pictureSize.W, _pictureSize.H, _lines);
    internal static (int Lines, int Columns) GridOf(int width, int height, int known = 0)
    {
        if (known > 0 && known != height) return (known, Math.Max(1, (int)MathF.Round((float)width * known / height)));
        var lines = LinesOf(height);
        return (lines, width < 512 ? width : height <= 480 ? 512 : width * lines / height);
    }

    private (int Left, int Top, int Right, int Bottom) Cut(Showing how, int lines, int columns) => how.NoEdges ? Edges.Whole(_edges, lines, columns) : default;

    private (float X, float Y, float W, float H) Where(Showing how, float aspect)
    {
        var (lines, columns) = Grid();
        if (aspect <= 0) aspect = (float)columns / lines;
        // Without its edges the picture has another shape, and what is in it keeps its own.
        var (left, top, right, bottom) = Cut(how, lines, columns);
        var (high, wide) = (lines - top - bottom, columns - left - right);
        aspect *= (float)wide / columns * lines / high;
        return Place(_size.W, _size.H, lines > 288 ? high / 2 : high, aspect, how.Shape, columns >= 512 ? wide / 2 : wide);
    }

    private void Filter(Showing how, double time, ID3D11RenderTargetView target, int width, int height, (float X, float Y, float W, float H) at, FrameColour to)
    {
        if (!_filters.TryGetValue(how.Filter, out var filter))
        {
            // Somebody tries them all.
            if (_filters.Count > 3) { foreach (var f in _filters.Values) f.Dispose(); _filters.Clear(); }
            filter = _filters[how.Filter] = how.Filter.Create(_device.NativePointer);
        }
        var (lines, columns) = Grid();
        var (left, top, right, bottom) = Cut(how, lines, columns);
        var (cw, ch) = ((float)_pictureSize.W / columns, (float)_pictureSize.H / lines);
        var frame = new FilterFrame
        {
            Context = _context.NativePointer, Source = _view!.NativePointer, SourceWidth = _pictureSize.W, SourceHeight = _pictureSize.H, SourceX = left * cw, SourceY = top * ch, SourceW = _pictureSize.W - (left + right) * cw, SourceH = _pictureSize.H - (top + bottom) * ch,
            Target = target.NativePointer, TargetWidth = width, TargetHeight = height, X = at.X, Y = at.Y, W = at.W, H = at.H, From = FrameColour.Sdr, To = to,
            WhiteNits = how.White, PeakNits = _hdr ? _peak : to == FrameColour.Linear ? how.White : _peak, Lines = lines - top - bottom, Columns = columns - left - right, Time = time, Number = _number++,
        };
        filter.Draw(frame, how.Values);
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
        _done?.Dispose();
        _hint?.Dispose();
        _sides?.Dispose();
        _passing?.Dispose();
        _turn?.Dispose();
        _shared?.Dispose();
        _painter?.Dispose();
        _gears?.Dispose();
        _cords?.Dispose();
        _tube?.Dispose();
        foreach (var f in _filters.Values) f.Dispose();
        _target?.Dispose();
        if (!_borrowed) _view?.Dispose();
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
