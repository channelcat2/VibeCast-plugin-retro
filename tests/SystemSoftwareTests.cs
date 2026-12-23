using System.IO;
using System.Net;
using System.Net.Http;
using Xunit;

namespace VibeCast.Retro.Tests;

public sealed class SystemSoftwareTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("retro-software").FullName;
    public void Dispose() => Directory.Delete(_folder, true);
    private string To => Path.Combine(_folder, "rpcs3", "PS3UPDAT.PUP");

    private const string Listed = "# US\nDest=84;CompatibleSystemSoftwareVersion=4.9300-;\n" +
        "Dest=84;ImageVersion=00010b94;SystemSoftwareVersion=4.9300;CDN=http://dus01.ps3.update.playstation.net/update/ps3/image/us/1/PS3PATCH.PUP;CDN_Timeout=30;\n" +
        "Dest=84;ImageVersion=00010b94;SystemSoftwareVersion=4.9300;CDN=http://dus01.ps3.update.playstation.net/update/ps3/image/us/1/PS3UPDAT.PUP;CDN_Timeout=30;\n";

    /// <summary>Sony's server, with zeros after the first bytes.</summary>
    private sealed class Sony(string head, long says, long sends, string list = Listed) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage ask, CancellationToken ct)
        {
            if (ask.RequestUri!.ToString() == SystemSoftware.List) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(list) });
            Assert.Equal("http://dus01.ps3.update.playstation.net/update/ps3/image/us/1/PS3UPDAT.PUP", ask.RequestUri.ToString());
            var all = new byte[sends];
            System.Text.Encoding.ASCII.GetBytes(head).CopyTo(all, 0);
            // Not a MemoryStream, whose length would be believed instead of what was said.
            var content = new StreamContent(new BufferedStream(new MemoryStream(all)));
            content.Headers.ContentLength = says;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    private const long Size = 100 << 20;

    [Fact]
    public async Task ComesFromSony()
    {
        var last = 0.0;
        await SystemSoftware.Fetch(To, p => last = p, default, new(new Sony("SCEUF\0\0\0", Size, Size)));
        Assert.Equal((Size, 1.0), (new FileInfo(To).Length, last));
        Assert.Equal("ps3", ConsoleFiles.Of(new(To)));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(To)!));
    }

    [Theory]
    [InlineData("<html>", Size, Size)] // Something else, such as the page of a hotel.
    [InlineData("SCEUF\0\0\0", Size, Size - 5)] // Broken off.
    [InlineData("SCEUF\0\0\0", 5000, 5000)]
    public async Task NothingIsLeftOfWhatIsNotRight(string head, long says, long sends)
    {
        var e = await Assert.ThrowsAnyAsync<Exception>(() => SystemSoftware.Fetch(To, null, default, new(new Sony(head, says, sends))));
        Assert.True(SystemSoftware.IsTrouble(e), e.ToString());
        Assert.False(File.Exists(To) || File.Exists(To + ".part"));
    }

    [Fact]
    public async Task OnlySonysAddressesAreFollowed()
    {
        Assert.Null(SystemSoftware.Newest("CDN=http://example.com/PS3UPDAT.PUP;"));
        Assert.Null(SystemSoftware.Newest("CDN=http://evilplaystation.net/PS3UPDAT.PUP;"));
        Assert.Null(SystemSoftware.Newest("CDN=http://dus01.ps3.update.playstation.net/PS3PATCH.PUP;"));
        await Assert.ThrowsAsync<InvalidDataException>(() => SystemSoftware.Fetch(To, null, default, new(new Sony("", 0, 0, "nothing"))));
    }

    [Fact]
    public async Task ItCanBeGivenUp()
    {
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SystemSoftware.Fetch(To, p => { if (p > 0.2) stop.Cancel(); }, stop.Token, new(new Sony("SCEUF\0\0\0", Size, Size))));
        Assert.False(File.Exists(To) || File.Exists(To + ".part"));
    }
}
