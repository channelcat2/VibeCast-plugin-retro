using VibeCast.Core;
using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

namespace VibeCast.Retro;

/// <summary>
/// One game controller. What it has is told by numbers: 0 to 99 are the buttons SDL knows by their place, and 100 to 199 its axes, two each, for the
/// one way and the other. Controllers that SDL doesn't know have buttons from 1000, a cross from 2000 and axes from 3000.
/// </summary>
internal abstract class Pad
{
    public const int South = 0, East = 1, West = 2, North = 3, Back = 4, Guide = 5, Start = 6, StickIn = 7, OtherIn = 8, LeftShoulder = 9, RightShoulder = 10, Up = 11, Down = 12, Left = 13, Right = 14;
    public const int StickLeft = 100, StickRight = 101, StickUp = 102, StickDown = 103, OtherLeft = 104, OtherRight = 105, OtherUp = 106, OtherDown = 107, LeftTrigger = 109, RightTrigger = 111;

    /// <summary>The buttons of a SNES controller lie where they lie on this one, so B is the lowest and A the one at the right, whatever is printed on them.</summary>
    public static IReadOnlyDictionary<Button, int[]> Usual { get; } = new Dictionary<Button, int[]>
    {
        [Button.B] = [South], [Button.A] = [East], [Button.Y] = [West], [Button.X] = [North], [Button.Select] = [Back], [Button.Start] = [Start], [Button.L] = [LeftShoulder], [Button.R] = [RightShoulder],
        [Button.L2] = [LeftTrigger], [Button.R2] = [RightTrigger], [Button.L3] = [StickIn], [Button.R3] = [OtherIn], [Button.Fast] = [OtherIn, RightTrigger],
        [Button.Up] = [Up, StickUp], [Button.Down] = [Down, StickDown], [Button.Left] = [Left, StickLeft], [Button.Right] = [Right, StickRight],
    };

    /// <summary>
    /// The Nintendo 64, as its emulators have it on a controller of today: A and B are where the thumb lies, the right stick is the four
    /// yellow buttons, Z is the left trigger, and R both at the right. Two of the yellow ones are on the free buttons too, for quick presses.
    /// </summary>
    private static readonly Dictionary<Button, int[]> Usual64 = new()
    {
        [Button.B] = [South], [Button.Y] = [West], [Button.A] = [East, OtherDown], [Button.X] = [North, OtherUp], [Button.L3] = [OtherLeft], [Button.R3] = [OtherRight],
        [Button.L2] = [LeftTrigger], [Button.L] = [LeftShoulder], [Button.R] = [RightShoulder, RightTrigger], [Button.R2] = [],
    };

    public abstract string Name { get; }
    /// <summary>The same for every controller of this kind. What was bound is kept under it.</summary>
    public abstract string Kind { get; }
    /// <summary>SDL knows where its buttons are. Otherwise it has to be bound first.</summary>
    public virtual bool Known => true;
    /// <summary>What is printed beside the two small buttons, for telling somebody to press them.</summary>
    public string BackName => Style == PadStyle.Switch ? "the − button" : PadNames.Of(Style, PadButton.View);
    public string StartName => Style == PadStyle.Switch ? "the + button" : PadNames.Of(Style, PadButton.Menu);
    protected virtual PadStyle Says => PadStyle.Other;
    /// <summary>Which controller it is. Somebody may have said so in the settings, for what is behind an adapter.</summary>
    public PadStyle Style => PadLooks.Of(Kind, Says);
    /// <summary>What it is called, which for an adapter is the controller behind it.</summary>
    public string Title => PadLooks.Chosen(Kind) && Style != PadStyle.Other ? PadPicture.NameOf(Style) : Name;
    /// <summary>What it holds, a bit for each <see cref="PadButton"/>, for a picture of it.</summary>
    public uint Lit
    {
        get
        {
            var all = 0u;
            if (!Known) return all;
            for (var i = 0; i <= (int)PadButton.Right; i++) if (Holds(i)) all |= 1u << i;
            if (Holds(LeftTrigger)) all |= 1u << (int)PadButton.LeftTrigger;
            if (Holds(RightTrigger)) all |= 1u << (int)PadButton.RightTrigger;
            return all;
        }
    }
    /// <summary>In hundredths, or null for a cable or when it does not say.</summary>
    public virtual int? Battery => null;
    /// <summary>0 for player 1.</summary>
    public int Player { get; set; }
    public Dictionary<Button, int[]> Bound { get; set; } = [];
    /// <summary>What was bound for one console only, by its id.</summary>
    public Dictionary<string, Dictionary<Button, int[]>> Own { get; } = [];
    /// <summary>The console it is used for now, or null for any.</summary>
    public string? For { get; set; }
    private Dictionary<Button, int[]> Now => For is { } f && Own.TryGetValue(f, out var own) ? own : Bound;
    /// <summary>What is played has sticks of its own, so that these don't stand for the cross.</summary>
    public bool Sticks { get; set; }
    public bool Uses(int input) => Now.Values.Any(v => v.Contains(input)) || Is64 && Now.Count == 0 && Usual64.Values.Any(v => v.Contains(input));
    private bool Is64 => Known && For == "n64";

