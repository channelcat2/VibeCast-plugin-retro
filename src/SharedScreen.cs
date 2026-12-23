using System.Windows;
using System.Windows.Controls;

namespace VibeCast.Retro;

/// <summary>The games of the VibeCast server: whether they are shown, which are on this PC and how much room they have, and copying one's own there.</summary>
internal sealed class SharedScreen : Screen
{
    private readonly Retro _retro;
    private readonly MenuList _list = new(62, 25) { Width = 1200, Height = 690 };
    private readonly TextBlock _help = Ui.Label("", 24, Ui.Dim, maxWidth: 1200);
    private static readonly (int? Room, string Name)[] Rooms = [(5, "5 GB"), (10, "10 GB"), (25, "25 GB"), (50, "50 GB"), (100, "100 GB"), (250, "250 GB"), (null, "No limit")];
    private bool _filling, _again, _closed;

    public SharedScreen(Retro retro)
    {
        _retro = retro;
        Background = Ui.Background;
        var all = Ui.Stack(Ui.Label("Games from the server", 50, bold: true), _help.Margin(0, 8, 0, 22), _list);
        _help.MinHeight = 66;
        (all.HorizontalAlignment, all.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        Children.Add(all);
        _list.Chosen += i => i.Do();
        _list.Highlighted += _ => Explain();
        _retro.Shared.Changed += Fill;
        _retro.Library.Changed += OnLibrary;
        Fill();
    }

    private void OnLibrary() => _retro.Host.Later(Fill);
    private void Explain() => _help.Text = _retro.Shared.Working is { } now ? now + "…" : _retro.Shared.Problem ?? _list.Selected?.Help ?? "";

    public static string Bytes(long n) => n >= 10L << 30 ? $"{n >> 30} GB" : n >= 1 << 30 ? $"{n / (double)(1 << 30):0.0} GB" : n >= 1 << 20 ? $"{n >> 20} MB" : $"{Math.Max(n >> 10, n > 0 ? 1 : 0)} KB";

    private async void Fill()
    {
        if (_filling) { _again = true; return; }
        _filling = true;
        do
        {
            _again = false;
            var s = _retro.Shared;
            // Looking at a thousand files takes a moment.
            var (all, here, used, size, mine, art) = await Task.Run(() => { var (a, h) = s.Count(); return (a, h.Select(g => (Game: g, Size: s.Size(g))).OrderByDescending(g => g.Size).ToList(), s.Used(), a.Sum(s.Size), s.Mine(), _retro.Shelf.Count()); });
            if (_closed) return;
            _list.Fill(Items(s, all, here, used, size, mine, art).ToList(), Math.Max(0, _list.Index));
            Explain();
        } while (_again);
        _filling = false;
    }

    private IEnumerable<MenuItem> Items(Shared s, List<Game> all, List<(Game Game, long Size)> here, long used, long size, List<Game> mine, (int There, int All)? art)
    {
        var set = _retro.Settings;
        void Now() { set.Save(); Fill(); }
        if (!s.Joined)
            yield return new("Connect to a VibeCast server", () => _retro.Host.ShowSettings("Server"), Then.Open) { Icon = MenuIcons.Wifi, Help = "A server can hold the games for everybody, so that they need not be on this PC. They are fetched when somebody plays them." };
        else
        {
            yield return MenuItem.Heading(s.Title);
            yield return new("Show its games", () => { set.Shared = !set.Shared; set.Save(); _ = s.Sync(); }, Then.Stay) { Icon = MenuIcons.Rows, On = () => set.Shared, Help = $"They are in the list beside your own. A game is fetched the first time you play it, and then stays on this PC as long as there is room." };
            if (s.Copy.All.Count > 0) yield return new(s.Copy.Over ? "Copied games" : "Copying now", () => _retro.Host.Open(new CopyScreen(_retro)), Then.Open)
                { Icon = MenuIcons.Folder, Value = () => s.Copy.Over ? CopyScreen.Result(s.Copy) : $"{s.Copy.Share:P0}", Progress = () => s.Copy.Over ? null : s.Copy.Share, Help = "How far it is, how long it takes, and what became of each game." };
            if (s.Working is not null) yield return new("Stop", s.Cancel, Then.Stay) { Icon = MenuIcons.Stop };
            else
            {
                if (all.Count > here.Count) yield return new("Download all games", () => _ = s.Download(all), Then.Stay) { Icon = MenuIcons.Update, Value = () => $"{all.Count} games, {Bytes(size)}", Help = "Brings all of them to this PC now, so that they can also be played while the server is off." };
                if (set.Shared)
                {
                    yield return new("Add games to the server", () => _retro.Host.Open(new AddScreen(_retro)), Then.Open) { Icon = MenuIcons.Plus, Value = () => mine.Count == 0 ? "" : mine.Count == 1 ? "1 new" : $"{mine.Count:N0} new", Help = "Copies games from this PC to the server, one, many or all, so that everybody on it can play them. Yours stay where they are." };
                    if (set.Covers && art is { All: > 0 } a) yield return new("Boxes, labels and manuals on the server", () => { }, Then.Stay) { Icon = MenuIcons.Film, Value = () => a.There == a.All ? "All there" : $"{a.There:N0} of {a.All:N0}", Help = "The server keeps the boxes, labels and manuals of its games, so that every PC gets them from there and not from the internet. They go along with the games you add, and what is missing is added bit by bit while nothing plays." };
                    yield return new("Manage the games on the server", () => _retro.Host.Open(new ManageScreen(_retro)), Then.Open) { Icon = MenuIcons.Rows, Value = () => all.Count == 0 ? "" : Bytes(size), Help = "See everything that is there. Admins rename, replace and remove games." };
                }
            }
        }
        yield return MenuItem.Heading($"On this PC: {Bytes(used)}");
        yield return new("Room for them", () => { }, Then.Stay)
        {
            Icon = MenuIcons.Save, Value = () => Rooms.FirstOrDefault(r => r.Room == set.SharedRoom, Rooms[^1]).Name, Help = "When it is full, those that were not played for the longest time go first. They stay on the server. Games you downloaded yourself are not counted, and stay.",
            Adjust = way => { set.SharedRoom = Rooms[(Array.FindIndex(Rooms, r => r.Room == set.SharedRoom) + way + Rooms.Length) % Rooms.Length].Room; set.Save(); },
        };
        if (used > 0) yield return new("Remove all of them", () => _retro.Host.ShowMenu(() => [new($"Remove {Bytes(used)}", async () => { await Task.Run(s.RemoveAll); Fill(); }) { Icon = MenuIcons.Trash, Help = "Only from this PC. Your saves stay." }, new("Leave them", () => { }) { Icon = MenuIcons.Previous }], "Games on this PC"), Then.Stay) { Icon = MenuIcons.Trash, Help = "Only from this PC. The games stay on the server, and your saves stay here." };
        foreach (var (g, n) in here.Take(300))
        {
            var kept = set.Kept.Contains(g.Id);
            yield return new(g.Title, () => _retro.Host.ShowMenu(() =>
            [
                new(kept ? "Let it go when room is needed" : "Always keep it here", () => { if (!set.Kept.Remove(g.Id)) set.Kept.Add(g.Id); Now(); }) { Icon = kept ? MenuIcons.Clock : MenuIcons.Check },
                new("Remove from this PC", () => s.Keep(g, false)) { Icon = MenuIcons.Trash, Help = "It stays on the server, and your saves stay here." },
            ], g.Title, LibraryScreen.CardOf(_retro, g)), Then.Stay) { Icon = MenuIcons.Pad, Value = () => (kept ? "Always here · " : "") + Bytes(n), Help = g.Console.Name };
        }
    }

    public override void OnShown() => Fill();
    public override void Close() { _closed = true; _retro.Shared.Changed -= Fill; _retro.Library.Changed -= OnLibrary; }
    public override bool OnNav(Nav key) => _list.OnNav(key) || key is Nav.Up or Nav.Down or Nav.Left or Nav.Right;
}
