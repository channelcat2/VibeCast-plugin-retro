using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>Everything on the server: by console or by name, to rename, replace and remove. What was removed can be brought back for a week.</summary>
internal sealed class ManageScreen : ListPage
{
    private const string Found = "found", Programs = "programs", Others = "others", Gone = "gone";
    private readonly HashSet<Game> _chosen = [];
    private List<(Game Game, long Size)> _games = [];
    private List<SharedFile> _others = [];
    private List<RemovedFiles> _removed = [];
    private SharedRoom? _room;
    private string? _why, _said;
    private string _query = "";
    private bool _several, _busy;
    private int _turn;

    private Shared Shared => Retro.Shared;
    private bool May => _room is { Manage: true };

    public ManageScreen(Retro retro) : base(retro, "Games on the server")
    {
        Shared.Fresh();
        Shared.Changed += OnShared;
        _busy = true;
        Look();
        Fill();
    }

    private void OnShared() { if (Shared.Working is not null) Explain(); else Look(); }

    private async void Look()
    {
        var turn = ++_turn;
        var (room, why) = await Shared.Room();
        var removed = room is { Manage: true } ? await Shared.Removed() : [];
        var (games, others) = await Task.Run(() => (Shared.Theirs.Select(g => (g, Shared.Size(g))).ToList(), Shared.Others()));
        if (turn != _turn || Closed) return;
        (_room, _why, _removed, _games, _others, _busy) = (room, why, removed, games, others, false);
        _chosen.IntersectWith(games.Select(g => g.g));
        Fill();
    }

    protected override string? Said => Shared.Working is { } now ? now + "…" : _said ?? Shared.Problem ?? (_busy ? "Looking…" : null);
    protected override string NameOf(string place) => place switch { Found => $"“{_query}”", Programs => Shared.SystemFolder, Others => "Other files", Gone => "Removed", _ => GameSystem.Of(place)!.Name };
    protected override IEnumerable<MenuItem> Items() => Place switch { null => First(), Programs => Files(Shared.SystemFiles()), Others => Files(_others), Gone => Removed(), _ => Games(Place) };

    private static string Count(int n) => n == 1 ? "1 game" : $"{n:N0} games";
    private static string Bytes(long n) => SharedScreen.Bytes(n);

    private IEnumerable<MenuItem> First()
    {
        if (_room is null) { if (!_busy) yield return new("Try again", Look, Then.Stay) { Icon = MenuIcons.Reload, Help = _why }; yield break; }
        if (Shared.Working is not null) yield return new("Stop", Shared.Cancel, Then.Stay) { Icon = MenuIcons.Stop };
        yield return new("Search", Search, Then.Open) { Icon = MenuIcons.Rows, Value = () => $"{Count(_games.Count)}, {Bytes(_room.Used)}", Help = $"Finds games by their title or the name of their file. The server has {Bytes(_room.Free)} of room left." };
        if (_room.Add) yield return new("Add games", () => Retro.Host.Open(new AddScreen(Retro)), Then.Open) { Icon = MenuIcons.Plus, Help = "Copies games from this PC, or from a folder or drive." };
        if (_games.Count > 0) yield return MenuItem.Heading(May ? "Consoles" : "Consoles. Only admins change what is there");
        foreach (var g in _games.GroupBy(g => g.Game.Console).OrderBy(g => g.Key.Name))
            yield return new(g.Key.Name, () => Go(g.Key.Id), Then.Stay) { Icon = MenuIcons.Pad, Value = () => $"{Count(g.Count())}, {Bytes(g.Sum(x => x.Size))}" };
        var programs = Shared.SystemFiles();
        if (programs.Count + _others.Count + _removed.Count > 0) yield return MenuItem.Heading("More");
        if (programs.Count > 0) yield return new(Shared.SystemFolder, () => Go(Programs), Then.Stay) { Icon = MenuIcons.Chip, Value = () => $"{programs.Count}, {Bytes(programs.Sum(f => f.Size))}", Help = "What some consoles need to start. A PC that has none itself gets it from here when a game needs it." };
        if (_others.Count > 0) yield return new("Other files", () => Go(Others), Then.Stay) { Icon = MenuIcons.Folder, Value = () => $"{_others.Count:N0}, {Bytes(_others.Sum(f => f.Size))}", Help = "They belong to no game that can be played here, but take room." };
        if (_removed.Count > 0) yield return new("Removed", () => Go(Gone), Then.Stay) { Icon = MenuIcons.Trash, Value = () => $"{_removed.Count}, {Bytes(_removed.Sum(f => f.Size))}", Help = $"Everything that was removed stays here for {RemovedFiles.Days} days, and can be brought back." };
    }

