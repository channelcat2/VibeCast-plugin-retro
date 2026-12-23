using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using VibeCast.Core;

namespace VibeCast.Retro;

internal enum BoxSide { Front, Back, Spine }

/// <summary>
/// The scans of boxes and manuals: which belong to which game, and those that were fetched. The lists are in src/data/boxes, made by tools/boxes.py out
/// of the LaunchBox Games Database, and in src/data/manuals, made by tools/manuals.py out of the Internet Archive. They hold only names. A scan is
/// fetched when it is needed, a manual when somebody opens it, and is kept then. The VibeCast server is asked for it before the internet, see <see cref="ArtShelf"/>.
/// </summary>
internal sealed class Papers(string data, RetroSettings settings, ArtShelf shelf, Action<string> log)
{
    private sealed class Boxes
    {
        [JsonPropertyName("pictures")] public string[] Pictures { get; init; } = [];
        [JsonPropertyName("games")] public Dictionary<string, int[]> Games { get; init; } = [];
    }
    private sealed class Manuals
    {
        [JsonPropertyName("items")] public string[] Items { get; init; } = [];
        /// <summary>The number of the item, and the name of the file when it is one of many there.</summary>
        [JsonPropertyName("files")] public JsonElement[][] Files { get; init; } = [];
        [JsonPropertyName("games")] public Dictionary<string, int> Games { get; init; } = [];
    }

