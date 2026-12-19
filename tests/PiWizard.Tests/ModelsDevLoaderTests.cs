using System.Net;
using System.Net.Http;
using System.Text;
using PiWizard.Core;

namespace PiWizard.Tests;

public class ModelsDevLoaderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "piwizard-modelsdev-" + Guid.NewGuid().ToString("N"));

    public ModelsDevLoaderTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* ignore */ }
    }

    private const string CatalogJson = """
    {
      "minimax": {
        "name": "MiniMax",
        "models": {
          "MiniMax-M3.1-Flash": {
            "name": "MiniMax M3.1 Flash",
            "limit": { "context": 1048576, "output": 524288 }
          }
        }
      }
    }
    """;

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> _responder;
        public int RequestCount { get; private set; }

        public StubHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> responder) => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(_responder(request, cancellationToken));
        }
    }

    private static HttpResponseMessage Ok(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task LoadAsync_returns_fetched_catalog_even_when_cache_cannot_be_written()
    {
        // 父路径是一个普通文件，缓存目录必然无法创建
        var blocker = Path.Combine(_dir, "blocker");
        File.WriteAllText(blocker, "x");
        var cachePath = Path.Combine(blocker, "cache", "models.dev.json");

        using var handler = new StubHandler((_, _) => Ok(CatalogJson));
        using var http = new HttpClient(handler);

        var result = await ModelsDevLoader.LoadAsync(cachePath, http, forceRefresh: false);

        Assert.NotNull(result.Catalog);
        Assert.False(result.FromCache);
        Assert.False(result.Stale);
        Assert.Contains("MiniMax-M3.1-Flash", result.Catalog!.Entries.Select(e => e.ModelId));
        Assert.Contains("缓存写入失败", result.Message);
    }

    [Fact]
    public async Task LoadAsync_propagates_cancellation_when_token_is_cancelled()
    {
        var cachePath = Path.Combine(_dir, "cache", "models.dev.json");
        using var handler = new StubHandler((_, _) => Ok(CatalogJson));
        using var http = new HttpClient(handler);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ModelsDevLoader.LoadAsync(cachePath, http, forceRefresh: false, cts.Token));
    }

    [Fact]
    public async Task LoadAsync_uses_fresh_cache_without_request()
    {
        var cachePath = Path.Combine(_dir, "cache", "models.dev.json");
        Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
        File.WriteAllText(cachePath, CatalogJson);

        using var handler = new StubHandler((_, _) => Ok("{}"));
        using var http = new HttpClient(handler);

        var result = await ModelsDevLoader.LoadAsync(cachePath, http, forceRefresh: false);

        Assert.NotNull(result.Catalog);
        Assert.True(result.FromCache);
        Assert.False(result.Stale);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task LoadAsync_falls_back_to_stale_cache_when_fetch_fails()
    {
        var cachePath = Path.Combine(_dir, "cache", "models.dev.json");
        Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
        File.WriteAllText(cachePath, CatalogJson);
        File.SetLastWriteTimeUtc(cachePath, DateTime.UtcNow - TimeSpan.FromDays(30));

        using var handler = new StubHandler((_, _) => throw new HttpRequestException("offline"));
        using var http = new HttpClient(handler);

        var result = await ModelsDevLoader.LoadAsync(cachePath, http, forceRefresh: false);

        Assert.NotNull(result.Catalog);
        Assert.True(result.FromCache);
        Assert.True(result.Stale);
        Assert.Contains("拉取失败", result.Message);
    }
}