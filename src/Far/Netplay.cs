using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.IO.Hashing;
using System.Security.Cryptography;
using System.Text.Json;

namespace VibeCast.Retro.Far;

/// <summary>What a VibeCast needs to run the same game itself.</summary>
/// <param name="Id">The game, by <see cref="Game.Id"/>.</param>
/// <param name="Mark">Of the emulator and what else must be the same, see <see cref="Netplay.Mark"/>.</param>
internal sealed record NetGame(string Id, string Mark);

/// <summary>
/// Netplay: every PC runs the game itself, and only what the players hold goes over the line. Whoever runs the game decides which buttons count
/// for which picture, and never waits for anybody.
///
/// The others have the game twice. One of them only does what was decided, so it is always the game of the host, a moment ago. The other is ahead
/// of it and is what they see: it takes their own buttons at once and guesses that the rest go on holding what they hold. When that was wrong, it
/// begins again from the first, before anybody sees it.
///
/// Most emulators change a little by the mere keeping of a place, so everybody keeps one before each picture, needed or not. See NetplayTests.
/// </summary>
internal static class Netplay
{
    /// <summary>Not when its emulator runs in a program of its own. A computer has a keyboard and a mouse too, and a clock that goes on by itself.</summary>
    public static bool Knows(GameSystem console) => !console.Apart && !console.Computer;
    /// <summary>The game is there twice. Later consoles take too long for that, and a stick moves all the time, so each guess would be wrong: there the buttons are seen once the host has them. The same for the Genesis: its emulator can break when places are kept all the time.</summary>
    public static bool Guesses(GameSystem console) => !console.Solid && console.Id != "genesis";
    /// <summary>A mouse and a light gun are not sent.</summary>
    public static bool Plugs(Device one, Device two) => one != Device.Mouse && two is not (Device.Mouse or Device.SuperScope);

    /// <summary>So many pictures lie between two looks at whether it is still the same game.</summary>
    public const int Between = 120;

    /// <summary>The settings of an emulator that every PC must have in the same way.</summary>
    public static Dictionary<string, string> Options(GameSystem console, IReadOnlyDictionary<string, string> options)
    {
        var all = options.ToDictionary();
        if (console == GameSystem.Snes) all["bsnes_run_ahead_frames"] = "OFF";
        // What the graphics card draws would come back into the console's memory, and no two cards draw alike.
        if (console.Id == "n64") all["mupen64plus-EnableCopyColorToRDRAM"] = "Off";
        return all;
    }

    private static readonly ConcurrentDictionary<string, string> Marks = [];
    /// <summary>Tells an emulator and its version from others.</summary>
    public static string Mark(string library) => Marks.GetOrAdd(library, f => { using var from = File.OpenRead(f); return Convert.ToHexString(SHA256.HashData(from))[..16]; });

    /// <summary>Versions of an emulator that read each other's saved places, tried with many games. Netplay needs the very same one all the same.</summary>
    private static readonly string[][] Alike =
    [
        ["2E4999AD2B1064B4", "04D1D11455305F59", "E6BB81CCDEBEAA1E", "69C0D41DA6C08270", "44903B477B0853FF"], // Nintendo 64, of 1.74.0, 1.75.0, 1.77.1, after 1.85.0 and after 1.96.4. The last two only draw in another way: the photos of Pokemon Snap, and gaps in a scene.
        ["BDF7561FBA7F0AE7", "A4F8333C695C7C29"], // Super Nintendo, until 1.77.1 and after it. What is saved did not change.
    ];
    /// <summary>Whether a place that one version saved is known to load in another.</summary>
    public static bool Reads(string mark, string of) => mark.Equals(of, StringComparison.OrdinalIgnoreCase) || Alike.Any(a => a.Contains(mark, StringComparer.OrdinalIgnoreCase) && a.Contains(of, StringComparer.OrdinalIgnoreCase));

    /// <summary>Why there is no netplay between two versions, as both players read it.</summary>
    public const string Differs = "the emulator versions don't match. Update Retro games on both PCs";

