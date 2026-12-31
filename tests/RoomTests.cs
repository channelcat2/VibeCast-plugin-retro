using System.IO;
using System.Numerics;
using VibeCast.Core;
using VibeCast.Retro.Room;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Xunit;
using static VibeCast.Retro.Tests.RoomTests;

namespace VibeCast.Retro.Tests;

public sealed class RoomTests
{
    internal static List<Game> Games(int each) =>
        [.. GameSystem.All.Where(s => Kit.All.ContainsKey(s.Id)).SelectMany(s => Facts.Of(s).Games.Keys.Take(each).Select(crc => Game.Example(s, crc)))];

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(150)]
    public void EveryGameHasItsPlaceAndCanBeReached(int each)
    {
        var games = Games(each);
        var shelf = new Shelf(games);
        Assert.Equal(games.Select(g => g.Id).Distinct().Order(), shelf.Places.Select(p => p.Game.Id).Distinct().Order());
        Assert.Equal(shelf.Places.Count, shelf.Places.Select(p => (p.Bay, p.Row, p.Column)).Distinct().Count());
        var seen = new HashSet<Place> { shelf.Places[0] };
        var next = new Queue<Place>(seen);
        while (next.TryDequeue(out var p))
            foreach (var way in new[] { Nav.Left, Nav.Right, Nav.Up, Nav.Down, Nav.PageUp, Nav.PageDown })
                if (shelf.Next(p, way) is var n && seen.Add(n)) next.Enqueue(n);
        Assert.Equal(shelf.Places.Count, seen.Count);
    }

    /// <summary>In every look the shelf stands still, whatever the time and wherever somebody goes, and so does the room. Only a tower turns, on its place, before a camera that stays.</summary>
    [Fact]
    public void NothingRollsAlong()
    {
        foreach (var skin in Skin.All)
        {
            var shelf = new Shelf(Games(60), showcase: skin.Showcase);
            var world = new World(null!, shelf, null!) { Wide = 0, Life = 0, Skin = skin };
            var (at, turns) = (shelf.Places[0], skin.Rooms[0].Rack.Turns);
            world.Look(at);
            void Wait(float seconds) { for (var t = 0f; t < seconds; t += 1 / 60f) world.Step(1 / 60f); }
            Wait(3);
            world.Life = 1;
            var other = shelf.Next(shelf.Next(at, Nav.Right), Nav.Right);
            var (home, eye) = (world.Box(other), world.Camera());
            Wait(5);
            Assert.Equal(home, world.Box(other));
            for (var i = 0; i < 60; i++)
            {
                world.Look(at = shelf.Next(at, i % 5 == 4 ? Nav.PageDown : i % 7 == 6 ? Nav.Down : Nav.Right));
                for (var k = 0; k < 9; k++)
                {
                    world.Step(1 / 60f);
                    if (turns) { Assert.Equal(0, world.Slid); Assert.InRange(MathF.Abs(world.Camera().At.X - eye.At.X), 0, 0.01f); }
                    else Assert.All(shelf.Places.Where(p => p.Index % 17 == 3 && !ReferenceEquals(p, at)), p => Assert.InRange(MathF.Abs(world.Box(p).At.Y - p.At.Y), 0, 0.15f));
                }
                if (turns) continue;
                var far = shelf.Places[(at.Index + shelf.Places.Count / 2) % shelf.Places.Count];
                Assert.InRange(MathF.Abs(world.Box(far).At.X + world.Past - far.At.X), 0, 0.06f);
            }
            Wait(4);
            Assert.InRange(MathF.Abs(world.Box(at).At.X - world.Camera().At.X), 0, 0.55f);
            // The one in the middle is found where it is seen.
            var seen = world.Camera();
            var to = world.Box(at).At - seen.At;
            Assert.True(to.Z < 0 && MathF.Abs(to.X) < -to.Z);
        }
    }

    /// <summary>
    /// However far a leap goes, it takes about as long. What is in sight never changes its place in a moment: from one picture to the next every box goes as far as
    /// the others, also when somebody leaps on or back before the end, and at the end the wall is whole and in its order.
    /// </summary>
    [Theory]
    [MemberData(nameof(RoomShelfTests.Looks), MemberType = typeof(RoomShelfTests))]
    public void EveryLeapIsAsShort(string look)
    {
        var skin = Skin.Of(look);
        foreach (var aspect in new[] { 16f / 9, 32f / 9 })
        {
            var shelf = new Shelf(Games(40), showcase: skin.Showcase);
            var world = new World(null!, shelf, null!) { Wide = 0, Life = 0, Aspect = aspect, Skin = skin };
            world.Look(shelf.Places[0]);
            for (var i = 0; i < 400; i++) world.Step(1 / 60f);
            var wide = 1.22f * World.Lens * aspect;
            float From(Place p) => world.Box(p).At.X - world.LooksAt;
            float Take(Place to, float most = 2)
            {
                var way = new List<float>();
                var (before, went) = (world.Wall(wide + 1).ToList(), world.Went);
                world.Look(to);
                for (var t = 0f; t < most; t += 1 / 120f)
                {
                    world.Step(1 / 120f);
                    var (now, on) = (world.Wall(wide + 1).ToList(), world.Went - went);
                    Assert.InRange(MathF.Abs(on), 0, 24.1f / 120);
                    Assert.Contains(now, b => MathF.Abs(b.X) < Plan.BayStep);
                    foreach (var (bay, x) in now)
                        if (MathF.Abs(x) < wide + Plan.BayStep / 2) Assert.True(before.Any(b => b.Bay == bay && MathF.Abs(b.X - x - on) < 0.004f), $"{bay} came out of nowhere at {x}, {t} s after a leap to {to.Index}");
                    (before, went) = (now, world.Went);
                    way.Add(went);
                }
                // When it was nearly there for good.
                return (way.FindLastIndex(w => MathF.Abs(w - way[^1]) > 0.05f) + 2) / 120f;
            }
            var chance = new Random(5);
            var times = new List<float>();
            foreach (var far in new[] { 600, 60, shelf.Places.Count - 1, 3, 400, 0, 500 })
            {
                times.Add(Take(shelf.Places[Math.Min(far, shelf.Places.Count - 1)]));
                for (var i = 0; i < 300; i++) world.Step(1 / 60f);
                Assert.False(world.Leaping);
                Assert.All(shelf.Places.Where(p => p.Bay == world.Focus!.Bay && p != world.Focus), p => Assert.InRange(MathF.Abs(world.Box(p).At.X - world.Box(world.Focus!).At.X), 0, 1.1f));
            }
            Assert.All(times, t => Assert.InRange(t, 0.1f, 0.75f));
            // Many in a row, on and back, end at the last.
            for (var i = 0; i < 40; i++) Take(shelf.Places[i % 5 == 4 ? 0 : chance.Next(shelf.Places.Count)], 0.02f + 0.3f * chance.NextSingle());
            Take(shelf.Places[500]);
            for (var i = 0; i < 400; i++) world.Step(1 / 60f);
            Assert.InRange(MathF.Abs(From(shelf.Places[500])), 0, 0.12f);
        }
    }

    /// <summary>The look that is used is made first, and all others come to it. Then every room has what it needs.</summary>
    [Fact]
    public void TheOtherLooksComeLater()
    {
        var t = new Thread(() => Look()) { IsBackground = true };
        Exception? wrong = null;
        void Look()
        {
            try
            {
                var models = AllModels.Ready(m => Assert.True(m.Has(Skin.Of("sea")) && m.Kits.Count == Kit.All.Count)).GetAwaiter().GetResult();
                Assert.All(Skin.All, s => Assert.True(models.Has(s)));
                Assert.All(models.Rooms.Values, r => Assert.True(r.Table >= 0 && r.Tv >= 0 && r.Bays.Count > 0));
                Assert.False(models.More);
                ScreensOfTheirOwn(models);
            }
            catch (Exception e) { wrong = e; }
        }
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        Assert.Null(wrong);
    }

    private sealed class NoCovers : ICovers
    {
        public void Dress(ref Thing thing, Place place, bool near) { }
        public void Dress(ref Thing thing, Bay sign) { }
        public void Label(ref Thing thing, Place place) { }
    }

    /// <summary>In every look: one glass has the picture, the television is gone where a console brings its own, and nothing of the desk is left around a machine on the floor.</summary>
    private static void ScreensOfTheirOwn(Models models)
    {
        var shelf = new Shelf(Games(3));
        foreach (var skin in Skin.All)
            foreach (var id in new[] { "snes", "gb", "dos", "mac", "arcade" })
            {
                var world = new World(models, shelf, new NoCovers()) { Skin = skin, Wide = 0, Life = 0 };
                world.Look(shelf.Places.First(p => p.Kit.Id == id));
                for (var i = 0; i < 300; i++) world.Step(1 / 60f);
                world.T = world.End;
                var (things, motes) = (new List<Thing>(), new List<Mote>());
                world.Show(things, motes, true);
                var (kit, room) = (Kit.All[id], models.Rooms[skin.For(Kit.All[id])]);
                Assert.Single(things, t => t.Screen);
                Assert.Equal(kit.Brings ? 0 : 1, things.Count(t => t.Shape == room.Tv));
                Assert.Equal(kit.Stands ? 0 : 1, things.Count(t => t.Shape == room.Table));
                if (kit.Stands) Assert.All(room.Props.Where(p => p.Desk), p => Assert.DoesNotContain(things, t => t.Shape == p.Shape && room.Props.All(q => q.Desk || q.Shape != p.Shape)));
                // Every other look has a seat before its desk.
                if (skin != Skin.All[0]) Assert.Contains(room.Props, p => p.Desk && p.Prop.At.Translation.Z > 0.5f);
            }
    }

    [Fact]
    public void TheRoomAndTheGameTakeTurns()
    {
        var lent = new Lent(null!);
        var woken = 0;
        lent.Bind(() => woken++);
        Assert.True(lent.Look());
        lent.ToGame();
        Assert.False(lent.Room);
        Assert.False(lent.Look());
        // The room asks, but only gets the screen when the game has looked: it may be drawing.
        lent.Ask();
        Assert.False(lent.Room);
        Assert.True(lent.Look());
        Assert.True(lent.Room);
        Assert.Equal(2, woken);
        // A game that stops gives it back in any case.
        lent.ToGame();
        lent.End();
        Assert.True(lent.Room);
    }

    /// <summary>Puts a picture on a target of the same size.</summary>
    private sealed class Copies : VideoFilter
    {
        public override string Id => "copies";
        public override string Name => "Copies";
        public override string Help => "";
        public override IFilterPass Create(nint device) => new Pass();
        private sealed class Pass : IFilterPass
        {
            public void Draw(in FilterFrame frame, IReadOnlyDictionary<string, double> values)
            {
                ID3D11DeviceContext context = new(frame.Context);
                using var from = new ID3D11ShaderResourceView(frame.Source).Resource.QueryInterface<ID3D11Texture2D>();
                // Through memory, for one without a fourth byte can't be copied onto one that has it.
                using var read = from.Device.CreateTexture2D(new Texture2DDescription(from.Description.Format, from.Description.Width, from.Description.Height, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
                context.CopyResource(read, from);
                var map = context.Map(read, 0, MapMode.Read);
                context.UpdateSubresource(new ID3D11RenderTargetView(frame.Target).Resource, 0, null, map.DataPointer, map.RowPitch, 0);
                context.Unmap(read, 0);
            }
            public void Dispose() { }
        }
    }

    /// <summary>What an emulator's program leaves on a graphics card for others, made on a device of its own.</summary>
    private sealed class Left : IDisposable
    {
        private readonly ID3D11Device _device;
        private readonly ID3D11DeviceContext _context;
        private readonly ID3D11Texture2D _picture;
        private readonly ID3D11RenderTargetView _target;
        public IDXGIKeyedMutex Turn { get; }
        public nint Place { get; }
        public Left(int w, int h, DriverType card = DriverType.Hardware, Format format = Format.B8G8R8A8_UNorm)
        {
            D3D11.D3D11CreateDevice(null, card, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0], out ID3D11Device device, out ID3D11DeviceContext context).CheckError();
            (_device, _context) = (device, context);
            _picture = device.CreateTexture2D(new Texture2DDescription(format, (uint)w, (uint)h, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget, miscFlags: ResourceOptionFlags.SharedKeyedMutex));
            _target = device.CreateRenderTargetView(_picture);
            Turn = _picture.QueryInterface<IDXGIKeyedMutex>();
            using var shared = _picture.QueryInterface<IDXGIResource>();
            Place = shared.SharedHandle;
        }
        public void Paint(float r, float g, float b) { Turn.AcquireSync(0, 1000); _context.ClearRenderTargetView(_target, new(r, g, b, 0)); Turn.ReleaseSync(0); _context.Flush(); }
        public void Dispose() { Turn.Dispose(); _target.Dispose(); _picture.Dispose(); _context.ClearState(); _context.Flush(); _context.Dispose(); _device.Dispose(); }
    }

    private static async Task<(int B, int G, int R)> Middle(Stage stage)
    {
        var wanted = stage.Wanted = new();
        Assert.True(stage.Show(new(new Copies(), new Dictionary<string, double>(), "tv", 200), 4 / 3f, 0, 0));
        var still = Assert.IsType<Still>(await wanted.Task);
        var at = (still.Height / 2 * still.Width + still.Width / 2) * 4;
        return (still.Pixels[at], still.Pixels[at + 1], still.Pixels[at + 2]);
    }

    private static byte[] Blue(int w, int h) => [.. Enumerable.Range(0, w * h).SelectMany(_ => new byte[] { 255, 0, 0, 255 })];

    /// <summary>The size changes, a party begins, which needs them in memory, and ends, the emulator goes, and the graphics card is lost.</summary>
    [Fact]
    public async Task PicturesOnTheGraphicsCardChangeAndGo()
    {
        using var window = new TakeOverTests.Unseen(320, 240);
        using var stage = new Stage(window.Handle, false, true);
        var lent = new Lent(stage);
        void Give(Left from, int w, int h) => lent.Give(from.Place, w, h, 4 / 3f, h, default);
        using (var small = new Left(160, 120)) { small.Paint(1, 0, 0); Give(small, 160, 120); Assert.True(lent.Take(out _)); }
        var game = new Left(320, 240);
        game.Paint(0, 1, 0);
        Give(game, 320, 240);
        Assert.True(lent.Take(out _));
        Assert.Equal((0, 255, 0), await Middle(stage));
        lent.Give(Blue(320, 240), 320, 240, 4 / 3f, 240, default);
        Assert.True(lent.Take(out _));
        Assert.Equal((255, 0, 0), await Middle(stage));
        game.Paint(1, 0, 0);
        Give(game, 320, 240);
        Assert.True(lent.Take(out _));
        Assert.Equal((0, 0, 255), await Middle(stage));
        // Its program is gone, and the room still shows its last picture while the camera goes back.
        game.Dispose();
        Assert.True(lent.Take(out _, true));
        Assert.Equal((0, 0, 255), await Middle(stage));
        Assert.False(lent.Refuses);
        // A new stage has never seen it, so it can't be had there any more. Nothing breaks.
        using var other = new TakeOverTests.Unseen(320, 240);
        using var next = new Stage(other.Handle, false, true);
        using var fresh = new Left(320, 240);
        fresh.Paint(0, 1, 0);
        lent.Stage = next;
        Give(fresh, 320, 240);
        Assert.True(lent.Take(out _));
        Assert.Equal((0, 255, 0), await Middle(next));
    }

    /// <summary>The emulator draws on another graphics card than the room. Here the other one is Windows itself.</summary>
    [Fact]
    public async Task APictureOnAnotherGraphicsCardComesThroughMemory()
    {
        using var window = new TakeOverTests.Unseen(320, 240);
        using var stage = new Stage(window.Handle, false, true);
        var lent = new Lent(stage);
        using var there = new Left(320, 240, DriverType.Warp);
        there.Paint(1, 0, 0);
        lent.Give(there.Place, 320, 240, 4 / 3f, 240, default);
        Assert.False(lent.Take(out _));
        Assert.True(lent.Refuses);
        lent.Give(Blue(320, 240), 320, 240, 4 / 3f, 240, default);
        Assert.True(lent.Take(out _));
        Assert.Equal((255, 0, 0), await Middle(stage));
    }

    /// <summary>An emulator that hangs while it has the picture doesn't hold up the room.</summary>
    [Fact]
    public async Task APictureThatIsNeverGivenBackComesThroughMemory()
    {
        using var window = new TakeOverTests.Unseen(320, 240);
        using var stage = new Stage(window.Handle, false, true);
        var lent = new Lent(stage);
        using var game = new Left(320, 240);
        game.Paint(1, 0, 0);
        game.Turn.AcquireSync(0, 1000);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        lent.Give(game.Place, 320, 240, 4 / 3f, 240, default);
        Assert.False(lent.Take(out _));
        Assert.InRange(watch.ElapsedMilliseconds, 50, 1000);
        Assert.True(lent.Refuses);
        game.Turn.ReleaseSync(0);
        lent.Give(Blue(320, 240), 320, 240, 4 / 3f, 240, default);
        Assert.True(lent.Take(out _));
        Assert.Equal((255, 0, 0), await Middle(stage));
    }

    /// <summary>The program of an emulator has a device of its own, and its picture reaches the television of the room without coming through memory.</summary>
    [Fact]
    public async Task TheRoomShowsAPictureThatStaysOnTheGraphicsCard()
    {
        using var window = new TakeOverTests.Unseen(320, 240);
        using var stage = new Stage(window.Handle, false, true);
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0], out ID3D11Device device, out ID3D11DeviceContext context).CheckError();
        using var _ = device;
        using var __ = context;
        using var picture = device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, 320, 240, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget, miscFlags: ResourceOptionFlags.SharedKeyedMutex));
        using var target = device.CreateRenderTargetView(picture);
        using var turn = picture.QueryInterface<IDXGIKeyedMutex>();
        using var shared = picture.QueryInterface<IDXGIResource>();
        void Paint(float r, float g, float b) { turn.AcquireSync(0, 1000); context.ClearRenderTargetView(target, new(r, g, b, 1)); turn.ReleaseSync(0); context.Flush(); }
        async Task<(int B, int G, int R)> Seen()
        {
            var wanted = stage.Wanted = new();
            Assert.True(stage.Show(new(new Copies(), new Dictionary<string, double>(), "tv", 200), 4 / 3f, 0, 0));
            var still = Assert.IsType<Still>(await wanted.Task);
            var at = (still.Height / 2 * still.Width + still.Width / 2) * 4;
            return (still.Pixels[at], still.Pixels[at + 1], still.Pixels[at + 2]);
        }
        var lent = new Lent(stage);
        Paint(1, 0, 0);
        lent.Give(shared.SharedHandle, 320, 240, 4 / 3f, 240, default);
        Assert.True(lent.Take(out var aspect));
        Assert.Equal(4 / 3f, aspect);
        Assert.Equal((0, 0, 255), await Seen());
        Assert.False(lent.Take(out aspect)); // Nothing new.
        Paint(0, 1, 0);
        lent.Give(shared.SharedHandle, 320, 240, 4 / 3f, 240, default);
        Assert.True(lent.Take(out aspect));
        Assert.Equal((0, 255, 0), await Seen());
        Assert.False(lent.Refuses);
        // One that can't be had there: the last one stays, and from then on they come through memory.
        lent.Give(0x7FFFFFF0, 320, 240, 4 / 3f, 240, default);
        Assert.False(lent.Take(out aspect));
        Assert.True(lent.Refuses);
        Assert.Equal((0, 255, 0), await Seen());
        lent.Give([.. Enumerable.Range(0, 320 * 240).SelectMany(_ => new byte[] { 255, 0, 0, 255 })], 320, 240, 4 / 3f, 240, default);
        Assert.True(lent.Take(out aspect));
        Assert.Equal((255, 0, 0), await Seen());
    }

    /// <summary>
    /// The wall changes while somebody looks at it: a game was played and comes first now, or became a favourite, or is none any more. The camera and
    /// the box in focus go on from where they are, and end up at the place of the game.
    /// </summary>
    [Theory]
    [InlineData("played")]
    [InlineData("first ever played")]
    [InlineData("favourite")]
    [InlineData("first favourite")]
    [InlineData("no favourite")]
    [InlineData("no favourite at all")]
    public void TheWallChangesWithoutAJump(string what)
    {
        var games = Games(60);
        var some = games.Where((_, i) => i % 41 == 5).Take(9).ToList();
        var (lately, stars) = (what is "first ever played" ? [] : some.ToList(), what is "first favourite" ? [] : what is "no favourite at all" ? [some[2]] : some.Skip(1).Take(6).ToList());
        var shelf = new Shelf(games, lately, stars);
        var world = new World(null!, shelf, null!) { Wide = 0, Life = 0 };
        var from = what switch { "played" => shelf.Find(some[7].Id, Section.Lately)!, "favourite" => shelf.Find(some[8].Id, Section.Lately)!, "no favourite" or "no favourite at all" => shelf.Find(some[2].Id, Section.Favourites)!, _ => shelf.Places.Where(p => !p.Prized).ElementAt(70) };
        world.Look(from);
        for (var i = 0; i < 900; i++) world.Step(1 / 60f);
        var (eye, box) = (world.Camera(), world.Box(from).At);
        switch (what)
        {
            case "played": lately.Remove(from.Game); lately.Insert(0, from.Game); break;
            case "first ever played": lately.Add(from.Game); break;
            case "favourite" or "first favourite": stars.Insert(0, from.Game); break;
            default: stars.Remove(from.Game); break;
        }
        var next = new Shelf(games, lately, stars);
        var to = next.Again(from)!;
        world.Change(next);
        world.Look(to);
        // Where another part came in front of this one or went, everything moves by whole parts, which nobody can tell.
        float Off(float a, float b) => Math.Abs(a - b - MathF.Round((a - b) / Plan.BayStep) * Plan.BayStep);
        Assert.InRange(Off(world.Camera().At.X, eye.At.X), 0, 0.002f);
        Assert.InRange(Math.Abs(world.Camera().At.Y - eye.At.Y), 0, 0.002f);
        if (to.Game.Id == from.Game.Id && to.Section == from.Section) Assert.InRange(Vector2.Distance(new(Off(world.Box(to).At.X, box.X), world.Box(to).At.Y), new(0, box.Y)), 0, 0.30f);
        var last = world.Camera().At;
        for (var i = 0; i < 1200; i++)
        {
            world.Step(1 / 120f);
            Assert.InRange(Vector3.Distance(world.Camera().At, last), 0, 0.08f);
            last = world.Camera().At;
        }
        var fresh = new World(null!, next, null!) { Wide = 0, Life = 0 };
        fresh.Look(to);
        for (var i = 0; i < 1200; i++) fresh.Step(1 / 120f);
        Assert.InRange(Vector3.Distance(fresh.Camera().At, last), 0, 0.002f);
    }

    /// <summary>The whole way from the shelf into the console, for every console: nothing jumps, and whoever leaves finds everything where it is.</summary>
    [Fact]
    public void TheWayIntoTheConsoleIsSmooth()
    {
        var shelf = new Shelf(Games(40));
        foreach (var place in shelf.Places.GroupBy(p => p.Kit).Select(g => g.ElementAt(g.Count() / 2)))
            foreach (var blow in new[] { false, true })
            {
                var world = new World(null!, shelf, null!) { Wide = 0, Life = 0 };
                world.Look(place);
                for (var i = 0; i < 600; i++) world.Step(1 / 60f);
                world.Blow = blow;
                var (eye, box, game) = (world.Camera().At, world.Box(place).At, world.Media(place).At);
                for (world.T = 0; world.T < world.End; world.T += 1 / 240f)
                {
                    var now = (Eye: world.Camera().At, Box: world.Box(place).At, Game: world.Media(place).At);
                    var most = Math.Max(Vector3.Distance(now.Eye, eye), Math.Max(Vector3.Distance(now.Box, box), Vector3.Distance(now.Game, game)));
                    Assert.True(most < 0.034f, $"{place.Kit.Id} at {world.T:0.00}, {(blow ? "blown" : "not blown")}: {most:0.000}");
                    (eye, box, game) = now;
                }
                world.T = world.End;
                (eye, game) = (world.Camera().At, world.Media(place).At);
                world.Blow = false;
                Assert.Equal(world.End, world.T, 3);
                Assert.InRange(Vector3.Distance(world.Camera().At, eye) + Vector3.Distance(world.Media(place).At, game), 0, 0.001f);
            }
    }

    /// <summary>A game that is put away goes home calmly, 1.3 times as long as at the speed it once had, and slows down before its shelf. Not when somebody is in a hurry.</summary>
    [Fact]
    public void AGamePutAwaySettlesSoftly()
    {
        var shelf = new Shelf(Games(40));
        foreach (var place in shelf.Places.GroupBy(p => p.Kit).Select(g => g.ElementAt(g.Count() / 2)))
        {
            var world = new World(null!, shelf, null!) { Wide = 0, Life = 0 };
            world.Look(place);
            for (var i = 0; i < 600; i++) world.Step(1 / 60f);
            // As the room does it, 120 times a second. How long it takes, and how far the box still is from its place 0.1 seconds before the end.
            (float Took, float Left) Run(Func<float, float> speed)
            {
                var (t, rate, seen) = (world.End, 0.5f, new List<Vector3>());
                while (t > 0)
                {
                    rate += (speed(t) - rate) * 9 / 120;
                    world.T = t = Math.Max(0, t - rate / 120);
                    seen.Add(world.Box(place).At);
                }
                return (seen.Count / 120f, Vector3.Distance(seen[^13], seen[^1]));
            }
            var (even, soft, hurried) = (Run(_ => World.Homewards), Run(t => World.Homeward(t, false)), Run(t => World.Homeward(t, true)));
            var once = Run(t => World.Homeward(t, false) * 1.3f);
            Assert.InRange(soft.Took / once.Took, 1.27f, 1.33f);
            Assert.InRange(soft.Left, 0, even.Left * 0.6f);
            Assert.InRange(soft.Took - even.Took, 0.03f, 0.25f);
            Assert.True(hurried.Took < once.Took);
        }
    }

    /// <summary>From every line of the shelf, down to the lowest: the box is above the words, and never behind the table on its way.</summary>
    [Fact]
    public void TheBoxIsAlwaysInSight()
    {
        var shelf = new Shelf(Games(230));
        var world = new World(null!, shelf, null!) { Wide = 0, Life = 0 };
        var bad = new List<string>();
        foreach (var place in shelf.Places.GroupBy(p => (p.Kit, p.Bay, p.Row)).Select(g => g.Skip(g.Count() / 2).First()))
        {
            world.T = 0;
            world.Look(place);
            for (var i = 0; i < 400; i++) world.Step(0.02f);
            for (var t = 0f; t <= World.Arrive; t += 0.05f)
            {
                world.T = t;
                world.Step(0.0001f);
                var eye = world.Camera();
                var box = world.Box(place).At;
                var z = Vector3.Normalize(eye.To - eye.At);
                var right = Vector3.Normalize(Vector3.Cross(z, Vector3.UnitY));
                var to = box - eye.At;
                var deep = Vector3.Dot(to, z);
                var (x, y) = (Vector3.Dot(to, right) / deep / eye.Lens / (16f / 9), Vector3.Dot(to, Vector3.Cross(right, z)) / deep / eye.Lens);
                if (Math.Abs(x) > 0.8f || y > 0.75f || y < (t < 0.3f ? -0.05f : -0.5f)) bad.Add($"{place.Kit.Id} line {place.Row} at {t:0.00}: {x:0.00} {y:0.00}");
                for (var u = 0f; u <= 1; u += 0.02f)
                    if (eye.At + to * u is var p && p.X is > -1.06f and < 0.76f && p.Y < Plan.TableY && p.Z is > -0.78f and < Plan.TableFront) { bad.Add($"{place.Kit.Id} line {place.Row} at {t:0.00}: behind the table"); break; }
            }
        }
        Assert.True(bad.Count == 0, $"{bad.Count}\n" + string.Join('\n', bad.Take(40)));
    }

    /// <summary>
    /// Along the whole row, by steps and by leaps: the games move only while neither end of the bookcase is in the picture, the one in focus always
    /// ends up in the middle of it, and the way to the television is never longer than the bookcase.
    /// </summary>
    [Theory]
    [InlineData(16f / 9)]
    [InlineData(32f / 9)]
    public async Task TheBookcaseIsShortAndNobodySeesItMove(float aspect)
    {
        var shelf = new Shelf(Games(230));
        var world = new World(null!, shelf, null!) { Wide = 0, Life = 0, Aspect = aspect };
        world.Look(shelf.Places[0]);
        world.Step(0.01f);
        var chance = new Random(3);
        var at = shelf.Places[0];
        var end = Plan.ShelfX + World.Slots(aspect) * Plan.BayStep;
        for (var i = 0; i < 4000; i++)
        {
            at = i % 40 == 0 ? shelf.Places[chance.Next(4) switch { 0 => 0, 1 => shelf.Places.Count - 1, _ => chance.Next(shelf.Places.Count) }] : shelf.Next(at, new[] { Nav.Right, Nav.Right, Nav.Left, Nav.Down, Nav.PageDown }[chance.Next(i % 400 < 200 ? 3 : 5)]);
            world.Look(at);
            for (var k = chance.Next(3, 40); k > 0; k--)
            {
                var (slid, x) = (world.Slid, world.LooksAt);
                world.Step(1 / 120f);
                Assert.InRange(world.LooksAt, Plan.ShelfX, end);
                if (Math.Abs(world.Slid - slid) < 0.0008f) continue;
                var eye = world.Camera();
                var reach = (eye.At.Z - Plan.ShelfFront) * eye.Lens * aspect;
                Assert.True(eye.At.X - reach > Plan.ShelfX && eye.At.X + reach < end, $"it moved from {slid} to {world.Slid} while looking at {eye.At.X}");
            }
        }
        await Baker.For(world.Skin.For(at.Kit), world.Room.End); // A room is only changed for one whose light is known. The others would take a minute of a processor core.
        for (var i = 0; i < 400; i++) world.Step(1 / 60f);
        var box = world.Box(at).At;
        Assert.InRange(box.X, Plan.ShelfX, end);
        Assert.True(Math.Abs(box.X - world.Camera().At.X) < 0.55f);
        Assert.True(world.Still);
    }
}

