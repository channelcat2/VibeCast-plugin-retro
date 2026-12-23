using System.Collections.Concurrent;
using VibeCast.Core;

namespace VibeCast.Retro.Far;

/// <summary>
/// A game that runs at somebody else's: draws the pictures and plays the sound that arrive, on a thread of its own, and sends what the
/// controllers here hold, on another. With netplay the game runs here too, and then this is only the line and the buttons.
/// </summary>
internal sealed class Joining : IDisposable
{
    private readonly nint _window;
    private readonly bool _hdr;
    private readonly Room.Lent? _lent;
    private readonly Pads _pads;
    private readonly Action<string> _log;
    private readonly string _who = Guid.NewGuid().ToString("N");
    private readonly GuestLine _wire;
    private readonly ConcurrentQueue<byte[]> _came = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _buttons;
    private Thread? _screen;
    private volatile bool _rest;
    private readonly Dictionary<Pad, MenuButton> _menus = [];
    private volatile bool _end, _redraw, _ready;
    private volatile Info? _info;
    private volatile Showing _showing;
    private long _pictures, _behind;
    private int _delay;

    /// <summary>What a keyboard or a remote holds.</summary>
    public volatile int Keys;
    /// <summary>The controllers are used for something else.</summary>
    public volatile bool Deaf;
    /// <summary>VibeCast itself asks for something with them just now.</summary>
    public Func<bool>? Taken { get; init; }
    public volatile string MenuWith = MenuButton.Back;
    /// <summary>Its console is not turned on yet, in the room.</summary>
    public volatile bool Silent;
    public SoundFilter? Filter { get => _filter; set => _filter = value; }
    private volatile SoundFilter? _filter;
    public SoundChoice Mode { get => _mode; set => _mode = value; }
    private volatile SoundChoice _mode = new();

    /// <summary>The first picture is there. On another thread, as are the others.</summary>
    public event Action? Started;
    /// <summary>Who plays, or what is played, is another now.</summary>
    public event Action? Changed;
    public event Action? MenuAsked;

    public Joining(IServer server, string key, nint window, bool hdr, Pads pads, Showing showing, Action<string> log, Room.Lent? lent = null)
    {
        (_window, _hdr, _pads, _showing, _log, _lent) = (window, hdr, pads, showing, log, lent);
        lent?.Bind(() => _wake.Set());
        _wire = new(server, $"v1/game?watch={key}", Take, on => { _ready = on; if (on) _titles = null; else _held = []; Changed?.Invoke(); }, log);
        _buttons = new(Press) { IsBackground = true, Name = "Buttons for afar" };
        _buttons.Start();
    }

    /// <summary>Shows what is streamed, or leaves the screen to somebody else. On the thread of the interface.</summary>
    public void Stream(bool on)
    {
        if (on == _screen is not null || _end) return;
        if (!on)
        {
            _rest = true;
            _wake.Set();
            _screen!.Join(3000);
            _screen = null;
            return;
        }
        _rest = false;
        _screen = new(Draw) { IsBackground = true, Name = "Game from afar", Priority = ThreadPriority.AboveNormal };
        _screen.SetApartmentState(ApartmentState.MTA);
        _screen.Start();
    }

    /// <summary>The game that runs here too, for what comes over the line. Null while it is streamed.</summary>
    public Following? Follow
    {
        get => _follow;
        set { _follow = value; _came.Clear(); }
    }
    private volatile Following? _follow;
    private volatile bool _net;
    private volatile string? _why;
    /// <summary>Tells whoever runs the game whether it runs here too, and if not, why.</summary>
    public void Say(bool net, string? why) { (_net, _why) = (net, why); _titles = null; }
    public void Send(byte[] m) => _wire.Send(m);
    /// <summary>Takes the pieces of the game, while that is fetched from whoever runs it. On any thread.</summary>
    public Action<byte[]>? Lent { get => _pieces; set => _pieces = value; }
    private volatile Action<byte[]>? _pieces;
    /// <summary>What the controllers here hold just now, for netplay.</summary>
    public Held[] Holding => _holding;
    private volatile Held[] _holding = [];
    /// <summary>Which player each of the controllers here is, or -1.</summary>
    public int[] Players => [.. Enumerable.Range(0, _holding.Length).Select(i => Mine.FirstOrDefault(s => s.Index == i)?.Player ?? -1)];
    /// <summary>What this one is called there.</summary>
    public byte? Number => _info is { } i && i.Numbers.TryGetValue(_who, out var n) ? n : null;

    public bool Connected => _ready;
    public Info? Info => _info;
    public Showing Showing { get => _showing; set { _showing = value; _redraw = true; _wake.Set(); } }
    /// <summary>The controllers here, and who they are in the game.</summary>
    public IEnumerable<Seat> Mine => _info?.Seats.Where(s => s.Who == _who) ?? [];
    /// <summary>From a button here to the picture that answers it, in milliseconds. 0 while that is not known.</summary>
    public int Delay => _delay;