    /// <summary>The same on two PCs when their emulators are. Starting programs of the console count too.</summary>
    /// <param name="programs">The folder where those are.</param>
    public static string Mark(string library, GameSystem console, string programs)
    {
        var mark = Mark(library);
        if (console.Id != "psx" || !Directory.Exists(programs)) return mark;
        var all = Directory.GetFiles(programs).Where(f => new FileInfo(f).Length == 512 << 10).Select(f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))[..8]).Order(StringComparer.Ordinal);
        return string.Join('-', all.Prepend(mark));
    }

    /// <summary>So many pictures an emulator has to run before a place is kept or gone to. One of them breaks when that comes too early.</summary>
    public const int Warm = 180;

    /// <summary>Everybody keeps a place just before this picture.</summary>
    public static bool Keeps(Core core, GameSystem console, int frame) => Guesses(console) || frame % Between == 0 && core.Memory(2).Length == 0;

    /// <summary>What the memory of the console is now, as a number. A whole place also has things in it that differ without any difference in the game.</summary>
    /// <param name="kept">The place that was kept just now, or empty.</param>
    public static ulong Truth(Core core, GameSystem console, ReadOnlySpan<byte> kept)
    {
        if (console == GameSystem.Snes) return kept.Length > 0x20400 ? XxHash3.HashToUInt64(kept[0x400..0x20000]) : 0;
        var memory = core.Memory(2);
        return memory.Length > 0 ? XxHash3.HashToUInt64(memory) : XxHash3.HashToUInt64(kept);
    }

    /// <summary>What a place is told with, besides itself.</summary>
    internal sealed record About(Dictionary<string, string> Options, Device One, Device Two, int Disc, int State, int Cartridge, int Clock);

    public static byte[] Pack(About about, byte[] state, byte[] cartridge, byte[] clock)
    {
        var to = new MemoryStream();
        using (var zip = new ZLibStream(to, CompressionLevel.Fastest, true))
        {
            var head = JsonSerializer.SerializeToUtf8Bytes(about with { State = state.Length, Cartridge = cartridge.Length, Clock = clock.Length });
            zip.Write(BitConverter.GetBytes(head.Length));
            foreach (var part in new[] { head, state, cartridge, clock }) zip.Write(part);
        }
        return to.ToArray();
    }

    public static (About About, byte[] State, byte[] Cartridge, byte[] Clock)? Unpack(byte[] packed)
    {
        const int most = 64 << 20;
        try
        {
            using var zip = new ZLibStream(new MemoryStream(packed), CompressionMode.Decompress);
            byte[] Next(int length) { if (length is < 0 or > most) throw new InvalidDataException(); var b = new byte[length]; zip.ReadExactly(b); return b; }
            var head = BitConverter.ToInt32(Next(4));
            if (head > 1 << 16) return null;
            var about = JsonSerializer.Deserialize<About>(Next(head));
            return about?.Options is null ? null : (about, Next(about.State), Next(about.Cartridge), Next(about.Clock));
        }
        catch (Exception e) when (e is InvalidDataException or IOException or JsonException) { return null; }
    }

    /// <summary>What the players hold, in the way every PC gives it to its emulator.</summary>
    public static void Put(Core core, GameSystem console, ReadOnlySpan<Held> held)
    {
        for (var i = 0; i < held.Length; i++)
        {
            core.Held[i] = console.Wire(held[i].Buttons);
            core.Sticks[i] = (held[i].X, held[i].Y, held[i].OtherX, held[i].OtherY);
        }
    }

    /// <summary>What one holds on top of what another does, when both are the same player.</summary>
    public static Held Both(Held a, Held b, bool sticks) => new(a.Buttons | b.Buttons, sticks ? More(a.X, b.X) : a.X, sticks ? More(a.Y, b.Y) : a.Y, sticks ? More(a.OtherX, b.OtherX) : a.OtherX, sticks ? More(a.OtherY, b.OtherY) : a.OtherY, Math.Max(a.L, b.L), Math.Max(a.R, b.R));
    public static float More(float a, float b) => Math.Abs(b) > Math.Abs(a) ? b : a;
}