    public abstract bool Holds(int input);
    /// <summary>From -1 to 1.</summary>
    public virtual float Axis(int axis) => 0;
    /// <summary>Lets it shake until it is told otherwise, from 0 to 1.</summary>
    public virtual void Shake(float strong, float weak) { }
    /// <summary>Everything that can be pressed on it.</summary>
    public abstract IEnumerable<int> Inputs { get; }
    public virtual void Close() { }

    /// <summary>What opens the menu in a game, one of <see cref="MenuButton.Ways"/>.</summary>
    public Func<string>? MenuWith { get; set; }

    /// <summary>The one whose buttons are meant. For all of them, the SNES stands in.</summary>
    internal static GameSystem Console(string? id) => id is null ? GameSystem.Snes : GameSystem.Of(id) ?? GameSystem.Snes;

    /// <summary>
    /// What makes a game go faster. A button that the console needs itself, or that opens the menu, never does it, so that one press does one thing.
    /// What was chosen for every console also counts for one that has buttons of its own from before there was a choice.
    /// </summary>
    private int[] Fast()
    {
        var all = Now.TryGetValue(Button.Fast, out var own) || Bound.TryGetValue(Button.Fast, out own) ? own : Known ? Usual[Button.Fast] : [];
        if (all.Length == 0) return all;
        var console = Console(For);
        var menu = MenuWith?.Invoke() is { } way ? MenuButton.For(way, console, this) switch { MenuButton.Stick => OtherIn, MenuButton.Trigger => LeftTrigger, _ => -1 } : -1;
        return [.. all.Where(i => i != menu && !(Sticks && IsStick(i)) && !console.Buttons.Keys.Any(b => InputsOf(b).Contains(i)))];
    }

    public int[] InputsOf(Button b)
    {
        if (b == Button.Fast) return Fast();
        // What was bound for every console says nothing about the yellow buttons at the left and right, for no other console has them.
        var bound = Now.TryGetValue(b, out var own) && !(Is64 && Now == Bound && b is (Button.L3 or Button.R3));
        var all = bound ? own! : !Known ? [] : Is64 && Usual64.TryGetValue(b, out var here) ? here : Usual[b];
        return Sticks && Array.Exists(all, IsStick) ? [.. all.Where(i => !IsStick(i))] : all;
    }
    /// <summary>The right stick stays four buttons on the Nintendo 64.</summary>
    private bool IsStick(int input) => input >= StickLeft && input <= (Is64 ? StickDown : OtherDown);
    /// <summary>How far a button is pressed, from 0 to 1, for those that are more than on and off. The two triggers are on most controllers, and anything else is all or nothing.</summary>
    public float Far(Button b)
    {
        var most = 0f;
        foreach (var i in InputsOf(b)) most = Math.Max(most, Far(i) is var f && f >= Loose ? f : 0);
        return most;
    }
    /// <summary>A trigger that nobody touches does not always rest at 0.</summary>
    private const float Loose = 0.06f;
    /// <summary>How far one of its inputs is pressed, from 0 to 1.</summary>
    protected virtual float Far(int input) => Holds(input) ? 1 : 0;
    public bool Holds(Button b) { foreach (var i in InputsOf(b)) if (Holds(i)) return true; return false; }
    /// <summary>A bit for each <see cref="Button"/> that is held.</summary>
    public int Buttons
    {
        get
        {
            var all = 0;
            for (var b = 0; b < 16; b++) if (Holds((Button)b)) all |= 1 << b;
            // A cross can't be pressed both ways at once, and some games break when a stick and the cross do it together.
            if ((all & 0x30) == 0x30) all &= ~0x30;
            if ((all & 0xC0) == 0xC0) all &= ~0xC0;
            return all;
        }
    }