/// <summary>More of the room, in a class of its own so that it runs beside the others.</summary>
public sealed class RoomShelfTests
{
    [Fact]
    public void TheLightIsKeptAndADamagedFileIsNotUsed()
    {
        var file = Path.Combine(Directory.CreateTempSubdirectory("light").FullName, "a.light");
        var light = Enumerable.Range(0, 3).Select(c => Enumerable.Range(0, 24).Select(i => new Vector4(i, c, -i, 0.5f)).ToArray()).ToArray();
        Baker.Write(file, new(light, 2, 3, 4, new(1, 2, 3), new(4, 5, 6)));
        var back = Baker.Read(file)!;
        Assert.Equal((2, 3, 4, new Vector3(1, 2, 3), new Vector3(4, 5, 6)), (back.X, back.Y, back.Z, back.Min, back.Size));
        for (var c = 0; c < 3; c++) Assert.Equal(light[c], back.Light[c]);
        // What a crash of the computer leaves behind.
        File.WriteAllBytes(file, new byte[new FileInfo(file).Length]);
        Assert.Null(Baker.Read(file));
        File.WriteAllBytes(file, new byte[10]);
        Assert.Null(Baker.Read(file));
        Assert.Null(Baker.Read(file + "no"));
    }

    /// <summary>A graphics card on which a picture takes some time whatever its size, and the rest by its points.</summary>
    private static int Run(Sharpness s, int pictures, Func<int, float, double> took)
    {
        var changes = 0;
        for (var i = 0; i < pictures; i++) if (s.Seen(took(i, s.Scale), s.Scale)) changes++;
        return changes;
    }

