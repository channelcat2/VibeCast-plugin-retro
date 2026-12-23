using System.Net.Http;
using VibeCast.Core;

namespace VibeCast.Retro.Far;

/// <summary>The lines about playing together, in the menu of whoever runs the game.</summary>
internal static class ShareMenu
{
    /// <summary>Null without a server, or before somebody has said who they are there.</summary>
    /// <param name="now">What is shared, once it is.</param>
    public static MenuItem? For(Retro r, GameSystem console, Func<Sharing?> now, Action share, Action stop)
    {
        if (r.Host.Server is not { Online: true, Me: { } me } server) return null;
        if (now() is null && server.Party is { } p && p.Host != me.Id)
            return new("Play together", () => { }, Then.Stay) { Icon = MenuIcons.People, Value = () => $"{Name(server, p.Host)} is the host", Help = "Only the host can start games for the party. The host can make you host in Party." };
        if (now() is null) return new("Play together", share)
        {
            Icon = MenuIcons.People, Value = () => server.Party is { Members.Count: > 1 } party ? $"{party.Members.Count} people" : "",
            Help = "Others in your party can watch and play this game from home. They need the Retro games plugin, but not the game.",
        };
        return new("Play together", () => { }) { Icon = MenuIcons.People, Value = () => now() is { } s ? s.People.Count switch { 0 => "No one yet", 1 => "1 person", var n => $"{n} people" } : "Off", Sub = () => Lines(r, console, now, stop) };
    }

    /// <summary>Whether the people are beside the picture. Each decides that for the own screen.</summary>
    public static MenuItem Beside(Retro r, Action changed) => new("Show players", () => { r.Settings.Beside = !r.Settings.Beside; r.Settings.Save(); changed(); }, Then.Stay)
        { Icon = MenuIcons.Person, On = () => r.Settings.Beside, Help = "Shows each player in the lower corners, with a controller that lights up when they press buttons." };

    /// <summary>How a game gets to the others: for whoever hosts a party, wherever that is chosen.</summary>
    public static MenuItem Way(Retro r, GameSystem? console = null) => new("Retro games", () => { })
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

    private static IEnumerable<MenuItem> Lines(Retro r, GameSystem console, Func<Sharing?> now, Action stop)
    {
        if (now() is not { } sharing) yield break;
        var server = r.Host.Server;
        var pads = sharing.Pads;
        if (pads.Count > 0) yield return MenuItem.Heading("Players and controllers");
        foreach (var p in pads) yield return Of(p, server, sharing, console);
        var here = sharing.People;
        var others = server.People.Where(p => p.Id != server.Me?.Id && !here.Contains(p.Id)).OrderByDescending(p => p.Online).ThenBy(p => p.Name).ToList();
        if (others.Count > 0) yield return MenuItem.Heading("Invite");
        foreach (var p in others)
        {
            var inside = server.Party?.Members.Contains(p.Id) == true;
            yield return new(p.Name, () => { if (!inside) Ask(r, new(PartyDo.Invite, p.Id)); }, Then.Stay)
            {
                Icon = MenuIcons.Person, Help = inside ? "In the party, but not in this game yet." : $"Sends {p.Name} an invitation.",
                Value = () => inside ? "In the party" : server.Party?.Invited.Contains(p.Id) == true ? "Invited" : p.Online ? "Online" : "Offline",
            };
        }
        if (others.Count == 0 && pads.Count == 0) yield return new("No one else yet", () => { }, Then.Stay) { Icon = MenuIcons.Person, Help = "First invite people to your server in Settings > VibeCast > Server > Invite people." };
        yield return MenuItem.Heading("This game");
        yield return Way(r, console);
        yield return Beside(r, () => { });
        yield return new("Stop playing together", stop) { Icon = MenuIcons.Stop, Help = "You keep playing alone. The party stays open." };
        if (server.Party is { Members.Count: > 1 } party && party.Host == server.Me?.Id)
            yield return new("End party for everyone", () => { stop(); Ask(r, new(PartyDo.End)); }) { Icon = MenuIcons.Leave, Help = "Ends the party. You keep playing alone." };
        else if (server.Party is not null) yield return new("Leave party", () => { stop(); Ask(r, new(PartyDo.Leave)); }) { Icon = MenuIcons.Leave, Help = "You keep playing alone." };
    }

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
