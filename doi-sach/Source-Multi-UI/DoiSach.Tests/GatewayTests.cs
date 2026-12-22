using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using DoiSach.Engine;
using Xunit;

namespace DoiSach.Tests;

public class GatewayTests
{
    sealed class Server : HttpMessageHandler
    {
        public readonly List<string> Calls = new();
        public bool Fallback;
        public string Payload;
        public bool Authorized;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Authorized = req.Headers.Authorization?.ToString() == "Bearer test-key";
            var path = req.RequestUri.AbsolutePath;
            Calls.Add(path);
            if (req.Content != null) Payload = await req.Content.ReadAsStringAsync(ct);
            if (Fallback && path == "/v1/responses") return new HttpResponseMessage(HttpStatusCode.NotFound);
            string reply = path switch {
                "/v1/models" => """{"data":[{"id":"gpt-image-1"},{"id":"gpt-demo"}]}""",
                "/v1/responses" => """{"output_text":"text"}""",
                "/v1/chat/completions" => """{"choices":[{"message":{"content":"chat"}}]}""",
                _ => throw new InvalidOperationException()
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(reply) };
        }
    }

    [Theory]
    [InlineData("""{"provider":"100milion"}""")]
    [InlineData("""{"provider":"100milion","millionUrl":"","millionModel":""}""")]
    public async Task MillionOnlyNeedsKey(string json)
    {
        var cfg = AiSettings.FromJson(json);
        Assert.Equal("https://100milionseek.top/v1", cfg.GatewayUrl);
        var server = new Server();
        using var client = new HttpClient(server);
        var chat = new GatewayChat(cfg, "test-key", 10, client);
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal("chat", await chat.CompleteAsync("test", "slide", null, null, ct));
        Assert.Contains("deepseek-v4.1-flash-free", server.Payload);
        Assert.True(server.Authorized);
        await Assert.ThrowsAsync<AiError>(() => chat.CompleteAsync("test", "image", new byte[] {1}, "image/png", ct));
        Assert.False(chat.LastImageSent);
        Assert.Equal("/v1/chat/completions", Assert.Single(server.Calls));
    }

    [Theory]
    [InlineData("""{"provider":"codexposta"}""")]
    [InlineData("""{"provider":"codexposta","postaUrl":"","postaModel":""}""")]
    public async Task FostaOnlyNeedsKey(string json)
    {
        var settings = AiSettings.FromJson(json);
        Assert.Equal("Codex Fosta", settings.DisplayProvider);
        Assert.Equal("https://codex.fosta.app/v1", settings.GatewayUrl);
        var server = new Server();
        using var http = new HttpClient(server);
        var chat = new GatewayChat(settings, "test-key", 10, http);
        Assert.Equal("text", await chat.CompleteAsync("test", "question", new byte[]{1,2,3}, "image/png", TestContext.Current.CancellationToken));
        Assert.Equal("/v1/responses", Assert.Single(server.Calls));
        Assert.Contains("gpt-6.2-sol", server.Payload);
        Assert.True(server.Authorized && chat.LastImageSent);
    }

    [Fact]
    public void LegacyCustomKeyIsNotUsedForFosta()
    {
        var cfg = AiSettings.FromJson("""{"provider":"codexposta","postaUrl":"https://other.example/v1","postaModel":"custom"}""");
        var store = new KeyStore(".", null);
        Assert.Equal("custom", cfg.ActiveModel);
        Assert.NotEqual(store.For(cfg).FilePath, store.For(new AiSettings { Provider = "codexposta" }).FilePath);
    }

    [Theory]
    [InlineData("100milion", true)]
    [InlineData("codexposta", false)]
    public async Task DiscoverAndSendImage(string provider, bool fallback)
    {
        var settings = new AiSettings { Provider = provider, MillionUrl = "https://one.example", MillionModel = "", PostaUrl = "https://two.example/v1/", PostaModel = "" };
        var copy = AiSettings.FromJson(MiniJson.Serialize(settings.ToDict()));
        Assert.Equal(provider, copy.Provider);
        var server = new Server {Fallback = fallback};
        using var http = new HttpClient(server);
        var chat = new GatewayChat(copy, "test-key", 10, http);
        var reply = await chat.CompleteAsync("test", "question", new byte[]{1,2,3}, "image/png", TestContext.Current.CancellationToken);
        Assert.Equal("gpt-demo", chat.Model);
        Assert.Equal(fallback ? "chat" : "text", reply);
        Assert.Equal(fallback ? 3 : 2, server.Calls.Count);
        Assert.True(server.Authorized && chat.LastImageSent);
        Assert.Contains("data:image/png;base64,AQID", server.Payload);
        Assert.DoesNotContain("test-key", server.Payload);
    }

    [Theory]
    [InlineData("http://wrong.example")]
    [InlineData("https://wrong.example/?key=x")]
    [InlineData("https://name@wrong.example")]
    [InlineData("")]
    public void RejectInvalidAddress(string url) => Assert.Throws<AiError>(() => GatewayChat.NormalizeUrl(url));

    [Fact]
    public void StoredKeyIsBoundToProviderAndUrl()
    {
        var a = new AiSettings { Provider = "100milion", MillionUrl = "https://a.example", PostaUrl = "https://a.example" };
        var store = new KeyStore(".", null);
        var first = store.For(a).FilePath;
        a.MillionUrl = "https://b.example";
        Assert.NotEqual(first, store.For(a).FilePath);
        a.Provider = "codexposta";
        Assert.NotEqual(first, store.For(a).FilePath);
    }
}
