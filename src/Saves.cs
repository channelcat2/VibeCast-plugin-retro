using System.IO;
using System.IO.Compression;
using System.Windows.Media.Imaging;

namespace VibeCast.Retro;

/// <summary>The saves of one game: what its cartridge remembers, and places kept by the emulator. "auto" is where it was left.</summary>
internal sealed class Saves
{
    public const int Slots = 8;
    public string Folder { get; }

    public Saves(string data, Game game) => Folder = Directory.CreateDirectory(Path.Combine(data, "games", game.Id)).FullName;

    private string File(string slot) => Path.Combine(Folder, slot + ".state");
    public DateTime? When(string slot) => System.IO.File.Exists(File(slot)) ? System.IO.File.GetLastWriteTime(File(slot)) : null;

    /// <summary>The disc that was in the console then, from 0.</summary>
    public int Disc(string slot) { try { return int.Parse(System.IO.File.ReadAllText(Path.Combine(Folder, slot + ".disc"))); } catch (Exception e) when (e is IOException or FormatException or UnauthorizedAccessException) { return 0; } }

    public void Write(string slot, byte[] state, BitmapSource? picture, int disc = 0)
    {
        if (state.Length == 0) throw new InvalidDataException("The emulator gave no state.");
        lock (Folder)
        {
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
            System.IO.File.Move(File(slot) + ".new", File(slot), true);
            if (picture is not null) System.IO.File.Move(File(slot) + ".pic", Path.Combine(Folder, slot + ".png"), true);
        }
    }

    public byte[]? Read(string slot)
    {
        try
        {
            lock (Folder)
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
            lock (Folder)
            {
                var file = Path.Combine(Folder, slot + ".png");
                if (!System.IO.File.Exists(file)) return null;
                using var f = System.IO.File.OpenRead(file);
                var b = BitmapFrame.Create(f, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                b.Freeze();
                return b;
            }
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { return null; }
    }

    public void Delete(string slot)
    {
        lock (Folder)
        {
            System.IO.File.Delete(File(slot));
            System.IO.File.Delete(Path.Combine(Folder, slot + ".png"));
            System.IO.File.Delete(Path.Combine(Folder, slot + ".disc"));
        }
    }

    /// <summary>
    /// The file to give the emulator, and the folder where it keeps the memory of the cartridge. A game in a .zip is unpacked for as long as it runs.
    /// A save that lies beside the game, from another emulator, is taken over the first time.
    /// </summary>
    public (string Rom, string Folder) Prepare(Game game, string data)
    {
        var rom = game.Path;
        if (game.Inside is not null)
        {
            var run = Path.Combine(data, "unpacked");
            if (Directory.Exists(run)) foreach (var old in Directory.GetFiles(run)) try { System.IO.File.Delete(old); } catch (IOException) { }
            rom = Path.Combine(Directory.CreateDirectory(run).FullName, game.Id + Path.GetExtension(game.Inside).ToLowerInvariant());
            System.IO.File.WriteAllBytes(rom, Game.Read(game.Path, game.Inside));
        }
        if (game.Discs.Count > 1)
        {
            rom = Path.Combine(Folder, "discs.m3u");
            System.IO.File.WriteAllLines(rom, game.Discs);
        }
        foreach (var ending in new[] { ".srm", ".rtc" })
        {
            var (mine, other) = (Path.Combine(Folder, Path.GetFileNameWithoutExtension(rom) + ending), Path.ChangeExtension(game.Path, ending));
            if (!Directory.EnumerateFiles(Folder, "*" + ending).Any()) { if (System.IO.File.Exists(other)) System.IO.File.Copy(other, mine); }
            // The file may have been renamed or packed since.
            else if (!System.IO.File.Exists(mine)) System.IO.File.Move(Directory.EnumerateFiles(Folder, "*" + ending).OrderByDescending(System.IO.File.GetLastWriteTimeUtc).First(), mine);
        }
        return (rom, Folder);
    }
}
