using System.Net.Http;
using VibeCast.Core;

namespace VibeCast.Retro.Far;

/// <summary>The lines about playing together. The menu of a game has only Party for all of it, which VibeCast puts there.</summary>
internal static class ShareMenu
{
    /// <summary>What the host of a party finds about the game that runs here, in the party's popup: who plays with which controller, and how it gets to the others.</summary>
    /// <param name="now">What is shared, once it is.</param>
    public static IEnumerable<MenuItem> Lines(Retro r, GameSystem console, Func<Sharing?> now, Action share, Func<HostSide?> hands)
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
        if (sharing.Ordered) foreach (var (person, index, pad) in sharing.Row) yield return InOrder(person, index, pad, r, sharing, console);
        else foreach (var p in pads) yield return Of(p, server, sharing, console);
        if (pads.Count == 0) yield return new("No one has joined yet", () => { }, Then.Stay) { Icon = MenuIcons.Person, Help = "Players show here once they have the game on screen." };
        yield return MenuItem.Heading("This game");
        yield return Way(r, console);
        if (!r.Settings.Netplay && Over.Knows(console))
        {
            yield return new("Let players take over", () => r.TakeOver(!r.Settings.TakeOver), Then.Stay) { Icon = MenuIcons.Pad, On = () => r.Settings.TakeOver, Help = "Players can run the game on their own PC when it's their turn, for less input lag. Everyone else sees their stream. You can take it back at any time." };
            if (hands() is { } h && (r.Settings.TakeOver || h.Stand != Stand.Here)) yield return Runs(r, sharing, h);
        }
        yield return Beside(r, () => { });
    }

    /// <summary>Whose PC runs the game. The party's host can give it to anybody who is there, and take it back.</summary>
    private static MenuItem Runs(Retro r, Sharing sharing, HostSide hands) => new("Game runs on", () => { })
    {
        Icon = MenuIcons.Screen, Help = "Hand the game to the player whose turn it is. Their buttons then have almost no input lag.",
        Value = () => hands.Stand switch { Stand.Here => "Your PC", Stand.Away => $"{Name(r.Host.Server, hands.Person ?? "")}'s PC", _ => "Switching" },
        Sub = () =>
        [
            new("Your PC", hands.Back, Then.Close) { Radio = true, On = () => hands.Stand == Stand.Here, Help = "The game continues on your PC." },
            .. sharing.Others.Select(o => new MenuItem($"{Name(r.Host.Server, o.Person)}'s PC", () => { if (hands.Number != o.Number) hands.Offer(o.Number); }, Then.Close) { Radio = true, On = () => hands.Number == o.Number, Help = "The game continues on their PC. If they don't have it, they get a temporary copy first." }),
        ],
    };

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
        ("Netplay", true, "Each PC runs the game, for a sharp picture and less input lag. Players without the game get a temporary copy, which is deleted when the party ends. PlayStation 2, GameCube, Wii and newer consoles are always streamed."),
    ];

    private static string Name(IServer s, string id) => s.People.FirstOrDefault(p => p.Id == id)?.Name ?? "Someone";

    /// <summary>Somebody's place in the party's order, whoever runs the game included.</summary>
    private static MenuItem InOrder(string person, int index, FarPad? pad, Retro r, Sharing sharing, GameSystem console)
    {
        var (server, most) = (r.Host.Server, Math.Min(5, console.Players));
        var name = pad is null ? "You" : Name(server, person);
        string Value() => PlaceSaid(sharing.PlaceOf(person, index), most) + (pad is null ? "" : How(pad, sharing));
        var help = pad is null ? r.Pads.All.FirstOrDefault(p => sharing.SlotOf(p.Player) == index)?.Title ?? "Keyboard or remote" : pad.Title;
        return new(index > 0 ? $"{name} ({index + 1})" : name, () => sharing.Move(person, index, 1), Then.Stay)
        {
            Icon = MenuIcons.Pad, Value = Value, Adjust = way => sharing.Move(person, index, way),
            Help = $"{help}. Left and Right change the player, for all games of this party.{(pad is null ? "" : About(pad, sharing))}",
        };
    }
    /// <summary>What a place in the order is on a console for so many.</summary>
    internal static string PlaceSaid(int at, int most) => at < 0 ? "Watching" : at < most ? $"Player {at + 1}" : $"P{at + 1}  ·  watching";
    private static string How(FarPad p, Sharing sharing) =>
        (sharing.HowOf(p.Who) is { Net: true } ? "  ·  netplay" : sharing.DelayOf(p.Who) is > 0 and var ms ? $"  ·  {ms} ms" : "") + (sharing.Directly(p.Who) ? "  ·  direct" : "");
    private static string About(FarPad p, Sharing sharing) => sharing.HowOf(p.Who) is { Net: false, Why: { } reason } ? $" The game is streamed to them: {reason}."
        : (sharing.DelayOf(p.Who) > 0 && sharing.HowOf(p.Who) is not { Net: true } ? " The time shown is their input lag." : "") + (sharing.Directly(p.Who) ? " They are on your network, so the game goes to them directly." : "");

    /// <summary>A controller of somebody who joined, with an older server or on a console for one.</summary>
    public static MenuItem Of(FarPad p, IServer server, Sharing sharing, GameSystem console)
    {
        var most = Math.Min(5, console.Players);
        string Value() => PlaceSaid(p.Player, most) + How(p, sharing);
        // From looking on through every player, and around.
        void Move(int way) => sharing.Seat(p, (p.Player + 1 + way + most + 1) % (most + 1) - 1);
        return new(Name(server, p.Person), () => Move(1), Then.Stay) { Icon = MenuIcons.Pad, Value = Value, Adjust = Move, Help = $"{p.Title}. Left and Right change the player.{About(p, sharing)}" };
    }

    public static void Ask(Retro r, PartyAsk ask) => Ask(r.Host, ask);
    public static async void Ask(IPluginHost host, PartyAsk ask)
    {
        try { await host.Server.Ask<ServerState>(HttpMethod.Post, "v1/party", ask); }
        catch (Exception e) when (Shared.IsTrouble(e)) { host.Log($"the party: {e.Message}"); }
    }
}
