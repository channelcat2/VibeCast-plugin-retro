using System.Net.WebSockets;
using VibeCast.Core;
using VibeCast.Retro;
using VibeCast.Retro.Far;
using Xunit;

namespace VibeCast.Retro.Tests;

/// <summary>The players of a shared game come from the order of the party.</summary>
public sealed class PlacesTests
{
    private static readonly Person Ann = new("ann", "Ann", "fox", 0) { Online = true };

    private static Party Of(params PartySeat[] seats) => new("p", "ann", [.. seats.Select(s => s.Person).Distinct()], [], [], null, false) { Players = [.. seats] };

    /// <summary>A shared game at Ann's, with these controllers.</summary>
    private sealed class Table : IDisposable
    {
        public FarTests.Near Near { get; }
        public Sharing Sharing { get; }
        public List<int> Pads { get; }
        private readonly CancellationTokenSource _stop = new(15_000);

        public Table(GameSystem console, Party? party, params int[] pads)
        {
            Pads = [.. pads];
            Near = new() { Me = Ann, Party = party };
            Sharing = new(Near, new Game("a", "", null, 0, 0) { Title = "A game", Console = console }, "key", true, id => id, () => Pads.ToArray(), _ => { });
            while (Near.Other is null) Thread.Sleep(5);
            _ = Task.Run(async () => { var b = new byte[1 << 20]; while (!_stop.IsCancellationRequested) await Near.Other!.ReceiveAsync(b.AsMemory(), _stop.Token); });
        }
        public void Say(params byte[] m) => Near.Other!.SendAsync(m, WebSocketMessageType.Binary, true, _stop.Token).GetAwaiter().GetResult();
        public void Comes(byte number, string person) => Say([Msg.Server, Msg.Came, number, .. System.Text.Encoding.UTF8.GetBytes(person)]);
        public void Joins(byte number, string who, params string[] pads) => Say([number, .. Msg.Say(Msg.Joins, new Hello(who, [.. pads]))]);
        public void Until(Func<bool> so) { while (!so()) { _stop.Token.ThrowIfCancellationRequested(); Thread.Sleep(5); } }
        /// <summary>Such as "ann1 ben2 cat-".</summary>
        public string Who => string.Join(' ', Sharing.Sides.Select(s => s.Person + (s.Player < 0 ? "-" : s.Player + 1)));
        public string Asked => string.Join(' ', Near.Asked.Select(a => $"{a.Do}:{a.Id}{(a.Do == PartyDo.Seat ? "@" + a.At : a.On ? "+" : "-")}"));
        public void Dispose() { Sharing.Dispose(); _stop.Cancel(); }
    }

    [Fact]
    public void Whoever_runs_the_game_is_who_they_are_in_the_party()
    {
        using var t = new Table(GameSystem.Snes, Of(new("ben", 0, 0), new("ann", 0, 1), new("cat", 0, 2)), 0);
        Assert.Equal((1, 1, -1), (t.Sharing.Mine(0), t.Sharing.Keys, t.Sharing.Mine(1)));
        t.Comes(3, "cat"); // Who comes first changes nothing.
        t.Joins(3, "c1", "A pad");
        t.Comes(4, "ben");
        t.Joins(4, "b1", "A pad");
        t.Until(() => t.Who == "ben1 ann2 cat3");
        t.Near.Party = Of(new("cat", 0, 0), new("ben", 0, 1), new("ann", 0, -1));
        Assert.Equal("cat1 ben2 ann-", t.Who);
        Assert.Equal((-1, -1), (t.Sharing.Mine(0), t.Sharing.Keys));
        t.Near.Party = null; // The server is away, and nothing changes for the game.
        Assert.Equal("cat1 ben2 ann-", t.Who);
        Assert.Empty(t.Near.Asked);
    }

    [Fact]
    public void On_a_console_for_two_the_first_two_play()
    {
        var two = GameSystem.All.First(s => s.Players == 2);
        using var t = new Table(two, Of(new("ben", 0, 0), new("cat", 0, 1), new("ann", 0, 2)), 0);
        t.Comes(3, "cat");
        t.Joins(3, "c1", "A pad");
        t.Comes(4, "ben");
        t.Joins(4, "b1", "A pad");
        t.Until(() => t.Who == "ben1 cat2 ann-");
        Assert.Equal(["ben", "cat", "ann"], t.Sharing.Row.Select(r => r.Person));
        Assert.Equal("P3  ·  watching", ShareMenu.PlaceSaid(t.Sharing.PlaceOf("ann", 0), 2));
    }