    public string Say(Button b) => InputsOf(b) is { Length: > 0 } f ? string.Join(" or ", f.Select(Say)) : "not assigned";
    public virtual string Say(int input) => Style != PadStyle.Other && Known && input is (>= South and <= North) or Back or Start or LeftShoulder or RightShoulder or LeftTrigger or RightTrigger
        ? PadNames.Of(Style, input switch { LeftTrigger => PadButton.LeftTrigger, RightTrigger => PadButton.RightTrigger, _ => (PadButton)input }) : input switch
    {
        South => "Bottom button", East => "Right button", West => "Left button", North => "Top button", Back => "Back", Guide => "Home", Start => "Start", StickIn => "Left stick press", OtherIn => "Right stick press",
        LeftShoulder => "Left shoulder", RightShoulder => "Right shoulder", Up => "D-pad up", Down => "D-pad down", Left => "D-pad left", Right => "D-pad right",
        StickLeft => "Stick left", StickRight => "Stick right", StickUp => "Stick up", StickDown => "Stick down", OtherLeft => "Right stick left", OtherRight => "Right stick right", OtherUp => "Right stick up", OtherDown => "Right stick down",
        LeftTrigger => "Left trigger", RightTrigger => "Right trigger", < 100 => $"Button {input + 1}", < 1000 => $"Axis {(input - 100) / 2 + 1}",
        < 2000 => $"Button {input - 999}", < 3000 => ((input - 2000) % 4) switch { 0 => "D-pad up", 1 => "D-pad right", 2 => "D-pad down", _ => "D-pad left" }, _ => $"Axis {(input - 3000) / 2 + 1}{(input % 2 == 0 ? " −" : " +")}",
    };
}

/// <summary>Whom the controllers are for, and what their buttons do in VibeCast's menus. Reads them on a thread of its own, and only while VibeCast is in front.</summary>
internal sealed unsafe class Pads : IDisposable
{
    private readonly RetroSettings _settings;
    private readonly Func<bool> _front;
    private readonly Action<Action> _later;
    private readonly Action<string> _log;
    private readonly Lock _lock = new();
    private readonly List<Pad> _pads = [];
    private readonly Dictionary<string, int> _was = []; // Whoever comes back is the player they were.
    private readonly ManualResetEventSlim _stop = new();
    private readonly Thread? _thread;
    private int _connected;

    /// <summary>A controller came or went, or changed places. On the interface thread.</summary>
    public event Action? Changed;
    /// <summary>A button that moves through VibeCast. On the interface thread.</summary>
    public event Action<Nav>? Pressed;
    /// <summary>The first controller, while controllers are what is used. Null for a keyboard, a remote or the mouse.</summary>
    public Pad? Used => InHand.With == Hand.Controller ? All.FirstOrDefault() : null;
    /// <summary>A game or the page that binds buttons has the controllers for itself.</summary>
    public volatile bool Taken;

    public Pads(RetroSettings settings, Func<bool> front, Action<Action> later, Action<string> log, int? pretended = null)
    {
        (_settings, _front, _later, _log) = (settings, front, later, log);
        PadLooks.Changed += Looks;
        // For checks: controllers that are only pretended, so that nobody's real ones are touched.
        if (pretended is null && int.TryParse(Environment.GetEnvironmentVariable("VIBECAST_RETRO_PADS"), out var said)) pretended = said;
        if (pretended is { } fake)
        {
            for (var i = 0; i < fake; i++) Add(new Pretended(i));
            return;
        }
        _thread = new Thread(Watch) { IsBackground = true, Name = "Controllers", Priority = ThreadPriority.Highest }; // A short tap is lost when a busy PC lets it wait. It sleeps nearly all the time.
        _thread.Start();
    }

    /// <summary>Somebody said which controller it is.</summary>
    private void Looks() => Changed?.Invoke();

    /// <summary>In the order of the players.</summary>
    public List<Pad> All { get { lock (_lock) return [.. _pads.OrderBy(p => p.Player)]; } }
    /// <summary>How many are connected, also while VibeCast leaves them alone.</summary>
    public int Count { get { lock (_lock) return Math.Max(_connected, _pads.Count); } }

