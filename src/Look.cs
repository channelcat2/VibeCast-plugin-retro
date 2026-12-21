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
    public Art Art { get; } = new(Host, Settings);
    /// <summary>The width of the page, in units of a screen 1080 high.</summary>
    public double Wide => Math.Max(1000, Host.ViewSize.Width / Math.Max(0.1, Host.UiScale));
    public double High => Math.Max(700, Host.ViewSize.Height / Math.Max(0.1, Host.UiScale));
    public Action? FiltersOrGamesChanged;
}

/// <summary>The boxes of games and pictures out of them. From a picture that lies beside the game, or from the collection of libretro.</summary>
internal sealed class Art(IPluginHost host, RetroSettings settings)
{
    private const string Web = "https://raw.githubusercontent.com/libretro-thumbnails/Nintendo_-_Super_Nintendo_Entertainment_System/master/";

    public async Task<BitmapSource?> Cover(Game g, int width)
    {
        if (await Task.Run(() => new[] { ".png", ".jpg", ".jpeg" }.Select(e => System.IO.Path.ChangeExtension(g.Path, e)).FirstOrDefault(File.Exists)) is { } own) return await Task.Run(() => Open(own, width));
        return await Find("Named_Boxarts", g.Fact?.Box, width);
    }
    public Task<BitmapSource?> Scene(Game g) => Find("Named_Snaps", g.Fact?.Scene, 512);
    public Task<BitmapSource?> Opening(Game g) => Find("Named_Titles", g.Fact?.Opening, 512);
    public Task<BitmapSource?> Logo(Game g) => Find("Named_Logos", g.Fact?.Logo, 900);

    private async Task<BitmapSource?> Find(string folder, int? number, int width)
    {
        if (!settings.Covers || number is not { } n || n >= Facts.All.Pictures.Length) return null;
        try { return await host.Picture($"{Web}{folder}/{Uri.EscapeDataString(Facts.All.Pictures[n])}.png", width); }
        catch (Exception e) when (e is IOException or System.Net.Http.HttpRequestException or OperationCanceledException) { return null; }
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
    public static BitmapSource Mist(BitmapSource from)
    {
        var small = new RenderTargetBitmap(24, 14, 96, 96, PixelFormats.Pbgra32);
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.Fant);
        using (var d = v.RenderOpen()) d.DrawImage(from, new Rect(0, 0, 24, 14));
        small.Render(v);
        small.Freeze();
        return small;
    }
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

    /// <summary>A line of words that are cut off with dots, and not wrapped.</summary>
    public static TextBlock OneLine(string text, double size, Brush? colour = null, bool bold = false, double maxWidth = double.PositiveInfinity)
    {
        var t = Ui.Label(text, size, colour, bold, maxWidth);
        t.TextWrapping = TextWrapping.NoWrap;
        return t;
    }

    public static string PlayersText(Game g) => !g.PlayersKnown ? "" : g.Players == 1 ? "1 player" : g.Players == 2 ? "1–2 players" : $"1–{g.Players} players";

    /// <summary>The year, the maker, the kind and the players, as a line of small signs.</summary>
    public static WrapPanel FactsOf(Game g, double size = 19)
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
        foreach (var t in new[] { g.Fact?.Year?.ToString(), g.Fact?.Genre, g.Fact?.Developer ?? g.Fact?.Publisher, g.Tags.Split(", ")[0] })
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
            var icon = MenuIcons.Draw(MenuIcons.Pad, size, Solid(PlayerColour(p.Player)), 1.8);
            icon.Margin = new Thickness(0, 0, 4, 0);
            line.Children.Add(icon);
            var n = OneLine((p.Player + 1).ToString(), size * 0.5, bold: true).Margin(0, 0, 16, 0);
            n.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(n);
        }
        if (all.Count == 0)
        {
            var icon = MenuIcons.Draw(MenuIcons.Pad, size, Ui.Dim, 1.8);
            icon.Margin = new Thickness(0, 0, 12, 0);
            line.Children.Add(icon);
        }
        var words = OneLine(Count(pads), 20, Ui.Dim);
        words.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(words);
        return line;
    }

    public static string Count(Pads pads) => Math.Max(pads.All.Count, pads.Count) switch { 0 => "No controller. A keyboard works too.", 1 => "1 controller", var n => $"{n} controllers" };

    /// <summary>What stands in for the box of a game that has no picture.</summary>
    public static Grid PlainBox(Game g, double width, double height)
    {
        var hue = (g.Crc % 360) / 360.0;
        var box = new Grid { Width = width, Height = height, Background = Slope(Hue(hue, 0.42, 0.44), Hue(hue + 0.09, 0.55, 0.17), 55), ClipToBounds = true };
        var pad = MenuIcons.Draw(MenuIcons.Pad, height * 1.1, Solid(Colors.White, 0.08), 1.2);
        (pad.HorizontalAlignment, pad.VerticalAlignment, pad.Margin) = (HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0, 0, -height * 0.25, -height * 0.32));
        box.Children.Add(pad);
        var t = Ui.Label(g.Title, height * 0.12, bold: true);
        (t.Margin, t.VerticalAlignment, t.MaxHeight) = (new Thickness(height * 0.09), VerticalAlignment.Top, height * 0.66);
        box.Children.Add(t);
        return box;
    }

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
        try { p = await picture; } catch (Exception e) when (e is IOException or OperationCanceledException) { p = null; }
        if (turn != _turn) return;
        Image? next = null;
        if (p is not null)
        {
            next = new Image { Source = Art.Mist(p), Stretch = Stretch.Fill, Opacity = 0 };
            RenderOptions.SetBitmapScalingMode(next, BitmapScalingMode.HighQuality);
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
