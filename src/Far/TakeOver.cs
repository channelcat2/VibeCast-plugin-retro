using System.Diagnostics;
using VibeCast.Core;

namespace VibeCast.Retro.Far;

/// <summary>
/// What two PCs say to each other when one goes on with the game of the other. The party's host stays in the middle: everybody's buttons go
/// there, and the picture comes from there. Only the game itself moves. The host's own emulator waits meanwhile with the place that it gave away,
/// so whatever happens on the way, the game goes on there.
///
/// From a guest it is a message of its own. To one guest it is a piece of a file that can't exist, as with <see cref="Way"/>. Each try has a number,
/// so that nothing of an earlier one counts.
/// </summary>
internal static class Over
{
    public const byte Kind = 26;
    /// <summary>What the host's buttons are answered by in the pictures of somebody else.</summary>
    public const byte Host = 254;
    /// <summary>From a guest: it is ready and would like to; it runs the game now; a message for everybody; it paused, or not, once a second; the last moment has this number; it can't; it would like to give it back; it was asked to take over and can't, and why.</summary>
    public const byte Wish = 1, Runs = 2, Stream = 3, Rests = 4, Gone = 5, Fails = 6, Returns = 7, Declines = 8;
    /// <summary>From the host: it begins; not now, and why; go on from the moment with this number; give it back; it is over; what the others hold; a picture that stands on its own; please take over; a moment is wanted now; it is the party's host now, but the game stays, and why.</summary>
    public const byte Comes = 11, No = 12, Go = 13, Back = 14, Stop = 15, Holds = 16, Whole = 17, Please = 18, Now = 19, Stays = 21;
    /// <summary>A piece of a moment, either way.</summary>
    public const byte Carry = 20;

    public static byte[] ToHost(byte what, byte turn, params ReadOnlySpan<byte> more) => [Kind, what, turn, .. more];
    public static byte[] ToGuest(byte number, byte what, byte turn, params ReadOnlySpan<byte> more) { var bit = 1 << number; return [Msg.Lends, (byte)bit, (byte)(bit >> 8), 254, 255, what, turn, .. more]; }
    public static bool IsToGuest(byte[] m) => m.Length >= 7 && m[0] == Msg.Lends && m[3] == 254 && m[4] == 255;

    /// <summary>Consoles whose games can move while they run. What an emulator in a program of its own keeps is not all in one place.</summary>
    public static bool Knows(GameSystem console) => Netplay.Knows(console);
}

/// <summary>What the others hold, for the PC that runs the game, with which buttons that were and how the pictures arrive.</summary>
internal sealed record Holding(List<(byte Number, uint Stamp)> Stamps, uint Seen, bool Paused, int Delay, Held[] Held)
{
    public byte[] Pack() => [(byte)Stamps.Count, .. Stamps.SelectMany(s => (byte[])[s.Number, .. BitConverter.GetBytes(s.Stamp)]), .. BitConverter.GetBytes(Seen), (byte)(Paused ? 1 : 0), .. Msg.Pads(0, Delay, Held)];
    public static Holding? Read(ReadOnlySpan<byte> m)
    {
        if (m.Length < 1 || m.Length < 6 + m[0] * 5) return null;
        var stamps = new List<(byte, uint)>();
        for (var i = 0; i < m[0]; i++) stamps.Add((m[1 + i * 5], BitConverter.ToUInt32(m[(2 + i * 5)..])));
        var rest = m[(1 + m[0] * 5)..];
        return Msg.TryPads(rest[5..], out _, out var delay, out var held) ? new(stamps, BitConverter.ToUInt32(rest), rest[4] != 0, delay, held) : null;
    }
}

internal enum Stand
{
    /// <summary>The game runs at the party's host.</summary>
    Here,
    /// <summary>It still does, while the first moment is on its way.</summary>
    Giving,
    /// <summary>It stands still, and what changed since is on its way.</summary>
    Handing,
    /// <summary>Somebody else runs it.</summary>
    Away,
    /// <summary>They were asked to give it back.</summary>
    Returning,
}

