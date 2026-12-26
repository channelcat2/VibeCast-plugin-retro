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

/// <summary>The sides of a box: its spine is on the left of the front, and the other narrow side on the right.</summary>
internal enum BoxSide { Front, Back, Spine, Other, Top, Bottom }

/// <summary>Where a side is in a scan, in parts of its size, and how many quarter turns to the right make it upright.</summary>
internal sealed record Cut(string Address, double X = 0, double Y = 0, double W = 1, double H = 1, int Turn = 0)
{
    public bool Whole => (X, Y, W, H, Turn) == (0, 0, 1, 1, 0);
    /// <summary>It is a part of a large scan of the Internet Archive, which is not asked for more than somebody looks at.</summary>
    public bool Slow => Address.StartsWith(Archive.Host, StringComparison.Ordinal);
    /// <summary>What it is known by, with its place when there are more in the same scan.</summary>
    public string Key => Whole ? Address : FormattableString.Invariant($"{Address}#{X:0.####},{Y:0.####},{W:0.####},{H:0.####},{Turn}");
}

/// <summary>
/// The scans of boxes and manuals: which belong to which game, and those that were fetched. The lists are in src/data/boxes, made by tools/boxes.py out
/// of the LaunchBox Games Database, in src/data/sides, made by tools/sides.py, for the narrow sides of cardboard boxes, and in src/data/manuals, made by tools/manuals.py out of the Internet Archive. They hold only names. A scan is
/// fetched when it is needed, a manual when somebody opens it, and is kept then. The VibeCast server is asked for it before the internet, see <see cref="ArtShelf"/>.
/// </summary>
internal sealed class Papers(string data, RetroSettings settings, ArtShelf shelf, Action<string> log, Archive? archive = null)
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

    private sealed class Narrow
    {
        [JsonPropertyName("pictures")] public string[] Pictures { get; init; } = [];
        [JsonPropertyName("scans")] public string[] Scans { get; init; } = [];
        /// <summary>For the spine, the other side, the top and the bottom: which picture, or which scan as -1 and below, and where it is there in ten thousandths, and its turns. Null when nobody scanned it. The fifth, if any, is the spine in the scan that has the other sides too.</summary>
        [JsonPropertyName("games")] public Dictionary<string, int[]?[]> Games { get; init; } = [];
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
    public static string? Cover(Game g) => Art.Boxes(g).FirstOrDefault();

    private const string Ours = "vibecast:cover/";
    /// <summary>The cover that was made for a game that never had a box. It comes with this plugin, so nobody has to be asked for it.</summary>
    public static string? Made(Game g) => g.Fact?.Made is { } name ? $"{Ours}{g.Console.Id}/{name}" : null;
    public static bool IsMade(string address) => address.StartsWith(Ours, StringComparison.Ordinal);
    internal static byte[]? ReadMade(string address)
    {
        using var from = Assembly.GetExecutingAssembly().GetManifestResourceStream("covers." + address[Ours.Length..]);
        if (from is null) return null;
        var all = new byte[from.Length];
        from.ReadExactly(all);
        return all;
    }

    private const string Pictured = "https://images.launchbox-app.com/";

    /// <summary>Which scan shows a side of its box, and where. Null when there is none.</summary>
    /// <param name="held">The box is in the hand, where all its narrow sides come from the same scan if there is one. On the shelf, a small picture of the spine is enough.</param>
    public static Cut? Part(Game g, BoxSide side, bool held = false)
    {
        if (side >= BoxSide.Spine && g.Fact is { } f && List<Narrow>("sides." + g.Console.Id) is var all && all.Games.TryGetValue(f.Name, out var four))
        {
            if (four[held && side == BoxSide.Spine && four.Length > 4 ? 4 : side - BoxSide.Spine] is not { } at) return null;
            var address = at[0] >= 0 ? Pictured + Uri.EscapeDataString(all.Pictures[at[0]]) : Archive.Host + "download/" + string.Join('/', all.Scans[-1 - at[0]].Split('/').Select(Uri.EscapeDataString));
            return at.Length < 6 ? new(address, Turn: at.Length > 1 ? at[1] : 0) : new(address, at[1] / 1e4, at[2] / 1e4, at[3] / 1e4, at[4] / 1e4, at[5]);
        }
        return side <= BoxSide.Spine && Listed(g, side) is { } whole ? new(whole) : null;
    }
    /// <summary>Where the scan of a side of its box is, or null when there is none.</summary>
    public static string? Side(Game g, BoxSide side) => Part(g, side)?.Address;

    private static string? Listed(Game g, BoxSide side) => g.Fact is { } f && List<Boxes>("boxes." + g.Console.Id) is var all && all.Games.TryGetValue(f.Name, out var three) && three[(int)side] is >= 0 and var n
        ? Pictured + Uri.EscapeDataString(all.Pictures[n]) : null;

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

    /// <summary>The kinds of files a guide of one's own can be.</summary>
    private static readonly string[] Guides = [".pdf", ".txt", ".html", ".htm"];
    /// <summary>A guide of one's own: a file beside the game with the same name and " guide" behind it, or one called "guide" in the folder of a game.</summary>
    public static string? OwnGuide(Game g)
    {
        if (g.Theirs) return null;
        try
        {
            var name = Directory.Exists(g.Path) ? Path.Combine(g.Path, "guide") : Path.ChangeExtension(g.Path, null) + " guide";
            return Guides.Select(e => name + e).FirstOrDefault(File.Exists);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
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
    private readonly Archive _archive = archive ?? new();

    /// <summary>The manual of a game as a file here. It is fetched the first time.</summary>
    /// <param name="part">How much of it is here, from 0 to 1.</param>
    /// <exception cref="IOException">It can't be had now. The message says why, for whoever wants to read it.</exception>
    public async Task<string> Manual(Game g, Action<double>? part, CancellationToken stop)
    {
        if (!g.Theirs && await Task.Run(() => Own(g), stop).ConfigureAwait(false) is { } own) return own;
        if (!settings.Covers || Scanned(g) is not { } at) throw new IOException($"No manual is available for {g.Title}.");
        var (file, address) = (FileOf(at), Address(g)!);
        if (Used(file)) { shelf.Have(address, file); return file; }
        _archive.Hurry();
        await _archive.Turn(stop).ConfigureAwait(false);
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
            await using (var all = await Download(g, at, part, stop).ConfigureAwait(false))
                try
                {
                    var made = $"{file}.{Environment.CurrentManagedThreadId}.part";
                    await using (var to = File.Create(made)) await all.CopyToAsync(to, stop).ConfigureAwait(false);
                    File.Move(made, file, true);
                    Tidy(file, MostManuals);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            if (!File.Exists(file)) throw new IOException("Couldn't save the manual. Check that the drive isn't full.");
            shelf.Have(address, file);
            return file;
        }
        finally { _archive.Done(); }
    }

    // Different files of one item have names of their own, and so do items.
    private string FileOf((string Item, string? File) at) => Path.Combine(data, "manuals", $"{at.Item}-{System.IO.Hashing.XxHash3.HashToUInt64(System.Text.Encoding.UTF8.GetBytes(at.Item + "/" + at.File)):x16}.pdf");

    /// <summary>
    /// The manual of a game for the server, and whether it had to come over the internet. It is not kept here then, for nobody here wants to read it. Null when
    /// it can't be had at all.
    /// </summary>
    /// <exception cref="IOException">It can't be had now.</exception>
    public async Task<(Stream All, bool Far)?> ForServer(Game g, CancellationToken stop)
    {
        if (Scanned(g) is not { } at) return null;
        if (FileOf(at) is var file && File.Exists(file)) return (File.OpenRead(file), false);
        if (_archive.Rests) throw new IOException("The archive is left alone for a while.");
        using var aside = CancellationTokenSource.CreateLinkedTokenSource(stop);
        await _archive.Turn(stop).ConfigureAwait(false);
        try
        {
            _archive.Aside = aside;
            return (await Download(g, at, null, aside.Token).ConfigureAwait(false), true);
        }
        catch (IOException) when (!_archive.Rests) { return null; } // It is not there any more, or too large.
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new IOException("Someone wants to read."); }
        finally { _archive.Aside = null; _archive.Done(); }
    }

    /// <summary>
    /// In a file that is gone once it is closed. In memory it would be there several times over while it grows, and .NET gives that back late: with one manual
    /// after another for the server, hundreds of megabytes piled up.
    /// </summary>
    private async Task<Stream> Download(Game g, (string Item, string? File) at, Action<double>? part, CancellationToken stop)
    {
        FileStream? all = null;
        try
        {
            if (_archive.Rests) throw new IOException("The Internet Archive isn't responding. Try again in a few minutes.");
            var inside = at.File ?? await Which(at.Item, stop).ConfigureAwait(false) ?? throw new IOException($"The manual of {g.Title} is no longer available.");
            var url = $"https://archive.org/download/{at.Item}/{string.Join('/', inside.Split('/').Select(Uri.EscapeDataString))}";
            log($"fetching the manual of {g.Title}: {url}");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            using var answer = await _archive.Ask(url, stop).ConfigureAwait(false);
            answer.EnsureSuccessStatusCode();
            var size = answer.Content.Headers.ContentLength;
            if (size > MostOne) throw new IOException($"The manual of {g.Title} is too large.");
            using var from = await answer.Content.ReadAsStreamAsync(stop).ConfigureAwait(false);
            var folder = Directory.CreateDirectory(Path.Combine(data, "manuals")).FullName;
            all = new FileStream(Path.Combine(folder, $"{Guid.NewGuid():N}.part"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1 << 16, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
            var some = new byte[1 << 16];
            while (true)
            {
                // A line that went dead is not waited for.
                using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop);
                patience.CancelAfter(TimeSpan.FromSeconds(30));
                var n = await from.ReadAsync(some, patience.Token).ConfigureAwait(false);
                if (n == 0) break;
                await all.WriteAsync(some.AsMemory(0, n), stop).ConfigureAwait(false);
                if (all.Length > MostOne) throw new IOException($"The manual of {g.Title} is too large.");
                if (size > 0) part?.Invoke(Math.Min(1, all.Length / (double)size));
            }
            if (size is { } whole && all.Length != whole) throw new HttpRequestException("it ended too soon");
            all.Position = 0;
            var many = await all.ReadAtLeastAsync(some.AsMemory(0, 1024), 1024, false, stop).ConfigureAwait(false);
            all.Position = 0;
            if (!IsManual(some.AsSpan(0, many))) throw new IOException($"Couldn't open the manual of {g.Title}.");
            _archive.Answered();
            log($"the manual of {g.Title} is here: {all.Length >> 10} KB in {clock.Elapsed.TotalSeconds:0.0} s");
            var done = all;
            all = null;
            return done;
        }
        catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone or HttpStatusCode.Forbidden)
        {
            log($"the manual of {g.Title} is not there: {e.Message}");
            throw new IOException($"The manual of {g.Title} is no longer available.", e);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is OperationCanceledException && !stop.IsCancellationRequested)
        {
            // Left alone for a while, longer each time.
            log($"the manual of {g.Title} did not come: {e.Message}. Asking again in {_archive.Refused()} s at the earliest");
            throw new IOException("The Internet Archive isn't responding. Try again in a few minutes.", e);
        }
        finally { all?.Dispose(); }
    }

    private async Task<string?> Which(string item, CancellationToken stop)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop);
        patience.CancelAfter(TimeSpan.FromSeconds(30));
        using var list = JsonDocument.Parse(await _archive.Site.GetStringAsync($"https://archive.org/metadata/{item}/files", patience.Token).ConfigureAwait(false));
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
