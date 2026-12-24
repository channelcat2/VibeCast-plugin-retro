using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortice.Direct3D11;

namespace VibeCast.Retro.Room;

/// <summary>
/// The room on the screen, on a thread of its own, so that nothing the interface does can make it stumble. It moves with the refreshes of the
/// screen. When a game has come so near that it fills the screen, the game draws on by itself, until it is left again.
/// </summary>
internal sealed class Scene : IDisposable
{
    private enum Way { Shelf, Going, Playing, Again, Reading, Coming }

    private readonly nint _window;
    private readonly string _data;
    private readonly Func<Game, Task<BitmapSource?>> _cover, _scan;
    private readonly Func<Game, BoxSide, Task<BitmapSource?>> _side;
    private readonly Sheets _sheets;
    private readonly Func<bool> _busy;
    private readonly Action<string> _log;
    private readonly ConcurrentQueue<Action> _orders = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private readonly TaskCompletionSource _ceased = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>Nothing of it is left on the graphics card.</summary>
    public Task Gone => _ceased.Task;
    /// <summary>How many rooms somebody is in: none or one.</summary>
    private static int _open, _visits;
    private volatile bool _end, _visible, _hdr, _again;
    private volatile Showing? _showing;
    private volatile Lent? _lent;
    private volatile Stage? _stage;
    private World? _world;
    private Way _way;
    private bool _hurry, _dark;
    private float _rate = 1;
    private long _touched = Environment.TickCount64;
    private Models? _models;
    private (Renderer For, Task<Renderer.Load> Is)? _load;
    private static readonly Sharpness Sharp = new();

    /// <summary>The console was turned on, the game fills the screen, the console was turned off, and the box is back. On the room's thread.</summary>
    public event Action? Switched, Arrived, Ended, Home;
    /// <summary>The button is down, so the game is to begin again. It goes on with <see cref="Switched"/>.</summary>
    public event Action? Pressed;

    /// <summary>It takes the place of the list, so the way in is short.</summary>
    public bool Short { get; init; }

    /// <summary>The room can be seen, and stays dark until <see cref="Reveal"/>. On the room's thread.</summary>
    public event Action? Opened;
    public void Reveal() { _revealed = true; _wake.Set(); }
    private volatile bool _revealed;

    /// <summary>What it is doing before that, and how much of it is done.</summary>
    public (string What, double? Share) Doing => _renderer is null ? (_models is null ? "Setting up the consoles" : "Turning on the lights", null) : ("Adding your games to the shelf", _pictures?.First);

    public Scene(nint window, bool hdr, string data, Func<Game, Task<BitmapSource?>> cover, Func<Game, Task<BitmapSource?>> scan, Func<Game, BoxSide, Task<BitmapSource?>> side, Sheets sheets, Func<bool> busy, Action<string> log)
    {
        (_window, _hdr, _data, _cover, _scan, _side, _sheets, _busy, _log) = (window, hdr, data, cover, scan, side, sheets, busy, log);
        _thread = new Thread(Run) { IsBackground = true, Name = "Room", Priority = ThreadPriority.Highest };
        // For painting the words on things.
        _thread.SetApartmentState(ApartmentState.STA);
        Interlocked.Increment(ref _open);
        Interlocked.Increment(ref _visits);
        _thread.Start();
    }

    // ---- For the interface ----

    private void Do(Action order) { _orders.Enqueue(order); _wake.Set(); }

    public bool Visible { set { _visible = value; _touched = Environment.TickCount64; _wake.Set(); } }
    /// <summary>The screen went to HDR or back.</summary>
    public bool Hdr { get => _hdr; set { if (_hdr == value) return; _hdr = value; _again = true; _wake.Set(); } }

    public void Fill(Shelf shelf, Place focus) => Do(() =>
    {
        _shelf = shelf;
        _focus = focus;
        if (_world is null) return;
        _world.Change(shelf);
        _world.Look(focus);
        _pictures!.Around(shelf, focus);
    });
    private Shelf? _shelf;
    private Place? _focus;

    /// <summary>Moving along the shelf is heard when moving through VibeCast is. In checks it always is, for they are silent.</summary>
    private static bool Moves => VibeCast.Sounds.Allowed() || Foley.Check;
    public void Look(Place at) => Do(() => { if (_way == Way.Shelf && _world is not null && _revealed && Moves) _ears?.Along(_focus, at); _focus = at; _touched = Environment.TickCount64; if (_way == Way.Shelf) _world?.Look(at); _pictures?.Around(_shelf!, at); });
    /// <summary>Somebody may go there next, so its pictures are fetched already.</summary>
    public void Ahead(Place at) => Do(() => { if (_way == Way.Shelf && _shelf is not null) _pictures?.Around(_shelf, at); });
    /// <summary>The filters that will be used, so that they are ready when a game starts.</summary>
    public Showing[] Warm { set => _warm = value; }
    private volatile Showing[] _warm = [];

    /// <summary>
    /// A menu lies over the room. It is drawn by the same graphics card, and copied from there for each of its pictures, so the room holds still for
    /// it: what little moves in the dark behind a menu is not missed, but a menu that stutters is seen.
    /// </summary>
    public bool Under { set { if (_under == value) return; _under = value; _touched = Environment.TickCount64; _wake.Set(); } }
    private volatile bool _under;

    /// <summary>VibeCast shows the people of the party at the left below, so the words make room for them.</summary>
    public bool Faces { get => _faces; set { if (_faces == value) return; _faces = value; Touch(); } }
    private volatile bool _faces;

