using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace VibeCast.Retro.Room;

/// <summary>
/// What the television shows while a game is on its way from the server or takes long to start: its box comes together from small blocks over a floor
/// of light, as far as it is here. It is as fine as a picture that a console sends, and goes through the same filter as the game.
/// </summary>
internal sealed unsafe class Tape : IDisposable
{
    public const int Width = 640, Height = 480;
    /// <summary>Where the words are, and how high they may be.</summary>
    public const int WordsTop = 306, WordsHigh = 156;

    [StructLayout(LayoutKind.Sequential)]
    private struct Values { public Vector4 Now, Box, Sky, Low, Sun, High, Line; }

    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly ID3D11VertexShader _whole;
    private readonly ID3D11PixelShader _draw;
    private readonly ID3D11Buffer _values;
    private readonly ID3D11SamplerState _smooth;
    private readonly Sheet _to;
    private ID3D11ShaderResourceView? _box, _words;
    private Vector2 _shape = new(0.72f, 1);
    private float _boxIn, _wordsIn, _time, _known;
    private Values _colours;

    /// <summary>The picture, for the <see cref="Stage"/>.</summary>
    public ID3D11ShaderResourceView View => _to.View!;
    /// <summary>How much of the game the picture shows as here. It follows what is true, and never jumps.</summary>
    public float Share { get; private set; }
    /// <summary>For checks without a filter: the picture is made of light, and not as a console sends it.</summary>
    public bool Light { get; init; }

