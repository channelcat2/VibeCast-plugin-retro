using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace VibeCast.Retro.Room;

/// <summary>One thing in the room: which shape, where, and what is on it.</summary>
internal struct Thing(int shape, Matrix4x4 at)
{
    public int Shape = shape;
    public Matrix4x4 At = at;
    public Vector3 Tint = new(0.5f);
    /// <summary>The colour of the plastic of a cartridge as 0xRRGGBB and one more, or 0 for that of its material.</summary>
    public float Dye;
    /// <summary>The places of its cover and its spine in the arrays of pictures, or -1, and how far each has come in.</summary>
    public int Cover = -1, Spine = -1;
    public float CoverIn, SpineIn;
    /// <summary>The place of its smaller cover, which is there for many more games.</summary>
    public int Front = -1;
    public float FrontIn;
    /// <summary>Of a label: the one that was there before, while the new one comes in.</summary>
    public int Was = -1;
    /// <summary>From one strip of light to the next in the shelf it stands in, and how much of that light it gets.</summary>
    public float Pitch, Lit;
    /// <summary>How bright its small lamp is, and its bulb.</summary>
    public float Led, Bulb;
    /// <summary>Its glass shows the picture.</summary>
    public bool Screen;
    /// <summary>The grain of its wood runs upwards.</summary>
    public bool Upright;
    public bool NoShadow;
    /// <summary>How far the pattern of its wood has slid along, see <see cref="World.Slid"/>.</summary>
    public float Slide;
    /// <summary>How much of it is there, while one room is changed for another.</summary>
    public float Seen = 1;
    /// <summary>It is chosen, and a lamp shines on it.</summary>
    public float Picked;
    /// <summary>
    /// For what is held in the hand: how far the pictures on it have come in, and what it is. A box: front, back and spine, and 1 for cardboard or 2 for
    /// a case. A leaf of a manual: its front, its back, how far it is open, and 3.
    /// </summary>
    public Vector4 Held;
    /// <summary>
    /// The places of the pictures on the two sides of a leaf, the angle at which it leaves the back of the manual, and how much it is bent up to its edge.
    /// Of a box: 1 for one of cardboard, which has its spine on both sides.
    /// </summary>
    public Vector4 Leaf;
}

internal struct Mote { public Vector3 At; public float Size; public Vector3 Colour; public float Strength; /* One of those in Floating, how far it is turned, and how long it is against its width. */ public float Shape, Turn, Along, _; }

internal enum PanelKind
{
    Picture,
    /// <summary>Dark from below.</summary>
    Veil,
    /// <summary>The room out of focus and dark, clear at the lower edge.</summary>
    Frost,
    /// <summary>A pane with round corners and light around it. The colour is in <see cref="Panel.Tint"/>, and how strongly it is lit.</summary>
    Glass,
}

/// <summary>Something drawn flat over the picture: words, a dark veil, or a pane of light.</summary>
internal readonly record struct Panel(ID3D11ShaderResourceView? Picture, Vector4 Where, float Seen)
{
    public PanelKind Kind { get; init; } = PanelKind.Picture;
    /// <summary>The part of the picture: left, top, right, bottom.</summary>
    public Vector4 From { get; init; } = new(0, 0, 1, 1);
    public Vector4 Tint { get; init; } = Vector4.One;
    /// <summary>How much it fades out at the left and the right edge of the screen.</summary>
    public float Left { get; init; }
    public float Right { get; init; }
    /// <summary>How round the corners of a pane are, on a screen that is 1080 high.</summary>
    public float Round { get; init; }
}

internal struct Eye
{
    public Vector3 At, To;
    /// <summary>Half the height of what is seen at a distance of 1.</summary>
    public float Lens;
    public float Lean;
}

/// <summary>The screen in the room that shows the game: its middle, half its width and height, where it looks, and its glass.</summary>
internal struct Glass
{
    public Vector3 At, X, Y, Z;
    public float Bulge;
    /// <summary>0 when it is off. The picture can be squeezed to a line, and light added to it.</summary>
    public float Bright, Wide, High, Flash, Snow;
    /// <summary>How far the signal is from being caught, from 0 to 1: then the picture rolls and its lines are torn.</summary>
    public float Stray;
}

[StructLayout(LayoutKind.Sequential)]
internal struct FrameValues
{
    public Matrix4x4 View, ViewProj, LightProj;
    public Vector4 Eye, RayX, RayY, RayZ, Sun, SunColour, Lamp, LampColour, ScreenAt, ScreenX, ScreenY, ScreenZ, Picture, Glass, Size, Output, Way;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RoomValues
{
    public Vector4 VolMin, VolInv, BoxMin, BoxMax, BoxAt, WinAt, WinX, WinY, WinZ, Cone, WallA, WallA2, WallB, WallB2, FloorA, FloorA2, FloorB, FloorB2, RugA, RugA2, RugB, RugB2, Track, Mix, Wave, WaveColour, Moving, MovingColour, Strip, Air, Fog, Shelf;
}

/// <summary>Which room it is, or how far it has changed from one to the other.</summary>
/// <param name="End">Where the bookcase ends: the room is as long as it has to be.</param>
/// <param name="Crossing">The one goes over into the other behind a wave of light.</param>
/// <param name="Curl">How the bookcase is bent, see <see cref="Rack.Curl"/>, and before which x whoever looks stands.</param>
internal readonly record struct Look(Era From, Era To, float Mix, float End, Live Lights, bool Crossing = false, float Curl = 0, float Hub = 0);

[StructLayout(LayoutKind.Sequential)]
internal struct ObjectValues { public Vector4 X, Y, Z, Tint, Slots, More, Front, Extra, Held, Leaf; }

/// <summary>A texture that one step draws and the next one reads.</summary>
internal sealed class Sheet : IDisposable
{
    public readonly int Width, Height;
    public readonly ID3D11Texture2D Texture;
    public readonly ID3D11RenderTargetView Target;
    public readonly ID3D11ShaderResourceView? View;

    public Sheet(ID3D11Device device, int width, int height, Format format, int samples = 1, bool mips = false)
    {
        (Width, Height) = (width, height);
        Texture = device.CreateTexture2D(new Texture2DDescription(format, (uint)width, (uint)height, 1, mips ? 0u : 1u, BindFlags.RenderTarget | (samples > 1 ? 0 : BindFlags.ShaderResource),
            sampleCount: (uint)samples, miscFlags: mips ? ResourceOptionFlags.GenerateMips : ResourceOptionFlags.None));
        Target = device.CreateRenderTargetView(Texture);
        if (samples == 1) View = device.CreateShaderResourceView(Texture);
    }

    public void Dispose() { View?.Dispose(); Target.Dispose(); Texture.Dispose(); }
}

/// <summary>Several large pictures of the same size, for looking at them from near by. They come in strips, so that none of them makes a movement stumble.</summary>
internal sealed unsafe class Large : IDisposable
{
    public readonly int Width, Height, Count;
    public readonly ID3D11ShaderResourceView View;
    private readonly ID3D11Texture2D _texture;
    private readonly ID3D11ShaderResourceView[] _each;
    private readonly ID3D11DeviceContext _context;
    private readonly uint _sizes;

