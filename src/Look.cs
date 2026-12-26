using VibeCast.Core;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace VibeCast.Retro;

/// <summary>Everything of the plugin that its pages share.</summary>
internal sealed record Retro(IPluginHost Host, RetroSettings Settings, Library Library, Pads Pads)
{
    /// <summary>The filter that draws a game without a filter: its own pixels, and nothing else.</summary>
    public const string Plain = "sharp";
    /// <summary>What can be chosen for a game. The one above is there already, as Plain.</summary>
    public IReadOnlyList<VideoFilter> Filters => [.. Host.Filters.Where(f => f.Id != Plain)];

    /// <summary>The server refused, or the connection broke. Nothing that a program did wrong.</summary>
    public static bool Trouble(Exception e) => VibeCast.Retro.Shared.IsTrouble(e);

    /// <summary>The games of the VibeCast server.</summary>
    public Shared Shared { get; } = new(Host.Server, Settings, Library, Host.Data, Host.Log);
    /// <summary>Discs from archives.</summary>
    public Unpacked Unpacked { get; } = new(Host.Data, () => Settings.DiscRoom is { } most ? (long)most << 30 : null, Host.Log);
    /// <summary>Games of whoever hosts the party, for as long as it lasts.</summary>
    public Far.Borrowed Borrowed => field ??= new(Host.Server, Host.Data, Unpacked.Forget, Host.Log);
    /// <summary>The pictures of games as they came, also those that the server keeps.</summary>
    public ArtShelf Shelf { get; } = new(Host.Server, Host.Data, () => Settings.Covers, () => Pads.Taken || Host.Playing, Host.Log, new ArtSites(Host.Log, null, Archive).Fetch);
    /// <summary>What magazines gave to games, and how known they are.</summary>
    public Ratings Ratings { get; } = new(Host.Data, () => Settings.Covers, Host.Log);
    /// <summary>The Internet Archive, where everything from here takes turns.</summary>
    private static readonly Archive Archive = new();
    public Art Art => field ??= new(Host, Settings, Shelf, Archive);
    public Papers Papers => field ??= new(Host.Data, Settings, Shelf, Host.Log, Archive);
    public SaveSync Saves { get; } = new(Host.Server, Settings, Library, Host.Data, Host.Log, Host.Later, () => Host.Profile);
    /// <summary>The boxes of the list. While a game runs, nothing is fetched.</summary>
    public Boxes Boxes => field ??= new(Host.Data, Settings, Shelf, () => Pads.Taken, Host.Log);
    /// <summary>The width of the page, in units of a screen 1080 high.</summary>
    public double Wide => Math.Max(1000, Host.ViewSize.Width / Math.Max(0.1, Host.UiScale));
    public double High => Math.Max(700, Host.ViewSize.Height / Math.Max(0.1, Host.UiScale));
    public Action? FiltersOrGamesChanged;
    /// <summary>A game of a party is streamed from now on, or everybody runs it.</summary>
    public event Action? NetplayChanged;
    public void Netplay(bool on)
    {
        if (Settings.Netplay == on) return;
        Settings.Netplay = on;
        Settings.Save();
        NetplayChanged?.Invoke();
    }
    public void TakeOver(bool on) { Settings.TakeOver = on; Settings.Save(); NetplayChanged?.Invoke(); }
    /// <summary>The games of whoever hosts the party.</summary>
    public Far.HostGames Theirs { get; } = new(Host, Library, Settings);
    /// <summary>The games that are shown: one's own, or those of the host.</summary>
    public List<Game> Games => Theirs.Shown ? Theirs.Games : Library.Games;
    /// <summary>The game of somebody else that is on here now.</summary>
    public Far.FarScreen? With { get; set; }
    /// <summary>What the party's popup offers the host about the game that runs here.</summary>
    public Func<IEnumerable<MenuItem>>? PartyLines { get; set; }
    /// <summary>The game somebody looked at last, for the other ways to show the games.</summary>
    public string? At { get; set; }
    /// <summary>The game somebody was at last in each part of the game room, for when they come back to it.</summary>
    public Dictionary<string, string> Spots { get; } = [];
}

/// <summary>The boxes of games and pictures out of them. From a picture that lies beside the game, or from the collection of libretro.</summary>
internal sealed class Art(IPluginHost host, RetroSettings settings, ArtShelf shelf, Archive? archive = null)
{
    public static readonly string[] Endings = [".png", ".jpg", ".jpeg"];
    public static string? Address(GameSystem of, string folder, int? number) => number is { } n && Facts.Of(of).Pictures is var all && n < all.Length
        ? $"https://raw.githubusercontent.com/libretro-thumbnails/{of.Collection.Replace(' ', '_')}/master/{folder}/{Uri.EscapeDataString(all[n])}.png" : null;

