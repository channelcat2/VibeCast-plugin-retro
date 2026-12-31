using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VibeCast.Retro;

/// <summary>What a game needs to run.</summary>
/// <param name="Memory">The file for what the cartridge remembers, without its ending. Null when the emulator writes it down itself.</param>
internal sealed record Session(GameSystem Console, string? Memory, int Ahead, string Library, string Rom, string Saves, string System, IReadOnlyDictionary<string, string> Options, Device Port1, Device Port2, bool Hdr, int Volume, SoundFilter? Sound, int Finer = 0, float[]? Edges = null, float[]? Unswept = null)
{
    /// <summary>For a game that somebody else runs, and that is run here as well: see <see cref="Far.Netplay"/>.</summary>
    public Far.Following? Follow { get; init; }
    /// <summary>It only gets ready to go on with a game of somebody else. Until <see cref="Runner.Step"/> nothing is seen or heard of it.</summary>
    public bool Standby { get; init; }
}

/// <summary>
/// Runs a game on a thread of its own: it reads the controllers, lets the emulator work out a picture, draws that through the filter and shows it.
/// On a screen whose refresh rate is a multiple of the game's, each picture stays for exactly as many refreshes as the last.
/// </summary>
internal sealed unsafe class Runner : IDisposable
{
    private readonly Session _session;
    private readonly nint _window;
    private readonly Pads _pads;
    private readonly Action<string> _log;
    private readonly ConcurrentQueue<Action<Core>> _orders = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private readonly Room.Lent? _lent;
    private readonly byte[]?[] _frame = new byte[1][];
    private (int W, int H) _frameSize;
    private volatile bool _end, _gone, _paused, _redraw;
    private volatile Showing _showing;
    private Audio? _audio;
    private int _ignored; // 1 when the game goes on. The buttons held then only count once they were let go.
    private readonly int[] _held = new int[5];
    private volatile int _ahead;
    private byte[] _state = [];
    private Battery? _battery;
    private Device _port1, _port2;
    private long _pictures, _ran, _late, _worked;
    private long _went; // Microseconds in which it was not paused.
    private string _way = "";
    private double _answered;
    private int _answers, _missed, _lines;
    private readonly Rest _rest = new();
    private readonly Beat _beat = new();
    private readonly Slowest _slow = new();
    /// <summary>For the log: which pictures took too long, and why.</summary>
    public string Slow => _slow.ToString();
    private Efforts? _efforts;
    private volatile int _program;
    /// <summary>For the log: what the computer did meanwhile, and with which settings. Null for an emulator that runs inside of VibeCast.</summary>
    public string? Effort => _efforts is { } e ? $"{e}; settings {string.Join(", ", _session.Options.OrderBy(o => o.Key, StringComparer.Ordinal).Select(o => $"{o.Key}={o.Value}"))}" : null;

    /// <summary>The sticks of the controllers are sticks for this game as well.</summary>
    public volatile bool Sticks;
    /// <summary>Buttons a keyboard or a remote holds, for player 1.</summary>
    public volatile int Keys;
    /// <summary>The controllers are used for something over the game, which goes on without them.</summary>
    public bool Deaf { get => _deaf; set { if (_deaf && !value) _ignored = 1; _deaf = value; } }
    private volatile bool _deaf;
    /// <summary>VibeCast itself asks for something with the controllers just now, and the game goes on without them.</summary>
    public Func<bool>? Taken { get; init; }
    private bool _taken;
    /// <summary>For DOS, what the right stick does: see <see cref="DosMouse"/>.</summary>
    public volatile string? Aim;
    private readonly DosMouse _dosMouse = new();
    /// <summary>For a computer, the mouse as a remote moves it.</summary>
    public RemotePointer Pointer { get; } = new();
    /// <summary>How far a mouse went since the last picture, and its buttons.</summary>
    public (int X, int Y, bool Left, bool Right) Mouse { get { lock (_wake) return _mouse; } }
    private (int X, int Y, bool Left, bool Right) _mouse;

    /// <summary>Where the picture and the sound go for others, and where their buttons come from. Null while nobody else is in the game.</summary>
    public Far.IShares? Shares { get => _shares; set => _shares = value; }
    private volatile Far.IShares? _shares;

    /// <summary>The first picture is there. On the game's thread, as are the others.</summary>
    public event Action? Started;
    public event Action<string>? Failed;
    internal const string Refused = "This file isn't a supported game, or it's damaged.";
    /// <summary>Somebody quit the game in the game itself, as those for computers can be.</summary>
    public event Action? Over;
    /// <summary>Somebody asked for the menu on a controller.</summary>
    public event Action? MenuAsked;
    /// <summary>Somebody wants it to go faster, but others run the game too. Only the first time.</summary>
    public event Action? TooFast;
    /// <summary>For the Wii U, which of its screens are shown, and somebody wants to see the other one.</summary>
    public string? Screens { get; set; }
    public event Action? OtherScreen;
    private readonly GamePadTouch _touch = new();
    /// <summary>A minute has passed, so it is time to save.</summary>
    public event Action<byte[], BitmapSource?>? Minute;

