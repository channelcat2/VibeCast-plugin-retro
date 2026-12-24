using System.Security.Cryptography;
using VibeCast.Core;

namespace VibeCast.Retro.Far;

/// <summary>
/// What the two sides say to each other over the server to find a direct way. From the guest it is a message of its own, and to one guest it is a
/// piece of a file that can't exist, because the server passes those on to one alone. Whoever knows nothing of this leaves it out.
/// </summary>
internal static class Way
{
    public const byte Kind = 25;
    /// <summary>The guest has these addresses. The host answers with a key and its own.</summary>
    public const byte Offer = 1, Answer = 2;
    /// <summary>How long the server's way takes.</summary>
    public const byte Echo = 3;
    /// <summary>The direct way is the better one, or it is not.</summary>
    public const byte Go = 4, Stop = 5;
    /// <summary>From here on everything of this side comes directly, or over the server again, beginning with what may have been lost.</summary>
    public const byte Start = 6, Back = 7, Again = 8;

    /// <summary>"always" takes it even when it isn't faster, which is so while everything runs on one PC, and "never" doesn't look for it.</summary>
    internal static string? Wish { get; set; } = Environment.GetEnvironmentVariable("VIBECAST_DIRECT");

    public static byte[] ToHost(byte what, byte turn, params ReadOnlySpan<byte> more) => [Kind, what, turn, .. more];
    public static byte[] ToGuest(byte number, byte what, byte turn, params ReadOnlySpan<byte> more) { var bit = 1 << number; return [Msg.Lends, (byte)bit, (byte)(bit >> 8), 255, 255, what, turn, .. more]; }
    public static bool IsToGuest(byte[] m) => m.Length >= 7 && m[0] == Msg.Lends && m[3] == 255 && m[4] == 255;
    public static byte[] Numbered(uint number, byte[] m) => [.. BitConverter.GetBytes(number), .. m];
    /// <summary>Of a moment only, so it is of no use later.</summary>
    public static bool Passes(byte[] m) => m[0] is Msg.Whole or Msg.Part or Msg.Sound;
}

/// <summary>One try at a direct way, as one side of it sees that. What comes in is put into one order here, whichever way it takes.</summary>
internal sealed class Attempt(byte turn, Action<byte[]> take)
{
    private readonly List<byte[]> _held = [];
    private uint _got;
    public byte Turn { get; } = turn;
    public Link? Link { get; set; }
    /// <summary>What this side sends goes directly.</summary>
    public bool Out { get; set; }
    /// <summary>What the other side sends comes directly.</summary>
    public bool In { get; private set; }

    public void Directly(byte[] m)
    {
        if (!In) { if (!_done) _held.Add(m); return; } // The word that it begins is still on its way.
        _got++;
        take(m);
    }
    private bool _done;
    public void Started()
    {
        if (In || _done) return;
        In = true;
        foreach (var m in _held) { _got++; take(m); }
        _held.Clear();
    }
    public void Backed() => (In, _done) = (false, true);
    public void Again(ReadOnlySpan<byte> m)
    {
        if (m.Length < 5 || !_done || BitConverter.ToUInt32(m) is var n && n <= _got) return;
        _got = n;
        take(m[4..].ToArray());
    }
}

/// <summary>The line of whoever runs a game to all the others: over the server, and directly to those on the same network.</summary>
internal sealed class HostLine : IDisposable
{
    private readonly Lock _gate = new(), _comes = new();
    private readonly Dictionary<byte, Attempt?> _guests = [];
    private readonly Action<byte[]> _take;
    private readonly Action _whole;
    private readonly Action<string> _log;
    private readonly Wire _wire;

    /// <param name="take">A message, with the number of who sent it in front. One after the other, on any thread.</param>
    /// <param name="whole">Somebody needs a picture that stands on its own.</param>
    public HostLine(IServer server, string path, Action<byte[]> take, Action<bool> state, Action whole, Action<string> log)
    {
        (_take, _whole, _log) = (take, () => Task.Run(whole), log); // Not within the lock here, for whoever hears it may want to send something.
        lock (_gate) _wire = new(server, path, Take, on => { if (!on) lock (_gate) { foreach (var g in _guests.Values) g?.Link?.Dispose(); _guests.Clear(); } state(on); }, log);
    }

