using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using PiWizard.Core;

namespace PiWizard.Tests;

public class UpstreamClientTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public List<HttpRequestMessage> Requests { get; } = new();

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(_responder(request));
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task OpenAi_compatible_parses_metadata_and_sends_bearer()
    {
        var handler = new StubHandler(_ => Json("""
        {
          "data": [
            {
              "id": "gpt-x",
              "context_length": 128000,
              "top_provider": { "max_completion_tokens": 8192 },
              "architecture": { "input_modalities": ["text", "image"] },
              "pricing": { "prompt": "0.0000005", "completion": "0.0000015", "input_cache_read": "0.00000005" },
              "supported_parameters": ["reasoning", "temperature"]
            },
            { "id": "plain-model" }
          ]
        }
        """));
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync("openai-completions", "my-proxy", "http://127.0.0.1:9999/v1", "sk-test", null, http);

        Assert.True(result.Success, result.Error);
        Assert.Equal(2, result.Models.Count);
        Assert.Equal("http://127.0.0.1:9999/v1/models", handler.Requests[0].RequestUri!.ToString());
        Assert.Equal("Bearer", handler.Requests[0].Headers.Authorization!.Scheme);
        Assert.Equal("sk-test", handler.Requests[0].Headers.Authorization!.Parameter);

        var gpt = result.Models[0];
        Assert.Equal("gpt-x", gpt.Id);
        Assert.NotNull(gpt.Meta);
        Assert.Equal(128000, gpt.Meta!.ContextWindow);
        Assert.Equal(8192, gpt.Meta.MaxTokens);
        Assert.True(gpt.Meta.Reasoning);
        Assert.Equal(new[] { "text", "image" }, gpt.Meta.Input);
        Assert.Equal(0.5m, gpt.Meta.CostInput);
        Assert.Equal(1.5m, gpt.Meta.CostOutput);
        Assert.Equal(0.05m, gpt.Meta.CostCacheRead);
        Assert.Null(gpt.Meta.CostCacheWrite);

        // 只有 id 的模型：元数据为空
        Assert.Equal("plain-model", result.Models[1].Id);
        Assert.Null(result.Models[1].Meta);
    }

    [Fact]
    public async Task Command_key_is_never_executed_and_skips_request()
    {
        var handler = new StubHandler(_ => Json("""{"data":[]}"""));
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync("openai-completions", "p", "http://127.0.0.1:9999/v1", "!op read op://x/key", null, http);

        Assert.False(result.Success);
        Assert.Contains("!command", result.Error);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Anthropic_paginates_and_sends_headers()
    {
        var handler = new StubHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url.Contains("after_id=claude-a"))
            {
                return Json("""
                {"data":[{"id":"claude-b","display_name":"Claude B","type":"model"}],"has_more":false,"last_id":"claude-b"}
                """);
            }
            return Json("""
            {"data":[{"id":"claude-a","display_name":"Claude A","type":"model"}],"has_more":true,"last_id":"claude-a"}
            """);
        });
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync("anthropic-messages", "anthropic", null, "sk-ant", null, http);

        Assert.True(result.Success, result.Error);
        Assert.Equal(new[] { "claude-a", "claude-b" }, result.Models.Select(m => m.Id).ToArray());
        Assert.Equal("Claude A", result.Models[0].Name);
        Assert.Equal("https://api.anthropic.com/v1/models?limit=1000", handler.Requests[0].RequestUri!.ToString());
        Assert.True(handler.Requests[0].Headers.TryGetValues("x-api-key", out var keys));
        Assert.Equal("sk-ant", keys!.Single());
        Assert.True(handler.Requests[0].Headers.TryGetValues("anthropic-version", out var ver));
        Assert.Equal("2023-06-01", ver!.Single());
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Gemini_lists_models_filters_embeddings_and_maps_limits()
    {
        var handler = new StubHandler(_ => Json("""
        {
          "models": [
            {
              "name": "models/gemini-2.5-pro",
              "displayName": "Gemini 2.5 Pro",
              "inputTokenLimit": 1048576,
              "outputTokenLimit": 65536,
              "supportedGenerationMethods": ["generateContent", "countTokens"]
            },
            {
              "name": "models/text-embedding-004",
              "displayName": "Text Embedding 004",
              "supportedGenerationMethods": ["embedContent"]
            }
          ]
        }
        """));
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync("google-generative-ai", "google", null, "AIza-test", null, http);

        Assert.True(result.Success, result.Error);
        var model = Assert.Single(result.Models);
        Assert.Equal("gemini-2.5-pro", model.Id);
        Assert.Equal("Gemini 2.5 Pro", model.Name);
        Assert.Equal(1048576, model.Meta!.ContextWindow);
        Assert.Equal(65536, model.Meta.MaxTokens);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models?pageSize=1000", handler.Requests[0].RequestUri!.ToString());
        Assert.True(handler.Requests[0].Headers.TryGetValues("x-goog-api-key", out var key));
        Assert.Equal("AIza-test", key!.Single());
    }

    [Fact]
    public async Task Out_of_range_numeric_metadata_is_ignored_instead_of_failing_fetch()
    {
        var handler = new StubHandler(_ => Json("""
        {
          "data": [
            {
              "id": "huge-meta",
              "context_length": 1e40,
              "pricing": { "prompt": 1e40, "completion": "1e400" }
            }
          ]
        }
        """));
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync("openai-completions", "p", "http://127.0.0.1:9999/v1", "sk-test", null, http);

        Assert.True(result.Success, result.Error);
        var model = Assert.Single(result.Models);
        Assert.Equal("huge-meta", model.Id);
        Assert.Null(model.Meta);
    }

    [Fact]
    public async Task Duplicate_upstream_model_ids_are_deduplicated_and_metadata_merged()
    {
        var handler = new StubHandler(_ => Json("""
        {
          "data": [
            { "id": "a", "name": "A" },
            { "id": "b", "context_length": 4096 },
            { "id": "a", "context_length": 8192, "reasoning": true },
            { "id": "b", "context_length": 1234 }
          ]
        }
        """));
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync("openai-completions", "p", "http://127.0.0.1:9999/v1", "sk-test", null, http);

        Assert.True(result.Success, result.Error);
        Assert.Equal(new[] { "a", "b" }, result.Models.Select(m => m.Id).ToArray());
        Assert.Equal("A", result.Models[0].Name);
        Assert.Equal(8192, result.Models[0].Meta!.ContextWindow);
        Assert.True(result.Models[0].Meta!.Reasoning);
        Assert.Equal(4096, result.Models[1].Meta!.ContextWindow);
    }

    [Fact]
    public async Task Duplicate_ids_across_anthropic_pages_are_deduplicated()
    {
        var handler = new StubHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url.Contains("after_id=claude-a"))
            {
                return Json("""
                {"data":[{"id":"claude-a"},{"id":"claude-b"}],"has_more":false,"last_id":"claude-b"}
                """);
            }
            return Json("""
            {"data":[{"id":"claude-a"}],"has_more":true,"last_id":"claude-a"}
            """);
        });
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync("anthropic-messages", "anthropic", null, "sk-ant", null, http);

        Assert.True(result.Success, result.Error);
        Assert.Equal(new[] { "claude-a", "claude-b" }, result.Models.Select(m => m.Id).ToArray());
    }

    [Fact]
    public async Task Http_error_returns_failure_with_snippet()
    {
        var handler = new StubHandler(_ => Json("""{"error":"invalid api key"}""", HttpStatusCode.Unauthorized));
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync("openai-completions", "p", "http://127.0.0.1:9999/v1", "bad", null, http);

        Assert.False(result.Success);
        Assert.Contains("HTTP 401", result.Error);
        Assert.Contains("invalid api key", result.Error);
    }

    [Fact]
    public async Task Unsupported_api_returns_failure_without_request()
    {
        var handler = new StubHandler(_ => Json("{}"));
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync("bedrock-converse-stream", "amazon-bedrock", null, null, null, http);

        Assert.False(result.Success);
        Assert.Contains("不支持", result.Error);
        Assert.Empty(handler.Requests);
    }

    private sealed class HangingHandler : HttpMessageHandler
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("unreachable");
        }
    }

    [Fact]
    public async Task Canceled_fetch_propagates_operation_canceled()
    {
        var handler = new HangingHandler();
        using var http = new HttpClient(handler);
        using var cts = new CancellationTokenSource();

        var task = UpstreamClient.FetchAsync(
            "openai-completions", "p", "http://127.0.0.1:9999/v1", "sk-test", null, http, cts.Token);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
    }

    [Fact]
    public async Task Custom_env_header_is_resolved_and_command_header_skipped()
    {
        var envName = "PIWIZARD_TEST_HDR_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(envName, "resolved-value");
        try
        {
            var handler = new StubHandler(_ => Json("""{"data":[]}"""));
            using var http = new HttpClient(handler);
            var headers = (JsonObject)JsonNode.Parse($$"""
            {"X-Custom":"literal", "X-Env":"${{envName}}", "X-Cmd":"!echo nope"}
            """)!;

            var result = await UpstreamClient.FetchAsync("openai-completions", "p", "http://127.0.0.1:9999/v1", "", headers, http);

            Assert.True(result.Success, result.Error);
            var req = handler.Requests[0];
            Assert.Equal("literal", req.Headers.GetValues("X-Custom").Single());
            Assert.Equal("resolved-value", req.Headers.GetValues("X-Env").Single());
            Assert.False(req.Headers.Contains("X-Cmd"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(envName, null);
        }
    }
}