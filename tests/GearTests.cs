using System.Numerics;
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

    [Fact]
    public async Task EachConsoleWithACableHasItInItsFront()
    {
        string[] without = ["gb", "gbc", "gba", "gg", "wii", "wiiu", "ps3"];
        foreach (var s in GameSystem.All)
        {
            await Showpiece.Of(s.Id);
            var pose = new GearPose(s.Id, 200, 40, 78, Lands: true);
            var port = ShowpiecePainter.Port(pose, 300, 0);
            Assert.True(port is null == without.Contains(s.Id), $"{s.Id}: {port}");
            if (port is not { } p) continue;
            // It is on the console, and the cable comes to the front, which is lower on the screen.
            Assert.True(Math.Abs(p.At.X - 200) <= 41 && p.At.Y is > 180 and < 262 && p.Way.Y > 0, $"{s.Id}: {p}");
        }
    }

    [Theory]
    [InlineData(65, 173)]
    [InlineData(1855, 1747)]
    public void TheCableLiesOnTheGroundBetweenBoth(float hands, float console)
    {
        Tip pad = new(new(hands, 1010), new(0, 1)), port = new(new(console, 1035), new(0.4f, 0.9f));
        const float floor = 1053;
        var line = Cord.Between(port, pad, floor, 1, 1);
        Assert.Equal(Cord.Most, line.Length);
        Assert.True(Vector2.Distance(new(line[0].X, line[0].Y), port.At) < 0.5f && Vector2.Distance(new(line[^1].X, line[^1].Y), pad.At) < 0.5f);
        Assert.All(line, p => Assert.True(float.IsFinite(p.X + p.Y + p.Z) && p.Y < floor && p.Z > 1));
        // Half of it ends on the way.
        var half = Cord.Between(port, pad, floor, 1, 0.5f)[^1];
        Assert.InRange(half.X, Math.Min(hands, console), Math.Max(hands, console));
    }

    [Fact]
    public void TheCableGoesFromTheOneControllerToTheOther()
    {
        Tip one = new(new(65, 1010), Vector2.UnitY), two = new(new(1855, 1010), Vector2.UnitY), port = new(new(173, 1035), Vector2.UnitY);
        var cord = new Cord();
        var now = 100.0;
        void For(double seconds, string owner, bool stands, bool lands, Func<Tip?> pad) { for (var end = now + seconds; now < end; now += 1 / 60.0) cord.Step(now, owner, stands, lands, pad()); }
        // Not before the console stands, and never without a controller.
        For(1, "ann", true, true, () => null);
        Assert.Empty(cord.Line(port, 1053, 1));
        For(0.5, "ann", false, true, () => one);
        Assert.Equal(0, cord.Reach);
        For(1, "ann", true, true, () => one);
        Assert.Equal(1, cord.Reach);
        Assert.Equal(65, cord.Line(port, 1053, 1)[^1].X, 0.5f);
        // The hands are at something else: its end lies down and is picked up again, and never jumps.
        var last = cord.Line(port, 1053, 1)[^1];
        foreach (var pad in new Tip?[] { null, one })
            for (var i = 0; i < 30; i++)
            {
                cord.Step(now += 1 / 60.0, "ann", true, true, pad);
                var next = cord.Line(port, 1053, 1)[^1];
                Assert.True((next - last).Length() < 9, $"from {last} to {next}");
                last = next;
            }
        Assert.Equal(1010, last.Y, 0.5f);
        // It is out before the console is thrown, and in the other one after that has come down.
        For(0.2, "ben", false, true, () => cord.Owner == "ann" ? one : two);
        Assert.Equal(("ben", 0f), (cord.Owner, cord.Reach));
        For(0.6, "ben", false, false, () => two);
        Assert.Equal(0, cord.Reach);
        For(1, "ben", true, true, () => two);
        Assert.Equal(1855, cord.Line(port with { At = new(1747, 1035) }, 1053, 1)[^1].X, 0.5f);
    }

    [Fact]
    public void EverybodyKeepsTheirPlaceAndHasRoomForTheConsole()
    {
        Assert.Equal([(false, 0, 0), (true, 0, 0), (false, 1, 0), (true, 1, 0), (false, 0, 1)], Crowd.Places(5, false));
        Assert.Equal([(false, 0, 0), (true, 0, 0), (false, 0, 1), (true, 0, 1), (false, 0, 2)], Crowd.Places(5, true));
        // Whoever comes later doesn't move the others either.
        for (var count = 1; count <= 9; count++) Assert.Equal(Crowd.Places(9, true)[..count], Crowd.Places(count, true));
    }

    [Fact]
    public void BothStayAtTheirSideWhenTheGameGoesOver()
    {
        Passing Of((bool, bool) one, (bool, bool)? two = null) => new(new("fox", 0), new("cat", 1), Colors.Orange, Colors.Purple, new([], 0, 0), "n64", one, two);
        Assert.Equal((true, false), Of(default).Taker);
        Assert.Equal((false, false), Of((true, false)).Taker);
        Assert.Equal((false, true), Of(default, (false, true)).Taker);
        // From one to somebody right above them it goes up.
        Spot low = new(300, 100, 200), above = low with { Up = 460 };
        var p = Of(default, (false, true));
        p.Land();
        Smooth(t => Gear.Over(p, low, above, 150, t), p.Since, p.Landing + 2.5, above, 60);
    }
}