/// <summary>The side of the party's host: gives the game to somebody, and takes it back. Works on any thread.</summary>
internal sealed class HostSide : IDisposable
{
    private readonly Sharing _sharing;
    private readonly GameSystem _console;
    private readonly Func<Runner?> _runner;
    private readonly Action<string> _log;
    private readonly Lock _gate = new();
    private readonly Dictionary<byte, Carrier> _carriers = [];
    private readonly Distant _distant;
    private readonly Timer _guard;
    private Stand _stand;
    private byte _number, _turn;
    private byte? _next;
    private int _final = -1;
    private (int Number, byte[] All)? _latest;
    private long _heard, _since;
    private uint _seen;
    private TaskCompletionSource? _wanted;
    private bool _ended;

    /// <summary>The game is somewhere else now, or on its way. On any thread, as are the others.</summary>
    public event Action? Changed;
    /// <summary>It is back because the other side was lost, in a sentence of its own.</summary>
    public event Action<string>? Lost;
    /// <summary>Somebody was asked to take over and can't, and why, in the middle of a sentence as it is said there.</summary>
    public event Action<string, string>? Declined;
    /// <summary>About every ten seconds where the game stands, while somebody else runs it.</summary>
    public event Action<byte[]>? Moments;
    /// <summary>For tests: how long the other side may be silent, in milliseconds.</summary>
    internal int Patience { get; init; } = 5000;

    public HostSide(Sharing sharing, GameSystem console, Func<Runner?> runner, Action<string> log)
    {
        (_sharing, _console, _runner, _log) = (sharing, console, runner, log);
        _distant = new(() => Over.Host, Whole, log);
        sharing.Over = this;
        _guard = new(_ => Guard(), null, 250, 250);
    }

    public Stand Stand { get { lock (_gate) return _stand; } }
    /// <summary>Who runs it, or is about to.</summary>
    public string? Person { get { lock (_gate) return _stand == Stand.Here ? null : _sharing.WhoIs(_number)?.Person; } }
    /// <summary>The same as a number.</summary>
    public byte? Number { get { lock (_gate) return _stand == Stand.Here ? null : _number; } }
    /// <summary>How much of the first moment is there, from 0 to 1.</summary>
    public double There { get { lock (_gate) return _stand == Stand.Giving && _carriers.TryGetValue(_number, out var c) ? c.There : 1; } }
    /// <summary>From a button here to the picture that answers it, while somebody else runs the game.</summary>
    public int Delay => _distant.Delay;
    /// <summary>For the log: what the last hand-over took. The game stood still for the first, in milliseconds.</summary>
    public (double Still, long Bytes) Took { get; private set; }

    // ---- What the page asks for ----

    /// <summary>Asks somebody to take over.</summary>
    public void Offer(byte number) => _sharing.ToOne(number, Over.Please, 0);

    /// <summary>Takes the game back.</summary>
    public void Back()
    {
        lock (_gate)
        {
            if (_stand == Stand.Giving) { Cancel(null); return; }
            if (_stand != Stand.Away) return;
            (_stand, _since, _heard, _final) = (Stand.Returning, Stopwatch.GetTimestamp(), Environment.TickCount64, -1);
        }
        _ = Return(_turn);
    }

    /// <summary>First everybody sees that it goes, while it still runs there.</summary>
    private async Task Return(byte turn)
    {
        _sharing.Goes(null, true);
        Changed?.Invoke();
        await Task.Delay(TimeSpan.FromSeconds(Passing.Away)).ConfigureAwait(false);
        lock (_gate) { if (_stand != Stand.Returning || _turn != turn) return; _since = Stopwatch.GetTimestamp(); }
        _sharing.ToOne(_number, Over.Back, turn);
    }