    /// <summary>Where a picture of its box may be, the best place first. The collection of libretro has none of many prototypes, but there can be a scan. For the Macintosh it has the boxes of the same games for DOS.</summary>
    public static List<string> Boxes(Game g)
    {
        var (first, scan) = (Address(g.Console, "Named_Boxarts", g.Fact?.Box), Papers.Side(g, BoxSide.Front));
        return [.. (g.Console.Id == Mac.Id ? new[] { scan, Papers.Made(g), first } : [first, scan]).OfType<string>()];
    }

    /// <summary>A picture that lies beside the game, with the same name.</summary>
    public static string? Own(Game g) => Endings.Select(e => System.IO.Path.ChangeExtension(g.Path, e)).FirstOrDefault(File.Exists);

    /// <summary>The picture of its box. When it can't be had now, it is asked for a few times more.</summary>
    public async Task<BitmapSource?> Cover(Game g, int width)
    {
        foreach (var pause in new[] { 3, 15, 60, 0 })
            try { return await Box(g, width); }
            catch (IOException) { if (pause > 0) await Task.Delay(pause * 1000); }
        return null;
    }

    /// <summary>The same, but once. Null when there is none. An <see cref="IOException"/> says that it may be there later.</summary>
    public async Task<BitmapSource?> Box(Game g, int width)
    {
        if (await Task.Run(() => Own(g)) is { } own) return await Task.Run(() => Open(own, width));
        if (!settings.Covers) return null;
        Exception? away = null;
        foreach (var url in Boxes(g))
            try { if (await Load(url, width) is { } picture) return picture; }
            catch (Exception e) when (e is IOException or System.Net.Http.HttpRequestException or OperationCanceledException) { away = e; }
        return away is null ? null : throw new IOException(away.Message, away);
    }

    /// <summary>Gets the picture of its box before anybody asks for it. False when there was nothing to get. An <see cref="IOException"/> says that it may be there later.</summary>
    public async Task<bool> Ahead(Game g)
    {
        if (!settings.Covers) return false;
        foreach (var url in Boxes(g))
        {
            if (shelf.Here(url)) return false;
            try { if (await shelf.Get(url).ConfigureAwait(false) is not null) return true; }
            catch (Exception e) when (e is System.Net.Http.HttpRequestException or OperationCanceledException) { throw new IOException(e.Message, e); }
        }
        return false;
    }

    /// <summary>The label of a game, or this side of its box, is on this PC or on the server.</summary>
    public bool Close(Game g, BoxSide? side) => (side is { } s ? Papers.Side(g, s) : Room.Stickers.Address(g)) is { } url && shelf.Close(url);

    /// <summary>A scan of its cartridge or its disc, as large as it is. Null when there is none. An <see cref="IOException"/> says that it may be there later.</summary>
    public Task<BitmapSource?> Scan(Game g) => Scan(g, Room.Stickers.Address(g));

    /// <summary>A scan of a side of its box, as large as it is or this wide. It is kept, so that it is asked for only once. No front when somebody put a picture of their own beside the game.</summary>
    public async Task<BitmapSource?> Side(Game g, BoxSide side, int width = 0, bool held = false)
    {
        if (side == BoxSide.Front && await Task.Run(() => Own(g)).ConfigureAwait(false) is not null) return null;
        if (Papers.Part(g, side, held) is not { } part) return null;
        var url = part.Address;
        if (!part.Slow) shelf.Adopt(url, System.IO.Path.Combine(host.Data, "scans", Uri.UnescapeDataString(url[(url.LastIndexOf('/') + 1)..])));
        // The boxes that lie there by themselves were scanned twice as finely as anybody sees, and would take a lot of memory.
        var enough = part.Whole ? width : part.Slow && !url.Contains(".zip/") ? g.Console.Id == "n64" ? 3200 : 1700 : 0;
        return await Scan(g, url, enough).ConfigureAwait(false) is { } scan ? Taken(scan, part) : null;
    }

    /// <summary>The same for somebody who holds the box and waits for it. Null as well when it takes too long, and then it is there the next time.</summary>
    public async Task<BitmapSource?> Held(Game g, BoxSide side)
    {
        if (Papers.Part(g, side, true) is not { Slow: true } part || shelf.Close(part.Address)) return await Side(g, side, 0, true).ConfigureAwait(false);
        archive?.Hurry();
        try { return await Side(g, side, 0, true).WaitAsync(TimeSpan.FromSeconds(12)).ConfigureAwait(false); }
        catch (Exception e) when (e is TimeoutException || e is IOException && Papers.Part(g, side) is { Slow: false })
        {
            // Of the spine there may be a small picture, too.
            return Papers.Part(g, side) is { Slow: false } ? await Side(g, side).ConfigureAwait(false) : null;
        }
    }

