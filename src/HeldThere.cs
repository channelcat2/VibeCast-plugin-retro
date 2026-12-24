using System.Globalization;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>
/// How somebody in the party holds a box, a cartridge or a manual, as those who follow them are told it. Only where it is meant to be: their own room or page
/// brings it there, as after a press of their own, so it moves just as smoothly and is as sharp.
/// </summary>
/// <param name="What">What was asked for first, which is where it goes back to.</param>
internal sealed record HeldThere(Wish What, bool Reading, bool Loose, bool Open, bool Slid, bool Near, int Quarter, int Spin, int Tilt, int X, int Y, int Leaf)
{
    private const string Held = "held=", Look = "look=";
    private const int MostTurns = 4000, MostLeaves = 5000;

    public static HeldThere Of(Holding h) => new(h.What, h.Reading, h.Loose, h.Open, h.Slid, h.Near, h.Quarter, h.Spin, h.Tilt, h.X, h.Y, h.Leaf);

    /// <summary>The place that goes out: the console, and behind it what is held and how the room looks. Older versions of this app know only the console.</summary>
    public static string Place(string console, HeldThere? held, string? look = null)
    {
        var all = console;
        if (held is { } h)
        {
            int[] n = [(int)h.What, h.Reading ? 1 : 0, h.Loose ? 1 : 0, h.Open ? 1 : 0, h.Slid ? 1 : 0, h.Near ? 1 : 0, h.Quarter, h.Spin, h.Tilt, h.X, h.Y, h.Leaf];
            all += " " + Held + string.Join(',', n.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        }
        return look is null ? all : $"{all} {Look}{look}";
    }

    public static string? Console(string? place) => place?.Split(' ')[0];
    public static string? LookOf(string? place) => place?.Split(' ').FirstOrDefault(p => p.StartsWith(Look, StringComparison.Ordinal))?[Look.Length..];

    /// <summary>What is held there. Null when nothing is, and for what makes no sense, for it comes from somebody else.</summary>
    public static HeldThere? Read(string? place)
    {
        if (place?.Split(' ').FirstOrDefault(p => p.StartsWith(Held, StringComparison.Ordinal)) is not { } part) return null;
        var n = new List<int>();
        foreach (var s in part[Held.Length..].Split(',')) if (int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var i)) n.Add(i); else return null;
        if (n.Count != 12 || !Enum.IsDefined((Wish)n[0]) || n.Skip(1).Take(5).Any(i => i is not (0 or 1))) return null;
        if (n[6] is < -MostTurns or > MostTurns || n[7] is < -MostTurns or > MostTurns || n[8] is < -2 or > 2 || n[9] is < -1 or > 1 || n[10] is < -1 or > 1 || n[11] is < 0 or > MostLeaves) return null;
        return new((Wish)n[0], n[1] == 1, n[2] == 1, n[3] == 1, n[4] == 1, n[5] == 1, n[6], n[7], n[8], n[9], n[10], n[11]);
    }
}

/// <summary>
/// Tells the party what is in focus, at once, and when it changes fast only so often. The last one always goes out: the server drops what comes too
/// quickly, and the others would stay at the page before.
/// </summary>
internal sealed class Teller(Action<Browsing?> say)
{
    private const int Between = 170;
    private Browsing? _now;
    private long _said = -Between;
    private bool _waits, _ends;

    public async void Say(Browsing? now)
    {
        _now = now;
        if (_ends || _waits) return;
        var wait = (int)(_said + Between - Environment.TickCount64);
        if (wait > 0)
        {
            _waits = true;
            await Task.Delay(wait);
            _waits = false;
            if (_ends) return;
        }
        _said = Environment.TickCount64;
        say(_now);
    }

    /// <summary>The page goes, with this as the last word.</summary>
    public void End(Browsing? last) { _ends = true; say(last); }
}