    /// <summary>Has where the game stands now brought into the emulator here, which goes on waiting. For a save.</summary>
    public async Task Fresh(int ms)
    {
        TaskCompletionSource wanted;
        lock (_gate)
        {
            if (_stand is not (Stand.Away or Stand.Returning)) return;
            wanted = _wanted ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
            _sharing.ToOne(_number, Over.Now, _turn);
        }
        await Task.WhenAny(wanted.Task, Task.Delay(ms)).ConfigureAwait(false);
        byte[]? all;
        lock (_gate) all = _stand is Stand.Away or Stand.Returning ? _latest?.All : null;
        if (all is not null && _runner() is { } r) await r.Place(all).ConfigureAwait(false);
    }

    /// <summary>What everybody but the one who runs the game holds. On the game's thread, again and again.</summary>
    private void Relay(Held[] held)
    {
        var paused = _sharing.Paused;
        if (paused) held = new Held[Msg.MostPads];
        var now = Environment.TickCount64;
        lock (_gate)
        {
            if (_stand is not (Stand.Away or Stand.Handing or Stand.Returning)) return;
            var stamp = Distant.Now;
            if (paused == _saidPaused && held.AsSpan().SequenceEqual(_said) && now - _saidAt < 40) return;
            (_said, _saidAt, _saidPaused) = ([.. held], now, paused);
            _sharing.ToOne(_number, Over.Holds, _turn, new Holding([(Over.Host, stamp), .. _sharing.Stamps(_number)], _seen, paused, _distant.Delay, held).Pack());
        }
    }
    private Held[] _said = [];
    private long _saidAt;
    private bool _saidPaused;

    /// <summary>Somebody can see nothing without a picture that stands on its own.</summary>
    public bool AskWhole() { lock (_gate) { if (_stand is Stand.Here or Stand.Giving) return false; _sharing.ToOne(_number, Over.Whole, _turn); return true; } }
    private void Whole() => AskWhole();

    // ---- What comes over the line ----

    public void Take(byte number, byte[] m)
    {
        if (m.Length < 3) return;
        var (what, turn, more) = (m[1], m[2], m.AsMemory(3));
        if (what == Over.Declines) { if (_sharing.WhoIs(number) is { } who) Declined?.Invoke(who.Person, ServerText.Clean(System.Text.Encoding.UTF8.GetString(more.Span), 120) ?? "something went wrong"); return; }
        if (what == Over.Wish) { Wish(number, Msg.Read<NetGame>([0, .. more.Span])); return; }
        Carrier? carrier = null;
        lock (_gate)
        {
            if (_ended || _stand == Stand.Here || number != _number || turn != _turn) return;
            _heard = Environment.TickCount64;
            _carriers.TryGetValue(number, out carrier);
        }
        switch (what)
        {
            case Over.Carry: carrier?.Take(more.Span); break;
            case Over.Stream when more.Length > 0:
                var inner = more.ToArray();
                if (inner[0] is not (Msg.Whole or Msg.Part or Msg.Sound or Msg.Shake or Msg.Holds)) return;
                if (inner[0] is Msg.Whole or Msg.Part) lock (_gate) _seen++;
                _sharing.Forward(inner, number);
                if (inner[0] == Msg.Shake) _sharing.Shaken?.Invoke(inner); else _distant.Put(inner);
                break;
            case Over.Runs:
                lock (_gate)
                {
                    if (_stand != Stand.Handing) return;
                    _stand = Stand.Away;
                    Took = (Stopwatch.GetElapsedTime(_since).TotalMilliseconds, carrier?.Bytes ?? 0);
                }
                _log($"take over: {_sharing.WhoIs(number)?.Person} runs the game now, which stood still for {Took.Still:0} ms");
                _sharing.Runs(number);
                Changed?.Invoke();
                break;
            case Over.Rests when more.Length > 0: _sharing.PausedThere = more.Span[0] != 0; break;
            case Over.Gone when more.Length == 4:
                byte[]? all = null;
                lock (_gate) { _final = BitConverter.ToInt32(more.Span); if (_latest is { } l && l.Number == _final) all = l.All; }
                if (all is not null) _ = Arrive(all);
                break;
            case Over.Returns: Back(); break;
            case Over.Fails: Cancel(System.Text.Encoding.UTF8.GetString(more.Span)); break;
        }
    }

