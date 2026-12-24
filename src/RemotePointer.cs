using System.Text.RegularExpressions;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>
/// The mouse of a computer, moved with the buttons of a remote. It glides: a press begins with a small step that is always as long, and from there it
/// gets faster for as long as the button is held. Told from the interface, and asked by the game's own thread for each picture.
/// </summary>
/// <remarks>
/// A remote like Google's knows one button at a time. So the way turns softly from one direction to the next, and a button of the mouse can be locked:
/// OK held for a moment stays down, and the next OK lets go of it. Other remotes only tell of presses, and repeat one that is held.
/// </remarks>
internal sealed class RemotePointer
{
    /// <summary>What <see cref="GameSettings.Remote"/> can be. Null is for whatever fits the game.</summary>
    public const string Mouse = "mouse", MouseOnly = "mouse+menu", Keys = "keys";

    /// <summary>How far a tap goes. A screen is 640 wide for the mouse of nearly every game, and this is 2 points of a game with 320.</summary>
    internal const double Tap = 4;
    /// <summary>In seconds: how long that takes, and how long after it until the pointer is as fast as it gets.</summary>
    private const double TapTime = 0.1, Grows = 0.9;
    private const double Slow = Tap / TapTime, Fast = 820, Turns = 0.05;
    /// <summary>In milliseconds: a held OK locks, a click lasts at least, the thumb needs to roll from one direction to the next, and a remote repeats a held press.</summary>
    internal const int LockMs = 450, ClickMs = 90, RollMs = 80, RepeatMs = 160;

    private readonly Lock _lock = new();
    private readonly HashSet<Nav> _held = [];
    private (double X, double Y) _way, _extra, _rest, _before;
    private double _time, _gone, _timeBefore;
    private bool _moves;
    private long _stopped = -1000;
    // From a remote that only tells of presses.
    private Nav? _pressed;
    private long _pressedAt = -1000, _untilRepeat;
    // The buttons of the mouse.
    private bool _ok, _locked, _ends, _steered;
    private long _okAt, _leftUntil, _rightUntil;
    private readonly Queue<(long From, long Until)> _rights = [];

    /// <summary>What <see cref="GameSettings.Pointer"/> says. Some games go half as far with the same mouse. A tap is always the same.</summary>
    public string? Speed { set => _pace = value switch { "slow" => 0.55, "fast" => 1.8, _ => 1.0 }; }
    private double _pace = 1;

    /// <summary>The button of the mouse stays down until the next OK.</summary>
    public bool Locked { get { lock (_lock) return _locked; } }

    private static (double X, double Y) WayOf(Nav key) => key switch { Nav.Up => (0, -1), Nav.Down => (0, 1), Nav.Left => (-1, 0), Nav.Right => (1, 0), _ => default };
    public static bool IsWay(Nav key) => key is Nav.Up or Nav.Down or Nav.Left or Nav.Right;

    /// <summary>A direction or OK goes down or is let go, on a remote that tells of both.</summary>
    /// <returns>True when that has just locked the button of the mouse.</returns>
    public bool Hold(Nav key, bool down, long now)
    {
        lock (_lock)
        {
            if (IsWay(key))
            {
                (_untilRepeat, _pressed) = (0, null);
                if (down ? !_held.Add(key) : !_held.Remove(key)) return false;
                if (_ok) _steered = true;
                Turned(now);
                return false;
            }
            if (key != Nav.Select || down == _ok) return false;
            _ok = down;
            if (down)
            {
                (_ends, _steered) = (_locked, false);
                if (_locked) _locked = false;
                else (_okAt, _leftUntil) = (now, now + ClickMs);
                return false;
            }
            if (_ends || _steered || now - _okAt < LockMs) return _ends = false;
            return _locked = true;
        }
    }

