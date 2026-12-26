using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace VibeCast.Retro.Room;

/// <summary>What of a game is held, and where its pictures come from.</summary>
/// <param name="Alone">Something is read by itself, with no box around it, see <see cref="World.Alone"/>.</param>
internal sealed record HeldThing(Game Game, Kit Kit, Skin Skin, bool Alone, string Data, Func<Game, Task<BitmapSource?>> Cover, Func<Game, Task<BitmapSource?>> Label, Func<Game, BoxSide, Task<BitmapSource?>> Side, Func<Sheets> Sheets);

/// <summary>
/// The box of a game that runs, its manual, its cartridge or its disc, held before the picture of that game as they are in the game room, on a thread of its own. The game
/// is paused meanwhile, so one picture of it is enough. It is made when it is wanted and leaves nothing behind on the graphics card, which a game may need all of.
/// </summary>
internal sealed class HeldScene : IDisposable
{
    private readonly nint _window;
    private readonly bool _hdr;
    private readonly float _white;
    private readonly HeldThing _thing;
    private readonly Task<Still?> _still;
    private readonly Action<string> _log;
    private readonly ConcurrentQueue<Action> _orders = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly TaskCompletionSource _ceased = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool _end, _shown;
    private long _touched = Environment.TickCount64;
    private World? _world;
    private Ears? _ears;
    private Task<Foley>? _sounds;
    private readonly Sheets _sheets;
    private Hands? _first;
    private static readonly Sharpness Sharp = new();

    /// <summary>What was chosen in the settings for its sounds, see <see cref="Scene"/>.</summary>
    public Func<string> Hears { private get; init; } = () => Foley.All;
    public Func<string, string?> Wears { private get; init; } = _ => null;

    /// <summary>Its first picture is there, which is that of the game. Nothing moves before <see cref="Shown"/>. On its own thread, as the others.</summary>
    public event Action? Ready;
    /// <summary>All of it is away again, and what is on the screen is only the picture of the game.</summary>
    public event Action? Put;
    /// <summary>It can't go on.</summary>
    public event Action? Broken;
    /// <summary>Nothing of it is left, and its window may go.</summary>
    public Task Gone => _ceased.Task;

    public HeldScene(nint window, bool hdr, float white, HeldThing thing, Task<Still?> still, Action<string> log)
    {
        (_window, _hdr, _white, _thing, _still, _log, _sheets) = (window, hdr, white, thing, still, log, thing.Sheets());
        var t = new Thread(Run) { IsBackground = true, Name = "Held over the game", Priority = ThreadPriority.AboveNormal };
        t.SetApartmentState(ApartmentState.STA);
        _thread = t;
    }
    private readonly Thread _thread;
    /// <summary>After everybody listens.</summary>
    public void Start() => _thread.Start();

    // ---- Made before ----

    private static readonly Lock Door = new();
    private static (string Kit, Task<Models> Its)? _models;
    /// <summary>Makes the shapes for a console and the light on them, which takes a moment. The shapes of only one console are kept.</summary>
    public static Task<Models> Prepare(Kit kit, Skin skin, float aspect = 16f / 9)
    {
        _ = Baker.For(skin.For(kit), World.EndOf(World.Slots(aspect), aspect), true);
        lock (Door)
        {
            if (_models is { } m && m.Kit == kit.Id && !m.Its.IsFaulted) return m.Its;
            _models = (kit.Id, Models.One(kit));
            return _models.Value.Its;
        }
    }
    /// <summary>No game runs any more.</summary>
    public static void Forget() { lock (Door) _models = null; }

    // ---- For the interface ----

    private void Do(Action order) { _orders.Enqueue(order); _wake.Set(); }
    /// <summary>Its window can be seen now. Nothing moves otherwise.</summary>
    public bool Shown { set { _shown = value; Touch(); } }
    /// <summary>Somebody is there.</summary>
    public void Touch() { Volatile.Write(ref _touched, Environment.TickCount64); _wake.Set(); }