    /// <summary>The look of the room. It changes in front of whoever is there.</summary>
    public Skin Skin { get => _skin; set { _skin = value; Do(() => { _touched = Environment.TickCount64; if (_models?.Has(value) == false) _models.Ask(); if (_world is not null) _world.Skin = value; }); } }
    private volatile Skin _skin = Skin.All[0];
    /// <summary>All of the room is seen, for choosing its look.</summary>
    public bool Whole { set => Do(() => { _touched = Environment.TickCount64; if (value) _models?.Ask(); if (_world is not null) _world.Showing = value; }); }

    /// <summary>Whose characters are in the room.</summary>
    public IReadOnlyList<Guest> Guests { set => Do(() => { _guests = value; _touched = Environment.TickCount64; _world?.Invite(value); }); }
    private IReadOnlyList<Guest> _guests = [];
    /// <summary>What they hold when they play now. Once it can be drawn.</summary>
    public AvatarPad? Pad { set { if (_pad == value || value is null) return; _pad = value; AvatarPainter.Warm("", value).ContinueWith(_ => Do(() => { if (_pad == value && _world is not null) _world.Pad = value; })); } }
    private AvatarPad? _pad;

    /// <summary>Somebody is there.</summary>
    public void Touch() { _touched = Environment.TickCount64; _wake.Set(); }
    /// <param name="person">Whose character it was, when they can be clicked.</param>
    public void Pick(float x, float y, Action<Place> found, Action<string>? person) => Do(() =>
    {
        if (_way != Way.Shelf) return;
        if (person is not null && _world?.Who(x, y) is { } who) person(who);
        else if (_world?.Pick(x, y) is { } p) found(p);
    });

    /// <summary>Where the mouse is, or null when it is hidden or the characters don't answer to it.</summary>
    public Tuple<float, float>? Mouse { get => _mouse; set { if (Equals(_mouse, value)) return; _mouse = value; if (value is not null) Touch(); else _wake.Set(); } }
    private volatile Tuple<float, float>? _mouse;
    /// <summary>It is over somebody's character now, or over none any more.</summary>
    public event Action<bool>? Over;
    private string? _over;

    private void Hover()
    {
        var who = _way == Way.Shelf && _mouse is { } m ? _world?.Who(m.Item1, m.Item2) : null;
        if (who == _over) return;
        if (who is not null) _world!.Notice(who);
        if (who is null != _over is null) Over?.Invoke(who is not null);
        _over = who;
    }

    /// <summary>Takes the game in focus to its console. The answer is the screen, which the game gets when it fills it.</summary>
    /// <param name="blow">Its contacts are dusty: it was not played for a long time.</param>
    public Lent? Go(Showing how, bool blow)
    {
        if (_stage is not { } stage) return null;
        (_showing, var lent) = (how, new Lent(stage));
        _lent = lent;
        _telling = null;
        Do(() =>
        {
            (_way, _hurry, _dark, _world!.Back, _world.Blow, _world.Warm, _world.Off) = (Way.Going, false, false, false, blow, 0, 0);
            (_world.Tape, _world.Fold, _world.Swap, _seen) = (0, 0, 0, 0);
        });
        return lent;
    }
    public Showing Showing { set => _showing = value; }

    // ---- What the television shows until then ----

    private sealed record Told(string Title, string What, double? Share, Showing How);
    private volatile Told? _telling;
    private Tape? _tape;
    private Task<byte[]>? _box;
    /// <summary>How long it was seen.</summary>
    private float _seen;
    private double _taped;
    private bool _begins, _other;

    /// <summary>The game takes a moment: the television says what is being done until its first picture is there. It can be said again and again, with what is new.</summary>
    /// <param name="share">How much of it is done, when that is known.</param>
    public void Tell(string title, string what, double? share, Showing how)
    {
        if (_telling is { } t && t.Title == title && t.What == what && t.Share == share) return;
        _telling = new(title, what, share, how);
        Say("tape", $"{title}|{what}|{share:P0}", new(Room.Tape.Width, Room.Tape.WordsHigh), _ => Room.Tape.Say(title, what, share));
    }

    public void Hurry() => Do(() => _hurry = true);
    /// <summary>Out of the game to its console, with a finger on its reset button, or on its switch where it has none. There it waits for <see cref="Press"/> or <see cref="Spare"/>.</summary>
    public void Reach() => Do(() =>
    {
        if (_way != Way.Playing) return;
        _lent?.Ask();
        (_way, _hurry, _sure, _spared, _touched) = (Way.Again, false, false, false, Environment.TickCount64);
        _world!.Restart(0);
    });
    /// <summary>The button is pressed, or the switch turned off and on.</summary>
    public void Press() => Do(() => (_sure, _touched) = (true, Environment.TickCount64));
    /// <summary>It is not pressed after all. <see cref="Put"/> says when the game has the screen again.</summary>
    public void Spare() => Do(() => (_spared, _touched) = (!_sure, Environment.TickCount64));
    private bool _sure, _spared;
    /// <summary>
    /// The box in focus is held in the hand like this, or its manual is, which a game that runs waits for. Null puts all of it back, and <see cref="Put"/>
    /// says when it is there.
    /// </summary>
    public void Hold(Hands? hands) => Do(() =>
    {
        _touched = Environment.TickCount64;
        if (hands is { } h)
        {
            if (_way == Way.Playing) { _lent?.Ask(); _way = Way.Reading; }
            if (_way is not (Way.Shelf or Way.Reading) || _world is null) return;
            if (!_holds) _sheets.Open(_way == Way.Shelf ? _focus!.Game : null, _focus!.Kit);
            _holds = true;
            _ears?.Turned(_world.Hands, h);
            _world.Hold(h);
            _sheets.Turn(h.Leaf);
        }
        else if (_holds) _world!.Hold(null);
        else Put?.Invoke();
    });
    /// <summary>The pages of its manual, when they are there.</summary>
    public void Read(Booklet? book) => Do(() => _sheets.Read(book));
    /// <summary>Nothing is held any more, and no finger is on a button.</summary>
    public event Action? Put;
    private bool _holds;

