using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace VibeCast.Retro;

/// <summary>Chooses a folder from the couch: folders open with OK, and Back goes up again.</summary>
internal sealed class FolderScreen : Screen
{
    private readonly Retro _retro;
    private readonly MenuList _list = new(62, 25) { Width = 1100, Height = 700 };
    private readonly TextBlock _where = Ui.Label("", 26, Ui.Dim);
    private string? _folder; // Null is the list of places.
    private int _turn;
    private readonly Action<string>? _use;

    /// <param name="use">What happens with the folder. Without it, it becomes the one with the games.</param>
    public FolderScreen(Retro retro, string title = "Where are your games?", Action<string>? use = null)
    {
        (_retro, _use) = (retro, use);
        Background = Ui.Background;
        _where.TextWrapping = TextWrapping.NoWrap;
        var all = Ui.Stack(Ui.Label(title, 50, bold: true), _where.Margin(0, 8, 0, 24), _list);
        (all.HorizontalAlignment, all.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        Children.Add(all);
        _list.Chosen += i => i.Do();
        Show(_retro.Settings.Folder is { } f && Directory.Exists(f) ? f : null, null);
    }

    private static IEnumerable<(string Name, string Path, string Icon)> Places()
    {
        foreach (var (name, special) in new[] { ("Documents", Environment.SpecialFolder.MyDocuments), ("Desktop", Environment.SpecialFolder.DesktopDirectory) })
            if (Environment.GetFolderPath(special) is { Length: > 0 } p && Directory.Exists(p)) yield return (name, p, MenuIcons.Folder);
        if (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads") is var d && Directory.Exists(d)) yield return ("Downloads", d, MenuIcons.Folder);
        foreach (var drive in DriveInfo.GetDrives())
        {
            string? name = null;
            try { if (drive.IsReady) name = $"{(drive.VolumeLabel is { Length: > 0 } l ? l : drive.DriveType == DriveType.Network ? "Network drive" : "Drive")} ({drive.Name.TrimEnd('\\')})"; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            if (name is not null) yield return (name, drive.Name, MenuIcons.Save);
        }
    }

    /// <param name="from">The folder that was just left, to stand on it.</param>
    private async void Show(string? folder, string? from)
    {
        var turn = ++_turn;
        _where.Text = "Looking…";
        // A sleeping drive or another computer may take its time.
        var (inside, games, why) = await Task.Run(() => folder is null ? (Places().ToList(), 0, null) : Read(folder));
        if (turn != _turn) return;
        _folder = folder;
        _where.Text = why ?? folder ?? "Choose the place, then the folder. Folders inside it are searched too.";
        var items = new List<MenuItem>();
        if (folder is not null)
        {
            items.Add(new("Use this folder", () => Use(folder)) { Icon = MenuIcons.Check, Value = () => games == 0 ? "" : games == 1 ? "1 game here" : $"{games} games here" });
            items.Add(new("Up", Up) { Icon = MenuIcons.Previous });
        }
        items.AddRange(inside.Select(p => new MenuItem(p.Name, () => Show(p.Path, null)) { Icon = p.Icon }));
        if (folder is null) items.Add(new("Choose with the mouse", Browse) { Icon = MenuIcons.Screen });
        _list.Fill(items, from is null ? 0 : Math.Max(0, items.FindIndex(i => i.Label == Path.GetFileName(from.TrimEnd('\\')))));
    }

    private static (List<(string Name, string Path, string Icon)>, int, string?) Read(string folder)
    {
        try
        {
            var all = new DirectoryInfo(folder);
            var hidden = FileAttributes.Hidden | FileAttributes.System;
            return (all.EnumerateDirectories().Where(d => (d.Attributes & hidden) == 0).OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).Select(d => (d.Name, d.FullName, MenuIcons.Folder)).ToList(),
                all.EnumerateFiles().Count(f => Library.IsGame(f.Name) || f.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase)), null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ([], 0, "This folder can't be opened."); }
    }

    private void Up() { if (_folder is { } f) Show(Path.GetDirectoryName(f.TrimEnd('\\')), f); }

    private void Browse()
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = "The folder with your games" };
        if (d.ShowDialog(_retro.Host.Window) == true) Use(d.FolderName);
    }

    private void Use(string folder)
    {
        if (_use is not null) { _retro.Host.CloseScreen(); _use(folder); return; }
        _retro.Settings.Folder = folder;
        _retro.Settings.Save();
        _ = _retro.Library.Look(folder);
        _retro.Host.CloseScreen();
    }

    public override bool OnNav(Nav key)
    {
        if (key == Nav.Back && _folder is not null) { Up(); return true; }
        return _list.OnNav(key) || key is Nav.Up or Nav.Down or Nav.Left or Nav.Right;
    }
}