    private void Wish(byte number, NetGame? net)
    {
        string? why = null;
        lock (_gate)
        {
            if (_ended) return;
            if (_sharing.Takes is not { } takes) why = "the host doesn't allow it";
            else if (net != takes) why = "the game or its emulator is different on this PC";
            else if (_stand != Stand.Here && number == _number) return;
            else if (_stand == Stand.Away) _next = number;
            else if (_stand != Stand.Here) why = "someone else is taking over right now";
            else { (_stand, _number, _latest, _final, _next, _seen) = (Stand.Giving, number, null, -1, null, 0); unchecked { _turn++; } _heard = Environment.TickCount64; }
        }
        if (why is not null) { _sharing.ToOne(number, Over.No, 0, System.Text.Encoding.UTF8.GetBytes(why)); return; }
        if (_next is not null) { Back(); return; }
        _sharing.Goes(number, false);
        Changed?.Invoke();
        _ = Give(number, _turn);
    }

    /// <summary>First all of it while the game goes on, then what changed since, and only for that it stands still.</summary>
    private async Task Give(byte number, byte turn)
    {
        try
        {
            Carrier carrier;
            lock (_gate) if (!_carriers.TryGetValue(number, out carrier!)) _carriers[number] = carrier = new(true, m => _sharing.ToOne(number, Over.Carry, _turn, m), (n, all) => Came(number, n, all));
            _sharing.ToOne(number, Over.Comes, turn);
            bool Still() { lock (_gate) return _stand == Stand.Giving && _turn == turn; }
            var began = Stopwatch.GetTimestamp();
            for (var round = 0; round < 5; round++)
            {
                byte[]? all = null;
                for (var i = 0; i < 100 && all is null && Still(); i++) if (_runner() is not { } r || (all = await r.Take().ConfigureAwait(false)) is null) await Task.Delay(100).ConfigureAwait(false);
                if (!Still()) return;
                if (all is null) { Cancel("The game can't be handed over right now."); return; }
                var sent = Stopwatch.GetTimestamp();
                var (_, there) = carrier.Send(all);
                var (part, moved) = (0.0, Environment.TickCount64);
                while (await Task.WhenAny(there, Task.Delay(100)).ConfigureAwait(false) != there)
                {
                    if (!Still()) return;
                    if (carrier.There > part) (part, moved) = (carrier.There, Environment.TickCount64);
                    else if (Environment.TickCount64 - moved > 2 * Patience) { Cancel("The connection is too slow."); return; }
                    Changed?.Invoke();
                }
                // What changed meanwhile takes less each time, until it is quick enough.
                if (Stopwatch.GetElapsedTime(sent).TotalMilliseconds < 400) break;
            }
            Runner? from;
            if (!Still()) return;
            _sharing.Goes(number, true);
            await Task.Delay(TimeSpan.FromSeconds(Passing.Away)).ConfigureAwait(false);
            lock (_gate)
            {
                if (_stand != Stand.Giving || _turn != turn || (from = _runner()) is null) return;
                (_stand, _since, _heard) = (Stand.Handing, Stopwatch.GetTimestamp(), Environment.TickCount64);
                _distant.Clear();
            }
            Changed?.Invoke();
            from.Relays = Relay;
            var last = await from.Take(_distant).ConfigureAwait(false);
            if (last is null) { Cancel("The game can't be handed over right now."); return; }
            var (final, _) = carrier.Send(last, true);
            _sharing.ToOne(number, Over.Go, turn, BitConverter.GetBytes(final));
            _log($"take over: {last.Length / 1024} KB, {carrier.Bytes / 1024} KB sent, {Stopwatch.GetElapsedTime(began).TotalMilliseconds:0} ms while the game went on");
        }
        catch (Exception e) { _log($"take over: {e}"); Cancel("Something went wrong."); }
    }