    [Fact]
    public void ASlowGraphicsCardGetsFewerPointsAtOnceAndMoreAgainLater()
    {
        var s = new Sharpness();
        s.Begin(null, 8.3e6f);
        Assert.InRange(Run(s, 40, (_, k) => 0.1 + 3 * k * k), 1, 2);
        Assert.InRange(s.Scale, Sharpness.Least, 0.55f);
        Assert.True(s.Fits);
        // The other program is done. A slow picture now and then does not keep it small.
        Run(s, 4000, (i, k) => i % 90 == 0 ? 3 : 0.1 + 0.4 * k * k);
        Assert.Equal(1, s.Scale);
    }

    [Fact]
    public void TheSizeDoesNotGoUpAndDownAllTheTime()
    {
        var s = new Sharpness();
        s.Begin(null, 8.3e6f);
        // Larger is always too much, although it never looks like that before.
        Assert.InRange(Run(s, 30000, (_, k) => k > 0.6 ? 1.0 : 0.3), 2, 24);
    }

    [Fact]
    public void AFullGraphicsCardGetsASmallerRoom()
    {
        float Of(long? spare) { var s = new Sharpness(); s.Begin(spare, 8.3e6f); return s.Scale; }
        Assert.Equal(1, Of(null));
        Assert.Equal(1, Of(4_000_000_000));
        Assert.InRange(Of(400_000_000), 0.5f, 0.8f);
        Assert.Equal(Sharpness.Least, Of(-5));
    }