    public Tape(ID3D11Device device, ID3D11DeviceContext context)
    {
        (_device, _context) = (device, context);
        _whole = device.CreateVertexShader(Renderer.Bytes("Whole"));
        _draw = device.CreatePixelShader(Renderer.Bytes("TapePicture"));
        _values = device.CreateBuffer(new BufferDescription((uint)sizeof(Values), BindFlags.ConstantBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write));
        _smooth = device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp));
        _to = new(device, Width, Height, Format.B8G8R8A8_UNorm);
        Begin("");
    }

    /// <summary>The colours of each console: the night above, what it is at the horizon, the sun below and above, and the lines of the floor.</summary>
    private static readonly Dictionary<string, uint[]> Colours = new()
    {
        ["nes"] = [0x08040A, 0x5A1420, 0xE5202A, 0xFFB070, 0xFF5A50], ["snes"] = [0x05040B, 0x3A2470, 0x7A5CE0, 0xFFC8E8, 0x9C84F0], ["n64"] = [0x04060E, 0x123C5E, 0x1E9A54, 0xFFD040, 0x3C8CF0],
        ["genesis"] = [0x03050E, 0x10306E, 0x2068F0, 0xA8F0FF, 0x3C8CFF], ["sms"] = [0x0A0306, 0x5E1026, 0xE02030, 0xFFD070, 0xFF4858], ["gg"] = [0x03060C, 0x0E3C58, 0x10A0C8, 0xF0F060, 0xE84870],
        ["gb"] = [0x050A04, 0x2C4A1C, 0x7C9C20, 0xE4F09C, 0x9CBC38], ["gbc"] = [0x04080C, 0x105058, 0x20B0A8, 0xFFE860, 0xF050B0], ["gba"] = [0x06040E, 0x34246E, 0x6C50D8, 0xF4D8FF, 0x8C78FF],
        ["psx"] = [0x05060A, 0x2A3048, 0xE84830, 0xFFD860, 0x40B0A0], ["ps2"] = [0x02030A, 0x0C1C5A, 0x2050E0, 0x90D8FF, 0x3868FF], ["ps3"] = [0x040407, 0x30283C, 0xB07838, 0xFFF0D0, 0xA8A0C8],
        ["gc"] = [0x06040E, 0x2E1E66, 0x7850E0, 0xFFD8F8, 0x7C60F0], ["xbox"] = [0x030703, 0x14401A, 0x40B020, 0xF0FF90, 0x70E030],
        ["dos"] = [0x040608, 0x103840, 0xE09020, 0xFFF0A0, 0x40D0E0], ["mac"] = [0x060608, 0x383848, 0xF08038, 0xFFE888, 0x60B8F0],
    };
    private static readonly uint[] Night = [0x05040B, 0x4A1E63, 0xF0407F, 0xFFE27A, 0xD85CE6];

    /// <summary>Another game, on this console.</summary>
    public void Begin(string console)
    {
        var c = Colours.GetValueOrDefault(console) ?? Night;
        static Vector4 Of(uint rgb) => new((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, 1);
        (_colours.Sky, _colours.Low, _colours.Sun, _colours.High, _colours.Line) = (Of(c[0]), Of(c[1]), Of(c[2]), Of(c[3]), Of(c[4]));
        (_boxIn, _wordsIn, _time, _known, Share) = (0, 0, 0, 0, 0);
        _box?.Dispose(); _words?.Dispose();
        (_box, _words) = (null, null);
    }

    /// <summary>The cover of its box. 4 bytes for each point.</summary>
    public void Box(byte[] pixels, int width, int height)
    {
        _box?.Dispose();
        using var t = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)width, (uint)height, 1, 0, BindFlags.ShaderResource | BindFlags.RenderTarget, miscFlags: ResourceOptionFlags.GenerateMips));
        fixed (byte* p = pixels) _context.UpdateSubresource(t, 0, null, (nint)p, (uint)width * 4, 0);
        _box = _device.CreateShaderResourceView(t);
        _context.GenerateMips(_box);
        var most = Math.Max((float)height, width / 1.25f);
        _shape = new(width / most, height / most);
    }

    /// <summary>What is written below. Premultiplied, as wide as the picture and <see cref="WordsHigh"/> high.</summary>
    public void Words(byte[] pixels)
    {
        _words?.Dispose();
        fixed (byte* p = pixels)
        {
            using var t = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, Width, WordsHigh, 1, 1, BindFlags.ShaderResource, ResourceUsage.Immutable), [new SubresourceData((nint)p, Width * 4)]);
            _words = _device.CreateShaderResourceView(t);
        }
    }

    /// <param name="share">How much of the game is here. Null when nobody knows, or when all of it is.</param>
    /// <param name="fly">At the end: from 0 to 1 it flies into the sun.</param>
    public void Draw(float seconds, float? share, float fly)
    {
        _time += seconds;
        _known = Math.Clamp(_known + seconds * (share is < 1 ? 6 : -4), 0, 1);
        // Once all of it is here it stays whole.
        Share += ((share ?? 1) - Share) * (1 - MathF.Exp(-seconds * (share is null or >= 1 ? 11 : 5)));
        if (share is null or >= 1 && Share > 0.995f) Share = 1;
        if (_box is not null) _boxIn = Math.Min(1, _boxIn + seconds / 0.45f);
        if (_words is not null) _wordsIn = Math.Min(1, _wordsIn + seconds / 0.2f);
        var v = _colours;
        if (Light) v.Sky.W = 0;
        (v.Now, v.Box) = (new(_time, Share, _known, fly), new(_shape, _boxIn, _wordsIn));
        var map = _context.Map(_values, MapMode.WriteDiscard);
        *(Values*)map.DataPointer = v;
        _context.Unmap(_values);
        _context.ClearState();
        _context.OMSetRenderTargets(_to.Target);
        _context.RSSetViewport(new Viewport(0, 0, Width, Height));
        _context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        _context.VSSetShader(_whole);
        _context.PSSetShader(_draw);
        _context.PSSetConstantBuffer(5, _values);
        _context.PSSetSampler(0, _smooth);
        _context.PSSetShaderResource(7, _box!);
        _context.PSSetShaderResource(8, _words!);
        _context.Draw(3, 0);
        _context.ClearState();
    }

    // ---- What is written ----

    /// <param name="what">What is being done. A second line is smaller, and may be longer.</param>
    public static DrawingVisual Say(string title, string what, double? share)
    {
        var v = new DrawingVisual();
        using var d = v.RenderOpen();
        void Line(string text, double size, Brush colour, bool bold, double y, int lines)
        {
            FormattedText Of(Brush b)
            {
                var t = Ink.Text(text, size, b, bold);
                (t.MaxTextWidth, t.MaxLineCount, t.Trimming, t.TextAlignment, t.LineHeight) = (560, lines, TextTrimming.CharacterEllipsis, TextAlignment.Center, size * 1.25);
                return t;
            }
            var dark = Of(Shade);
            foreach (var (x, dy) in new[] { (-1.5, 0.0), (1.5, 0), (0, 2) }) d.DrawText(dark, new(40 + x, y + dy));
            d.DrawText(Of(colour), new(40, y));
        }
        Line(title, title.Length > 30 ? 28 : 34, Brushes.White, true, title.Length > 30 ? 8 : 2, 1);
        var parts = what.Split('\n', 2);
        Line(share is < 1 ? $"{parts[0]}   {share:P0}" : parts[0], 22, Bright, true, 78, 1);
        if (parts.Length > 1) Line(parts[1], 15, Bright, false, 106, 2);
        return v;
    }
    private static readonly Brush Shade = Ink.Solid(0x000000, 0.75), Bright = Ink.Solid(0xE6E0F4);

    /// <summary>The points of a cover, small enough for the picture. On any thread.</summary>
    public static (byte[] Pixels, int W, int H) Points(BitmapSource cover)
    {
        var by = Math.Min(1, 420.0 / Math.Max(cover.PixelWidth, cover.PixelHeight));
        BitmapSource small = by < 1 ? new TransformedBitmap(cover, new ScaleTransform(by, by)) : cover;
        small = new FormatConvertedBitmap(small, PixelFormats.Bgr32, null, 0);
        var (w, h) = (small.PixelWidth, small.PixelHeight);
        var all = new byte[w * h * 4];
        small.CopyPixels(all, w * 4, 0);
        return (all, w, h);
    }

    public void Dispose()
    {
        foreach (var o in new IDisposable?[] { _box, _words, _to, _smooth, _values, _draw, _whole }) o?.Dispose();
    }
}
