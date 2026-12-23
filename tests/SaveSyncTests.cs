using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using VibeCast.Core;
using Xunit;

namespace VibeCast.Retro.Tests;

public sealed class SaveSyncTests : IDisposable
{
    /// <summary>What the server keeps, for all who use it.</summary>
    private sealed class Attic
    {
        public Dictionary<string, (SharedSave Save, byte[] What)> All { get; } = [];
        public List<Desk> Desks { get; } = [];
        public int Reads;
        public string Names(string set) => string.Join(' ', All.Keys.Where(k => k.StartsWith(set + "/")).Select(k => k.Split('/')[2]).Order(StringComparer.Ordinal));
    }

    /// <summary>One VibeCast that is connected to it.</summary>
    private sealed class Desk(Attic attic, string who) : IServer
    {
        public void Browses(Browsing? now) { }
        public Browsing? BrowsingOf(string person) => null;
        public event Action<string>? BrowsingChanged { add { } remove { } }
        public bool Joined => true;
        public bool Online { get; set; } = true;
        public bool Old { get; set; }
        public string? Id => "ABCD";
        public string Title => "Attic";
        public Person? Me => People.FirstOrDefault(p => p.Id == who);
        /// <summary>Somebody else is here now, or nobody.</summary>
        public void Now(string person) { who = person; Changed?.Invoke(); }
        /// <summary>Happens before the server answers what it has.</summary>
        public Action? Asked { get; set; }
        public IReadOnlyList<Person> People { get; } = [new("ann", "Ann", "fox", 0), new("ben", "Ben", "bear", 1)];
        public Party? Party => null;
        public event Action? Changed;
        public event Action<Live>? Heard { add { } remove { } }
        public void Turn(bool online) { Online = online; Changed?.Invoke(); }
        public void Say(Live message) { }
        private string Key(string path) { var p = path.Split('?')[0].Split('/'); return $"{(p[2] == "all" ? "all" : who)}/{p[3]}/{(p.Length > 4 ? p[4] : "")}"; }
        private static string Of(string path, string name) => path.Split('?', '&').FirstOrDefault(p => p.StartsWith(name + "="))?[(name.Length + 1)..] ?? "";
        private void Ready() { if (!Online) throw new HttpRequestException("away"); if (Old) throw new ServerRefused(HttpStatusCode.NotFound, ""); }
        public Task<T> Ask<T>(HttpMethod how, string path, object? body, CancellationToken ct)
        {
            Ready();
            if (Asked is { } asked) { Asked = null; asked(); }
            var key = Key(path);
            if (how != HttpMethod.Delete) return Task.FromResult((T)(object)attic.All.Where(a => a.Key.StartsWith(key)).Select(a => a.Value.Save).ToList());
            if (attic.All.TryGetValue(key, out var was) && was.Save.Rev != Of(path, "had")) throw new ServerRefused(HttpStatusCode.Conflict, "");
            attic.All.Remove(key);
            return Task.FromResult<T>(default!);
        }
        public Task<Stream> Read(string path, long from, long? count, CancellationToken ct) { Ready(); attic.Reads++; return Task.FromResult<Stream>(new MemoryStream(attic.All[Key(path)].What)); }
        public async Task Write(string path, Stream from, CancellationToken ct)
        {
            Ready();
            var all = new MemoryStream();
            await from.CopyToAsync(all, ct);
            var key = Key(path);
            if ((attic.All.TryGetValue(key, out var was) ? was.Save.Rev : "") is var rev && rev != Of(path, "rev") && rev != Of(path, "had")) throw new ServerRefused(HttpStatusCode.Conflict, "");
            attic.All[key] = (new(key.Split('/')[2], Of(path, "rev"), all.Length, long.Parse(Of(path, "time")), Me!.Name, Of(path, "note") is { Length: > 0 } n ? n : null), all.ToArray());
        }
        public Task<WebSocket> Open(string path, CancellationToken ct) => throw new NotSupportedException();
    }

    private readonly string _folder = Directory.CreateTempSubdirectory("retro-saves").FullName;
    private readonly Attic _attic = new();
    private readonly List<SaveSync> _all = [];
    private readonly Game _game = Game.Of("x.sfc", null, 7, 1);
    public void Dispose() { foreach (var s in _all) s.Dispose(); Directory.Delete(_folder, true); }