    private static readonly ConcurrentDictionary<string, Lazy<object>> Lists = [];
    private static T List<T>(string name) where T : class, new() => (T)Lists.GetOrAdd(name, n => new(() =>
    {
        using var packed = Assembly.GetExecutingAssembly().GetManifestResourceStream(n + ".json.gz");
        if (packed is null) return new T();
        using var open = new GZipStream(packed, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<T>(open)!;
    })).Value;

    /// <summary>What is shown as the box of a game. The first collection has few leaflets of arcade games, so another one stands in for it there.</summary>
    public static string? Cover(Game g) => Art.Address(g.Console, "Named_Boxarts", g.Fact?.Box) ?? (g.Console.Id is Arcade.Id or "dc" ? Side(g, BoxSide.Front) : null);

    /// <summary>Where the scan of a side of its box is, or null when there is none.</summary>
    public static string? Side(Game g, BoxSide side) => g.Fact is { } f && List<Boxes>("boxes." + g.Console.Id) is var all && all.Games.TryGetValue(f.Name, out var three) && three[(int)side] is >= 0 and var n
        ? "https://images.launchbox-app.com/" + Uri.EscapeDataString(all.Pictures[n]) : null;

    /// <summary>Where the scan of its manual is: the item of the Internet Archive, and which file there. Without a file, the item is about this manual alone.</summary>
    public static (string Item, string? File)? Scanned(Game g) => g.Fact is { } f && List<Manuals>("manuals." + g.Console.Id) is var all && all.Games.TryGetValue(f.Name, out var n)
        ? (all.Items[all.Files[n][0].GetInt32()], all.Files[n].Length > 1 ? all.Files[n][1].GetString() : null) : null;

    /// <summary>What its manual is known by on every PC and on the server. Null when there is none.</summary>
    public static string? Address(Game g) => Scanned(g) is { } at ? at.File is { } file ? $"https://archive.org/download/{at.Item}/{file}" : "https://archive.org/details/" + at.Item : null;
    public static bool IsManual(ReadOnlySpan<byte> start) => start[..Math.Min(1024, start.Length)].IndexOf("%PDF-"u8) >= 0;

    /// <summary>One that lies beside the game, with the same name, or in the folder of a game.</summary>
    public static string? Own(Game g)
    {
        try
        {
            var file = Path.ChangeExtension(g.Path, ".pdf");
            if (File.Exists(file)) return file;
            if (Directory.Exists(g.Path)) return Directory.EnumerateFiles(g.Path, "*.pdf").OrderByDescending(f => Path.GetFileName(f).Contains("manual", StringComparison.OrdinalIgnoreCase)).ThenBy(f => f).FirstOrDefault();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return null;
    }

    /// <summary>There is a manual to read.</summary>
    public bool HasManual(Game g) => settings.Covers && Scanned(g) is not null || !g.Theirs && Own(g) is not null;

    // ---- What was fetched ----

    /// <summary>Whether a file is there. When it is, it is one of the last that were used.</summary>
    internal static bool Used(string file)
    {
        try { if (!File.Exists(file)) return false; File.SetLastWriteTimeUtc(file, DateTime.UtcNow); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return File.Exists(file); }
    }

    /// <summary>Keeps a file, and lets go of those that nobody looked at for the longest time when they take more than this.</summary>
    internal static void Keep(string file, byte[] bytes, long most)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var part = $"{file}.{Environment.CurrentManagedThreadId}.part";
            File.WriteAllBytes(part, bytes);
            File.Move(part, file, true);
            Tidy(file, most);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static void Tidy(string newest, long most)
    {
        long sum = 0;
        foreach (var f in new DirectoryInfo(Path.GetDirectoryName(newest)!).GetFiles().OrderByDescending(f => f.FullName == newest).ThenByDescending(f => f.LastWriteTimeUtc))
            if ((sum += f.Length) > most && f.FullName != newest) try { f.Delete(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private const long MostManuals = 1L << 30, MostOne = 90 << 20;
    private static readonly HttpClient Site = Client();
    private static HttpClient Client()
    {
        // The Internet Archive asks programs to say what they are.
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("VibeCast-Retro/1.0");
        return c;
    }
    private readonly SemaphoreSlim _one = new(1);
    /// <summary>One that is fetched for the server alone. It gives way to somebody who wants to read.</summary>
    private CancellationTokenSource? _aside;
    private long _rest;
    private int _refused;

    /// <summary>The manual of a game as a file here. It is fetched the first time.</summary>
    /// <param name="part">How much of it is here, from 0 to 1.</param>
    /// <exception cref="IOException">It can't be had now. The message says why, for whoever wants to read it.</exception>
    public async Task<string> Manual(Game g, Action<double>? part, CancellationToken stop)
    {
        if (!g.Theirs && await Task.Run(() => Own(g), stop).ConfigureAwait(false) is { } own) return own;
        if (!settings.Covers || Scanned(g) is not { } at) throw new IOException($"There is no scan of the manual of {g.Title}.");
        var (file, address) = (FileOf(at), Address(g)!);
        if (Used(file)) { shelf.Have(address, file); return file; }
        try { Volatile.Read(ref _aside)?.Cancel(); } catch (ObjectDisposedException) { }
        await _one.WaitAsync(stop).ConfigureAwait(false);
        try
        {
            if (Used(file)) return file;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (await shelf.Paper(address, file, stop).ConfigureAwait(false))
            {
                log($"the manual of {g.Title} is here from the server: {new FileInfo(file).Length >> 10} KB in {clock.Elapsed.TotalSeconds:0.0} s");
                try { Tidy(file, MostManuals); } catch (IOException) { }
                return file;
            }
            Keep(file, await Download(g, at, part, stop).ConfigureAwait(false), MostManuals);
            if (!File.Exists(file)) throw new IOException("The manual can't be kept on this computer. Is its drive full?");
            shelf.Have(address, file);
            return file;
        }
        finally { _one.Release(); }
    }

    // Different files of one item have names of their own, and so do items.
    private string FileOf((string Item, string? File) at) => Path.Combine(data, "manuals", $"{at.Item}-{System.IO.Hashing.XxHash3.HashToUInt64(System.Text.Encoding.UTF8.GetBytes(at.Item + "/" + at.File)):x16}.pdf");

    /// <summary>
    /// The manual of a game for the server, and whether it had to come over the internet. It is not kept here then, for nobody here wants to read it. Null when
    /// it can't be had at all.
    /// </summary>
    /// <exception cref="IOException">It can't be had now.</exception>
    public async Task<(byte[] All, bool Far)?> ForServer(Game g, CancellationToken stop)
    {
        if (Scanned(g) is not { } at) return null;
        if (FileOf(at) is var file && File.Exists(file)) return (await File.ReadAllBytesAsync(file, stop).ConfigureAwait(false), false);
        if (Environment.TickCount64 < _rest) throw new IOException("The archive is left alone for a while.");
        using var aside = CancellationTokenSource.CreateLinkedTokenSource(stop);
        await _one.WaitAsync(stop).ConfigureAwait(false);
        try
        {
            Volatile.Write(ref _aside, aside);
            return (await Download(g, at, null, aside.Token).ConfigureAwait(false), true);
        }
        catch (IOException) when (Environment.TickCount64 >= _rest) { return null; } // It is not there any more, or too large.
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new IOException("Somebody wants to read."); }
        finally { Volatile.Write(ref _aside, null); _one.Release(); }
    }

    private async Task<byte[]> Download(Game g, (string Item, string? File) at, Action<double>? part, CancellationToken stop)
    {
        try
        {
            if (Environment.TickCount64 < _rest) throw new IOException("The Internet Archive, which has this manual, does not answer right now. Try it again in a few minutes.");
            var inside = at.File ?? await Which(at.Item, stop).ConfigureAwait(false) ?? throw new IOException($"The scan of the manual of {g.Title} is not there any more.");
            var url = $"https://archive.org/download/{at.Item}/{string.Join('/', inside.Split('/').Select(Uri.EscapeDataString))}";
            log($"fetching the manual of {g.Title}: {url}");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            using var answer = await Ask(url, stop).ConfigureAwait(false);
            answer.EnsureSuccessStatusCode();
            var size = answer.Content.Headers.ContentLength;
            if (size > MostOne) throw new IOException($"The scan of the manual of {g.Title} is too large.");
            using var from = await answer.Content.ReadAsStreamAsync(stop).ConfigureAwait(false);
            using var all = new MemoryStream();
            var some = new byte[1 << 16];
            while (true)
            {
                // A line that went dead is not waited for.
                using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop);
                patience.CancelAfter(TimeSpan.FromSeconds(30));
                var n = await from.ReadAsync(some, patience.Token).ConfigureAwait(false);
                if (n == 0) break;
                all.Write(some, 0, n);
                if (all.Length > MostOne) throw new IOException($"The scan of the manual of {g.Title} is too large.");
                if (size > 0) part?.Invoke(Math.Min(1, all.Length / (double)size));
            }
            if (size is { } whole && all.Length != whole) throw new HttpRequestException("it ended too soon");
            var bytes = all.ToArray();
            if (!IsManual(bytes)) throw new IOException($"The scan of the manual of {g.Title} can't be read.");
            _refused = 0;
            log($"the manual of {g.Title} is here: {bytes.Length >> 10} KB in {clock.Elapsed.TotalSeconds:0.0} s");
            return bytes;
        }
        catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone or HttpStatusCode.Forbidden)
        {
            log($"the manual of {g.Title} is not there: {e.Message}");
            throw new IOException($"The scan of the manual of {g.Title} is not there any more.", e);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is OperationCanceledException && !stop.IsCancellationRequested)
        {
            // Left alone for a while, longer each time.
            var pause = 15 << Math.Min(_refused++, 5);
            _rest = Environment.TickCount64 + pause * 1000L;
            log($"the manual of {g.Title} did not come: {e.Message}. Asking again in {pause} s at the earliest");
            throw new IOException("The Internet Archive, which has this manual, does not answer right now. Try it again in a few minutes.", e);
        }
    }

    /// <summary>Now and then one of its many computers has a hiccup, and the next one asked has not.</summary>
    private static async Task<HttpResponseMessage> Ask(string url, CancellationToken stop)
    {
        for (var pause = 1000; ; pause *= 3)
        {
            var answer = await Site.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false);
            if (answer.StatusCode != HttpStatusCode.InternalServerError || pause > 3000) return answer;
            answer.Dispose();
            await Task.Delay(pause, stop).ConfigureAwait(false);
        }
    }

    private async Task<string?> Which(string item, CancellationToken stop)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop);
        patience.CancelAfter(TimeSpan.FromSeconds(30));
        using var list = JsonDocument.Parse(await Site.GetStringAsync($"https://archive.org/metadata/{item}/files", patience.Token).ConfigureAwait(false));
        return !list.RootElement.TryGetProperty("result", out var files) ? null : Best(files.EnumerateArray().Select(f => (f.GetProperty("name").GetString() ?? "", f.TryGetProperty("size", out var s) && long.TryParse(s.GetString(), out var n) ? n : 0)));
    }

    /// <summary>Which file of an item is the manual: the best scan that comes in a moment. Of a very large one the site has a smaller copy, whose name ends in _text.</summary>
    internal static string? Best(IEnumerable<(string Name, long Size)> files)
    {
        var all = files.Where(f => f.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) && f.Size is > 40 << 10 and < MostOne).ToList();
        bool Copy(string n) => n.EndsWith("_text.pdf", StringComparison.OrdinalIgnoreCase);
        bool Aside(string n) => new[] { "map", "poster", "box", "cover" }.Any(w => n.Contains(w, StringComparison.OrdinalIgnoreCase));
        return all.Where(f => f.Size < 40 << 20).OrderBy(f => Aside(f.Name)).ThenBy(f => Copy(f.Name)).ThenByDescending(f => f.Size).Concat(all.OrderBy(f => f.Size)).Select(f => f.Name).FirstOrDefault();
    }
}
