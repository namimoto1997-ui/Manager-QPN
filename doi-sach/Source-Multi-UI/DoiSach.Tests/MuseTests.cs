using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using DoiSach.Engine;
using Xunit;

namespace DoiSach.Tests;

public class MuseTests
{
    sealed class Gateway : HttpMessageHandler
    {
        public int Status = 200;
        public string Body;
        public string Path;
        public bool Authorized;
        public string Reply = """{"choices":[{"message":{"content":"{\"muc\":4}"}}]}""";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Authorized = request.Headers.Authorization?.ToString() == "Bearer dummy-test-key";
            Path = request.RequestUri.AbsoluteUri;
            Body = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
            if (Status == 0) throw new HttpRequestException();
            var models = """{"data":[{"id":"muse-spark"},{"id":"muse-video"}]}""";
            return new HttpResponseMessage((HttpStatusCode)Status) {
                Content = new StringContent(request.Method == HttpMethod.Get ? models : Reply)
            };
        }
    }

    [Fact]
    public async Task ModelsAndQpnUseLocalGateway()
    {
        var gateway = new Gateway();
        using var client = new HttpClient(gateway);
        var chat = new MuseChat("dummy-test-key", 30, client);
        Assert.Equal("muse-spark", Assert.Single(await chat.ListModelsAsync(TestContext.Current.CancellationToken)));
        Assert.Equal("http://127.0.0.1:18610/v1/models", gateway.Path);
        Assert.True(gateway.Authorized);
        gateway.Reply = """{"choices":[{"message":{"content":"Model: A185"}}]}""";
        var ai = new AiAssist(chat);
        Assert.Equal("Model: A185", ai.ReadQpnFields(new byte[] {1,2,3}, "image/png"));
        Assert.Equal("http://127.0.0.1:18610/v1/chat/completions", gateway.Path);
        Assert.Contains("data:image/png;base64,AQID", gateway.Body);
        Assert.Contains("muse-spark", gateway.Body);
        Assert.DoesNotContain("dummy-test-key", gateway.Body);
        Assert.True(gateway.Authorized && chat.LastImageSent);
    }

    [Theory]
    [InlineData(200)]
    [InlineData(401)]
    [InlineData(429)]
    [InlineData(0)]
    public void DeckUsesProviderOrFallsBackToRules(int status)
    {
        var gateway = new Gateway { Status = status };
        using var client = new HttpClient(gateway);
        var ai = new AiAssist(new MuseChat("dummy-test-key", 30, client));
        var engine = new ChuanHoa(ai) { AiClassifyAll = true };
        var output = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pptx");
        try
        {
            var result = engine.Run(Path.Combine(AppContext.BaseDirectory, "mapping.pptx"), output);
            Assert.NotEmpty(PptxPackage.Open(output).SlideParts());
            var slide = result.Slides.Single(x => x.OrigIndex == 5);
            Assert.Equal(status == 200 ? 4 : 7, slide.Muc);
            Assert.Equal(status == 200, slide.ByAi);
            Assert.Equal(status != 200, result.AiErrors.Any());
            Assert.DoesNotContain("dummy-test-key", result.Summary());
        }
        finally { File.Delete(output); }
    }

    [Fact]
    public void MissingKeyDoesNotUseAnotherProvider()
    {
        var settings = new AiSettings { Provider = "muse2api", Enabled = true };
        var read = AiSettings.FromJson(MiniJson.Serialize(settings.ToDict()));
        Assert.Equal("muse2api", read.Provider);
        Assert.Null(AiFactory.Create(read, null, out var note));
        Assert.Contains("Muse2API", note);
        Assert.Null(AiFactory.CreateVision(read, null));
    }

    [Theory]
    [InlineData("", "http://127.0.0.1:18610/v1")]
    [InlineData("  ", "http://127.0.0.1:18610/v1")]
    [InlineData("http://192.168.1.50:18610", "http://192.168.1.50:18610/v1")]
    [InlineData("https://muse.example.com/v1/chat/completions", "https://muse.example.com/v1")]
    [InlineData("http://127.0.0.1:19000/custom/models/", "http://127.0.0.1:19000/custom")]
    public void NormalizeUrl_HandlesDefaultsAndSuffixes(string input, string expected)
    {
        Assert.Equal(expected, MuseChat.NormalizeUrl(input));
    }

    [Theory]
    [InlineData("not-a-url")]
    [InlineData("ftp://127.0.0.1:18610/v1")]
    [InlineData("http://user:pass@127.0.0.1:18610/v1")]
    [InlineData("http://127.0.0.1:18610/v1?x=1")]
    public void NormalizeUrl_RejectsInvalidAddresses(string input)
    {
        Assert.Throws<AiError>(() => MuseChat.NormalizeUrl(input));
    }

    [Fact]
    public async Task CustomUrl_IsUsedForModelsCompletionsAndNetworkErrors()
    {
        var gateway = new Gateway();
        using var client = new HttpClient(gateway);
        var chat = new MuseChat("dummy-test-key", 30, "https://muse.example.com:8443", client);
        Assert.Equal("https://muse.example.com:8443/v1", chat.BaseUrl);

        Assert.Equal("muse-spark", Assert.Single(await chat.ListModelsAsync(TestContext.Current.CancellationToken)));
        Assert.Equal("https://muse.example.com:8443/v1/models", gateway.Path);

        var reply = await chat.CompleteAsync("sys", "usr", null, null, TestContext.Current.CancellationToken);
        Assert.Equal("{\"muc\":4}", reply);
        Assert.Equal("https://muse.example.com:8443/v1/chat/completions", gateway.Path);

        gateway.Status = 0;
        var err = await Assert.ThrowsAsync<AiError>(() => chat.CompleteAsync("sys", "usr", null, null, TestContext.Current.CancellationToken));
        Assert.Contains("https://muse.example.com:8443/v1", err.Message);
    }

    sealed class MemProtector : IKeyProtector
    {
        public byte[] Protect(byte[] plain) => plain;
        public byte[] Unprotect(byte[] blob) => blob;
    }

    [Fact]
    public void SettingsAndFactory_RoundTripCustomMuseUrl()
    {
        var legacy = AiSettings.FromJson("{\"provider\":\"muse2api\",\"enabled\":true}");
        Assert.Equal(MuseChat.Endpoint, legacy.MuseUrl);

        var settings = new AiSettings { Provider = "muse2api", Enabled = true, MuseUrl = "http://10.0.0.12:18610/v1" };
        var roundTrip = AiSettings.FromJson(MiniJson.Serialize(settings.ToDict()));
        Assert.Equal("http://10.0.0.12:18610/v1", roundTrip.MuseUrl);

        var dir = Path.Combine(Path.GetTempPath(), "ds-muse-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var keys = new KeyStore(dir, new MemProtector());
            keys.For(roundTrip).Save("dummy-test-key");

            var textModel = Assert.IsType<MuseChat>(AiFactory.Create(roundTrip, keys, out var note));
            Assert.Null(note);
            Assert.Equal("http://10.0.0.12:18610/v1", textModel.BaseUrl);

            var visionModel = Assert.IsType<MuseChat>(AiFactory.CreateVision(roundTrip, keys));
            Assert.Equal("http://10.0.0.12:18610/v1", visionModel.BaseUrl);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
