using Xunit;
using VibeCast.Retro.Far;
using VibeCast.Retro.Room;
using System.Runtime.InteropServices;
using System.Windows.Media;
using Vortice.Direct3D;
using Vortice.Direct3D11;

namespace VibeCast.Retro.Tests;

/// <summary>The console beside whoever runs a shared game.</summary>
public class GearTests
{
    private static readonly Spot Left = new(110, 30, 70), Right = new(1810, 30, 70);

    [Fact]
    public async Task EachConsoleCanStandBesideSomebody()
    {
        var made = await Task.WhenAll(GameSystem.All.Select(async s => (s.Id, Piece: await Showpiece.Of(s.Id))));
        D3D11.D3D11CreateDevice(null, DriverType.Warp, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0], out ID3D11Device? device, out ID3D11DeviceContext? context).CheckError();
        using (device)
        using (context)
        using (var painter = new ShowpiecePainter(device!, context!))
            foreach (var (id, piece) in made)
            {
                Assert.True(piece is not null, $"{id} has no model");
                Assert.True(await ShowpiecePainter.Ready(id));
                Assert.All(piece!.Corners, c => Assert.True(float.IsFinite(c.At.LengthSquared()) && float.IsFinite(c.Normal.LengthSquared())));
                Assert.True(painter.Draw(new(id, 100, 30, 70), 1), id);
                var part = Seen(device!, context!, painter);
                Assert.True(part is > 0.03 and < 0.6, $"{id} fills {part:0.000} of its picture");
            }
    }

    /// <summary>How much of the last picture is not empty. Nothing may touch its edge, where it would be cut off.</summary>
    private static double Seen(ID3D11Device device, ID3D11DeviceContext context, ShowpiecePainter painter)
    {
        var side = painter.Side;
        var how = painter.Flat!.Description with { Usage = ResourceUsage.Staging, BindFlags = BindFlags.None, CPUAccessFlags = CpuAccessFlags.Read };
        using var copy = device.CreateTexture2D(how);
        context.CopyResource(copy, painter.Flat);
        var map = context.Map(copy, 0, MapMode.Read);
        var (row, full) = (new byte[side * 4], 0);
        for (var y = 0; y < side; y++)
        {
            Marshal.Copy(map.DataPointer + y * (int)map.RowPitch, row, 0, row.Length);
            for (var x = 0; x < side; x++)
            {
                if (row[x * 4 + 3] == 0) continue;
                full++;
                Assert.False(x == 0 || y == 0 || x == side - 1 || y == side - 1, "cut off");
            }
        }
        context.Unmap(copy, 0);
        return full / (double)(side * side);
    }

    /// <summary>It never jumps from one picture to the next, and stands still and upright at the end.</summary>
    private static void Smooth(Func<double, GearPose> at, double from, double to, Spot end, double fastest)
    {
        GearPose? last = null;
        for (var t = from; t <= to; t += 1 / 240.0)
        {
            var p = at(t);
            Assert.True(float.IsFinite(p.X + p.Up + p.Size + p.Yaw + p.Roll + p.Tall) && p.Size > 0 && p.Tall is > 0.5f and < 1.5f, $"{p} at {t - from}");
            if (last is { } l && l.Console == p.Console) Assert.True(Math.Abs(p.X - l.X) + Math.Abs(p.Up - l.Up) < fastest, $"from {l} to {p} at {t - from}");
            last = p;
        }
        Assert.Equal(end.X, last!.Value.X, 1f);
        Assert.Equal(end.Up, last.Value.Up, 1f);
        Assert.Equal(end.Size, last.Value.Size, 1f);
        var turned = Math.Abs(last.Value.Roll) % Math.Tau;
        Assert.True(Math.Min(turned, Math.Tau - turned) < 0.02, $"{turned}");
        Assert.Equal(1, last.Value.Tall, 0.02f);
    }

    [Fact]
    public void ItGoesFromOneToTheOther()
    {
        var thrown = new Gear("snes", "ben", Right, Left, null, 100);
        Assert.Equal((Left.X, Left.Up), (thrown.Now(100).X, thrown.Now(100).Up));
        Assert.True(thrown.Moving(100.5));
        Assert.False(thrown.Moving(103));
        Smooth(thrown.Now, 100, 103, Right, 20);
        Smooth(new Gear("snes", "ann", Left, null, null, 100).Now, 100, 103, Left, 20);
    }

    [Fact]
    public void AnotherConsoleTakesThePlaceOfTheLast()
    {
        var gear = new Gear("snes", "ann", Left, Left, "nes", 100);
        Assert.Equal("nes", gear.Now(100).Console);
        Assert.Equal("snes", gear.Now(103).Console);
        Smooth(gear.Now, 100, 103, Left, 20);
        // One that was there all along just stands.
        var still = new Gear("snes", "ann", Left, Left, null, Gear.Long);
        Assert.False(still.Moving(5));
        Smooth(still.Now, 5, 6, Left, 0.01);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1.7)]
    [InlineData(6.3)]
    public void WhoeverTakesOverCatchesIt(double later)
    {
        var p = new Passing(new("fox", 0), new("cat", 1), Colors.Orange, Colors.Purple, new([], 0, 0), "n64");
        Spot from = new(300, 100, 400), to = new(1600, 100, 400);
        // Land takes the time by the clock, so the game is there at once and the later ones are only looked at.
        Assert.Equal((from.X, from.Up), (Gear.Over(p, from, to, 500, p.Since).X, Gear.Over(p, from, to, 500, p.Since).Up));
        if (later == 0) p.Land();
        else for (var t = p.Since; t < p.Since + later; t += 0.05) Assert.InRange(Gear.Over(p, from, to, 500, t).X, from.X - 1, to.X - 1);
        Smooth(t => Gear.Over(p, from, to, 500, t), p.Since, p.Landing + 2.5, to, 60);
        // The picture stays back until it is caught.
        Assert.Equal(1, p.Out(p.Landing + Passing.Catch), 0.001f);
        Assert.True(p.Over(p.Landing + 2.5));
    }
}
