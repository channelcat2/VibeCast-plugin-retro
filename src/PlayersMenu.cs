using System.Net.Http;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>Who plays: the controllers here, those of others in the party, and what the party needs while a game is on. One button of the game's menu.</summary>
internal static class PlayersMenu
{
    /// <param name="party">What the host of a party finds about the game.</param>
    public static MenuItem Item(Retro r, GameSystem of, Far.Sharing? sharing, Func<IEnumerable<MenuItem>> party) => new("Players", () => { })
    {
        Icon = MenuIcons.People, Help = "Controllers, and playing with others.",
        Value = () => r.Host.Server.Party is { Members.Count: > 1 } p ? $"Party of {p.Members.Count}" : r.Pads.All.Count == 1 ? "1 controller" : $"{r.Pads.All.Count} controllers",
        Sub = () => Lines(r, of, sharing, party),
    };

    private static IEnumerable<MenuItem> Lines(Retro r, GameSystem of, Far.Sharing? sharing, Func<IEnumerable<MenuItem>> party)
    {
        foreach (var i in GameMenu.Controllers(r, of, sharing)) yield return i;
        var server = r.Host.Server;
        if (server.Me is not { } me) yield break;
        var on = server.Party;
        // The host has more to say: who else plays, and how the game gets to them.
        if (on is { Members.Count: > 1 } && on.Host == me.Id) foreach (var i in party()) yield return i;
        yield return MenuItem.Heading("Party");
        foreach (var i in Invite(r)) yield return i;
        if (on is null) yield break;
        void Go(string how) => Ask(r, new(how), "Couldn't leave the party");
        yield return on.Host == me.Id && on.Members.Count > 1
            ? new("Leave or end party", () => { })
            {
                Icon = MenuIcons.Leave, Help = "Leave while the others continue, or end the party for everyone.", Sub = () =>
                [
                    new("Leave party", () => Go(PartyDo.Leave)) { Icon = MenuIcons.Leave, Help = "The others continue, and one of them becomes the host." },
                    new("End for everyone", () => Go(PartyDo.End)) { Icon = MenuIcons.Stop, Help = "Ends the party and deletes its messages." },
                    new("Cancel", () => { }) { Icon = MenuIcons.Previous },
                ],
            }
            : new(on.Host == me.Id ? "End party" : "Leave party", () => Go(PartyDo.Leave)) { Icon = MenuIcons.Leave, Help = "Your game continues." };
    }

    /// <summary>Asks others on the server to come. Without a party that starts one.</summary>
    public static IEnumerable<MenuItem> Invite(Retro r)
    {
        var server = r.Host.Server;
        if (server.Me is null || !People(server).Any()) yield break;
        yield return new("Invite people", () => { })
        {
            Icon = MenuIcons.Plus, Help = server.Party is null ? "Starts a party. The game is shared with everyone who joins." : "They see the game as soon as they join.",
            Sub = () => People(server).Select(p => new MenuItem(p.Name, () => Ask(r, new(PartyDo.Invite, p.Id), $"Couldn't invite {p.Name}"), Then.Stay)
            {
                Icon = MenuIcons.Person, Value = () => server.Party?.Invited.Contains(p.Id) == true ? "Invited" : p.Online ? "Online" : "Offline",
            }),
        };
    }
    private static IEnumerable<Person> People(IServer s) => s.People.Where(p => p.Id != s.Me?.Id && s.Party?.Members.Contains(p.Id) != true).OrderByDescending(p => p.Online).ThenBy(p => p.Name);

    private static async void Ask(Retro r, PartyAsk ask, string failed)
    {
        try { await r.Host.Server.Ask<ServerState>(HttpMethod.Post, "v1/party", ask); }
        catch (Exception e) when (Shared.IsTrouble(e)) { r.Host.Log($"the party: {e.Message}"); r.Host.Tell(failed, e is ServerRefused ? e.Message : "The VibeCast server isn't responding.", MenuIcons.About); }
    }
}
