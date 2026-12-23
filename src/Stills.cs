using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace VibeCast.Retro;

/// <summary>
/// Draws pictures of saves as the game looked on the screen. They are drawn as large as on a 4K screen and made smaller as light, for a filter
/// that draws lines and phosphors at the size of a small picture gives patterns that are not there in the game. Used by one thread.
/// </summary>
internal sealed unsafe class Stills : IDisposable
{
    private const int Tall = 2160, Halves = 2;
    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly Showing _how;
    private readonly bool _handheld;
    private readonly int _finer;
    private readonly bool _wide;
    private readonly IFilterPass _filter;
    private Room.Sheet? _large;
    private ID3D11Texture2D? _small;
    private long _number;

    /// <param name="finer">See <see cref="Fit.Finer"/>.</param>
    /// <param name="wide">Nearly all games of this console fill a wide screen.</param>
    public Stills(Showing how, bool handheld, int finer = 0, bool wide = false)
    {
        (_how, _handheld, _finer, _wide) = (how, handheld, finer, wide);
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0], out _device!, out _context!).CheckError();
        try { _filter = how.Filter.Create(_device.NativePointer); }
        catch { _context.Dispose(); _device.Dispose(); throw; }
    }

    /// <summary>How wide a picture is for its height. A television is 4 by 3 whatever the console sent, a wide one 16 by 9, and a handheld has square pixels.</summary>
    internal static float Shape(int width, int height, string shape, bool handheld, bool wide = false)
    {
        var (lines, columns) = Stage.GridOf(width, height);
        if (lines > 288) lines /= 2;
        if (columns >= 512) columns /= 2;
        return shape == "square" || handheld ? (float)columns / lines : wide ? 16f / 9 : 4f / 3;
    }

    public BitmapSource Draw(BitmapSource picture)
    {
        var from = new FormatConvertedBitmap(picture, PixelFormats.Bgr32, null, 0);
        var (w, h) = (from.PixelWidth, from.PixelHeight);
        var data = new byte[w * h * 4];
        from.CopyPixels(data, w * 4, 0);
        var wide = Math.Clamp((int)MathF.Round(Tall * Shape(w, h, _how.Shape, _handheld, _wide)), 64, 8192) >> Halves << Halves;
        if (_large?.Width != wide)
        {
            _large?.Dispose();
            _small?.Dispose();
            _large = new(_device, wide, Tall, Format.R16G16B16A16_Float, mips: true);
            _small = _device.CreateTexture2D(new Texture2DDescription(Format.R16G16B16A16_Float, (uint)(wide >> Halves), Tall >> Halves, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        }
        fixed (byte* p = data)
        {
            using var source = _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8X8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.ShaderResource, ResourceUsage.Immutable), [new SubresourceData((nint)p, (uint)(w * 4))]);
            using var view = _device.CreateShaderResourceView(source);
            var (lines, columns) = Stage.GridOf(w, h, Fit.LinesOf(h, _finer));
            _filter.Draw(new()
            {
                Context = _context.NativePointer, Source = view.NativePointer, SourceWidth = w, SourceHeight = h, SourceW = w, SourceH = h,
                Target = _large!.Target.NativePointer, TargetWidth = wide, TargetHeight = Tall, W = wide, H = Tall, From = FrameColour.Sdr, To = FrameColour.Linear,
                WhiteNits = 80, PeakNits = 80, Lines = lines, Columns = columns, Number = _number += 100, // Far from the last one, so that nothing of it goes on glowing.
            }, _how.Values);
        }
        _context.ClearState();
        _context.GenerateMips(_large.View!);
        _context.CopySubresourceRegion(_small!, 0, 0, 0, 0, _large.Texture, Halves);
        var (sw, sh) = (wide >> Halves, Tall >> Halves);
        var done = new byte[sw * sh * 4];
        var map = _context.Map(_small!, 0, MapMode.Read);
        try
        {
            for (var y = 0; y < sh; y++)
            {
                var line = (Half*)((byte*)map.DataPointer + y * map.RowPitch);
                for (var x = 0; x < sw; x++)
                {
                    var to = (y * sw + x) * 4;
                    (done[to], done[to + 1], done[to + 2], done[to + 3]) = (Curve(line[x * 4 + 2]), Curve(line[x * 4 + 1]), Curve(line[x * 4]), 255);
                }
            }
        }
        finally { _context.Unmap(_small!, 0); }
        var b = BitmapSource.Create(sw, sh, 96, 96, PixelFormats.Bgr32, null, done, sw * 4);
        b.Freeze();
        return b;
    }

    /// <summary>Light as an ordinary screen wants it.</summary>
    private static byte Curve(Half light) => Curves[Math.Clamp((int)((float)light * (Curves.Length - 1) + 0.5f), 0, Curves.Length - 1)];
    private static readonly byte[] Curves = [.. Enumerable.Range(0, 1 << 14).Select(i => i / (double)((1 << 14) - 1)).Select(l => (byte)Math.Round(255 * (l <= 0.0031308 ? 12.92 * l : 1.055 * Math.Pow(l, 1 / 2.4) - 0.055)))];

    public void Dispose()
    {
        _filter.Dispose();
        _large?.Dispose();
        _small?.Dispose();
        _context.ClearState();
        _context.Flush();
        _context.Dispose();
        _device.Dispose();
    }
}