    internal void Add(Pad pad)
    {
        lock (_lock)
        {
            var key = pad.Kind;
            pad.Player = _was.TryGetValue(key, out var was) && _pads.All(p => p.Player != was) ? was : Enumerable.Range(0, 99).First(n => _pads.All(p => p.Player != n));
            if (_settings.Bindings.TryGetValue(pad.Kind, out var bound)) pad.Bound = new(bound);
            foreach (var s in GameSystem.All) if (_settings.Bindings.TryGetValue($"{pad.Kind}/{s.Id}", out var own)) pad.Own[s.Id] = new(own);
            (pad.For, pad.Sticks, pad.MenuWith) = (_for, _sticks, () => _settings.MenuWith);
            _pads.Add(pad);
        }
        _later(() => Changed?.Invoke());
    }

    /// <summary>Gives a controller to another player. Whoever had that place takes the old one.</summary>
    public void Seat(Pad pad, int player)
    {
        lock (_lock)
        {
            if (_pads.FirstOrDefault(p => p.Player == player) is { } other) other.Player = pad.Player;
            pad.Player = player;
        }
        Changed?.Invoke();
    }

    /// <summary>From now on the controllers do what was bound for this console. Null for what goes for all.</summary>
    public string? For { get => _for; set { lock (_lock) { _for = value; foreach (var p in _pads) p.For = value; } Sticks = value is { } id && GameSystem.Of(id) is { Sticks: true }; } }
    /// <summary>What is played now has sticks. Follows from the console, but some of its games know none.</summary>
    public bool Sticks { get => _sticks; set { lock (_lock) { _sticks = value; foreach (var p in _pads) p.Sticks = value; } } }
    private bool _sticks;
    /// <summary>Lets the controllers of a player shake.</summary>
    public void Shake(int player, float strong, float weak)
    {
        if (!_settings.Shakes) return;
        lock (_lock) foreach (var p in _pads) if (p.Player == player) p.Shake(strong, weak);
    }
    public void Calm() { lock (_lock) foreach (var p in _pads) p.Shake(0, 0); }
    private string? _for;

    /// <summary>Binds buttons on every controller of this kind, for the console that is chosen now. Null goes back to what is usual.</summary>
    public void Bind(Pad pad, Dictionary<Button, int[]>? bound)
    {
        lock (_lock)
        {
            var key = _for is null ? pad.Kind : $"{pad.Kind}/{_for}";
            if (bound is null) _settings.Bindings.Remove(key);
            else _settings.Bindings[key] = bound;
            foreach (var p in _pads.Where(p => p.Kind == pad.Kind))
                if (_for is null) p.Bound = bound is null ? [] : new(bound);
                else if (bound is null) p.Own.Remove(_for);
                else p.Own[_for] = new(bound);
        }
        _settings.Save();
        Changed?.Invoke();
    }

    /// <summary>Asks the controllers now, for a game that is about to work out its next picture.</summary>
    public void Read(Action<IReadOnlyList<Pad>> read)
    {
        lock (_lock)
        {
            if (_thread is not null && _pads.Count > 0) SDL_UpdateJoysticks();
            read(_pads);
        }
    }

    /// <summary>The button is held on one of them that does this in the pages.</summary>
    public bool Holds(Nav nav) { lock (_lock) return PadMenu.Holds(_pads, nav); }

    // ---- The thread ----