/// <summary>The side of whoever runs the game. Everything but <see cref="Ask"/> is called on the game's thread.</summary>
internal sealed class Leading(GameSystem console, NetGame game, Action<byte[]> send, Action<byte[]> slowly)
{
    private byte[] _kept = [];
    private int _touched = -1;
    private bool _all;
    private readonly HashSet<byte> _asked = [];
    private readonly Lock _gate = new();
    private static int _first = (int)(Environment.TickCount64 / 16 & 0xFFFFFFF);

    public NetGame Game { get; } = game;
    /// <summary>The number of the next picture. Each game begins with another one, so that nothing of the one before fits.</summary>
    public int Frame { get; private set; } = Interlocked.Add(ref _first, 1 << 16);

    /// <summary>The place before the last picture, when one was kept.</summary>
    public byte[]? State { get; set; }
    /// <summary>The next step remembers it.</summary>
    public bool Wanted { get; set; }

    /// <summary>Somebody needs a place to begin from.</summary>
    public void Ask(byte guest) { lock (_gate) _asked.Add(guest); }

    /// <summary>Just before a picture is worked out: tells the others what everybody holds in it, and where the game stands if they need that.</summary>
    /// <param name="leads">How many pictures ahead the buttons of each came.</param>
    /// <param name="now">What the emulator is set to, and what is plugged in.</param>
    public void Step(Core core, ReadOnlySpan<Held> held, IReadOnlyCollection<(byte Guest, int Lead)> leads, (Dictionary<string, string> Options, Device One, Device Two) now)
    {
        byte[] asked = [];
        var warm = core.Ran >= Netplay.Warm;
        if (warm) lock (_gate) { asked = [.. _asked]; _asked.Clear(); }
        // Somebody went back to a save, pressed Reset or changed a setting here, which the others can't know.
        _all |= _touched != core.Touched && _touched >= 0;
        var all = _all && warm;
        if (all) _all = false;
        var begins = all || asked.Length > 0;
        var size = warm && (begins || Netplay.Keeps(core, console, Frame)) ? core.Save(ref _kept) : 0;
        if (begins)
        {
            var (state, cartridge, clock) = (_kept.AsSpan(0, size).ToArray(), core.Memory(Core.Cartridge).ToArray(), core.Memory(Core.Clock).ToArray());
            var (frame, about) = (Frame, new Netplay.About(now.Options, now.One, now.Two, core.Disc, 0, 0, 0));
            _ = Task.Run(() =>
            {
                var packed = Netplay.Pack(about, state, cartridge, clock);
                foreach (var to in all ? [Msg.All] : asked) foreach (var part in Msg.Place(to, frame, packed)) slowly(part);
            });
            // Whoever begins there has gone there, so everybody does.
            core.Restore(_kept, size);
            size = Netplay.Keeps(core, console, Frame) ? core.Save(ref _kept) : 0;
        }
        if (Wanted) (State, Wanted) = (size > 0 ? _kept.AsSpan(0, size).ToArray() : null, false);
        _touched = core.Touched;
        send(Msg.Turn(Frame, begins, all, leads, held));
        if (warm && !_all && Frame % Netplay.Between == 0) send(Msg.Truth(Frame, Netplay.Truth(core, console, _kept.AsSpan(0, size))));
        Frame++;
    }
}

/// <summary>The side of those who joined. <see cref="Take"/> may come on any thread, the rest is called on the game's own.</summary>
/// <param name="mine">What the controllers here hold.</param>
/// <param name="seats">Which player each of them is, or -1.</param>
/// <param name="number">What whoever runs the game calls this VibeCast.</param>
/// <param name="sticks">Whether the sticks are sticks in this game.</param>
internal sealed class Following(GameSystem console, Func<Held[]> mine, Func<int[]> seats, Func<byte?> number, Func<bool> paused, Func<bool> sticks, Action<byte[]> send, Action<string> log)
{
    private const int Ring = 4096, Ahead = 24;
    private readonly record struct Turn(int Frame, bool Begins, bool All, Held[] Held);
    private sealed record Place(int Frame, byte[] Packed);