    private volatile Held[] _held = [];
    private volatile SideView? _sides;
    /// <summary>The people beside the picture.</summary>
    public SideView? Sides { set { if (_sides == value) return; _sides = value; _redraw = true; _wake.Set(); } }

    private volatile Words? _says;
    /// <summary>Words over the picture, for as long as they are true.</summary>
    public Words? Says { set { _says = value; _redraw = true; _wake.Set(); } }
    public string Describe() => $"{_pictures} pictures from afar, {_wire.Ways}, {_delay} ms from a button to its picture, {_behind} pictures not shown in time";

    private void Take(byte[] m)
    {
        if (m[0] == Msg.About)
        {
            if (Msg.Read<Info>(m) is not { Seats: not null, Numbers: not null, Console: not null, Title: not null } info) return;
            _info = info;
            Changed?.Invoke();
        }
        else if (m[0] == Msg.Shake && m.Length == 4)
        {
            foreach (var s in Mine) if (s.Player == m[1] && s.Player >= 0) _pads.Shake(Order(s.Index), m[2] / 255f, m[3] / 255f);
        }
        else if (m[0] == Msg.Holds) { if (Msg.TryPads(m, out _, out _, out var held)) _held = held; } // It comes just before the picture it belongs to.
        else if (m[0] == Msg.Lends) Lent?.Invoke(m);
        else if (m[0] is Msg.Turns or Msg.Places or Msg.Truths) _follow?.Take(m);
        else if (m[0] is Msg.Whole or Msg.Part or Msg.Sound && _follow is null) { _came.Enqueue(m); _wake.Set(); }
    }

    // ---- Picture and sound ----

