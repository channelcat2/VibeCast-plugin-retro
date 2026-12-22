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
            return new("Play together", () => { }, Then.Stay) { Icon = MenuIcons.People, Value = () => $"{Name(server, p.Host)} is the host", Help = "Only the host of the party puts something on for everybody. They can make you the host in the menu Party." };
        if (now() is null) return new("Play together", share)
        {
            Icon = MenuIcons.People, Value = () => server.Party is { Members.Count: > 1 } party ? $"{party.Members.Count} people" : "",
            Help = "The others in your party see and hear this game and can play along, each at home. They need the app Retro games, but not the game.",
        };
        return new("Play together", () => { }) { Icon = MenuIcons.People, Value = () => now() is { } s ? s.People.Count switch { 0 => "Nobody yet", 1 => "1 person", var n => $"{n} people" } : "Off", Sub = () => Lines(r, console, now, stop) };
    }

    /// <summary>Whether the people are beside the picture. Each decides that for the own screen.</summary>
    public static MenuItem Beside(Retro r, Action changed) => new("People beside the game", () => { r.Settings.Beside = !r.Settings.Beside; r.Settings.Save(); changed(); }, Then.Stay)
        { Icon = MenuIcons.Person, On = () => r.Settings.Beside, Help = "Everybody's icon at the sides of the picture, with a controller that lights up as they press its buttons." };

    /// <summary>How a game gets to the others: for whoever hosts a party, wherever that is chosen.</summary>
    public static MenuItem Way(Retro r, GameSystem? console = null) => new("Retro games", () => { })
    {
        Icon = MenuIcons.Pad, Value = () => Ways[r.Settings.Netplay ? 1 : 0].Name, Help = "How a game you open gets to the others." + (console is null || Netplay.Knows(console) ? "" : $" The {console.Name} is always streamed."),
        Sub = () => Ways.Select(w => new MenuItem(w.Name, () => r.Netplay(w.Net)) { Radio = true, On = () => r.Settings.Netplay == w.Net, Help = w.Help }),
    };
    public static readonly (string Name, bool Net, string Help)[] Ways =
    [
        ("Streamed", false, "Your PC runs the game and sends picture and sound. Works for every game, and the others don't need it."),
        ("Netplay", true, "Everybody's PC runs the game and only the buttons are sent: a sharp picture, and one's own buttons work at once. Whoever doesn't have the game gets a copy from you while they watch, which is removed when the party is over. Consoles from the PlayStation 2 and GameCube on are always streamed."),
    ];

    private static string Name(IServer s, string id) => s.People.FirstOrDefault(p => p.Id == id)?.Name ?? "Somebody";

    private static IEnumerable<MenuItem> Lines(Retro r, GameSystem console, Func<Sharing?> now, Action stop)
    {
        if (now() is not { } sharing) yield break;
        var server = r.Host.Server;
        var pads = sharing.Pads;
        if (pads.Count > 0) yield return MenuItem.Heading("Who plays with which controller");
        foreach (var p in pads) yield return Of(p, server, sharing, console);
        var here = sharing.People;
        var others = server.People.Where(p => p.Id != server.Me?.Id && !here.Contains(p.Id)).OrderByDescending(p => p.Online).ThenBy(p => p.Name).ToList();
        if (others.Count > 0) yield return MenuItem.Heading("Invite");
        foreach (var p in others)
        {
            var inside = server.Party?.Members.Contains(p.Id) == true;
            yield return new(p.Name, () => { if (!inside) Ask(r, new(PartyDo.Invite, p.Id)); }, Then.Stay)
            {
                Icon = MenuIcons.Person, Help = inside ? "They are in the party, but not in this game yet." : $"{p.Name} is asked whether to join.",
                Value = () => inside ? "In the party" : server.Party?.Invited.Contains(p.Id) == true ? "Invited" : p.Online ? "Here now" : "Away",
            };
        }
        if (others.Count == 0 && pads.Count == 0) yield return new("Nobody else yet", () => { }, Then.Stay) { Icon = MenuIcons.Person, Help = "Let others in to your server first: Settings, VibeCast, Server, Invite somebody." };
        yield return MenuItem.Heading("This game");
        yield return Way(r, console);
        yield return Beside(r, () => { });
        yield return new("Stop playing together", stop) { Icon = MenuIcons.Stop, Help = "The game goes on here, for you alone. The party stays." };
        if (server.Party is { Members.Count: > 1 } party && party.Host == server.Me?.Id)
            yield return new("End the party for everybody", () => { stop(); Ask(r, new(PartyDo.End)); }) { Icon = MenuIcons.Leave, Help = "Nobody is in it any more. The game goes on here, for you alone." };
        else if (server.Party is not null) yield return new("Leave the party", () => { stop(); Ask(r, new(PartyDo.Leave)); }) { Icon = MenuIcons.Leave, Help = "The game goes on here, for you alone." };
    }

    /// <summary>A controller of somebody who joined.</summary>
    public static MenuItem Of(FarPad p, IServer server, Sharing sharing, GameSystem console)
    {
        var most = Math.Min(5, console.Players);
        string Value() => (p.Player < 0 ? "Looks on" : $"Player {p.Player + 1}") + (sharing.HowOf(p.Who) is { Net: true } ? "  ·  netplay" : sharing.DelayOf(p.Who) is > 0 and var ms ? $"  ·  {ms} ms" : "");
        var why = sharing.HowOf(p.Who) is { Net: false, Why: { } reason } ? $" It is streamed to them. Their VibeCast says: {reason}." : "";
        // From looking on through every player, and around.
        void Move(int way) => sharing.Seat(p, (p.Player + 1 + way + most + 1) % (most + 1) - 1);
        return new(Name(server, p.Person), () => Move(1), Then.Stay) { Icon = MenuIcons.Pad, Value = Value, Adjust = Move, Help = why.Length > 0 ? $"Left and Right choose which player they are.{why}" : $"{p.Title}. Left and Right choose which player they are.{(sharing.DelayOf(p.Who) > 0 && sharing.HowOf(p.Who) is not { Net: true } ? " The time is how long their buttons take to be seen." : "")}" };
    }

    public static async void Ask(Retro r, PartyAsk ask)
    {
        try { await r.Host.Server.Ask<ServerState>(HttpMethod.Post, "v1/party", ask); }
        catch (Exception e) when (Shared.IsTrouble(e)) { r.Host.Log($"the party: {e.Message}"); }
    }
}