    private (SaveSync Sync, Desk Desk, RetroSettings Settings) At(string pc, string who, RetroSettings? settings = null, Func<string?>? profile = null)
    {
        var (desk, set) = (new Desk(_attic, who), settings ?? new RetroSettings());
        var sync = new SaveSync(desk, set, new Library(Path.Combine(_folder, pc), _ => { }), Path.Combine(_folder, pc), t => throw new InvalidOperationException(t), a => a(), profile);
        _all.Add(sync);
        return (sync, desk, set);
    }

    private static byte[] State(byte mark, int size = 5000) { var b = new byte[size]; b[3] = mark; return b; }
    private byte Mark(SaveSync s, string slot) => s.Of(_game).Read(slot)?[3] ?? 0;
    private void Remember(SaveSync s, byte mark) { Directory.CreateDirectory(s.Of(_game).Folder); File.WriteAllBytes(Path.Combine(s.Of(_game).Folder, "x.srm"), [mark, 1, 2]); }
    private static byte? Remembers(SaveSync s, Game g) => Directory.Exists(s.Of(g).Folder) ? Directory.GetFiles(s.Of(g).Folder, "*.srm").Select(f => (byte?)File.ReadAllBytes(f)[0]).SingleOrDefault() : null;

    [Fact]
    public async Task OnesOwnFollowThePerson()
    {
        var (one, _, _) = At("one", "ann");
        // Those from before the server belong to the first person.
        new Saves(Path.Combine(_folder, "one"), _game).Write("1", State(1), null, 2);
        Remember(one, 9);
        await one.Sync(_game);
        Assert.Equal("1.state memory.zip", _attic.Names("ann"));

        var (two, _, _) = At("two", "ann");
        await two.Sync(_game);
        Assert.Equal((1, (byte?)9, 2), (Mark(two, "1"), Remembers(two, _game), two.Of(_game).Disc("1")));
        Assert.Equal(one.Of(_game).When("1"), two.Of(_game).When("1"));

        // Nobody else sees them, also on the same PC.
        var (ben, _, _) = At("two", "ben", new() { SavesOf = "ann", SavesServer = "ABCD" });
        await ben.Sync(_game);
        Assert.Null(ben.Of(_game).When("1"));

        // Nothing changed, so nothing is fetched. What is deleted there is gone here.
        var reads = _attic.Reads;
        await two.Sync(_game);
        await one.Sync(_game);
        Assert.Equal(reads, _attic.Reads);
        two.Of(_game).Delete("1");
        await two.Sync(_game);
        await one.Sync(_game);
        Assert.Null(one.Of(_game).When("1"));
        Assert.Equal("memory.zip", _attic.Names("ann"));
    }

    /// <summary>A profile has its saves apart from the first one, with a server and without, and they stay in one place when it turns out who that is on the server.</summary>
    [Fact]
    public async Task EachProfileHasItsOwn()
    {
        string? profile = null;
        var (s, desk, set) = At("one", "ann", null, () => profile);
        s.Of(_game).Write("1", State(1), null, 0);
        await s.Sync(_game);

        desk.Now("nobody");
        (profile, set.Person) = ("b", null);
        s.Rebind();
        Assert.Equal(Path.Combine(_folder, "one", "people", "p-b", _game.Id), s.Of(_game).Folder);
        Assert.Null(s.Of(_game).When("1"));
        s.Of(_game).Write("1", State(2), null, 0);
        await s.Sync(_game); // Nobody is known there yet, so nothing is sent.
        Assert.Equal("", _attic.Names("ben"));
        desk.Now("ben");
        await s.Sync(_game);
        Assert.Equal((2, "1.state", "ann"), (Mark(s, "1"), _attic.Names("ben"), set.SavesOf));

        (profile, set.Person, set.SavesIn) = (null, "ann", null);
        desk.Now("ann");
        s.Rebind();
        await s.Sync(_game);
        Assert.Equal((1, "1.state"), (Mark(s, "1"), _attic.Names("ann")));
    }

    /// <summary>Whoever had saves on this PC before there were profiles goes on with them.</summary>
    [Fact]
    public void AProfileFindsItsFolderFromBefore()
    {
        new Saves(Path.Combine(_folder, "one", "people", "ben", _game.Id)).Write("1", State(7), null, 0);
        var (s, _, _) = At("one", "ben", new() { SavesOf = "ann", SavesServer = "ABCD" }, () => "b");
        Assert.Equal(7, Mark(s, "1"));
    }