    [Fact]
    public void On_a_console_for_one_whoever_runs_the_game_plays()
    {
        using var t = new Table(GameSystem.All.First(s => s.Id == "gb"), Of(new("ben", 0, 0), new("ann", 0, 1)), 0);
        t.Comes(4, "ben");
        t.Joins(4, "b1", "A pad");
        t.Until(() => t.Who == "ann1 ben-");
        Assert.False(t.Sharing.Ordered);
        t.Sharing.Seat(t.Sharing.Pads[0], 0); // For this game only.
        t.Near.Party = Of(new("ann", 0, 0), new("ben", 0, 1));
        Assert.Equal("ann1 ben1", t.Who);
        Assert.Empty(t.Near.Asked);
    }

    [Fact]
    public void More_controllers_at_one_PC_have_places_of_their_own_also_while_they_are_asleep()
    {
        using var t = new Table(GameSystem.Snes, Of(new("ann", 0, 0), new("ben", 0, 1)), 0, 1);
        t.Until(() => t.Asked == "pad:ann/1+");
        t.Comes(4, "ben");
        t.Joins(4, "b1", "A pad", "Another");
        t.Until(() => t.Asked == "pad:ann/1+ pad:ben/1+");
        t.Near.Party = Of(new("ann", 0, 0), new("ben", 0, 1), new("ann", 1, 2), new("ben", 1, 3));
        Assert.Equal("ann1 ben2 ann3 ben4", t.Who);
        // The first of both falls asleep, and the second is still who it was.
        t.Pads.Remove(0);
        t.Sharing.Settle();
        t.Joins(4, "b1", "", "Another");
        t.Until(() => t.Who == "ann3 ben4");
        Assert.Equal(2, t.Sharing.Mine(1));
        Assert.Equal("pad:ann/1+ pad:ben/1+", t.Asked);
        t.Joins(4, "b1", "A pad", "");
        t.Until(() => t.Asked.EndsWith("pad:ben/1-"));
        Assert.Equal("ben2 ann3", t.Who);
    }

    [Fact]
    public void Controllers_are_told_of_also_when_somebody_else_hosts_the_party()
    {
        var party = Of(new("ann", 0, 0), new("ben", 0, 1));
        using var t = new Table(GameSystem.Snes, party, 0);
        t.Near.Party = party with { Host = "ben" };
        t.Pads.Add(1);
        t.Sharing.Settle();
        t.Until(() => t.Asked == "pad:ann/1+");
        // An older server didn't listen then, so it hears it again from the host of the party.
        t.Near.Party = party;
        t.Until(() => t.Asked == "pad:ann/1+ pad:ann/1+");
    }

    [Fact]
    public void Two_PCs_of_one_person_are_two_places()
    {
        using var t = new Table(GameSystem.Snes, Of(new("ann", 0, 0), new("ben", 0, 1)), 0);
        t.Comes(4, "ben");
        t.Joins(4, "b1", "A pad");
        t.Comes(5, "ben");
        t.Joins(5, "b2", "A pad");
        t.Until(() => t.Asked == "pad:ben/1+");
        // The first is gone, so the other is Ben now.
        t.Say(Msg.Server, Msg.Left, 4);
        t.Until(() => t.Sharing.Pads.Count == 1 && t.Sharing.Pads[0].Place == 0);
        Assert.Equal("ann1 ben2", t.Who);
    }

    [Fact]
    public void Left_and_Right_move_somebody_for_the_whole_party()
    {
        using var t = new Table(GameSystem.Snes, Of(new("ann", 0, 0), new("ben", 0, 1), new("cat", 0, -1)), 0);
        string Now() => string.Join(' ', new[] { "ann", "ben", "cat" }.Select(p => t.Sharing.PlaceOf(p, 0)));
        t.Sharing.Move("ann", 0, 1); // It counts at once.
        Assert.Equal(("1 0 -1", 1), (Now(), t.Sharing.Keys));
        t.Sharing.Move("ann", 0, 1);
        Assert.Equal(("-1 0 -1", -1), (Now(), t.Sharing.Keys));
        t.Sharing.Move("cat", 0, -1);
        Assert.Equal("-1 0 1", Now());
        t.Sharing.Move("ann", 0, 1);
        Assert.Equal("0 1 2", Now());
        t.Sharing.Move("cat", 0, -1);
        Assert.Equal("0 2 1", Now());
        t.Until(() => t.Asked == "seat:ann@1 seat:ann@-1 seat:cat@1 seat:ann@0 seat:cat@1");
    }

    [Fact]
    public void An_older_server_knows_no_order_and_each_game_gives_out_its_players()
    {
        using var t = new Table(GameSystem.Snes, Of() with { Members = ["ann", "ben"], Players = null }, 0, 1);
        Assert.Equal((0, 1), (t.Sharing.Mine(0), t.Sharing.Mine(1)));
        t.Comes(4, "ben");
        t.Joins(4, "b1", "A pad");
        t.Until(() => t.Who == "ann1 ann2 ben3");
        t.Sharing.Seat(t.Sharing.Pads[0], 0);
        Assert.Equal("ann1 ben1 ann2", t.Who);
        Assert.Empty(t.Near.Asked);
    }
}