    private void Released()
    {
        if (!_holds || _world is not { Hands: null, Free: true }) return;
        _holds = false;
        _sheets.Open(null, null);
        _touched = Environment.TickCount64;
        if (_way == Way.Reading) { _way = Way.Playing; ToGame(_lent!); }
        Put?.Invoke();
    }

    /// <summary>Everything back to where it was.</summary>
    public void Come() => Do(() =>
    {
        if (_way is Way.Shelf or Way.Coming) return;
        if (_way == Way.Playing) _lent?.Ask();
        _spared = false;
        _world!.Hold(null);
        (_way, _hurry, _world!.Back) = (Way.Coming, false, true);
        if (_world.T >= _world.OverSlot) _world.Blow = false;
        if (_world.T < _world.Switch) Dark();
    });

    // ---- Words over the room ----

    private sealed record Sign(string Key, byte[] Pixels, int Width, int Height);
    private readonly object _painting = new();
    private readonly Dictionary<string, (string Key, Func<double, Visual> Draw, Size Size)> _wanted = [];
    /// <summary>What was taken away. The same words have to be painted again when they come back.</summary>
    private readonly HashSet<string> _gone = [];
    private readonly ConcurrentQueue<(string Slot, Sign Sign)> _painted = new();
    private volatile float _unit = 1;
    private volatile int _turn;

    private sealed class Slot
    {
        public string? Shown, Wanted;
        public float Seen;
        public ID3D11ShaderResourceView? View;
        public (int W, int H) Size;
        public Sign? Next;
    }
    private readonly Dictionary<string, Slot> _slots = new() { ["info"] = new(), ["keys"] = new(), ["hint"] = new(), ["icons"] = new(), ["tabs"] = new(), ["letters"] = new(), ["held"] = new(), ["note"] = new(), ["tape"] = new(), ["themes"] = new(), ["list"] = new() };
    /// <summary>Where the words at the right below are, from -1 to 1 over the window: their middle and half their size.</summary>
    /// <summary>How far words stay away from the sides, on a screen 1080 high.</summary>
    public const int Edge = 81;
    /// <summary>So much of the lower left corner the characters of a party take when VibeCast shows them there, with their names, on a screen 1080 high.</summary>
    private const float FacesHigh = 142;
    private volatile Tuple<float, float, float, float>? _keys;
    /// <summary>How far along the words at the right below a place of the window is, from 0 to 1. Null when it is beside them, or they are not there.</summary>
    public float? AlongKeys(float x, float y) => _keys is { } b && Math.Abs(x - b.Item1) < b.Item3 && Math.Abs(y - b.Item2) < b.Item4 ? (x - b.Item1) / b.Item3 / 2 + 0.5f : null;

    /// <summary>Puts words into one of the places for them: "info" at the left below, "keys" at the right below, "note" in the middle, "held" at the middle below, "hint" above. The bar above the shelves has "tabs", "icons" and "letters". Null for none.</summary>
    /// <param name="draw">Paints them, on another thread.</param>
    /// <param name="size">In units of a screen that is 1080 high.</param>
    public void Say(string slot, string? key, Size size = default, Func<double, Visual>? draw = null)
    {
        lock (_painting)
        {
            if (key is null) { _wanted.Remove(slot); _gone.Add(slot); } else _wanted[slot] = (key, draw!, size);
            Monitor.PulseAll(_painting);
        }
        Do(() => _slots[slot].Wanted = key);
    }

    private void Paint()
    {
        var done = new Dictionary<string, (string, float, int)>();
        while (!_end)
        {
            (string Slot, string Key, Func<double, Visual> Draw, Size Size)? job = null;
            var (unit, turn) = (_unit, _turn);
            lock (_painting)
            {
                foreach (var slot in _gone) done.Remove(slot);
                _gone.Clear();
                foreach (var (slot, w) in _wanted) if (!done.TryGetValue(slot, out var d) || d != (w.Key, unit, turn)) { job = (slot, w.Key, w.Draw, w.Size); break; }
                if (job is null) { Monitor.Wait(_painting, 200); continue; }
            }
            var (at, key, draw, size) = job.Value;
            var fine = at == "tape" ? 1 : unit; // It is as fine as the picture it is on.
            var (width, height) = ((int)Math.Ceiling(size.Width * fine), (int)Math.Ceiling(size.Height * fine));
            _painted.Enqueue((at, new(key, Ink.Pixels(draw(fine), Math.Max(1, width), Math.Max(1, height)), Math.Max(1, width), Math.Max(1, height))));
            done[at] = (key, unit, turn);
            _wake.Set();
        }
    }

    /// <summary>All words are there, or gone.</summary>
    private bool Said => _slots.All(p => p.Key == "tape" || p.Value is var s && s.Seen is 0 or 1 && s.Shown == s.Wanted) && _bar.Rests && _themes.Rests;

    // ---- The bar above the shelves ----

    private readonly Bar _bar = new();