    private void Came(byte number, int n, byte[] all)
    {
        bool final;
        lock (_gate)
        {
            if (number != _number || _stand is not (Stand.Away or Stand.Returning)) return;
            _latest = (n, all);
            final = n == _final;
            _wanted?.TrySetResult();
            _wanted = null;
        }
        if (final) _ = Arrive(all); else Moments?.Invoke(all);
    }

    private async Task Arrive(byte[] all)
    {
        double took;
        lock (_gate)
        {
            if (_stand is not (Stand.Away or Stand.Returning)) return;
            took = _stand == Stand.Returning ? Stopwatch.GetElapsedTime(_since).TotalMilliseconds : 0;
            (_stand, _final) = (Stand.Returning, -1);
        }
        if (_runner() is { } r && !await r.Enter(all).ConfigureAwait(false)) { _log("take over: the game that came back can't go on, so it goes on from before"); await r.GoOn().ConfigureAwait(false); }
        Took = (took, 0);
        _log($"take over: the game is back after {took:0} ms");
        Home();
    }

    /// <summary>The game runs here again.</summary>
    private void Home()
    {
        byte? next;
        lock (_gate) { _stand = Stand.Here; (next, _next) = (_next, null); unchecked { _turn++; } _wanted?.TrySetResult(); _wanted = null; }
        _sharing.PausedThere = false;
        _sharing.Runs(null);
        Changed?.Invoke();
        if (next is { } n) Wish(n, _sharing.Takes);
    }

    /// <summary>The other side is lost, or can't: the game goes on here, from the last place that is known.</summary>
    private void Cancel(string? why)
    {
        Stand was;
        byte[]? all;
        lock (_gate)
        {
            if (_stand == Stand.Here || _ended) return;
            (was, all) = (_stand, _latest?.All);
            _sharing.ToOne(_number, Over.Stop, _turn);
            if (_carriers.TryGetValue(_number, out var c)) c.Stop();
            (_stand, _next, _final) = (Stand.Here, null, -1);
            unchecked { _turn++; }
        }
        if (why is not null) _log($"take over: given up while {was}: {why}");
        if (was != Stand.Giving && _runner() is { } r) _ = Go();
        Home();
        if (why is not null) Lost?.Invoke(why);
        async Task Go() { if (all is null || !await r.Enter(all).ConfigureAwait(false)) await r.GoOn().ConfigureAwait(false); }
    }

    /// <summary>Somebody left. Null for everybody, when the line broke.</summary>
    public void Left(byte? number)
    {
        lock (_gate)
        {
            if (number is { } n) _carriers.Remove(n); else _carriers.Clear();
            if (_next == number) _next = null;
            if (_stand == Stand.Here || number is not null && number != _number) return;
        }
        Cancel("The connection was lost.");
    }

    private void Guard()
    {
        lock (_gate)
        {
            if (_stand is Stand.Here or Stand.Giving || Environment.TickCount64 - _heard < Patience) return;
        }
        Cancel("The connection was lost.");
    }

    public void Dispose()
    {
        lock (_gate) { if (_ended) return; if (_stand != Stand.Here) _sharing.ToOne(_number, Over.Stop, _turn); (_ended, _stand) = (true, Stand.Here); _wanted?.TrySetResult(); }
        _guard.Dispose();
    }
}

/// <summary>The side of somebody who joined and takes the game over: it runs here then, and this is the party as the game sees it.</summary>
internal sealed class GuestSide : IShares, IDisposable
{
    private readonly Joining _far;
    private readonly Action<string> _log;
    private readonly Lock _gate = new();
    private readonly Caster _caster;
    private readonly Timer _beat;
    private Carrier _carrier;
    private byte _turn;
    private bool _runs, _stepped, _asked, _ended;
    private int _go = -1, _beats;
    private (int Number, byte[] All)? _came;
    private Holding? _others;
    private long _heard;
    private uint _sent;
    private byte[] _shown = [];