    /// <summary>A side out of the scan that shows it.</summary>
    internal static BitmapSource Taken(BitmapSource scan, Cut part)
    {
        if (part.Whole) return scan;
        int w = scan.PixelWidth, h = scan.PixelHeight, x = Math.Clamp((int)Math.Round(part.X * w), 0, w - 1), y = Math.Clamp((int)Math.Round(part.Y * h), 0, h - 1);
        BitmapSource cut = new CroppedBitmap(scan, new Int32Rect(x, y, Math.Clamp((int)Math.Round(part.W * w), 1, w - x), Math.Clamp((int)Math.Round(part.H * h), 1, h - y)));
        if (part.Turn != 0) cut = new TransformedBitmap(cut, new RotateTransform(90 * part.Turn));
        cut.Freeze();
        return cut;
    }

    private async Task<BitmapSource?> Scan(Game g, string? url, int width = 0)
    {
        if (!settings.Covers || url is null) return null;
        try { return await shelf.Get(url).ConfigureAwait(false) is { } bytes ? Open(bytes, width) : null; }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or OperationCanceledException) { throw new IOException(e.Message, e); }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or ArgumentException or System.Runtime.InteropServices.COMException) { host.Log($"the scan of {g.Title} can't be read: {e.Message}"); return null; }
    }

    public Task<BitmapSource?> Scene(Game g) => Find(Address(g.Console, "Named_Snaps", g.Fact?.Scene), 512);
    public Task<BitmapSource?> Opening(Game g) => Find(Address(g.Console, "Named_Titles", g.Fact?.Opening), 512);
    public Task<BitmapSource?> Logo(Game g) => Find(Address(g.Console, "Named_Logos", g.Fact?.Logo), 900);

    private async Task<BitmapSource?> Find(string? url, int width)
    {
        if (!settings.Covers || url is null) return null;
        try { return await Load(url, width); }
        catch (Exception e) when (e is IOException or System.Net.Http.HttpRequestException or OperationCanceledException) { return null; }
    }

    /// <summary>Null when there is none. Throws what a connection throws when it can't be had now.</summary>
    private async Task<BitmapSource?> Load(string url, int width)
    {
        if (_shown.TryGetValue((url, width), out var weak) && weak.TryGetTarget(out var shown)) return shown;
        BitmapSource? picture;
        try { picture = await Task.Run(async () => await shelf.Get(url).ConfigureAwait(false) is { } bytes ? Open(bytes, width) : null); }
        catch (Exception e) when (e is IOException or System.Net.Http.HttpRequestException or OperationCanceledException)
        {
            // VibeCast may have it from before the shelf was there.
            picture = await host.Picture(url, width);
            if (picture is null) throw;
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or ArgumentException or System.Runtime.InteropServices.COMException) { return null; }
        if (picture is not null) _shown[(url, width)] = new(picture);
        return picture;
    }
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(string, int), WeakReference<BitmapSource>> _shown = [];

    private static BitmapImage Open(byte[] bytes, int width)
    {
        var b = new BitmapImage();
        b.BeginInit();
        (b.CacheOption, b.CreateOptions, b.DecodePixelWidth, b.StreamSource) = (BitmapCacheOption.OnLoad, BitmapCreateOptions.IgnoreColorProfile, width, new MemoryStream(bytes, false));
        b.EndInit();
        b.Freeze();
        return b;
    }

    private static BitmapSource? Open(string file, int width)
    {
        try
        {
            var b = new BitmapImage();
            b.BeginInit();
            (b.CacheOption, b.DecodePixelWidth, b.UriSource) = (BitmapCacheOption.OnLoad, width, new Uri(file));
            b.EndInit();
            b.Freeze();
            return b;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>A picture so small that it is only a play of colours when it fills the screen. That costs nothing, unlike a blur.</summary>
    public static Task<BitmapSource> Mist(BitmapSource from) => Task.Run(() =>
    {
        var size = new ScaleTransform((double)MistW / from.PixelWidth, (double)MistH / from.PixelHeight);
        size.Freeze();
        BitmapSource small = new FormatConvertedBitmap(new TransformedBitmap(from, size), PixelFormats.Bgr32, null, 0);
        var bytes = new byte[small.PixelWidth * small.PixelHeight * 4];
        small.CopyPixels(bytes, small.PixelWidth * 4, 0);
        small = BitmapSource.Create(small.PixelWidth, small.PixelHeight, 96, 96, PixelFormats.Bgr32, null, bytes, small.PixelWidth * 4);
        small.Freeze();
        return small;
    });
    public const int MistW = 24, MistH = 14;
}

/// <summary>Drawings and small pieces that several pages use.</summary>
internal static class Pieces
{
    public static readonly Color[] Players = [Look.Rgb(0xE5564E), Look.Rgb(0x3F8AE8), Look.Rgb(0xEDB92E), Look.Rgb(0x4CB56A), Look.Rgb(0xA56BE0)];
    public static Color PlayerColour(int player) => Players[Math.Clamp(player, 0, Players.Length - 1)];

    public static Brush Solid(Color c, double opacity = 1)
    {
        var b = new SolidColorBrush(c) { Opacity = opacity };
        b.Freeze();
        return b;
    }

    public static Brush Slope(Color a, Color b, double angle)
    {
        var g = new LinearGradientBrush(a, b, angle);
        g.Freeze();
        return g;
    }

    /// <summary>A button as it looks on the controller, as a picture for what draws itself. Those with a name on them, such as RT, are wider than high.</summary>
    public static (ImageSource Picture, double Wide) Button(PadStyle style, PadButton b, double size, double unit)
    {
        var box = new Grid { Height = size, Children = { PadGlyph.Draw(style, size, b) } };
        box.Measure(new Size(double.PositiveInfinity, size));
        var wide = Math.Max(size, Math.Ceiling(box.DesiredSize.Width));
        box.Arrange(new Rect(0, 0, wide, size));
        var picture = new RenderTargetBitmap((int)Math.Ceiling(wide * unit), (int)Math.Ceiling(size * unit), 96 * unit, 96 * unit, PixelFormats.Pbgra32);
        picture.Render(box);
        picture.Freeze();
        return (picture, wide);
    }

    /// <summary>A line of words that are cut off with dots, and not wrapped.</summary>
    public static TextBlock OneLine(string text, double size, Brush? colour = null, bool bold = false, double maxWidth = double.PositiveInfinity)
    {
        var t = Ui.Label(text, size, colour, bold, maxWidth);
        t.TextWrapping = TextWrapping.NoWrap;
        return t;
    }

    public static string PlayersText(Game g) => !g.PlayersKnown ? "" : g.Players == 1 ? "1 player" : g.Players == 2 ? "1–2 players" : $"1–{g.Players} players";

    /// <param name="several">There are games of other consoles too, so it says which one this is for.</param>
    /// <summary>The year, the maker, the kind and the players, as a line of small signs.</summary>
    public static WrapPanel FactsOf(Game g, bool several, double size = 19)
    {
        var line = new WrapPanel();
        if (g.PlayersKnown)
        {
            var who = new StackPanel { Orientation = Orientation.Horizontal };
            for (var i = 0; i < Math.Min(5, g.Players); i++)
            {
                var one = MenuIcons.Draw(MenuIcons.Person, size + 2, Solid(PlayerColour(i)), 2.6);
                one.Margin = new Thickness(0, 2, i == Math.Min(5, g.Players) - 1 ? 9 : 1, 0);
                who.Children.Add(one);
            }
            who.Children.Add(OneLine(PlayersText(g), size, bold: true));
            line.Children.Add(new Border { BorderBrush = Ui.Dim, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(6), Padding = new Thickness(11, 3, 11, 5), Margin = new Thickness(0, 0, 10, 8), Child = who });
        }
        foreach (var t in new[] { several ? g.Console.Name : null, g.Fact?.Year?.ToString(), g.Fact?.Genre, g.Fact?.Developer ?? g.Fact?.Publisher, g.Tags.Split(", ")[0] })
            if (!string.IsNullOrEmpty(t))
            {
                var b = Ui.Badge(t, size);
                b.Margin = new Thickness(0, 0, 10, 8);
                line.Children.Add(b);
            }
        return line;
    }

    /// <summary>How many controllers there are, a sign for each in the colour of its player.</summary>
    public static StackPanel PadsLine(Pads pads, double size = 40)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var all = pads.All;
        foreach (var p in all.Take(5))
        {
            FrameworkElement icon = p.Style == PadStyle.Other ? MenuIcons.Draw(MenuIcons.Pad, size, Solid(PlayerColour(p.Player)), 1.8) : new PadPicture(p.Style) { Height = size * 1.25, VerticalAlignment = VerticalAlignment.Center };
            icon.Margin = new Thickness(0, 0, p.Style == PadStyle.Other ? 4 : 10, 0);
            line.Children.Add(icon);
            var n = OneLine((p.Player + 1).ToString(), size * 0.5, Solid(PlayerColour(p.Player)), true).Margin(0, 0, 16, 0);
            n.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(n);
        }
        if (all.Count == 0)
        {
            var icon = MenuIcons.Draw(MenuIcons.Pad, size, Ui.Dim, 1.8);
            icon.Margin = new Thickness(0, 0, 12, 0);
            line.Children.Add(icon);
        }
        var words = OneLine(all.Count == 1 && all[0].Style != PadStyle.Other ? PadPicture.NameOf(all[0].Style) : Count(pads), 20, Ui.Dim);
        words.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(words);
        return line;
    }

    public static string Count(Pads pads) => Math.Max(pads.All.Count, pads.Count) switch { 0 => "No controller connected. You can also use a keyboard.", 1 => "1 controller", var n => $"{n} controllers" };

    /// <summary>What stands in for the box of a game that has no picture.</summary>
    public static Grid PlainBox(Game g, double width, double height)
    {
        var box = new Grid { Width = width, Height = height, Background = PlainColours(g), ClipToBounds = true };
        var pad = MenuIcons.Draw(MenuIcons.Pad, height * 1.1, Solid(Colors.White, 0.08), 1.2);
        (pad.HorizontalAlignment, pad.VerticalAlignment, pad.Margin) = (HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0, 0, -height * 0.25, -height * 0.32));
        box.Children.Add(pad);
        var t = Ui.Label(g.Title, height * 0.12, bold: true);
        (t.Margin, t.VerticalAlignment, t.MaxHeight) = (new Thickness(height * 0.09), VerticalAlignment.Top, height * 0.66);
        box.Children.Add(t);
        return box;
    }

    public static Brush PlainColours(Game g) { var hue = (g.Crc % 360) / 360.0; return Slope(Hue(hue, 0.42, 0.44), Hue(hue + 0.09, 0.55, 0.17), 55); }

    private static Color Hue(double h, double s, double v)
    {
        double C(double n) { var k = (n + h * 6) % 6; return v - v * s * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1)); }
        return Color.FromRgb((byte)(C(5) * 255), (byte)(C(3) * 255), (byte)(C(1) * 255));
    }

    public static string Ago(DateTime when)
    {
        var days = (DateTime.Now.Date - when.Date).Days;
        return days <= 0 ? $"today at {when:t}" : days == 1 ? $"yesterday at {when:t}" : days < 7 ? $"{when:dddd} at {when:t}" : when.ToString("d");
    }

    public static string Played(long seconds) => seconds < 60 ? "" : seconds < 3600 ? $"{seconds / 60} min" : $"{seconds / 3600} h {seconds % 3600 / 60} min";
}