    [Fact]
    public void TheBarLeadsToEveryConsoleAndLetterAndBack()
    {
        var games = Games(80);
        var shelf = new Shelf(games, games.Take(3), games.Skip(5).Take(4));
        var from = shelf.Places.Where(p => !p.Prized && p.Kit.Id is not ("dos" or "arcade")).ElementAt(130); // The first ones there all begin with a number.
        var bar = new Browse(shelf, from);
        // It begins at the consoles, with the letters one press below. Where they came from is chosen, and going down leads there.
        Assert.False(bar.Low);
        Assert.Same(from, bar.Goal);
        Assert.True(bar.Go(Nav.Down, out _));
        Assert.True(bar.Low);
        Assert.Same(from, bar.Goal);
        Assert.False(bar.Go(Nav.Down, out _));
        // Every letter, and back.
        for (var i = 0; i < 40; i++) bar.Go(Nav.Left, out _);
        for (var i = 0; i < bar.Letters!.All.Count; i++)
        {
            Assert.Equal(bar.Letters.Now.Name, bar.Goal.Game.Letter.ToString());
            Assert.Same(from.Kit, bar.Goal.Kit);
            Assert.InRange(bar.Letters.Start + bar.Letters.Now.X, Browse.Edge - 1, Browse.Page - Browse.Edge - bar.Letters.Now.Wide + 1);
            Assert.Equal((true, i), bar.At(bar.Letters.Start + bar.Letters.Now.X + 5, Browse.LettersTop + 5));
            bar.Go(Nav.Right, out _);
        }
        while (bar.Letters.Now.Name != from.Game.Letter.ToString()) bar.Go(Nav.Left, out _);
        Assert.Same(from, bar.Goal);
        // Every console, and what has no letters.
        Assert.True(bar.Go(Nav.Up, out var moved));
        Assert.False(moved);
        for (var i = 0; i < 40; i++) bar.Go(Nav.Left, out _);
        var kits = new HashSet<Kit>();
        for (var i = 0; i < bar.Tabs.All.Count; i++)
        {
            Assert.InRange(bar.Tabs.Start + bar.Tabs.Now.X, Browse.Edge - 1, Browse.Page - Browse.Edge - bar.Tabs.Now.Wide + 1);
            if (bar.Goal.Prized) { Assert.Null(bar.Letters); Assert.False(bar.Go(Nav.Down, out _)); }
            else { kits.Add(bar.Goal.Kit); if (bar.Goal != from) Assert.Equal(bar.Letters is { } l ? (l.All.Count - 1) / 2 : 0, bar.Letters?.At ?? 0); }
            bar.Go(Nav.Right, out _);
        }
        Assert.Equal(Kit.All.Count, kits.Count);
        // Each with a picture of its own, and the line still fits into one picture on a 4K screen.
        Assert.Equal(bar.Tabs.All.Count, bar.Tabs.All.Select(t => t.Badge).OfType<Badge>().Distinct().Count());
        Assert.InRange(bar.Tabs.Wide * 2, 1, 16384);
        Assert.InRange(Browse.IconsSize(bar.Tabs).Width * 2, 1, 16384);
        Assert.All(bar.Tabs.All, t => { Assert.True(t.Badge!.Wide <= Browse.CellWide && t.Badge.High * Browse.Grown < 2 * Browse.IconRow); Assert.InRange(t.IconAt - t.IconWide * Browse.Grown / 2, 5, t.Wide); });
    }

    /// <summary>DOS games on floppy disks and on CDs look different on the shelf, and are still one console in the bar.</summary>
    [Fact]
    public void EveryConsoleIsInTheBarOnce()
    {
        var games = Games(12).Select((g, i) => g.Console.Id == Dos.Id && i % 3 == 0 ? g with { Cd = true } : g).ToList();
        var dos = games.Where(g => g.Console.Id == Dos.Id).ToList();
        Assert.Equal([false, true], dos.Select(g => g.Cd).Distinct().Order());
        var shelf = new Shelf(games, dos.Take(3), dos.Skip(3).Take(3));
        foreach (var from in shelf.Places.Where(p => p.Game.Console.Id == Dos.Id))
        {
            var tabs = Browse.Consoles(shelf, from);
            Assert.Equal(tabs.All.Count, tabs.All.Select(t => t.Name).Distinct().Count());
            Assert.True(Browse.Together(tabs.Now.First, from));
            Assert.Equal(dos.Count, tabs.All.Single(t => t.Name == dos[0].Console.Name).Count);
        }
        Assert.All(Browse.Consoles(shelf, shelf.Places[0]).All.Where(t => !t.First.Prized), t => Assert.Equal(games.Count(g => g.Console == t.First.Game.Console), t.Count));
    }

    [Fact]
    public void AConsoleBeginsWhereTheyLastWereInIt()
    {
        var games = Games(80);
        var shelf = new Shelf(games, games.Take(3), games.Skip(5).Take(4));
        var kits = shelf.Places.Where(p => !p.Prized).GroupBy(p => p.Kit).ToList();
        var (from, was) = (kits[0].First(), kits[1].Last());
        var bar = new Browse(shelf, from, first => Browse.Together(first, was) ? was : null);
        Assert.True(bar.Step(1));
        Assert.Same(was, bar.Goal);
        Assert.Equal(was.Game.Letter.ToString(), bar.Letters!.Now.Name);
        // Another letter is still possible, and this one leads there again.
        bar.Choose(true, 0);
        Assert.Same(kits[1].First(), bar.Goal);
        bar.Choose(true, bar.Letters.All.ToList().FindIndex(l => l.Name == was.Game.Letter.ToString()));
        Assert.Same(was, bar.Goal);
        // Once around leads back to where they came from.
        for (var i = 1; i < bar.Tabs.All.Count; i++) bar.Step(1);
        Assert.Same(from, bar.Goal);
        Assert.False(bar.Low);
        // From the first one back to the last.
        for (var i = bar.Tabs.At; i > 0; i--) bar.Step(-1);
        bar.Step(-1);
        Assert.Equal(bar.Tabs.All.Count - 1, bar.Tabs.At);
    }

    [Theory]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ", 'M')]
    [InlineData("1ABCDEFGHIJKLMNOPQRSTUVWXYZ", 'M')]
    [InlineData("ABCS", 'B')]
    [InlineData("KST", 'S')]
    [InlineData("Z", 'Z')]
    public void AnotherConsoleBeginsAtItsMiddleLetter(string letters, char middle)
    {
        var consoles = GameSystem.All.Where(c => Kit.All.ContainsKey(c.Id)).Take(2).ToList();
        Game Make(GameSystem console, string title) => Games(1).First(g => g.Console == console) with { Id = console.Id + title, Title = title, Sort = title };
        var shelf = new Shelf([.. "ABCDE".Select(c => Make(consoles[0], $"{c} game")), .. letters.SelectMany(c => new[] { Make(consoles[1], $"{c} one"), Make(consoles[1], $"{c} two") })]);
        var from = shelf.Places[4];
        var bar = new Browse(shelf, from);
        bar.Go(Nav.Up, out _);
        bar.Go(Nav.Right, out var moved);
        Assert.True(moved);
        Assert.Equal($"{middle} one", bar.Goal.Game.Title);
        Assert.Equal(letters.Length > 1, bar.Go(Nav.Down, out _));
        Assert.Equal($"{middle} one", bar.Goal.Game.Title);
        // Going back leads to the game they came from, not to the middle.
        bar.Go(Nav.Up, out _);
        bar.Go(Nav.Left, out _);
        Assert.Same(from, bar.Goal);
    }

    [Fact]
    public void ALongNoteHasRoomForAllItsWords()
    {
        var text = string.Join(' ', Enumerable.Repeat("missing", 90));
        Assert.True(RoomScreen.NoteSize(text).Height > 300);
        Assert.InRange(RoomScreen.NoteSize("Short").Height, 90, 110);
        Assert.InRange(RoomScreen.NoteSize("").Height, 60, 110); // Nothing to say takes a note away.
        Assert.Equal((7000, 25000), (RoomScreen.NoteTime("Short"), RoomScreen.NoteTime(text)));
    }