    private readonly Lock _gate = new();
    private readonly Turn[] _turns = [.. Enumerable.Repeat(new Turn(-1, false, false, []), Ring)];
    private readonly ConcurrentQueue<(int Frame, int Lead)> _leads = new();
    private readonly Dictionary<int, ulong> _truths = [], _seen = [];
    private int _from = -1, _known = -1; // All buttons are known from the one to the other.
    private Place? _place;
    private (int Frame, byte[]?[] Parts) _parts = (-1, []);
    private long _heard;

    private readonly bool _guess = Netplay.Guesses(console);
    private readonly (int Frame, Held[] Held)[] _used = [.. Enumerable.Repeat((-1, Array.Empty<Held>()), Ring)], _own = [.. Enumerable.Repeat((-1, Array.Empty<Held>()), Ring)];
    private readonly (int Frame, byte[] State, int Size)[] _kept = [(-1, [], 0), (-1, [], 0)];
    private int _sure = -1, _next = -1; // The next picture of the one that follows, and of the one that is seen.
    private int _begins; // The picture at which it began here.
    private bool _old, _wrong, _plugged, _steady;
    private Device _one, _two;
    private int _skip, _hold, _jumped, _again, _misses, _slow, _steps;
    private long _asked, _missed;
    private readonly List<int> _window = [];
    private double _took, _run, _load, _depth; // In seconds, but for the last, which is in pictures.
    private int _delay; // So many pictures one's own buttons wait.
    private Held[] _last = [];

    /// <summary>The game is needed twice.</summary>
    public bool Two => _guess;
    /// <summary>How much faster than usual the game has to run here.</summary>
    public double Speed { get; private set; } = 1;
    /// <summary>What each player holds in the last picture.</summary>
    public Held[] Shown { get; private set; } = new Held[Msg.MostPads];
    /// <summary>The number of that.</summary>
    public int At => (_guess ? _next : _sure) - 1;
    /// <summary>It can't go on this way, and why, in the middle of a sentence.</summary>
    public Action<string>? Lost { get; set; }
    public (long Pictures, long Back, long Again, int Deepest, int Misses) Done { get; private set; }
    public string Describe() => $"netplay, {Done.Pictures} pictures, begun again {Done.Back} times by {(Done.Back == 0 ? 0 : (double)Done.Again / Done.Back):0.0} pictures and at most {Done.Deepest}, out of step {Done.Misses} times, own buttons wait {_delay} pictures";
    /// <summary>How long one's own buttons take, in pictures.</summary>
    public int Delay => _delay;

    // ---- What comes over the line ----

    public void Take(byte[] m)
    {
        if (Msg.TryTurn(m, out var frame, out var begins, out var all, out var leads, out var held))
        {
            lock (_gate)
            {
                _turns[frame % Ring] = new(frame, begins, all, held);
                if (_known < 0 || frame != _known + 1) _from = frame; // The line broke in between.
                _known = frame;
            }
            foreach (var (who, lead) in leads) if (who == number()) _leads.Enqueue((frame, lead));
        }
        else if (Msg.TryTruth(m, out frame, out var truth)) { lock (_gate) { if (_truths.Count > 20) _truths.Clear(); _truths[frame] = truth; } }
        else if (Msg.TryPlace(m, out var to, out frame, out var part, out var count, out var data) && (to == Msg.All || to == number()))
        {
            lock (_gate)
            {
                if (_parts.Frame != frame || _parts.Parts.Length != count) _parts = (frame, new byte[count][]);
                _parts.Parts[part] = data;
                _heard = Environment.TickCount64;
                if (_parts.Parts.Any(p => p is null)) return;
                _place = new(frame, [.. _parts.Parts.SelectMany(p => p!)]);
                _parts = (-1, []);
            }
        }
    }

    private bool Known(int frame, out Turn turn) { lock (_gate) { turn = _turns[frame % Ring]; return turn.Frame == frame && frame >= _from && frame <= _known; } }