    /// <summary>The game that waits here, once it can go on from anywhere.</summary>
    public Runner? Runner { get; set; }
    /// <summary>The screen goes from the stream to the game. Waits until it has it.</summary>
    public Func<Runner, Task>? Step { get; init; }
    /// <summary>It runs here now, or not any more, or is on its way. On any thread, as are the others.</summary>
    public event Action? Changed;
    /// <summary>It didn't work, and why, in the middle of a sentence.</summary>
    public event Action<string>? Refused;
    /// <summary>The host asks whether one would.</summary>
    public event Action? Offered;
    /// <summary>One is the party's host now, but the game stays where it is, and why, in the middle of a sentence.</summary>
    public event Action<string>? Stays;
    /// <summary>Tells the host that one was asked and can't.</summary>
    public void Decline(string why) => _far.Send(Over.ToHost(Over.Declines, 0, System.Text.Encoding.UTF8.GetBytes(why)));

    public GuestSide(Joining far, Action<string> log)
    {
        (_far, _log) = (far, log);
        _carrier = Fresh();
        _caster = new(() => _runs, () => far.Waiting + (int)Math.Max(0, _sent - (_others?.Seen ?? 0) - 24 - (_others?.Delay ?? 0) / 16), () => _others?.Stamps ?? [], m => { if (m[0] is Msg.Whole or Msg.Part) _sent++; Stream(m); }, log);
        far.Over = this;
        _beat = new(_ => Beat(), null, 1000, 1000);
    }

    private Carrier Fresh() => new(false, m => _far.Send(Over.ToHost(Over.Carry, _turn, m)), Came);

    /// <summary>The game runs here.</summary>
    public bool Runs => _runs;
    /// <summary>It is on its way.</summary>
    public bool Coming { get { lock (_gate) return _asked; } }
    /// <summary>How much of it is here, from 0 to 1.</summary>
    public double Here => _carrier.Here;
    /// <summary>The host paused the game.</summary>
    public bool Paused => _runs && _others?.Paused == true;
    /// <summary>One's own menu is open.</summary>
    public bool Rests { get => _rests; set { if (_rests == value) return; _rests = value; if (_runs) _far.Send(Over.ToHost(Over.Rests, _turn, (byte)(value ? 1 : 0))); Rest(); } }
    private volatile bool _rests;
    /// <summary>The game here stands still while anybody has the menu open.</summary>
    private void Rest() { if (Runner is { } r) r.Paused = _runs && (_rests || _others?.Paused == true); }

    public void Ask(NetGame net)
    {
        lock (_gate) { if (_runs || _asked || _ended) return; _asked = true; _since = Environment.TickCount64; }
        _far.Send([.. Over.ToHost(Over.Wish, 0), .. Msg.Say(0, net).AsSpan(1)]);
        Changed?.Invoke();
    }
    private long _since;

    /// <summary>Gives the game back, or stops asking for it.</summary>
    public void Back()
    {
        if (_runs) _far.Send(Over.ToHost(Over.Returns, _turn));
        else { bool asked; lock (_gate) (asked, _asked) = (_asked, false); if (asked) _far.Send(Over.ToHost(Over.Fails, _turn)); Changed?.Invoke(); }
    }

    /// <summary>Before one leaves the game: waits until it is over there, but not for long.</summary>
    public async Task Leave(int ms)
    {
        if (!_runs) { Back(); return; }
        await Return().ConfigureAwait(false);
        for (var i = 0; i < ms / 10 && _carrier.Busy; i++) await Task.Delay(10).ConfigureAwait(false);
    }