/// <summary>What lies behind a page: the colours of the game it is about. They flow over when another game takes its place.</summary>
internal sealed class Backdrop : Grid
{
    private Image? _now;
    private int _turn;

    public Backdrop()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        Background = Ui.Background;
        Children.Add(new Rectangle { Fill = Pieces.Slope(Color.FromArgb(0x70, 0x0E, 0x10, 0x13), Color.FromArgb(0xF4, 0x0E, 0x10, 0x13), 90) });
        Children.Add(new Rectangle { Fill = Pieces.Slope(Color.FromArgb(0xB8, 0x0E, 0x10, 0x13), Color.FromArgb(0x00, 0x0E, 0x10, 0x13), 0) });
    }

    public async void Show(Task<BitmapSource?> picture)
    {
        var turn = ++_turn;
        BitmapSource? p;
        try { p = await picture is { } whole ? await Art.Mist(whole) : null; } catch (Exception e) when (e is IOException or OperationCanceledException) { p = null; }
        if (turn != _turn) return;
        Image? next = null;
        if (p is not null)
        {
            next = new Image { Source = p, Stretch = Stretch.Fill, Opacity = 0 };
            RenderOptions.SetBitmapScalingMode(next, BitmapScalingMode.Linear);
            Children.Insert(_now is null ? 0 : Children.IndexOf(_now) + 1, next);
            Ui.Animate(next, OpacityProperty, 0.85, 700);
        }
        if (_now is { } old)
        {
            Ui.Animate(old, OpacityProperty, 0, 900);
            _ = Gone(old);
        }
        _now = next;
    }

    private async Task Gone(Image old) { await Task.Delay(950); Children.Remove(old); }
}
