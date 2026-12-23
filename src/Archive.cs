using System.IO;
using System.Net;
using System.Net.Http;

namespace VibeCast.Retro;

/// <summary>
/// The Internet Archive, which has manuals and unfolded boxes. It belongs to others, so whoever wants something of it takes turns: one thing at a time,
/// and when it does not answer it is left alone, longer each time.
/// </summary>
internal sealed class Archive(HttpClient? client = null)
{
    public const string Host = "https://archive.org/";
    private static readonly HttpClient Usual = Client();
    private static HttpClient Client()
    {
        // It asks programs to say what they are.
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5), MaxResponseContentBufferSize = 40 << 20 };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("VibeCast-Retro/1.0");
        return c;
    }
    public HttpClient Site { get; } = client ?? Usual;
    private readonly SemaphoreSlim _one = new(1);
    /// <summary>What nobody waits for, such as a manual for the server.</summary>
    private CancellationTokenSource? _aside;
    private long _rest;
    private int _refused;

    /// <summary>It is left alone for a while.</summary>
    public bool Rests => Environment.TickCount64 < Volatile.Read(ref _rest);
    public Task Turn(CancellationToken stop) => _one.WaitAsync(stop);
    public void Done() => _one.Release();
    /// <summary>What is fetched now gives way to somebody who waits, until this is set to null.</summary>
    public CancellationTokenSource? Aside { set => Volatile.Write(ref _aside, value); }
    /// <summary>Somebody waits: what is fetched for nobody makes room.</summary>
    public void Hurry() { try { Volatile.Read(ref _aside)?.Cancel(); } catch (ObjectDisposedException) { } }

    public void Answered() => _refused = 0;
    /// <summary>It did not answer. Returns for how many seconds it is left alone.</summary>
    public int Refused()
    {
        var pause = 15 << Math.Min(_refused++, 5);
        Volatile.Write(ref _rest, Environment.TickCount64 + pause * 1000L);
        return pause;
    }

    /// <summary>Now and then one of its many computers has a hiccup, and the next one asked has not.</summary>
    public async Task<HttpResponseMessage> Ask(string url, CancellationToken stop)
    {
        for (var pause = 1000; ; pause *= 3)
        {
            var answer = await Site.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false);
            if (answer.StatusCode is not (HttpStatusCode.InternalServerError or HttpStatusCode.ServiceUnavailable) || pause > 3000) return answer;
            answer.Dispose();
            await Task.Delay(pause, stop).ConfigureAwait(false);
        }
    }

    /// <summary>A picture that lies there. Null when it does not. An <see cref="IOException"/> says that it can't be had now.</summary>
    public async Task<byte[]?> Picture(string url, Action<string> log)
    {
        if (Rests) throw new IOException("The archive is left alone for a while.");
        await Turn(default).ConfigureAwait(false);
        try
        {
            // The one before may have found that nobody answers.
            if (Rests) throw new IOException("The archive is left alone for a while.");
            using var patience = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            using var answer = await Ask(url, patience.Token).ConfigureAwait(false);
            if (answer.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone or HttpStatusCode.Forbidden) { log($"a scan is not there any more: {url}"); return null; }
            answer.EnsureSuccessStatusCode();
            if (answer.Content.Headers.ContentLength > 40 << 20) return null;
            var all = new MemoryStream();
            await answer.Content.CopyToAsync(all, patience.Token).ConfigureAwait(false);
            var bytes = all.ToArray();
            // Files inside a .zip come without their length, and half a picture could still be shown.
            if (bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8]) && bytes.AsSpan(Math.Max(0, bytes.Length - 64)).IndexOf((ReadOnlySpan<byte>)[0xFF, 0xD9]) < 0) throw new HttpRequestException("it ended too soon");
            Answered();
            return bytes.Length > 40 << 20 ? null : bytes;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            log($"a scan of the archive did not come: {e.Message}. Asking again in {Refused()} s at the earliest");
            throw new IOException(e.Message, e);
        }
        finally { Done(); }
    }
}