    public bool Open => _wire.Open;
    public int Pictures => _wire.Pictures;
    public int Slow { get { lock (_gate) return Math.Max(_wire.Slow, _guests.Values.Where(g => g is { Out: true }).Select(g => g!.Link!.Slow).DefaultIfEmpty().Max()); } }
    /// <summary>Somebody is reached directly.</summary>
    public bool Direct(byte number) { lock (_gate) return _guests.GetValueOrDefault(number) is { Out: true }; }

    public void Send(byte[] m) => Send(m, false);
    /// <summary>To all but this one, as far as that can be. Over the server it comes to everybody.</summary>
    public void Send(byte[] m, byte except) => Send(m, false, except);
    /// <summary>Something large, which goes when nothing else waits.</summary>
    public void Slowly(byte[] m) => Send(m, true);
    private void Send(byte[] m, bool slowly, byte? except = null)
    {
        lock (_gate)
        {
            var some = m[0] == Msg.Lends && m.Length > 2 ? m[1] | m[2] << 8 : -1;
            var rest = some;
            if (except is { } own && _guests.Keys.All(n => n == own)) return;
            foreach (var (number, g) in _guests)
            {
                if (number == except) continue;
                if (g is not { Out: true, Link: { } link }) continue;
                if (some != -1 && (some >> number & 1) == 0) continue;
                if (link.Send(m, slowly)) rest &= ~(1 << number);
                else Return(number, g, "it can't keep up");
            }
            if (some != -1)
            {
                if (rest == 0) return;
                if (rest != some) m = [m[0], (byte)rest, (byte)(rest >> 8), .. m.AsSpan(3)];
            }
            else if (_guests.Count > 0 && _guests.All(g => g.Value is { Out: true } || g.Key == except)) return;
            if (slowly) _wire.Slowly(m); else _wire.Send(m);
        }
    }

    /// <summary>Everything to this one goes over the server again. Within the lock.</summary>
    private void Return(byte number, Attempt g, string why)
    {
        if (!g.Out) { g.Link?.Dispose(); return; }
        g.Out = false;
        var rest = g.Link!.Rest();
        g.Link.Dispose();
        _wire.Send(Way.ToGuest(number, Way.Back, g.Turn));
        foreach (var (n, m) in rest) if (!Way.Passes(m)) _wire.Send(Way.ToGuest(number, Way.Again, g.Turn, Way.Numbered(n, m)));
        _whole();
        _log($"the shared game: over the server again, {why}");
    }

    private void Take(byte[] m)
    {
        lock (_comes)
        {
            if (m.Length < 2) return;
            if (m[0] == Msg.Server)
            {
                if (m.Length > 2)
                    lock (_gate)
                    {
                        if (m[1] == Msg.Came) { _guests.GetValueOrDefault(m[2])?.Link?.Dispose(); _guests[m[2]] = null; }
                        else if (m[1] == Msg.Left && _guests.Remove(m[2], out var gone)) gone?.Link?.Dispose(); // The server says who is in the party.
                    }
                _take(m);
            }
            else if (m[1] == Way.Kind) { if (m.Length >= 4) Agree(m[0], m[2], m[3], m.AsSpan(4)); }
            else _take(m);
        }
    }

    private void Agree(byte number, byte what, byte turn, ReadOnlySpan<byte> more)
    {
        Attempt? now;
        lock (_gate)
        {
            if (number > 15 || !_guests.TryGetValue(number, out now)) return;
            if (what == Way.Echo) { _wire.Send(Way.ToGuest(number, Way.Echo, turn, more)); return; }
            if (what == Way.Offer)
            {
                if (now is not null && now.Turn == turn || Way.Wish == "never") return;
                if (now is { Out: true }) Return(number, now, "a new way is looked for"); else now?.Link?.Dispose();
                var a = new Attempt(turn, m => _take([number, .. m]));
                _guests[number] = a;
                var others = Place.Read(more);
                var link = new Link((l, m) => { lock (_comes) if (a.Link == l) a.Directly(m); }, (l, why) => { lock (_gate) if (a.Link == l) Return(number, a, why); });
                a.Link = link;
                if (!link.Reaches(others)) { link.Dispose(); _wire.Send(Way.ToGuest(number, Way.Stop, turn)); return; }
                var key = RandomNumberGenerator.GetBytes(32);
                _wire.Send(Way.ToGuest(number, Way.Answer, turn, [.. key, .. Place.Pack(link.Places.ToList())]));
                link.Begin(key, true, others);
                return;
            }
        }
        if (now is null || now.Turn != turn) return;
        if (what == Way.Go) _ = Task.Run(() => Begin(number, now));
        else if (what == Way.Stop) lock (_gate) Return(number, now, "the other side stopped it");
        else if (what == Way.Start) now.Started();
        else if (what == Way.Again) now.Again(more);
        else if (what == Way.Back) { now.Backed(); lock (_gate) Return(number, now, "the other side lost it"); }
    }

