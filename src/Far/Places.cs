using VibeCast.Core;

namespace VibeCast.Retro.Far;

/// <summary>
/// The controllers at one PC, numbered for one game: the first is 0, also when it is no longer player 1 here. One that falls asleep leaves
/// its number free and has it again when it comes back.
/// </summary>
internal sealed class Slots
{
    private readonly List<int> _all = [];
    public int Count => _all.Count;
    /// <param name="here">The players of the controllers that are here, as <see cref="Pad.Player"/> counts them.</param>
    public void See(IEnumerable<int> here)
    {
        foreach (var p in here.Where(p => p >= 0).Order()) if (!_all.Contains(p) && _all.Count < Msg.MostPads) _all.Add(p);
    }
    /// <summary>The number of a controller, or -1.</summary>
    public int Of(int player) => _all.IndexOf(player);
    /// <summary>The player here that has this number, or -1.</summary>
    public int At(int index) => index >= 0 && index < _all.Count ? _all[index] : -1;
}

/// <summary>From the order of the party to the players of a game.</summary>
internal static class Places
{
    /// <summary>How many controllers at one PC can have a place.</summary>
    public const int MostAtOne = 8;

    /// <summary>Which player somebody is on a console for so many, or -1 to only watch.</summary>
    /// <param name="at">The place in the party's order.</param>
    public static int Player(int? at, int most) => at is >= 0 and var n && n < most ? n : -1;

    /// <summary>Where Left or Right takes somebody: from only watching through every place, and around.</summary>
    public static int Next(IReadOnlyList<PartySeat> order, int at, int way)
    {
        var last = order.Select(s => s.Player).DefaultIfEmpty(-1).Max() + (at < 0 ? 1 : 0);
        return (at + 1 + way + last + 2) % (last + 2) - 1;
    }

    /// <summary>The order once somebody has this place, as the server makes it: the others move along.</summary>
    public static List<PartySeat> Moved(IReadOnlyList<PartySeat> order, string person, int index, int at)
    {
        var from = order.FirstOrDefault(s => s.Person == person && s.Index == index)?.Player ?? -1;
        int Along(int p) { if (p < 0) return p; if (from >= 0 && p > from) p--; return at >= 0 && p >= at ? p + 1 : p; }
        return [.. order.Select(s => s with { Player = s.Person == person && s.Index == index ? at : Along(s.Player) })];
    }
}
