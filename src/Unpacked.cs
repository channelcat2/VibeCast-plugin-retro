using System.IO;
using System.IO.Hashing;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SharpCompress.Archives;

namespace VibeCast.Retro;

/// <summary>Why a game can't be unpacked, in words for whoever wanted to play it.</summary>
internal sealed class CantUnpack(string why, Exception? from = null) : IOException(why, from);

/// <summary>
/// Discs that were unpacked to be played, and Myst, each archive in a folder of its own. They stay for the next time, until others need the room. Saves
/// are not here: they go by the game. An archive goes by its name, size and time, so it is the same one after its folder was moved.
/// </summary>
/// <param name="room">How many bytes they may take, or null for any number.</param>
internal sealed class Unpacked(string data, Func<long?> room, Action<string> log)
{
    private const long Spare = 1L << 30;
    private const string Whole = "whole.json"; // Which files there are and how large. It is written last.
    private readonly string _folder = Path.Combine(data, "discs");
    private readonly SemaphoreSlim _turn = new(1);
    /// <summary>For tests: how much is free on the drive.</summary>
    internal Func<string, long> Free { get; set; } = folder => new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace;

    private sealed record Piece(string Name, long Size);

    /// <summary>All discs of a game as the emulator can read them, in their order.</summary>
    private static List<string> Discs(Game g) => Myst.IsPacked(g) ? [Myst.Disc(g)] : g.Discs.Count > 1 ? [.. g.Discs] : [g.Inside is { } i && g.Console.Discs ? Packed.At(g.Path, i) : g.Path];
    public static bool Needs(Game g) => Myst.IsPacked(g) || g.Console.Discs && Discs(g).Any(d => Packed.Inside(d) is not null);