    public void Take(byte[] m)
    {
        var (what, turn) = (m[5], m[6]);
        var more = m.AsSpan(7);
        if (what == Over.Please) { Offered?.Invoke(); return; }
        if (what == Over.Stays) { Stays?.Invoke(System.Text.Encoding.UTF8.GetString(more)); return; }
        if (what == Over.No) { lock (_gate) _asked = false; Refused?.Invoke(System.Text.Encoding.UTF8.GetString(more)); Changed?.Invoke(); return; }
        if (what == Over.Comes)
        {
            lock (_gate)
            {
                if (_ended || Runner is null || !_asked) { _far.Send(Over.ToHost(Over.Fails, turn)); return; }
                (_turn, _go, _came, _others, _sent, _since) = (turn, -1, null, null, 0, Environment.TickCount64);
            }
            return;
        }
        if (turn != _turn) return;
        if (what == Over.Carry) { _since = Environment.TickCount64; _carrier.Take(more); if (_asked) Changed?.Invoke(); }
        else if (what == Over.Go && more.Length == 4)
        {
            byte[]? all = null;
            lock (_gate) { _go = BitConverter.ToInt32(more); if (_came is { } c && c.Number == _go) all = c.All; }
            if (all is not null) _ = Begin(all);
        }
        else if (what == Over.Back) _ = Return();
        else if (what == Over.Stop) Stop();
        else if (what == Over.Holds) { if (Holding.Read(more) is { } h) { var paused = Paused; (_others, _heard) = (h, Environment.TickCount64); _caster.Late(Over.Host, h.Delay); if (paused != Paused) { Rest(); Changed?.Invoke(); } } }
        else if (what == Over.Whole) _caster.Whole();
        else if (what == Over.Now) Keep();
    }

    private int _practised = -1;
    private void Came(int number, byte[] all)
    {
        bool now, first;
        lock (_gate) (_came, now, first) = ((number, all), number == _go, _asked && !_stepped && _practised != _turn);
        if (now) _ = Begin(all);
        else if (first && Runner is { } r) { _practised = _turn; _ = r.Practise(all); }
    }

    private async Task Begin(byte[] all)
    {
        Runner? r;
        lock (_gate) { if (_runs || !_asked || (r = Runner) is null) return; _go = -1; }
        var turn = _turn;
        try
        {
            _caster.Clear();
            var began = Stopwatch.GetTimestamp();
            r.Shares = this;
            _far.Ignores = true;
            if (!await r.Enter(all).ConfigureAwait(false) || turn != _turn) { _far.Ignores = false; Fail("the game couldn't be continued on this PC"); return; }
            lock (_gate) (_runs, _asked, _heard) = (true, false, Environment.TickCount64);
            Rest();
            _far.Send(Over.ToHost(Over.Runs, turn));
            if (!_stepped) { _stepped = true; if (Step is { } step) await step(r).ConfigureAwait(false); }
            _log($"take over: the game runs here, {Stopwatch.GetElapsedTime(began).TotalMilliseconds:0} ms after it arrived");
            Changed?.Invoke();
        }
        catch (Exception e) { _log($"take over: {e}"); Fail("something went wrong"); }
    }

    /// <summary>The place where it stands goes back, and from then on the stream is shown.</summary>
    private async Task Return()
    {
        Runner? r;
        lock (_gate) { if (!_runs || (r = Runner) is null) return; _runs = false; }
        _far.Distant.Clear();
        var last = await r.Take(_far.Distant).ConfigureAwait(false);
        _far.Ignores = false;
        Rest();
        if (last is null) { await r.Watch(_far.Distant).ConfigureAwait(false); _far.Send(Over.ToHost(Over.Fails, _turn)); }
        else _far.Send(Over.ToHost(Over.Gone, _turn, BitConverter.GetBytes(_carrier.Send(last, true).Number)));
        Changed?.Invoke();
    }