    /// <summary>Shows the bar, or takes it away with null.</summary>
    public void Bar(Browse? b)
    {
        if (b is null)
        {
            Do(() => _bar.Away());
            return;
        }
        var (tabs, letters) = (b.Tabs, b.Letters);
        Say("tabs", tabs.Key, new Size(tabs.Wide, Browse.TabsHigh), unit => Browse.Paint(tabs, Browse.TabsHigh, true, unit));
        Say("icons", tabs.Key, Browse.IconsSize(tabs), unit => Browse.Icons(tabs, unit));
        if (letters is not null) Say("letters", letters.Key, new Size(letters.Wide, Browse.LettersHigh), unit => Browse.Paint(letters, Browse.LettersHigh, false, unit));
        var (tab, start, letter, begins, low) = (tabs.At, tabs.Start, letters?.At ?? 0, letters?.Start ?? 0, b.Low);
        Do(() => { _bar.Show(tabs, tab, start, letters, letter, begins, low); _touched = Environment.TickCount64; });
    }

    private IEnumerable<Era> Near(Kit k) => Enumerable.Range(0, Skin.All.Length).Select(i => _skin.Next(i % 2 == 0 ? -i / 2 : (i + 1) / 2).For(k));
    private readonly ThemesMotion _themes = new();
    /// <summary>Shows the strip of themes with this one chosen, or takes it away with null.</summary>
    public void Themes(int? at)
    {
        // It stays painted, so that it is there at once the next time.
        if (at is not null) Say("themes", "all", Room.Themes.SheetSize, Room.Themes.Sheet);
        Do(() => { _themes.Show(at); _touched = Environment.TickCount64; });
    }

    private void Words(Renderer r, List<Panel> panels, float seconds, float seen, int width, int height)
    {
        while (_painted.TryDequeue(out var p)) _slots[p.Slot].Next = p.Sign;
        // On a very wide screen they stay where they can be read.
        var page = Math.Min(width, height * 16f / 9);
        var (left, edge) = ((width - page) / 2, height * Edge / 1080f);
        var unit = height / 1080f;
        _bar.Step(seconds, Room.Bar.Light(_world!.Room.To));
        if (_slots["themes"].View is not null) _themes.Step(seconds); // Not before there is something to see.
        if (_slots["list"] is { View: { } list, Seen: > 0 } l)
        {
            // The list itself, over all of the room. Beside the page it goes on in its colour.
            var shown = Ease.Soft(l.Seen);
            panels.Add(new(list, new(0, 0, 1, 1), shown) { From = new(0.002f, 0.4f, 0.003f, 0.401f) });
            panels.Add(new(list, new(0, -(1 - shown) * 0.05f, page / width, 1), shown) { From = new(0, 0, Math.Min(1, page / unit / 1920), 1) });
        }
        _themes.Draw(panels, _slots["themes"].View, Room.Bar.Light(_world.Room.To), left, unit, width, height);
        _keys = null;
        foreach (var (name, s) in _slots)
        {
            if (name == "tape") continue; // The television has that one.
            // Words can be painted before the order for them is seen here, so others than the wanted ones are kept, not thrown away.
            var next = s.Next is { } ready && ready.Key == s.Wanted ? s.Next : null;
            // A note that counts changes in its place.
            var counts = name is "note" or "held" or "list" or "icons" or "tabs" or "letters" && s.Shown is not null && s.Wanted is not null;
            var right = counts || s.Shown == s.Wanted && next is null && s.Shown is not null;
            s.Seen = Math.Clamp(s.Seen + seconds * (right ? 7 : -11), 0, 1);
            if (counts && next is not null || !right && s.Seen <= 0)
            {
                s.Shown = null;
                if (next is { } n)
                {
                    s.View?.Dispose();
                    s.View = r.Words(n.Pixels, n.Width, n.Height);
                    (s.Shown, s.Size, s.Next) = (n.Key, (n.Width, n.Height), null);
                }
            }
            if (s.View is null || s.Seen <= 0 || name is "icons" or "tabs" or "letters" or "themes" or "list") continue;
            float w = s.Size.W, h = s.Size.H;
            var (x, y) = name switch
            {
                "hint" => (left + (page - w) / 2, Browse.HintTop * unit), "held" => ((width - w) / 2, height - 14 * unit - h),
                "info" => (left + edge, height - (_faces ? FacesHigh * unit : edge * 0.85f) - h), "keys" => (left + page - edge - w, height - edge * 0.85f - h), _ => ((width - w) / 2, (height - h) / 2),
            };
            if (name == "keys" && s.Seen > 0.5f && right && seen > 0.5f) _keys = Tuple.Create((x + w / 2) / width * 2 - 1, 1 - (y + h / 2) / height * 2, w / width, h / height);
            (x, y) = (MathF.Round(x), MathF.Round(y));
            panels.Add(new(s.View, new((x + w / 2) / width * 2 - 1, 1 - (y + h / 2) / height * 2, w / width, h / height), Ease.Soft(s.Seen) * (name is "note" or "held" ? 1 : seen)));
        }
        Bar.Sheet Of(string slot) => new(_slots[slot].View, _slots[slot].Shown);
        _bar.Draw(panels, Of("icons"), Of("tabs"), Of("letters"), left, unit, seen, width, height);
    }

    // ---- The thread ----

    private Pictures? _pictures;
    private Renderer? _renderer;
    private Stage? _drawnOn;
    private Task<Foley>? _sounds;
    private Ears? _ears;
    private Foley? Sounds => _sounds is { IsCompletedSuccessfully: true } s ? s.Result : null;
    /// <summary>What was chosen in the settings: one of <see cref="Foley.Ways"/>. Asked each time, on any thread.</summary>
    public Func<string> Hears { private get; init; } = () => Foley.All;
    /// <summary>What was chosen for headphones on an output, by its id, see <see cref="Output.Ways"/>. On any thread.</summary>
    public Func<string, string?> Wears { private get; init; } = _ => null;
    /// <summary>For what is fetched before anybody comes by, see <see cref="Pictures"/>.</summary>
    public Func<Game, Task<bool>> Box { private get; init; } = _ => Task.FromResult(false);
    public Func<Game, BoxSide?, bool> Close { private get; init; } = (_, _) => false;
    private double _tended;
    private (Kit, bool, Skin)? _needed;