    public Large(ID3D11Device device, ID3D11DeviceContext context, int width, int height, int count)
    {
        (Width, Height, Count, _context) = (width, height, count, context);
        _texture = device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm_SRgb, (uint)width, (uint)height, (uint)count, 0, BindFlags.ShaderResource | BindFlags.RenderTarget, miscFlags: ResourceOptionFlags.GenerateMips));
        _sizes = _texture.Description.MipLevels;
        View = device.CreateShaderResourceView(_texture);
        _each = [.. Enumerable.Range(0, count).Select(i => device.CreateShaderResourceView(_texture, new ShaderResourceViewDescription(_texture, ShaderResourceViewDimension.Texture2DArray, Format.B8G8R8A8_UNorm_SRgb, 0, _sizes, (uint)i, 1)))];
    }

    /// <summary>Some lines of a picture. After the last ones its smaller sizes are made.</summary>
    public void Give(int which, byte[] pixels, int from, int to)
    {
        fixed (byte* p = pixels) _context.UpdateSubresource(_texture, (uint)which * _sizes, new Vortice.Mathematics.Box(0, from, 0, Width, to, 1), (nint)(p + from * Width * 4), (uint)Width * 4, 0);
        if (to >= Height) _context.GenerateMips(_each[which]);
    }

    public void Dispose() { foreach (var e in _each) e.Dispose(); View.Dispose(); _texture.Dispose(); }
}

/// <summary>Draws the room. Belongs to the thread that has the graphics device.</summary>
/// <summary>Where finished pictures go: into one of the places there are for their kind, with all their smaller sizes.</summary>
internal interface IPlaces
{
    void Cover(int slot, byte[][] sizes);
    void Front(int slot, byte[][] sizes);
    void Spine(int slot, byte[][] sizes);
}

internal sealed unsafe class Renderer : IPlaces, IDisposable
{
    public const int CoverSize = 512, CoverSlots = 24, FrontSlots = 512, LabelSlots = 112, SpineW = 128, SpineH = 512, SpineSlots = 320, WritingSize = 4096;
    /// <summary>How many places there are for pictures of each kind. The labels come after the fronts.</summary>
    /// <param name="one">Only one game is there.</param>
    public static (int Fronts, int Covers, int Spines, int Labels) Places(bool one) => one ? (2, 2, 3, 3) : (FrontSlots, CoverSlots, SpineSlots, LabelSlots);
    private const int CastSize = 1536, MostThings = 4096;
    private static readonly ConcurrentDictionary<string, byte[]> Code = [];

    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly ID3D11VertexShader _place, _castPlace, _whole, _motePlace, _panelPlace;
    private readonly Dictionary<string, ID3D11PixelShader> _pixel = [];
    private readonly ID3D11InputLayout _layout;
    private readonly ID3D11Buffer _frame, _draw, _finishes, _panel, _things, _motes, _rooms;
    private readonly ID3D11ShaderResourceView _thingsView, _motesView;
    private readonly ID3D11SamplerState _smooth, _fine, _border, _repeat;
    private readonly ID3D11ShaderResourceView _grains;
    private readonly ID3D11RasterizerState _solid, _cast, _flat, _open;
    private readonly ID3D11DepthStencilState _deep, _see, _no;
    private readonly ID3D11BlendState _over, _add, _panelOver, _ownOver;
    private readonly ID3D11Texture2D _covers, _spines, _fronts;
    private ID3D11Texture2D? _castDepth;
    private ID3D11DepthStencilView? _castDepthView;
    private readonly ID3D11ShaderResourceView _coversView, _spinesView, _frontsView;
    private readonly Mirror[] _mirrors;
    private readonly ID3D11DepthStencilView _mirrorDepth;
    private readonly ID3D11ShaderResourceView _bright;
    private Sheet? _shadow, _shadowWay;
    private ID3D11ShaderResourceView? _writing;
    private ID3D11Buffer? _points, _corners;
    private int _triangles;
    private readonly List<(string? Own, (int First, int Count)[] Parts)> _shapes = []; // See Part.
    private readonly Figures _figures;
    /// <summary>The characters that are in the room in the next picture.</summary>
    public IReadOnlyList<Shown> People { private get; set; } = [];

    private (int W, int H) _size;
    private Sheet? _scene, _flatScene, _near, _dark, _darkWay;
    private ID3D11Texture2D? _depth, _nearDepth;
    private ID3D11DepthStencilView? _depthView, _nearDepthView;
    private readonly List<Sheet> _shine = [], _frost = [];
    private readonly ObjectValues[] _values = new ObjectValues[MostThings];
    private FrameValues _f;
    private long _number;

    // How long the graphics card takes, to draw fewer points when it can't keep up.
    private readonly (ID3D11Query Frame, ID3D11Query From, ID3D11Query To, ID3D11Query Again, ID3D11Query End, bool Asked)[] _clocks = new (ID3D11Query, ID3D11Query, ID3D11Query, ID3D11Query, ID3D11Query, bool)[4];
    private int _clock;
    /// <summary>Milliseconds of the graphics card for one picture, some pictures ago, without its wait for the screen.</summary>
    public double Took { get; private set; }
    /// <summary>How long it waited for the screen, or for another program, before the last step.</summary>
    public double Waited { get; private set; }

