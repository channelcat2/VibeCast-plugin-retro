using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace VibeCast.Retro.Room;

/// <summary>A character in the room as it is in this picture.</summary>
/// <param name="At">From its own world to the room.</param>
/// <param name="Seen">How much of it is there.</param>
internal readonly record struct Shown(AvatarFigure Figure, Matrix4x4 At, float Seen);

/// <summary>Draws the characters among the things of the room, in its light and with their shadows. Belongs to a <see cref="Renderer"/>.</summary>
internal sealed unsafe class Figures : IDisposable
{
    /// <summary>However dark a room is, they can be seen.</summary>
    private const float Least = 0.30f;

    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly ID3D11VertexShader _place, _cast;
    private readonly ID3D11PixelShader _near, _show;
    private readonly ID3D11InputLayout _layout;
    private readonly ID3D11Buffer _piece;
    private readonly List<ID3D11Buffer> _figures = [];
    private sealed record Made(ID3D11Buffer Points, ID3D11Buffer Order, int Count);
    /// <summary>Each piece comes to the graphics card once, on another thread, so that no picture waits for it.</summary>
    private readonly ConcurrentDictionary<AvatarPiece, Lazy<Task<Made>>> _made = [];

    [StructLayout(LayoutKind.Sequential)]
    private struct FigureValues { public Vector4 X, Y, Z, Turned; public fixed float Face[8 * 4]; public fixed float Bones[AvatarFigure.BoneCount * 3 * 4]; }
    [StructLayout(LayoutKind.Sequential)]
    private struct PieceValues { public Vector4 A, B, C, D, E, Skin; }

    public Figures(ID3D11Device device, ID3D11DeviceContext context)
    {
        (_device, _context) = (device, context);
        var code = Renderer.Bytes("FigurePlace");
        (_place, _cast, _near, _show) = (device.CreateVertexShader(code), device.CreateVertexShader(Renderer.Bytes("FigureCast")), device.CreatePixelShader(Renderer.Bytes("FigureNear")), device.CreatePixelShader(Renderer.Bytes("FigureShow")));
        _layout = device.CreateInputLayout([
            new InputElementDescription("POSITION", 0, Format.R32G32B32_Float, 0, 0), new InputElementDescription("NORMAL", 0, Format.R32G32B32_Float, 12, 0),
            new InputElementDescription("BONES", 0, Format.R8G8B8A8_UInt, 24, 0), new InputElementDescription("PAINT", 0, Format.R32G32B32A32_Float, 28, 0)], code);
        _piece = Constants(sizeof(PieceValues));
    }

    private ID3D11Buffer Constants(int size) => _device.CreateBuffer(new BufferDescription((uint)size, BindFlags.ConstantBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write));

    private Made Bring(AvatarPiece p)
    {
        fixed (byte* a = p.Points) fixed (int* b = p.Order)
            return new(_device.CreateBuffer(new BufferDescription((uint)p.Points.Length, BindFlags.VertexBuffer, ResourceUsage.Immutable), new SubresourceData((nint)a)),
                _device.CreateBuffer(new BufferDescription((uint)p.Order.Length * 4, BindFlags.IndexBuffer, ResourceUsage.Immutable), new SubresourceData((nint)b)), p.Order.Length);
    }
    /// <summary>What was brought to the graphics card, or null while it is on its way.</summary>
    private Made? Of(AvatarPiece p)
    {
        var t = _made.GetOrAdd(p, q => new(() => Task.Run(() => Bring(q)))).Value;
        if (Waits) t.Wait();
        return t.IsCompletedSuccessfully ? t.Result : null;
    }
    /// <summary>A picture is not drawn before everything is there. For taking pictures of the room.</summary>
    public static bool Waits { get; set; }

    private readonly List<Shown> _all = [];
    /// <summary>Those of this picture. Somebody of whom a piece is not there yet comes later, and whole.</summary>
    public void Give(IReadOnlyList<Shown> all)
    {
        _all.Clear();
        foreach (var s in all)
        {
            var whole = s.Seen > 0;
            foreach (var (p, _) in s.Figure.Pieces) whole &= Of(p) is not null;
            if (!whole) continue;
            if (_figures.Count == _all.Count) _figures.Add(Constants(sizeof(FigureValues)));
            FigureValues v = default;
            var m = s.At;
            (v.X, v.Y, v.Z) = (new(m.M11, m.M21, m.M31, m.M41), new(m.M12, m.M22, m.M32, m.M42), new(m.M13, m.M23, m.M33, m.M43));
            v.Turned = new(1, s.Seen, Least, 0);
            s.Figure.Face.CopyTo(new Span<Vector4>(v.Face, 8));
            s.Figure.Bones.CopyTo(new Span<Vector4>(v.Bones, AvatarFigure.BoneCount * 3));
            Write(_figures[_all.Count], &v, sizeof(FigureValues));
            _all.Add(s);
        }
    }

    private void Write(ID3D11Buffer to, void* from, int size)
    {
        var map = _context.Map(to, MapMode.WriteDiscard);
        Buffer.MemoryCopy(from, (void*)map.DataPointer, size, size);
        _context.Unmap(to);
    }

    public bool Any => _all.Count > 0;
    /// <summary>Into the shadows, with the pixel shader that is set for those.</summary>
    public void Cast() { _context.VSSetShader(_cast); All(false); }
    public void Near() { _context.VSSetShader(_place); _context.PSSetShader(_near); All(false); }
    public void Show() { _context.VSSetShader(_place); _context.PSSetShader(_show); All(true); }

    private void All(bool painted)
    {
        _context.IASetInputLayout(_layout);
        _context.VSSetConstantBuffer(7, _piece);
        _context.PSSetConstantBuffer(7, _piece);
        for (var i = 0; i < _all.Count; i++)
        {
            _context.VSSetConstantBuffer(6, _figures[i]);
            _context.PSSetConstantBuffer(6, _figures[i]);
            var f = _all[i].Figure;
            foreach (var (p, glow) in f.Pieces)
            {
                if (Of(p) is not { } made) continue;
                if (painted)
                {
                    Vector4 C(int k) => new(p.Coat(k, f.Tone), 0);
                    var v = new PieceValues { A = C(0), B = C(1), C = C(2), D = C(3), E = C(4), Skin = new(p.Gloss, p.Face ? 1 : 0, glow, 0) };
                    Write(_piece, &v, sizeof(PieceValues));
                }
                _context.IASetVertexBuffer(0, made.Points, AvatarPiece.Stride);
                _context.IASetIndexBuffer(made.Order, Format.R32_UInt, 0);
                _context.DrawIndexed((uint)made.Count, 0, 0);
            }
        }
    }

    public void Dispose()
    {
        foreach (var m in _made.Values)
        {
            if (!m.IsValueCreated) continue;
            try { var made = m.Value.GetAwaiter().GetResult(); made.Points.Dispose(); made.Order.Dispose(); } catch (SharpGen.Runtime.SharpGenException) { } // The graphics card was gone.
        }
        foreach (var b in _figures) b.Dispose();
        foreach (var d in new IDisposable[] { _place, _cast, _near, _show, _layout, _piece }) d.Dispose();
    }
}
