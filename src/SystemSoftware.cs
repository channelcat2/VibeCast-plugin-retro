using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace VibeCast.Retro;

/// <summary>
/// The system software of the PlayStation 3. Sony gives it away to everybody, but nobody else may hand it out. So it is fetched from Sony's own
/// server, where a console looks for its updates, and only when somebody asks for it.
/// </summary>
internal static partial class SystemSoftware
{
    /// <summary>What a console in America asks for its newest software. That is the same everywhere.</summary>
    internal const string List = "http://fus01.ps3.update.playstation.net/update/ps3/list/us/ps3-updatelist.txt";
    private static readonly HttpClient Usual = new() { Timeout = Timeout.InfiniteTimeSpan };
    /// <summary>A connection on which nothing comes for this long is broken.</summary>
    internal static TimeSpan Quiet = TimeSpan.FromSeconds(30);
    private const long Least = 100 << 20, Most = 1L << 30;

    /// <summary>Where the emulator unpacks it from.</summary>
    public static string Place(Retro r) => Path.Combine(r.Host.Data, "console", "rpcs3", "PS3UPDAT.PUP");

    /// <summary>The address of the whole software in Sony's list, not of the small updates. Null when there is none, or when it leads elsewhere.</summary>
    internal static Uri? Newest(string list) => Whole().Matches(list).Select(m => Uri.TryCreate(m.Groups[1].Value, UriKind.Absolute, out var at) ? at : null)
        .FirstOrDefault(at => at?.Host.EndsWith(".playstation.net", StringComparison.OrdinalIgnoreCase) == true);
    [GeneratedRegex(@"CDN=(https?://[^;\s]+/PS3UPDAT\.PUP)(?=[;\s]|$)")] private static partial Regex Whole();

    /// <summary>Fetches it. Until all of it is there, nothing lies at its place. The emulator checks Sony's seals in it before it unpacks it.</summary>
    /// <param name="progress">How much has come, from 0 to 1. On any thread.</param>
    public static async Task Fetch(string to, Action<double>? progress, CancellationToken ct, HttpClient? client = null)
    {
        client ??= Usual;
        using var quiet = CancellationTokenSource.CreateLinkedTokenSource(ct);
        quiet.CancelAfter(Quiet);
        var part = to + ".part";
        try
        {
            var at = Newest(await client.GetStringAsync(List, quiet.Token).ConfigureAwait(false)) ?? throw new InvalidDataException("Sony's list names no system software");
            using var answer = await client.GetAsync(at, HttpCompletionOption.ResponseHeadersRead, quiet.Token).ConfigureAwait(false);
            answer.EnsureSuccessStatusCode();
            if (answer.Content.Headers.ContentLength is not (>= Least and <= Most and var size)) throw new InvalidDataException($"it has an unusual size ({answer.Content.Headers.ContentLength})");
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            // It is unpacked beside itself, which takes about as much again.
            if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(to))!).AvailableFreeSpace < size * 3) throw new IOException("There isn't enough free space on this PC.");
            await using (var from = await answer.Content.ReadAsStreamAsync(quiet.Token).ConfigureAwait(false))
            await using (var file = File.Create(part))
            {
                var (some, done) = (new byte[1 << 17], 0L);
                for (int n; (n = await from.ReadAsync(some, quiet.Token).ConfigureAwait(false)) > 0; progress?.Invoke((double)done / size))
                {
                    quiet.CancelAfter(Quiet);
                    await file.WriteAsync(some.AsMemory(0, n), quiet.Token).ConfigureAwait(false);
                    if ((done += n) > size) break;
                }
                if (done != size) throw new HttpRequestException($"only {done} of {size} bytes came");
            }
            if (!ConsoleFiles.Software(new(part))) throw new InvalidDataException("it is something else");
            File.Move(part, to, true);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new HttpRequestException("Sony's server stopped answering"); }
        finally { try { File.Delete(part); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }

    public static bool IsTrouble(Exception e) => e is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException;

    /// <summary>What to tell somebody who waited for it.</summary>
    public static string Why(Exception e) => e is HttpRequestException ? "Couldn't download the PlayStation 3 system software. Check the internet connection, then start the game again."
        : "Couldn't download the PlayStation 3 system software: " + e.Message;
}
