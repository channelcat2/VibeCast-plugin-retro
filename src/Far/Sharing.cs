using System.Net.Http;
using System.Text;
using VibeCast.Core;

namespace VibeCast.Retro.Far;

/// <summary>A controller of somebody who joined.</summary>
internal sealed class FarPad(string who, int index)
{
    public string Who { get; } = who;
    public int Index { get; } = index;
    public string Person { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>From 0, or -1 while it only looks on.</summary>
    public int Player { get; set; } = -1;
    public Held Held { get; set; }
    /// <summary>It is connected now.</summary>
    public bool Here { get; set; }
    /// <summary>Its number among all controllers of this person, by which the party's order knows it. -1 without a place.</summary>
    public int Place { get; set; } = -1;
}

/// <summary>
/// The game that runs here, for the others of the party: its picture and sound go out, and their buttons come in. Who is which player comes
/// from the party's order, which stays the same from game to game. With an older server, whoever runs it decides for this game only. The game's own thread only copies; the work is done on another.
/// </summary>
internal sealed class Sharing : IShares, IDisposable
{
    /// <summary>Buttons that were not heard of for so long are let go.</summary>
    private const long Silence = 1500;

    private sealed class Guest(byte number, string person)
    {
        public byte Number { get; } = number;
        public string Person { get; } = person;
        public string? Who { get; set; }
        /// <summary>When the buttons were pressed that came last, and those that the game has taken, by the clock over there.</summary>
        public uint Stamp { get; set; }
        public uint Taken { get; set; }
        public int Delay { get; set; }
        public long Heard { get; set; }
        /// <summary>It runs the game itself.</summary>
        public bool Net { get; set; }
        /// <summary>Why it does not.</summary>
        public string? Why { get; set; }
        /// <summary>What it holds, by the picture it is for, and what it held last.</summary>
        public Queue<(int Frame, Held[] Held)> Later { get; } = [];
        public Held[] Last { get; set; } = [];
        public int Newest { get; set; }
    }

    private readonly IServer _server;
    private readonly Game _game;
    private readonly Func<string, string> _name;
    private readonly Func<IEnumerable<int>> _taken;
    private readonly Action<string> _log;
    private readonly Lock _gate = new();
    private readonly Dictionary<byte, Guest> _guests = [];
    private readonly List<FarPad> _pads = []; // Also of those who left, so that whoever comes back is the player they were.
    private readonly HostLine _wire;
    private readonly Caster _caster;
    private volatile bool _end, _paused;
    private bool _sticks;

    /// <summary>What the party calls it.</summary>
    public string Key { get; }
    /// <summary>Somebody came or went, or plays with another controller. On any thread.</summary>
    public event Action? Changed;

    /// <param name="name">What a person is called.</param>
    /// <param name="taken">The players of the controllers that are here.</param>
    public Sharing(IServer server, Game game, string key, bool sticks, Func<string, string> name, Func<IEnumerable<int>> taken, Action<string> log)
    {
        (_server, Key, _game, _sticks, _name, _taken, _log) = (server, key, game, sticks, name, taken, log);
        // The line may already bring something before the rest is here, so that waits for the lock.
        lock (_gate)
        {
            _wire = new(server, $"v1/game?show={key}", Take, on => { if (!on) Alone(); }, Whole, log);
            _caster = new(() => { lock (_gate) return Watched && _wire.Open; }, () => _wire.Pictures, () => { lock (_gate) return [.. _guests.Values.Where(g => g.Who is not null).Select(g => (g.Number, g.Taken))]; }, _wire.Send, log);
        }
        _server.Changed += Settle;
        Settle();
    }

    /// <summary>Those who are connected now.</summary>
    public List<FarPad> Pads { get { lock (_gate) return [.. _pads.Where(p => p.Here)]; } }
    /// <summary>The people who look on or play.</summary>
    public List<string> People { get { lock (_gate) return [.. _guests.Values.Select(g => g.Person).Distinct()]; } }
    /// <summary>How long the buttons of somebody take until they see what they did, in milliseconds. 0 while that is not known.</summary>
    public int DelayOf(string who) { lock (_gate) return _guests.Values.FirstOrDefault(g => g.Who == who)?.Delay ?? 0; }

    /// <summary>They are on the same network, and nothing of the game goes over the server.</summary>
    public bool Directly(string who) { byte? n; lock (_gate) n = _guests.Values.FirstOrDefault(g => g.Who == who)?.Number; return n is { } number && _wire.Direct(number); }