    private void Draw()
    {
        Stage? stage = null;
        Decoder? decoder = null;
        Audio? audio = null;
        var (rate, seen, started, aspect) = (0, false, false, 1f);
        var (picture, size) = (Array.Empty<byte>(), (W: 0, H: 0));
        SoundFilter? filter = null;
        SoundChoice? mode = null;
        var edges = new Edges();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            stage = _lent?.Stage ?? new Stage(_window, _hdr) { Ahead = 1 };
            var away = _lent is not null;
            while (!_end && !_rest)
            {
                // The room has the screen: the pictures go onto the glass of the television there.
                if (_lent is not null && _lent.Look() is var room && room != away)
                {
                    away = room;
                    if (!away) { (stage = _lent.Stage).Ahead = 1; _redraw = true; }
                }
                var how = _showing;
                if (_came.IsEmpty) _wake.WaitOne(how.Filter.Moves ? 12 : 100);
                var fresh = 0;
                while (!_end && !_rest && _came.TryDequeue(out var m))
                {
                    if (m[0] == Msg.Sound)
                    {
                        if (!Msg.TrySound(m, out var sound, out var of) || Silent) continue;
                        if (of != rate)
                        {
                            audio?.Dispose();
                            audio = new Audio(rate = of, _log, 0.07);
                            (filter, mode) = (null, null);
                            audio.Play(true);
                        }
                        if (filter != _filter) audio!.Filter(filter = _filter);
                        if (mode != _mode) audio!.Mode(mode = _mode);
                        unsafe { fixed (short* s = sound) audio!.Add(s, sound.Length / 2); }
                        audio!.Steer(1);
                        continue;
                    }
                    if (!Msg.TryPicture(m, Number, out var fit, out var shape, out var answer, out var at)) continue;
                    if (decoder is null || decoder.Fit != fit)
                    {
                        if (m[0] != Msg.Whole) continue;
                        decoder?.Dispose();
                        decoder = null;
                        decoder = new Decoder(fit);
                        size = fit.Shown;
                        picture = new byte[size.W * size.H * 4];
                    }
                    try { if (!decoder.Decode(m.AsSpan(at), picture)) continue; }
                    catch (System.Runtime.InteropServices.COMException e)
                    {
                        // The next one that stands on its own begins anew.
                        _log($"a picture from afar can't be read: {e.HResult:X8}");
                        decoder.Dispose();
                        decoder = null;
                        continue;
                    }
                    (aspect, seen) = (shape, true);
                    fresh++;
                    _pictures++;
                    if (answer is { } a) Answered(a);
                }
                if (fresh > 1) _behind += fresh - 1;
                if (!seen || _end || _rest) continue;
                if (away)
                {
                    if (fresh == 0) continue;
                    if (how.NoEdges) unsafe { fixed (byte* p = picture) edges.See(p, size.W, size.H); }
                    _lent!.Give(picture, size.W, size.H, aspect, 0, edges.Now);
                    if (!started) { started = true; Started?.Invoke(); }
                    continue;
                }
                Box(out var box);
                if (fresh == 0 && !how.Filter.Moves && !_redraw && stage.Size == box) continue;
                _redraw = false;
                unsafe
                {
                    fixed (byte* p = picture)
                    {
                        if (fresh > 0 && how.NoEdges) edges.See(p, size.W, size.H);
                        stage.Take((nint)p, size.W, size.H, size.W * 4, 0, edges.Now);
                    }
                }
                (stage.Say, stage.Sides) = ((_says, 1), (_sides, _held));
                stage.Wait();
                if (!stage.Show(how, aspect, clock.Elapsed.TotalSeconds, 0))
                {
                    _log("the graphics card was lost, starting it again");
                    stage.Dispose();
                    stage = null;
                    Thread.Sleep(300);
                    stage = new Stage(_window, _hdr, _lent is not null) { Ahead = 1 };
                    if (_lent is not null) _lent.Stage = stage;
                    _redraw = true;
                }
                if (!started) { started = true; Started?.Invoke(); }
            }
        }
        catch (Exception e) { _log($"the game from afar stopped: {e}"); }
        finally
        {
            decoder?.Dispose();
            audio?.Dispose();
            if (!_rest) _lent?.End();
            if (_lent is null) try { stage?.Dispose(); } catch (Exception e) { _log(e.Message); }
        }
    }

    private void Box(out (int, int) size) { GetClientRect(_window, out var r); size = (Math.Max(8, r.R), Math.Max(8, r.B)); }

    private uint _answered;
    /// <summary>The first picture that knows of these buttons tells how long the whole way takes.</summary>
    private void Answered(uint stamp)
    {
        if (stamp == _answered || stamp == 0) return;
        _answered = stamp;
        var took = (int)(Now - stamp);
        if (took is < 0 or > 60_000) return;
        _delay = _delay == 0 ? took : (_delay * 7 + took) / 8;
    }
    private static uint Now => (uint)(System.Diagnostics.Stopwatch.GetTimestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency) | 1;

    // ---- Buttons ----

    private List<string>? _titles;
    private Pad[] _order = [];
    private readonly Slots _slots = new();
    /// <summary>The place of a controller here, by which the pads shake.</summary>
    private int Order(int index) => _slots.At(index);

    private void Press()
    {
        var timer = Runner.Timer();
        var (held, last) = (new Held[Msg.MostPads], new Held[Msg.MostPads]);
        var (sent, looked, count) = (0L, 0L, 0);
        try
        {
            while (!_end)
            {
                Runner.Sleep(timer, 0.004);
                var tick = Environment.TickCount64;
                if (!_ready || tick < looked) continue;
                var (menu, deaf) = (false, Deaf || Taken?.Invoke() == true);
                Array.Clear(held);
                var titles = _titles;
                _pads.Read(all =>
                {
                    var pads = all.Where(p => p.Player >= 0).OrderBy(p => p.Player).Take(Msg.MostPads).ToArray();
                    if (titles is null || !pads.SequenceEqual(_order))
                    {
                        _order = pads;
                        _slots.See(pads.Select(p => p.Player));
                        // One that is asleep leaves its place empty, so that the others are who they were.
                        titles = pads.Length == 0 && _slots.Count < 2 ? ["Keyboard or remote"] : [.. Enumerable.Range(0, _slots.Count).Select(n => pads.FirstOrDefault(p => _slots.Of(p.Player) == n)?.Title ?? (n == 0 ? "Keyboard or remote" : ""))];
                    }
                    var console = GameSystem.Of(_info?.Console ?? "") ?? GameSystem.Snes;
                    for (var i = 0; i < pads.Length; i++)
                    {
                        var (p, b) = (pads[i], pads[i].Buttons);
                        if (!_menus.TryGetValue(p, out var asks)) _menus[p] = asks = new();
                        menu |= !deaf && asks.Look(p, ref b, MenuWith, console, tick);
                        if (!deaf && _slots.Of(p.Player) is >= 0 and var n) held[n] = new(b, Runner.Dead(p.Axis(0)), Runner.Dead(p.Axis(1)), Runner.Dead(p.Axis(2)), Runner.Dead(p.Axis(3)));
                    }
                });
                if (menu) MenuAsked?.Invoke();
                if (!deaf) held[0] = held[0] with { Buttons = held[0].Buttons | Keys };
                if (titles != _titles)
                {
                    _titles = titles;
                    count = titles!.Count;
                    _wire.Send(Msg.Say(Msg.Joins, new Hello(_who, titles, _net, _why)));
                }
                if (_holding.Length != count || !_holding.AsSpan().SequenceEqual(held.AsSpan(0, count))) _holding = held[..count];
                if (_follow is not null) continue; // They go with the pictures there.
                // At once when something changed, and else now and then, for the way is measured with it.
                if (held.AsSpan().SequenceEqual(last) && tick - sent < 60) continue;
                sent = tick;
                held.CopyTo(last, 0);
                _wire.Send(Msg.Pads(Now, _delay, held.AsSpan(0, count)));
            }
        }
        catch (Exception e) { _log($"the buttons stopped: {e}"); }
        finally { Runner.Close(timer); }
    }

    public void Dispose()
    {
        _end = true;
        _wake.Set();
        _wire.Dispose();
        _screen?.Join(3000);
        _buttons.Join(1000);
        _pads.Calm();
    }

    private struct Rect { public int L, T, R, B; }
    [System.Runtime.InteropServices.DllImport("user32")] private static extern bool GetClientRect(nint hwnd, out Rect r);
}
