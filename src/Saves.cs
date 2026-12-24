using System.IO;
using System.IO.Compression;
using System.Windows.Media.Imaging;

namespace VibeCast.Retro;

/// <summary>The saves of one game: what its cartridge remembers, and places kept by the emulator. "auto" is where it was left.</summary>
internal sealed class Saves
{
    public const int Slots = 20;
    public string Folder { get; }

    /// <summary>One at a time writes in a folder, whichever page it is.</summary>
    public object Gate { get; }
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, object> Gates = [];

    /// <summary>What is known of the saves on the VibeCast server, by <see cref="SaveSync"/>. Some of them are only listed there.</summary>
    public Dictionary<string, SaveSync.Known> Far { get; set; } = [];
    /// <summary>Fetches one of those.</summary>
    public Action<string>? Bring { get; set; }
    /// <summary>Says that one of those was deleted.</summary>
    public Action<string>? Forget { get; set; }

    /// <summary>It is a shared save, see <see cref="Shares"/>, so nothing of one's own gets into it.</summary>
    public bool Shared { get; init; }

    public Saves(string data, Game game) : this(Path.Combine(data, "games", game.Id)) { }
    /// <summary>The folder is made when something is saved.</summary>
    public Saves(string folder) => (Folder, Gate) = (Path.GetFullPath(folder), Gates.GetOrAdd(Path.GetFullPath(folder), _ => new()));

    internal string File(string slot) => Path.Combine(Folder, slot + ".state");
    internal string PictureFile(string slot) => Path.Combine(Folder, slot + ".png");
    internal string DiscFile(string slot) => Path.Combine(Folder, slot + ".disc");
    private string CoreFile(string slot) => Path.Combine(Folder, slot + ".core");
    /// <summary>Which emulator wrote it, see <see cref="Far.Netplay.Mark"/>. Null when that is not known.</summary>
    public string? CoreOf(string slot) { try { return System.IO.File.Exists(CoreFile(slot)) ? System.IO.File.ReadAllText(CoreFile(slot)) : null; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; } }
    private void Core(string slot, string? core) { if (core is null) System.IO.File.Delete(CoreFile(slot)); else System.IO.File.WriteAllText(CoreFile(slot), core); }
    /// <summary>An empty slot, or null when all are full.</summary>
    public string? Free() => Enumerable.Range(1, Slots).Select(n => n.ToString()).FirstOrDefault(s => When(s) is null);
    private SaveSync.Known? Away(string slot) => Far.GetValueOrDefault(slot + ".state") is { Away: true } k ? k : null;
    public DateTime? When(string slot) => System.IO.File.Exists(File(slot)) ? System.IO.File.GetLastWriteTime(File(slot)) : Away(slot) is { } k ? new DateTime(k.Time, DateTimeKind.Utc).ToLocalTime() : null;
    /// <summary>Who saved it, when it came from the server.</summary>
    public string? By(string slot) => Far.GetValueOrDefault(slot + ".state") is { By.Length: > 0 } k ? k.By : null;

    /// <summary>Puts a place here that somebody saved elsewhere. Without a state, it is only listed.</summary>
    internal void Put(string slot, byte[]? state, byte[]? picture, int disc, DateTime time, string? core = null)
    {
        lock (Gate)
        {
            Directory.CreateDirectory(Folder);
            if (picture is not null) System.IO.File.WriteAllBytes(PictureFile(slot), picture);
            if (disc > 0) System.IO.File.WriteAllText(DiscFile(slot), disc.ToString()); else System.IO.File.Delete(DiscFile(slot));
            Core(slot, core);
            if (state is null) { System.IO.File.Delete(File(slot)); return; }
            System.IO.File.WriteAllBytes(File(slot) + ".new", state);
            System.IO.File.SetLastWriteTimeUtc(File(slot) + ".new", time);
            System.IO.File.Move(File(slot) + ".new", File(slot), true);
        }
    }

    internal void Move(string slot, string to)
    {
        lock (Gate) foreach (var (a, b) in new[] { (PictureFile(slot), PictureFile(to)), (DiscFile(slot), DiscFile(to)), (CoreFile(slot), CoreFile(to)), (File(slot), File(to)) }) if (System.IO.File.Exists(a)) System.IO.File.Move(a, b, true);
    }

    /// <summary>Copies a place to the saves of somebody else.</summary>
    internal bool Copy(string slot, Saves other, string to)
    {
        if (Away(slot) is not null) Bring?.Invoke(slot);
        lock (Gate)
        {
            if (!System.IO.File.Exists(File(slot))) return false;
            Directory.CreateDirectory(other.Folder);
            foreach (var (a, b) in new[] { (PictureFile(slot), other.PictureFile(to)), (DiscFile(slot), other.DiscFile(to)), (CoreFile(slot), other.CoreFile(to)), (File(slot), other.File(to)) }) if (System.IO.File.Exists(a)) System.IO.File.Copy(a, b, true);
            return true;
        }
    }

    /// <summary>The disc that was in the console then, from 0.</summary>
    public int Disc(string slot) { try { return int.Parse(System.IO.File.ReadAllText(DiscFile(slot))); } catch (Exception e) when (e is IOException or FormatException or UnauthorizedAccessException) { return 0; } }