    /// <summary>It is held like this. Null puts all of it away, and <see cref="Put"/> says when that is done.</summary>
    public void Hold(Hands? hands) => Do(() =>
    {
        Touch();
        if (_world is null) { _first = hands; return; }
        if (hands is { } h) _ears?.Turned(_world.Hands, h);
        _world.Hold(hands);
        if (hands is { } now) _sheets.Turn(now.Leaf); else _leaves = true;
    });
    private bool _leaves;
    public void Read(Booklet? book) => Do(() => _sheets.Read(book));

    // ---- Words ----

    private sealed class Slot
    {
        public string? Shown, Wanted;
        public float Seen;
        public ID3D11ShaderResourceView? View;
        public (int W, int H) Size;
        public (string Key, byte[] Pixels, int W, int H)? Next;
    }
    private readonly Dictionary<string, Slot> _slots = new() { ["held"] = new(), ["note"] = new() };
    private readonly Dictionary<string, (string Key, Size Size, Func<double, Visual> Draw)> _wanted = [];
    private readonly ConcurrentQueue<(string Slot, string Key, byte[] Pixels, int W, int H)> _painted = new();
    private volatile float _unit = 1;
    private volatile int _turn;

    /// <summary>Puts words into the middle ("note") or below what is held ("held"). Null for none.</summary>
    /// <param name="draw">Paints them, on another thread.</param>
    /// <param name="size">In units of a screen that is 1080 high.</param>
    public void Say(string slot, string? key, Size size = default, Func<double, Visual>? draw = null)
    {
        lock (_wanted)
        {
            if (key is null) _wanted.Remove(slot); else _wanted[slot] = (key, size, draw!);
            Monitor.PulseAll(_wanted);
        }
        Do(() => { _slots[slot].Wanted = key; Touch(); });
    }

    private void Paint()
    {
        var done = new Dictionary<string, (string, float, int)>();
        while (!_end)
        {
            (string Slot, string Key, Size Size, Func<double, Visual> Draw)? job = null;
            var (unit, turn) = (_unit, _turn);
            lock (_wanted)
            {
                foreach (var gone in done.Keys.Where(k => !_wanted.ContainsKey(k)).ToList()) done.Remove(gone);
                foreach (var (slot, w) in _wanted) if (!done.TryGetValue(slot, out var d) || d != (w.Key, unit, turn)) { job = (slot, w.Key, w.Size, w.Draw); break; }
                if (job is null) { Monitor.Wait(_wanted, 200); continue; }
            }
            var j = job.Value;
            var (w1, h1) = (Math.Max(1, (int)Math.Ceiling(j.Size.Width * unit)), Math.Max(1, (int)Math.Ceiling(j.Size.Height * unit)));
            _painted.Enqueue((j.Slot, j.Key, Ink.Pixels(j.Draw(unit), w1, h1), w1, h1));
            done[j.Slot] = (j.Key, unit, turn);
            _wake.Set();
        }
    }

    private bool Said => _slots.Values.All(s => s.Seen is 0 or 1 && s.Shown == s.Wanted);

    private void Words(Renderer r, List<Panel> panels, float seconds, int width, int height)
    {
        while (_painted.TryDequeue(out var p)) _slots[p.Slot].Next = (p.Key, p.Pixels, p.W, p.H);
        foreach (var (name, s) in _slots)
        {
            if (s.Next is { } n && n.Key == s.Wanted)
            {
                // One that follows another takes its place at once.
                s.View?.Dispose();
                s.View = r.Words(n.Pixels, n.W, n.H);
                (s.Shown, s.Size, s.Next) = (n.Key, (n.W, n.H), null);
            }
            s.Seen = Math.Clamp(s.Seen + seconds * (s.Wanted is not null && s.Shown is not null ? 7 : -11), 0, 1);
            if (s.Seen <= 0 && s.Wanted is null) s.Shown = null;
            if (s.View is null || s.Seen <= 0) continue;
            var (x, y) = (MathF.Round((width - s.Size.W) / 2f), MathF.Round(name == "held" ? height - 14 * height / 1080f - s.Size.H : (height - s.Size.H) / 2f));
            panels.Add(new(s.View, new((x + s.Size.W / 2f) / width * 2 - 1, 1 - (y + s.Size.H / 2f) / height * 2, (float)s.Size.W / width, (float)s.Size.H / height), Ease.Soft(s.Seen)));
        }
    }

