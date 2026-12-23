using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VibeCast.Retro;

/// <summary>How far copying is: the whole and the game it is at, how fast it goes and how long it takes. At the end it says what became of all.</summary>
internal sealed class CopyScreen : ListPage
{
    private const double Wide = 1200;
    private readonly TextBlock _share = Ui.Label("", 84, bold: true), _left = Ui.Label("", 34, bold: true), _much = Ui.Label("", 25, Ui.Dim), _one = Ui.Label("", 24), _oneMuch = Ui.Label("", 24, Ui.Dim);
    private readonly Bar _whole = new(Wide, 16, Ui.Accent), _part = new(Wide, 6, Ui.Dim);
    private (int, int, bool, bool, bool) _shown;

    /// <summary>A line that fills up.</summary>
    private sealed class Bar : Border
    {
        private readonly ScaleTransform _to = new(0, 1);
        public Bar(double wide, double high, Brush colour)
        {
            (Width, Height, Background, CornerRadius, ClipToBounds) = (wide, high, Ui.PanelHigh, new CornerRadius(high / 2), true);
            HorizontalAlignment = HorizontalAlignment.Left;
            Child = new Border { Background = colour, CornerRadius = new CornerRadius(high / 2), RenderTransform = _to };
        }
        public void Set(double share) => _to.ScaleX = Math.Clamp(share, 0, 1);
    }

    private Copying Copy => Retro.Shared.Copy;
    private static CopyScreen? _open;
    /// <summary>Somebody has the page in front of them.</summary>
    internal static bool Seen => _open is { IsVisible: true } p && !p.Retro.Host.Playing;