    public void Write(string slot, byte[] state, BitmapSource? picture, int disc = 0, string? core = null)
    {
        if (state.Length == 0) throw new InvalidDataException("The emulator gave no state.");
        lock (Gate)
        {
            Directory.CreateDirectory(Folder);
            // The picture first. Until the state is there, the slot is as it was.
            if (picture is not null)
            {
                var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
                using var p = new FileStream(File(slot) + ".pic", FileMode.Create);
                png.Save(p);
            }
            using (var f = new FileStream(File(slot) + ".new", FileMode.Create))
            using (var z = new ZLibStream(f, CompressionLevel.Fastest)) z.Write(state);
            if (disc > 0) System.IO.File.WriteAllText(Path.Combine(Folder, slot + ".disc"), disc.ToString()); else System.IO.File.Delete(Path.Combine(Folder, slot + ".disc"));
            Core(slot, core);
            System.IO.File.Move(File(slot) + ".new", File(slot), true);
            if (picture is not null) System.IO.File.Move(File(slot) + ".pic", Path.Combine(Folder, slot + ".png"), true);
        }
    }

    public byte[]? Read(string slot)
    {
        try
        {
            if (!System.IO.File.Exists(File(slot)) && Away(slot) is not null) Bring?.Invoke(slot);
            lock (Gate)
            {
                if (!System.IO.File.Exists(File(slot))) return null;
                using var z = new ZLibStream(System.IO.File.OpenRead(File(slot)), CompressionMode.Decompress);
                using var all = new MemoryStream();
                z.CopyTo(all);
                return all.ToArray();
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return null; }
    }

    public BitmapSource? Picture(string slot)
    {
        try
        {
            lock (Gate)
            {
                return Open(Path.Combine(Folder, slot + ".png"));
            }
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { return null; }
    }

    internal static BitmapSource? Open(string file)
    {
        if (!System.IO.File.Exists(file)) return null;
        using var f = System.IO.File.OpenRead(file);
        var b = BitmapFrame.Create(f, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        b.Freeze();
        return b;
    }

    public void Delete(string slot)
    {
        lock (Gate)
        {
            if (!Directory.Exists(Folder)) return;
            // One that was only listed is known as gone by not being listed as away any more.
            if (Away(slot) is not null) Forget?.Invoke(slot);
            System.IO.File.Delete(File(slot));
            System.IO.File.Delete(Path.Combine(Folder, slot + ".png"));
            System.IO.File.Delete(Path.Combine(Folder, slot + ".disc"));
            System.IO.File.Delete(CoreFile(slot));
        }
    }

    /// <summary>
    /// The file to give the emulator, and the folder where it keeps the memory of the cartridge. A game in a .zip is unpacked for as long as it runs.
    /// Discs in an archive were unpacked before that, see <see cref="Unpacked"/>. A save that lies beside the game, from another emulator, is taken over the first time.
    /// </summary>
    /// <param name="discs">Where its discs are, when they were unpacked.</param>
    public (string Rom, string Folder) Prepare(Game game, string data, IReadOnlyList<string>? discs = null, GameSettings? settings = null)
    {
        if (Myst.Is(game)) { Directory.CreateDirectory(Folder); return (discs?[0] ?? Path.Combine(game.Path, game.Programs[0]), Folder); }
        if (game.Console.Id == Dos.Id) { Directory.CreateDirectory(Folder); return (Dos.Prepare(game, data, Folder, settings ?? new()), Folder); }
        var rom = discs?[0] ?? game.Path;
        Directory.CreateDirectory(Folder);
        if (game.Inside is not null && !game.Console.Discs)
        {
            var run = Path.Combine(data, "unpacked");
            if (Directory.Exists(run)) foreach (var old in Directory.GetFiles(run)) try { System.IO.File.Delete(old); } catch (IOException) { }
            rom = Path.Combine(Directory.CreateDirectory(run).FullName, game.Id + Path.GetExtension(game.Inside).ToLowerInvariant());
            System.IO.File.WriteAllBytes(rom, Game.Read(game.Path, game.Inside));
        }
        if (game.Discs.Count > 1)
        {
            rom = Path.Combine(Folder, "discs.m3u");
            System.IO.File.WriteAllLines(rom, discs ?? game.Discs);
        }
        foreach (var ending in new[] { ".srm", ".rtc" })
        {
            var (mine, other) = (Path.Combine(Folder, Path.GetFileNameWithoutExtension(rom) + ending), Path.ChangeExtension(game.Path, ending));
            if (!Directory.EnumerateFiles(Folder, "*" + ending).Any()) { if (!Shared && System.IO.File.Exists(other)) System.IO.File.Copy(other, mine); }
            // The file may have been renamed or packed since.
            else if (!System.IO.File.Exists(mine)) System.IO.File.Move(Directory.EnumerateFiles(Folder, "*" + ending).OrderByDescending(System.IO.File.GetLastWriteTimeUtc).First(), mine);
        }
        return (rom, Folder);
    }
}