    /// <param name="lent">The screen when it belongs to the room, which shows the game at first. The game then stands still until its console is turned on.</param>
    public Runner(Session session, nint window, Pads pads, Showing showing, Action<string> log, Room.Lent? lent = null)
    {
        (_lent, _paused) = (lent, lent is not null);
        _standing = session.Standby;
        if (!_standing) lent?.Bind(() => _wake.Set());
        (_session, _window, _pads, _showing, _log, _port1, _port2) = (session, window, pads, showing, log, session.Port1, session.Port2);
        (_ahead, _finer, _options) = (session.Ahead, session.Finer, session.Options);
        _follow = session.Follow;
        _edges = new(session.Unswept ?? session.Edges);
        _thread = new Thread(Run) { IsBackground = true, Name = "Game", Priority = ThreadPriority.AboveNormal };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    public Showing Showing { get => _showing; set { _showing = value; _redraw = true; _wake.Set(); } }
    public bool Paused
    {
        get => _paused;
        set
        {
            if (_paused == value) return;
            _paused = value;
            if (!value) _ignored = 1; else Pointer.Clear();
            _wake.Set();
        }
    }

    public void MoveMouse(int x, int y, bool left, bool right) { lock (_wake) _mouse = (_mouse.X + x, _mouse.Y + y, left, right); }

    /// <summary>A key of a keyboard, for a game that has one.</summary>
    public void Type(uint key, bool down) => _ = Do(c => { c.Type(key, down); return true; });
    /// <summary>Starts again, but with the list of everything that can be started.</summary>
    public void Choose() => _ = Do(c =>
    {
        c.Untype();
        c.Type(DosKeys.LeftShift, true); // The emulator asks for that at this moment.
        c.Reset();
        c.Type(DosKeys.LeftShift, false);
        return true;
    });

    /// <summary>Turns the PC off, puts something else into it and turns it on again.</summary>
    public Task<bool> Rebuild(IReadOnlyDictionary<string, string> options) => Do(c =>
    {
        c.Untype();
        c.Options(_options = options);
        c.Reset();
        return true;
    });

    /// <summary>Does something with the emulator between two pictures. The answer comes on the game's thread. Null when the game has ended.</summary>
    public Task<T?> Do<T>(Func<Core, T> order)
    {
        var done = new TaskCompletionSource<T?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (_end) { done.SetResult(default); return done.Task; }
        _orders.Enqueue(core => { try { done.SetResult(core is null ? default : order(core)); } catch (Exception e) { done.SetException(e); } });
        _wake.Set();
        if (_gone) Drop();
        return done.Task;
    }

    /// <summary>Whoever asked too late hears that the game has ended.</summary>
    private void Drop() { while (_orders.TryDequeue(out var o)) o(null!); }

    public Task<(byte[] State, BitmapSource? Picture)> Save() => Do(c => { var state = c.Save(); c.Touch(); return (state, Snapshot(c)); });

    // ---- When the game moves to another PC of the party, and back ----

    private volatile Far.Distant? _afar;
    private Far.Distant? _known;
    private float? _shape; // Of a picture from afar.
    private volatile bool _standing;
    private Stage? _given;
    /// <summary>While the game runs somewhere else: gets what is held here, and by the others who joined. On the game's thread.</summary>
    public volatile Action<Far.Held[]>? Relays;
    /// <summary>It waits and can go on from anywhere.</summary>
    public event Action? Warmed;
    /// <summary>The game runs somewhere else, and its picture is shown here.</summary>
    public bool Afar => _afar is not null;

    /// <summary>Where the game stands. From then on it waits, and what comes from afar is shown instead, when that is given. Null when it can't be told yet.</summary>
    public Task<byte[]?> Take(Far.Distant? then = null) => Do(c =>
    {
        if (_afar is not null) return null;
        var all = Far.Moment.Of(c, _options, _port1, _port2);
        if (all is not null && then is not null) Look(then);
        return all;
    });
    /// <summary>Goes on from there, whatever was shown before.</summary>
    public Task<bool> Enter(byte[] all) => Do(c =>
    {
        if (!Settle(c, all)) return false;
        Look(null);
        _unseen = true;
        return true;
    });
    /// <summary>Goes on from there for some pictures that nobody sees, while it still waits. The first ones take an emulator longest, so that is over when it counts.</summary>
    public Task<bool> Practise(byte[] all) => Do(c =>
    {
        if (!_standing) return false;
        (c.OnPicture, c.OnSound) = (_keep, null);
        try
        {
            if (!Far.Moment.Enter(c, _session.Console, all, out _)) return false;
            for (var i = 0; i < 4 && !c.Ended; i++) c.Run();
            return !c.Ended;
        }
        finally { (c.OnPicture, c.OnSound) = (_keep, Hear); }
    });
    private bool _unseen; // It has not made a picture since it came here.
    /// <summary>Brings the game that waits here to that place, so that it can be saved.</summary>
    public Task<bool> Place(byte[] all) => Do(c => _afar is not null && Settle(c, all));
    /// <summary>The same with a picture, for the place that is kept every minute.</summary>
    public Task<(byte[] State, BitmapSource? Picture)> Keep(byte[] all) => Do(c => _afar is not null && Settle(c, all) ? (c.Save(), Snapshot(c)) : ([], null));
    /// <summary>Shows what comes from afar.</summary>
    public Task<bool> Watch(Far.Distant from) => Do(_ => { Look(from); return true; });
    /// <summary>The game goes on from where it waits.</summary>
    public Task<bool> GoOn() => Do(_ => { Look(null); return true; });
    /// <summary>It gets the screen now, and begins.</summary>
    public void Step(Stage? stage) { (_given, _stayed) = (stage, true); /* What the stream had written there goes. */ _lent?.Bind(() => _wake.Set()); _standing = false; _wake.Set(); }

    private bool Settle(Core c, byte[] all)
    {
        if (!Far.Moment.Enter(c, _session.Console, all, out var about)) return false;
        (_options, _port1, _port2) = (about!.Options, about.One, about.Two);
        _battery?.Keep(c);
        return true;
    }

    private void Look(Far.Distant? from)
    {
        if (_afar is { } old && from is null) old.Quiet();
        if (from is not null) { from.Wake = () => _wake.Set(); _known = from; }
        _afar = from;
    }

    /// <summary>One look at what comes from afar.</summary>
    private void Watch(Core core, Far.Distant far, ref Stage stage, bool away, double now, nint timer)
    {
        if (Relays is not null) Listen(core, null);
        if (far.Empty) Sleep(timer, 0.003);
        var how = _showing;
        var fresh = far.Next(false, _sound, _mode, _volume);
        if (fresh > 0)
        {
            (_frame[0], _frameSize, _shape, _place) = (far.Picture, far.Size, far.Aspect, 0);
            if (how.NoEdges) fixed (byte* p = _frame[0]) _edges.See(p, _frameSize.W, _frameSize.H);
        }
        if (away) { if (fresh > 0 || _redraw) { _redraw = false; Give(core); } return; }
        if (fresh == 0 && !_redraw && stage.Size == Seen() && !((how.Filter.Moves || Passes) && now - _drawn > 0.012)) return;
        (_redraw, _drawn) = (false, now);
        if (_lent is not null) stage = _lent.Stage;
        stage.Ahead = 1;
        for (var i = 0; i < _holds.Length; i++) _holds[i] = far.Holds is var h && i < h.Length ? h[i] : default;
        stage.Wait();
        Draw(core, ref stage, how, now, 0);
    }
    private double _drawn;
    private float Aspect(Core core) => _shape ?? core.Aspect;

    /// <summary>Goes to a saved place, and shows it at once, also while paused.</summary>
    public Task<bool> Restore(byte[] state, int disc = 0) => Do(c =>
    {
        c.Disc = disc;
        // Some must run a little before they can go anywhere.
        c.OnSound = null;
        var there = c.Restore(state);
        // A PC first has to start, and then the game on it.
        var (dos, since) = (_session.Console.Id == Dos.Id, Stopwatch.GetTimestamp());
        for (var i = 0; i < (dos ? 3000 : 60) && !there && !_end && !c.Ended && Stopwatch.GetElapsedTime(since).TotalSeconds < (dos ? 20 : 5) && (dos || state.Length == c.StateSize || _session.Console.Apart); i++) { c.Run(); there = c.Restore(state); }
        c.OnSound = Hear;
        _log($"a saved place of {state.Length} bytes was {(there ? "loaded" : "not loaded")} after {_ran} pictures, in {Stopwatch.GetElapsedTime(since).TotalMilliseconds:0} ms");
        if (!there) return false;
        if (_paused) { c.OnSound = null; c.Run(); c.OnSound = Hear; _redraw = true; }
        return true;
    });

    /// <summary>Other settings and other things plugged in, while it runs.</summary>
    public Task<bool> Change(IReadOnlyDictionary<string, string> options, Device one, Device two, int volume, int ahead) => Do(c =>
    {
        _ahead = ahead;
        c.Options(_options = options);
        if (one != _port1) c.Plug(0, _port1 = one);
        if (two != _port2)
        {
            c.Plug(1, _port2 = two);
            if (_session.Console.Discs) for (var i = 2; i < 5; i++) c.Plug(i, two);
        }
        _audio?.Volume(_volume = volume);
        return true;
    });

    public Task<bool> Sound(SoundFilter? filter) => Do(_ => { _audio?.Filter(_sound = filter); return true; });
    private int _rate, _volume;
    private IReadOnlyDictionary<string, string> _options = new Dictionary<string, string>();
    private SoundFilter? _sound;
    /// <summary>Whether surround is looked for in the stereo of the game.</summary>
    public Task<bool> Hidden(Audio.Hidden hidden) => Do(_ => { _hidden = hidden; _audio?.Hide(hidden); return true; });
    private Audio.Hidden _hidden;
    /// <summary>Some was found, for the first time. Called on another thread.</summary>
    public event Action? Surrounds;
    private void Hides()
    {
        _audio!.Found = () => { _hidden = Audio.Hidden.Yes; _log("this game has surround in its stereo sound"); Surrounds?.Invoke(); };
        _audio.Hide(_hidden);
    }
    /// <summary>See <see cref="Audio.Surround"/>.</summary>
    public int Surround => _audio?.Surround ?? 0;
    /// <summary>How the sound is spread over the speakers.</summary>
    public Task<bool> Mode(SoundChoice mode) => Do(_ => { _audio?.Mode(_mode = mode); return true; });
    private SoundChoice _mode = new();
    /// <summary>How many speakers Windows has for the game.</summary>
    public int Speakers => _audio?.Speakers ?? 2;

    private Edges _edges;
    /// <summary>How much of each side of the picture is black, for the next time. Null while that isn't known.</summary>
    public float[]? Edges => _edges.Known;

    /// <summary>Where the last picture is on the graphics card, when it stayed there. Then <see cref="_frame"/> has an older one until it is fetched.</summary>
    private nint _place;
    private Action<nint, int, int>? _onCard;
    private bool _noPlace; // It was tried and does not work here.

    /// <summary>Whether nobody but the screen wants the pictures, so that they need not come through memory.</summary>
    private bool OnlyShown => !_noPlace && _shares is null && _session.Unswept is null && !_showing.NoEdges;

    /// <summary>The last picture in memory, also when it stayed on the graphics card.</summary>
    private byte[]? Bytes(Core core)
    {
        if (_place != 0)
        {
            var (show, sound) = (core.OnPicture, core.OnSound);
            (core.OnPicture, core.OnSound) = (_keep, null);
            core.Fetch();
            (core.OnPicture, core.OnSound) = (show, sound);
            if (_place != 0) return null;
        }
        return _frame[0];
    }
    private Core.Picture? _keep;

    /// <summary>The last picture, as the game made it.</summary>
    private BitmapSource? Snapshot(Core core)
    {
        Bytes(core);
        if (_frame[0] is not { } data || _frameSize.W == 0) return null;
        var b = BitmapSource.Create(_frameSize.W, _frameSize.H, 96, 96, PixelFormats.Bgr32, null, data, _frameSize.W * 4);
        b.Freeze();
        return b;
    }

    public Task<bool> Insert(int disc) => Do(c => { c.Disc = disc; return true; });
    /// <summary>The disc that is in the console, from 0.</summary>
    public int Disc => _disc;
    private volatile int _disc, _discs;
    public int Discs => _discs;

    private double _begun, _lastCard, _carded, _filtered, _slowest, _rested;
    private int _filters;
    private (int W, int H) _drawnAt;
    private int _caught;
    /// <summary>For checks and the log.</summary>
    public string Describe() => $"{_frameSize.W}x{_frameSize.H}, {_pictures} pictures, {_ran} of the console, {_late} late, {_worked / Math.Max(1.0, _pictures) / 1000:0.00} ms each{(_carded > 0 ? $" with {1000 * _carded / Math.Max(1, _pictures):0.00} ms for the graphics card" : "")}, {_caught} caught up, {(_filters > 0 ? $"drawn with {_showing.Filter.Id} at {_drawnAt.W}x{_drawnAt.H} in {1000 * _filtered / _filters:0.00} ms and {1000 * _slowest:0.0} at most, " : "")}{(_answers > 0 ? $"shown {1000 * _answered / _answers:0.0} ms after the controllers were read, {_missed} a refresh late, {_beat.Times} times one more could wait, begun {1000 * _rested / Math.Max(1, _pictures):0.0} ms later than it could{(_lines > 0 ? $", {_lines} times a line was ended" : "")}, " : "")}{_way}, sound {_audio?.State.Waiting * 1000:0} ms waiting at {_audio?.State.Ratio:0.0000} from {_rate} Hz, {_audio?.Trouble.Dry} times late, {_audio?.Trouble.Left} times too much, {_mode.Name} for {Speakers} speakers{_audio?.Surround switch { 6 => ", 5.1 from the game", 2 => ", surround decoded from stereo", _ => "" }}";

    /// <summary>
    /// Only keeps the sound until the emulator is done with the picture. Some call this from a stack of their own of a few KB (bsnes does),
    /// where nothing bigger may run: no filter, no sound mode, and nothing that has to be compiled first.
    /// </summary>
    private void Hear(short* data, int frames)
    {
        var fits = Math.Min(frames * 2, _new.Length - _fresh);
        for (var i = 0; i < fits; i++) _new[_fresh + i] = data[i];
        _fresh += fits;
    }
    private void HearWide(short* data, int frames)
    {
        var fits = Math.Min(frames * 6, _newWide.Length - _freshWide);
        for (var i = 0; i < fits; i++) _newWide[_freshWide + i] = data[i];
        _freshWide += fits;
    }
    private readonly short[] _newWide = new short[3 << 17];
    private int _freshWide;
    private readonly short[] _new = new short[1 << 17]; // More than half a second, where a picture has a sixtieth.
    private int _fresh;

    /// <summary>Plays what was heard, from the thread's own stack.</summary>
    private void Sound()
    {
        if (_fresh == 0) return;
        _shares?.Heard(_new.AsSpan(0, _fresh), _rate);
        // An old speaker, which a sound filter is, takes both sides and not six.
        if (_freshWide > 0 && _sound is null) fixed (short* s = _newWide) _audio?.Add(s, _freshWide / 6, 6);
        else fixed (short* s = _new) _audio?.Add(s, _fresh / 2);
        (_fresh, _freshWide) = (0, 0);
    }

    private void Run()
    {
        Core? core = null, twin = null;
        Stage? stage = null;
        var task = 0u;
        var mm = AvSetMmThreadCharacteristicsW("Games", ref task);
        var timer = Timer();
        try
        {
            (Core.Unwanted, Core.Patience) = (() => _end, _session.Console.Patience);
            core = Core.Load(_session.Library, _session.Rom, _session.Saves, _session.System, _session.Options, _session.Port1, _session.Port2);
            if (core is null && _end) return;
            if (core is null) { Failed?.Invoke(_session.Console.Id == "ps3" ? "Couldn't start this game. It may be damaged or encrypted. Encrypted games need a .dkey file with the same name in the same folder." : _session.Console.Id == WiiU.Id ? "Couldn't start this game. It may be damaged, or its key may be wrong or missing. " + WiiU.Where : _session.Console.Id == "genesis" && Core.NeedsSvp(_session.Rom) ? "Virtua Racing isn't supported yet. Its cartridge has a special 3D chip." : Path.GetFileName(_session.Library) == Myst.Library ? "This edition of Myst isn't supported. The Windows versions work: the original, Masterpiece Edition and the 25th anniversary edition." : Refused); return; }
            if (_follow is { Two: true } && (twin = core.Twin(_session.Library, _session.Rom, _session.Saves, _session.System, _session.Options, _session.Port1, _session.Port2)) is null) { Failed?.Invoke("the game can't be started twice"); return; }
            core.Use();
            if (_follow is null && _session.Console.Id == Arcade.Id) Arcade.Settle(core, _session.Rom, _session.Saves);
            _battery = _session.Memory is { } m ? new Battery(m, _log) : null;
            _battery?.Give(core);
            _audio = new Audio(_rate = core.SampleRate, _log);
            _audio.Volume(_volume = _session.Volume);
            _audio.Filter(_sound = _session.Sound);
            core.OnSound = Hear;
            core.OnWide = HearWide;
            Hides();
            // How others shake comes from where the game is run.
            if (_follow is null) core.OnShake = (player, strong, weak) => { var s = _shares; for (var i = 0; i < 5; i++) if ((s?.Mine(i) ?? i) == player) _pads.Shake(i, strong, weak); _shares?.Shake(player, strong, weak); };
            var rim = _session.Console.Id == "n64" && _session.Unswept is null ? new Rim() : null;
            core.OnPicture = _keep = (data, w, h, pitch) =>
            {
                (_place, _shape) = (0, null);
                if (_frame[0]?.Length != w * h * 4) _frame[0] = new byte[w * h * 4];
                _frameSize = (w, h);
                fixed (byte* to = _frame[0]) for (var y = 0; y < h; y++) Buffer.MemoryCopy((byte*)data + y * pitch, to + y * w * 4, w * 4, w * 4);
                if (rim is not null)
                {
                    var before = rim.Found;
                    fixed (byte* p = _frame[0]) rim.See(MemoryMarshal.Cast<byte, uint>(core.Memory(2)), p, w, h); // 2: what the console works with.
                    if (before is null && rim.Found is { } now) _edges = new(now); // Until now the rubbish counted as picture.
                }
                if ((_session.Unswept ?? rim?.Found) is { } u) fixed (byte* p = _frame[0]) VibeCast.Retro.Edges.Sweep(p, w, h, u);
                if (_showing.NoEdges) fixed (byte* p = _frame[0]) _edges.See(p, w, h);
            };
            _onCard = _session.Console.Apart ? (place, w, h) => (_place, _frameSize, _shape) = (place, (w, h), null) : null;
            (_disc, _discs) = (core.Disc, core.Discs);
            if (_standing)
            {
                (core.OnPicture, core.OnSound) = (null, null);
                while (core.Ran < Far.Netplay.Warm && !core.Ended && !_end) core.Run();
                (core.OnPicture, core.OnSound) = (_keep, Hear);
                if (core.Ended) { Failed?.Invoke("the emulator can't go on with this game"); return; }
                Warmed?.Invoke();
                while (_standing && !_end) { while (_orders.TryDequeue(out var o)) o(core); _wake.WaitOne(50); }
                if (_end) return;
            }
            stage = _lent?.Stage ?? _given ?? new Stage(_window, _session.Hdr);
            _given = null;
            _program = core.Program;
            if (_program != 0) _efforts = new(_session.Library, () => (_program, Interlocked.Read(ref _pictures), Interlocked.Read(ref _ran), Interlocked.Read(ref _worked), Interlocked.Read(ref _went)));
            Loop(core, twin, ref stage, timer);
        }
        catch (Exception e)
        {
            _log($"the game stopped: {e}");
            Failed?.Invoke("The game stopped because of an error.");
        }
        finally
        {
            _end = true;
            _efforts?.Dispose();
            _pads.Calm();
            core?.Use();
            while (_orders.TryDequeue(out var o)) o(core is { Ended: true } ? null! : core!);
            if (!HandsOver) _lent?.End();
            if (_lent is null) try { stage?.Dispose(); } catch (Exception e) { _log($"{e.Message}"); }
            _audio?.Dispose();
            _known?.Dispose();
            _given?.Dispose();
            if (core is { Ended: false }) _battery?.Keep(core);
            if (twin is not null) { twin.Use(); twin.Close(); core!.Use(); }
            core?.Close();
            CloseHandle(timer);
            if (mm != 0) AvRevertMmThreadCharacteristics(mm);
            _gone = true;
            Drop();
        }
    }

    private readonly Far.Following? _follow;
    /// <summary>Another one goes on with the screen that the room lends.</summary>
    public volatile bool HandsOver;

    private void Loop(Core core, Core? twin, ref Stage stage, nint timer)
    {
        var (seen, heard) = (core.OnPicture, core.OnSound);
        void Loud(bool on) => (core.OnPicture, core.OnSound) = on ? (seen, heard) : (null, null);
        var clock = Stopwatch.StartNew();
        double Now() => clock.Elapsed.TotalSeconds;
        var (looked, saved, started, sounding) = (-10.0, Now(), false, false);
        _beat.Begin(Now());
        var hz = 60.0;
        Action? live = null;
        var lent = true;
        while (!_end)
        {
            while (_orders.TryDequeue(out var o)) { o(core); (_disc, _program) = (core.Disc, core.Program); }
            // The room has the screen: the game goes by the clock, and its pictures go onto the glass of the television there.
            var away = _lent?.Look() == true;
            // Also a game that is paused gives the room its picture of now, not the last one from before it had the screen.
            if (away && !lent) _redraw = true;
            lent = away;
            if (_afar is { } far)
            {
                if (sounding) { core.Untype(); _pads.Calm(); _audio!.Play(sounding = false); _battery?.Keep(core); }
                Watch(core, far, ref stage, away, Now(), timer);
                _beat.Begin(Now());
                _begun = 0;
                if (!started && _frameSize.W > 0) { started = true; Started?.Invoke(); }
                continue;
            }
            if (_paused)
            {
                if (sounding) { core.Untype(); _pads.Calm(); _audio!.Play(sounding = false); _battery?.Keep(core); }
                if (_unseen)
                {
                    // It came here while it is paused, and there must be something to see, for the others too.
                    (_unseen, core.OnSound, core.OnCard) = (false, null, null);
                    core.Run();
                    core.OnSound = heard;
                    if (_shares is not null && Bytes(core) is { } first) _shares.Seen(first, _frameSize.W, _frameSize.H, core.Aspect, core.Fps);
                    _redraw = true;
                }
                var how = _showing;
                // The last one before it was paused may be one that the room could not take.
                if (away) { if (_redraw || _place != 0 && _lent!.Refuses) { _redraw = false; Give(core); } _wake.WaitOne(100); }
                else if (_redraw || how.Filter.Moves || Passes || stage.Size != Seen())
                {
                    _redraw = false;
                    stage.Wait();
                    Draw(core, ref stage, how, Now(), 1);
                    if (!how.Filter.Moves && !Passes) _wake.WaitOne(100);
                    else Sleep(timer, 0.012);
                }
                else _wake.WaitOne(100);
                _beat.Begin(Now());
                _begun = 0;
                continue;
            }
            _unseen = false;
            if (_lent is not null) stage = _lent.Stage;
            if (Now() - looked > 3) { looked = Now(); hz = Stage.RefreshOf(_window); }
            // A 60 Hz screen shows each picture once, a 120 Hz one twice. When the rates are further apart than sound can follow unheard, a clock sets the pace.
            var times = Math.Round(hz / core.Fps);
            var locked = times is >= 1 and <= 4 && Math.Abs(hz / times / core.Fps - 1) < 0.005 && !core.FastForward && !away && _follow is null;
            var pace = _follow?.Speed ?? 1;
            var period = locked ? times / hz : 1 / core.Fps / pace;
            _way = locked ? $"with the screen, {hz:0} Hz" : $"by the clock, screen {hz:0} Hz";
            if (!away)
            {
                stage.Wait();
                if (stage.Carded() is { } card) { _lastCard = card; if (locked) _rest.Carded(card); (_filtered, _filters, _slowest) = (_filtered + card, _filters + 1, Math.Max(_slowest, card)); }
                if (stage.Answered() is ({ } took and < 0.25, var after))
                {
                    (_answered, _answers) = (_answered + took, _answers + 1);
                    if (locked) { stage.Hurry(took, period); _lines = stage.Lines; }
                    if (locked && after > period * 1.25) { _missed++; _rest.Missed(); _beat.Missed(Now()); }
                }
            }
            var now = Now();
            core.OnCard = OnlyShown && !(away && _lent!.Refuses) ? _onCard : null;
            if (core.FastForward) _beat.Begin(now);
            var gate = _beat.Gate(period, locked);
            if (now < gate) { Sleep(timer, gate - now); now = Now(); }
            var behind = _beat.Behind(now);
            var late = _beat.Late(now, period);
            var extra = 0.0;
            if (late && started) { _late++; if (locked) _beat.Missed(now); }
            var paced = locked || away && !core.FastForward && _follow is null;
            if (paced && started && _shares?.Lead is null && _beat.Catches(now, period, _audio!.Short))
            {
                Loud(false);
                core.OnSound = heard;
                core.Run();
                core.OnPicture = seen;
                Sound();
                _ran++;
                _caught++;
                extra = Now() - now;
                now = Now();
                _beat.Caught(now, period);
            }
            else _beat.Next(now, behind, period, locked);
            if (locked && !_beat.Two && _rest.Before(period) is > 0.0005 and var rest) { Sleep(timer, rest); now = Now(); _rested += rest; }
            var began = Stopwatch.GetTimestamp();
            Far.Leading? lead = null;
            if (_follow is { } follow)
            {
                var stepped = follow.Step(core, twin, Loud);
                core.Use();
                follow.Shown.AsSpan().CopyTo(_holds);
                if (core.Ended || twin?.Ended == true) { Failed?.Invoke("the emulator can't go on with this game"); return; }
                if (!stepped)
                {
                    // It waits for the others.
                    _fresh = 0;
                    if (!away) Draw(core, ref stage, _showing, now, 0);
                    continue;
                }
            }
            else
            {
                lead = _shares?.Lead;
                if (!away) stage.Asked = Stopwatch.GetTimestamp();
                Listen(core, lead);
                if (lead is not null) core.Run();
                else if (_ahead > 0 && !core.FastForward && core.Ran > Far.Netplay.Warm) RunAhead(core, _ahead);
                else
                {
                    // A game for the GameCube asks for the controllers when its picture is nearly over, so they are read until then.
                    if (_session.Console.Id == "gc" && _shares is null) core.Live = live ??= () => Listen(core, null);
                    core.Run();
                    core.Live = null;
                    if (!away && core.Read > stage.Asked) stage.Asked = core.Read;
                }
            }
            if (core.Ended && _session.Console.Computer) { Over?.Invoke(); return; }
            if (core.Ended) { _log("the emulator gave this game up"); Failed?.Invoke("The emulator can't continue this game. The file may be damaged."); return; }
            if (core.FastForward) { core.Run(); core.Run(); }
            _ran += core.FastForward ? 3 : 1;
            var emulated = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
            Sound();
            if (core.SampleRate != _rate)
            {
                _audio!.Dispose();
                _audio = new Audio(_rate = core.SampleRate, _log);
                _audio.Volume(_volume);
                _audio.Filter(_sound);
                _audio.Mode(_mode);
                Hides();
                sounding = false;
            }
            if (!away) stage.Ahead = _beat.Two && locked ? 2 : 1;
            if (away) Give(core);
            else Draw(core, ref stage, _showing, now, locked ? (int)times : core.FastForward ? 1 : 0);
            if (_shares is not null && Bytes(core) is { } made) _shares?.Seen(made, _frameSize.W, _frameSize.H, core.Aspect, core.Fps);
            _carded += core.CardTime;
            _worked += (long)Stopwatch.GetElapsedTime(began).TotalMicroseconds;
            var needs = Stopwatch.GetElapsedTime(began).TotalSeconds;
            if (locked) { _rest.Took(needs); _beat.Took(now, needs + _lastCard, period); }
            if (started) _slow.Add(new(now, emulated, core.CardTime * 1000, needs * 1000 - emulated, extra * 1000, _begun > 0 ? (now - _begun) * 1000 : 0), _audio!.Trouble.Dry);
            if (_begun > 0) Interlocked.Add(ref _went, (long)((now - _begun) * 1e6));
            _begun = now;
            if (!sounding) { _audio!.Play(sounding = true); }
            _audio!.Steer(locked ? hz / times / core.Fps : pace);
            _pictures++;
            if (!started && _pictures >= 2 && _frameSize.W > 0) { started = true; Started?.Invoke(); }
            if (now - saved > 60)
            {
                _battery?.Keep(core);
                // While others run the game too, it takes the place that was kept anyway.
                if (Minute is null || _session.Console.Apart) saved = now;
                else if (lead is null || !Far.Netplay.Guesses(_session.Console)) { saved = now; Minute(core.Save(), Snapshot(core)); }
                else if (lead.State is { } state) { (saved, lead.State) = (now, null); Minute(state, Snapshot(core)); }
                else lead.Wanted = true;
            }
        }
    }

    /// <summary>Shows what will be there some pictures later if the buttons stay as they are, and then goes back.</summary>
    private void RunAhead(Core core, int pictures)
    {
        var show = core.OnPicture;
        core.OnPicture = null;
        core.Run();
        var size = core.Save(ref _state);
        if (size == 0) { core.OnPicture = show; return; }
        core.OnSound = null;
        for (var i = 1; i <= pictures; i++)
        {
            if (i == pictures) core.OnPicture = show;
            core.Run();
        }
        core.OnPicture = show;
        core.OnSound = Hear;
        core.Restore(_state, size);
    }

    /// <summary>Shows words over the picture for some seconds.</summary>
    public void Say(Words words) => _ = Do(_ => { _says = (words, 0); return true; });
    /// <summary>Takes those words away early, when they are still there.</summary>
    public void Unsay(Words words) => _ = Do(_ => { _unsaid = words; return true; });
    private Words? _unsaid;
    private (Words Words, double From)? _says;
    /// <summary>Words over the picture, for as long as they are true.</summary>
    public Words? Stays { set { _stays = value; _redraw = true; _wake.Set(); } }
    private volatile Words? _stays;
    private bool _stayed;

    /// <summary>The people beside the picture of a shared game.</summary>
    public Far.SideView? Sides { set { if (_sides == value) return; _sides = value; _redraw = true; _wake.Set(); } }
    private volatile Far.SideView? _sides;
    private readonly Far.Held[] _holds = new Far.Held[5];
    /// <summary>How the game goes over to somebody else, while it does.</summary>
    public Far.Passing? Passing { set { if (_passing == value) return; _passing = value; _redraw = true; _wake.Set(); } }
    private volatile Far.Passing? _passing;
    /// <summary>Something moves beside the game, also while that is paused.</summary>
    private bool Passes => _passing?.Over(Far.Entrance.Now) == false || _sides?.Gear?.Moving(Far.Entrance.Now) == true;

    private (int, int) Seen() { GetClientRect(_window, out var r); return (Math.Max(8, r.R), Math.Max(8, r.B)); }

    /// <summary>How many lines the console sent for the last picture. 0 when nobody knows.</summary>
    private int Lines(Core core) => _shape is not null ? 0 : core.Lines is > 0 and var known ? known : Fit.LinesOf(_frameSize.H, Finer);
    /// <summary>See <see cref="Fit.Finer"/>.</summary>
    public int Finer { get => _finer; set => _finer = value; }
    private volatile int _finer;

    /// <summary>What is on the screen now, or null when that can't be had.</summary>
    public Task<Still?> Still()
    {
        var wants = new TaskCompletionSource<Still?>(TaskCreationOptions.RunContinuationsAsynchronously);
        (_still, _redraw) = (wants, true);
        _wake.Set();
        return wants.Task;
    }
    private volatile TaskCompletionSource<Still?>? _still;

    private void Give(Core core)
    {
        if (_frameSize.W == 0) return;
        // A fine picture has 15 MB and more, and through memory it would be copied four times. A game that is paused has only one to give, which must arrive.
        if (_place != 0 && !_paused && !_lent!.Refuses) _lent.Give(_place, _frameSize.W, _frameSize.H, Aspect(core), Lines(core), _edges.Now);
        else if (Bytes(core) is { } data) _lent!.Give(data, _frameSize.W, _frameSize.H, Aspect(core), Lines(core), _edges.Now);
    }

    private void Draw(Core core, ref Stage stage, Showing how, double time, int refreshes)
    {
        if (_frameSize.W == 0) return;
        if (_place != 0 && !stage.Take(_place, _frameSize.W, _frameSize.H, Lines(core), _edges.Now))
        {
            _noPlace = true;
            _log("pictures can't stay on the graphics card here, so they go through memory");
            if (Bytes(core) is null) return;
        }
        if (_place == 0) fixed (byte* p = _frame[0]) stage.Take((nint)p, _frameSize.W, _frameSize.H, _frameSize.W * 4, Lines(core), _edges.Now);
        if (_says is { } says)
        {
            // It comes and goes softly, and not while the menu says it all.
            if (says.From == 0) _says = says = (says.Words, time);
            if (says.Words == _unsaid && time - says.From < 5.3) _says = says = (says.Words, time - 5.3);
            var at = time - says.From;
            stage.Say = _paused || at > 6 ? (null, 0) : (says.Words, (float)Math.Clamp(Math.Min(at / 0.3, (6 - at) / 0.7), 0, 1));
            if (at > 6 || _paused) _says = null;
        }
        if (_stays is { } stays) (stage.Say, _stayed) = ((stays, 1), true);
        else if (_stayed) (stage.Say, _stayed) = ((null, 0), false);
        stage.Sides = (_sides, _paused ? null : _holds);
        stage.Passing = _passing;
        _drawnAt = stage.Size;
        if (_still is { } still) (stage.Wanted, _still) = (still, null);
        if (stage.Show(how, Aspect(core), time, refreshes)) return;
        _log("the graphics card was lost, starting it again");
        stage.Dispose();
        Thread.Sleep(300);
        stage = new Stage(_window, _session.Hdr, _lent is not null) { Ahead = 1 };
        if (_lent is not null) _lent.Stage = stage;
        _redraw = true;
    }

    internal static nint Timer() => CreateWaitableTimerExW(0, 0, 2, 0x1F0003);
    internal static void Close(nint timer) => CloseHandle(timer);
    internal static void Sleep(nint timer, double seconds)
    {
        if (seconds * 1e7 < 1) return;
        Wake(timer, seconds);
        WaitForSingleObject(timer, 1000);
    }
    /// <summary>Whoever waits for the timer goes on after this long.</summary>
    internal static void Wake(nint timer, double seconds) => SetWaitableTimer(timer, -(long)(seconds * 1e7), 0, 0, 0, false);

    // ---- Buttons ----

    private readonly Dictionary<Pad, MenuButton> _menus = [];
    /// <summary>One of <see cref="MenuButton.Ways"/>.</summary>
    public volatile string MenuWith = MenuButton.Back;
    private float _restX, _restY;
    private bool _toldSlow;

    /// <param name="lead">When others run the game too: then what everybody holds goes out before the picture is worked out.</param>
    /// <summary>A bit for each player who has a controller. A remote or a keyboard is the first one too.</summary>
    internal static int Seats(IEnumerable<int> players) => players.Where(p => p is >= 0 and <= 4).Aggregate(1, (all, p) => all | 1 << p);

    private void Listen(Core core, Far.Leading? lead)
    {
        Span<int> now = stackalloc int[5];
        var shares = _shares;
        var keys = shares?.Keys ?? 0; // Below 0 while somebody here only watches.
        if (keys >= 0) now[keys] = Keys;
        core.Sticks.AsSpan().Clear();
        core.Triggers.AsSpan().Clear();
        var pressed = _session.Console.Triggers;
        var tick = Environment.TickCount64;
        var (menu, fast, stick, firing) = (false, false, (X: 0f, Y: 0f), (Fire: false, Cursor: false, Turbo: false, Pause: false));
        fixed (int* n = now)
        {
            var to = n;
            var taken = Taken?.Invoke() == true;
            if (_taken && !taken) _ignored = 1;
            _taken = taken;
            if (!_deaf && !taken) _pads.Read(all =>
            {
                if (_session.Console.Id == "ps3") core.Plugged = Seats(all.Select(p => shares?.Mine(p.Player) ?? p.Player).Concat(shares?.Sides.Select(s => s.Player) ?? []));
                foreach (var p in all)
                {
                    if (p.Player is < 0 or > 4) continue;
                    var b = p.Buttons;
                    if (!_menus.TryGetValue(p, out var asks)) _menus[p] = asks = new();
                    menu |= asks.Look(p, ref b, MenuWith, _session.Console, tick);
                    var player = shares?.Mine(p.Player) ?? p.Player;
                    if (player < 0) continue;
                    to[player] |= b;
                    if (Sticks) core.Sticks[player] = (Dead(p.Axis(0)), Dead(p.Axis(1)), Dead(p.Axis(2)), Dead(p.Axis(3)));
                    if (pressed) core.Triggers[player] = (Math.Max(core.Triggers[player].L, p.Far(Button.L2)), Math.Max(core.Triggers[player].R, p.Far(Button.R2)));
                    fast |= p.Holds(Button.Fast);
                    if (player != 0) continue;
                    stick = (Dead(p.Axis(0)) + Way(b, Button.Right) - Way(b, Button.Left), Dead(p.Axis(1)) + Way(b, Button.Down) - Way(b, Button.Up));
                }
            });
        }
        if (shares is not null)
        {
            shares.Read(now, core.Sticks, lead?.Frame, pressed ? core.Triggers : null);
            if (_afar is not null)
            {
                // Whoever runs the game gets it as it would be given to the emulator here.
                if (menu) MenuAsked?.Invoke();
                if (_ignored == 1) { for (var i = 0; i < 5; i++) _held[i] = now[i]; _ignored = 2; }
                var all = new Far.Held[5];
                for (var i = 0; i < 5; i++) { _held[i] &= now[i]; LetGo(core, i); all[i] = new(now[i] & ~_held[i], core.Sticks[i].X, core.Sticks[i].Y, core.Sticks[i].OtherX, core.Sticks[i].OtherY, core.Triggers[i].L, core.Triggers[i].R); }
                if (_session.Console.Id == "n64" && (Keys & Cross) != 0 && keys >= 0) all[keys] = new(all[keys].Buttons & ~Cross, Full(all[keys].Buttons, Button.Right) - Full(all[keys].Buttons, Button.Left), Full(all[keys].Buttons, Button.Down) - Full(all[keys].Buttons, Button.Up), all[keys].OtherX, all[keys].OtherY);
                Relays?.Invoke(all);
                return;
            }
            for (var i = 0; i < 5; i++) _holds[i] = new(now[i], core.Sticks[i].X, core.Sticks[i].Y, core.Sticks[i].OtherX, core.Sticks[i].OtherY);
            shares.Show(_holds);
        }
        if (_session.Console.Id == WiiU.Id && keys >= 0)
        {
            (int X, int Y, bool Left) moved;
            lock (_wake) { moved = (_mouse.X, _mouse.Y, _mouse.Left); _mouse = (0, 0, _mouse.Left, _mouse.Right); }
            var (swap, down) = _touch.Look(ref now[keys], ref core.Sticks[keys], Screens, moved);
            if (swap) OtherScreen?.Invoke();
            core.Finger = (_touch.At.X, _touch.At.Y, down);
        }
        if (menu) MenuAsked?.Invoke();
        if (_ignored == 1) { for (var i = 0; i < 5; i++) _held[i] = now[i]; _ignored = 2; }
        var wii = _session.Console.Id == Remote.Id;
        var (kind, use) = wii ? (Setting(Remote.Kind), Setting(Remote.Stick)) : default;
        for (var i = 0; i < 5; i++)
        {
            _held[i] &= now[i];
            LetGo(core, i);
            core.Held[i] = wii ? Remote.Wire(now[i] & ~_held[i], kind) : _session.Console.Wire(now[i] & ~_held[i]);
        }
        if (wii)
        {
            for (var i = 0; i < 5; i++) core.Points[i] = Remote.Aim(core.Points[i], core.Sticks[i].OtherX, core.Sticks[i].OtherY, core.Held[i], kind, use, core.Fps);
            if (keys >= 0 && Remote.Points(kind ?? ""))
            {
                (int X, int Y, bool Left, bool Right) at;
                lock (_wake) { at = _mouse; _mouse = (0, 0, at.Left, at.Right); }
                // The arrows of a keyboard or a remote control point as well, unless they are the cross with which nearly every game held sideways is played.
                var (k, p) = (kind == Remote.Sideways ? 0 : Keys & ~_held[keys], core.Points[keys]);
                if ((k & Cross) != 0) core.Held[keys] &= ~(k & Cross);
                p = Remote.Aim(p, 0.6f * (Full(k, Button.Right) - Full(k, Button.Left)), 0.6f * (Full(k, Button.Down) - Full(k, Button.Up)), 0, kind, Remote.Point, core.Fps);
                core.Points[keys] = (Math.Clamp(p.X + at.X / 700f, -1, 1), Math.Clamp(p.Y + at.Y / 400f, -1, 1));
                core.Held[keys] |= (at.Left ? 1 << (int)Button.B : 0) | (at.Right ? 1 << (int)Button.R2 : 0);
            }
        }
        // Arrow keys and a remote stand for what nearly every game is played with, which on this one is the stick.
        if (_session.Console.Id == "n64" && (Keys & Cross) != 0 && keys >= 0)
        {
            var k = Keys & ~_held[keys];
            core.Held[keys] &= ~Cross;
            core.Sticks[keys] = (Full(k, Button.Right) - Full(k, Button.Left), Full(k, Button.Down) - Full(k, Button.Up), core.Sticks[keys].OtherX, core.Sticks[keys].OtherY);
        }
        // Where everybody runs the game, all of them go through it at one pace.
        core.FastForward = fast && lead is null;
        if (fast && lead is not null && !_toldSlow) { _toldSlow = true; TooFast?.Invoke(); }
        if (lead is not null)
        {
            var all = new Far.Held[5];
            for (var i = 0; i < 5; i++) all[i] = Far.Msg.Round(new(now[i] & ~_held[i], core.Sticks[i].X, core.Sticks[i].Y, core.Sticks[i].OtherX, core.Sticks[i].OtherY));
            if (_session.Console.Id == "n64" && (Keys & Cross) != 0 && keys >= 0) all[keys] = all[keys] with { Buttons = all[keys].Buttons & ~Cross };
            lead.Step(core, all, _shares?.Leads ?? [], (new(_options), _port1, _port2));
            Far.Netplay.Put(core, _session.Console, all);
        }

        if (_session.Console.Computer)
        {
            // What a controller does there is up to the emulator, but for the mouse of a DOS game.
            var by = _session.Console.Id == Dos.Id && Path.GetFileName(_session.Library) != Myst.Library ? _dosMouse.Look(ref core.Held[0], ref core.Sticks[0], Aim, core.Named, core.Fps) : default;
            var far = Pointer.Step(1 / Math.Clamp(core.Fps, 20, 240), tick);
            lock (_wake) { core.MouseMove = (core.MouseMove.X + _mouse.X + by.X + far.X, core.MouseMove.Y + _mouse.Y + by.Y + far.Y, _mouse.Left || by.Left || far.Left, _mouse.Right || by.Right || far.Right); _mouse = (0, 0, _mouse.Left, _mouse.Right); }
            return;
        }
        var mouse = _port1 == Device.Mouse || _port2 == Device.Mouse;
        if (!mouse && _port2 != Device.SuperScope) return;
        (int X, int Y, bool Left, bool Right) m;
        lock (_wake) { m = _mouse; _mouse = (0, 0, m.Left, m.Right); }
        var one = core.Held[0];
        bool Has(Button b) => (one & (1 << (int)b)) != 0;
        if (mouse)
        {
            // Slowly pushed, the stick moves by less than a point each time, so the rest is kept.
            (_restX, _restY) = (_restX + stick.X * 4, _restY + stick.Y * 4);
            var (x, y) = ((int)_restX, (int)_restY);
            (_restX, _restY) = (_restX - x, _restY - y);
            core.MouseMove = (core.MouseMove.X + m.X + x, core.MouseMove.Y + m.Y + y, m.Left || Has(Button.B) || Has(Button.Y), m.Right || Has(Button.A) || Has(Button.X));
        }
        else
        {
            var a = core.Aim;
            core.Aim = (Math.Clamp(a.X + m.X / 1400f + stick.X * 0.014f, 0, 1), Math.Clamp(a.Y + m.Y / 1050f + stick.Y * 0.016f, 0, 1),
                m.Left || Has(Button.B) || Has(Button.R), m.Right || Has(Button.A) || Has(Button.L), Has(Button.X), Has(Button.Start));
        }
    }

    /// <summary>A trigger that is still held from the menu does nothing, as any other button, until it was let go.</summary>
    private void LetGo(Core core, int player)
    {
        var (t, was) = (core.Triggers[player], _held[player]);
        core.Triggers[player] = ((was >> (int)Button.L2 & 1) != 0 ? 0 : t.L, (was >> (int)Button.R2 & 1) != 0 ? 0 : t.R);
    }

    private string? Setting(string name) => (_options.Count > 0 ? _options : _session.Options).GetValueOrDefault(name);
    private const int Cross = 1 << (int)Button.Up | 1 << (int)Button.Down | 1 << (int)Button.Left | 1 << (int)Button.Right;
    private static float Full(int held, Button b) => (held & (1 << (int)b)) != 0 ? 1 : 0;
    private static float Way(int held, Button b) => (held & (1 << (int)b)) != 0 ? 0.6f : 0;
    internal static float Dead(float v) => Math.Abs(v) < 0.18f ? 0 : v;

    /// <summary>Ends the game and waits until it has saved.</summary>
    public void Dispose()
    {
        _end = true;
        _wake.Set();
        if (Thread.CurrentThread != _thread) _thread.Join(5000);
    }

    private struct Box { public int L, T, R, B; }
    [DllImport("user32")] private static extern bool GetClientRect(nint hwnd, out Box r);
    [DllImport("avrt", CharSet = CharSet.Unicode)] private static extern nint AvSetMmThreadCharacteristicsW(string task, ref uint index);
    [DllImport("avrt")] private static extern bool AvRevertMmThreadCharacteristics(nint handle);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern nint CreateWaitableTimerExW(nint security, nint name, uint flags, uint access);
    [DllImport("kernel32")] private static extern bool SetWaitableTimer(nint timer, in long due, int period, nint routine, nint arg, bool resume);
    [DllImport("kernel32")] private static extern uint WaitForSingleObject(nint handle, uint ms);
    [DllImport("kernel32")] private static extern bool CloseHandle(nint handle);
}