    [Fact]
    public void NoCableRunsThroughAnything()
    {
        // Seen from above: how far a point is from what a shape covers.
        static float Away(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            static float Edge(Vector2 p, Vector2 a, Vector2 b) { var d = b - a; return Vector2.Distance(p, a + d * Math.Clamp(Vector2.Dot(p - a, d) / Math.Max(1e-12f, d.LengthSquared()), 0, 1)); }
            static float Turn(Vector2 a, Vector2 b, Vector2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            var (x, y, z) = (Turn(a, b, p), Turn(b, c, p), Turn(c, a, p));
            return x > 0 && y > 0 && z > 0 || x < 0 && y < 0 && z < 0 ? 0 : Math.Min(Edge(p, a, b), Math.Min(Edge(p, b, c), Edge(p, c, a)));
        }
        var (ink, bad, seen) = (new Ink(), new List<string>(), 0);
        foreach (var kit in Kit.All.Values)
        {
            var parts = kit.Console(ink).ToList();
            if (parts.Find(p => p.Cable) is not { } cable) continue;
            seen++;
            // The middle of every ring of it, and how long it is up to there.
            var way = cable.Shape.Vertices.Select(v => v.At).Chunk(10).Select(r => r.Aggregate(Vector3.Zero, (a, b) => a + b) / r.Length).ToList();
            var gone = way.Select((p, i) => i == 0 ? 0 : Vector3.Distance(p, way[i - 1])).Aggregate(new List<float>(), (all, d) => { all.Add(d + all.LastOrDefault()); return all; });
            foreach (var part in parts.Where(p => !p.Cable))
            {
                var m = part.Moves?.Invoke(default) ?? Matrix4x4.Identity;
                var at = part.Shape.Vertices.Select(v => Vector3.Transform(v.At, m)).Select(v => new Vector2(v.X, v.Z)).ToList();
                for (var i = 0; i < way.Count; i++)
                {
                    // Its first bit is inside the controller and the soft collar there.
                    if (part.Pad ? gone[i] < 0.0125f : gone[^1] - gone[i] < 0.030f) continue;
                    var (p, near) = (new Vector2(way[i].X, way[i].Z), float.MaxValue);
                    for (var t = 0; t < part.Shape.Indices.Count; t += 3) near = Math.Min(near, Away(p, at[(int)part.Shape.Indices[t]], at[(int)part.Shape.Indices[t + 1]], at[(int)part.Shape.Indices[t + 2]]));
                    if (near < 0.0024f) { bad.Add($"{kit.Id}: {(part.Pad ? "its controller" : "the console")} after {gone[i] * 100:0.0} cm of {gone[^1] * 100:0.0}, at {way[i].X:0.000} {way[i].Z:0.000}"); break; }
                }
            }
            if (way.Any(p => p.Y < 0.0021f)) bad.Add($"{kit.Id}: the table, {way.Min(p => p.Y):0.0000}");
            if (way.Any(p => p.Z + kit.At.At.Z > Plan.TableFront - 0.004f)) bad.Add($"{kit.Id}: over the edge of the table, {way.Max(p => p.Z) + kit.At.At.Z:0.000}");
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
        Assert.True(seen >= 6);
    }

    [Fact]
    public void StartingAgainShowsTheButtonAndNeverJumps()
    {
        var shelf = new Shelf(Games(3));
        foreach (var place in shelf.Places.GroupBy(p => p.Kit).Select(g => g.First()))
            foreach (var aspect in new[] { 16f / 9, 32f / 9 })
            {
                var world = new World(null!, shelf, null!) { Wide = 0, Life = 0, Aspect = aspect };
                world.Look(place);
                for (var i = 0; i < 400; i++) world.Step(0.02f);
                (world.T, world.Z, world.Warm) = (world.End, 1, 1);
                var game = world.Camera();
                var before = game;
                for (var r = 0f; r < World.Done; r += 1 / 120f)
                {
                    world.Restart(r);
                    var eye = world.Camera();
                    Assert.True(Vector3.Distance(eye.At, before.At) < 0.04f, $"{place.Kit.Id} jumps at {r}");
                    before = eye;
                    if (r is < World.Near or > World.Up) continue;
                    // The button is near the middle while it is down.
                    var z = Vector3.Normalize(eye.To - eye.At);
                    var right = Vector3.Normalize(Vector3.Cross(z, Vector3.UnitY));
                    var to = place.Kit.At.At + place.Kit.Button - eye.At;
                    var depth = Vector3.Dot(to, z);
                    Assert.InRange(Vector3.Dot(to, right) / depth / World.Lens, -0.8f, 0.8f);
                    Assert.InRange(Vector3.Dot(to, Vector3.Cross(right, z)) / depth / World.Lens, -0.8f, 0.8f);
                }
                world.Restart(World.Done);
                Assert.Equal((0, 0, 0, 0), (world.Press, world.Blank, world.Touch, world.Shine));
                Assert.True(Vector3.Distance(world.Camera().At, game.At) < 1e-4f);
                (world.R, world.Reach) = (0, 0);
                Assert.True(Vector3.Distance(world.Camera().At, game.At) < 1e-4f);
            }
    }

    [Fact]
    public void EveryConsoleHasOneButtonToStartAgain()
    {
        foreach (var kit in Kit.All.Values)
        {
            Act Pressed(float far) => kit.HasReset ? new(1, 0, 1, far) : new(1 - far, 0, 1);
            Assert.True(kit.Console(new Ink()).Count(p => World.IsButton(p, Pressed)) == 1, kit.Id);
        }
    }

    [Fact]
    public void AFingerLiesOnTheButtonUntilSomebodyIsSure()
    {
        var shelf = new Shelf(Games(1));
        var world = new World(null!, shelf, null!) { Wide = 0, Life = 1 };
        world.Look(shelf.Places[0]);
        world.Step(0.02f);
        world.Restart(World.Near);
        for (var i = 0; i < 300; i++)
        {
            world.Step(0.02f);
            // The game is still there, and the button is touched but not down.
            Assert.Equal((0, 0), (world.Press, world.Blank));
            Assert.InRange(world.Touch, 0.1f, 0.4f);
            Assert.InRange(world.Shine, 0.4f, 1);
        }
    }

    public static TheoryData<string> Looks => [.. Skin.All.Select(s => s.Id)];

    /// <summary>Where a look has a place for each game, that is there for every console, holds the box and doesn't reach into the next one.</summary>
    [Theory, MemberData(nameof(Looks))]
    public void EveryGameHasAPlaceOfItsOwn(string look)
    {
        if (Skin.Of(look).Showcase is not { } s) return;
        foreach (var kit in Kit.All.Values) foreach (var prized in new[] { false, true })
        {
            var (columns, rows, beside) = s.For(kit, prized);
            Assert.True(columns >= 3 && rows >= 3 && beside >= 0, $"{kit.Id}: {columns} x {rows}");
            var step = new Vector2(Plan.BayStep / columns, (Plan.ShelfHigh - Plan.ShelfLow) / rows);
            var all = s.Of(kit, prized);
            Assert.NotEmpty(all);
            foreach (var h in all) foreach (var v in h.Shape.Vertices)
            {
                var at = Vector3.Transform(v.At, h.At);
                Assert.True(float.IsFinite(at.X + at.Y + at.Z + v.Normal.X), $"{kit.Id}: a corner is nowhere");
                Assert.True(MathF.Abs(at.X) <= step.X / 2 + 0.012f, $"{kit.Id}: {at} reaches into the next one, {step}");
            }
            Assert.True(all.Where(h => h.Only < 1).Sum(h => h.Shape.Indices.Count / 3) < 9000, $"{kit.Id}: {all.Where(h => h.Only < 1).Sum(h => h.Shape.Indices.Count / 3)} triangles are too many for dozens of them");
        }
    }

    [Theory, MemberData(nameof(Looks))]
    public void EveryBoxHasRoomOnItsShelf(string look)
    {
        var games = Games(230).ToList();
        var shelf = new Shelf(games, games.Where((_, i) => i % 97 == 3), games.Where((_, i) => i % 31 == 5), Skin.Of(look).Showcase);
        Assert.Equal(Shelf.Recent, shelf.Places.Count(p => p.Section == Section.Lately));
        foreach (var bay in shelf.Bays)
            for (var r = 0; r < bay.Rows; r++)
            {
                var end = bay.X + Plan.BayPost;
                foreach (var p in bay.Lines[r])
                {
                    Assert.True(p.At.X - p.Kit.Box.X / 2 >= end, $"{p.Game.Title} stands in the one before");
                    end = p.At.X + p.Kit.Box.X / 2 + p.Beside;
                    Assert.True(p.Kit.Box.Y + 0.03f < bay.Pitch, $"{p.Game.Title} is too high");
                }
                Assert.True(end <= bay.X + Plan.BayStep, $"{bay.Name} is too narrow");
            }
    }

    /// <summary>The one on the shelf, and the one that opens, are the same box from outside. The game fits into it.</summary>
    [Fact]
    public void EveryBoxIsWholeAndOpens() => Assert.All(Kit.All.Values, k =>
    {
        (Vector3 Low, Vector3 High) Around(IEnumerable<Vector3> all) => all.Aggregate((new Vector3(9), new Vector3(-9)), (a, v) => (Vector3.Min(a.Item1, v), Vector3.Max(a.Item2, v)));
        IEnumerable<Vector3> Of(Mesh m, Matrix4x4 at) => m.Vertices.Select(v => Vector3.Transform(v.At, at));
        var (body, doors) = Boxmaker.Open(k, new Ink());
        var closed = Boxmaker.Closed(k);
        var (shelf, hand) = (Around(Of(closed, Matrix4x4.Identity)), Around(Of(body, Matrix4x4.Identity).Concat(doors.SelectMany(d => Of(d.Shape, d.Moves(0))))));
        var half = k.Box / 2;
        foreach (var (low, high) in new[] { shelf, hand })
        {
            Assert.True(Vector3.Distance(low, -half) < 0.0012f, $"{k.Id}: {low} is not {-half}");
            Assert.True(Vector3.Distance(high, half + new Vector3(0, k.Tab ? 0.013f : 0, 0)) < 0.0012f, $"{k.Id}: {high} is not {half}");
        }
        // All that is printed is there, on both.
        foreach (var m in new[] { Matter.Cover, Matter.Spine, Matter.BoxBack })
        {
            Assert.Contains(closed.Vertices, v => (int)v.Matter == (int)m);
            Assert.Contains(body.Vertices.Concat(doors.SelectMany(d => d.Shape.Vertices)), v => (int)v.Matter == (int)m);
        }
        Assert.All(closed.Vertices.Concat(body.Vertices).Concat(doors.SelectMany(d => d.Shape.Vertices)), v => Assert.True(float.IsFinite(v.Normal.X + v.At.X) && v.Normal.Length() is > 0.98f and < 1.02f));
        // The game lies inside.
        var size = k.MediaSize / 2;
        foreach (var x in new[] { -1, 1 }) foreach (var y in new[] { -1, 1 }) foreach (var z in new[] { -1, 1 })
        {
            var p = Vector3.Abs(Vector3.Transform(size * new Vector3(x, y, z), k.Kept.Matrix));
            Assert.True(p.X < half.X && p.Y < half.Y && p.Z < half.Z, $"{k.Id}: the game sticks out of its box, {p} of {half}");
        }
        Assert.All(doors, d => Assert.NotEqual(d.Moves(0), d.Moves(1)));
        Assert.True(closed.Indices.Count / 3 < 900, $"{k.Id}: {closed.Indices.Count / 3} triangles are too many for hundreds of them");
    });

    [Fact]
    public void AGameIsFoundAgainWhereItWas()
    {
        var games = Games(20).ToList();
        var (a, b, c) = (games[3], games[30], games[50]);
        var shelf = new Shelf(games, [a, b], [b, c]);
        Assert.Equal(Section.Favourites, shelf.Find(b.Id, Section.Favourites)!.Section);
        Assert.Equal(Section.Console, shelf.Find(b.Id)!.Section);
        Assert.Null(shelf.Find("none"));
        // It is played: now it is the first of them.
        var next = new Shelf(games, [b, a], [b, c]);
        Assert.Equal((b, 0), (next.Again(shelf.Find(b.Id, Section.Lately)!)!.Game, next.Again(shelf.Find(b.Id, Section.Lately)!)!.Index));
        // No favourite any more: the one next to it, and at the end its place in its console.
        var liked = shelf.Find(b.Id, Section.Favourites)!;
        Assert.Equal((c, Section.Favourites), (new Shelf(games, [a, b], [c]).Again(liked)!.Game, new Shelf(games, [a, b], [c]).Again(liked)!.Section));
        Assert.Equal((b, Section.Console), (new Shelf(games).Again(liked)!.Game, new Shelf(games).Again(liked)!.Section));
    }

    [Fact]
    public void OnlyOldGamesAreDusty()
    {
        var now = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(Room.RoomScreen.Dusty(null, now));
        Assert.True(Room.RoomScreen.Dusty(now.AddDays(-31), now));
        Assert.False(Room.RoomScreen.Dusty(now.AddDays(-29), now));
        Assert.False(Room.RoomScreen.Dusty(now, now));
    }

    [Fact]
    public void ThereIsAlwaysAWayToShowTheGames()
    {
        var s = new RetroSettings();
        Assert.Null(Themes.All[0].Skin); // The list comes first, but at the beginning it is a room.
        Assert.Equal(Skin.All[0], Themes.All[Themes.Of(s)].Skin);
        s.View = GamesScreen.List;
        Assert.Equal(0, Themes.Of(s));
        foreach (var skin in Skin.All) Assert.Equal(skin, Themes.All[Themes.Of(skin)].Skin);
        Assert.Equal(Themes.All.Length, Themes.All.Select(c => c.Name).Distinct().Count());
    }

    [Fact]
    public void EveryThemeHasItsPictureAndAllAreSeenAtOnce()
    {
        foreach (var c in Themes.All.Where(c => c.Skin is not null)) Assert.Equal((512, 288), (Themes.Picture(c).PixelWidth, Themes.Picture(c).PixelHeight));
        for (var at = 0; at < Themes.All.Length; at++)
        {
            var places = Themes.Places(i => i == at ? 1 : 0);
            Assert.True(places[0].Left >= Browse.Edge - 1 && places[^1].Right <= Browse.Page - Browse.Edge + 1);
            var strip = new Themes(at);
            for (var i = 0; i < places.Length; i++) Assert.Equal(i, strip.Hit(places[i].X + places[i].Width / 2, places[i].Y + places[i].Height / 2));
            Assert.Null(strip.Hit(960, 400));
            // Also on a screen that is less wide, and on one that is wider.
            foreach (var wide in new[] { 1440.0, 1728, 2560 })
                for (var i = 0; i < places.Length; i++)
                {
                    var (fit, r) = (Themes.Fit(wide), places[i]);
                    Assert.Equal(i, strip.On(wide / 2 + (r.X + r.Width / 2 - 960) * fit, 1080 + (r.Y + r.Height / 2 - 1080) * fit, wide));
                    Assert.True(wide / 2 + (r.Left - 960) * fit > 0 && wide / 2 + (r.Right - 960) * fit < wide);
                }
        }
    }

    [Fact]
    public void AClickBesideAllGamesFindsNone()
    {
        var shelf = new Shelf(Games(5));
        foreach (var skin in Skin.All)
        {
            var world = new World(null!, shelf, null!) { Skin = skin, Wide = 0, Life = 0 };
            world.Look(shelf.Places[3]);
            for (var i = 0; i < 600; i++) world.Step(1 / 60f);
            var found = new HashSet<Place?>();
            for (var x = -0.98f; x < 1; x += 0.07f) for (var y = -0.98f; y < 1; y += 0.07f) found.Add(world.Pick(x, y));
            Assert.Contains(null, found);
            Assert.True(found.Count > 2, skin.Id);
        }
    }

    [Fact]
    public void NoThemeIsMoreThanFivePressesAway()
    {
        for (var from = 0; from < Themes.All.Length; from++) for (var to = 0; to < Themes.All.Length; to++)
            Assert.Contains(Enumerable.Range(-5, 11), by => { var t = new Themes(from); t.Go(by); return t.At == to; });
    }

    // ---- What is heard ----
}

/// <summary>What is heard in the room, and how its things move. Beside the others too.</summary>
public sealed class RoomSoundTests(Xunit.Abstractions.ITestOutputHelper say)
{
    /// <summary>A console that nobody gave sounds to would sound like any other.</summary>
    [Fact]
    public void EveryConsoleHasSoundsOfItsOwn() => Assert.All(Kit.All.Keys, id => Assert.Contains(id, Voice.All.Keys));

    /// <summary>Every console has a few tunes of its own, and every note of them is among those that are made.</summary>
    [Fact]
    public void EveryConsoleHasTunes() => Assert.All(Kit.All.Keys, id =>
    {
        Assert.Contains(id, Tunes.Games.Keys);
        Assert.InRange(Tunes.For(id).Distinct().Count(), 4, 99);
        Assert.Equal(Tunes.For(id).Count, Tunes.For(id).Distinct().Count());
        // Each one stands for a game, and no two consoles sing the same for theirs unless it is an old melody.
        Assert.All(Tunes.For(id), t => Assert.NotEqual("", t.Game));
        Assert.All(Tunes.For(id).Where(t => !char.IsUpper(t.Name[0])), t => Assert.Single(Tunes.Games.Values.SelectMany(g => g), o => o.Notes.SequenceEqual(t.Notes) || o.Name == t.Name));
        Assert.All(Tunes.For(id), t => { Assert.InRange(t.Notes.Length, 10, 99); Assert.All(t.Notes, n => Assert.InRange(n, Tunes.Low, Tunes.High)); });
    });

    /// <summary>Tetris, as anybody knows it: E B C D C B A.</summary>
    [Fact]
    public void ATuneIsReadAsItIsWritten()
    {
        var tetris = Tunes.For("gb")[0].Notes;
        Assert.Equal([7, 2, 3, 5, 3, 2, 0], tetris.Take(7).Select(n => n - tetris[6]));
    }

    /// <summary>Along the shelf each step is the next note of one tune, and whoever comes back to a console hears another one until all were heard.</summary>
    [Fact]
    public void StepsAreATune()
    {
        var shelf = new Shelf(Games(40));
        var parts = shelf.Places.GroupBy(p => p.Kit.Id).Take(2).Select(g => g.ToList()).ToList();
        var world = new World(null!, shelf, null!);
        var heard = new List<Heard>();
        var ears = new Ears(world, heard.Add, new Random(4));
        var (here, there) = (parts[0], parts[1]);
        var all = Tunes.For(there[0].Kit.Id);
        var tunes = new List<Tune>();
        for (var visit = 0; visit < all.Count; visit++)
        {
            ears.Along(there[0], here[0]);
            ears.Step(1);
            heard.Clear();
            ears.Along(here[0], there[0]);
            for (var i = 1; i < 12; i++) { ears.Step(0.3f); ears.Along(there[i - 1], there[i]); }
            var notes = heard.Select(h => int.Parse(h.Name[5..])).ToList();
            tunes.Add(Assert.Single(all, t => Enumerable.Range(0, notes.Count).All(i => t.Notes[i % t.Notes.Length] == notes[i])));
        }
        Assert.Equal(all.Count, tunes.Distinct().Count());
        // Faster than anybody can hear.
        heard.Clear();
        ears.Step(0.02f);
        ears.Along(there[11], there[12]);
        Assert.Empty(heard);
    }

    /// <summary>A visit with every console, and with all of its ways: whatever is heard was made before, each thing is heard once on the way there, and all of it comes from somewhere.</summary>
    [Fact]
    public void WhatIsHeardIsReadyAndInItsPlace()
    {
        var shelf = new Shelf(Games(40));
        foreach (var place in shelf.Places.GroupBy(p => p.Kit).Select(g => g.ElementAt(g.Count() / 2)))
            foreach (var blow in new[] { false, true })
            {
                var world = new World(null!, shelf, null!) { Wide = 0, Life = 0 };
                world.Look(place);
                for (var i = 0; i < 600; i++) world.Step(1 / 60f);
                world.Blow = blow && place.Kit.Blown;
                var (heard, ready) = (new List<Heard>(), Ears.Needed(place.Kit, world).ToHashSet());
                var ears = new Ears(world, heard.Add);
                void Run(float to)
                {
                    while (world.T != to) { var was = world.T; world.T = to > was ? Math.Min(to, was + 1 / 120f) : Math.Max(to, was - 1 / 80f); ears.Moved(was, world.T); }
                }
                ears.Along(place, shelf.Next(place, Nav.Right));
                ears.Along(place, shelf.Places[^1]);
                heard.Clear(); // Those may be of another console.
                Run(world.End);
                var there = heard.Select(h => h.Name).ToList();
                Assert.Equal(there.Count, there.Distinct().Count());
                Assert.Equal(world.Blow, there.Contains("blow"));
                Assert.InRange(there.Count, 8, 14);
                ears.Tube(true); ears.Press(true); ears.Press(false); ears.PowerOff(); ears.Tube(false);
                world.Blow = false;
                Run(0);
                Assert.DoesNotContain("blow", heard.Skip(there.Count).Select(h => h.Name));
                Assert.All(heard, h => { Assert.Contains(h.Name, ready); Assert.InRange(h.Side, -0.8f, 0.8f); Assert.InRange(h.Near, 0.5f, 1.3f); Assert.InRange(h.Loud, 0.3f, 1.5f); });
                // On headphones each has a place, and keeps it when the shelf is another one by then.
                Assert.All(heard, h => { var at = h.At!(0.1f); Assert.InRange(at.Length(), 0.01f, 60); });
            }
    }

    /// <summary>All sounds of all consoles: each is a sound, as loud as meant, and begins and ends in silence so that nothing clicks.</summary>
    [Fact]
    public void EverySoundIsSound()
    {
        var shelf = new Shelf(Games(3));
        var names = shelf.Places.GroupBy(p => p.Kit).SelectMany(g => { var w = new World(null!, shelf, null!); w.Look(g.First()); return Ears.Needed(g.Key, w); }).Distinct().ToList();
        Parallel.ForEach(names, new() { MaxDegreeOfParallelism = 4 }, name =>
        {
            var t = Foley.Finished(name, 1);
            Assert.All(new[] { t.Dry, t.Echo }, s =>
            {
                Assert.DoesNotContain(s, v => !float.IsFinite(v) || Math.Abs(v) > 0.95f);
                Assert.InRange(Math.Abs(s[0]), 0, 0.003f);
                Assert.InRange(Math.Abs(s[^1]), 0, 0.003f);
            });
            Assert.InRange(Making.Loudness(t.Dry), -37, -18);
            Assert.Equal(t.Dry, Noises.Make(name, 1));
            // What is loudest at the side and close by still fits.
            Assert.InRange(Foley.Mix(t, new(name, 1, 0.8f, 1.3f, 0)).Max(Math.Abs), 0.001f, 0.8f);
        });
    }

    // ---- On headphones ----

    private static readonly Eye Listener = new() { At = new(0, 1.1f, 0.7f), To = new(0, 1.1f, -0.5f) };
    private static (float[] Left, float[] Right) Worn(Phones p, float[] sound, Vector3 at, float seconds, Action<int, float>? then = null, string room = "")
    {
        p.Listen(Listener, Hall.Of(room));
        var id = p.Begin(sound, at, 1);
        var (l, r, piece) = (new List<float>(), new List<float>(), new float[Phones.Block * 2]);
        while (l.Count < seconds * Making.Rate)
        {
            then?.Invoke(id, (float)l.Count / Making.Rate);
            p.Next(piece);
            for (var i = 0; i < Phones.Block; i++) { l.Add(piece[i * 2]); r.Add(piece[i * 2 + 1]); }
        }
        return ([.. l], [.. r]);
    }
    private static double Strong(float[] s) => 10 * Math.Log10(s.Sum(v => (double)v * v) + 1e-20);

    /// <summary>What is on the right gets to the right ear sooner and louder, by about as much as it does with people, and what is ahead gets to both alike.</summary>
    [Fact]
    public void OnHeadphonesASoundComesFromWhereItIs()
    {
        var click = new float[480];
        click[150] = 1;
        (double Louder, double Sooner) From(float degrees)
        {
            var (x, z) = (MathF.Sin(degrees * MathF.PI / 180) * 1.2f, 0.7f - MathF.Cos(degrees * MathF.PI / 180) * 1.2f);
            var (l, r) = Worn(new() { Around = 0 }, click, new(x, 1.1f, z), 0.1f);
            var louder = Strong(r) - Strong(l);
            // Where they fit best on each other, as far as the ear goes by it.
            foreach (var s in new[] { l, r }) for (var turn = 0; turn < 2; turn++) { var low = 0f; for (var i = 0; i < s.Length; i++) s[i] = low += 0.15f * (s[i] - low); }
            var best = Enumerable.Range(-60, 121).MaxBy(d => Enumerable.Range(60, 600).Sum(i => (double)r[i] * l[i + d]));
            return (louder, best / (double)Making.Rate * 1e6);
        }
        var (ahead, right, left) = (From(0), From(30), From(-30));
        Assert.InRange(ahead.Louder, -0.7, 0.7);
        Assert.InRange(ahead.Sooner, -25, 25);
        Assert.InRange(right.Louder, 2, 16);
        Assert.InRange(right.Sooner, 220, 420);
        Assert.InRange(left.Louder, -16, -2);
        Assert.InRange(left.Sooner, -420, -220);
        Assert.InRange(From(90).Sooner, 550, 850);
    }

    /// <summary>What moves goes over from one ear to the other without a crackle: a pure tone stays one, however it is thrown about.</summary>
    [Fact]
    public void WhatMovesOnHeadphonesDoesNotCrackle()
    {
        var tone = new float[Making.Rate];
        for (var i = 0; i < tone.Length; i++) tone[i] = 0.3f * MathF.Sin(MathF.Tau * 500 * i / Making.Rate) * Math.Min(1, Math.Min(i, tone.Length - 1 - i) / 4800f);
        var (l, r) = Worn(new(), tone, new(-0.6f, 1.1f, -0.5f), 0.95f);
        var p = new Phones();
        var number = 0;
        var moved = Worn(p, tone, new(-0.6f, 1.1f, -0.5f), 0.95f, (id, t) => { if ((int)(t * 60) is var n && n != number) { number = n; p.Aim(id, new((n / 12 % 2 == 0 ? -1 : 1) * 0.6f, 1.1f, -0.5f)); } });
        Assert.InRange(Above(l), -200, -70);
        Assert.InRange(Above(moved.Left), -200, -55);
        Assert.InRange(Above(moved.Right), -200, -55);
    }

    /// <summary>How much there is far above a tone of 500 Hz, against the tone itself, in dB.</summary>
    private static double Above(float[] s)
    {
        const int n = 32768;
        var a = Enumerable.Range(0, n).Select(i => new Complex(s[8000 + i] * Math.Pow(Math.Sin(Math.PI * i / n), 4), 0)).ToArray();
        HeadModel.Turn(a, false);
        double Power(int from, int to) => Enumerable.Range(from * n / Making.Rate, (to - from) * n / Making.Rate).Sum(k => a[k].Real * a[k].Real + a[k].Imaginary * a[k].Imaginary);
        return 10 * Math.Log10(Power(2000, 20000) / Power(300, 800));
    }

    /// <summary>Each theme sounds like the place it shows. What comes straight is as soon and about as loud everywhere, so that everything stays as clear.</summary>
    [Fact]
    public void EachThemeSoundsLikeItsPlaceOnHeadphones()
    {
        Assert.All(Era.All, e => Assert.True(Hall.All.ContainsKey(e.Id), e.Id));
        Assert.Equal(Hall.All.Count, Hall.All.Values.Distinct().Count());
        var click = new float[480];
        click[0] = 1;
        var all = Hall.All.Keys.ToDictionary(r => r, r =>
        {
            var p = new Phones();
            var (l, right) = Worn(p, click, new(0.3f, 1, -0.4f), 2.5f, room: r);
            // It has not stopped before the last of it was heard, also where that comes late.
            Assert.False(p.Waiting);
            Assert.InRange(l.Concat(right).Skip(l.Length - 480).Take(480).Max(Math.Abs), 0, 1e-4f);
            double Part(double from, double to) => Strong([.. l[(int)(from * Making.Rate)..(int)(to * Making.Rate)], .. right[(int)(from * Making.Rate)..(int)(to * Making.Rate)]]);
            return (First: Array.FindIndex(l, v => Math.Abs(v) > 1e-3f), Straight: Part(0, 0.0015), Walls: Part(0.0022, 0.05), Late: Part(0.2, 2.4));
        });
        Assert.All(all.Values, a => Assert.InRange(a.First, all["80s"].First - 1, all["80s"].First + 1));
        Assert.All(all.Where(a => a.Key != "sea"), a => Assert.InRange(a.Value.Straight, all["80s"].Straight - 1.5, all["80s"].Straight + 1.5));
        // Stone goes on for long, soft rooms do not, metal answers loudly, and in the open hardly anything does.
        Assert.True(all["keep"].Late > all["80s"].Late + 15);
        Assert.True(all["early90s"].Late < all["2000s"].Late);
        Assert.True(all["orbit"].Walls > all["80s"].Walls + 2);
        Assert.All(new[] { "drive", "pixels", "haunted" }, o => Assert.True(all[o].Walls < all["80s"].Walls - 3, o));
    }

    /// <summary>Another theme comes softly, also when somebody goes through all of them in a hurry.</summary>
    [Theory]
    [InlineData(0.15f)]
    [InlineData(0.4f)]
    public void AnotherThemeDoesNotCrackleOnHeadphones(float every)
    {
        var tone = new float[Making.Rate];
        for (var i = 0; i < tone.Length; i++) tone[i] = 0.3f * MathF.Sin(MathF.Tau * 500 * i / Making.Rate) * Math.Min(1, Math.Min(i, tone.Length - 1 - i) / 4800f);
        string[] tour = ["80s", "keep", "pixels", "sea", "orbit", "drive", "city"];
        var p = new Phones();
        var (l, r) = Worn(p, tone, new(-0.6f, 1.1f, -0.5f), 0.95f, (_, t) => p.Listen(Listener, Hall.Of(tour[(int)(t / every) % tour.Length])));
        Assert.InRange(Above(l), -200, -55);
        Assert.InRange(Above(r), -200, -55);
        // And in the end it is all there.
        var piece = new float[Phones.Block * 2 * 1500];
        p.Next(piece);
        Assert.False(p.Waiting);
    }

    [Fact]
    public void OnHeadphonesTheRoomGetsQuietAgain()
    {
        var p = new Phones();
        Assert.False(p.Waiting);
        var noise = Noises.Make("grab.carton", 0);
        var (l, r) = Worn(p, noise, new(0.2f, 1, 0), 0.3f);
        Assert.True(p.Waiting);
        Assert.All(l.Concat(r), v => Assert.True(float.IsFinite(v) && Math.Abs(v) < 0.98f));
        var piece = new float[Phones.Block * 2 * 1200];
        p.Next(piece);
        Assert.False(p.Waiting);
        // Far too much at once is still a sound.
        for (var i = 0; i < 40; i++) p.Begin(noise, new(0, 1, 0.3f), 9);
        p.Next(piece);
        Assert.All(piece, v => Assert.True(Math.Abs(v) < 0.99f));
    }

    [Fact]
    public void HeadphonesGoByWindowsUnlessSomebodyKnowsBetter()
    {
        var (dac, worn) = (new Output("a", "DAC", false, false), new Output("b", "Headphones", true, false));
        Assert.True(worn.For(null) && worn.For(Output.Auto) && worn.For(Output.On) && dac.For(Output.On));
        Assert.False(dac.For(null) || dac.For(Output.Auto) || worn.For(Output.Off));
    }

    [Fact]
    public void EveryLookIsWhole()
    {
        Assert.Equal(Skin.All.Length, Skin.All.Select(s => s.Id).Distinct().Count());
        Assert.Equal("years", Skin.All[0].Id);
        Assert.Same(Skin.All[0], Skin.Of("a look that is gone"));
        foreach (var s in Skin.All)
        {
            Assert.Same(s, Skin.Of(s.Id));
            Assert.Same(s, s.Next(1).Next(-1));
            Assert.InRange(s.About.Length, 30, 160);
            Assert.All(Kit.All.Values, k => Assert.NotNull(s.For(k)));
        }
        // What only one look has comes with a program for the graphics card, and with a sound that no other has.
        var own = Era.All.Where(e => e.Own is not null).ToArray();
        Assert.Equal(Skin.All.Length - 1, own.Length);
        var there = typeof(Renderer).Assembly.GetManifestResourceNames();
        Assert.All(own, e => Assert.Contains("Room." + e.Own, there));
        Assert.Equal(own.Length, own.AsParallel().Select(e => Quiet.Of(e.Id).Take(4000).Aggregate(17L, (h, v) => h * 31 + v)).Distinct().Count());
    }

    /// <summary>Whoever looks from the shelf or the table has the light of every look, and what moves in it stays where it can be drawn.</summary>
    [Fact]
    public void WhatMovesInALookStaysInIt() => Assert.All(Era.All.Where(e => e.Own is not null), e =>
    {
        for (var t = 0f; t < 400; t += 3.7f)
        {
            var live = e.Lives?.Invoke(t) ?? new();
            Assert.All(new[] { live.Sun, live.Lamp, live.Track, live.Strip }, v => Assert.InRange(v, 0, 4));
            var motes = new List<Mote>();
            e.Floats?.Invoke(new(motes) { Time = t, Slid = t * 0.3f, Eye = new(0.5f, 1.2f, 2) });
            Assert.InRange(motes.Count, 0, Floating.Most);
            Assert.All(motes, m => Assert.True(float.IsFinite(m.At.X + m.At.Y + m.At.Z + m.Size)));
        }
    });

    /// <summary>Whatever happens on the way, a box ends in the hand and then on its shelf again, and each sound of that is there and heard once.</summary>
    [Fact]
    public void ABoxGoesIntoTheHandAndBack()
    {
        var shelf = new Shelf(Games(3));
        foreach (var place in shelf.Places.GroupBy(p => p.Kit).Select(g => g.First()))
        {
            var world = new World(null!, shelf, null!);
            world.Look(place);
            void Wait(float seconds) { for (var t = 0f; t < seconds; t += 1 / 60f) world.Step(1 / 60f); }
            Wait(8);
            var (heard, ready) = (new List<Heard>(), Ears.Needed(place.Kit, world).ToHashSet());
            var ears = new Ears(world, heard.Add);
            void Go(float seconds) { for (var t = 0f; t < seconds; t += 1 / 60f) { var (h, m, c, lid) = (world.H, world.M, world.C, world.Lids); world.Step(1 / 60f); ears.Held(h, world.H, m, world.M); ears.Loosened(c, world.C); ears.Opened(lid, world.Lids); } }
            var home = world.Box(place).At;
            Assert.True(world.Free && world.Still);
            var box = new Hands(false, 0, 0, false, 0, 0, 0, 0, 0.7f);
            world.Hold(box);
            Go(4);
            Assert.True(world.H == 1 && world.Still);
            // In front of the eyes, and all of it on the screen.
            var eye = world.Camera();
            Assert.InRange(Vector3.Dot(world.Box(place).At - eye.At, Vector3.Normalize(eye.To - eye.At)), 0.05f, 1.2f);
            ears.Turned(box, box with { Quarter = 2 });
            world.Hold(box with { Quarter = 2 });
            Go(0.1f);
            // The box opens while the manual is being loaded, and stays so.
            world.Hold(box with { Reading = true });
            Go(6);
            Assert.Equal(World.Opened, world.M, 0.001);
            world.Hold(box with { Quarter = 2 });
            Go(4);
            Assert.True(world.M == 0 && world.Still);
            heard.Clear();
            // The manual only comes out of the front, and goes back closed.
            world.Hold(box with { Reading = true, Pages = 20 });
            Go(0.05f);
            Assert.Equal(0, world.M);
            Go(4);
            Assert.True(world.M > 1 && world.Still);
            world.Hold(box with { Reading = true, Pages = 20, Leaf = 5 });
            Go(3);
            Assert.Equal(5, world.Leafed, 0.01);
            // Its cartridge is on its way before the manual is back in there, but not out of the box yet.
            var loose = box with { Loose = true };
            world.Hold(loose);
            Go(0.05f);
            Assert.True(world.C <= 0.301f);
            Go(0.3f);
            Assert.True(world.M > 0 && world.C > 0.31f);
            Go(6);
            Assert.True(world.M == 0 && world.C > 1 && world.Still);
            eye = world.Camera();
            var far = world.LooseAt(place, eye).At - eye.At;
            Assert.InRange(Vector3.Dot(far, Vector3.Normalize(eye.To - eye.At)), 0.05f, 1.2f);
            ears.Turned(loose, loose with { Spin = 2 });
            world.Hold(loose with { Spin = 2 });
            Go(3);
            Assert.True(world.Still);
            world.Hold(box with { Reading = true, Pages = 20, Leaf = 5 });
            Go(6);
            Assert.True(world.C == 0 && world.M > 1 && world.Still);
            world.Hold(null);
            Go(0.05f);
            Assert.True(world.M > 1.1f);
            Go(6);
            Assert.True(world.Free && world.Still);
            Assert.True(Vector3.Distance(home, world.Box(place).At) < 0.01f);
            Assert.All(heard, h => Assert.Contains(h.Name, ready));
            Assert.Equal(12, heard.Count); // Open and shut once, as the box stays open between them. Twice the manual with out, a leaf as it lands and in, the cartridge out, turned and in, and home.
        }
    }

    /// <summary>It is opened to look into it, and stays open for whatever is taken out of it and put back.</summary>
    [Fact]
    public void ABoxStaysOpen()
    {
        var shelf = new Shelf(Games(3));
        foreach (var place in shelf.Places.GroupBy(p => p.Kit).Select(g => g.First()))
        {
            var world = new World(null!, shelf, null!);
            world.Look(place);
            var (heard, ready) = (new List<string>(), Ears.Needed(place.Kit, world).ToHashSet());
            var ears = new Ears(world, h => heard.Add(h.Name));
            void Go(float seconds) { for (var t = 0f; t < seconds; t += 1 / 60f) { var (h, m, c, lid) = (world.H, world.M, world.C, world.Lids); world.Step(1 / 60f); ears.Held(h, world.H, m, world.M); ears.Loosened(c, world.C); ears.Opened(lid, world.Lids); } }
            Go(8);
            var (shut, home) = (new Hands(false, 0, 0, false, 0, 0, 0, 0, 0.7f), world.Box(place).At);
            var open = shut with { Open = true, Manual = true };
            // Asked for at once, it opens before the eyes and not on the shelf.
            world.Hold(open);
            Go(0.2f);
            Assert.Equal(0, world.O);
            Go(6);
            Assert.True(world.O == 1 && world.Still);
            // The manual comes without a wait, and the box is still open when it is back. So it is with the game.
            world.Hold(open with { Reading = true, Pages = 20 });
            Go(0.1f);
            Assert.True(world.M > 0.5f);
            Go(4);
            Assert.True(world is { M: > 1, O: 1 } && world.Still);
            world.Hold(open);
            Go(4);
            Assert.True(world is { M: 0, O: 1 } && world.Still);
            world.Hold(open with { Loose = true });
            Go(4);
            Assert.True(world is { C: > 1, O: 1 } && world.Still);
            world.Hold(open);
            Go(4);
            Assert.True(world is { C: 0, O: 1 } && world.Still);
            Assert.Single(heard, h => h.StartsWith("open."));
            Assert.DoesNotContain(heard, h => h.StartsWith("shut."));
            // Nothing is in its way when it closes, and it is closed when it is back on the shelf.
            world.Hold(shut with { Quarter = 1 });
            Go(4);
            Assert.True(world.O == 0 && world.Still);
            Assert.Single(heard, h => h.StartsWith("shut."));
            world.Hold(open with { Reading = true, Pages = 20 });
            Go(6);
            world.Hold(null);
            Go(8);
            Assert.True(world.Free && world.Still);
            Assert.True(Vector3.Distance(home, world.Box(place).At) < 0.01f);
            Assert.Equal(2, heard.Count(h => h.StartsWith("shut.")));
            Assert.All(heard, h => Assert.Contains(h, ready));
        }
    }

    /// <summary>The manual and the game change places in one move, whenever that is asked for, and never go through each other.</summary>
    [Fact]
    public async Task ManualAndGameSwapInOneMove()
    {
        var shelf = new Shelf(Games(3));
        var models = await AllModels.Ready();
        var chance = new Random(5);
        var bad = new List<string>();
        foreach (var place in shelf.Places.GroupBy(p => p.Kit).Select(g => g.First()))
            foreach (var shape in (float[])[0.63f, 0.72f, 1, 1.37f])
            {
                var world = new World(models, shelf, null!);
                world.Look(place);
                void Go(float seconds) { for (var t = 0f; t < seconds; t += 1 / 60f) world.Step(1 / 60f); }
                Go(8);
                var box = new Hands(false, 0, 0, false, 0, 0, 0, 24, shape) { Manual = true };
                var (book, game) = (box with { Reading = true }, box with { Loose = true });
                world.Hold(book);
                Go(8);
                var size = place.Kit.SizeOf(Shells.Of(place.Game).Form);
                Pose was = default, had = default;
                var (seen, fast, sharp, lid) = (false, 0f, 0f, 0f);
                // Until all of it rests again.
                float Swap(Hands to, float most, string what)
                {
                    world.Hold(to);
                    var t = 0f;
                    while (t < most)
                    {
                        world.Step(1 / 120f);
                        t += 1 / 120f;
                        var eye = world.Camera();
                        var (at, w, h) = world.Book(place, eye);
                        var page = new Pose(new Vector3(w / 2, 0, -0.0010f), Quaternion.Identity).In(at);
                        var loose = world.LooseAt(place, eye);
                        if (seen)
                        {
                            fast = Math.Max(fast, Math.Max(Vector3.Distance(page.At, was.At), Vector3.Distance(loose.At, had.At)) * 120);
                            sharp = Math.Max(sharp, Math.Abs(world.Lids - lid));
                            if (Math.Abs(world.Lids - lid) > 0.11f) bad.Add($"{place.Kit.Id} {shape} {what} M {world.M:0.00} C {world.C:0.00} O {world.O:0.00} lid {lid:0.00} to {world.Lids:0.00}");
                        }
                        (was, had, seen, lid) = (page, loose, true, world.Lids);
                        if (Deep(page, new(w, h, 0.0020f), loose, size) is > 0.0004f and var deep) bad.Add($"{place.Kit.Id} {shape} {what} M {world.M:0.00} C {world.C:0.00} O {world.O:0.00} swap {world._swap.Now:0.00} {(to.Reading ? "book" : to.Loose ? "game" : "box")} deep {deep * 1000:0.0} mm");
                        // What is not wanted lies in its box, wherever that goes, and does not stay in the air.
                        if (world.M <= 0 && Vector3.Distance(at.At, world.Box(place).At) > place.Kit.Box.Length() * 1.2f) bad.Add($"{place.Kit.Id} {shape} {what} M {world.M:0.00} C {world.C:0.00} O {world.O:0.00} the manual is left {Vector3.Distance(at.At, world.Box(place).At):0.00} m from its box");
                        if (to.Reading ? world.M >= World.Taken && world.C <= 0 : to.Loose ? world.C >= 1.35f && world.M <= 0 : world.M <= 0 && world.C <= 0) break;
                    }
                    return t;
                }
                var (one, two) = (Swap(game, 5, "to game"), Swap(book, 5, "to manual"));
                say.WriteLine($"{place.Kit.Id} {shape}: to the game {one:0.00} s, to the manual {two:0.00} s, at most {fast:0.00} m/s");
                Assert.InRange(one, 0.3f, 3f);
                Assert.InRange(two, 0.3f, 3f);
                Assert.InRange(fast, 0, 6);
                for (var i = 0; i < 12; i++) Swap(i % 2 == 0 ? game : book, 0.08f + 0.9f * (float)chance.NextDouble(), $"turned around {i}");
                // Whatever is pressed, also while the lid still moves.
                for (var i = 0; i < 30; i++) Swap(new[] { game, book, box }[chance.Next(3)] with { Open = chance.Next(2) == 0 }, 0.03f + 0.6f * (float)chance.NextDouble(), $"turned with the lid {i}");
                Swap(book, 4, "last");
                Assert.True(world.M >= World.Taken && world.C == 0);
                say.WriteLine($"{place.Kit.Id} {shape}: at most {fast:0.00} m/s, lid {sharp:0.000}");
                Assert.InRange(fast, 0, 9);
            }
        foreach (var b in bad.GroupBy(b => b.Split(" M ")[0].Split(" turned")[0]).Select(g => $"{g.Count()}x {g.First()} ... {g.Last()}")) say.WriteLine(b);
        Assert.Empty(bad);
    }

    /// <summary>How deep two blocks are in each other: along each of their edges, and along what is square to an edge of both.</summary>
    private static float Deep(Pose a, Vector3 sa, Pose b, Vector3 sb)
    {
        Vector3[] Ways(Pose p) => [Vector3.Transform(Vector3.UnitX, p.Turn), Vector3.Transform(Vector3.UnitY, p.Turn), Vector3.Transform(Vector3.UnitZ, p.Turn)];
        var (x, y) = (Ways(a), Ways(b));
        var least = float.MaxValue;
        foreach (var way in x.Concat(y).Concat(from i in x from j in y select Vector3.Cross(i, j)))
        {
            if (way.Length() < 0.01f) continue;
            var n = Vector3.Normalize(way);
            float Reach(Vector3[] w, Vector3 s) => MathF.Abs(Vector3.Dot(n, w[0])) * s.X / 2 + MathF.Abs(Vector3.Dot(n, w[1])) * s.Y / 2 + MathF.Abs(Vector3.Dot(n, w[2])) * s.Z / 2;
            least = Math.Min(least, Reach(x, sa) + Reach(y, sb) - MathF.Abs(Vector3.Dot(n, a.At - b.At)));
        }
        return least;
    }

    /// <summary>The small pictures of all pages, for when the manual is closed, are never many megabytes together.</summary>
    [Theory]
    [InlineData(0.69, 24)]
    [InlineData(1.37, 60)]
    [InlineData(0.63, 400)]
    public void SmallPagesStaySmall(double shape, int count)
    {
        var (w, h) = Sheets.SmallOf(shape, count);
        Assert.InRange((long)w * h * 4 * count, 1, 48_000_000);
        Assert.InRange(w / (double)h / shape, 0.93, 1.07);
    }

    [Fact]
    public void AManualFitsIntoItsBox() => Assert.All(Kit.All.Values, k => Assert.All((float[])[0.6f, 0.69f, 1, 1.37f], shape =>
    {
        var (w, h, side) = World.PageOf(k, shape);
        Assert.InRange(side ? h : w, 0.01f, k.Box.X);
        Assert.InRange(side ? w : h, 0.01f, k.Box.Y);
        Assert.Equal(shape, w / h, 0.001);
    }));

    /// <summary>The background goes on from its end to its beginning without a jump, and is very quiet.</summary>
    [Fact]
    public void TheBackgroundHasNoSeam() => Assert.All(Era.All, e =>
    {
        var s = Quiet.Of(e.Id);
        var usual = Enumerable.Range(1, s.Length / 2 - 1).Max(i => Math.Abs(s[i * 2] - s[i * 2 - 2]));
        Assert.InRange(Math.Abs(s[0] - s[^2]), 0, usual);
        Assert.InRange(s.Max(v => Math.Abs((int)v)), 50, 2600);
    });

    [Fact]
    public void WhatTurnsInAConsoleHasNoSeamAndIsQuiet() => Assert.All(Kit.All.Values.Select(Ears.Turns).OfType<string>().Distinct(), d =>
    {
        var s = Foley.Going(d);
        Assert.DoesNotContain(s, v => !float.IsFinite(v));
        var left = Enumerable.Range(0, s.Length / 2).Select(i => s[i * 2]).ToArray();
        Assert.InRange(Math.Abs(left[0] - left[^1]), 0, Enumerable.Range(1, left.Length - 1).Max(i => Math.Abs(left[i] - left[i - 1])));
        Assert.InRange(Making.Loudness(left), -46, -36);
    });

    private static World At(string kit)
    {
        var w = new World(null!, new Shelf(Games(3)), null!);
        w.Look(w.Shelf.Places.First(p => p.Kit.Id == kit));
        for (var i = 0; i < 600; i++) w.Step(1 / 60f);
        return w;
    }

    /// <summary>A handheld has its own screen, but what is loaded is seen on the television, and the camera gets there and back without a jump.</summary>
    [Fact]
    public void TheTelevisionShowsWhatIsLoadedAlsoForAHandheld() => Assert.All(Kit.All.Keys, id =>
    {
        var w = At(id);
        Assert.False(w.Turning);
        w.T = w.End;
        Assert.True(w.Turning);
        var own = w.Station!.Handy;
        var before = w.Glass;
        w.Tape = 1;
        var tv = w.Glass;
        Assert.Equal(!own, before.At == tv.At);
        Assert.InRange(tv.HalfW, w.Station.Brings ? 0.08f : 0.2f, 0.3f);
        Assert.InRange(w.Screen().Bright, 0.9f, 10);
        w.Fold = 1;
        Assert.InRange(w.Screen().Bright, 0, 0.01f);
        w.Fold = 0;
        w.Swap = World.Caught;
        Assert.False(w.Taped);
        Assert.Equal(before.At, w.Glass.At);
        (w.Tape, w.Swap) = (0, 0);
        var last = w.Camera().At;
        for (var i = 1; i <= 288; i++)
        {
            w.Watch = Math.Min(1, i / 288f);
            var now = w.Camera().At;
            Assert.InRange(Vector3.Distance(now, last), 0, 0.034f);
            last = now;
        }
        if (!w.Station.Brings) Assert.InRange(Vector3.Distance(last, Kit.Couch.At), 0, own ? 0.05f : 0.2f);
    });

    [Fact]
    public void ADiscTurnsWhereItIsSeen()
    {
        Assert.Equal(["gc", "psx"], Kit.All.Values.Where(k => k.Turns).Select(k => k.Id).Order());
        Assert.All(Kit.All.Values.Where(k => k.Turns), k => Assert.True(k.HasLid && k.Slides == default));
    }
}
