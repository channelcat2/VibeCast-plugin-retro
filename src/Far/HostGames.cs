using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using VibeCast.Core;

namespace VibeCast.Retro.Far;

/// <summary>
/// The games of whoever hosts the party. The host's VibeCast tells the server what it has, and those of the others show it in the place of their
/// own games. Only what a game is goes out, not where it lies.
/// </summary>
internal sealed class HostGames : IDisposable
{
    private const int Most = 20_000, MostBytes = 8 << 20;
    /// <summary>One game: its console, checksum, name, size, and how many discs it has.</summary>
    internal sealed record Entry(string C, uint X, string N, long S, int D = 1, bool Cd = false);

    private readonly IPluginHost _host;
    private readonly Library _library;
    private readonly RetroSettings _settings;
    private (byte[] Games, string Hash)? _packed;
    private (string Party, string Hash) _put;
    private string? _shelf, _party, _now;
    private long _since;
    private bool _busy;

    public HostGames(IPluginHost host, Library library, RetroSettings settings)
    {
        (_host, _library, _settings) = (host, library, settings);
        host.Server.Changed += OnServer;
        library.Changed += OnLibrary;
        host.Later(Look);
    }

    /// <summary>What the host has. Empty without a party, for the host, and while nothing is known.</summary>
    public List<Game> Games { get; private set; } = [];
    /// <summary>These are shown, and not one's own.</summary>
    public bool Shown => Games.Count > 0 && !_own;
    private bool _own;
    public string Host => _host.Server.People.FirstOrDefault(p => p.Id == _host.Server.Party?.Host)?.Name ?? "The host";
    /// <summary>Others are shown now. On the thread of the interface.</summary>
    public event Action? Changed;

    public void Show(bool theirs)
    {
        if (_own == !theirs) return;
        _own = !theirs;
        if (Games.Count > 0) Changed?.Invoke();
    }

    /// <summary>From one to the other, for a menu. Null when there is only one.</summary>
    public MenuItem? Turn => Games.Count == 0 ? null : Shown
        ? new("Show my games", () => Show(false)) { Icon = MenuIcons.People, Help = $"You're viewing the games of {Host}, the party host." }
        : new($"Show {Host}'s games", () => Show(true)) { Icon = MenuIcons.People, Help = $"Games that {Host} can start for the party." };

    /// <summary>Puts a game of the host into the queue of the party. The host's VibeCast starts it when its turn comes.</summary>
    public async void Suggest(Game g)
    {
        try
        {
            await _host.Server.Ask<ServerState>(System.Net.Http.HttpMethod.Post, "v1/party", new PartyAsk(PartyDo.Add, Item: new("", PartyItem.Game, g.Id, g.Title, null, "")));
            _host.Tell("Added to queue", g.Title, MenuIcons.Check);
        }
        catch (Exception e) when (Shared.IsTrouble(e)) { _host.Tell($"Couldn't add {g.Title}", e is ServerRefused ? e.Message : "The VibeCast server isn't responding.", MenuIcons.About); }
    }

    /// <summary>
    /// Whoever hosts a party is asked whether a game starts now, for everybody, or waits in the queue. False when there is nothing to ask: without a party,
    /// and for games of one's own that a guest plays alone.
    /// </summary>
    public bool Offer(Game g, Action play, MenuCard? card = null, Then then = Then.Leave)
    {
        if (g.Theirs || _host.Server.Party is not { Shelf: not null } party || party.Host != _host.Server.Me?.Id) return false;
        _host.ShowMenu(Lines, g.Title, card);
        return true;

        IEnumerable<MenuItem> Lines()
        {
            var queue = _host.Server.Party?.Queue ?? [];
            var known = queue.Find(i => i.App == PartyItem.Game && i.Key == g.Id);
            if (known is not null) yield return MenuItem.Heading("Already in the queue");
            yield return new("Play now", play, then) { Icon = MenuIcons.Play, Help = "Opens it for everyone in the party." };
            if (known is null) yield return new("Add to queue", () => Suggest(g)) { Icon = MenuIcons.Plus, Help = "Plays after everything that is in the queue already." };
            else if (queue[0].Id != known.Id) yield return new("Play next", () => ShareMenu.Ask(_host, new(PartyDo.First, known.Id))) { Icon = MenuIcons.Next, Help = "Moves it to the top of the queue." };
        }
    }

    /// <summary>The game of the host that a party's item is. Null when it is not known here.</summary>
    public static string? IdOf(PartyItem item) => item.Key.IndexOf('.') is > 0 and var at ? item.Key[(at + 1)..] : null;
    public static string KeyOf(Game g) => $"{Guid.NewGuid():N}.{g.Id}";