    /// <summary>Unpacks what is not here yet, and says where the discs are.</summary>
    /// <param name="progress">How much is done, from 0 to 1. On any thread. It is not called when there is nothing to do.</param>
    public async Task<IReadOnlyList<string>> Open(Game g, Action<double>? progress, CancellationToken ct)
    {
        var discs = Discs(g);
        await _turn.WaitAsync(ct);
        try
        {
            return await Task.Run<IReadOnlyList<string>>(() =>
            {
                var archives = discs.Where(d => Packed.Inside(d) is not null).Select(Packed.File).Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(a => a, Place, StringComparer.OrdinalIgnoreCase);
                Tidy();
                var missing = archives.Where(a => !Has(a.Value)).ToList();
                if (missing.Count > 0)
                {
                    var sizes = missing.ToDictionary(a => a.Key, a => MacPack.Is(a.Key) ? Disks(a.Key, all => all.Sum(d => d.Size)) : Reading(a.Key, all => Wanted(all, a.Key).Sum(e => e.Size)));
                    long total = sizes.Values.Sum(), done = 0;
                    MakeRoom(total, [.. archives.Values]);
                    foreach (var (archive, to) in missing)
                    {
                        var before = done;
                        Unpack(archive, to, [.. discs.Where(d => Packed.File(d).Equals(archive, StringComparison.OrdinalIgnoreCase)).Select(d => Packed.Inside(d)!)], n => progress?.Invoke(Math.Min(1, (double)(before + n) / Math.Max(1, total))), ct);
                        done += sizes[archive];
                    }
                }
                foreach (var to in archives.Values) try { File.SetLastWriteTimeUtc(Path.Combine(to, Whole), DateTime.UtcNow); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                return [.. discs.Select(d => Packed.Inside(d) is { } inside ? Shared.Place(archives[Packed.File(d)], inside) ?? throw Outside(Packed.File(d)) : d)];
            }, ct);
        }
        finally { _turn.Release(); }
    }

    private string Place(string archive)
    {
        var f = new FileInfo(archive);
        if (!f.Exists) throw new CantUnpack($"{f.Name} wasn't found. If it's on another drive or computer, check that it's connected.");
        return Path.GetFullPath(Path.Combine(_folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{f.Name.ToLowerInvariant()}|{f.Length}|{f.LastWriteTimeUtc.Ticks}")), 0, 8)));
    }

    private static bool Has(string folder)
    {
        try { return JsonSerializer.Deserialize<List<Piece>>(File.ReadAllText(Path.Combine(folder, Whole))) is { Count: > 0 } all && all.All(p => new FileInfo(Path.Combine(folder, p.Name)) is { Exists: true } f && f.Length == p.Size); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return false; }
    }

    private static CantUnpack Outside(string archive) => new($"{Path.GetFileName(archive)} contains unsafe file paths and wasn't unpacked.");
    private static CantUnpack Damaged(string archive, Exception? e = null) => new($"Couldn't unpack {Path.GetFileName(archive)}. It may be damaged. Copy it again, or check that its drive is connected.", e);

    private static T Reading<T>(string archive, Func<IArchive, T> what)
    {
        try { using var file = File.OpenRead(archive); using var all = Packed.Open(file); return what(all); }
        catch (Exception e) when (e is not (CantUnpack or OperationCanceledException)) { throw Damaged(archive, e); }
    }

    /// <summary>The same for an archive of a Mac.</summary>
    private static T Disks<T>(string archive, Func<List<MacPack.Disk>, T> what)
    {
        try { using var file = File.OpenRead(archive); return MacPack.Disks(file, archive) is { Count: > 0 } all ? what(all) : throw Damaged(archive); }
        catch (NotSupportedException e) { throw new CantUnpack($"Couldn't unpack {Path.GetFileName(archive)}. It uses a compression method that VibeCast doesn't support.", e); }
        catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException or OverflowException) { throw Damaged(archive, e); }
    }

    /// <summary>The files that discs are made of. All of them have to be fine before one is written.</summary>
    private List<IArchiveEntry> Wanted(IArchive all, string archive)
    {
        var files = Packed.Files(all);
        // Myst needs all that is in there.
        if (!files.Any(f => Myst.IsData(f.Key!))) files = [.. files.Where(Packed.IsPiece)];
        if (files.Any(f => f.IsEncrypted)) throw new CantUnpack($"{Path.GetFileName(archive)} is password-protected. Unpack it yourself and copy the files to your games folder.");
        if (files.Any(f => Shared.Place(_folder, f.Key!) is null)) throw Outside(archive);
        if (files.Count == 0 || files.Any(f => f.Size < 0) || files.DistinctBy(f => Shared.Place(_folder, f.Key!), StringComparer.OrdinalIgnoreCase).Count() < files.Count) throw Damaged(archive);
        return files;
    }

    /// <param name="discs">Those of the game that is wanted. What they name has to be there.</param>
    private void Unpack(string archive, string to, List<string> discs, Action<long> progress, CancellationToken ct)
    {
        var part = to + ".part";
        try
        {
            Directory.CreateDirectory(part);
            var pieces = new List<Piece>();
            if (MacPack.Is(archive)) Disks(archive, all =>
            {
                var done = 0L;
                foreach (var d in all)
                {
                    using var file = new FileStream(Path.Combine(part, d.File), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1);
                    d.Write(file, n => progress(done += n), ct);
                    file.Flush(true);
                    pieces.Add(new(d.File, file.Length));
                }
                return true;
            });
            else using (var file = File.OpenRead(archive))
            using (var all = Reading(() => Packed.Open(file)))
            {
                var wanted = Wanted(all, archive).ToDictionary(e => e.Key!);
                var done = 0L;
                var buffer = new byte[1 << 20];
                if (all.Type == SharpCompress.Common.ArchiveType.SevenZip)
                {
                    // One after the other in a single run, since each depends on those before it.
                    using var run = Reading(all.ExtractAllEntries);
                    while (wanted.Count > 0 && Reading(run.MoveToNextEntry))
                    {
                        ct.ThrowIfCancellationRequested();
                        if (run.Entry.IsDirectory || run.Entry.Key is not { } key || !wanted.Remove(key, out var e)) continue;
                        using var from = Reading(run.OpenEntryStream);
                        try { Write(e, from); }
                        catch { run.Cancel(); throw; } // Else it goes through the rest of the file before it closes.
                    }
                    if (wanted.Count > 0) throw Damaged(archive);
                }
                else foreach (var e in wanted.Values) { using var from = Reading(e.OpenEntryStream); Write(e, from); }

                void Write(IArchiveEntry e, Stream from)
                {
                    var path = Shared.Place(part, e.Key!) ?? throw Outside(archive);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    var (sum, size) = (new Crc32(), 0L);
                    using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1);
                    while (Reading(() => from.Read(buffer, 0, buffer.Length)) is > 0 and var n)
                    {
                        ct.ThrowIfCancellationRequested();
                        // Never more than it says, since there is only room for that.
                        if ((size += n) > e.Size) throw Damaged(archive);
                        sum.Append(buffer.AsSpan(0, n));
                        file.Write(buffer, 0, n);
                        progress(done += n);
                    }
                    if (size != e.Size || e.Crc != 0 && (uint)e.Crc != sum.GetCurrentHashAsUInt32()) throw Damaged(archive);
                    file.Flush(true); // On the drive itself, so that a crash later can't leave it half written.
                    pieces.Add(new(Path.GetRelativePath(part, path), size));
                }
            }
            foreach (var cue in discs.Where(d => d.EndsWith(".cue", StringComparison.OrdinalIgnoreCase)))
                foreach (var track in DiscFile.Tracks(Shared.Place(part, cue) ?? throw Outside(archive)))
                    if (!track.StartsWith(part + "\\", StringComparison.OrdinalIgnoreCase) || !File.Exists(track)) throw new CantUnpack($"{Path.GetFileName(cue)} in {Path.GetFileName(archive)} refers to a missing file: {Path.GetFileName(track)}.");
            using (var list = new FileStream(Path.Combine(part, Whole), FileMode.CreateNew)) { JsonSerializer.Serialize(list, pieces); list.Flush(true); }
            if (Directory.Exists(to)) Remove(to);
            Directory.Move(part, to);
        }
        catch (Exception e)
        {
            Delete(part);
            if (e is CantUnpack or OperationCanceledException) throw;
            ct.ThrowIfCancellationRequested();
            if (e is not (IOException or UnauthorizedAccessException)) throw Damaged(archive, e); // It can still go wrong when it closes.
            throw new CantUnpack($"{Path.GetFileName(archive)} can't be unpacked: {e.Message}", e);
        }

        // What is damaged goes wrong in many ways in there.
        T Reading<T>(Func<T> what)
        {
            try { return what(); }
            catch (Exception e) when (e is not (CantUnpack or OperationCanceledException)) { throw Damaged(archive, e); }
        }
    }

    // ---- Room ----

    private static long Size(string folder) => new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);

