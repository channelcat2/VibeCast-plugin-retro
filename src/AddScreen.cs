using System.IO;
using System.Windows;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>Copies games from this PC to the server: all that are new, those of a console, or single ones. From the folder with the games, or from anywhere else.</summary>
internal sealed class AddScreen : ListPage
{
    private const string Programs = "programs";
    private readonly HashSet<string> _chosen = [];
    private Dictionary<string, Parcel> _new = [];
    private List<Game> _there = [];
    private List<string> _from = [];
    private SharedRoom? _room;
    private string? _why, _looking;
    private int _turn;

    private Shared Shared => Retro.Shared;

    public AddScreen(Retro retro) : base(retro, "Add games to the server")
    {
        AllowDrop = true;
        Shared.Fresh();
        DragOver += (_, e) => { e.Effects = Dropped(e).Count > 0 ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        Drop += (_, e) => { if (Dropped(e) is { Count: > 0 } files) Take(files); e.Handled = true; };
        Shared.Copy.Changed += OnCopy;
        _ = Measure();
        if (retro.Settings.Folder is { } f) Take([f]); else { _ = Ask(); Fill(); }
    }

    private static List<string> Dropped(DragEventArgs e) => e.Data.GetData(DataFormats.FileDrop) is string[] all ? [.. all] : [];

    private Copying Copy => Shared.Copy;
    /// <summary>What is on its way is not new any more, nor what arrived.</summary>
    private bool Gone(string id) => Copy.All.Any(c => c.Why is null && c.What.Id == id);
    private int _seen;

    private void OnCopy()
    {
        var now = HashCode.Combine(Copy.All.Count, Copy.All.Count(c => c.Why is not null), Copy.Running, Copy.Over, Copy.Problem);
        if (now == _seen) return;
        _seen = now;
        foreach (var c in Copy.All.Where(c => c.Why is null)) { _new.Remove(c.What.Id); _chosen.Remove(c.What.Id); }
        Fill();
    }

    /// <summary>How fast the way to the server is, for saying how long it will take.</summary>
    private async Task Measure() { await Copy.Try(); if (!Closed) Fill(); }

    private string About(IReadOnlyCollection<Parcel> all) => Copy.Estimate(all.Sum(p => p.Size), all.Sum(p => p.Files.Count)) is { } t ? $"{Sum(all)}, {Copying.Say(t)}" : Sum(all);

    private async Task Ask() { (_room, _why) = await Shared.Room(); if (!Closed) Fill(); }

    /// <summary>Looks what is in these folders and files.</summary>
    internal async void Take(List<string> from)
    {
        var turn = ++_turn;
        (_from, _looking, _new, _there) = (from, "Looking for games…", [], []);
        _chosen.Clear();
        if (Place is not null) Enter(null); else Fill(0);
        _ = Ask();
        // One's own folder is known already, so only what is new in it is read.
        var own = from is [var one] && one == Retro.Settings.Folder;
        var library = own ? Retro.Library : new Library(Directory.CreateDirectory(Path.Combine(Retro.Host.Data, "elsewhere")).FullName, Retro.Host.Log) { Only = from };
        if (!own || !library.Looked) await library.Look(own ? from[0] : null);
        var (fresh, there) = await Task.Run(() =>
        {
            var known = Shared.Theirs.Select(g => g.Id).ToHashSet();
            var games = own ? library.Games.Where(g => !Shared.Owns(g)).ToList() : library.Games;
            var packs = new Dictionary<string, Parcel>();
            foreach (var g in games.Where(g => !known.Contains(g.Id) && !Shared.IsFolder(g.Path)))
                try { packs[g.Id] = Shared.Pack(g); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Retro.Host.Log($"{g.Title} can't be read: {e.Message}"); }
            var files = Shared.SystemFiles().Select(f => (Path.GetFileName(f.Path), f.Size)).ToHashSet();
            foreach (var (of, paths) in library.Programs)
                foreach (var p in paths.Where(p => File.Exists(p) && !files.Contains((Path.GetFileName(p), new FileInfo(p).Length)))) packs[p] = Shared.Pack(p, of);
            return (packs, games.Where(g => known.Contains(g.Id)).ToList());
        });
        if (turn != _turn || Closed) return;
        foreach (var id in fresh.Keys.Where(Gone).ToList()) fresh.Remove(id);
        (_new, _there, _looking, _why) = (fresh, there, null, library.Problem ?? _why);
        Fill(0);
    }

    private static bool IsProgram(Parcel p) => p.Id.Contains('\\');
    private IEnumerable<Parcel> Games => _new.Values.Where(p => !IsProgram(p));
    private List<Parcel> Of(string place) => [.. _new.Values.Where(p => place == Programs ? IsProgram(p) : !IsProgram(p) && p.Console.Id == place)];
    private static string Count(int n) => n == 1 ? "1 game" : $"{n:N0} games";
    private static string Sum(IEnumerable<Parcel> all) => SharedScreen.Bytes(all.Sum(p => p.Size));

    protected override string? Said => _looking ?? (Copy.Running ? null : Copy.All.Count == 0 ? Copy.Problem : null) ?? Shared.Problem;
    protected override string NameOf(string place) => place == Programs ? Shared.SystemFolder : GameSystem.Of(place)!.Name;

    protected override IEnumerable<MenuItem> Items() => Place is null ? First() : Inside(Place);

    private IEnumerable<MenuItem> First()
    {
        if (Copy.All.Count > 0)
            yield return new(Copy.Over ? "Copied games" : "Copying now", () => Retro.Host.Open(new CopyScreen(Retro)), Then.Open)
                { Icon = MenuIcons.Folder, Value = () => Copy.Over ? CopyScreen.Result(Copy) : $"{Copy.Share:P0}", Progress = () => Copy.Over ? null : Copy.Share, Help = Copy.Over ? CopyScreen.Details(Copy) : "How far it is and how long it takes. What you choose here comes after it." };
        var may = _room is { Add: true };
        if (_looking is null && _new.Count > 0 && may)
        {
            var (all, chosen) = (Games.ToList(), _new.Values.Where(p => _chosen.Contains(p.Id)).ToList());
            if (all.Count > 0) yield return new("Copy everything new", () => Sure(all), Then.Stay) { Icon = MenuIcons.Folder, Value = () => $"{Count(all.Count)}, {About(all)}", Help = "All games here that the server does not have. " + Room() };
            // Always there, so that the lines below stay where they are while one chooses.
            yield return new("Copy what you chose", () => { if (chosen.Count > 0) Sure(chosen); }, Then.Stay) { Icon = MenuIcons.Check, Value = () => chosen.Count == 0 ? "Nothing yet" : $"{chosen.Count:N0} chosen, {About(chosen)}", Help = "Choose consoles or single games below. " + Room() };
            yield return MenuItem.Heading("Choose");
            foreach (var g in all.GroupBy(p => p.Console).OrderBy(g => g.Key.Name))
            {
                var (n, there) = (g.Count(p => _chosen.Contains(p.Id)), _there.Count(t => t.Console == g.Key));
                yield return new(g.Key.Name, () => Enter(g.Key.Id), Then.Stay) { Icon = MenuIcons.Pad, Value = () => (n > 0 ? $"{n:N0} chosen of {g.Count():N0}" : Count(g.Count())) + $", {Sum(g)}", Adjust = way => Choose(g, way > 0),
                    Help = "OK shows them one by one. Right chooses all, and Left none." + (there == 0 ? "" : $" The server has {there:N0} more that are here too.") };
            }
            if (Of(Programs) is { Count: > 0 } programs) yield return new(Shared.SystemFolder, () => Enter(Programs), Then.Stay) { Icon = MenuIcons.Chip, Value = () => $"{programs.Count}", Help = "What some consoles need to start, such as the BIOS of a PlayStation 2. With them on the server, no PC needs its own." };
        }
        else if (_looking is null)
            yield return new(_room is { Add: false } ? "You can't add games to this server" : _room is null ? "Try again" : _from.Count == 0 ? "Choose where your games are" : _there.Count > 0 ? "The server has all of these" : "No games found here", () => _ = Ask(), Then.Stay)
                { Icon = MenuIcons.About, Help = _room is { Add: false } ? "Its admins decide who may. They find that under Settings > VibeCast > Server." : _why ?? (_there.Count > 0 ? $"{Count(_there.Count)} here, and nothing new among them." : "Games are found by the ending of their files, also in .zip files and in folders inside the folder.") };
        yield return MenuItem.Heading(_from.Count == 0 ? "Where from" : _from.Count == 1 ? $"From {_from[0]}" : $"From {_from.Count} files and folders");
        if (Retro.Settings.Folder is { } own && _from is not [var one] || Retro.Settings.Folder is { } o && _from is [var other] && other != o) yield return new("The folder with your games", () => Take([Retro.Settings.Folder!]), Then.Stay) { Icon = MenuIcons.Home, Help = Retro.Settings.Folder };
        yield return new("Another folder or drive", () => Retro.Host.Open(new FolderScreen(Retro, "Which games shall be copied?", f => Take([f]))), Then.Open) { Icon = MenuIcons.Folder, Help = "Such as a USB drive, or the games of another program. Files and folders can also be dropped on this page with the mouse." };
    }

    private string Room() => _room is { } r ? $"The server has {SharedScreen.Bytes(r.Free)} of room." : "";

    private IEnumerable<MenuItem> Inside(string place)
    {
        var all = Of(place);
        var every = all.All(p => _chosen.Contains(p.Id));
        var chosen = _new.Values.Where(p => _chosen.Contains(p.Id)).ToList();
        var so = chosen.Count == 0 ? "" : $"Chosen so far: {chosen.Count:N0}, {About(chosen)}.";
        yield return new(every ? "Choose none" : "Choose all", () => Choose(all, !every), Then.Stay) { Icon = MenuIcons.Check, Value = () => $"{all.Count(p => _chosen.Contains(p.Id)):N0} of {all.Count:N0}", Help = "Back returns to the consoles, where you copy what you chose." };
        foreach (var p in all) yield return new(p.Title, () => Choose([p], !_chosen.Contains(p.Id)), Then.Stay)
            { On = () => _chosen.Contains(p.Id), Value = () => Sum([p]), Help = $"{Path.GetFileName(p.Files[^1].From)}. {so}" };
        if (_there.Where(g => g.Console.Id == place).ToList() is not { Count: > 0 } there) yield break;
        yield return MenuItem.Heading("On the server already");
        foreach (var g in there) yield return new(g.Title, () => { }, Then.Stay) { Icon = MenuIcons.Check };
    }

    private void Choose(IEnumerable<Parcel> what, bool on)
    {
        foreach (var p in what) if (on) _chosen.Add(p.Id); else _chosen.Remove(p.Id);
        Fill();
    }

    private void Sure(List<Parcel> what)
    {
        var size = what.Sum(p => p.Size) + (Copy.Total - Copy.Copied);
        var fits = _room is { } r && size <= r.Free;
        Retro.Host.ShowMenu(() => fits
            ? [new(what.Count == 1 ? $"Copy {what[0].Title}" : $"Copy all {what.Count:N0}", () => { _ = Shared.Send(what); if (Copy.All.Count > 0) Retro.Host.Open(new CopyScreen(Retro)); }) { Icon = MenuIcons.Check, Value = () => About(what), Help = $"Everybody who is connected to {Shared.Title} can play them then. You can go on using VibeCast, and a note says when it is done." }, new("Not now", () => { }) { Icon = MenuIcons.Previous }]
            : [new("Choose fewer", () => { }) { Icon = MenuIcons.Previous, Help = $"This needs {SharedScreen.Bytes(size)}. {Room()}" }], fits ? "Copy to the server" : "Not enough room");
    }

    public override void OnShown() => Fill();
    public override void Close() { base.Close(); Copy.Changed -= OnCopy; }
}