    /// <summary>The background of the room, and what will be heard next.</summary>
    private void Tend(double now)
    {
        var passed = Math.Min(now - _tended, 1);
        _tended = now;
        if (Sounds is not { } s || _world is not { } w || _focus is not { } f) return;
        var idle = Environment.TickCount64 - _touched > 120_000;
        s.Tend(passed, !_visible || !_revealed || idle || _lent?.Room == false ? 0 : _way == Way.Shelf ? 1 : 0.5f * (1 - Ease.Soft(w.Z)), w.Skin.For(f.Kit).Id);
        s.Follow(passed, w, w.Skin.For(f.Kit).Id);
        // The console is heard until the game has the screen: from then on, only that is.
        var turns = _way != Way.Shelf && _visible && _lent?.Room == true && w.Turning;
        s.Runs(passed, w.Station is { } k ? Ears.Turns(k) : null, turns ? 1 - Ease.Soft(w.Z) : 0);
        if (_needed == (f.Kit, w.Blow, w.Skin)) return;
        _needed = (f.Kit, w.Blow, w.Skin);
        s.Ready(Ears.Needed(f.Kit, w), w.Skin.For(f.Kit).Id, Ears.Turns(f.Kit));
    }

    private void Run()
    {
        var timer = Stopwatch.StartNew();
        try
        {
            var painter = new Thread(Paint) { IsBackground = true, Name = "Room words", Priority = ThreadPriority.BelowNormal };
            painter.SetApartmentState(ApartmentState.STA);
            painter.Start();
            // The sounds may take longer than all the rest, when the loudspeakers have to wake up.
            var sounds = Task.Run(() => new Foley(_log, Hears, Wears));
            _pictures = new Pictures(_data, _cover, _busy, _log, _scan, _side) { Box = g => Box(g), Close = (g, s) => Close(g, s) };
            _models = Models.Ready(_skin).GetAwaiter().GetResult();
            _sounds = sounds;
            Loop(timer);
        }
        catch (Exception e) when (!Debugger.IsAttached)
        {
            _log($"the room stopped: {e}");
            Broken?.Invoke();
        }
        finally
        {
            // The game has ended by now, see RoomScreen.
            foreach (var s in _slots.Values) s.View?.Dispose();
            _pictures?.Dispose();
            _sheets.Dispose();
            _tape?.Dispose();
            _renderer?.Dispose();
            _stage?.Dispose();
            Tidy.Soon();
            // Whoever comes back within two minutes finds the shapes still there. Making them again takes seconds.
            var visit = Volatile.Read(ref _visits);
            Tidy.Soon(Tidy.Later, () => Volatile.Read(ref _open) == 0 && Volatile.Read(ref _visits) == visit, () => Models.Let(() => Volatile.Read(ref _open) != 0));
            Tidy.Soon(3000, () => Volatile.Read(ref _open) == 0); // The home page has come to rest by then, unless somebody is in the room again.
            _ = _sounds?.ContinueWith(s => s.Result.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
            _ceased.TrySetResult();
        }
    }
    /// <summary>It can't go on.</summary>
    public event Action? Broken;

    /// <summary>The stage and what draws on it. Made anew when the graphics card was gone, or for another kind of picture.</summary>
    private Renderer Ready()
    {
        if (_lent is { } lent && lent.Stage != _stage) _stage = lent.Stage; // The game had to make a new one.
        if (_again && _way == Way.Shelf) { Drop(); _stage?.Dispose(); _stage = null; }
        _again = false;
        _stage ??= new Stage(_window, _hdr, true);
        if (_renderer is not null && _drawnOn == _stage) return _renderer;
        Drop();
        _renderer = new Renderer(_stage.Device, _stage.Context);
        // Its first picture takes longest, and is not seen.
        (_tape, _begins) = (new(_stage.Device, _stage.Context), true);
        _tape.Draw(0, 0, 0);
        _models!.Give(_renderer);
        _drawnOn = _stage;
        foreach (var how in _warm) _stage.Warm(how);
        return _renderer;

        void Drop()
        {
            try { _tape?.Dispose(); _renderer?.Dispose(); } catch (SharpGen.Runtime.SharpGenException) { }
            (_renderer, _tape, _other) = (null, null, true);
            _pictures!.Forget();
            foreach (var s in _slots.Values) { s.View = null; s.Shown = null; s.Seen = 0; }
            _bar.Clear();
            _turn++; // So that all is painted again.
        }
    }

    /// <summary>How long the room goes on moving when nobody does anything. Where much is to be seen, that is longer.</summary>
    private int Patience => _world is null or { Lively: false, Room.To.Own: null } ? 9000 : 180_000;

    private void Loop(Stopwatch timer)
    {
        double Now() => timer.Elapsed.TotalSeconds;
        var (things, motes, panels) = (new List<Thing>(), new List<Mote>(), new List<Panel>());
        var (last, looked, hz) = (Now(), -10.0, 60.0);
        var (opened, still) = (false, 0);
        var there = 0.0;
        long pictures = 0, late = 0;
        var worst = 0.0;
        while (!_end)
        {
            while (_orders.TryDequeue(out var o)) o();
            Tend(Now());
            var mine = _lent?.Room != false;
            if (!_visible || _shelf is null || _focus is null || !mine) { _wake.WaitOne(mine ? 100 : 4); last = Now(); still = 0; continue; }
            if (_world is null)
            {
                _models!.Merge(!_models.Has(_skin));
                _world = new World(_models!, _shelf, _pictures!) { Sheets = _sheets, Fade = 1, Wide = Short ? 0.5f : 1, Skin = _skin };
                _world.Look(_focus);
                _world.Invite(_guests);
                _world.Pad = _pad;
                _ears = new Ears(_world, h => Sounds?.Play(h));
                _pictures!.Around(_shelf, _focus);
            }
            var r = Ready();
            // The other looks come to it from another thread, so that nobody sees it.
            if (_models!.More)
            {
                if (_load is null || _load.Value.For != r) _load = (r, Task.Run(() => _models.Prepare(r)));
                else if (_load.Value.Is.IsCompletedSuccessfully) { r.Take(_load.Value.Is.Result); _models.Merge(); _load = null; Tidy.Soon(); }
                else if (_load.Value.Is.IsFaulted) { _models.Merge(); _load = null; }
            }
            if (r.Shapes < _models.Count) _models.Give(r);
            var stage = _stage!;
            _world.Aspect = (float)stage.Size.W / stage.Size.H; // How long the room is depends on it.
            // The light of this room first, then that of the others. While somebody chooses a theme, those that are nearest to it.
            if (Renderer.Known(_world.Room)) foreach (var e in _world.Showing && _world.Focus is { } its ? Near(its.Kit) : _skin.Rooms) if (!Baker.For(e, _world.Room.End, true).IsCompleted) break;
            if (Now() - looked > 3) { looked = Now(); hz = Stage.RefreshOf(_window); }
            // Nobody is there: everything stands still, and the graphics card rests.
            var idle = Environment.TickCount64 - _touched > Patience && (_way is Way.Shelf or Way.Reading || _way == Way.Again && !_sure && !_spared && _world.R >= World.Near);
            if (idle && still > 30) { _wake.WaitOne(250); last = Now(); if (Environment.TickCount64 - _touched > Patience && _orders.IsEmpty && _painted.IsEmpty && _pictures!.Settled && _sheets.Rests) continue; still = 0; }
            if (_under && opened && _revealed && _way == Way.Shelf && _world.Still && _orders.IsEmpty && Said && _sheets.Rests) { _wake.WaitOne(30); last = Now(); still = 0; continue; }
            // Without its light there is nothing to draw, and the computer has enough to do.
            if (!opened && !Renderer.Known(_world.Room))
            {
                if (there == 0) there = Now();
                _world.Step(0.02f);
                _pictures!.Take(r, 1, 10);
                _wake.WaitOne(15);
                last = Now();
                continue;
            }
            stage.Ahead = 2;
            stage.Wait();
            var now = Now();
            // Whole refreshes, so that small differences of the clock don't show.
            var passed = now - last;
            last = now;
            var steps = Math.Max(1, Math.Round(passed * hz));
            if (steps > 1 && pictures > 30) { late++; worst = Math.Max(worst, passed); }
            var seconds = (float)Math.Min(steps / hz, 0.05);

            // The first pictures of the shelf come in while it is dark.
            if (!opened || !_revealed)
            {
                if (there == 0) there = now;
                _world.Step(seconds);
                _pictures!.Take(r, 1, 40);
                // The nearest boxes have their covers. All others get theirs while somebody looks, and come in softly.
                _pictures.AllIn();
                if (!opened && Renderer.Known(_world.Room) && (_pictures.First >= 1 || now - there > 0.4) && (Sharp.Fits || pictures > 30)) { opened = true; _log($"the room is ready after {timer.ElapsedMilliseconds} ms"); Opened?.Invoke(); }
            }
            else
            {
                // At the end of a leap everything is there, as if it had always been.
                if (_world.Leaping) _pictures!.Take(r, seconds * 4, 12); else _pictures!.Take(r, seconds, _way == Way.Shelf ? 4 : 1);
                _world.Fade = Math.Max(0, _world.Fade - seconds / (Short ? 0.3f : 0.45f));
                _world.Wide = Math.Max(0, _world.Wide - seconds / 2.1f);
                Direct(seconds);
                _world.Life = Math.Clamp(_world.Life + (idle ? -seconds : seconds) / 1.5f, 0, 1);
                _sheets.Give(r, seconds);
                var (h0, m0, c0, lid0) = (_world.H, _world.M, _world.C, _world.Lids);
                _world.Step(seconds);
                Hover();
                _ears!.Step(seconds);
                _ears.Held(h0, _world.H, m0, _world.M);
                _ears.Loosened(c0, _world.C);
                _ears.Opened(lid0, _world.Lids);
                Released();
                if (_lent?.Room == false) continue; // The game has the screen again.
            }

            if (!stage.Fit()) { Lost(); continue; }
            var (w, h) = stage.Size;
            _world.Aspect = (float)w / h;
            var unit = h / 1080f;
            if (_unit != unit) { _unit = unit; lock (_painting) Monitor.PulseAll(_painting); }
            ID3D11ShaderResourceView? game = null;
            if (_world.Taped) game = Taped(stage, now);
            else if (_lent is { } lent && _showing is { } how && lent.Number > 0)
            {
                var fresh = lent.Take(out _aspect, _other);
                _other = false;
                if (stage.Tube(how, _aspect, now, fresh) is { } t)
                {
                    game = t.View;
                    (_world.Shape, _world.Fill) = (t.W / t.H, t.H / h);
                    _world.Shift = new((t.X + t.W / 2 - w / 2f) / (h / 2f), (h / 2f - t.Y - t.H / 2) / (h / 2f));
                }
            }
            var white = _showing?.White ?? 200;
            _world.Bright = _hdr ? 80f / white : 1;
            // Now and then one side of the room is looked at for the reflections.
            if (r.Curious(_world.Room)) { _world.Show(things, motes, true); r.Reflect(things, _world.Room); }
            _world.Show(things, motes);
            panels.Clear();
            var seen = (1 - Ease.Soft(_world.T, 0, 0.30f)) * (1 - Ease.Soft(Math.Max(_world.Wide, _world.Whole), 0.05f, 0.45f)) * (1 - _world.Fade) * (1 - Ease.Soft(_world.H));
            if (seen > 0) panels.Add(new(null, new(0, -0.62f, 1, 0.38f), 0.94f * seen) { Kind = PanelKind.Veil });
            Words(r, panels, seconds, seen, w, h);
            var most = Math.Min(1, MathF.Sqrt(8.3e6f / ((float)w * h)));
            if (pictures == 0) Sharp.Begin(stage.Spare, (float)w * h);
            var scale = Math.Min(Sharp.Scale, most);
            r.People = _world.People;
            r.Draw(stage.Target!, w, h, scale, _world.Camera(), _world.Screen(), _world.Dark, things, motes, panels, game, stage.Hdr, white, _world.Time, _world.Room, seconds, _world.Dim);
            if (!stage.Present(1)) { Lost(); continue; }
            pictures++;
            still = _world.Life <= 0 && _world.Still && _pictures!.Settled && _sheets.Rests && Said ? still + 1 : 0;

            // A graphics card that can't keep up draws fewer points.
            var before = Sharp.Scale;
            if (Sharp.Seen(r.Took * hz / 1000, scale)) _log($"the room takes {r.Took:0.0} ms, so it is drawn at {Sharp.Scale:0.00} of the size, not {before:0.00}. It waited {r.Waited:0.0} ms");

            if ((_way == Way.Going || _way == Way.Again && _world.R >= World.Done) && _world.Z >= 1 && _lent is { Number: > 0 } to) { (_world.R, _world.Reach) = (0, 0); _way = Way.Playing; ToGame(to); Arrived?.Invoke(); }
        }
        _log($"the room: {pictures} pictures at {hz:0} Hz, {late} late, the worst {worst * 1000:0} ms, the last took {_renderer?.Took:0.0} ms and waited {_renderer?.Waited:0.0} ms at {Sharp.Scale:0.00} of the size");
    }
    private float _aspect;

    /// <summary>The game has the screen from now on. What only the picture of the room needs is let go: in 4K that is half a gigabyte of the graphics card.</summary>
    private void ToGame(Lent to)
    {
        _renderer?.Let();
        _stage?.Rest();
        to.ToGame();
        Tidy.Soon();
    }

    private void Lost()
    {
        _log("the graphics card was lost, starting the room again");
        try { _tape?.Dispose(); _renderer?.Dispose(); } catch (SharpGen.Runtime.SharpGenException) { }
        (_renderer, _tape, _other) = (null, null, true);
        try { _stage?.Dispose(); } catch (SharpGen.Runtime.SharpGenException) { }
        Thread.Sleep(300);
        _stage = new Stage(_window, _hdr, true);
        if (_lent is { } l) l.Stage = _stage;
    }

    /// <summary>Moves the play on, or back.</summary>
    private void Direct(float seconds)
    {
        var w = _world!;
        var before = w.T;
        switch (_way)
        {
            case Way.Going:
                // From the far end of the shelf it takes a little longer.
                var far = Math.Clamp(0.62f + 0.08f * Vector3.Distance(w.Box(_focus!).At, Vector3.Zero), World.Arrive, 1.15f);
                var to = (w.T < World.Arrive ? World.Arrive / far : 1) * (_hurry ? 1.8f : 1);
                _rate += (to - _rate) * Math.Min(1, seconds * 9);
                w.T = Math.Min(w.End, w.T + seconds * _rate * (_hurry ? 1 : w.Pace));
                Heard(before, w.T);
                var first = _lent is { Number: > 0 };
                Tell(w, seconds, first);
                // Its first picture may take a moment to come.
                if (w.T >= w.On && first && !w.Taped)
                {
                    if (w.Warm == 0) _ears!.Tube(true);
                    w.Warm = Math.Min(1, w.Warm + seconds / 0.55f);
                }
                if (w.T >= w.End - 0.05f && w.Warm > 0.6f && w.Swap is 0 or > 0.88f) w.Z = Math.Min(1, w.Z + seconds / (World.Zoom / (_hurry ? 1.5f : 1)));
                break;
            case Way.Again:
                var (was, now) = (w.R, _spared ? Math.Max(0, w.R - seconds * 1.15f) : Math.Min(_sure ? World.Done : World.Near, w.R + seconds * (_hurry ? 1.6f : 1)));
                w.Restart(now);
                if (_spared && now <= 0)
                {
                    (w.R, w.Reach, _spared, _way) = (0, 0, false, Way.Playing);
                    ToGame(_lent!);
                    Put?.Invoke();
                    break;
                }
                bool At(float time) => was < time && now >= time;
                if (At(World.Cut - 0.04f)) _ears!.Press(true);
                if (At(World.Cut)) Pressed?.Invoke();
                if (At(World.Again - 0.04f)) _ears!.Press(false);
                if (At(World.Again)) Switched?.Invoke();
                break;
            case Way.Coming:
                if (w.Tape > 0) Untell(w, seconds);
                w.Watch = Math.Max(0, w.Watch - seconds / 0.7f);
                // It was left while its button was pressed.
                w.Reach = Math.Max(0, w.Reach - seconds / 0.5f);
                if (w.R > 0) w.R = w.R < World.Cut ? 0 : w.R + seconds is var on && on < World.Done ? on : 0;
                // The one begins before the other has quite ended, so that it takes no longer than it has to.
                if (w.Z > 0) { w.Z = Math.Max(0, w.Z - seconds / (_hurry ? 0.5f : 0.75f)); _rate = 0.5f; if (w.Z > 0.30f) break; }
                if (w.Warm > 0 && w.Off < 1)
                {
                    if (w.Off == 0) { _ears!.PowerOff(); _ears.Tube(false); Dark(); }
                    w.Off = Math.Min(1, w.Off + seconds / 0.30f);
                    if (w.Off < 0.7f || w.Z > 0) break;
                }
                Dark();
                if (w.Off is 0 or >= 1) w.Warm = 0;
                if (w.Z > 0) break;
                _rate += (World.Homeward(w.T, _hurry) - _rate) * Math.Min(1, seconds * 9);
                w.T = Math.Max(0, w.T - seconds * _rate * (_hurry ? 1 : w.Pace));
                Heard(before, w.T);
                if (w.T > 0) break;
                (_way, _lent, _showing, w.Off, w.Back, _rate) = (Way.Shelf, null, null, 0, false, 1);
                _touched = Environment.TickCount64;
                if (_focus != w.Focus && _focus is not null) w.Look(_focus);
                Home?.Invoke();
                break;
        }
    }

    /// <summary>The television goes on for a game that takes a moment, and over to it when it is there.</summary>
    private void Tell(World w, float seconds, bool first)
    {
        var own = w.Station is { Handy: true };
        w.Watch = Math.Clamp(w.Watch + (own && w.Tape > 0 && w.Fold == 0 && w.T >= w.End && _seen > 0.4f ? seconds / 1.2f : -seconds / 0.8f), 0, 1);
        if (w.Tape == 0)
        {
            if (first || _telling is null || w.T < 0.25f) return;
            _seen = 0;
            _begins = true;
            _ears!.Tube(true, true);
        }
        w.Tape = Math.Min(1, w.Tape + seconds / 0.5f);
        _seen += seconds;
        // It is seen long enough to be read, and the box on it is whole.
        if (w.Swap == 0 && w.Fold == 0 && !(first && w.T >= w.On && w.Tape >= 1 && _seen >= (_hurry ? 0.5f : 1.1f) && _tape is { Share: > 0.985f })) return;
        if (own)
        {
            if (w.Fold == 0) _ears!.Tube(false, true);
            w.Fold = Math.Min(1, w.Fold + seconds / 0.30f);
            if (w.Fold < 1) return;
        }
        else
        {
            var was = w.Swap;
            w.Swap = Math.Min(1, w.Swap + seconds / 0.85f);
            if (was < World.Caught && w.Swap >= World.Caught) { (w.Warm, _other) = (1, true); _ears!.Caught(); }
            if (w.Swap < 1) return;
        }
        (w.Tape, w.Fold, w.Swap) = (0, 0, 0);
        Say("tape", null);
    }

    /// <summary>It is left before the game was there.</summary>
    private void Untell(World w, float seconds)
    {
        if (w.Swap >= World.Caught) (w.Tape, w.Swap) = (0, 0);
        else
        {
            if (w.Fold == 0) { _ears!.Tube(false, true); if (w.T >= w.Switch) _ears.PowerOff(); Dark(); }
            (w.Swap, w.Fold) = (0, Math.Min(1, w.Fold + seconds / 0.30f));
            if (w.Fold >= 1) (w.Tape, w.Fold) = (0, 0);
        }
        if (w.Tape == 0) { _telling = null; Say("tape", null); }
    }

    /// <summary>The picture of that on the glass.</summary>
    private ID3D11ShaderResourceView? Taped(Stage stage, double now)
    {
        if (_telling is not { } told || _world is not { } w || _tape is null) return null;
        if (_begins)
        {
            (_begins, _taped) = (false, 0);
            _tape.Begin(_focus!.Kit.Id);
            var (game, kit) = (_focus.Game, _focus.Kit);
            _box = Task.Run(async () => Pictures.Front(await _cover(game).ConfigureAwait(false), game, kit));
        }
        if (_box is { IsCompleted: true } box) { _box = null; if (box.IsCompletedSuccessfully) _tape.Box(box.Result, _focus!.Kit); else _log($"no box on the television: {box.Exception?.InnerException?.Message}"); }
        var words = _slots["tape"];
        if (words.Next is { } sign) { words.Next = null; if (sign.Key == words.Wanted) _tape.Words(sign.Pixels); }
        // As often as a console would.
        var fresh = now - _taped > 1 / 61.0;
        if (fresh)
        {
            _tape.Draw((float)Math.Clamp(now - _taped, 0, 0.05), _lent is { Number: > 0 } ? null : (float?)told.Share, Ease.Part(w.Swap, 0, World.Caught));
            stage.Take(_tape.View, Tape.Width, Tape.Height);
            _taped = now;
        }
        return stage.Tube(told.How, 4f / 3, now, fresh)?.View;
    }

    /// <summary>The game ends when its console is off.</summary>
    private void Dark() { if (_dark) return; _dark = true; Ended?.Invoke(); }

    /// <summary>What is heard on the way, and what the console does at its time.</summary>
    private void Heard(float from, float to)
    {
        _ears!.Moved(from, to);
        if (from < _world!.Switch && to >= _world.Switch) Switched?.Invoke();
    }

    /// <summary>Ends in the background: nobody waits for the graphics card, and the room can be opened again meanwhile. Its window has to be there until <see cref="Gone"/>.</summary>
    public void Dispose()
    {
        if (!_end) Interlocked.Decrement(ref _open);
        _end = true;
        _wake.Set();
        lock (_painting) Monitor.PulseAll(_painting);
    }
}