    /// <summary>The host goes on without this one.</summary>
    private void Stop()
    {
        bool was, asked;
        lock (_gate) { (was, _runs, asked, _asked, _go) = (_runs, false, _asked, false, -1); unchecked { _turn++; } }
        _far.Ignores = false;
        Rest();
        _carrier.Stop();
        if (_stepped && Runner is { } r) { _far.Distant.Clear(); _ = r.Watch(_far.Distant); }
        if (was || asked) Refused?.Invoke("the host continued the game");
        Changed?.Invoke();
    }

    private void Fail(string why)
    {
        _far.Send(Over.ToHost(Over.Fails, _turn, System.Text.Encoding.UTF8.GetBytes("The other PC couldn't continue the game.")));
        lock (_gate) (_runs, _asked) = (false, false);
        _far.Ignores = false;
        Refused?.Invoke(why);
        Changed?.Invoke();
    }

    /// <summary>The emulator here gave up. The host goes on from the last place that it knows.</summary>
    public void Broken() { bool was; lock (_gate) { was = _runs || _asked; Runner = null; _stepped = false; } if (was) Fail("the game stopped on this PC"); }

    /// <summary>The line broke, so the host goes on without this one, and nothing that was sent before counts any more.</summary>
    public void Line(bool there)
    {
        if (there) return;
        _carrier.Stop();
        _carrier = Fresh();
        Stop();
    }

    private void Beat()
    {
        if (_asked && Environment.TickCount64 - _since > 20_000) { lock (_gate) _asked = false; Refused?.Invoke("the host isn't responding"); Changed?.Invoke(); }
        if (!_runs) return;
        _far.Send(Over.ToHost(Over.Rests, _turn, (byte)(_rests ? 1 : 0)));
        if (++_beats % 10 == 0) Keep();
    }

    /// <summary>Tells the host where the game stands, for saving and in case this one is lost.</summary>
    private async void Keep()
    {
        try
        {
            if (!_runs || _carrier.Busy || Runner is not { } r) return;
            if (await r.Take().ConfigureAwait(false) is { } all && _runs) _carrier.Send(all);
        }
        catch (Exception e) { _log($"take over: {e.Message}"); }
    }

    private void Stream(byte[] m) { if (_runs) _far.Send(Over.ToHost(Over.Stream, _turn, m)); }

    // ---- For the game that runs here ----

    public int Mine(int player) => _far.PlayerOf(player);
    public int Keys => _far.KeysOf;
    public List<Side> Sides => _far.Info?.People ?? [];

    public void Read(Span<int> held, (float X, float Y, float OtherX, float OtherY)[] sticks, int? frame = null, (float L, float R)[]? triggers = null)
    {
        if (_others is not { } o || Environment.TickCount64 - _heard > 1500) return;
        for (var i = 0; i < Math.Min(held.Length, o.Held.Length); i++)
        {
            var h = o.Held[i];
            var s = sticks[i];
            held[i] |= h.Buttons;
            if (triggers is not null) triggers[i] = (Math.Max(triggers[i].L, h.L), Math.Max(triggers[i].R, h.R));
            if (_far.Info?.Sticks == true) sticks[i] = (Netplay.More(s.X, h.X), Netplay.More(s.Y, h.Y), Netplay.More(s.OtherX, h.OtherX), Netplay.More(s.OtherY, h.OtherY));
        }
    }

    public void Show(ReadOnlySpan<Held> players)
    {
        var m = Msg.Holding(players);
        if (m.AsSpan().SequenceEqual(_shown)) return;
        Stream(_shown = m);
    }
    public void Heard(ReadOnlySpan<short> sound, int rate) { if (_runs) _caster.Heard(sound, rate); }
    public void Seen(byte[] picture, int w, int h, float aspect, double fps) { if (_runs) _caster.Seen(picture, w, h, aspect, fps); }
    public void Shake(int player, float strong, float weak) => Stream([Msg.Shake, (byte)player, (byte)(strong * 255), (byte)(weak * 255)]);

    public void Dispose()
    {
        lock (_gate) { if (_ended) return; (_ended, _runs) = (true, false); }
        _beat.Dispose();
        _caster.Dispose();
    }
}