    // ---- On the game's thread ----

    /// <summary>Works out the next picture. False when there is none yet.</summary>
    /// <param name="shown">The game that is seen.</param>
    /// <param name="twin">The one that only follows. Null when one does both.</param>
    /// <param name="loud">Whether the next pictures of the one that is seen are seen and heard.</param>
    public bool Step(Core shown, Core? twin, Action<bool> loud)
    {
        var began = Stopwatch.GetTimestamp();
        Place? place;
        lock (_gate) (place, _place) = (_place, null);
        var sure = twin ?? shown;
        if (place is not null && !Begin(shown, twin, place, loud)) return false;
        if (_sure < 0) { Ask(); return false; }
        int from, known;
        lock (_gate) (from, known) = (_from, _known);
        if (known >= 0 && (_sure < from || known - _sure >= Ring - Ahead)) { log("netplay: buttons are missing, so it begins again"); Again(); return false; }
        if (paused() && known < _sure) return false;
        return twin is null ? Single(sure, known, began, loud) : Double(shown, twin, known, began, loud);
    }

    /// <summary>One game for both: its next picture comes when its buttons are here.</summary>
    private bool Single(Core core, int known, long began, Action<bool> loud)
    {
        Tell(_sure);
        var ready = known - _sure + 1;
        if (ready > 10)
        {
            // A part of the way is made up for each time, so that something is seen meanwhile.
            loud(false);
            while (ready > 3 && Stopwatch.GetElapsedTime(began).TotalMilliseconds < 80) { if (!Follow(core)) { loud(true); return false; } ready--; }
            loud(true);
            _window.Clear();
        }
        // A few pictures wait here, so that a line that is not even isn't seen.
        _window.Add(ready);
        if (_window.Count >= 60) { Speed = 1 + Math.Clamp((_window.Min() - 1.5) * 0.006, -0.01, 0.015); _window.Clear(); }
        if (ready <= 0) return false;
        Shown = Known(_sure, out var turn) ? turn.Held : Shown;
        return Follow(core) && Ended(core, began);
    }

    private bool Double(Core shown, Core sure, int known, long began, Action<bool> loud)
    {
        sure.Use();
        while (_sure <= known && Stopwatch.GetElapsedTime(began).TotalMilliseconds < 60) if (!Follow(sure)) return false;
        Mean(ref _depth, _next - _sure);
        if (_sure <= known) { _next = Math.Max(_next, _sure); _wrong = true; } // Far behind, so it goes on the next time.
        Steer();
        if (_hold > 0 && !_wrong) { _hold--; return false; }
        if (_next < _sure) (_next, _wrong) = (_sure, true);
        if (_next - _sure >= Ahead) return false;
        if (_skip > 0) { (_next, _skip, _wrong) = (Math.Min(_next + _skip, _sure + Ahead - 1), 0, true); }
        Tell(_next);
        // The two may differ by what a restored game does otherwise, so they meet again now and then.
        if (++_again >= 240) _wrong = true;
        shown.Use();
        if (_wrong)
        {
            // The first picture after a restore can still be an old one, so there is always one before that which is seen.
            var at = _next > _sure || _kept[1].Frame != _sure - 1 ? 0 : 1;
            var k = _kept[at];
            loud(false);
            var loads = Stopwatch.GetTimestamp();
            shown.Restore(k.State, k.Size);
            Mean(ref _load, Stopwatch.GetElapsedTime(loads).TotalSeconds);
            for (var i = k.Frame; i < _next; i++) Guess(shown, i);
            loud(true);
            if (_next > _sure) Done = Done with { Back = Done.Back + 1, Again = Done.Again + _next - k.Frame, Deepest = Math.Max(Done.Deepest, _next - k.Frame) };
            (_wrong, _again) = (false, 0);
        }
        var runs = Stopwatch.GetTimestamp();
        Shown = Guess(shown, _next++);
        Mean(ref _run, Stopwatch.GetElapsedTime(runs).TotalSeconds);
        _fps = shown.Fps;
        return Ended(shown, began);
    }

