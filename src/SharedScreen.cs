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
        var all = Ui.Stack(Ui.Label("Server games", 50, bold: true), _help.Margin(0, 8, 0, 22), _list);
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
            yield return new("Connect to a VibeCast server", () => _retro.Host.ShowSettings("Server"), Then.Open) { Icon = MenuIcons.Wifi, Help = "Store games on a server so everyone can play them. Games download when you play them." };
        else if (!s.Allowed)
        {
            yield return MenuItem.Heading(s.Title);
            yield return new("No access", () => { }, Then.Stay) { Icon = MenuIcons.Wifi, Help = "Your group can't use the games on this server. Ask an admin of the server. Your own games and saves aren't affected." };
        }
        else
        {
            yield return MenuItem.Heading(s.Title);
            yield return new("Show server games", () => { set.Shared = !set.Shared; set.Save(); _ = s.Sync(); }, Then.Stay) { Icon = MenuIcons.Rows, On = () => set.Shared, Help = $"Shows server games in your library. A game downloads the first time you play it and stays on this PC while there is space." };
            if (s.Copy.All.Count > 0) yield return new(s.Copy.Over ? "Copied games" : "Copying now", () => _retro.Host.Open(new CopyScreen(_retro)), Then.Open)
                { Icon = MenuIcons.Folder, Value = () => s.Copy.Over ? CopyScreen.Result(s.Copy) : $"{s.Copy.Share:P0}", Progress = () => s.Copy.Over ? null : s.Copy.Share, Help = "View progress and details for each game." };
            if (s.Working is not null) yield return new("Stop", s.Cancel, Then.Stay) { Icon = MenuIcons.Stop };
            else
            {
                if (all.Count > here.Count) yield return new("Download all games", () => _ = s.Download(all), Then.Stay) { Icon = MenuIcons.Update, Value = () => $"{all.Count} games, {Bytes(size)}", Help = "Downloads all games to this PC, so you can play them when the server is off." };
                if (set.Shared)
                {
                    yield return new("Add games to the server", () => _retro.Host.Open(new AddScreen(_retro)), Then.Open) { Icon = MenuIcons.Plus, Value = () => mine.Count == 0 ? "" : mine.Count == 1 ? "1 new" : $"{mine.Count:N0} new", Help = "Copies games from this PC to the server, so everyone on it can play them. The originals stay on this PC." };
                    if (set.Covers && art is { All: > 0 } a) yield return new("Artwork and manuals on the server", () => { }, Then.Stay) { Icon = MenuIcons.Film, Value = () => a.There == a.All ? "Up to date" : $"{a.There:N0} of {a.All:N0}", Help = "The server stores artwork and manuals, so PCs don't need to download them from the internet. Missing files are added in the background when nothing is playing." };
                    yield return new("Manage server games", () => _retro.Host.Open(new ManageScreen(_retro)), Then.Open) { Icon = MenuIcons.Rows, Value = () => all.Count == 0 ? "" : Bytes(size), Help = "View all games on the server. Admins can rename, replace and delete games." };
                }
            }
        }
        yield return MenuItem.Heading($"On this PC: {Bytes(used)}");
        yield return new("Storage limit", () => { }, Then.Stay)
        {
            Icon = MenuIcons.Save, Value = () => Rooms.FirstOrDefault(r => r.Room == set.SharedRoom, Rooms[^1]).Name, Help = "When the limit is reached, the least recently played games are removed from this PC. They stay on the server. Games you downloaded yourself aren't counted or removed.",
            Adjust = way => { set.SharedRoom = Rooms[(Array.FindIndex(Rooms, r => r.Room == set.SharedRoom) + way + Rooms.Length) % Rooms.Length].Room; set.Save(); },
        };
        if (used > 0) yield return new("Remove all downloads", () => _retro.Host.ShowMenu(() => [new($"Remove {Bytes(used)}", async () => { await Task.Run(s.RemoveAll); Fill(); }) { Icon = MenuIcons.Trash, Help = "Removes them from this PC only. Saves are kept." }, new("Cancel", () => { }) { Icon = MenuIcons.Previous }], "Games on this PC"), Then.Stay) { Icon = MenuIcons.Trash, Help = "Removes them from this PC only. The games stay on the server, and saves are kept." };
        foreach (var (g, n) in here.Take(300))
        {
            var kept = set.Kept.Contains(g.Id);
            yield return new(g.Title, () => _retro.Host.ShowMenu(() =>
            [
                new(kept ? "Remove automatically when space is needed" : "Always keep on this PC", () => { if (!set.Kept.Remove(g.Id)) set.Kept.Add(g.Id); Now(); }) { Icon = kept ? MenuIcons.Clock : MenuIcons.Check },
                new("Remove from this PC", () => s.Keep(g, false)) { Icon = MenuIcons.Trash, Help = "The game stays on the server, and saves are kept." },
            ], g.Title, LibraryScreen.CardOf(_retro, g)), Then.Stay) { Icon = MenuIcons.Pad, Value = () => (kept ? "Kept on this PC · " : "") + Bytes(n), Help = g.Console.Name };
        }
    }

    public override void OnShown() => Fill();
    public override void Close() { _closed = true; _retro.Shared.Changed -= Fill; _retro.Library.Changed -= OnLibrary; }
    public override bool OnNav(Nav key) => _list.OnNav(key) || key is Nav.Up or Nav.Down or Nav.Left or Nav.Right;
}
