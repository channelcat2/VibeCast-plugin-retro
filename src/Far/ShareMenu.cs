using System.Net.Http;
using VibeCast.Core;

namespace VibeCast.Retro.Far;

/// <summary>The lines about playing together. The menu of a game has only Party for all of it, which VibeCast puts there.</summary>
internal static class ShareMenu
{
    /// <summary>What the host of a party finds about the game that runs here, in the party's popup: who plays with which controller, and how it gets to the others.</summary>
    /// <param name="now">What is shared, once it is.</param>
    public static IEnumerable<MenuItem> Lines(Retro r, GameSystem console, Func<Sharing?> now, Action share)
    {
        var server = r.Host.Server;
        if (now() is not { } sharing)
        {
            yield return new("Play for everyone", share) { Icon = MenuIcons.Screen, Help = "Shares this game with the party again. They need the Retro games plugin, but not the game." };
            yield return Way(r, console);
            yield break;
        }
        var pads = sharing.Pads;
        yield return MenuItem.Heading("Players and controllers");
        foreach (var p in pads) yield return Of(p, server, sharing, console);
        if (pads.Count == 0) yield return new("No one has joined yet", () => { }, Then.Stay) { Icon = MenuIcons.Person, Help = "Players show here once they have the game on screen." };
        yield return MenuItem.Heading("This game");
        yield return Way(r, console);
        yield return Beside(r, () => { });
    }

    /// <summary>Whether the people are beside the picture. Each decides that for the own screen.</summary>
    public static MenuItem Beside(Retro r, Action changed) => new("Show players", () => { r.Settings.Beside = !r.Settings.Beside; r.Settings.Save(); changed(); }, Then.Stay)
        { Icon = MenuIcons.Person, On = () => r.Settings.Beside, Help = "Shows each player in the lower corners, with a controller that lights up when they press buttons." };

    /// <summary>How a game gets to the others: for whoever hosts a party, wherever that is chosen.</summary>
    public static MenuItem Way(Retro r, GameSystem? console = null) => new(console is null ? "Retro games" : "Sharing", () => { })
    {
        Icon = MenuIcons.Pad, Value = () => Ways[r.Settings.Netplay ? 1 : 0].Name, Help = "How games are shared with the party." + (console is null || Netplay.Knows(console) ? "" : $" The {console.Name} is always streamed."),
        Sub = () => Ways.Select(w => new MenuItem(w.Name, () => r.Netplay(w.Net)) { Radio = true, On = () => r.Settings.Netplay == w.Net, Help = w.Help }),
    };
    public static readonly (string Name, bool Net, string Help)[] Ways =
    [
        ("Streamed", false, "Your PC runs the game and streams video and sound. Works with all games."),
        ("Netplay", true, "Each PC runs the game, for a sharp picture and less input lag. Players without the game get a temporary copy, which is deleted when the party ends. PlayStation 2, GameCube and newer consoles are always streamed."),
    ];

    private static string Name(IServer s, string id) => s.People.FirstOrDefault(p => p.Id == id)?.Name ?? "Someone";

    /// <summary>A controller of somebody who joined.</summary>
    public static MenuItem Of(FarPad p, IServer server, Sharing sharing, GameSystem console)
    {
        var most = Math.Min(5, console.Players);
        string Value() => (p.Player < 0 ? "Watching" : $"Player {p.Player + 1}") + (sharing.HowOf(p.Who) is { Net: true } ? "  ·  netplay" : sharing.DelayOf(p.Who) is > 0 and var ms ? $"  ·  {ms} ms" : "") + (sharing.Directly(p.Who) ? "  ·  direct" : "");
        var why = sharing.HowOf(p.Who) is { Net: false, Why: { } reason } ? $" The game is streamed to them: {reason}." : "";
        // From looking on through every player, and around.
        void Move(int way) => sharing.Seat(p, (p.Player + 1 + way + most + 1) % (most + 1) - 1);
        return new(Name(server, p.Person), () => Move(1), Then.Stay) { Icon = MenuIcons.Pad, Value = Value, Adjust = Move, Help = why.Length > 0 ? $"Left and Right change the player.{why}" : $"{p.Title}. Left and Right change the player.{(sharing.DelayOf(p.Who) > 0 && sharing.HowOf(p.Who) is not { Net: true } ? " The time shown is their input lag." : "")}{(sharing.Directly(p.Who) ? " They are on your network, so the game goes to them directly." : "")}" };
    }

    public static async void Ask(Retro r, PartyAsk ask)
    {
        try { await r.Host.Server.Ask<ServerState>(HttpMethod.Post, "v1/party", ask); }
        catch (Exception e) when (Shared.IsTrouble(e)) { r.Host.Log($"the party: {e.Message}"); }
    }
}