    // ---- When somebody else runs the game ----

    /// <summary>Gives the game to others and takes it back. Null when that can't be.</summary>
    public HostSide? Over { get; set; }
    private byte? _runs;
    private bool _pausedThere;
    /// <summary>What it takes to go on with the game in place of this PC. Null when nobody may.</summary>
    public NetGame? Takes { get { lock (_gate) return _takes; } set { lock (_gate) { if (_takes == value) return; _takes = value; } Tell(); Changed?.Invoke(); } }
    private NetGame? _takes;
    /// <summary>This one runs the game now, or nobody but the host.</summary>
    public void Runs(byte? number) { lock (_gate) { if (_runs == number && _pass is null) return; (_runs, _pass) = (number, null); } if (number is null) _caster.Clear(); Tell(); Changed?.Invoke(); }
    /// <summary>The game is about to go there, or back here for null.</summary>
    public void Goes(byte? number, bool now)
    {
        lock (_gate)
        {
            var me = _server.Me?.Id ?? "";
            string PersonOf(byte? n) => n is { } at && _guests.TryGetValue(at, out var g) ? g.Person ?? me : me;
            _pass = new(PersonOf(_runs), PersonOf(number), now);
        }
        Tell();
        Changed?.Invoke();
    }
    public Pass? Pass { get { lock (_gate) return _pass; } }
    /// <summary>The person on whose PC the game runs now. In netplay that is everybody's, so it is the party's host.</summary>
    public string? RunsAt { get { lock (_gate) return At(); } }
    private string? At() => _lead is not null && _leader is { } host && _guests.Values.Any(g => g.Net && g.Person == host) ? host : _runs is { } r && _guests.TryGetValue(r, out var g) ? g.Person : _server.Me?.Id;
    private Pass? _pass;
    private string? _leader;
    /// <summary>Everybody else who is there, with what stands for their VibeCast.</summary>
    public List<(byte Number, string Person)> Others { get { lock (_gate) return [.. _guests.Values.Where(g => g.Who is not null).Select(g => (g.Number, g.Person))]; } }
    /// <summary>Whoever runs the game has the menu open.</summary>
    public bool PausedThere { get => _pausedThere; set { if (_pausedThere == value) return; _pausedThere = value; Tell(); Changed?.Invoke(); } }
    /// <summary>A controller here shakes, as somebody else's game says.</summary>
    public Action<byte[]>? Shaken { get; set; }
    public (string Who, string Person)? WhoIs(byte number) { lock (_gate) return _guests.TryGetValue(number, out var g) && g.Who is { } who ? (who, g.Person) : null; }
    public byte? NumberOf(string who) { lock (_gate) return _guests.Values.FirstOrDefault(g => g.Who == who)?.Number; }
    /// <summary>Which buttons of the others were heard of last.</summary>
    public List<(byte Number, uint Stamp)> Stamps(byte but) { lock (_gate) return [.. _guests.Values.Where(g => g.Number != but && g.Who is not null).Select(g => (g.Number, g.Stamp))]; }
    public void ToOne(byte number, byte what, byte turn, params ReadOnlySpan<byte> more) => _wire.Send(Far.Over.ToGuest(number, what, turn, more));
    /// <summary>What comes from the one who runs the game, to all others.</summary>
    public void Forward(byte[] m, byte from) => _wire.Send(m, from);

    public bool Paused { get => _paused; set { if (_paused == value) return; _paused = value; if (value) Show([]); Tell(); } }
    /// <summary>The sticks of the controllers are sticks in this game.</summary>
    public bool Sticks { get => _sticks; set { if (_sticks == value) return; _sticks = value; Tell(); } }