    private void Go(string place) { (_said, _several) = (null, false); _chosen.Clear(); Enter(place); }

    private void Search() => Retro.Host.Write("Search the server", "A part of the title, or of the name of the file.", _query, 40, text =>
    {
        _query = text.Trim();
        if (_query.Length > 0) Go(Found);
        return Task.FromResult<string?>(null);
    });

    private IEnumerable<MenuItem> Games(string place)
    {
        var all = _games.Where(g => place == Found ? g.Game.Title.Contains(_query, StringComparison.CurrentCultureIgnoreCase) || Shared.Called(g.Game).Contains(_query, StringComparison.CurrentCultureIgnoreCase) : g.Game.Console.Id == place).ToList();
        if (all.Count == 0) { yield return new(place == Found ? "Nothing found. Search again" : "Nothing here", place == Found ? Search : () => Enter(null), Then.Stay) { Icon = MenuIcons.About }; yield break; }
        if (May && !_several) yield return new("Choose several", () => { _several = true; Fill(); }, Then.Stay) { Icon = MenuIcons.Check, Help = "To remove many at once." };
        if (_several)
        {
            yield return new("Remove what you chose", () => { if (_chosen.Count > 0) Remove([.. _chosen]); }, Then.Stay) { Icon = MenuIcons.Trash, Value = () => $"{_chosen.Count:N0} chosen, {Bytes(all.Where(g => _chosen.Contains(g.Game)).Sum(g => g.Size))}", Help = "Back stops choosing." };
            yield return new("Choose all", () => { var every = all.All(g => _chosen.Contains(g.Game)); foreach (var (g, _) in all) if (every) _chosen.Remove(g); else _chosen.Add(g); }, Then.Stay) { Icon = MenuIcons.Check };
        }
        foreach (var (g, size) in all)
            yield return _several
                ? new(g.Title, () => { if (!_chosen.Remove(g)) _chosen.Add(g); }, Then.Stay) { On = () => _chosen.Contains(g), Help = About(g, size) }
                : new(g.Title, () => { if (May) Open(g); }, Then.Stay) { Icon = MenuIcons.Pad, Value = () => Bytes(size), Help = About(g, size) };
    }

    private string About(Game g, long size) => $"{(g.Tags.Length > 0 ? g.Tags + ". " : "")}{Shared.Called(g)}{(g.Discs.Count > 1 ? $", {g.Discs.Count} discs" : "")}, {Bytes(size)}.";

    private void Open(Game g) => Retro.Host.ShowMenu(() =>
    [
        new("Rename", () => Rename(g)) { Icon = MenuIcons.Subtitles, Help = $"Changes the name of its file.{(g.Fact is null ? "" : " VibeCast knows this game, so its title in the lists stays.")}{(Shared.ByName(g) ? " This disc can only be told by its name, so its saves stay with the old one." : " Its saves stay.")}" },
        new("Replace", () => Retro.Host.Open(new FolderScreen(Retro, $"Where is the other copy of {g.Title}?", f => Replace(g, f)))) { Icon = MenuIcons.Reload, Help = "Puts another copy from this PC in its place, such as a better one. If that is another version of the game, it begins with saves of its own." },
        new("Remove", () => Remove([g])) { Icon = MenuIcons.Trash, Help = $"It can be brought back for {RemovedFiles.Days} days." },
    ], g.Title, LibraryScreen.CardOf(Retro, g));

    private async void Do(Task<string?> what)
    {
        _said = "One moment…";
        Explain();
        _said = await what;
        if (Closed) return;
        _several = false;
        _chosen.Clear();
        Look();
        Fill();
    }

    private void Rename(Game g) => Retro.Host.Write("Another name", g.Discs.Count > 1 ? "The number of each disc is added by itself." : "Without the ending of the file.", Shared.Called(g), 120, async name =>
    {
        name = name.Trim(' ', '.');
        if (name.Length == 0 || name.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0) return "A name can't have / \\ : * ? \" < > or | in it.";
        if (await Shared.Rename(g, name) is { } wrong) return wrong;
        if (!Closed) Look();
        return null;
    });