    /// <summary>From here on everything goes directly to this one.</summary>
    private async Task Begin(byte number, Attempt a)
    {
        for (var tries = 0; tries < 1500; tries++)
        {
            lock (_gate)
            {
                if (_guests.GetValueOrDefault(number) != a || a.Out || a.Link is not { Ended: false } link) return;
                if (_wire.Slow == 0 && link.Found) // What still waits here must not arrive after what comes directly.
                {
                    _wire.Send(Way.ToGuest(number, Way.Start, a.Turn));
                    a.Out = true;
                    _log($"the shared game: a direct way to somebody on this network, {link.Way:0.0} ms there and back");
                    _whole();
                    return;
                }
            }
            await Task.Delay(20).ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        lock (_gate) foreach (var g in _guests.Values) g?.Link?.Dispose();
        _wire.Dispose();
    }
}

/// <summary>The line of somebody who joined to whoever runs the game: over the server, and directly when both are on the same network and that is faster.</summary>
internal sealed class GuestLine : IDisposable
{
    private readonly Lock _gate = new(), _comes = new();
    private readonly Action<byte[]> _take;
    private readonly Action<string> _log;
    private readonly CancellationTokenSource _end = new();
    private readonly Wire _wire;
    private readonly List<double> _echoes = [];
    private Attempt? _now;
    private bool _looks, _parts = true;
    private byte _turn;
    private int _line;
    private volatile string? _refused;

    public GuestLine(IServer server, string path, Action<byte[]> take, Action<bool> state, Action<string> log)
    {
        (_take, _log) = (take, log);
        lock (_gate)
            _wire = new(server, path, Take, on =>
            {
                lock (_comes) lock (_gate) { _now?.Link?.Dispose(); _now = null; _looks = false; _line++; _parts = true; }
                state(on);
            }, log);
    }

    /// <summary>How long the direct way takes there and back, in milliseconds. Null over the server.</summary>
    public double? Direct { get { lock (_gate) return _now is { Out: true, Link: { } l } ? l.Way : null; } }

    public void Send(byte[] m)
    {
        lock (_gate)
        {
            if (_now is { Out: true, Link: { } link } now)
            {
                if (link.Send(m)) return;
                Return(now, "it can't keep up");
            }
            _wire.Send(m);
        }
    }

    /// <summary>Pictures that wait to be sent, when the game runs here.</summary>
    public int Pictures { get { lock (_gate) return _now is { Out: true, Link: { } l } ? l.Pictures : _wire.Pictures; } }

    private void Take(byte[] m)
    {
        lock (_comes)
        {
            if (Way.IsToGuest(m)) { Agree(m[5], m[6], m.AsSpan(7)); return; }
            if (_now is { In: true }) return; // It is for the others. The same comes directly.
            Give(m);
            if (m[0] != Msg.About) return;
            lock (_gate)
            {
                if (_looks || Way.Wish == "never") return;
                _looks = true;
                var line = _line;
                _ = Task.Run(() => Look(line));
            }
        }
    }

    private void Give(byte[] m)
    {
        if (m[0] == Msg.Whole) _parts = true;
        else if (m[0] == Msg.Part && !_parts) return; // One before it went another way.
        _all++;
        if (_now is { In: true, Link: { } link }) (_near, _last) = (_near + 1, link.Way);
        _take(m);
    }
    private long _all, _near;
    private double _last;
    /// <summary>Which way it all came, for the log at the end.</summary>
    public string Ways { get { lock (_comes) return _near == 0 ? "everything over the server" : $"{100.0 * _near / _all:0} % directly, at last {_last:0.0} ms there and back"; } }