    /// <summary>Takes away what was not played for the longest time, until the rest fits.</summary>
    /// <param name="stay">What the game needs that is about to be played.</param>
    private void MakeRoom(long need, List<string> stay)
    {
        Directory.CreateDirectory(_folder);
        var old = Directory.GetDirectories(_folder).Where(d => !stay.Contains(d, StringComparer.OrdinalIgnoreCase)).OrderBy(d => File.GetLastWriteTimeUtc(Path.Combine(d, Whole))).ToList();
        var used = Directory.GetDirectories(_folder).Sum(Size);
        foreach (var d in old)
        {
            if ((room() is not { } most || used + need <= most) && Free(_folder) >= need + Spare) break;
            var size = Size(d);
            if (Remove(d)) used -= size;
        }
        if (Free(_folder) < need + Spare) throw new CantUnpack($"Not enough free space. Unpacking this game needs {SharedScreen.Bytes(need)} plus 1 GB of free space, but only {SharedScreen.Bytes(Free(_folder))} is available on the drive with VibeCast's data.");
    }

    /// <summary>What was left when VibeCast or the PC stopped in the middle.</summary>
    private void Tidy()
    {
        if (Directory.Exists(_folder)) foreach (var d in Directory.GetDirectories(_folder)) if (Path.GetExtension(d) is ".part" or ".gone") Delete(d);
    }

    /// <summary>All of it or nothing, also when some of it is in use.</summary>
    private bool Remove(string folder)
    {
        try { Directory.Move(folder, folder + ".gone"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"an unpacked game can't be removed now: {e.Message}"); return false; }
        Delete(folder + ".gone");
        return true;
    }

    private void Delete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"what is left of an unpacked game can't be removed now: {e.Message}"); }
    }

    /// <summary>The archive goes from this PC, and what was unpacked from it too.</summary>
    public void Forget(string archive)
    {
        if (!Packed.Is(archive) || !File.Exists(archive) || !_turn.Wait(0)) return;
        try { if (Place(archive) is var folder && Directory.Exists(folder)) Remove(folder); }
        finally { _turn.Release(); }
    }

    public long Used() { try { return Directory.Exists(_folder) ? Size(_folder) : 0; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; } }
}