    // ---- The thread ----

    private Stage? _stage;
    private Renderer? _renderer;
    private Pictures? _pictures;
    private ID3D11ShaderResourceView? _behind;

    private void Run()
    {
        var timer = Stopwatch.StartNew();
        try
        {
            var painter = new Thread(Paint) { IsBackground = true, Name = "Held words", Priority = ThreadPriority.BelowNormal };
            painter.SetApartmentState(ApartmentState.STA);
            painter.Start();
            _sounds = Task.Run(() => { var f = new Foley(_log, Hears, Wears); f.Ready(Ears.InHand(_thing.Kit), _thing.Skin.For(_thing.Kit).Id); return f; });
            _pictures = new(_thing.Data, _thing.Cover, () => false, _log, _thing.Label, _thing.Side, one: true);
            Loop(timer);
        }
        catch (Exception e) when (!Debugger.IsAttached)
        {
            _log($"what is held over the game stopped: {e}");
            if (!_end) Broken?.Invoke();
        }
        finally
        {
            _end = true;
            lock (_wanted) Monitor.PulseAll(_wanted);
            _pictures?.Dispose();
            _sheets.Dispose();
            try { Drop(); _stage?.Dispose(); } catch (SharpGen.Runtime.SharpGenException) { }
            // The last sound may go on for a moment.
            _ = _sounds?.ContinueWith(async s => { await Task.Delay(1500).ConfigureAwait(false); s.Result.Dispose(); }, TaskContinuationOptions.OnlyOnRanToCompletion);
            Tidy.Soon();
            _ceased.TrySetResult();
        }
    }

    private void Drop()
    {
        _behind?.Dispose();
        foreach (var s in _slots.Values) { s.View?.Dispose(); (s.View, s.Shown, s.Seen) = (null, null, 0); }
        _renderer?.Dispose();
        (_behind, _renderer) = (null, null);
        _pictures?.Forget();
        _turn++; // So that the words are painted again.
    }

    /// <summary>The stage and what draws on it, also after the graphics card was lost.</summary>
    private Renderer Made(Models models, Still? still)
    {
        _stage ??= new Stage(_window, _hdr, true);
        if (_renderer is not null) return _renderer;
        _renderer = new Renderer(_stage.Device, _stage.Context, one: true);
        models.Give(_renderer);
        if (still is not null) { _stage.Fit(); _behind = Light(_stage.Device, _stage.Context, still.Wide((float)_stage.Size.W / _stage.Size.H), _white); }
        return _renderer;
    }