    /// <param name="one">Only for one game that is held in the hand, so that it takes little of the graphics card.</param>
    public Renderer(ID3D11Device device, ID3D11DeviceContext context, bool one = false)
    {
        var places = Places(one);
        (_device, _context) = (device, context);
        var code = Bytes("Place");
        _place = device.CreateVertexShader(code);
        _castPlace = device.CreateVertexShader(Bytes("CastPlace"));
        _whole = device.CreateVertexShader(Bytes("Whole"));
        _motePlace = device.CreateVertexShader(Bytes("MotePlace"));
        _panelPlace = device.CreateVertexShader(Bytes("PanelPlace"));
        foreach (var n in new[] { "Cast", "CastBlur", "Near", "Dark", "DarkBlur", "Solid", "MoteLight", "Down", "Up", "Final", "PanelShow" }.Concat(Era.All.Select(e => e.Own).OfType<string>()).Distinct()) _pixel[n] = device.CreatePixelShader(Bytes(n));
        _layout = device.CreateInputLayout([
            new InputElementDescription("POSITION", 0, Format.R32G32B32_Float, 0, 0), new InputElementDescription("NORMAL", 0, Format.R32G32B32_Float, 12, 0),
            new InputElementDescription("TEXCOORD", 0, Format.R32G32_Float, 24, 0), new InputElementDescription("TEXCOORD", 1, Format.R32_Float, 32, 0)], code);
        ID3D11Buffer Constants(int size) => device.CreateBuffer(new BufferDescription((uint)(size + 15 & ~15), BindFlags.ConstantBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write));
        (_frame, _draw, _finishes, _panel) = (Constants(sizeof(FrameValues)), Constants(16), Constants(Matters.Room * 2 * 16), Constants(80));
        _rooms = Constants(sizeof(RoomValues));
        _figures = new(device, context);
        _things = device.CreateBuffer(new BufferDescription((uint)(MostThings * sizeof(ObjectValues)), BindFlags.ShaderResource, ResourceUsage.Dynamic, CpuAccessFlags.Write, ResourceOptionFlags.BufferStructured, (uint)sizeof(ObjectValues)));
        _thingsView = device.CreateShaderResourceView(_things);
        _motes = device.CreateBuffer(new BufferDescription((uint)(Floating.Most * sizeof(Mote)), BindFlags.ShaderResource, ResourceUsage.Dynamic, CpuAccessFlags.Write, ResourceOptionFlags.BufferStructured, (uint)sizeof(Mote)));
        _motesView = device.CreateShaderResourceView(_motes);
        _smooth = device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp));
        _fine = device.CreateSamplerState(new SamplerDescription(Filter.Anisotropic, TextureAddressMode.Clamp, 0, 8));
        _repeat = device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Wrap));
        var grain = new ushort[64 * 64 * 64];
        new Random(5).NextBytes(MemoryMarshal.AsBytes(grain.AsSpan()));
        fixed (ushort* g = grain)
        {
            using var t = device.CreateTexture3D(new Texture3DDescription(Format.R16_UNorm, 64, 64, 64, 1, BindFlags.ShaderResource, ResourceUsage.Immutable), [new SubresourceData((nint)g, 128, 128 * 64)]);
            _grains = device.CreateShaderResourceView(t);
        }
        _border = device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipPoint, TextureAddressMode.Border));
        _solid = device.CreateRasterizerState(new RasterizerDescription(CullMode.Back, FillMode.Solid) { FrontCounterClockwise = true, MultisampleEnable = true, DepthClipEnable = true });
        _cast = device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid) { FrontCounterClockwise = true, DepthClipEnable = false });
        _flat = device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid));
        _open = device.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid) { FrontCounterClockwise = true, MultisampleEnable = true, DepthClipEnable = true });
        _deep = device.CreateDepthStencilState(new DepthStencilDescription(true, DepthWriteMask.All, ComparisonFunction.GreaterEqual));
        _see = device.CreateDepthStencilState(new DepthStencilDescription(true, DepthWriteMask.Zero, ComparisonFunction.GreaterEqual));
        _no = device.CreateDepthStencilState(DepthStencilDescription.None);
        // The mark of the glass in alpha stays as it is.
        _over = Blend(Vortice.Direct3D11.Blend.SourceAlpha, Vortice.Direct3D11.Blend.InverseSourceAlpha, ColorWriteEnable.Red | ColorWriteEnable.Green | ColorWriteEnable.Blue);
        _add = Blend(Vortice.Direct3D11.Blend.One, Vortice.Direct3D11.Blend.One, ColorWriteEnable.Red | ColorWriteEnable.Green | ColorWriteEnable.Blue);
        _panelOver = Blend(Vortice.Direct3D11.Blend.One, Vortice.Direct3D11.Blend.InverseSourceAlpha, ColorWriteEnable.All);
        _ownOver = Blend(Vortice.Direct3D11.Blend.One, Vortice.Direct3D11.Blend.InverseSourceAlpha, ColorWriteEnable.Red | ColorWriteEnable.Green | ColorWriteEnable.Blue);
        _covers = device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm_SRgb, CoverSize, CoverSize, (uint)places.Covers, 0, BindFlags.ShaderResource));
        _spines = device.CreateTexture2D(new Texture2DDescription(Format.BC1_UNorm_SRgb, SpineW, SpineH, (uint)places.Spines, 0, BindFlags.ShaderResource));
        _fronts = device.CreateTexture2D(new Texture2DDescription(Format.BC1_UNorm_SRgb, CoverSize, CoverSize, (uint)(places.Fronts + places.Labels), 0, BindFlags.ShaderResource));
        (_coversView, _spinesView, _frontsView) = (device.CreateShaderResourceView(_covers), device.CreateShaderResourceView(_spines), device.CreateShaderResourceView(_fronts));
        for (var i = 0; i < _clocks.Length; i++) _clocks[i] = (device.CreateQuery(QueryType.TimestampDisjoint), device.CreateQuery(QueryType.Timestamp), device.CreateQuery(QueryType.Timestamp), device.CreateQuery(QueryType.Timestamp), device.CreateQuery(QueryType.Timestamp), false);
        _mirrors = [new(device), new(device)];
        using (var t = device.CreateTexture2D(new Texture2DDescription(Format.D32_Float, Mirror.Size, Mirror.Size, 1, 1, BindFlags.DepthStencil))) _mirrorDepth = device.CreateDepthStencilView(t);
        var full = 0xFFFFFFFFu;
        using (var t = device.CreateTexture2D(new Texture2DDescription(Format.R8G8B8A8_UNorm, 1, 1, 1, 1, BindFlags.ShaderResource, ResourceUsage.Immutable), [new SubresourceData((nint)(&full), 4)])) _bright = device.CreateShaderResourceView(t);

        ID3D11BlendState Blend(Blend from, Blend to, ColorWriteEnable mask)
        {
            var b = new BlendDescription(from, to);
            b.RenderTarget[0].RenderTargetWriteMask = mask;
            return device.CreateBlendState(b);
        }
    }

    public static Vector3 Linear(uint rgb)
    {
        static float L(uint v) => MathF.Pow((v & 255) / 255f, 2.2f);
        return new(L(rgb >> 16), L(rgb >> 8), L(rgb));
    }

    internal static byte[] Bytes(string name) => Code.GetOrAdd(name, static n =>
    {
        using var s = typeof(Renderer).Assembly.GetManifestResourceStream("Room." + n)!;
        var b = new byte[s.Length];
        s.ReadExactly(b);
        return b;
    });

    private void Write(ID3D11Buffer to, void* from, int size)
    {
        var map = _context.Map(to, MapMode.WriteDiscard);
        Buffer.MemoryCopy(from, (void*)map.DataPointer, size, size);
        _context.Unmap(to);
    }

    // ---- The room itself ----

    /// <summary>All that is seen from the middle of the room, for reflections.</summary>
    private sealed class Mirror : IDisposable
    {
        public const int Size = 256;
        public readonly ID3D11Texture2D Texture;
        public readonly ID3D11ShaderResourceView View;
        public readonly ID3D11RenderTargetView[] Sides;
        public bool There;
        public Mirror(ID3D11Device device)
        {
            Texture = device.CreateTexture2D(new Texture2DDescription(Format.R16G16B16A16_Float, Size, Size, 6, 0, BindFlags.RenderTarget | BindFlags.ShaderResource, miscFlags: ResourceOptionFlags.GenerateMips | ResourceOptionFlags.TextureCube));
            View = device.CreateShaderResourceView(Texture);
            Sides = [.. Enumerable.Range(0, 6).Select(i => device.CreateRenderTargetView(Texture, new RenderTargetViewDescription(Texture, RenderTargetViewDimension.Texture2DArray, Format.R16G16B16A16_Float, 0, (uint)i, 1)))];
        }
        public void Dispose() { foreach (var s in Sides) s.Dispose(); View.Dispose(); Texture.Dispose(); }
    }
    public static readonly Vector3 LampAt = new(-0.78f, 0.98f, -0.45f), MirrorAt = new(0.35f, 1.05f, 0.75f);
    /// <summary>How wide the light leaves the shade of the lamp, and how much of it goes through the cloth.</summary>
    public const float ShadeUp = 1.0f, ShadeDown = 1.30f, ShadeThrough = 0.20f;

    private RoomValues _r;
    private Look _look;
    private readonly ID3D11Texture3D?[] _grids = new ID3D11Texture3D?[3];
    private readonly ID3D11ShaderResourceView?[] _gridViews = new ID3D11ShaderResourceView?[3];
    private (int, int, int) _gridSize;
    private (Baker.Grid?, Baker.Grid?, float) _gridShown;
    private Vector4[] _mixed = [];
    private float _mirrorIn = 1;
    private int _side = 6, _newest;
    private Look? _mirrored;

    /// <summary>The light of this room has been worked out.</summary>
    public static bool Known(in Look look) => Baker.For(look.To, look.End).IsCompletedSuccessfully;
    /// <summary>What is mirrored has to be looked at again.</summary>
    public void Again() => _mirrored = null;

    private void Room(in Look look, float seconds)
    {
        var (a, b, mix) = (look.From, look.To, Ease.Soft(look.Mix));
        var same = _look.From == look.From && _look.To == look.To && _look.Mix == look.Mix && _look.End == look.End;
        _look = look;
        if (!same)
        {
            var finish = stackalloc Vector4[Matters.Room * 2];
            for (var i = 0; i < Matters.All.Length; i++)
            {
                Finish Of(Era e) => e.Finishes.TryGetValue((Matter)i, out var f) ? f : Matters.All[i];
                var (m, n) = (Of(a), Of(b));
                finish[i * 2] = Vector4.Lerp(new(Linear(m.Colour), m.Rough), new(Linear(n.Colour), n.Rough), mix);
                finish[i * 2 + 1] = new(Ease.Mix(m.Metal, n.Metal, mix), mix < 0.5f ? m.Kind : n.Kind, Ease.Mix(m.Grain, n.Grain, mix), Ease.Mix(m.Coat, n.Coat, mix));
            }
            Write(_finishes, finish, Matters.Room * 2 * 16);
        }
        // The light, from the one room to the other.
        var (ga, gb) = (Baker.For(a, look.End), Baker.For(b, look.End));
        var (la, lb) = (ga.IsCompletedSuccessfully ? ga.Result : null, gb.IsCompletedSuccessfully ? gb.Result : null);
        var want = (la ?? lb, lb ?? la, mix);
        if (want.Item1 is { } first && want.Item2 is { } second && want != _gridShown)
        {
            _gridShown = want;
            if (_gridSize != (first.X, first.Y, first.Z))
            {
                _gridSize = (first.X, first.Y, first.Z);
                for (var i = 0; i < 3; i++)
                {
                    _gridViews[i]?.Dispose(); _grids[i]?.Dispose();
                    _grids[i] = _device.CreateTexture3D(new Texture3DDescription(Format.R32G32B32A32_Float, (uint)first.X, (uint)first.Y, (uint)first.Z, 1, BindFlags.ShaderResource));
                    _gridViews[i] = _device.CreateShaderResourceView(_grids[i]!);
                }
                _mixed = new Vector4[first.Light[0].Length];
            }
            for (var i = 0; i < 3; i++)
            {
                for (var k = 0; k < _mixed.Length; k++) _mixed[k] = Vector4.Lerp(first.Light[i][k], second.Light[i][k], mix);
                fixed (Vector4* p = _mixed) _context.UpdateSubresource(_grids[i]!, 0, null, (nint)p, (uint)first.X * 16, (uint)(first.X * first.Y * 16));
            }
            // From the middle of one place to that of the next.
            var each = first.Size / new Vector3(first.X - 1, first.Y - 1, first.Z - 1);
            var all = each * new Vector3(first.X, first.Y, first.Z);
            (_r.VolMin, _r.VolInv) = (new(first.Min - each / 2, 0), new(1 / all.X, 1 / all.Y, 1 / all.Z, 1));
        }
        _mirrorIn = Math.Min(1, _mirrorIn + seconds / 0.5f);
        (_r.BoxMin, _r.BoxMax, _r.BoxAt) = (new(Era.Left, 0, Plan.WallZ, 0), new(look.End + Era.Beyond, Era.High, Era.Front, _mirrorIn), new(MirrorAt, _mirrors[_newest].There ? 1 : 0));
        // Without walls, what is mirrored is far away.
        if ((mix < 0.5f ? a : b).Far is not null) (_r.BoxMin, _r.BoxMax) = (new(-30, -0.02f, -30, 0), new(30, 30, 30, _mirrorIn));
        var m2 = mix;
        float M(float x, float y) => Ease.Mix(x, y, m2);
        (_r.WinAt, _r.WinX, _r.WinY, _r.WinZ) = (new(Era.WindowAt, M(a.Through, b.Through)), new(0, 0, Era.WindowHalfWide, mix < 0.5f ? a.Slats : b.Slats), new(0, Era.WindowHalfHigh, 0, M(a.Soft, b.Soft)), new(1, 0, 0, 0));
        _r.Cone = new(ShadeUp, ShadeDown, ShadeThrough, 0);
        (_r.WallA, _r.WallA2, _r.WallB, _r.WallB2) = (a.Wall.A, a.Wall.B, b.Wall.A, b.Wall.B);
        (_r.FloorA, _r.FloorA2, _r.FloorB, _r.FloorB2) = (a.Floor.A, a.Floor.B, b.Floor.A, b.Floor.B);
        (_r.RugA, _r.RugA2, _r.RugB, _r.RugB2) = (a.Rug.A, a.Rug.B, b.Rug.A, b.Rug.B);
        var live = look.Lights;
        _r.Track = new(Vector3.Lerp(a.Track, b.Track, mix) * live.Track, 0);
        (_r.Wave, _r.WaveColour) = (new(Plan.TvScreen, look.Crossing ? 9.2f * MathF.Pow(Ease.Clamp(look.Mix), 1.35f) - 0.1f : -1), new(b.Comes, 0));
        (_r.Moving, _r.MovingColour) = (new(live.Moving, 0), new(live.MovingColour, live.MovingColour == Vector3.Zero ? 0 : 1));
        _r.Shelf = new(look.Curl, look.Hub, 0, 0);
        _r.Strip = new(Vector3.Lerp(a.Strip, b.Strip, mix) * live.Strip, 0);
        var gobo = mix < 0.5f ? a.Gobo : b.Gobo;
        _r.Air = new(gobo.Kind, gobo.Much * MathF.Abs(1 - 2 * mix), M(a.Thick, b.Thick), 0);
        _r.Fog = new(a.Thick <= 0 ? b.Fog : b.Thick <= 0 ? a.Fog : Vector3.Lerp(a.Fog, b.Fog, mix), 0);
        _r.Mix = new(mix, a.Stars, b.Stars, 0);
        var sun = Vector3.Normalize(Vector3.Lerp(Vector3.Normalize(a.Sun), Vector3.Normalize(b.Sun), mix));
        (_f.Sun, _f.SunColour) = (new(sun, 1), new(Vector3.Lerp(a.SunColour, b.SunColour, mix) * live.Sun, 0));
        (_f.Lamp, _f.LampColour) = (new(LampAt, 0), new(Vector3.Lerp(a.Lamp, b.Lamp, mix) * live.Lamp, 0));
    }

    /// <summary>There is something to look at again for the reflections: then everything in the room is wanted, not only what the camera sees.</summary>
    public bool Curious(in Look look) => _side < 6 || (look.Mix >= 1 || look.From == look.To) && (_mirrored is not { } m || m.To != look.To || m.End != look.End) && Known(look);

    /// <summary>One of the six sides of what is mirrored. After the last one it comes in.</summary>
    public void Reflect(List<Thing> things, in Look look)
    {
        if (_side >= 6) { _side = 0; _mirrored = look; }
        Room(look, 0);
        var to = _mirrors[1 - _newest];
        // As the sides of a cube are laid out: to the right, left, up, down, front, back.
        var (way, up) = _side switch { 0 => (Vector3.UnitX, Vector3.UnitY), 1 => (-Vector3.UnitX, Vector3.UnitY), 2 => (Vector3.UnitY, -Vector3.UnitZ), 3 => (-Vector3.UnitY, Vector3.UnitZ), 4 => (Vector3.UnitZ, Vector3.UnitY), _ => (-Vector3.UnitZ, Vector3.UnitY) };
        var right = Vector3.Cross(up, way);
        var at = MirrorAt;
        var view = new Matrix4x4(right.X, up.X, -way.X, 0, right.Y, up.Y, -way.Y, 0, right.Z, up.Z, -way.Z, 0, -Vector3.Dot(right, at), -Vector3.Dot(up, at), Vector3.Dot(way, at), 1);
        var lens = new Matrix4x4(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, -1, 0, 0, 0.02f, 0);
        _f.View = Matrix4x4.Transpose(view);
        _f.ViewProj = Matrix4x4.Transpose(view * lens);
        _f.LightProj = Matrix4x4.Transpose(Light(new(_f.Sun.X, _f.Sun.Y, _f.Sun.Z), new() { At = at, To = at + way * 1.6f }, way));
        _f.Eye = new(at, 7);
        (_f.RayX, _f.RayY, _f.RayZ) = (new(right, 0), new(up, 0), new(way, 0));
        _f.Picture = new(0, 1, 1, 0);
        _f.Glass = default;
        _f.Size = new(Mirror.Size, Mirror.Size, 1f / Mirror.Size, 1f / Mirror.Size);
        _f.Output = new(0, 200, 1, 0);
        var count = Give(things);
        _r.BoxAt.W = 0; // What is mirrored doesn't mirror itself.
        Begin(null);
        _context.PSUnsetShaderResource(14);
        _context.PSUnsetShaderResource(15);
        Shadows(things, count);
        _context.PSSetShaderResource(1, _shadow!.View!);
        _context.PSSetShaderResource(2, _bright);
        _context.RSSetState(_flat); // Seen from here, right and left are the other way round.
        _context.OMSetDepthStencilState(_deep);
        _context.OMSetBlendState(null);
        _context.ClearRenderTargetView(to.Sides[_side], new Color4(0.02f, 0.018f, 0.016f, 0));
        _context.ClearDepthStencilView(_mirrorDepth, DepthStencilClearFlags.Depth, 0, 0);
        _context.OMSetRenderTargets(to.Sides[_side], _mirrorDepth);
        _context.RSSetViewport(new Viewport(0, 0, Mirror.Size, Mirror.Size));
        Mesh();
        Things(things, count, _place, "Solid", static _ => true);
        Things(things, count, _place, null, static _ => true, Part.Own);
        _context.ClearState();
        if (++_side < 6) return;
        _context.GenerateMips(to.View);
        (to.There, _newest, _mirrorIn) = (true, 1 - _newest, _mirrors[_newest].There ? 0 : 1);
    }

    // ---- What there is ----

    /// <summary>A shape into its place among all others, its corners sorted by what draws them.</summary>
    private static (int First, int Count)[] Into(Mesh m, Vertex* points, int* corners, int point, int corner)
    {
        var own = points + point;
        var count = m.Count;
        var was = (int*)NativeMemory.Alloc((nuint)Math.Max(1, count.Corners), sizeof(int));
        try
        {
            m.CopyTo(new(own, count.Points), new(was, count.Corners));
            Part Of(int i) => Matters.All[(int)own[i].Matter].Kind switch { 9 or 20 or 26 => Part.Seen, 17 => Part.Own, 18 => Part.OwnSeen, _ => Part.Solid };
            var parts = new (int, int)[4];
            var next = corner;
            for (var part = Part.Solid; part <= Part.OwnSeen; part++)
            {
                var first = next;
                for (var i = 0; i < count.Corners; i += 3)
                    if (Of(was[i]) == part) for (var k = 0; k < 3; k++) corners[next++] = point + was[i + k];
                parts[(int)part] = (first, next - first);
            }
            return parts;
        }
        finally { NativeMemory.Free(was); }
    }
    public int Shapes => _shapes.Count;

    /// <summary>All shapes and a new sheet of writing that are on the graphics card already, but not in use yet.</summary>
    internal sealed record Load(Renderer Of, List<(string? Own, (int First, int Count)[] Parts)> Shapes, int Triangles, ID3D11Buffer PointsThere, ID3D11Buffer CornersThere, ID3D11Texture2D Writing);

    /// <summary>Brings all shapes to the graphics card anew. On any thread, while this goes on drawing.</summary>
    public Load Prepare(List<(Mesh Shape, string? Own)> all, Strips writing)
    {
        var at = new (int Point, int Corner)[all.Count];
        var (points, corners) = (0, 0);
        for (var i = 0; i < at.Length; i++) { at[i] = (points, corners); points += all[i].Shape.Count.Points; corners += all[i].Shape.Count.Corners; }
        // All of it is here only for a moment, and must not stay with .NET.
        var room = (byte*)NativeMemory.Alloc((nuint)Math.Max((long)points * Vertex.Size + (long)corners * sizeof(int), (long)writing.Size * writing.Size * 4));
        ID3D11Buffer? pointsThere = null, cornersThere = null;
        try
        {
            var (p, c) = ((nint)room, (nint)(room + (long)points * Vertex.Size));
            var shapes = new (string?, (int, int)[])[at.Length];
            Parallel.For(0, at.Length, i => shapes[i] = (all[i].Own, Into(all[i].Shape, (Vertex*)p, (int*)c, at[i].Point, at[i].Corner)));
            pointsThere = _device.CreateBuffer(new ReadOnlySpan<Vertex>((void*)p, points), BindFlags.VertexBuffer, ResourceUsage.Immutable);
            cornersThere = _device.CreateBuffer(new ReadOnlySpan<int>((void*)c, corners), BindFlags.IndexBuffer, ResourceUsage.Immutable);
            writing.CopyTo(room);
            return new(this, [.. shapes], corners / 3, pointsThere, cornersThere,
                _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm_SRgb, (uint)writing.Size, (uint)writing.Size, 1, 1, BindFlags.ShaderResource, ResourceUsage.Immutable), new SubresourceData((nint)room, (uint)writing.Size * 4)));
        }
        catch { pointsThere?.Dispose(); cornersThere?.Dispose(); throw; }
        finally { NativeMemory.Free(room); }
    }

    /// <summary>Uses what was prepared. Takes no time to speak of.</summary>
    public void Take(Load l)
    {
        _points?.Dispose();
        _corners?.Dispose();
        (_points, _corners, _triangles) = (l.PointsThere, l.CornersThere, l.Triangles);
        _shapes.Clear();
        _shapes.AddRange(l.Shapes);
        using (l.Writing) Writing(l.Writing.Description.Width, t => _context.CopySubresourceRegion(t, 0, 0, 0, 0, l.Writing, 0));
    }

    /// <summary>What of a shape is drawn in one step: most of it, what is seen through, such as writing, and both of what only its room can draw.</summary>
    private enum Part { Solid, Seen, Own, OwnSeen }

    public int Triangles => _triangles;

    /// <summary>All small writing in the room, on one sheet. Premultiplied.</summary>
    private void Writing(uint size, Action<ID3D11Texture2D> fill)
    {
        _writing?.Dispose();
        using var t = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm_SRgb, size, size, 1, 0, BindFlags.ShaderResource | BindFlags.RenderTarget, miscFlags: ResourceOptionFlags.GenerateMips));
        fill(t);
        _writing = _device.CreateShaderResourceView(t);
        _context.GenerateMips(_writing);
    }

    /// <summary>Puts a cover into its place, with all its smaller sizes.</summary>
    public void Cover(int slot, byte[][] sizes)
    {
        for (var i = 0; i < sizes.Length; i++) fixed (byte* p = sizes[i]) _context.UpdateSubresource(_covers, (uint)(slot * sizes.Length + i), null, (nint)p, (uint)(Math.Max(1, CoverSize >> i) * 4), 0);
    }

    public void Spine(int slot, byte[][] sizes) => Packed(_spines, SpineW, slot, sizes);
    public void Front(int slot, byte[][] sizes) => Packed(_fronts, CoverSize, slot, sizes);
    private void Packed(ID3D11Texture2D to, int width, int slot, byte[][] sizes)
    {
        for (var i = 0; i < sizes.Length; i++) fixed (byte* p = sizes[i]) _context.UpdateSubresource(to, (uint)(slot * sizes.Length + i), null, (nint)p, (uint)(Math.Max(1, (width >> i) + 3 >> 2) * 8), 0);
    }

    /// <summary>The sides of the box in the hand, and the pages of its manual. Only there while somebody holds them.</summary>
    public Large? Sides { get; private set; }
    public Large? Pages { get; private set; }
    /// <summary>All pages of the manual in small.</summary>
    public Large? Small { get; private set; }
    public void Little(int width, int height, int count)
    {
        if (Small is null ? width == 0 : Small.Width == width && Small.Height == height && Small.Count == count) return;
        Small?.Dispose();
        Small = width == 0 ? null : new Large(_device, _context, width, height, count);
    }
    /// <summary>Makes room for them, or lets go of them with a width of 0.</summary>
    public void Room(bool pages, int width, int height, int count)
    {
        var old = pages ? Pages : Sides;
        if (old is null ? width == 0 : old.Width == width && old.Height == height) return;
        old?.Dispose();
        var now = width == 0 ? null : new Large(_device, _context, width, height, count);
        if (pages) Pages = now; else Sides = now;
    }

    /// <summary>A picture for a <see cref="Panel"/>. Premultiplied.</summary>
    public ID3D11ShaderResourceView Words(byte[] pixels, int width, int height)
    {
        fixed (byte* p = pixels)
        {
            using var t = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)width, (uint)height, 1, 1, BindFlags.ShaderResource, ResourceUsage.Immutable), [new SubresourceData((nint)p, (uint)width * 4)]);
            return _device.CreateShaderResourceView(t);
        }
    }

    // ---- Drawing ----

    private void Fit(int w, int h)
    {
        if (_size == (w, h)) return;
        Let();
        _size = (w, h);
        _scene = new(_device, w, h, Format.R16G16B16A16_Float, 4);
        _flatScene = new(_device, w, h, Format.R16G16B16A16_Float);
        _depth = _device.CreateTexture2D(new Texture2DDescription(Format.D32_Float, (uint)w, (uint)h, 1, 1, BindFlags.DepthStencil, sampleCount: 4));
        _depthView = _device.CreateDepthStencilView(_depth);
        int nw = Math.Max(8, w / 2), nh = Math.Max(8, h / 2);
        _near = new(_device, nw, nh, Format.R16G16B16A16_Float);
        _nearDepth = _device.CreateTexture2D(new Texture2DDescription(Format.D32_Float, (uint)nw, (uint)nh, 1, 1, BindFlags.DepthStencil));
        _nearDepthView = _device.CreateDepthStencilView(_nearDepth);
        (_dark, _darkWay) = (new(_device, nw, nh, Format.R16G16_Float), new(_device, nw, nh, Format.R16G16_Float));
        for (int i = 0, bw = w / 2, bh = h / 2; i < 6 && Math.Min(bw, bh) >= 8; i++, bw /= 2, bh /= 2) _shine.Add(new(_device, bw, bh, Format.R16G16B16A16_Float));
    }

    /// <summary>Lets go of everything that depends on the size of the window, and of the shadows. The next picture makes them again.</summary>
    public void Let()
    {
        foreach (var s in new IDisposable?[] { _scene, _flatScene, _near, _dark, _darkWay, _depthView, _depth, _nearDepthView, _nearDepth, _shadow, _shadowWay, _castDepthView, _castDepth }) s?.Dispose();
        (_shadow, _shadowWay, _castDepthView, _castDepth) = (null, null, null, null);
        foreach (var s in _shine.Concat(_frost)) s.Dispose();
        _shine.Clear();
        _frost.Clear();
        _size = default;
    }

    /// <param name="scale">How many points are drawn for each of the screen, in each direction.</param>
    /// <param name="dim">How much darker everything is but what is held in the hand.</param>
    /// <param name="game">The picture on the glass, as light with all its smaller sizes. Null for none.</param>
    /// <param name="soft">How far the picture on the glass is out of focus, from 0 to 1.</param>
    public void Draw(ID3D11RenderTargetView target, int width, int height, float scale, in Eye eye, in Glass glass, float dark, List<Thing> things, List<Mote> motes, List<Panel> panels,
        ID3D11ShaderResourceView? game, bool pq, float white, double time, in Look look, float seconds, float dim = 0, float soft = 0)
    {
        Room(look, seconds);
        Fit(Math.Max(16, (int)(width * scale) & ~1), Math.Max(16, (int)(height * scale) & ~1));
        Read();
        ref var clock = ref _clocks[_clock];
        if (!clock.Asked) { _context.Begin(clock.Frame); _context.End(clock.From); }

        var (z, x, y) = (Vector3.Normalize(eye.To - eye.At), Vector3.Zero, Vector3.Zero);
        x = Vector3.Normalize(Vector3.Cross(z, Vector3.UnitY));
        y = Vector3.Cross(x, z);
        if (eye.Lean != 0) { var q = Quaternion.CreateFromAxisAngle(z, eye.Lean); (x, y) = (Vector3.Transform(x, q), Vector3.Transform(y, q)); }
        var aspect = (float)width / height;
        var view = new Matrix4x4(x.X, y.X, -z.X, 0, x.Y, y.Y, -z.Y, 0, x.Z, y.Z, -z.Z, 0, -Vector3.Dot(x, eye.At), -Vector3.Dot(y, eye.At), Vector3.Dot(z, eye.At), 1);
        const float near = 0.02f; // Nothing is too far: depth goes from 1 here to 0 at the end of the world.
        var lens = new Matrix4x4(1 / (eye.Lens * aspect), 0, 0, 0, 0, 1 / eye.Lens, 0, 0, 0, 0, 0, -1, 0, 0, near, 0);
        _f.View = Matrix4x4.Transpose(view);
        _f.ViewProj = Matrix4x4.Transpose(view * lens);
        _f.LightProj = Matrix4x4.Transpose(Light(new(_f.Sun.X, _f.Sun.Y, _f.Sun.Z), eye, z));
        _f.Eye = new(eye.At, (float)(time % 3600));
        (_f.RayX, _f.RayY, _f.RayZ) = (new(x * eye.Lens * aspect, 0), new(y * eye.Lens, 0), new(z, 0));
        (_f.ScreenAt, _f.ScreenX, _f.ScreenY, _f.ScreenZ) = (new(glass.At, 0), new(glass.X, 0), new(glass.Y, 0), new(glass.Z, glass.Bulge));
        _f.Picture = new(game is null ? 0 : glass.Bright, glass.Wide, glass.High, glass.Flash);
        _f.Glass = new(dim, glass.Stray, dark, glass.Snow);
        _f.Size = new(_size.W, _size.H, 1f / _size.W, 1f / _size.H);
        _f.Output = new(pq ? 1 : 0, white, Ease.Mix(look.From.Exposure, look.To.Exposure, Ease.Soft(look.Mix)), _number++ % 4096);

        var count = Give(things);
        _figures.Give(People);
        Begin(game);
        Shadows(things, count);

        // The dark in corners.
        _context.RSSetState(_solid);
        _context.OMSetDepthStencilState(_deep);
        _context.ClearRenderTargetView(_near!.Target, new Color4(0, 0, 0, 0));
        _context.ClearDepthStencilView(_nearDepthView!, DepthStencilClearFlags.Depth, 0, 0);
        _context.OMSetRenderTargets(_near.Target, _nearDepthView);
        _context.RSSetViewport(new Viewport(0, 0, _near.Width, _near.Height));
        Mesh();
        Things(things, count, _place, "Near", static _ => true);
        Things(things, count, _place, "Near", static t => !t.NoShadow, Part.Own);
        if (_figures.Any) { _figures.Near(); Mesh(); }
        Step("Dark", _dark!, _near.View!, null, new(eye.Lens * aspect, eye.Lens, 0, 0));
        Step("DarkBlur", _darkWay!, null, _dark!.View!, new(1f / _dark.Width, 0, 0, 0));
        Step("DarkBlur", _dark, null, _darkWay!.View!, new(0, 1f / _dark.Height, 0, 0));

        // Everything.
        _context.PSSetShaderResource(1, _shadow!.View!);
        _context.PSSetShaderResource(2, _dark.View!);
        _context.RSSetState(_solid);
        _context.OMSetDepthStencilState(_deep);
        _context.ClearRenderTargetView(_scene!.Target, new Color4(0.01f, 0.009f, 0.008f, 0));
        _context.ClearDepthStencilView(_depthView!, DepthStencilClearFlags.Depth, 0, 0);
        _context.OMSetRenderTargets(_scene.Target, _depthView);
        _context.RSSetViewport(new Viewport(0, 0, _size.W, _size.H));
        Mesh();
        Things(things, count, _place, "Solid", static _ => true);
        Things(things, count, _place, null, static _ => true, Part.Own);
        if (_figures.Any) { _figures.Show(); Mesh(); }
        _context.OMSetDepthStencilState(_see);
        _context.OMSetBlendState(_over);
        Things(things, count, _place, "Solid", static _ => true, Part.Seen);
        _context.OMSetBlendState(_ownOver);
        _context.RSSetState(_open); // Both sides of it.
        Things(things, count, _place, null, static _ => true, Part.OwnSeen);
        if (motes.Count > 0)
        {
            var n = Math.Min(Floating.Most, motes.Count);
            fixed (Mote* m = CollectionsMarshal.AsSpan(motes)) Write(_motes, m, n * sizeof(Mote));
            _context.OMSetBlendState(_add);
            _context.RSSetState(_flat);
            _context.IASetInputLayout(null);
            _context.VSSetShader(_motePlace);
            _context.PSSetShader(_pixel["MoteLight"]);
            _context.Draw((uint)n * 6, 0);
        }
        _context.OMSetBlendState(null);
        _context.OMSetRenderTargets((ID3D11RenderTargetView)null!);
        _context.PSUnsetShaderResource(1);
        _context.PSUnsetShaderResource(2);
        _context.ResolveSubresource(_flatScene!.Texture, 0, _scene.Texture, 0, Format.R16G16B16A16_Float);

        // What shines brightly spreads a little.
        for (var i = 0; i < _shine.Count; i++)
        {
            var from = i == 0 ? _flatScene : _shine[i - 1];
            Step("Down", _shine[i], from.View!, null, new(0.5f / from.Width, 0.5f / from.Height, i == 0 ? 1 : 0, (float)from.Width / _shine[i].Width));
        }
        _context.OMSetBlendState(_add);
        for (var i = _shine.Count - 1; i > 0; i--) Step("Up", _shine[i - 1], _shine[i].View!, null, new(1f / _shine[i].Width, 1f / _shine[i].Height, 0, 0), true);
        _context.OMSetBlendState(null);

        // The room out of focus, only while something needs it.
        var frosted = false;
        foreach (var p in panels) frosted |= p.Kind == PanelKind.Frost && p.Seen > 0.002f;
        if (frosted)
        {
            if (_frost.Count == 0) for (int i = 0, bw = _size.W / 2, bh = _size.H / 2; i < 4 && Math.Min(bw, bh) >= 8; i++, bw /= 2, bh /= 2) _frost.Add(new(_device, bw, bh, Format.R16G16B16A16_Float));
            for (var i = 0; i < _frost.Count; i++) { var from = i == 0 ? _flatScene : _frost[i - 1]; Step("Down", _frost[i], from.View!, null, new(0.5f / from.Width, 0.5f / from.Height, 0, 0)); }
        }

        _f.Size = new(width, height, 1f / width, 1f / height);
        // The graphics card may have to wait here until the screen lets go of an earlier picture. What is sent off before that does not wait with it.
        if (!clock.Asked) { _context.End(clock.To); _context.Flush(); _context.End(clock.Again); }
        Step("Final", target, width, height, _flatScene.View!, _shine.Count > 0 ? _shine[0].View : null, new(soft, 0, 0, 0));
        _context.OMSetBlendState(_panelOver);
        _context.VSSetShader(_panelPlace);
        _context.PSSetShader(_pixel["PanelShow"]);
        var place = stackalloc Vector4[5];
        foreach (var p in panels)
        {
            if (p.Seen <= 0.002f || p.Picture is null && p.Kind == PanelKind.Picture || p.Kind == PanelKind.Frost && _frost.Count == 0) continue;
            (place[0], place[1], place[2], place[3], place[4]) = (p.Where, new(p.Seen, (int)p.Kind, p.Left, p.Right), p.From, p.Tint, new(p.Round, 0, 0, 0));
            Write(_panel, place, 80);
            _context.PSSetShaderResource(7, p.Kind == PanelKind.Frost ? _frost[^1].View! : p.Picture!);
            _context.Draw(6, 0);
        }
        _context.ClearState();
        if (!clock.Asked) { _context.End(clock.End); _context.End(clock.Frame); clock.Asked = true; _clock = (_clock + 1) % _clocks.Length; }
    }

    private int Give(List<Thing> things)
    {
        // Things of the same shape are drawn at once.
        things.Sort(static (a, b) => a.Shape.CompareTo(b.Shape));
        var count = Math.Min(things.Count, MostThings);
        for (var i = 0; i < count; i++)
        {
            var t = things[i];
            var m = t.At;
            _values[i] = new()
            {
                X = new(m.M11, m.M21, m.M31, m.M41), Y = new(m.M12, m.M22, m.M32, m.M42), Z = new(m.M13, m.M23, m.M33, m.M43),
                Tint = new(t.Tint, t.Dye), Slots = new(t.Cover, t.Spine, t.CoverIn, t.SpineIn), More = new(t.Led, t.Screen ? 1 : 0, t.Bulb, t.Upright ? 1 : 0), Front = new(t.Front, t.FrontIn, t.Pitch, t.Lit), Extra = new(t.Slide, t.Seen, t.Picked, t.Was), Held = t.Held, Leaf = t.Leaf,
            };
        }
        fixed (ObjectValues* v = _values) Write(_things, v, count * sizeof(ObjectValues));
        return count;
    }

    private void Begin(ID3D11ShaderResourceView? game)
    {
        _context.ClearState();
        Mesh();
        foreach (var (slot, b) in new[] { (0u, _frame), (1u, _draw), (2u, _finishes), (3u, _panel), (4u, _rooms) }) { _context.VSSetConstantBuffer(slot, b); _context.PSSetConstantBuffer(slot, b); }
        _context.VSSetShaderResource(0, _thingsView);
        _context.PSSetShaderResource(0, _thingsView);
        _context.VSSetShaderResource(9, _motesView);
        _context.PSSetSampler(0, _smooth);
        _context.PSSetSampler(1, _fine);
        _context.PSSetSampler(2, _border);
        _context.PSSetSampler(3, _repeat);
        _context.PSSetShaderResource(16, _grains);
        _context.PSSetShaderResource(3, game!);
        _context.PSSetShaderResource(4, _coversView);
        _context.PSSetShaderResource(5, _spinesView);
        _context.PSSetShaderResource(6, _writing!);
        _context.PSSetShaderResource(10, _frontsView);
        _context.PSSetShaderResource(17, Sides?.View!);
        _context.PSSetShaderResource(18, Pages?.View!);
        _context.PSSetShaderResource(19, Small?.View!);
        for (var i = 0; i < 3; i++) _context.PSSetShaderResource((uint)(11 + i), _gridViews[i]!);
        _context.PSSetShaderResource(14, _mirrors[1 - _newest].View);
        _context.PSSetShaderResource(15, _mirrors[_newest].View);
        fixed (RoomValues* v = &_r) Write(_rooms, v, sizeof(RoomValues));
        Values();
    }

    private void Shadows(List<Thing> things, int count)
    {
        // Shadows. A game that has the screen needs their room more, see Let.
        if (_shadow is null || _shadowWay is null)
        {
            (_shadow, _shadowWay) = (new(_device, CastSize, CastSize, Format.R32G32B32A32_Float, mips: true), new(_device, CastSize, CastSize, Format.R32G32B32A32_Float));
            _castDepth = _device.CreateTexture2D(new Texture2DDescription(Format.D32_Float, CastSize, CastSize, 1, 1, BindFlags.DepthStencil));
            _castDepthView = _device.CreateDepthStencilView(_castDepth);
        }
        _context.RSSetState(_cast);
        _context.OMSetDepthStencilState(_deep);
        _context.ClearRenderTargetView(_shadow.Target, new Color4(3.585e9f, 1.285e19f, -0.0024788f, 6.1442e-6f)); // The moments of the farthest place.
        _context.ClearDepthStencilView(_castDepthView!, DepthStencilClearFlags.Depth, 0, 0);
        _context.OMSetRenderTargets(_shadow.Target, _castDepthView);
        _context.RSSetViewport(new Viewport(0, 0, CastSize, CastSize));
        Things(things, count, _castPlace, "Cast", static t => !t.NoShadow);
        Things(things, count, _castPlace, "Cast", static t => !t.NoShadow, Part.Own);
        if (_figures.Any) { _figures.Cast(); Mesh(); }
        Step("CastBlur", _shadowWay, _shadow!.View!, null, new(1f / CastSize, 0, 0, 0));
        Step("CastBlur", _shadow, _shadowWay.View!, null, new(0, 1f / CastSize, 0, 0));
        _context.OMSetRenderTargets((ID3D11RenderTargetView)null!);
        _context.GenerateMips(_shadow!.View!);
    }

    private void Read()
    {
        for (var i = 0; i < _clocks.Length; i++)
        {
            ref var c = ref _clocks[i];
            if (!c.Asked || !_context.GetData(c.Frame, AsyncGetDataFlags.DoNotFlush, out QueryDataTimestampDisjoint d) || !_context.GetData(c.From, AsyncGetDataFlags.DoNotFlush, out ulong from) || !_context.GetData(c.To, AsyncGetDataFlags.DoNotFlush, out ulong to)
                || !_context.GetData(c.Again, AsyncGetDataFlags.DoNotFlush, out ulong again) || !_context.GetData(c.End, AsyncGetDataFlags.DoNotFlush, out ulong end)) continue;
            c.Asked = false;
            if (!d.Disjoint && d.Frequency > 0) (Took, Waited) = ((to - from + (end - again)) * 1000.0 / d.Frequency, (again - to) * 1000.0 / d.Frequency);
        }
    }

    /// <summary>The light looks at what the camera sees near by. It moves in whole points of the shadow, so that edges stand still.</summary>
    private static Matrix4x4 Light(Vector3 sun, in Eye eye, Vector3 way)
    {
        const float deep = 5;
        var half = Math.Clamp(Vector3.Distance(eye.At, eye.To) * 0.6f + 0.55f, 1.2f, 2.2f);
        var focus = eye.At + way * Math.Min(Vector3.Distance(eye.At, eye.To), 1.9f);
        var x = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, sun));
        var y = Vector3.Cross(sun, x);
        var step = 2 * half / CastSize;
        var (cx, cy, cz) = (MathF.Floor(Vector3.Dot(focus, x) / step) * step, MathF.Floor(Vector3.Dot(focus, y) / step) * step, Vector3.Dot(focus, sun));
        // 1 is nearest to the light.
        return new(x.X / half, y.X / half, sun.X / deep, 0, x.Y / half, y.Y / half, sun.Y / deep, 0, x.Z / half, y.Z / half, sun.Z / deep, 0, -cx / half, -cy / half, -cz / deep + 0.5f, 1);
    }

    private void Values() { fixed (FrameValues* f = &_f) Write(_frame, f, sizeof(FrameValues)); }

    private void Mesh()
    {
        _context.IASetInputLayout(_layout);
        _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        _context.IASetVertexBuffer(0, _points!, Vertex.Size);
        _context.IASetIndexBuffer(_corners, Format.R32_UInt, 0);
    }

    private void Things(List<Thing> things, int count, ID3D11VertexShader place, string? look, Func<Thing, bool> which, Part part = Part.Solid)
    {
        _context.VSSetShader(place);
        if (look is not null) _context.PSSetShader(_pixel[look]);
        string? with = null;
        var d = stackalloc uint[4];
        for (var i = 0; i < count;)
        {
            var shape = things[i].Shape;
            var n = 1;
            while (i + n < count && things[i + n].Shape == shape) n++;
            var s = _shapes[shape];
            var (first, corners) = s.Parts[(int)part];
            if (corners > 0 && look is null && with != s.Own) _context.PSSetShader(_pixel[with = s.Own!]);
            if (corners > 0 && which(things[i]))
            {
                d[0] = (uint)i;
                Write(_draw, d, 16);
                _context.DrawIndexedInstanced((uint)corners, (uint)n, (uint)first, 0, 0);
            }
            i += n;
        }
    }

    private void Step(string look, Sheet to, ID3D11ShaderResourceView? a, ID3D11ShaderResourceView? b, Vector4 way, bool blend = false) => Step(look, to.Target, to.Width, to.Height, a, b, way, blend);
    private void Step(string look, ID3D11RenderTargetView to, int width, int height, ID3D11ShaderResourceView? a, ID3D11ShaderResourceView? b, Vector4 way, bool blend = false)
    {
        _f.Way = way;
        Values();
        _context.PSUnsetShaderResource(7);
        _context.PSUnsetShaderResource(8);
        _context.OMSetRenderTargets(to);
        _context.OMSetDepthStencilState(_no);
        if (!blend) _context.OMSetBlendState(null);
        _context.RSSetState(_flat);
        _context.RSSetViewport(new Viewport(0, 0, width, height));
        _context.IASetInputLayout(null);
        if (a is not null) _context.PSSetShaderResource(7, a);
        if (b is not null) _context.PSSetShaderResource(8, b);
        _context.VSSetShader(_whole);
        _context.PSSetShader(_pixel[look]);
        _context.Draw(3, 0);
    }

    public void Dispose()
    {
        Let();
        _figures.Dispose();
        Sides?.Dispose();
        Pages?.Dispose();
        Small?.Dispose();
        foreach (var p in _pixel.Values) p.Dispose();
        foreach (var m in _mirrors) m.Dispose();
        for (var i = 0; i < 3; i++) { _gridViews[i]?.Dispose(); _grids[i]?.Dispose(); }
        foreach (var c in _clocks) { c.Frame.Dispose(); c.From.Dispose(); c.To.Dispose(); c.Again.Dispose(); c.End.Dispose(); }
        foreach (var d in new IDisposable?[] { _place, _castPlace, _whole, _motePlace, _panelPlace, _layout, _frame, _draw, _finishes, _panel, _thingsView, _things, _motesView, _motes, _smooth, _fine, _border, _solid, _cast, _flat, _open,
            _deep, _see, _no, _over, _add, _panelOver, _ownOver, _shadow, _shadowWay, _castDepthView, _castDepth, _coversView, _covers, _spinesView, _spines, _frontsView, _fronts, _writing, _points, _corners, _mirrorDepth, _bright, _rooms, _repeat, _grains }) d?.Dispose();
    }
}
