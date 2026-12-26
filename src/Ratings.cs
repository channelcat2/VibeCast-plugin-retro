using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VibeCast.Retro;

/// <summary>
/// What helps to choose a game: the score of a magazine, with its name, and in how many languages Wikipedia has an article about it. Some scores come with the
/// plugin, see tools/scores.js. The rest is in Wikidata (CC0), and is asked for one game at a time, only when somebody looks at it, and then kept for good.
/// Nothing is made up: a game without a score has none.
/// </summary>
/// <param name="folder">Where the answers are kept.</param>
/// <param name="on">Whether the internet may be asked.</param>
internal sealed partial class Ratings(string folder, Func<bool> on, Action<string> log, HttpClient? client = null)
{
    internal const string Site = "https://www.wikidata.org/w/api.php?format=json&";
    /// <summary>What was found for an article. A score belongs to one console, so it is kept with that.</summary>
    internal sealed record Known(string Score, int Languages);

    private static readonly HttpClient Usual = Client();
    private static HttpClient Client()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 4 << 20 };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("retro-games-facts/1.0"); // Wikimedia wants one.
        return c;
    }
    private readonly HttpClient _client = client ?? Usual;
    private readonly SemaphoreSlim _one = new(1);
    private readonly string _file = Path.Combine(folder, "ratings.json");
    private readonly Lazy<ConcurrentDictionary<string, Known>> _kept = new(() =>
    {
        try { return JsonSerializer.Deserialize<ConcurrentDictionary<string, Known>>(File.ReadAllBytes(Path.Combine(folder, "ratings.json"))) ?? []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return []; }
    });
    private long _rest;
    private int _refused;

    private static readonly Lazy<Dictionary<string, string[]>> Shipped = new(() =>
    {
        using var s = typeof(Ratings).Assembly.GetManifestResourceStream("scores.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string[]>>(s)!;
    });

    /// <summary>The consoles as Wikidata has them. A score that belongs to another one doesn't count.</summary>
    private static readonly Dictionary<string, string[]> Consoles = new()
    {
        ["snes"] = ["Q183259"], ["nes"] = ["Q172742"], ["n64"] = ["Q184839"], ["gb"] = ["Q186437"], ["gbc"] = ["Q203992"], ["gba"] = ["Q188642"], ["genesis"] = ["Q10676"],
        ["sms"] = ["Q209868"], ["psx"] = ["Q10677"], ["ps2"] = ["Q10680"], ["ps3"] = ["Q10683"], ["dc"] = ["Q184198"], ["gc"] = ["Q182172"], ["wii"] = ["Q8079"], ["wiiu"] = ["Q56942"],
        ["xbox"] = ["Q132020"], ["x360"] = ["Q48263"], ["dos"] = ["Q170434", "Q47604"], ["arcade"] = ["Q192851"],
    };

    /// <summary>One line such as "9/10 in Edge  ·  On Wikipedia in 35 languages", or null when nothing is known.</summary>
    public async Task<string?> Of(string system, string? article, CancellationToken ct)
    {
        if (article is null) return null;
        var key = $"{system} {article}";
        if (!_kept.Value.TryGetValue(key, out var known) && on() && Environment.TickCount64 >= Volatile.Read(ref _rest))
        {
            await _one.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (!_kept.Value.TryGetValue(key, out known) && Environment.TickCount64 >= _rest)
                {
                    known = await Ask(system, article, ct).ConfigureAwait(false);
                    _refused = 0;
                    _kept.Value[key] = known;
                    Keep();
                }
            }
            catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException && !ct.IsCancellationRequested)
            {
                // It is left alone for longer and longer.
                var pause = 60 << Math.Min(_refused++, 6);
                Volatile.Write(ref _rest, Environment.TickCount64 + pause * 1000L);
                log($"no rating for a game: {e.Message} Asking again in {pause} s at the earliest");
            }
            finally { _one.Release(); }
        }
        var said = new List<string>(Shipped.Value.GetValueOrDefault(key) ?? []);
        if (said.Count == 0 && known is { Score.Length: > 0 }) said.Add(known.Score);
        if (known is { Languages: > 1 }) said.Add($"On Wikipedia in {known.Languages} languages");
        return said.Count == 0 ? null : string.Join("  ·  ", said);
    }

    private void Keep()
    {
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(_file + ".new", JsonSerializer.SerializeToUtf8Bytes(_kept.Value));
            File.Move(_file + ".new", _file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"the ratings can't be kept: {e.Message}"); }
    }

    private async Task<JsonElement> Get(string what, CancellationToken ct)
    {
        using var answer = await _client.GetAsync(Site + what, ct).ConfigureAwait(false);
        answer.EnsureSuccessStatusCode();
        await using var s = await answer.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var all = await JsonDocument.ParseAsync(s, cancellationToken: ct).ConfigureAwait(false);
        // It answers with 200 also when it refuses.
        return all.RootElement.TryGetProperty("error", out var e) ? throw new HttpRequestException($"Wikidata said {e}") : all.RootElement.Clone();
    }

    private async Task<Known> Ask(string system, string article, CancellationToken ct)
    {
        var found = await Get($"action=wbgetentities&sites=enwiki&redirects=yes&props=sitelinks&titles={Uri.EscapeDataString(article)}", ct).ConfigureAwait(false);
        if (!found.TryGetProperty("entities", out var all) || all.EnumerateObject().FirstOrDefault() is not { Name: ['Q', ..] id } one) return new("", 0);
        // Only the Wikipedias themselves, and not such as "enwikiquote" and "commonswiki".
        var languages = one.Value.TryGetProperty("sitelinks", out var links) && links.ValueKind == JsonValueKind.Object ? links.EnumerateObject().Count(l => l.Name.EndsWith("wiki", StringComparison.Ordinal) && l.Name is not ("commonswiki" or "specieswiki" or "metawiki" or "wikidatawiki")) : 0;
        var claims = await Get($"action=wbgetclaims&property=P444&entity={id}", ct).ConfigureAwait(false);
        if (Best(system, claims) is not var (score, by)) return new("", languages);
        var names = await Get($"action=wbgetentities&props=labels&languages=en%7Cmul&ids={by}", ct).ConfigureAwait(false);
        var name = names.TryGetProperty("entities", out var e) && e.TryGetProperty(by, out var who) && who.TryGetProperty("labels", out var labels) && labels.ValueKind == JsonValueKind.Object
            ? labels.EnumerateObject().Select(l => l.Value.GetProperty("value").GetString()).FirstOrDefault() : null;
        return new(name is null ? "" : $"{score} in {name}", languages); // Without who said it, a score says nothing.
    }

    /// <summary>The score for this console: of Metacritic, or else the one in the middle.</summary>
    internal static (string Score, string By)? Best(string system, JsonElement answer)
    {
        if (!answer.TryGetProperty("claims", out var claims) || claims.ValueKind != JsonValueKind.Object || !claims.TryGetProperty("P444", out var all)) return null;
        var mine = Consoles.GetValueOrDefault(system) ?? [];
        var fit = new List<(string Score, string By, double Part)>();
        foreach (var c in all.EnumerateArray())
        {
            if (c.TryGetProperty("rank", out var rank) && rank.GetString() == "deprecated") continue;
            if (!c.TryGetProperty("mainsnak", out var snak) || !snak.TryGetProperty("datavalue", out var v) || v.GetProperty("value") is not { ValueKind: JsonValueKind.String } text) continue;
            if (Part(text.GetString()!) is not { } part || Ids(c, "P447") is not [var by, ..]) continue;
            var on = Ids(c, "P400");
            if (on.Count > 0 && !on.Any(mine.Contains)) continue;
            fit.Add((text.GetString()!.Replace(" ", ""), by, part));
        }
        if (fit.Count == 0) return null;
        if (fit.Find(f => f.By == "Q150248") is { By.Length: > 0 } known) return (known.Score, known.By);
        var middle = fit.OrderBy(f => f.Part).ElementAt((fit.Count - 1) / 2);
        return (middle.Score, middle.By);
    }

    private static List<string> Ids(JsonElement claim, string property) => claim.TryGetProperty("qualifiers", out var q) && q.TryGetProperty(property, out var all)
        ? [.. all.EnumerateArray().Select(s => s.TryGetProperty("datavalue", out var v) && v.GetProperty("value") is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty("id", out var id) ? id.GetString() : null).OfType<string>()] : [];

    /// <summary>"96%", "9/10" or "4.5/5" as a part of the whole. Other ways to rate are left out.</summary>
    private static double? Part(string score)
    {
        if (Rated().Match(score) is not { Success: true } m) return null;
        var of = m.Groups[2].Success ? double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) : 100;
        var part = double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) / of;
        return of > 0 && part <= 1 ? part : null;
    }
    [GeneratedRegex(@"^\s*(\d{1,3}(?:\.\d+)?)\s*(?:%|/\s*(\d{1,3}))\s*$")] private static partial Regex Rated();
}