    private Leading? _lead;
    /// <summary>For the game's thread, when somebody else runs the game too.</summary>
    public Leading? Lead { get { lock (_gate) return _guests.Values.Any(g => g.Net) ? _lead : null; } }
    /// <summary>What it takes for the others to run the game themselves. Null when it is streamed to everybody.</summary>
    public NetGame? Net
    {
        get { lock (_gate) return _lead?.Game; }
        set
        {
            lock (_gate)
            {
                if (_lead?.Game == value) return;
                _lead = value is null ? null : new(_game.Console, value, _wire.Send, _wire.Slowly);
                foreach (var g in _guests.Values) { (g.Net, g.Why, g.Last) = (false, null, []); g.Later.Clear(); }
            }
            Whole();
            Tell();
            Changed?.Invoke();
        }
    }
    private Lending? _lends;
    /// <summary>Lets those who don't have the game fetch it from here, for netplay. Not on the thread of the interface: it reads the drive.</summary>
    public void Lend()
    {
        if (_lends is not null) return;
        var lends = Lending.Of(_game, _wire, _log);
        lock (_gate) _lends = lends;
    }
    /// <summary>Whether somebody runs the game too, and if not, why. Null while nobody asked for that.</summary>
    public (bool Net, string? Why)? HowOf(string who) { lock (_gate) return _lead is not null && _guests.Values.FirstOrDefault(g => g.Who == who) is { } g ? (g.Net, g.Why) : null; }

    /// <summary>Makes a controller another player, or lets it only look on with -1. Two may hold the same one.</summary>
    public void Seat(FarPad pad, int player)
    {
        lock (_gate) { pad.Player = player; pad.Held = default; }
        Tell();
        Changed?.Invoke();
    }

    // ---- Who is which player ----

    private readonly Slots _slots = new();
    /// <summary>The party's order as it was told last. Null when the server knows none.</summary>
    private List<PartySeat>? _order;
    private volatile int[] _mine = [0, 1, 2, 3, 4];
    private int Most => Math.Min(5, _game.Console.Players);

    /// <summary>The party's order decides. On a console for one, whoever runs the game plays, and may let others play with them.</summary>
    public bool Ordered { get { lock (_gate) return _order is not null && Most > 1; } }
    /// <summary>Which player of the game a controller here is, by its own number, or -1 while it only watches.</summary>
    public int Mine(int player) => _mine is var m && player >= 0 && player < m.Length ? m[player] : -1;
    /// <summary>The number of a controller here among those of this PC, or -1.</summary>
    public int SlotOf(int player) { lock (_gate) return _slots.Of(player); }
    /// <summary>Which player the keyboard and the remote here are.</summary>
    public int Keys { get; private set; }

    /// <summary>The place in the party's order, from 0, or -1.</summary>
    public int PlaceOf(string person, int index) { lock (_gate) return At(person, index) ?? -1; }
    private int? At(string person, int index) => index < 0 ? null : _order?.Find(s => s.Person == person && s.Index == index)?.Player;

    /// <summary>Everybody who is in the game with a controller, in the party's order.</summary>
    public List<(string Person, int Index, FarPad? Pad)> Row
    {
        get
        {
            var here = _taken().ToList();
            lock (_gate)
            {
                var me = _server.Me?.Id ?? "";
                return [.. Enumerable.Range(0, Math.Max(1, _slots.Count)).Where(i => i == 0 || here.Contains(_slots.At(i))).Select(i => (me, i, (FarPad?)null))
                    .Concat(_pads.Where(p => p.Here).Select(p => (p.Person, p.Place, (FarPad?)p))).OrderBy(r => At(r.Item1, r.Item2) is >= 0 and var n ? n : 99)];
            }
        }
    }

    /// <summary>Gives somebody the next place or the one before, for this game and all others of the party.</summary>
    public void Move(string person, int index, int way)
    {
        int at;
        List<PartySeat> now;
        lock (_gate)
        {
            if (_order is null || At(person, index) is not { } from) return;
            at = Places.Next(_order, from, way);
            now = Places.Moved(_order, person, index, at);
        }
        Ask(new(PartyDo.Seat, PartySeat.Id(person, index), At: at));
        Settle(now); // At once, and the server will say the same.
    }