    /// <summary>It was opened just now, so there is time to see how that is done.</summary>
    public bool Fresh(PartyItem item) => _host.Server.Party is { } p && (_now == item.Id ? _since != 0 && Environment.TickCount64 - _since < 6000 : p.Id == _party);

    private void OnServer() => _host.Later(Look);
    private void OnLibrary() => _host.Later(() => { _packed = null; Look(); });

    private void Look()
    {
        var server = _host.Server;
        if (!server.Online && server.Joined) return; // It may be back in a moment.
        var party = server.Party;
        if (party?.Now?.Item.Id is var now && now != _now) (_now, _since) = (now, party is not null && party.Id == _party ? Environment.TickCount64 : 0);
        if (party?.Id != _party) (_party, _own) = (party?.Id, false);
        var host = party is not null && party.Host == server.Me?.Id;
        if (!host) _put = default;
        if (host && party!.Members.Count > 1) _ = Tell(party.Id);
        var shelf = host ? null : party?.Shelf;
        if (shelf == _shelf) return;
        _shelf = shelf;
        if (shelf is not null) { _ = Read(shelf); return; }
        if (Games.Count == 0) return;
        Games = [];
        Changed?.Invoke();
    }

    private async Task Tell(string party)
    {
        if (_busy) return;
        // It goes on when they are found.
        if (!_library.Looked) { if (!_library.Looking && (_settings.Folder is not null || _host.Server.Joined)) _ = _library.Look(_settings.Folder); return; }
        _busy = true;
        try
        {
            var games = _library.Games;
            if (_packed is null)
            {
                var made = await Task.Run(() => Pack(games));
                if (_library.Games != games) return; // Others were found meanwhile.
                _packed = (made, Convert.ToHexString(SHA256.HashData(made)));
            }
            var (all, hash) = _packed.Value;
            if (games.Count == 0 || _put == (party, hash)) return;
            _put = (party, hash);
            using var from = new MemoryStream(all);
            await _host.Server.Write("v1/party/shelf", from);
        }
        catch (Exception e) when (Shared.IsTrouble(e)) { _host.Log($"the party can't see the games here: {e.Message}"); } // An older server.
        finally
        {
            _busy = false;
            if (_packed is null) _host.Later(Look);
        }
    }

    private async Task Read(string shelf)
    {
        List<Game> all;
        try
        {
            using var from = await _host.Server.Read("v1/party/shelf");
            all = await Task.Run(() => Unpack(from));
        }
        catch (Exception e) when (Shared.IsTrouble(e) || e is JsonException or InvalidDataException) { _host.Log($"the games of the host can't be read: {e.Message}"); return; }
        if (_shelf != shelf) return;
        Games = all;
        Changed?.Invoke();
    }

    internal static byte[] Pack(IEnumerable<Game> games)
    {
        var to = new MemoryStream();
        using (var zip = new GZipStream(to, CompressionLevel.Optimal, true))
            JsonSerializer.Serialize(zip, games.Take(Most).Select(g => new Entry(g.Console.Id, g.Crc, g.Fact?.Name ?? (g.Tags.Length > 0 ? $"{g.Title} ({g.Tags})" : g.Title), g.Size, Math.Max(1, g.Discs.Count), g.Cd)));
        return to.ToArray();
    }

    /// <summary>It comes from somebody else, so nothing in it is taken for granted.</summary>
    internal static List<Game> Unpack(Stream from)
    {
        using var zip = new GZipStream(from, CompressionMode.Decompress);
        var (all, part) = (new MemoryStream(), new byte[1 << 16]);
        for (int n; (n = zip.Read(part)) > 0;) { all.Write(part, 0, n); if (all.Length > MostBytes) throw new InvalidDataException("the list is too long"); }
        all.Position = 0;
        var games = new List<Game>();
        foreach (var e in (JsonSerializer.Deserialize<List<Entry?>>(all) ?? []).Take(Most))
        {
            if (e is null || GameSystem.Of(e.C) is not { } console || ServerText.Clean(e.N, 200) is not { } name) continue;
            games.Add(Game.Of($"far/{e.X:x8}", null, e.X, Math.Max(0, e.S), null, e.D > 1 ? [.. Enumerable.Repeat("", Math.Min(e.D, 20))] : null, console, name) is var g && e.Cd && console.Id == Dos.Id ? g with { Theirs = true, Cd = true } : g with { Theirs = true });
        }
        return [.. games.DistinctBy(g => g.Id).OrderBy(g => g.Sort, StringComparer.OrdinalIgnoreCase)];
    }

    public void Dispose() { _host.Server.Changed -= OnServer; _library.Changed -= OnLibrary; }
}
