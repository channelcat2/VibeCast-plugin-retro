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
        /// <summary>The shared saves by name, for a server that knows them.</summary>
        public Dictionary<string, (Share Save, Dictionary<string, byte[]> What)>? Named { get; set; }
        public string Names(string set) => string.Join(' ', All.Keys.Where(k => k.StartsWith(set + "/")).Select(k => k.Split('/')[2]).Order(StringComparer.Ordinal));
    }

    /// <summary>One VibeCast that is connected to it.</summary>
    private sealed class Desk(Attic attic, string who) : IServer
    {
        public void Browses(Browsing? now) { }
        public bool Can(string permission) => true;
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
        public event Action<Live>? Heard;
        public void Hear(Live m) => Heard?.Invoke(m);
        /// <summary>A download breaks off after so many bytes.</summary>
        public int? Breaks { get; set; }
        public void Turn(bool online) { Online = online; Changed?.Invoke(); }
        public void Say(Live message) { }
        private string Key(string path) { var p = path.Split('?')[0].Split('/'); return $"{(p[2] == "all" ? "all" : who)}/{p[3]}/{(p.Length > 4 ? p[4] : "")}"; }
        private static string Of(string path, string name) => path.Split('?', '&').FirstOrDefault(p => p.StartsWith(name + "="))?[(name.Length + 1)..] ?? "";
        private void Ready() { if (!Online) throw new HttpRequestException("away"); if (Old) throw new ServerRefused(HttpStatusCode.NotFound, ""); }
        public Task<T> Ask<T>(HttpMethod how, string path, object? body, CancellationToken ct)
        {
            Ready();
            if (Asked is { } asked) { Asked = null; asked(); }
            if (path.StartsWith("v1/shared-saves/"))
            {
                var named = attic.Named ?? throw new ServerRefused(HttpStatusCode.NotFound, "");
                var p = path.Split('/');
                if (p.Length == 3) return Task.FromResult((T)(object)named.Where(n => n.Key.StartsWith(p[2] + "/")).Select(n => n.Value.Save with { Plays = [.. n.Value.Save.Plays] }).ToList());
                if (!named.TryGetValue($"{p[2]}/{p[3]}", out var one)) throw new ServerRefused(HttpStatusCode.NotFound, "");
                if (p.Length == 4) named.Remove($"{p[2]}/{p[3]}");
                else if (p[4] == "name") named[$"{p[2]}/{p[3]}"] = (one.Save with { Name = (string)body!.GetType().GetProperty("Name")!.GetValue(body)! }, one.What);
                return Task.FromResult<T>(default!);
            }
            var key = Key(path);
            if (how != HttpMethod.Delete) return Task.FromResult((T)(object)attic.All.Where(a => a.Key.StartsWith(key)).Select(a => a.Value.Save).ToList());
            if (attic.All.TryGetValue(key, out var was) && was.Save.Rev != Of(path, "had")) throw new ServerRefused(HttpStatusCode.Conflict, "");
            attic.All.Remove(key);
            return Task.FromResult<T>(default!);
        }
        public Task<Stream> Read(string path, long from, long? count, CancellationToken ct) { Ready(); attic.Reads++; if (path.StartsWith("v1/shared-saves/")) { var all = attic.Named![path.Split('?')[0]["v1/shared-saves/".Length..]].What[Of(path, "rev")]; return Task.FromResult<Stream>(new MemoryStream(Breaks is { } n ? all[..n] : all)); } return Task.FromResult<Stream>(new MemoryStream(attic.All[Key(path)].What)); }
        public async Task Write(string path, Stream from, CancellationToken ct)
        {
            Ready();
            var all = new MemoryStream();
            await from.CopyToAsync(all, ct);
            if (path.StartsWith("v1/shared-saves/"))
            {
                var (at, rv, had) = (path.Split('?')[0]["v1/shared-saves/".Length..], Of(path, "rev"), Of(path, "had"));
                var play = new SharePlay(rv, long.Parse(Of(path, "time")), long.Parse(Of(path, "seconds")), [who], [Me!.Name], all.Length) { State = Of(path, "state") == "true", Core = Of(path, "core") is { Length: > 0 } c ? c : null };
                if (attic.Named!.TryGetValue(at, out var there))
                {
                    if (there.Save.Last.Rev == rv) return;
                    if (there.Save.Last.Rev != had) throw new ServerRefused(HttpStatusCode.Conflict, "");
                    there.Save.Plays.Add(play);
                    there.What[rv] = all.ToArray();
                }
                else if (had != "") throw new ServerRefused(HttpStatusCode.Gone, "");
                else attic.Named[at] = (new(at.Split('/')[1], Uri.UnescapeDataString(Of(path, "name")), who, Me.Name, play.Time, [play]) { May = true }, new() { [rv] = all.ToArray() });
                return;
            }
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
    public void Dispose() { foreach (var s in _all) s.Dispose();
        // What was being sent or fetched may still have a file open.
        for (var i = 0; ; i++) try { Directory.Delete(_folder, true); return; } catch (IOException) when (i < 100) { Thread.Sleep(50); }
    }

    private (SaveSync Sync, Desk Desk, RetroSettings Settings) At(string pc, string who, RetroSettings? settings = null, Func<string?>? profile = null, bool listed = false)
    {
        var (desk, set) = (new Desk(_attic, who), settings ?? new RetroSettings());
        var library = new Library(Path.Combine(_folder, pc), _ => { });
        if (listed) library.Games.Add(_game);
        var sync = new SaveSync(desk, set, library, Path.Combine(_folder, pc), t => { if (!t.StartsWith("a shared save")) throw new InvalidOperationException(t); }, a => a(), profile);
        _all.Add(sync);
        return (sync, desk, set);
    }

    private static byte[] State(byte mark, int size = 5000) { var b = new byte[size]; b[3] = mark; return b; }
    private byte Mark(SaveSync s, string slot) => s.Of(_game).Read(slot)?[3] ?? 0;
    private void Remember(SaveSync s, byte mark) { Directory.CreateDirectory(s.Of(_game).Folder); foreach (var f in Directory.GetFiles(s.Of(_game).Folder, "*.srm")) File.Delete(f); File.WriteAllBytes(Path.Combine(s.Of(_game).Folder, "x.srm"), [mark, 1, 2]); }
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

    // ---- Shared saves with names ----

    private async Task<(SaveSync Sync, Desk Desk, RetroSettings Settings)> Named(string pc, string who)
    {
        _attic.Named ??= [];
        var all = At(pc, who, listed: true);
        await all.Sync.Meet();
        Assert.True(all.Sync.Shareable(_game));
        return all;
    }
    /// <summary>Plays the save that is chosen, until its place is this one.</summary>
    private async Task Play(SaveSync s, byte mark)
    {
        Assert.Null(await s.Begin(_game));
        s.Of(_game).Write("auto", State(mark), null, 0, "ABCD");
        Remember(s, mark);
        await Over(s);
    }
    private async Task Over(SaveSync s)
    {
        var line = s.Shares.Line(_game);
        s.Ended(_game);
        for (var i = 0; i < 300; i++) { await Task.Delay(10); if (line is null || s.Shares.Line(_game) != line || Shares.Read(s.Shares.At(_game, line)) is { Taking: false } l && l.Rev == Last(line) && !Shares.Unsent(s.Shares.At(_game, line))) break; }
    }
    private string? Last(string id) => _attic.Named!.TryGetValue($"{_game.Id}/{id}", out var s) ? s.Save.Last.Rev : null;
    private Share Only => Assert.Single(_attic.Named!.Values).Save;

    [Fact]
    public async Task ASharedSaveIsPlayedApartFromOnesOwn()
    {
        var (ann, _, _) = await Named("one", "ann");
        ann.Own(_game).Write("auto", State(1), null, 0);
        Remember(ann, 1);
        var id = await ann.Shares.Give(_game, ann.Own(_game), "auto");
        Assert.Equal(("Ann's save", "ann"), (Only.Name, Only.By));

        var (ben, _, _) = await Named("two", "ben");
        ben.Own(_game).Write("auto", State(50), null, 0);
        Remember(ben, 50);
        Assert.True(await ben.Shares.Look(_game));
        ben.Shares.Use(_game, id);
        await Play(ben, 2);
        Assert.Equal((2, "ben"), (Only.Plays.Count, Only.Last.People[0]));
        // Neither has lost anything of their own.
        ben.Shares.Use(_game, null);
        Assert.Equal((50, (byte?)50), (Mark(ben, "auto"), Remembers(ben, _game)));
        Assert.Equal(1, Mark(ann, "auto"));

        // Ann goes on where Ben left, and in the same game's memory.
        ann.Shares.Use(_game, id);
        Assert.Null(await ann.Begin(_game));
        Assert.Equal((2, (byte?)2), (Mark(ann, "auto"), Remembers(ann, _game)));
        // Nothing was played, so nobody hears of it.
        await Over(ann);
        Assert.Equal(2, Only.Plays.Count);
    }

    /// <summary>The server learns shared saves while games still go on with the one set of everybody.</summary>
    [Fact]
    public async Task TheSetOfEverybodyBecomesASharedSave()
    {
        var (ann, desk, _) = At("one", "ann", listed: true);
        await ann.Meet();
        Assert.False(ann.Shareable(_game));
        ann.Of(_game).Write("auto", State(1), null, 0);
        ann.Choose(_game, true);
        ann.Of(_game).Write("auto", State(2), null, 0);
        await ann.Sync(_game);
        // As the server does it with what it has.
        var give = At("two", "ben").Sync;
        _attic.Named = [];
        await give.Meet();
        give.Own(_game).Write("auto", State(2), null, 0);
        await give.Shares.Give(_game, give.Own(_game), "auto");
        var made = _attic.Named.Single();
        _attic.Named = new() { [$"{_game.Id}/set-auto"] = (made.Value.Save with { Id = "set-auto" }, made.Value.What) };

        await ann.Meet();
        Assert.Equal("set-auto", ann.Shares.Line(_game));
        Assert.False(ann.Together(_game));
        Assert.Null(await ann.Begin(_game));
        Assert.Equal(2, Mark(ann, "auto"));
        Assert.Equal((byte?)1, ann.Own(_game).Read("auto")?[3]);
    }

    [Fact]
    public async Task WhoPlaysAtTheSameTimeKeepsBoth()
    {
        var (ann, _, _) = await Named("one", "ann");
        var (ben, _, _) = await Named("two", "ben");
        ann.Own(_game).Write("1", State(1), null, 0);
        var id = await ann.Shares.Give(_game, ann.Own(_game), "1");
        ann.Shares.Use(_game, id);
        ben.Shares.Use(_game, id);
        string? told = null;
        ben.Shares.Tells += (title, _) => told = title;
        Assert.Null(await ann.Begin(_game));
        Assert.Null(await ben.Begin(_game));
        ann.Of(_game).Write("auto", State(2), null, 0);
        await Over(ann);
        ben.Of(_game).Write("auto", State(3), null, 0);
        await Over(ben);
        Assert.Equal(2, _attic.Named!.Count);
        Assert.NotEqual(id, ben.Shares.Line(_game));
        Assert.Equal((2, 3), (Mark(ann, "auto"), Mark(ben, "auto")));
        Assert.Equal("Saved as “Ann's save (Ben)”", told);
        // It goes on from there as any other.
        await Play(ben, 4);
        Assert.Equal(2, _attic.Named.Count);
        Assert.Equal(2, _attic.Named[$"{_game.Id}/{ben.Shares.Line(_game)}"].Save.Plays.Count);
    }

    [Fact]
    public async Task WhatWasPlayedWithoutTheServerIsSentLater()
    {
        var (ann, desk, _) = await Named("one", "ann");
        ann.Own(_game).Write("1", State(1), null, 0);
        var id = await ann.Shares.Give(_game, ann.Own(_game), "1");
        ann.Shares.Use(_game, id);
        desk.Turn(false);
        // Never fetched, so there is nothing to go on with, and it doesn't begin anew over it.
        Assert.NotNull(await ann.Begin(_game));
        desk.Turn(true);
        await Play(ann, 2);
        desk.Turn(false);
        Assert.Null(await ann.Begin(_game));
        ann.Of(_game).Write("auto", State(3), null, 0);
        ann.Ended(_game);
        Assert.Equal(2, Only.Plays.Count);
        desk.Turn(true);
        for (var i = 0; i < 200 && Only.Plays.Count < 3; i++) await Task.Delay(10);
        Assert.Equal(3, Only.Plays.Count);
    }

    [Fact]
    public async Task ADeletedOneStaysWithWhoeverPlayedIt()
    {
        var (ann, _, _) = await Named("one", "ann");
        var (ben, _, _) = await Named("two", "ben");
        ann.Own(_game).Write("1", State(1), null, 0);
        var id = await ann.Shares.Give(_game, ann.Own(_game), "1");
        ben.Shares.Use(_game, id);
        await Play(ben, 2);
        await ann.Shares.Delete(_game, id);
        Assert.Empty(_attic.Named!);
        Assert.Equal("This save was deleted from the server.", await ben.Begin(_game));
        Assert.Null(ben.Shares.Line(_game));
        Assert.Equal(2, Mark(ben, "1"));
        // Also when it is deleted while somebody plays it.
        id = await ann.Shares.Give(_game, ann.Own(_game), "1");
        ben.Shares.Use(_game, id);
        Assert.Null(await ben.Begin(_game));
        await ann.Shares.Delete(_game, id);
        ben.Of(_game).Write("auto", State(7), null, 0);
        await Over(ben);
        Assert.Equal((null, 7), (ben.Shares.Line(_game), Mark(ben, "2")));
    }

    [Fact]
    public async Task ABrokenDownloadLeavesWhatWasThere()
    {
        var (ann, _, _) = await Named("one", "ann");
        var (ben, desk, _) = await Named("two", "ben");
        ann.Own(_game).Write("1", State(1), null, 0);
        var id = await ann.Shares.Give(_game, ann.Own(_game), "1");
        ben.Shares.Use(_game, id);
        desk.Breaks = 60;
        Assert.NotNull(await ben.Begin(_game));
        desk.Breaks = null;
        await Play(ben, 2);
        ann.Shares.Use(_game, id);
        await Play(ann, 3);
        desk.Breaks = 60;
        // The one from before is whole, and what comes of it is kept beside the newer one.
        Assert.Null(await ben.Begin(_game));
        Assert.Equal(2, Mark(ben, "auto"));
    }

    [Fact]
    public async Task ASaveThatCannotBeLoadedStaysAsItIs()
    {
        var (ann, _, _) = await Named("one", "ann");
        ann.Own(_game).Write("1", State(1), null, 0);
        var id = await ann.Shares.Give(_game, ann.Own(_game), "1");
        ann.Shares.Use(_game, id);
        Assert.Null(await ann.Begin(_game));
        ann.Broke(_game);
        ann.Of(_game).Write("auto", State(9), null, 0);
        await Over(ann);
        Assert.Equal(2, _attic.Named!.Count);
        Assert.Single(_attic.Named[$"{_game.Id}/{id}"].Save.Plays);
    }

    [Fact]
    public async Task ACopyAndABackupOverwriteNothing()
    {
        var (ann, _, _) = await Named("one", "ann");
        var own = ann.Own(_game);
        own.Write("1", State(1), null, 0);
        Remember(ann, 1);
        var id = await ann.Shares.Give(_game, own, null);
        Assert.False(Only.Last.State);
        // Only what the game saved, so it becomes a backup and the game's own stays.
        Remember(ann, 5);
        var name = await ann.Shares.Copy(_game, Only, Only.Last);
        Assert.Equal((byte?)5, Remembers(ann, _game));
        SaveSync.BringBack(own, name!);
        Assert.Equal((byte?)1, Remembers(ann, _game));
        // Files of the Wii can be called anything.
        var wii = new Saves(Path.Combine(_folder, "wii"));
        Directory.CreateDirectory(Path.Combine(wii.Folder, "User/Wii/title/00010000/52/data"));
        File.WriteAllText(Path.Combine(wii.Folder, "User/Wii/title/00010000/52/data/save.dat"), "x");
        SaveSync.Unpack(wii, SaveSync.Pack(wii, "memory.zip").What);
        Assert.Single(SaveSync.MemoryOf(wii.Folder));
        Assert.Single(SaveSync.Backups(own));
        await ann.Shares.Delete(_game, id);

        await ann.Shares.Give(_game, own, "1");
        Assert.Equal("2", await ann.Shares.Copy(_game, Only, Only.Last));
        for (var n = 3; n <= Saves.Slots; n++) own.Write(n.ToString(), State(8), null);
        Assert.Null(await ann.Shares.Copy(_game, Only, Only.Last));
    }

    [Fact]
    public void NamesAreToldApart()
    {
        Share Of(string name) => new("x", name, null, "", 0, []);
        Assert.Equal("Boss", Shares.Unique("Boss", [Of("Start")]));
        Assert.Equal("Boss 3", Shares.Unique("Boss", [Of("boss"), Of("Boss 2")]));
        Assert.Equal(Shares.MostName, Shares.Unique(new string('a', 60), [Of(new string('a', 40))]).Length);
    }
}