    /// <summary>Works out who is which player, when the party's order or the controllers changed.</summary>
    public void Settle() => Settle(null);
    private void Settle(List<PartySeat>? wished)
    {
        if (_end) return;
        var here = _taken().Where(p => p is >= 0 and < 5).ToHashSet();
        var (party, me, changed) = (_server.Party, _server.Me?.Id ?? "", false);
        List<PartyAsk> asks = [];
        lock (_gate)
        {
            _slots.See(here);
            if (wished is not null) _order = wished;
            else if (party is not null) _order = party.Players; // While the server is away, all stay who they were.
            if (_order is not null)
            {
                // Somebody may play from two PCs, or from a second one beside this.
                var used = Enumerable.Range(0, Math.Max(1, _slots.Count)).Select(i => (me, i)).ToHashSet();
                foreach (var p in _pads)
                {
                    p.Place = _guests.Values.Any(g => g.Who == p.Who) ? Enumerable.Range(p.Index, Places.MostAtOne).FirstOrDefault(i => i < Places.MostAtOne && !used.Contains((p.Person, i)), -1) : -1;
                    if (p.Place >= 0) used.Add((p.Person, p.Place));
                }
            }
            var mine = new int[5];
            for (var i = 0; i < 5; i++) mine[i] = _order is null ? i : Most <= 1 ? (_slots.Of(i) == 0 ? 0 : -1) : Places.Player(At(me, _slots.Of(i)), Most);
            var keys = _order is null || Most <= 1 ? 0 : Places.Player(At(me, 0), Most);
            changed |= !mine.AsSpan().SequenceEqual(_mine) || keys != Keys;
            (_mine, Keys) = (mine, keys);
            if (_order is not null && Most > 1)
                foreach (var p in _pads)
                {
                    var player = Places.Player(At(p.Person, p.Place), Most);
                    if (player == p.Player) continue;
                    (p.Player, p.Held, changed) = (player, default, true);
                }
            if (party is not null && party.Host != _leader)
            {
                (_leader, changed) = (party.Host, true);
                _told.Clear(); // A server before 0.1.209 only listens to the party's host, so it may have missed some.
            }
            if (_order is not null && party is not null) asks = Report(me, here);
        }
        foreach (var a in asks) Ask(a);
        if (!changed) return;
        Tell();
        Changed?.Invoke();
    }

    private readonly Dictionary<(string, int), bool> _told = [];
    /// <summary>What the server has to know of the controllers other than everybody's first one.</summary>
    private List<PartyAsk> Report(string me, HashSet<int> here)
    {
        var now = Enumerable.Range(1, Math.Max(0, _slots.Count - 1)).ToDictionary(i => (me, i), i => here.Contains(_slots.At(i)));
        foreach (var p in _pads) if (p.Place > 0) now[(p.Person, p.Place)] = p.Here;
        // Those it knows from an earlier game that are not here now.
        var people = _guests.Values.Where(g => g.Who is not null).Select(g => g.Person).Append(me).ToHashSet();
        foreach (var s in _order!) if (s.Index > 0 && people.Contains(s.Person)) now.TryAdd((s.Person, s.Index), false);
        var all = new List<PartyAsk>();
        foreach (var (key, on) in now.OrderBy(n => n.Key.Item2))
        {
            if (_told.TryGetValue(key, out var was) && was == on) continue;
            _told[key] = on;
            all.Add(new(PartyDo.Pad, PartySeat.Id(key.Item1, key.Item2), On: on));
        }
        return all;
    }

    private Task _asks = Task.CompletedTask;
    /// <summary>One after the other, for the order counts.</summary>
    private void Ask(PartyAsk ask)
    {
        lock (_gate) _asks = Next(_asks);
        async Task Next(Task before)
        {
            await before.ConfigureAwait(false);
            try { await _server.Ask<ServerState>(HttpMethod.Post, "v1/party", ask).ConfigureAwait(false); }
            catch (Exception e) when (Shared.IsTrouble(e)) { _log($"the order of the players: {e.Message}"); }
        }
    }

    // ---- On the game's thread ----

    /// <summary>Somebody needs the picture and the sound.</summary>
    private bool Watched => _guests.Values.Any(g => g.Who is not null && !g.Net);

    public void Heard(ReadOnlySpan<short> sound, int rate) { lock (_gate) if (!Watched) return; _caster.Heard(sound, rate); }
    public void Seen(byte[] picture, int w, int h, float aspect, double fps) { lock (_gate) if (!Watched) return; _caster.Seen(picture, w, h, aspect, fps); }
    private void Whole() { if (Over?.AskWhole() != true) _caster?.Whole(); }

    private readonly List<(byte Guest, int Lead)> _leads = [];
    /// <summary>How many pictures ahead the buttons of those who run the game too came.</summary>
    public IReadOnlyCollection<(byte Guest, int Lead)> Leads => _leads;

    /// <summary>What somebody who runs the game too holds in a picture. A short press that came too late still counts, in this one.</summary>
    private static Held[] At(Guest g, int frame)
    {
        Held[]? now = null;
        while (g.Later.TryPeek(out var l) && l.Frame <= frame)
        {
            g.Later.Dequeue();
            now = now is null ? l.Held : [.. l.Held.Select((h, i) => i < now.Length ? h with { Buttons = h.Buttons | now[i].Buttons } : h)];
            g.Last = l.Held;
        }
        return now ?? g.Last;
    }