    private static void Mean(ref double all, double now) => all = all == 0 ? now : all + (now - all) * 0.05;
    private double _fps = 60;

    private bool Ended(Core core, long began)
    {
        Done = Done with { Pictures = Done.Pictures + 1 };
        // Whether this PC is fast enough, looked at every two seconds.
        _took += Stopwatch.GetElapsedTime(began).TotalSeconds;
        if (++_steps == 120)
        {
            _slow = _took / 120 > 0.95 / core.Fps ? _slow + 1 : 0;
            (_took, _steps) = (0, 0);
            if (_slow >= 4) Lost?.Invoke("this PC isn't fast enough");
        }
        return !core.Ended;
    }

    /// <summary>The next picture of the game that follows, in just the way of whoever runs it.</summary>
    private bool Follow(Core core)
    {
        var frame = _sure;
        if (!Known(frame, out var turn)) return false;
        ref var kept = ref _kept[0];
        if (turn.Begins && frame != _begins)
        {
            if (!Netplay.Keeps(core, console, frame)) kept.Size = core.Save(ref kept.State);
            core.Restore(kept.State, kept.Size);
            if (Netplay.Keeps(core, console, frame)) kept.Size = core.Save(ref kept.State);
        }
        // Until the new place has come, this is another game than over there.
        if (turn.All && frame != _begins) _old = true;
        if (frame % Netplay.Between == 0 && !_old)
        {
            if (_seen.Count > 20) _seen.Clear();
            _seen[frame] = Netplay.Truth(core, console, kept.State.AsSpan(0, Netplay.Keeps(core, console, frame) ? kept.Size : 0));
            if (!Compare()) return false;
        }
        if (_used[frame % Ring] is var used && used.Frame == frame && !used.Held.AsSpan().SequenceEqual(turn.Held)) _wrong = true;
        Netplay.Put(core, console, turn.Held);
        core.Run();
        _sure++;
        Keep(core);
        return !core.Ended;
    }

    /// <summary>A place before the next picture of the game that follows. The one before that stays too.</summary>
    private void Keep(Core core)
    {
        if (!Netplay.Keeps(core, console, _sure)) return;
        (_kept[0], _kept[1]) = (_kept[1], _kept[0]);
        ref var kept = ref _kept[0];
        (kept.Size, kept.Frame) = (core.Save(ref kept.State), _sure);
    }

    /// <summary>A picture of the game that is seen. The others go on holding what they last held, as long as nothing else is known.</summary>
    private Held[] Guess(Core core, int frame)
    {
        Held[] held;
        if (Known(frame, out var turn)) held = turn.Held;
        else
        {
            lock (_gate) held = _known >= 0 ? [.. _turns[_known % Ring].Held] : new Held[Msg.MostPads];
            var own = _own[frame % Ring] is var o && o.Frame == frame ? o.Held : _last;
            var seat = seats();
            foreach (var s in seat) if (s >= 0 && s < held.Length) held[s] = default;
            for (var i = 0; i < Math.Min(own.Length, seat.Length); i++) if (seat[i] is var s && s >= 0 && s < held.Length) held[s] = Netplay.Both(held[s], own[i], sticks());
        }
        _used[frame % Ring] = (frame, held);
        Netplay.Put(core, console, held);
        core.Run();
        return held;
    }

    /// <summary>What is held here, for whoever runs the game.</summary>
    private void Tell(int frame)
    {
        Held[] own = [.. mine().Select(Msg.Round)];
        _own[(frame + _delay) % Ring] = (frame + _delay, _last = own);
        send(Msg.Mine(frame + _delay, own));
    }

    private void Ask()
    {
        var now = Environment.TickCount64;
        lock (_gate) if (_asked != 0 && now - Math.Max(_asked, _heard) < 6000) return;
        _asked = now;
        send([Msg.Asks]);
    }

    private void Again()
    {
        (_sure, _asked) = (-1, 0);
        lock (_gate) (_heard, _parts) = (0, (-1, []));
        Ask();
    }