    /// <summary>Asks which of the games in a folder it is.</summary>
    private async void Replace(Game old, string folder)
    {
        _said = "Looking for games…";
        Explain();
        var library = new Library(System.IO.Directory.CreateDirectory(System.IO.Path.Combine(Retro.Host.Data, "elsewhere")).FullName, Retro.Host.Log) { Only = [folder] };
        await library.Look(null);
        if (Closed) return;
        _said = null;
        // The one that looks most like it comes first.
        var all = library.Games.Where(g => g.Console == old.Console && !Shared.IsFolder(g.Path)).OrderByDescending(g => g.Title == old.Title).ThenByDescending(g => g.Title.StartsWith(old.Title.Split(':')[0], StringComparison.CurrentCultureIgnoreCase)).ThenBy(g => g.Sort).Take(200).ToList();
        if (all.Count == 0) { _said = $"There is no game for the {old.Console.Name} in {folder}."; Explain(); return; }
        Explain();
        Retro.Host.ShowMenu(() => all.Select(g => new MenuItem(g.Title, () => { _ = Shared.Replace(old, g); Retro.Host.Open(new CopyScreen(Retro)); }, Then.Leave) { Icon = MenuIcons.Pad, Help = $"{System.IO.Path.GetFileName(g.Path)}. The one on the server is removed once this one has arrived, and can be brought back for {RemovedFiles.Days} days." }), $"Instead of {old.Title}");
    }

    private void Remove(List<Game> games)
    {
        var beside = Shared.Beside(games);
        var more = beside.Count == 0 ? "" : beside.Count == 1 ? $" {beside[0].Title} is in the same archive and goes too." : $" {beside.Count} more in the same archives go too.";
        Sure(games.Count == 1 ? $"Remove {games[0].Title}" : $"Remove {games.Count:N0} games", $"From the server and every PC that got {(games.Count == 1 ? "it" : "them")} there.{more} All saves stay, and you can undo this for {RemovedFiles.Days} days.", () => Shared.Discard(games));
    }

    private void Sure(string what, string help, Func<Task<string?>> how) => Retro.Host.ShowMenu(() =>
    [
        new(what, () => Do(how())) { Icon = MenuIcons.Trash, Help = help },
        new("Leave it", () => { }) { Icon = MenuIcons.Previous },
    ], what);

    private IEnumerable<MenuItem> Files(List<SharedFile> files) => files.Count == 0 ? [new("Nothing here", () => Enter(null), Then.Stay) { Icon = MenuIcons.About }]
        : files.Select(f => new MenuItem(f.Path.StartsWith(Shared.SystemFolder + "/", StringComparison.OrdinalIgnoreCase) ? f.Path[(Shared.SystemFolder.Length + 1)..] : f.Path, () => { if (May) Sure("Remove this file", $"{f.Path}. You can bring it back for {RemovedFiles.Days} days.", () => Shared.Discard([f.Path])); }, Then.Stay) { Icon = MenuIcons.Folder, Value = () => Bytes(f.Size), Help = May ? InHand.Say("Press OK to remove it.") : null });

    private IEnumerable<MenuItem> Removed()
    {
        if (_removed.Count == 0) { yield return new("Nothing here", () => Enter(null), Then.Stay) { Icon = MenuIcons.About }; yield break; }
        yield return new("Remove all for good", () => Sure("Remove for good", $"Gives the server {Bytes(_removed.Sum(r => r.Size))} of room at once. This can't be undone.", Shared.EmptyRemoved), Then.Stay) { Icon = MenuIcons.Trash, Help = "They go by themselves too, a week after they were removed." };
        foreach (var r in _removed)
        {
            var left = Math.Max(1, (int)Math.Ceiling((new DateTime(long.Parse(r.Id), DateTimeKind.Utc).AddDays(RemovedFiles.Days) - DateTime.UtcNow).TotalDays));
            var name = r.Files[^1].Split('/')[^1];
            yield return new(r.Files.Count == 1 ? name : $"{name} and {r.Files.Count - 1:N0} more", () => Retro.Host.ShowMenu(() => [new("Bring back", () => Do(Shared.BringBack(r))) { Icon = MenuIcons.Restart }, new("Leave it", () => { }) { Icon = MenuIcons.Previous }], name), Then.Stay)
                { Icon = MenuIcons.Trash, Value = () => $"{Bytes(r.Size)}, {(left == 1 ? "1 day" : $"{left} days")} left", Help = string.Join(", ", r.Files.Take(6)) + (r.Files.Count > 6 ? "…" : "") };
        }
    }

    protected override bool OnBack() { _said = null; if (!_several) return false; _several = false; _chosen.Clear(); Fill(0); return true; }
    public override void OnShown() => Fill();
    public override void Close() { base.Close(); Shared.Changed -= OnShared; }
}