    /// <summary>The picture of the game as light, with all its smaller sizes. <see cref="Renderer"/> makes the same colours of it again.</summary>
    internal static unsafe ID3D11ShaderResourceView Light(ID3D11Device device, ID3D11DeviceContext context, Still still, float white)
    {
        var (w, h) = (still.Width, still.Height);
        var all = GC.AllocateUninitializedArray<Half>(w * h * 4);
        if (still.Hdr)
        {
            var light = new float[1024];
            for (var i = 0; i < light.Length; i++)
            {
                var p = Math.Pow(i / 1023.0, 1 / 78.84375);
                light[i] = (float)(10000 * Math.Pow(Math.Max(0, p - 0.8359375) / (18.8515625 - 18.6875 * p), 1 / 0.1593017578125) / white);
            }
            Parallel.For(0, h, y =>
            {
                var from = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(still.Pixels.AsSpan(y * w * 4, w * 4));
                var to = all.AsSpan(y * w * 4, w * 4);
                for (var x = 0; x < w; x++)
                {
                    var c = from[x];
                    var (r, g, b) = (light[c & 1023], light[c >> 10 & 1023], light[c >> 20 & 1023]);
                    // From the wide colours of the screen to those everything here is worked out in.
                    (to[x * 4], to[x * 4 + 1], to[x * 4 + 2], to[x * 4 + 3]) = ((Half)(1.6605f * r - 0.5877f * g - 0.0728f * b), (Half)(-0.1246f * r + 1.1330f * g - 0.0084f * b), (Half)(-0.0182f * r - 0.1006f * g + 1.1187f * b), Half.One);
                }
            });
        }
        else
        {
            var light = new Half[256];
            for (var i = 0; i < light.Length; i++) light[i] = (Half)Math.Pow(i / 255.0, 2.2);
            Parallel.For(0, h, y =>
            {
                var from = still.Pixels.AsSpan(y * w * 4, w * 4);
                var to = all.AsSpan(y * w * 4, w * 4);
                for (var i = 0; i < from.Length; i += 4) (to[i], to[i + 1], to[i + 2], to[i + 3]) = (light[from[i + 2]], light[from[i + 1]], light[from[i]], Half.One);
            });
        }
        using var t = device.CreateTexture2D(new Texture2DDescription(Format.R16G16B16A16_Float, (uint)w, (uint)h, 1, 0, BindFlags.ShaderResource | BindFlags.RenderTarget, miscFlags: ResourceOptionFlags.GenerateMips));
        fixed (Half* p = all) context.UpdateSubresource(t, 0, null, (nint)p, (uint)w * 8, 0);
        var view = device.CreateShaderResourceView(t);
        context.GenerateMips(view);
        return view;
    }