    private void Watch()
    {
        // Starting takes a while, and the home page comes first.
        if (_stop.Wait(1500)) return;
        try
        {
            SDL_SetHint(SDL_HINT_JOYSTICK_ALLOW_BACKGROUND_EVENTS, "1"); // There is no window of SDL's own to be in front.
            SDL_SetHint("SDL_JOYSTICK_THREAD"u8, "1"u8);
            if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD | SDL_InitFlags.SDL_INIT_JOYSTICK)) { _log($"controllers can't be read: {SDL_GetError()}"); return; }
            var menu = new PadMenu();
            var looked = 0L;
            while (!_stop.IsSet)
            {
                var front = _front();
                if (Environment.TickCount64 - looked > 400) { looked = Environment.TickCount64; Look(front); }
                Nav[] pressed = [];
                if (front && _pads.Count > 0)
                    lock (_lock)
                    {
                        SDL_UpdateJoysticks();
                        pressed = menu.Next(_pads, Environment.TickCount64, !Taken && _settings.PadsMove);
                    }
                foreach (var n in pressed) _later(() => { if (_front() && !Taken) Pressed?.Invoke(n); });
                _stop.Wait(!front || _pads.Count == 0 ? 250 : 12);
            }
        }
        catch (Exception e) { _log($"controllers stopped: {e}"); }
        finally
        {
            Look(false);
            SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD | SDL_InitFlags.SDL_INIT_JOYSTICK);
        }
    }

    /// <summary>Opens the controllers that came and lets go of those that left. Of all of them, while VibeCast is not in front, for other programs may want them.</summary>
    private void Look(bool front)
    {
        SDL_UpdateJoysticks();
        var here = new List<SDL_JoystickID>();
        int n;
        var ids = SDL_GetJoysticks(&n);
        if (ids is not null) { for (var i = 0; i < n; i++) here.Add(ids[i]); SDL_free(ids); }
        var changed = here.Count != _connected;
        _connected = here.Count;
        List<Pad> gone;
        lock (_lock)
        {
            gone = _pads.Where(p => !front || !here.Contains(((Real)p).Id)).ToList();
            foreach (var p in gone) { _pads.Remove(p); _was[p.Kind] = p.Player; p.Close(); }
        }
        if (front) foreach (var id in here) if (All.All(p => ((Real)p).Id != id) && Real.Open(id) is { } pad) { Add(pad); changed = false; }
        if (changed || gone.Count > 0) _later(() => Changed?.Invoke());
    }

    public void Dispose()
    {
        PadLooks.Changed -= Looks;
        _stop.Set();
        _thread?.Join(2000);
    }

    private sealed class Real : Pad
    {
        private readonly SDL_Gamepad* _pad;
        private readonly SDL_Joystick* _stick;
        private readonly int _buttons, _hats, _axes;
        private readonly short[] _rest;
        public SDL_JoystickID Id { get; }
        public override string Name { get; }
        public override string Kind { get; }
        public override bool Known => _pad is not null;

        public static Real? Open(SDL_JoystickID id)
        {
            var pad = SDL_IsGamepad(id) ? SDL_OpenGamepad(id) : null;
            var stick = pad is not null ? SDL_GetGamepadJoystick(pad) : SDL_OpenJoystick(id);
            return stick is null ? null : new Real(id, pad, stick);
        }

        private Real(SDL_JoystickID id, SDL_Gamepad* pad, SDL_Joystick* stick)
        {
            Id = id;
            _pad = pad;
            _stick = stick;
            Name = (pad is not null ? SDL_GetGamepadName(pad) : SDL_GetJoystickName(stick)) ?? "Controller";
            var guid = SDL_GetJoystickGUID(stick);
            Kind = Convert.ToHexString(new ReadOnlySpan<byte>(&guid, 16));
            (_buttons, _hats, _axes) = (SDL_GetNumJoystickButtons(stick), SDL_GetNumJoystickHats(stick), SDL_GetNumJoystickAxes(stick));
            _rest = new short[Math.Max(0, _axes)];
            // Some axes, such as triggers, rest at one end.
            for (var i = 0; i < _rest.Length; i++) { short at; if (SDL_GetJoystickAxisInitialState(stick, i, &at)) _rest[i] = at; }
        }

        private SDL_GamepadType Type => _pad is null ? SDL_GamepadType.SDL_GAMEPAD_TYPE_UNKNOWN : SDL_GetGamepadType(_pad);
        /// <summary>What it says it is. An adapter says it is one of its own.</summary>
        protected override PadStyle Says => Type switch
        {
            SDL_GamepadType.SDL_GAMEPAD_TYPE_XBOX360 => PadStyle.Xbox360, SDL_GamepadType.SDL_GAMEPAD_TYPE_XBOXONE => PadStyle.Xbox,
            SDL_GamepadType.SDL_GAMEPAD_TYPE_PS3 => PadStyle.PlayStation3, SDL_GamepadType.SDL_GAMEPAD_TYPE_PS4 => PadStyle.PlayStation4, SDL_GamepadType.SDL_GAMEPAD_TYPE_PS5 => PadStyle.PlayStation5,
            SDL_GamepadType.SDL_GAMEPAD_TYPE_NINTENDO_SWITCH_PRO or SDL_GamepadType.SDL_GAMEPAD_TYPE_NINTENDO_SWITCH_JOYCON_PAIR => PadStyle.Switch, _ => PadStyle.Other,
        };

        public override int? Battery
        {
            get
            {
                int percent;
                var state = SDL_GetJoystickPowerInfo(_stick, &percent);
                return state == SDL_PowerState.SDL_POWERSTATE_ON_BATTERY && percent >= 0 ? percent : null;
            }
        }

        public override IEnumerable<int> Inputs => Known
            ? Enumerable.Range(0, (int)SDL_GamepadButton.SDL_GAMEPAD_BUTTON_COUNT).Concat(Enumerable.Range(100, 8)).Append(LeftTrigger).Append(RightTrigger)
            : Enumerable.Range(1000, _buttons).Concat(Enumerable.Range(2000, _hats * 4)).Concat(Enumerable.Range(3000, _axes * 2));

        public override bool Holds(int input)
        {
            if (input < 1000 != Known) return false;
            if (input < 100) return SDL_GetGamepadButton(_pad, (SDL_GamepadButton)input);
            if (input < 1000)
            {
                var v = SDL_GetGamepadAxis(_pad, (SDL_GamepadAxis)((input - 100) / 2));
                return input % 2 == 0 ? v < -16000 : v > (input >= 108 ? 10000 : 16000);
            }
            if (input < 2000) return SDL_GetJoystickButton(_stick, input - 1000);
            if (input < 3000) return (SDL_GetJoystickHat(_stick, (input - 2000) / 4) & (1 << ((input - 2000) % 4))) != 0;
            var axis = (input - 3000) / 2;
            if (axis >= _rest.Length) return false;
            var moved = SDL_GetJoystickAxis(_stick, axis) - _rest[axis];
            return input % 2 == 0 ? moved < -16000 : moved > 16000;
        }

        protected override float Far(int input)
        {
            if (Known && input is LeftTrigger or RightTrigger) return Math.Clamp(SDL_GetGamepadAxis(_pad, (SDL_GamepadAxis)((input - 100) / 2)) / 32767f, 0, 1);
            if (Known || input < 3000 || (input - 3000) / 2 is var axis && axis >= _rest.Length) return base.Far(input);
            // From where it rests to the end on that side.
            var (rest, moved) = ((int)_rest[axis], SDL_GetJoystickAxis(_stick, axis) - _rest[axis]);
            var way = input % 2 == 0 ? rest + 32768 : 32767 - rest;
            return way < 16000 ? 0 : Math.Clamp((input % 2 == 0 ? -moved : moved) / (float)way, 0, 1);
        }

        private bool _shakes;
        public override void Shake(float strong, float weak)
        {
            if (_pad is null || !_shakes && strong + weak == 0) return;
            _shakes = strong + weak > 0;
            // Long enough for any game, and short enough for one that stopped over an error.
            SDL_RumbleGamepad(_pad, (ushort)(strong * 65535), (ushort)(weak * 65535), 10_000);
        }
        public override float Axis(int axis) => _pad is null ? axis < _rest.Length && axis < 2 ? (SDL_GetJoystickAxis(_stick, axis) - _rest[axis]) / 32767f : 0 : SDL_GetGamepadAxis(_pad, (SDL_GamepadAxis)axis) / 32767f;
        public override void Close() { if (_pad is not null) SDL_CloseGamepad(_pad); else SDL_CloseJoystick(_stick); }
    }

    /// <summary>For checks.</summary>
    internal sealed class Pretended(int number) : Pad
    {
        public HashSet<int> Down1 { get; } = [];
        /// <summary>Triggers that are pressed only this far.</summary>
        public Dictionary<int, float> Partly { get; } = [];
        protected override float Far(int input) => Partly.TryGetValue(input, out var f) ? f : base.Far(input);
        public override string Name => new[] { "Xbox Wireless Controller", "DualSense Wireless Controller", "Nintendo Switch Pro Controller", "SNES Controller", "8BitDo Pro 2" }[number % 5];
        public override string Kind => $"pretended{number}";
        protected override PadStyle Says => (number % 5) switch { 0 => PadStyle.Xbox, 1 => PadStyle.PlayStation5, 2 => PadStyle.Switch, _ => PadStyle.Other };
        public override int? Battery => number switch { 0 => 80, 1 => 15, _ => null };
        /// <summary>A file with a line for each controller, with the numbers of the inputs it holds. It can change while the game runs.</summary>
        private static readonly string? Told = Environment.GetEnvironmentVariable("VIBECAST_RETRO_HOLD");
        private long _read;
        public override bool Holds(int input)
        {
            if (Told is not null && Environment.TickCount64 - _read > 50)
            {
                _read = Environment.TickCount64;
                try
                {
                    var lines = System.IO.File.ReadAllLines(Told);
                    Down1.Clear();
                    if (number < lines.Length) foreach (var n in lines[number].Split(' ', StringSplitOptions.RemoveEmptyEntries)) Down1.Add(int.Parse(n));
                }
                catch (System.IO.IOException) { } // It is being written.
            }
            return Down1.Contains(input) || Partly.TryGetValue(input, out var far) && far > 0.305f; // As a real one says it.
        }
        /// <summary>A stick is pushed all the way when one of its ends is held.</summary>
        public override float Axis(int axis) => (Holds(StickRight + axis * 2) ? 1 : 0) - (Holds(StickLeft + axis * 2) ? 1 : 0);
        public override IEnumerable<int> Inputs => Enumerable.Range(0, 15);
    }
}

