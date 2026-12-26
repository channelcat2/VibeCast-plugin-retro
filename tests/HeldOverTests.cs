using System.Numerics;
using System.Runtime.InteropServices;
using VibeCast.Retro.Room;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>The box of a game that runs, held over its picture.</summary>
public class HeldOverTests
{
    private sealed class None : ICovers
    {
        public void Dress(ref Thing thing, Place place, bool near) { }
        public void Dress(ref Thing thing, Bay sign) { }
        public void Label(ref Thing thing, Place place) { }
    }

    private static Models Made(string console) => Models.One(Kit.All[console]).GetAwaiter().GetResult();
    private static World Floats(Kit kit, bool alone = false)
    {
        var shelf = new Shelf([Game.Example(GameSystem.Of(kit.Id)!, Facts.Of(GameSystem.Of(kit.Id)!).Games.First().Key)]);
        var w = new World(Made(kit.Id), shelf, new None()) { Afloat = true, Alone = alone, Skin = Skin.All[0], Aspect = 16f / 9 };
        w.Look(shelf.Places[0]);
        w.Step(0.02f);
        return w;
    }

    /// <summary>Nothing jumps when it comes and when it is gone: until something is held, the screen shows exactly what it showed before.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public unsafe void TheGameLooksTheSameUntilSomethingIsHeld(bool hdr)
    {
        const int w = 640, h = 360;
        const float white = 250;
        D3D11.D3D11CreateDevice(null, DriverType.Warp, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0], out ID3D11Device? device, out ID3D11DeviceContext? context).CheckError();
        var pixels = new uint[w * h];
        // In HDR white is 250 nits, which is 0.60 of what the screen can be told.
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var (a, b, c) = ((double)x / w, (double)y / h, x / 16 + y / 16 & 1);
                pixels[y * w + x] = hdr ? 3u << 30 | (uint)(200 + 400 * a) | (uint)(200 + 400 * a * (1 - 0.1 * b)) << 10 | (uint)(200 + 400 * a) << 20 : 0xFF000000 | (uint)(255 * a) << 16 | (uint)(255 * b) << 8 | (uint)(c * 200);
            }
        var still = new Still(MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray(), w, h, hdr);
        var world = Floats(Kit.All["snes"]);
        using (var r = new Renderer(device!, context!, one: true))
        using (var behind = HeldScene.Light(device!, context!, still, white))
        using (var target = new Sheet(device!, w, h, hdr ? Format.R10G10B10A2_UNorm : Format.B8G8R8A8_UNorm))
        using (var read = device!.CreateTexture2D(new Texture2DDescription(target.Texture.Description.Format, w, h, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read)))
        {
            Made("snes").Give(r);
            var (things, motes) = (new List<Thing>(), new List<Mote>());
            uint[] Shot()
            {
                world.Show(things, motes);
                for (var i = 0; i < 2; i++) r.Draw(target.Target, w, h, 1, world.Camera(), world.Screen(), world.Dark, things, motes, [], behind, hdr, white, 0, world.Room, 1 / 60f, world.Dim, world.Dim / 0.72f);
                context!.CopyResource(read, target.Texture);
                var map = context.Map(read, 0, MapMode.Read);
                var all = new uint[w * h];
                for (var y = 0; y < h; y++) new ReadOnlySpan<uint>((byte*)map.DataPointer + y * map.RowPitch, w).CopyTo(all.AsSpan(y * w));
                context.Unmap(read, 0);
                return all;
            }
            int Worst(uint[] a)
            {
                var (worst, bits) = (0, hdr ? 10 : 8);
                for (var i = 0; i < a.Length; i++) for (var c = 0; c < 3; c++) worst = Math.Max(worst, Math.Abs((int)(a[i] >> c * bits & (1u << bits) - 1) - (int)(pixels[i] >> c * bits & (1u << bits) - 1)));
                return worst;
            }
            Assert.Empty(Shown());
            Assert.InRange(Worst(Shot()), 0, hdr ? 6 : 3);
            world.Hold(new Holding(Wish.Box).Now);
            for (var i = 0; i < 300; i++) world.Step(0.02f);
            Assert.NotEmpty(Shown());
            Assert.True(Worst(Shot()) > 40); // The box is there, and the game is darker.
            world.Hold(null);
            for (var i = 0; i < 300; i++) world.Step(0.02f);
            Assert.Empty(Shown());
            Assert.InRange(Worst(Shot()), 0, hdr ? 6 : 3);
            List<Thing> Shown() { world.Show(things, motes); return things; }
        }
        context!.Dispose();
        device!.Dispose();
    }

    public static TheoryData<string> Consoles => [.. Kit.All.Keys];

    /// <summary>It comes from below the screen and goes there again, with its manual out of it, for every console and on every screen.</summary>
    [Theory]
    [MemberData(nameof(Consoles))]
    public void ItComesFromBelowAndGoesBelow(string console)
    {
        var w = Floats(Kit.All[console]);
        foreach (var aspect in new[] { 16f / 9, 32f / 9 })
        {
            w.Aspect = aspect;
            var (things, motes) = (new List<Thing>(), new List<Mote>());
            float Top()
            {
                w.Show(things, motes);
                var eye = w.Camera();
                var see = Matrix4x4.CreateLookAt(eye.At, eye.To, Vector3.UnitY);
                var half = w.Shelf.Places[0].Kit.Box / 2;
                return things.Count == 0 ? float.NegativeInfinity : (from t in things from i in Enumerable.Range(0, 8)
                    let p = Vector3.Transform(Vector3.Transform(new(i % 2 * 2 * half.X - half.X, i / 2 % 2 * 2 * half.Y - half.Y, i / 4 * 2 * half.Z - half.Z), t.At), see) select p.Y / -p.Z / eye.Lens).Max();
            }
            w.Hold(new Holding(Wish.Box).Now);
            w.Step(1 / 240f);
            Assert.InRange(Top(), float.NegativeInfinity, -0.9f);
            for (var i = 0; i < 600; i++) w.Step(1 / 120f);
            Assert.InRange(Top(), 0.3f, 1.6f);
            // The manual is out of it, and all of that goes at once.
            var reads = new Holding(Wish.Manual);
            reads.Bring(12, 0.7);
            w.Hold(reads.Now);
            for (var i = 0; i < 1200; i++) w.Step(1 / 120f);
            Assert.True(w.M >= 1);
            w.Hold(null);
            var (steps, last) = (0, 0f);
            for (; !w.Free && steps < 2000; steps++) { last = Top(); w.Step(1 / 120f); }
            Assert.InRange(steps, 30, 480);
            Assert.InRange(last, float.NegativeInfinity, -0.8f);
            Assert.Empty(Nothing());
            List<Thing> Nothing() { w.Show(things, motes); return things; }
        }
    }

    /// <summary>A guide has no box around it.</summary>
    [Fact]
    public void AGuideComesAlone()
    {
        var w = Floats(Kit.All["nes"], alone: true);
        var reads = new Holding(Wish.Manual);
        reads.Bring(12, 0.7);
        w.Hold(reads.Now);
        for (var i = 0; i < 600; i++) w.Step(1 / 120f);
        var (things, motes) = (new List<Thing>(), new List<Mote>());
        w.Show(things, motes);
        Assert.NotEmpty(things);
        Assert.DoesNotContain(things, t => t.Shape == Made("nes").Kits["nes"].Closed);
        w.Hold(null);
        for (var i = 0; i < 600; i++) w.Step(1 / 120f);
        w.Show(things, motes);
        Assert.Empty(things);
    }

    [Fact]
    public void AStillGetsBlackBesideItOnAWiderScreen()
    {
        var still = new Still([.. Enumerable.Repeat((byte)9, 4 * 2 * 4)], 4, 2, false);
        Assert.Same(still, still.Wide(2));
        var wide = still.Wide(4);
        Assert.Equal(8, wide.Width);
        Assert.Equal([0, 0, 9, 9, 9, 9, 0, 0], Enumerable.Range(0, 8).Select(x => (int)wide.Pixels[(8 + x) * 4]));
    }
}