    private void Loop(Stopwatch timer)
    {
        var models = Prepare(_thing.Kit, _thing.Skin).GetAwaiter().GetResult();
        var shelf = new Shelf([_thing.Game]);
        var world = new World(models, shelf, _pictures!) { Sheets = _sheets, Afloat = true, Alone = _thing.Alone, Skin = _thing.Skin, Wide = 0 };
        world.Look(shelf.Places[0]);
        _pictures!.Around(shelf, shelf.Places[0]);
        _sheets.Open(_thing.Alone ? null : _thing.Game, _thing.Kit);
        var still = _still.GetAwaiter().GetResult();
        var (things, motes, panels) = (new List<Thing>(), new List<Mote>(), new List<Panel>());
        double Now() => timer.Elapsed.TotalSeconds;
        var (last, looked, hz) = (Now(), -10.0, 60.0);
        var (pictures, late, rests, ready) = (0L, 0L, 0, false);
        while (!_end)
        {
            var r = Made(models, still);
            var stage = _stage!;
            if (!stage.Fit()) { Lost(); continue; }
            var (w, h) = stage.Size;
            world.Aspect = (float)w / h;
            if (_unit != h / 1080f) { _unit = h / 1080f; lock (_wanted) Monitor.PulseAll(_wanted); }
            if (!ready)
            {
                // The front of its box is there before anything is seen, and its light, unless that takes too long.
                world.Step(0.02f);
                _pictures.Take(r, 1, 10);
                _pictures.AllIn();
                if ((_pictures.First < 1 || !Renderer.Known(world.Room)) && Now() < 1.6) { _wake.WaitOne(5); continue; }
            }
            if (Now() - looked > 3) { looked = Now(); hz = Stage.RefreshOf(_window); }
            // Nobody does anything: it is held quite still, and the graphics card rests.
            var idle = Environment.TickCount64 - Volatile.Read(ref _touched) > 9000;
            if (ready && (!_shown || idle && rests > 30) && _orders.IsEmpty && _painted.IsEmpty && (!_shown || _pictures.Settled && _sheets.Rests)) { _wake.WaitOne(_shown ? 250 : 20); last = Now(); continue; }
            stage.Wait();
            var now = Now();
            // Whole refreshes, so that small differences of the clock don't show.
            var steps = Math.Max(1, Math.Round((now - last) * hz));
            if (steps > 1 && pictures > 30) late++;
            last = now;
            var seconds = (float)Math.Min(steps / hz, 0.05);
            if (_shown)
            {
                if (_world is null)
                {
                    _world = world;
                    _ears = new(world, s => { if (_sounds is { IsCompletedSuccessfully: true } f) f.Result.Play(s); });
                    if (_first is { } h1) { world.Hold(h1); _sheets.Turn(h1.Leaf); }
                }
                while (_orders.TryDequeue(out var o)) o();
                _pictures.Take(r, seconds, 2);
                world.Life = Math.Clamp(world.Life + (idle ? -seconds : seconds) / 1.5f, 0, 1);
                _sheets.Give(r, seconds);
                var (h0, m0, c0, lid0) = (world.H, world.M, world.C, world.Lids);
                world.Step(seconds);
                _ears!.Step(seconds);
                _ears.Held(h0, world.H, m0, world.M);
                _ears.Loosened(c0, world.C);
                _ears.Opened(lid0, world.Lids);
            }
            if (_sounds is { IsCompletedSuccessfully: true } heard)
            {
                heard.Result.Tend(seconds, 0, world.Skin.For(_thing.Kit).Id);
                heard.Result.Follow(seconds, world, world.Skin.For(_thing.Kit).Id);
            }
            world.Show(things, motes);
            panels.Clear();
            if (_shown) Words(r, panels, seconds, w, h);
            if (pictures == 0) Sharp.Begin(stage.Spare, (float)w * h);
            var scale = Math.Min(Sharp.Scale, Math.Min(1, MathF.Sqrt(8.3e6f / ((float)w * h))));
            var dim = world.Dim;
            r.Draw(stage.Target!, w, h, scale, world.Camera(), world.Screen(), 1, things, motes, panels, _behind, stage.Hdr, _white, world.Time, world.Room, seconds, dim, dim / 0.72f);
            if (!stage.Present(1)) { Lost(); continue; }
            pictures++;
            if (!ready) { ready = true; _log($"held over the game after {timer.ElapsedMilliseconds} ms"); Ready?.Invoke(); continue; }
            rests = world.Life <= 0 && world.Still && _pictures.Settled && _sheets.Rests && Said ? rests + 1 : 0;
            if (Sharp.Seen(r.Took * hz / 1000, scale)) _log($"what is held takes {r.Took:0.0} ms, so it is drawn at {Sharp.Scale:0.00} of the size");
            // This picture was the first one with only the game on it.
            if (_leaves && world.Free && _slots.Values.All(s => s.Seen <= 0)) { _leaves = false; Put?.Invoke(); }
        }
        _log($"held over the game: {pictures} pictures at {hz:0} Hz, {late} late, the last took {_renderer?.Took:0.0} ms at {Sharp.Scale:0.00} of the size");
    }

    private void Lost()
    {
        if (_end) return;
        _log("the graphics card was lost while something was held over the game, starting again");
        try { Drop(); } catch (SharpGen.Runtime.SharpGenException) { }
        try { _stage?.Dispose(); } catch (SharpGen.Runtime.SharpGenException) { }
        _stage = null;
        Thread.Sleep(300);
    }

    /// <summary>Ends in the background. Its window has to be there until <see cref="Gone"/>.</summary>
    public void Dispose()
    {
        _end = true;
        _wake.Set();
        lock (_wanted) Monitor.PulseAll(_wanted);
    }
}