/// <summary>Turns the buttons of controllers into moves through menus. A held direction repeats.</summary>
internal sealed class PadMenu
{
    // The button with the logo is missing here, because VibeCast itself takes it.
    private static readonly (int[] Inputs, Nav Nav, bool Repeats)[] Moves =
    [
        ([Pad.Up, Pad.StickUp], Nav.Up, true), ([Pad.Down, Pad.StickDown], Nav.Down, true), ([Pad.Left, Pad.StickLeft], Nav.Left, true), ([Pad.Right, Pad.StickRight], Nav.Right, true),
        ([Pad.South], Nav.Select, false), ([Pad.East], Nav.Back, false), ([Pad.North], Nav.Menu, false), ([Pad.Start], Nav.Escape, false), ([Pad.West], Nav.PlayPause, false),
        ([Pad.LeftShoulder], Nav.PageUp, true), ([Pad.RightShoulder], Nav.PageDown, true), ([Pad.RightTrigger], Nav.Forward, false),
        ([Pad.LeftTrigger], Nav.Rewind, false), ([Pad.OtherLeft], Nav.Previous, false), ([Pad.OtherRight], Nav.Next, false),
    ];
    private readonly long[] _next = new long[Moves.Length]; // 0 while it is up.

    /// <param name="wanted">Without it, what is held now only counts once it was let go.</param>
    public Nav[] Next(IReadOnlyList<Pad> pads, long now, bool wanted)
    {
        var all = new List<Nav>();
        for (var i = 0; i < Moves.Length; i++)
        {
            var (inputs, nav, repeats) = Moves[i];
            var held = pads.Any(p => p.Known ? inputs.Any(p.Holds) : (p.Bound.Count > 0 || p.Own.Count > 0) && Stands(p, nav));
            if (!held) { _next[i] = 0; continue; }
            if (!wanted) { _next[i] = long.MaxValue; continue; }
            if (_next[i] != 0 && now < _next[i]) continue;
            all.Add(nav);
            _next[i] = !repeats ? long.MaxValue : now + (_next[i] == 0 ? 380 : 95);
        }
        return [.. all];
    }

    public static bool Holds(IReadOnlyList<Pad> pads, Nav nav) => Moves.Where(m => m.Nav == nav).Any(m => pads.Any(p => p.Known && m.Inputs.Any(p.Holds)));

    /// <summary>A controller SDL doesn't know, once its buttons are bound.</summary>
    private static bool Stands(Pad p, Nav nav) => nav switch
    {
        Nav.Up => p.Holds(Button.Up), Nav.Down => p.Holds(Button.Down), Nav.Left => p.Holds(Button.Left), Nav.Right => p.Holds(Button.Right), Nav.Select => p.Holds(Button.B), Nav.Back => p.Holds(Button.A),
        Nav.Menu => p.Holds(Button.Start) && !p.Holds(Button.Select), Nav.PageUp => p.Holds(Button.L), Nav.PageDown => p.Holds(Button.R), _ => false,
    };
}