    /// <summary>Adds what the others hold to what is held here.</summary>
    /// <param name="frame">The number of the picture, while others run the game too.</param>
    public void Read(Span<int> held, (float X, float Y, float OtherX, float OtherY)[] sticks, int? frame = null, (float L, float R)[]? triggers = null)
    {
        var now = Environment.TickCount64;
        lock (_gate)
        {
            _leads.Clear();
            if (frame is { } f)
                foreach (var g in _guests.Values.Where(g => g.Net))
                {
                    var all = At(g, f);
                    _leads.Add((g.Number, g.Newest == 0 ? -127 : g.Newest - f));
                    foreach (var p in _pads) if (p.Who == g.Who) p.Held = p.Index < all.Length ? all[p.Index] : default;
                }
            foreach (var g in _guests.Values) g.Taken = g.Stamp;
            foreach (var p in _pads)
            {
                if (!p.Here || p.Player < 0 || p.Player >= held.Length) continue;
                if (_runs is { } r && _guests.TryGetValue(r, out var runs) && runs.Who == p.Who) continue; // Their game has them already.
                if (!_guests.Values.Any(g => g.Who == p.Who && now - g.Heard < Silence)) continue;
                held[p.Player] |= p.Held.Buttons;
                if (triggers is not null) triggers[p.Player] = (Math.Max(triggers[p.Player].L, p.Held.L), Math.Max(triggers[p.Player].R, p.Held.R));
                if (!_sticks) continue;
                var (mine, far) = (sticks[p.Player], p.Held);
                sticks[p.Player] = (Netplay.More(mine.X, far.X), Netplay.More(mine.Y, far.Y), Netplay.More(mine.OtherX, far.OtherX), Netplay.More(mine.OtherY, far.OtherY));
            }
        }
    }

    private byte[] _shown = [];
    private readonly Lock _show = new();
    /// <summary>Tells the others what each player holds, when that is something else than before.</summary>
    public void Show(ReadOnlySpan<Held> players)
    {
        var m = Msg.Holding(players);
        lock (_show) { if (m.AsSpan().SequenceEqual(_shown)) return; _shown = m; }
        _wire.Send(m);
    }

    public void Shake(int player, float strong, float weak) => _wire.Send([Msg.Shake, (byte)player, (byte)(strong * 255), (byte)(weak * 255)]);

    // ---- What comes from the others ----

    private void Take(byte[] m)
    {
        if (m.Length < 2) return;
        if (m[0] == Msg.Server) { FromServer(m); return; }
        if (m[1] == Far.Over.Kind) { Over?.Take(m[0], m[1..]); return; }
        var changed = false;
        lock (_gate)
        {
            if (!_guests.TryGetValue(m[0], out var guest)) return;
            var said = m.AsSpan(1);
            if (said[0] == Msg.Asking) { if (_lead is not null || _takes is not null) _lends?.Want(guest.Number, said); }
            else if (said[0] == Msg.Asks) { if (guest.Net) _lead?.Ask(guest.Number); }
            else if (said[0] == Msg.Plays && guest.Net && Msg.TryPads(said, out var frame, out _, out var plays))
            {
                if (guest.Later.Count > 600) guest.Later.Clear();
                guest.Later.Enqueue(((int)frame, plays));
                (guest.Newest, guest.Heard) = ((int)frame, Environment.TickCount64);
            }
            else if (said[0] == Msg.Buttons && !guest.Net && Msg.TryPads(said, out var stamp, out var delay, out var pads))
            {
                if (guest.Stamp != stamp) { (guest.Stamp, guest.Delay) = (stamp, delay); _caster.Late(guest.Number, delay); }
                guest.Heard = Environment.TickCount64;
                foreach (var p in _pads) if (p.Here && p.Who == guest.Who) p.Held = p.Index < pads.Length ? pads[p.Index] : default;
            }
            else if (said[0] == Msg.Joins && Msg.Read<Hello>(said) is { Who.Length: > 0 and <= 40, Pads: { Count: <= Msg.MostPads } titles } hello)
            {
                // Nobody can take the place of somebody else.
                if (_guests.Values.Any(g => g != guest && g.Who == hello.Who) || _pads.Any(p => p.Who == hello.Who && p.Person != guest.Person)) return;
                guest.Who = hello.Who;
                // Whoever goes back to the stream needs a picture that stands on its own.
                if (guest.Net && !hello.Net) _caster.Whole();
                (guest.Net, guest.Why) = (hello.Net && _lead is not null, ServerText.Clean(hello.Why, 120));
                for (var i = 0; i < Math.Max(titles.Count, _pads.Count(p => p.Who == hello.Who)); i++)
                {
                    var pad = _pads.Find(p => p.Who == hello.Who && p.Index == i);
                    if (i >= titles.Count) { if (pad is not null) (pad.Here, pad.Held) = (false, default); continue; }
                    // A controller that is asleep is only named, so that the others keep their numbers.
                    if (titles[i].Length == 0) { if (pad is not null) (pad.Here, pad.Held) = (false, default); continue; }
                    var first = pad is null;
                    if (pad is null) _pads.Add(pad = new(hello.Who, i) { Person = guest.Person });
                    (pad.Title, pad.Here) = (ServerText.Clean(titles[i], 60) ?? "Controller", true);
                    if (first && _order is null) pad.Player = Free();
                }
                changed = true;
            }
        }
        if (!changed) return;
        Settle();
        Tell();
        Changed?.Invoke();
    }

