using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>A place in a guide: the page, which piece of it is at the top of the screen, and how much of that piece is above it, from 0 to 1.</summary>
internal sealed record GuidePlace(string Address, int At = 0, double Part = 0);

/// <summary>
/// A game guide as a page. It is the page of the site itself, as in any browser: nothing of it is copied, kept or changed, for most guides belong to those who
/// wrote them. StrategyWiki is there because its texts are free to use (CC BY-SA). GameFAQs is not: its terms are said to forbid showing its guides inside
/// other programs. A guide of somebody's own, a file beside the game, comes first when there is one, see <see cref="Papers.OwnGuide"/>.
/// The buttons move in it by <c>guide.js</c>, so the browser never has the keyboard.
/// </summary>
internal sealed class GuideScreen : Screen
{
    public const string Site = "StrategyWiki";
    private const string Host = "strategywiki.org", Home = "https://" + Host + "/wiki/";
    private const double Low = 76;
    private static readonly int[] Sizes = [75, 100, 125, 150, 175, 200];

    private readonly Retro _retro;
    private readonly Game _game;
    private readonly WebView2 _view = new() { DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 14, 16, 19), Visibility = Visibility.Hidden };
    private readonly TextBlock _title = Pieces.OneLine("Game guide", 24, bold: true, maxWidth: 760), _note = Ui.Label("Loading guide…", 28, maxWidth: 1000);
    private readonly StackPanel _keys = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 36, 0) };
    private readonly string? _own;
    /// <summary>The file is shown, and not the site.</summary>
    private bool _mine;
    private GuidePlace? _want;
    /// <summary>How many pages were opened from the first one on, for Back.</summary>
    private int _deep;
    private bool _closed, _leaving, _back;
    /// <summary>The page itself is there, and not a check or an error of the site in its place.</summary>
    private bool _there;

    /// <summary>Opens the guide of a game where somebody last was in it.</summary>
    /// <param name="site">The one on the web, though there is one of their own.</param>
    /// <param name="over">Holds a file with a guide over the game that runs.</param>
    public static void Open(Retro r, Game g, bool site = false, Action<Wish, string?>? over = null)
    {
        var own = Papers.OwnGuide(g);
        // Windows draws the pages of a PDF, and those are turned as those of a manual are.
        if (over is not null && IsPdf(own) && !site && HeldOver.Can(g)) over(Wish.Manual, own);
        else r.Host.Open(IsPdf(own) && !site ? new BoxScreen(r, g, Wish.Manual, tells: false, guide: own) : new GuideScreen(r, g, IsPdf(own) ? null : own));
    }
    public static bool IsPdf(string? file) => file?.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) == true;

    private GuideScreen(Retro retro, Game game, string? own)
    {
        (_retro, _game, _own, _mine) = (retro, game, own, own is not null && retro.Settings.Of(game).GuideOnline != true);
        Background = Ui.Background;
        RowDefinitions.Add(new());
        RowDefinitions.Add(new() { Height = new GridLength(Low) });
        (_note.HorizontalAlignment, _note.VerticalAlignment, _note.TextAlignment, _note.LineHeight) = (HorizontalAlignment.Center, VerticalAlignment.Center, TextAlignment.Center, 40);
        Children.Add(_note);
        Children.Add(_view);
        (_title.VerticalAlignment, _title.Margin) = (VerticalAlignment.Center, new Thickness(36, 0, 0, 0));
        var bar = new Grid { Background = Ui.Panel, Children = { _title, _keys } };
        SetRow(bar, 1);
        Children.Add(bar);
        InHand.While(this, Hints);
        // A click in the page gives it the keyboard, and the arrows would be lost to it.
        _view.GotFocus += (_, _) => Dispatcher.BeginInvoke(TakeKeys);
        _view.PreviewKeyDown += (_, e) => e.Handled = true;
        SizeChanged += (_, _) => Zoom();
        Begin();
    }

    private void TakeKeys() { if (!_closed) { _retro.Host.Window.Focus(); Keyboard.Focus(_retro.Host.Window); } }

    // ---- The browser ----

    private async void Begin()
    {
        try
        {
            // One of its own, away from the streaming services and their sign-ins.
            var all = await CoreWebView2Environment.CreateAsync(null, Path.Combine(_retro.Host.Data, "guides"));
            if (_closed) return;
            await _view.EnsureCoreWebView2Async(all);
            if (_closed) return;
            var web = _view.CoreWebView2;
            web.IsMuted = true;
            var s = web.Settings;
            (s.AreDevToolsEnabled, s.AreDefaultContextMenusEnabled, s.AreBrowserAcceleratorKeysEnabled, s.AreHostObjectsAllowed, s.IsStatusBarEnabled) = (false, false, false, false, false);
            (s.IsPasswordAutosaveEnabled, s.IsGeneralAutofillEnabled, s.IsZoomControlEnabled, s.IsSwipeNavigationEnabled) = (false, false, false, false);
            web.PermissionRequested += (_, e) => (e.State, e.Handled) = (CoreWebView2PermissionState.Deny, true);
            web.DownloadStarting += (_, e) => (e.Cancel, e.Handled) = (true, true);
            web.NewWindowRequested += (_, e) => { e.Handled = true; if (Allowed(e.Uri)) web.Navigate(e.Uri); else if (e.IsUserInitiated) Elsewhere(); };
            web.NavigationStarting += (_, e) => { if (!Allowed(e.Uri)) { e.Cancel = true; if (e.IsUserInitiated) Elsewhere(); } else _there = false;  };
            web.HistoryChanged += (_, _) => Hints();
            web.DocumentTitleChanged += (_, _) => _title.Text = Named(web.DocumentTitle);
            web.WebMessageReceived += (_, e) => { if (e.Source == web.Source) Keep(e.Source, e.WebMessageAsJson); };
            web.NavigationCompleted += (_, e) => Arrived(e);
            web.ProcessFailed += (_, e) => { _retro.Host.Log($"the page of the guide: {e.ProcessFailedKind}"); Dispatcher.BeginInvoke(() => Fail("The guide stopped responding.")); };
            using (var script = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("guide.js")!)) await web.AddScriptToExecuteOnDocumentCreatedAsync(script.ReadToEnd());
            if (_closed) return;
            Zoom();
            Go();
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or System.Runtime.InteropServices.COMException or InvalidOperationException or ObjectDisposedException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            _retro.Host.Log($"the guide of {_game.Title}: {e.Message}");
            Fail(e is WebView2RuntimeNotFoundException ? "Game guides need the Microsoft Edge WebView2 Runtime, which is free from Microsoft and normally part of Windows." : "Couldn't open the guide.");
        }
    }

    private CoreWebView2? Web => _closed ? null : _view.CoreWebView2;
    private string File => new Uri(_own!).AbsoluteUri;

    /// <summary>To where they last were, or to where the guide begins.</summary>
    private void Go(bool start = false)
    {
        var record = _retro.Settings.Of(_game);
        var known = start ? null : _mine ? record.OwnGuide : record.Guide;
        // A file that has moved since is opened where it is now.
        _want = _mine ? new(File, known?.At ?? 0, known?.Part ?? 0) : known is not null && Allowed(known.Address) ? known : new(Search(_game.Title));
        // A page that says nothing of its colours is black on white, as in a browser. A text file has colours of its own for the dark.
        var paper = _mine && !_own!.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);
        _view.DefaultBackgroundColor = paper ? System.Drawing.Color.White : System.Drawing.Color.FromArgb(255, 14, 16, 19);
        if (Web is { } web) web.Profile.PreferredColorScheme = paper ? CoreWebView2PreferredColorScheme.Light : CoreWebView2PreferredColorScheme.Dark;
        _deep = 0;
        Wait("Loading guide…");
        Web?.Navigate(_want.Address);
    }

    /// <summary>The page with this name, or else what a search finds.</summary>
    internal static string Search(string title) => $"{Home}Special:Search?search={Uri.EscapeDataString(title)}&go=Go";

    /// <summary>The page with all pages of a guide. Every guide there has one, and its pages are below its own name.</summary>
    internal static string? Contents(string address) => Fits(address, null) && new Uri(address).AbsolutePath is var path && path.StartsWith("/wiki/", StringComparison.Ordinal)
        && path[6..].Split('/')[0] is { Length: > 0 } name && !name.Contains(':') ? $"{Home}{name}/Table_of_Contents" : null;

    private bool Allowed(string address) => Fits(address, _mine ? File : null);
    /// <summary>Only the site is shown here, or the file.</summary>
    internal static bool Fits(string address, string? file) => Uri.TryCreate(address, UriKind.Absolute, out var to)
        && (file is not null ? to.IsFile && to.LocalPath.Equals(new Uri(file).LocalPath, StringComparison.OrdinalIgnoreCase)
            : to.Scheme == "https" && to.UserInfo.Length == 0 && (to.Host == Host || to.Host.EndsWith("." + Host, StringComparison.Ordinal)));

    private static string Named(string title) => title.Split(" — ")[0].Trim() is { Length: > 0 } t ? t : "Game guide";

    private void Arrived(CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_closed || e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
        if (!e.IsSuccess && e.HttpStatusCode == 0) { Fail(_mine ? "Couldn't open this file." : $"{Site} isn't responding.\nCheck the internet connection."); return; }
        (_note.Text, _view.Visibility) = ("", Visibility.Visible);
        // The site may check the browser first, which goes by itself or asks for a click. The guide follows, so the place waits for it.
        if (!e.IsSuccess && e.HttpStatusCode is 403 or 429 or 503) { Hints(); return; }
        _there = e.IsSuccess;
        if (_want is { } to)
        {
            _want = null;
            if (to.At > 0 || to.Part > 0) Run(FormattableString.Invariant($"vibecastGuide.go({to.At},{to.Part:0.####})"));
        }
        else if (_back) _deep = Math.Max(0, _deep - 1);
        else _deep++;
        _back = false;
        if (Web is { } web) Keep(web.Source, null);
        Hints();
    }

    private void Wait(string text) => (_note.Text, _view.Visibility) = (text, Visibility.Hidden);
    private void Fail(string why)
    {
        if (_closed) return;
        Wait(why + "\n\n" + InHand.Say("Press Back."));
    }
    private void Elsewhere() => _retro.Host.Tell("Link not opened", "It leads to another website.", MenuIcons.About);

    /// <param name="place">What the page said, which is not trusted. Null for its top.</param>
    private void Keep(string address, string? place)
    {
        if (_closed || !_there || !Allowed(address)) return;
        var record = _retro.Settings.Of(_game);
        var was = _mine ? record.OwnGuide : record.Guide;
        // The first word about a page says nothing of the place in it, which may be known.
        if (Read(address, place) is not { } now || place is null && was?.Address == address || was == now) return;
        if (_mine) record.OwnGuide = now; else record.Guide = now;
        _retro.Settings.Save();
    }

    internal static GuidePlace? Read(string address, string? place)
    {
        if (place is null) return new(address);
        try
        {
            using var all = JsonDocument.Parse(place);
            if (all.RootElement is not { ValueKind: JsonValueKind.Object } o || !o.TryGetProperty("at", out var at) || !o.TryGetProperty("part", out var part)) return null;
            return at.ValueKind == JsonValueKind.Number && at.TryGetInt32(out var n) && n >= 0 && part.ValueKind == JsonValueKind.Number && part.GetDouble() is >= 0 and <= 1 and var p ? new(address, n, Math.Round(p, 4)) : null;
        }
        catch (JsonException) { return null; }
    }

    private async void Run(string script) => await Ask(script);
    private async Task<string?> Ask(string script)
    {
        try { return Web is { } web ? await web.ExecuteScriptAsync($"window.vibecastGuide&&{script}") : null; }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException or ObjectDisposedException) { return null; }
    }

    /// <summary>Letters that can be read from the couch, however large the screen is.</summary>
    private void Zoom()
    {
        if (Web is null || ActualHeight <= 0) return;
        var pixels = PlayScreen.ScaleOf(this);
        var windows = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _view.ZoomFactor = Math.Clamp(pixels / windows * 1.5 * _retro.Settings.GuideSize / 100, 0.25, 5);
    }

    // ---- Words and buttons ----

    private void Hints()
    {
        if (_closed) return;
        _keys.Children.Clear();
        var mouse = InHand.With == Hand.Mouse;
        void Add(Nav does, string? key, string says)
        {
            var one = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(34, 0, 0, 0) };
            if (!mouse && key is not null) one.Children.Add(Pieces.OneLine(key, 22, bold: true).Margin(0, 0, 10, 0));
            one.Children.Add(Pieces.OneLine(says, 22, mouse ? Ui.Text : Ui.Dim));
            one.MouseLeftButtonUp += (_, e) => { e.Handled = true; OnNav(does); };
            _keys.Children.Add(one);
        }
        if (!mouse)
        {
            Add(Nav.Down, "\u2191  \u2193", "Scroll");
            Add(Nav.Right, "\u2190  \u2192", "Choose link");
            Add(Nav.Select, InHand.Name(Nav.Select), "Open");
        }
        Add(Nav.Menu, InHand.Name(Nav.Menu), "Options");
        Add(Nav.Back, InHand.Name(Nav.Back), Returns ? "Previous page" : "Close");
    }

    private bool Returns => _deep > 0 && Web?.CanGoBack == true;

    public override bool OnNav(Nav key)
    {
        switch (key)
        {
            case Nav.Back when Returns: _back = true; Web!.GoBack(); break;
            case Nav.Back or Nav.Stop: Leave(); break;
            case Nav.Up or Nav.Down: Run($"vibecastGuide.scroll({(key == Nav.Up ? "-0.35" : "0.35")})"); break;
            case Nav.PageUp or Nav.PageDown: Run($"vibecastGuide.scroll({(key == Nav.PageUp ? "-0.85" : "0.85")})"); break;
            case Nav.Left or Nav.Right: Run($"vibecastGuide.link({(key == Nav.Left ? -1 : 1)})"); break;
            case Nav.Select: Run("vibecastGuide.press()"); break;
            case Nav.Menu: _retro.Host.ShowMenu(Options, "Game guide", null, TakeKeys); break;
        }
        return true;
    }

    private IEnumerable<MenuItem> Options()
    {
        yield return new("Go to start", () => Go(true)) { Icon = MenuIcons.Previous, Help = _mine ? "The top of your guide." : $"What {Site} has for {_game.Title}." };
        if (!_mine && Web is { } web && Contents(web.Source) is { } all)
            yield return new("Table of contents", () => web.Navigate(all)) { Icon = MenuIcons.Rows, Help = "All pages of this guide." };
        if (!_mine) yield return new("Search", Write, Then.Leave) { Icon = GameMenu.Map, Help = $"Finds another page on {Site}." };
        yield return new("Text size", () => { }, Then.Stay)
        {
            Icon = MenuIcons.Settings, Value = () => $"{_retro.Settings.GuideSize} %", Help = "Left and Right change it, for all guides.",
            Adjust = way => { _retro.Settings.GuideSize = Sizes[Math.Clamp(Array.IndexOf(Sizes, _retro.Settings.GuideSize) + way, 0, Sizes.Length - 1)]; _retro.Settings.Save(); Zoom(); },
        };
        if (_own is not null) yield return new(_mine ? $"Open {Site}" : "Open your guide", () => { _mine = !_mine; _retro.Settings.Of(_game).GuideOnline = !_mine; _retro.Settings.Save(); Go(); }) { Icon = GameMenu.Book, Help = _mine ? "The guide on the web." : Path.GetFileName(_own) };
        yield return new("Close guide", Leave) { Icon = MenuIcons.Leave, Help = "Next time, it opens at this place." };
    }

    private void Write() => _retro.Host.Write("Search the guide", $"Searches {Site}.", "", 80, text =>
    {
        if (string.IsNullOrWhiteSpace(text)) return Task.FromResult<string?>("Type what to look for.");
        Web?.Navigate(Search(text.Trim()));
        return Task.FromResult<string?>(null);
    });

    /// <summary>The page is asked once more where one is, for it says so only when it has stood still for a moment.</summary>
    private async void Leave()
    {
        if (_leaving || _closed) return;
        _leaving = true;
        if (Web is { } web && _view.Visibility == Visibility.Visible && Ask("vibecastGuide.where()") is var place && await Task.WhenAny(place, Task.Delay(300)) == place && await place is { Length: > 5 } said) Keep(web.Source, said);
        if (!_closed) _retro.Host.CloseScreen();
    }

    public override void OnShown() => TakeKeys();
    public override void Close()
    {
        if (_closed) return;
        _closed = true;
        _view.Dispose();
        _retro.Host.Window.Focus();
    }
}