    /// <summary>Goes to the place of whoever runs the game.</summary>
    private bool Begin(Core shown, Core? twin, Place place, Action<bool> loud)
    {
        if (Netplay.Unpack(place.Packed) is not { } p) { log("netplay: a place from afar can't be read"); Again(); return false; }
        var there = true;
        loud(false);
        foreach (var core in new[] { shown, twin })
        {
            if (core is null) continue;
            if (twin is not null) core.Use();
            core.Options(p.About.Options);
            if (!_plugged || (_one, _two) != (p.About.One, p.About.Two))
            {
                core.Plug(0, p.About.One);
                core.Plug(1, p.About.Two);
                if (console.Discs) for (var i = 2; i < Msg.MostPads; i++) core.Plug(i, p.About.Two);
            }
            core.Disc = p.About.Disc;
            // Settings are read before a picture.
            do core.Run(); while (core.Ran < Netplay.Warm);
            var went = core.Restore(p.State);
            for (var i = 0; i < 60 && !went; i++) { core.Run(); went = core.Restore(p.State); }
            there &= went;
            foreach (var (which, was) in new[] { (Core.Cartridge, p.Cartridge), (Core.Clock, p.Clock) }) if (core.Memory(which) is var memory && memory.Length == was.Length) was.CopyTo(memory);
        }
        loud(true);
        (_old, _one, _two, _plugged) = (false, p.About.One, p.About.Two, true);
        if (!there) { Lost?.Invoke("the game couldn't be synchronized"); return false; }
        (_sure, _begins, _next, _wrong, _skip, _hold, _jumped) = (place.Frame, place.Frame, twin is null ? -1 : Math.Max(_next, place.Frame), true, 0, 0, 0);
        if (_next > place.Frame + Ring / 2) _next = place.Frame;
        lock (_gate) foreach (var old in _truths.Keys.Where(f => f < place.Frame).ToList()) _truths.Remove(old);
        _seen.Clear();
        _window.Clear();
        Keep(twin ?? shown);
        return true;
    }

    /// <summary>Whether it is still the same game as over there.</summary>
    private bool Compare()
    {
        lock (_gate)
            foreach (var (frame, here) in _seen.ToList())
            {
                if (!_truths.Remove(frame, out var there)) continue;
                _seen.Remove(frame);
                if (here == there) continue;
                log($"netplay: out of step at picture {frame - _begins}");
                Miss();
                return false;
            }
        return true;
    }

    private void Miss()
    {
        var now = Environment.TickCount64;
        if (_misses == 0 || now - _missed > 60_000) (_misses, _missed) = (0, now);
        Done = Done with { Misses = Done.Misses + 1 };
        if (++_misses >= 4) Lost?.Invoke("the game went out of sync");
        else Again();
    }

    /// <summary>The buttons from here should come just before they are needed: not too late, and not so early that too much is guessed.</summary>
    private void Steer()
    {
        while (_leads.TryDequeue(out var l)) if (l.Lead > -100 && l.Frame + l.Lead >= _jumped) _window.Add(l.Lead);
        if (_window.Count < (_steady ? 45 : 12)) return;
        _window.Sort();
        var low = _window[_window.Count / 10];
        _window.Clear();
        (_steady, Speed) = (true, 1);
        // Working out everything since then again has to fit between two pictures. When the way is too long for that, one's own buttons wait a little, so that less has to be guessed.
        var fits = Math.Clamp((int)((0.8 / _fps - _load - 2 * _run) / Math.Max(_run, 0.0001)), 3, 12);
        var wait = Math.Clamp((int)Math.Ceiling(_depth) + _delay - fits, 0, 8);
        if (wait != _delay && (wait > _delay || wait < _delay - 1)) { (_delay, _jumped) = (wait, _next + wait); return; }
        if (low < -1) (_skip, _jumped) = (Math.Min(12, 1 - low), _next + Math.Min(12, 1 - low));
        else if (low > 6) (_hold, _jumped) = (low - 2, _next);
        else Speed = 1 + Math.Clamp((1.5 - low) * 0.006, -0.015, 0.015);
    }
}