    /// <summary>A press from a remote that says nothing more. The same one again soon after means that it is held.</summary>
    public void Press(Nav key, long now)
    {
        lock (_lock)
        {
            if (key == Nav.Select) { if (!Unlock()) _leftUntil = now + ClickMs; return; }
            if (!IsWay(key)) return;
            var soon = _pressed == key && now - _pressedAt < RepeatMs;
            (_pressed, _pressedAt) = (key, now);
            if (soon) { _held.Clear(); _held.Add(key); _untilRepeat = now + RepeatMs; if (!_moves) Turned(now); return; }
            var way = WayOf(key);
            if (_untilRepeat != 0) { _held.Clear(); _untilRepeat = 0; Turned(now); }
            _extra = (_extra.X + way.X * Tap * 2, _extra.Y + way.Y * Tap * 2);
        }
    }

    /// <summary>Locks the button of the mouse, or lets go of it.</summary>
    /// <returns>Whether it is locked now.</returns>
    public bool Toggle() { lock (_lock) return !Unlock() && (_locked = true); }
    private bool Unlock() { var was = _locked; _locked = false; return was; }

    /// <summary>One right click, after those that are not over yet.</summary>
    public void RightClick(long now)
    {
        lock (_lock)
        {
            var from = Math.Max(now, _rightUntil + 60);
            _rights.Enqueue((from, _rightUntil = from + ClickMs));
        }
    }