    /// <summary>Somebody else is here before the server answers. What it has of them says nothing about the saves that were being compared.</summary>
    [Fact]
    public async Task AChangeOfPersonStopsTheComparing()
    {
        var (s, desk, _) = At("one", "ann");
        s.Of(_game).Write("1", State(1), null, 0);
        await s.Sync(_game);
        var folder = s.Of(_game).Folder;
        desk.Asked = () => desk.Now("ben"); // Ben has none, which must not look as if Ann had deleted hers.
        await s.Sync(_game);
        Assert.Equal((byte?)1, new Saves(folder).Read("1")?[3]);
        Assert.Equal("", _attic.Names("ben"));
    }

    [Fact]
    public async Task EverybodyGoesOnFromTheSamePlace()
    {
        var ((ann, annDesk, _), (ben, _, _)) = (At("one", "ann"), At("two", "ben"));
        ann.Of(_game).Write("auto", State(50), null, 0);
        foreach (var s in new[] { ann, ben }) s.Choose(_game, true);
        Assert.Null(ann.Of(_game).When("auto")); // One's own stay apart.
        ann.Of(_game).Write("auto", State(1), null, 0);
        Remember(ann, 1);
        await ann.Sync(_game);
        await ben.Begin(_game);
        Assert.Equal((1, "Ann"), (Mark(ben, "auto"), ben.Of(_game).By("auto")));

        // While Ben plays, nothing is put under the game. Meanwhile Ann went on, and got there first.
        ann.Of(_game).Write("auto", State(2), null, 0);
        await ann.Sync(_game);
        await ben.Sync(_game);
        Assert.Equal(1, Mark(ben, "auto"));
        ben.Of(_game).Write("auto", State(3), null, 0);
        ben.Ended(_game);
        await ben.Sync(_game);
        Assert.Equal((2, 3), (Mark(ben, "auto"), Mark(ben, "1")));
        Assert.Contains("Ann saved newer progress", ben.News(_game));
        await ann.Sync(_game);
        Assert.Equal((2, 3), (Mark(ann, "auto"), Mark(ann, "1")));

        // Away for a while: it is sent when the server is back.
        annDesk.Turn(false);
        ann.Of(_game).Write("4", State(4), null, 0);
        await ann.Sync(_game);
        Assert.DoesNotContain("4.state", _attic.Names("all"));
        annDesk.Turn(true);
        await ann.Sync(_game);
        await ben.Sync(_game);
        Assert.Equal(4, Mark(ben, "4"));

        // From everybody's to one's own.
        Assert.Equal("1", await ben.Give(_game, "4"));
        ben.Choose(_game, false);
        Assert.Equal(4, Mark(ben, "1"));
        ann.Choose(_game, false);
        Assert.Equal(50, Mark(ann, "auto"));
    }

    [Fact]
    public async Task LargeOnesComeWhenTheyAreLoaded()
    {
        var ((ann, _, _), (ben, _, _)) = (At("one", "ann"), At("two", "ann"));
        ann.Of(_game).Write("1", [.. State(1), .. System.Security.Cryptography.RandomNumberGenerator.GetBytes(4 << 20)], null, 0);
        ann.Of(_game).Write("2", [.. State(2), .. System.Security.Cryptography.RandomNumberGenerator.GetBytes(4 << 20)], null, 0);
        await ann.Sync(_game);
        await ben.Sync(_game);
        Assert.Equal(0, _attic.Reads);
        Assert.NotNull(ben.Of(_game).When("1"));
        Assert.Equal(1, await Task.Run(() => Mark(ben, "1")));
        Assert.Equal(1, _attic.Reads);
        ben.Of(_game).Delete("2"); // Without ever having been here.
        await ben.Sync(_game);
        Assert.Equal("1.state", _attic.Names("ann"));
        await ben.Sync(_game);
        Assert.Equal("1.state", _attic.Names("ann"));
    }

    [Fact]
    public async Task AnOlderServerHasNoChoice()
    {
        var (ann, desk, _) = At("one", "ann");
        desk.Old = true;
        ann.Of(_game).Write("1", State(1), null, 0);
        ann.Choose(_game, true);
        await ann.Sync(_game);
        Assert.False(ann.Offers(_game));
        Assert.Equal(1, Mark(ann, "1"));
    }
}