    /// <summary>With an older server: the next player nobody is, or -1. The first is whoever runs the game.</summary>
    private int Free()
    {
        var taken = _taken().Concat(_pads.Where(p => p.Here).Select(p => p.Player)).ToHashSet();
        for (var i = 1; i < Math.Min(5, _game.Console.Players); i++) if (!taken.Contains(i)) return i;
        return -1;
    }

    private void FromServer(byte[] m)
    {
        if (m[1] == Msg.WantsWhole) { Whole(); return; }
        if (m.Length < 3) return;
        lock (_gate)
        {
            if (m[1] == Msg.Came) _guests[m[2]] = new(m[2], Encoding.UTF8.GetString(m, 3, m.Length - 3));
            else if (m[1] == Msg.Left && _guests.Remove(m[2], out var gone))
            {
                foreach (var p in _pads.Where(p => p.Who == gone.Who)) (p.Here, p.Held) = (false, default);
                _caster.Gone(gone.Number);
            }
        }
        if (m[1] == Msg.Left) Over?.Left(m[2]);
        Settle();
        Tell();
        Changed?.Invoke();
    }

    /// <summary>The connection broke, so nobody presses anything.</summary>
    private void Alone()
    {
        lock (_gate) { _guests.Clear(); foreach (var p in _pads) (p.Here, p.Held) = (false, default); }
        Over?.Left(null);
        Changed?.Invoke();
    }

    /// <summary>Everybody in the game once for each player they are, whoever runs it included, and those who only look on at the end.</summary>
    public List<Side> Sides { get { lock (_gate) return All(); } }
    private List<Side> All()
    {
        var here = _taken().Where(p => p >= 0).Select(Mine).DefaultIfEmpty(Keys).Distinct();
        var me = _server.Me;
        var all = (me is null ? [] : here.Select(p => new Side(me.Id, me.Name, p))).Concat(_pads.Where(p => p.Here).Select(p => new Side(p.Person, _name(p.Person), p.Player))).Distinct().ToList();
        return [.. all.Where(s => s.Player >= 0 || !all.Exists(o => o.Person == s.Person && o.Player >= 0)).OrderBy(s => s.Player < 0 ? 99 : s.Player)];
    }

    /// <summary>Tells the others who plays.</summary>
    public void Tell()
    {
        Info info;
        lock (_gate)
            info = new(_game.Title, _game.Console.Id, _sticks, _paused || _pausedThere, [.. _pads.Where(p => p.Here).Select(p => new Seat(p.Who, p.Index, _name(p.Person), p.Title, p.Player))],
                _guests.Values.Where(g => g.Who is not null).ToDictionary(g => g.Who!, g => g.Number), All(), _lead?.Game, _lead is null && _takes is null ? null : _lends?.Files, _takes, _runs is { } r ? _guests.GetValueOrDefault(r)?.Who : null, _pass, !_paused && _pausedThere && _runs is { } at ? _guests.GetValueOrDefault(at)?.Person : null, At());
        _wire.Send(Msg.Say(Msg.About, info));
    }

    public void Dispose()
    {
        _end = true;
        _server.Changed -= Settle;
        Over?.Dispose();
        _lends?.Dispose();
        _wire.Dispose();
        _caster.Dispose();
    }
}