    /// <summary>Lets go of everything, such as when a menu comes up.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _held.Clear();
            _rights.Clear();
            (_moves, _ok, _locked, _ends, _pressed, _untilRepeat, _leftUntil, _rightUntil, _extra, _rest) = (false, false, false, false, null, 0, 0, 0, default, default);
        }
    }

    /// <summary>Other directions are held than before.</summary>
    private void Turned(long now)
    {
        var to = Wanted();
        if (to == default)
        {
            if (!_moves) return;
            // A tap still goes all of its step. Anything longer stops where it is.
            if (_gone < Tap) _extra = (_extra.X + _way.X * (Tap - _gone), _extra.Y + _way.Y * (Tap - _gone));
            (_moves, _stopped, _before, _timeBefore) = (false, now, _way, _time);
            return;
        }
        if (_moves) { if (Along(_way, to) < -0.5) (_way, _time, _gone) = (to, 0, 0); return; } // Turning back begins anew.
        // The thumb rolls on to the next direction and lets go of the first for an instant.
        var rolls = now - _stopped < RollMs && _timeBefore > TapTime * 2 && Along(_before, to) is > -0.5 and < 0.9;
        (_moves, _way, _time, _gone) = (true, rolls ? _before : to, rolls ? _timeBefore : 0, rolls ? Tap : 0);
    }

    private static double Along((double X, double Y) a, (double X, double Y) b) => a.X * b.X + a.Y * b.Y;
    private (double X, double Y) Wanted()
    {
        var (x, y) = (0.0, 0.0);
        foreach (var k in _held) { var w = WayOf(k); (x, y) = (x + w.X, y + w.Y); }
        var far = Math.Sqrt(x * x + y * y);
        return far == 0 ? default : (x / far, y / far);
    }

    /// <summary>How far it goes in the next picture, in whole points, and which buttons are down.</summary>
    public (int X, int Y, bool Left, bool Right) Step(double seconds, long now)
    {
        lock (_lock)
        {
            if (_untilRepeat != 0 && now > _untilRepeat) { _untilRepeat = 0; _held.Clear(); _moves = false; }
            var (x, y) = (0.0, 0.0);
            if (_moves)
            {
                var to = Wanted();
                var soft = 1 - Math.Exp(-seconds / Turns);
                (double X, double Y) way = (_way.X + (to.X - _way.X) * soft, _way.Y + (to.Y - _way.Y) * soft);
                var far = Math.Sqrt(Along(way, way));
                if (far > 0.01) _way = (way.X / far, way.Y / far);
                var grown = Math.Clamp((_time - TapTime) / Grows, 0, 1);
                var goes = (Slow + (Fast * _pace - Slow) * Math.Pow(grown, 1.4)) * seconds;
                (_time, _gone) = (_time + seconds, _gone + goes);
                (x, y) = (_way.X * goes, _way.Y * goes);
            }
            if (Math.Sqrt(Along(_extra, _extra)) is var left and > 0)
            {
                // What taps have left, faster when several wait.
                var part = Math.Min(1, Math.Max(Slow, left * 8) * seconds / left);
                var (ex, ey) = (_extra.X * part, _extra.Y * part);
                (x, y, _extra) = (x + ex, y + ey, part == 1 ? default : (_extra.X - ex, _extra.Y - ey));
            }
            (_rest.X, _rest.Y) = (_rest.X + x, _rest.Y + y);
            var (wholeX, wholeY) = ((int)Math.Round(_rest.X), (int)Math.Round(_rest.Y));
            _rest = (_rest.X - wholeX, _rest.Y - wholeY);
            while (_rights.TryPeek(out var over) && now >= over.Until) _rights.Dequeue();
            return (wholeX, wholeY, _locked || _ok && !_ends || now < _leftUntil, _rights.TryPeek(out var click) && now >= click.From);
        }
    }

    // ---- Which games ----

    /// <summary>Whether the arrows of a remote are the mouse in this game.</summary>
    public static bool For(Game g, GameSettings s) => Myst.Is(g) || g.Console.Id == Mac.Id && s.Remote != Keys
        || g.Console.Id == Dos.Id && (s.Remote is Mouse or MouseOnly || s.Remote != Keys && Clicks(g));

    /// <summary>Back is the right button of the mouse. A Mac has only one, and there it opens the menu as everywhere.</summary>
    public static bool Rights(Game g, GameSettings s) => g.Console.Id == Dos.Id && !Myst.Is(g) && s.Remote != MouseOnly && For(g, s);

    private static readonly Regex Pointed = new(@"\b(" + string.Join('|', new[]
    {
        "7th Guest", "11th Hour", "Kyrandia", "King's Quest V", "King's Quest VI", "King's Quest VII", "Quest for the Crown VGA", "Romancing the Stones", "Larry 5", "Larry 6", "Larry 7", "Love for Sail", "Lounge Lizards VGA",
        "Monkey Island", "Putt-Putt", "Fatty Bear", "Freddi Fish", "SimCity", "SimAnt", "SimFarm", "SimTower", "SimLife", "SimEarth", "Theme Park", "Theme Hospital", "Transport Tycoon", "Oregon Trail Deluxe", "Amazon Trail", "Lemmings", "Warcraft",
        "Command & Conquer", "Red Alert", "Myst", "Gabriel Knight", "Phantasmagoria", "Beneath a Steel Sky", "Broken Sword", "Day of the Tentacle", "Sam & Max", "Full Throttle", "The Dig", "Indiana Jones and the Fate of Atlantis", "Loom",
        "Space Quest IV", "Space Quest V", "Space Quest 6", "Police Quest", "Dungeon Keeper", "Incredible Machine", "Warlords", "Civilization", "Master of Orion", "Railroad Tycoon", "Colonization", "X-COM", "UFO: Enemy Unknown", "Solitaire", "Dune",
    }.Select(Regex.Escape)) + @")\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// The emulator can't tell whether a game needs a mouse: also those with arrow keys look for one. So it goes by the name and the kind of game.
    /// Adventures before 1990 were played by typing.
    /// </summary>
    internal static bool Clicks(Game g)
    {
        var (title, year) = (g.Fact?.Name is { } n ? n + "|" + g.Title : g.Title, g.Fact?.Year);
        if (title.Contains("Police Quest", StringComparison.OrdinalIgnoreCase) && year < 1991) return false;
        if (Pointed.IsMatch(title)) return true;
        return g.Fact?.Genre switch { "Adventure" => year >= 1990, "Strategy" or "Educational" or "Quiz" or "Board and cards" or "Puzzle" => year >= 1991, _ => false };
    }
}
