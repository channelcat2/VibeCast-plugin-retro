using System.IO;
using System.Net;
using System.Net.Http;
using Xunit;

namespace VibeCast.Retro.Tests;

public sealed class RatingsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ratings-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    /// <summary>Answers as Wikidata does.</summary>
    private sealed class Site(string claims, bool away = false) : HttpMessageHandler
    {
        public int Asked;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked++;
            if (away) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests));
            var q = request.RequestUri!.Query;
            var text = q.Contains("wbgetclaims") ? claims
                : q.Contains("props=labels") ? """{"entities":{"Q1":{"labels":{"en":{"value":"A Magazine"}}},"Q150248":{"labels":{"mul":{"value":"Metacritic"}}}}}"""
                : q.Contains("Nobody") ? """{"entities":{"-1":{"missing":""}}}"""
                : """{"entities":{"Q99":{"sitelinks":{"enwiki":{},"dewiki":{},"frwiki":{},"commonswiki":{},"enwikiquote":{}}}}}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text) });
        }
    }
    private static string Claim(string score, string by, string? on)
    {
        static string Item(string property, string id) => $"\"{property}\":[{{\"datavalue\":{{\"value\":{{\"id\":\"{id}\"}}}}}}]";
        return $"{{\"mainsnak\":{{\"datavalue\":{{\"value\":\"{score}\"}}}},\"rank\":\"normal\",\"qualifiers\":{{{Item("P447", by)}{(on is null ? "" : "," + Item("P400", on))}}}}}";
    }
    private static string Claims(params string[] all) => "{\"claims\":{\"P444\":[" + string.Join(',', all) + "]}}";
    private Ratings Of(Site site, bool on = true) => new(_folder, () => on, _ => { }, new HttpClient(site));

    [Fact]
    public async Task Says_who_gave_the_score_and_asks_only_once()
    {
        var site = new Site(Claims(Claim("96%", "Q1", "Q183259"), Claim("20%", "Q1", "Q10677")));
        Assert.Equal("96% in A Magazine  ·  On Wikipedia in 3 languages", await Of(site).Of("snes", "Some Game", default));
        Assert.Equal(3, site.Asked);
        // Another start of VibeCast knows it still.
        Assert.Equal("96% in A Magazine  ·  On Wikipedia in 3 languages", await Of(site).Of("snes", "Some Game", default));
        Assert.Equal(3, site.Asked);
    }

    [Fact]
    public async Task Invents_nothing()
    {
        // A score of another console, one that isn't a number, one that nobody signed, and more than all.
        var site = new Site(Claims(Claim("96%", "Q1", "Q10677"), Claim("great", "Q1", null), Claim("12/10", "Q1", null), """{"mainsnak":{"datavalue":{"value":"90%"}},"rank":"normal"}"""));
        Assert.Equal("On Wikipedia in 3 languages", await Of(site).Of("snes", "Some Game", default));
        Assert.Null(await Of(new Site("{\"claims\":{}}")).Of("snes", "Nobody", default));
        Assert.Null(await Of(new Site("{\"claims\":[]}")).Of("snes", null, default));
    }

    [Fact]
    public async Task Metacritic_comes_first_and_otherwise_the_one_in_the_middle()
    {
        Assert.StartsWith("81/100 in Metacritic", await Of(new Site(Claims(Claim("9/10", "Q1", null), Claim("81/100", "Q150248", null)))).Of("snes", "One", default));
        Assert.StartsWith("3/5 in A Magazine", await Of(new Site(Claims(Claim("9/10", "Q1", null), Claim("3/5", "Q1", null), Claim("20%", "Q1", null)))).Of("snes", "Two", default));
    }

    [Fact]
    public async Task Scores_that_come_with_the_plugin_need_no_internet()
    {
        var site = new Site(Claims());
        Assert.Equal("8/10 in Edge", await Of(site, false).Of("snes", "Super Metroid", default));
        Assert.Equal(0, site.Asked);
    }

    [Fact]
    public async Task A_service_that_refuses_is_left_alone()
    {
        var (site, log) = (new Site("", true), new List<string>());
        var r = new Ratings(_folder, () => true, log.Add, new HttpClient(site));
        Assert.Null(await r.Of("snes", "Some Game", default));
        Assert.Null(await r.Of("snes", "Other Game", default));
        Assert.Equal(1, site.Asked);
        Assert.Single(log);
    }
}