    public CopyScreen(Retro retro) : base(retro, "Copying to the server")
    {
        foreach (var t in new[] { _left, _much, _one }) (t.TextWrapping, t.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        (_one.MaxWidth, _share.MinWidth) = (Wide - 330, 230);
        var words = Ui.Stack(_left, _much.Margin(0, 4, 0, 0));
        (words.VerticalAlignment, words.MaxWidth) = (VerticalAlignment.Center, Wide - 260);
        var now = new DockPanel { Width = Wide, HorizontalAlignment = HorizontalAlignment.Left };
        DockPanel.SetDock(_oneMuch, Dock.Right);
        now.Children.Add(_oneMuch);
        now.Children.Add(_one);
        Top(Ui.Stack(new StackPanel { Orientation = Orientation.Horizontal, Children = { _share, words.Margin(20, 8, 0, 0) } }, _whole.Margin(0, 6, 0, 22), now, _part.Margin(0, 8, 0, 8)), 260);
        Copy.Changed += OnCopy;
        Fill();
        Tell();
    }

    private void OnCopy()
    {
        Tell();
        // The list only follows when something in it is another one now.
        var now = (Copy.All.Count, Copy.All.Count(c => c.Why is not null), Copy.Running, Copy.Paused, Copy.Gentle);
        if (now == _shown && !(Copy.All.Count(c => c.Waits) <= Next)) return;
        _shown = now;
        Fill();
    }

    private void Tell()
    {
        var c = Copy;
        var (done, not) = (c.All.Count(i => i.Done), c.All.Count(i => i.Why is not null));
        _share.Text = $"{Math.Floor(c.Share * 100):0}%";
        _whole.Set(c.Share);
        var of = $"{SharedScreen.Bytes(c.Copied)} of {SharedScreen.Bytes(c.Total)}, {done:N0} of {Count(c.All.Count)}";
        if (c.All.Count == 0) (_share.Text, _left.Text, _much.Text) = ("", "No games are being copied", "To copy games, choose Add games to the server.");
        else if (c.Over) (_left.Text, _much.Text) = (Result(c), Details(c, true));
        else if (c.Paused) (_left.Text, _much.Text) = (c.Problem is null ? "Paused" : "Stopped", of);
        else if (!c.Running) (_left.Text, _much.Text) = ("Waiting for the server", of);
        else (_left.Text, _much.Text) = (c.Away ? "Waiting for the server" : c.Left is { } t ? Upper(Copying.Say(t)) + " left" : "Calculating time left", of + (c.Speed is { } s && !c.Away ? $", {SharedScreen.Bytes((long)s)}/s" : ""));
        (_one.Text, _oneMuch.Text) = c.Now is { } now ? (now.What.Title, $"{SharedScreen.Bytes(c.Part)} of {SharedScreen.Bytes(now.What.Size)}") : ("", "");
        _part.Set(c.Now is { } n && n.What.Size > 0 ? (double)c.Part / n.What.Size : 0);
        _part.Visibility = c.Now is null ? Visibility.Hidden : Visibility.Visible;
        Explain();
    }

    private static string Upper(string s) => char.ToUpperInvariant(s[0]) + s[1..];
    private static string Count(int n) => n == 1 ? "1 game" : $"{n:N0} games";

    /// <summary>In a few words what became of them.</summary>
    internal static string Result(Copying c)
    {
        var (done, not) = (c.All.Count(i => i.Done), c.All.Count(i => i.Why is not null));
        return done == 0 ? not == 1 ? $"Couldn't copy {c.All[0].What.Title}" : $"Couldn't copy {Count(not)}"
            : not > 0 ? $"{done:N0} of {Count(done + not)} copied" : done == 1 ? $"{c.All.First(i => i.Done).What.Title} copied" : $"{Count(done)} copied";
    }

    internal static string Details(Copying c, bool here = false)
    {
        var size = c.All.Where(i => i.Done).Sum(i => i.What.Size);
        return size == 0 ? here ? "See the list below for details." : "For details, open Games copied in the VibeCast menu." : $"{SharedScreen.Bytes(size)} in {Copying.Say(c.Took).Replace("about ", "")}.{(c.All.Any(i => i.Why is not null) ? " Some games were skipped." : " Everyone on the server can play them now.")}";
    }

    protected override string? Said => Copy.Running || Copy.Problem is null ? null : Copy.Problem;
    private const int Next = 30;

    protected override IEnumerable<MenuItem> Items()
    {
        var c = Copy;
        var waiting = c.All.Where(i => i.Waits).ToList();
        if (c.Running)
        {
            yield return new("Pause", c.Pause, Then.Stay) { Icon = MenuIcons.Pause, Help = c.Gentle ? "Something is playing, so copying slows down when the connection is busy." : "You can leave this page. Copying continues in the background, and resumes if you close VibeCast." };
            yield return new("Stop", Stop, Then.Stay) { Icon = MenuIcons.Stop, Help = "Cancels the remaining games. Games already copied stay on the server." };
        }
        else if (waiting.Count > 0)
        {
            yield return new("Resume", () => _ = c.Go(), Then.Stay) { Icon = MenuIcons.Play, Help = "Continues where it stopped." };
            yield return new("Stop", Stop, Then.Stay) { Icon = MenuIcons.Stop, Help = "Cancels the remaining games. Games already copied stay on the server." };
        }
        else
        {
            if (c.All.Any(i => i.Why is not null)) yield return new("Retry skipped games", () => _ = c.Again(), Then.Stay) { Icon = MenuIcons.Reload, Help = "Tries to copy the skipped games again." };
            yield return new("Done", () => { c.Clear(); Retro.Host.CloseScreen(); }, Then.Stay) { Icon = MenuIcons.Check, Help = "Closes this page." };
        }
        if (c.All.Where(i => i.Why is not null).ToList() is { Count: > 0 } not)
        {
            yield return MenuItem.Heading($"Skipped: {not.Count:N0}");
            foreach (var i in not) yield return new(i.What.Title, () => { }, Then.Stay) { Icon = MenuIcons.About, Value = () => i.What.Console.Name, Help = i.Why };
        }
        waiting.RemoveAll(i => i == c.Now);
        if (waiting.Count == 0) yield break;
        yield return MenuItem.Heading($"Waiting: {Count(waiting.Count)}");
        foreach (var i in waiting.Take(Next)) yield return new(i.What.Title, () => { }, Then.Stay) { Icon = MenuIcons.Pad, Value = () => SharedScreen.Bytes(i.What.Size), Help = i.What.Console.Name };
        if (waiting.Count > Next) yield return new($"And {waiting.Count - Next:N0} more", () => { }, Then.Stay) { Icon = MenuIcons.Rows };
    }

    private void Stop() => Retro.Host.ShowMenu(() => [new("Stop copying", Copy.Stop) { Icon = MenuIcons.Stop, Help = "Games already copied stay on the server. You can copy the rest later." }, new("Keep copying", () => { }) { Icon = MenuIcons.Play }], "Copying");

    public override void OnShown() { _open = this; Fill(); Tell(); }
    public override void Close() { base.Close(); if (_open == this) _open = null; Copy.Changed -= OnCopy; }

    // ---- In VibeCast's menu ----

    /// <summary>One line while there is something to say, with what can be done about it behind it.</summary>
    internal static IEnumerable<MenuItem> Lines(Retro r)
    {
        var c = r.Shared.Copy;
        if (c.All.Count == 0) yield break;
        yield return new(c.Over ? "Games copied" : "Copying games", () => { })
        {
            Icon = MenuIcons.Folder, Help = c.Over ? Result(c) + ". " + Details(c) : c.Problem ?? $"{SharedScreen.Bytes(c.Copied)} of {SharedScreen.Bytes(c.Total)} are on the server.",
            Value = () => c.Over ? "" : c.Paused ? $"{c.Share:P0}, paused" : c.Left is { } t ? $"{c.Share:P0}, {Copying.Say(t)} left" : $"{c.Share:P0}", Progress = () => c.Over ? null : c.Share,
            Sub = () => Inside(r, c),
        };
    }

    private static IEnumerable<MenuItem> Inside(Retro r, Copying c)
    {
        if (c.Running) yield return new("Pause", c.Pause) { Icon = MenuIcons.Pause, Help = c.Now is { } now ? $"Now: {now.What.Title}." : null };
        else if (!c.Over) yield return new("Resume", () => _ = c.Go()) { Icon = MenuIcons.Play, Help = "Continues where it stopped." };
        // The page lies under a film or a game, and nothing that plays should have to end for it.
        if (!r.Host.Playing) yield return new("View details", () => r.Host.Open(new CopyScreen(r)), Then.Leave) { Icon = MenuIcons.Rows, Help = "Shows each game, the speed and what's left." };
        else yield return new("View details", () => { }) { Icon = MenuIcons.Rows, Help = "Stop playback first to view details." };
        if (c.Over) yield return new("Dismiss", c.Clear) { Icon = MenuIcons.Check };
    }
}