    private void Agree(byte what, byte turn, ReadOnlySpan<byte> more)
    {
        if (what == Way.Echo) { if (more.Length == 8) lock (_gate) _echoes.Add(System.Diagnostics.Stopwatch.GetElapsedTime(BitConverter.ToInt64(more)).TotalMilliseconds); return; }
        if (_now is not { } now || now.Turn != turn) return;
        if (what == Way.Answer && more.Length > 32) now.Link?.Begin(more[..32].ToArray(), false, Place.Read(more[32..]));
        else if (what == Way.Stop) _refused = "it isn't on this network";
        else if (what == Way.Start)
        {
            now.Started();
            lock (_gate)
            {
                if (now.Out || now.Link is not { } link) return;
                if (link.Ended) { _wire.Send(Way.ToHost(Way.Stop, turn)); return; }
                _wire.Send(Way.ToHost(Way.Start, turn));
                now.Out = true;
            }
            _log($"the shared game: a direct way on this network, {now.Link.Way:0.0} ms there and back instead of {Usual():0.0} ms over the server");
        }
        else if (what == Way.Back)
        {
            now.Backed();
            _parts = false;
            lock (_gate) Return(now, "the other side lost it");
        }
        else if (what == Way.Again) now.Again(more);
    }

    private double Usual() { lock (_gate) return _echoes.Count == 0 ? double.MaxValue : _echoes.Order().ElementAt(_echoes.Count / 2); }

    private void Return(Attempt a, string why)
    {
        if (!a.Out) { a.Link?.Dispose(); return; }
        a.Out = false;
        var rest = a.Link!.Rest();
        a.Link.Dispose();
        _wire.Send(Way.ToHost(Way.Back, a.Turn));
        foreach (var (n, m) in rest) _wire.Send(Way.ToHost(Way.Again, a.Turn, Way.Numbered(n, m)));
        _log($"the shared game: over the server again, {why}");
    }

    /// <summary>How long after one was lost, in milliseconds. Only tests change it.</summary>
    internal static int Pause { get; set; } = 8000;

    /// <summary>Looks for a direct way, and once more some time after one was lost.</summary>
    private async Task Look(int line)
    {
        try
        {
            for (var tries = 0; tries < 4; tries++)
            {
                if (tries > 0) await Task.Delay(Pause * tries, _end.Token).ConfigureAwait(false);
                Attempt a;
                Link link;
                lock (_comes)
                    lock (_gate)
                    {
                        if (_line != line) return;
                        var made = a = new Attempt(++_turn, Give);
                        link = new Link((l, m) => { lock (_comes) if (_now == made) made.Directly(m); }, (l, why) => { lock (_gate) if (_now == made) { Return(made, why); _refused ??= why; } });
                        if (link.Places.Count == 0) { link.Dispose(); return; }
                        (a.Link, _now, _refused) = (link, a, null);
                        _echoes.Clear();
                        _wire.Send(Way.ToHost(Way.Offer, a.Turn, Place.Pack(link.Places.ToList())));
                    }
                for (var i = 0; i < 60 && !link.Ended && _refused is null && !(link.Good && i >= 20); i++)
                {
                    if (i % 2 == 0) _wire.Send(Way.ToHost(Way.Echo, a.Turn, BitConverter.GetBytes(System.Diagnostics.Stopwatch.GetTimestamp())));
                    await Task.Delay(100, _end.Token).ConfigureAwait(false);
                }
                var usual = Usual();
                if (!link.Good || link.Ended || Way.Wish != "always" && !(link.Way + 1 < usual))
                {
                    // An older version at the other end doesn't answer at all.
                    _log("the shared game: stays with the server, " + (link.Good ? $"{usual:0.0} ms there and back, and {link.Way:0.0} ms directly" : $"for there is no direct way: {_refused ?? "the host doesn't answer"}"));
                    lock (_gate) { link.Dispose(); if (_line == line) _wire.Send(Way.ToHost(Way.Stop, a.Turn)); }
                    return;
                }
                _wire.Send(Way.ToHost(Way.Go, a.Turn));
                // As long as it lasts, and until the other side has gone back too.
                while (_now == a && (!link.Ended || a.In)) await Task.Delay(200, _end.Token).ConfigureAwait(false);
                if (_now != a) return;
            }
        }
        catch (OperationCanceledException) { }
    }

    public void Dispose()
    {
        _end.Cancel();
        lock (_gate) _now?.Link?.Dispose();
        _wire.Dispose();
    }
}
