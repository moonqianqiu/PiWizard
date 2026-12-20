using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using PiWizard.Core;

namespace PiWizard.Tests;

public class BuiltinProvidersTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly string _json;
        public List<HttpRequestMessage> Requests { get; } = new();

        public StubHandler(string json) => _json = json;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_json, Encoding.UTF8, "application/json"),
            });
        }
    }

    [Theory]
    [InlineData("moonshotai")]
    [InlineData("moonshotai-cn")]
    [InlineData("kimi-coding")]
    [InlineData("xiaomi-token-plan-cn")]
    [InlineData("azure-openai-responses")]
    [InlineData("openai-codex")]
    public void Current_pi_builtin_provider_ids_are_recognized(string providerId)
    {
        Assert.True(BuiltinProviders.IsBuiltin(providerId));
        Assert.Equal("", ProviderDefaults.AutoApiFor(providerId));
    }

    [Fact]
    public void Builtin_provider_env_hints_cover_new_ids()
    {
        Assert.Equal("$MOONSHOT_API_KEY", BuiltinProviders.SuggestEnvReference("moonshotai"));
        Assert.Equal("$KIMI_API_KEY", BuiltinProviders.SuggestEnvReference("kimi-coding"));
        Assert.Null(BuiltinProviders.SuggestEnvReference("openai-codex"));
    }

    [Fact]
    public void New_builtin_provider_ids_do_not_require_custom_baseUrl_or_api()
    {
        var root = (JsonObject)JsonNode.Parse("""
        {
          "providers": {
            "moonshotai": { "apiKey": "$MOONSHOT_API_KEY" },
            "kimi-coding": { "apiKey": "$KIMI_API_KEY" },
            "openai-codex": {}
          }
        }
        """)!;

        var issues = ModelsValidator.Validate(root);
        Assert.DoesNotContain(issues, i => i.IsError);
    }

    [Fact]
    public async Task Builtin_openai_without_explicit_api_uses_pi_defaults()
    {
        var handler = new StubHandler("""{"data":[{"id":"gpt-x"}]}""");
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync(null, "openai", null, "sk-test", null, http);

        Assert.True(result.Success, result.Error);
        Assert.Equal("https://api.openai.com/v1/models", handler.Requests[0].RequestUri!.ToString());
        Assert.Equal("Bearer", handler.Requests[0].Headers.Authorization!.Scheme);
    }

    [Fact]
    public async Task Builtin_google_without_explicit_api_uses_gemini_defaults()
    {
        var handler = new StubHandler("""{"models":[]}""");
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync(null, "google", null, "AIza-test", null, http);

        Assert.True(result.Success, result.Error);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models?pageSize=1000", handler.Requests[0].RequestUri!.ToString());
        Assert.True(handler.Requests[0].Headers.TryGetValues("x-goog-api-key", out var keys));
        Assert.Equal("AIza-test", keys!.Single());
    }

    [Fact]
    public async Task Builtin_groq_with_explicit_api_uses_builtin_base_url()
    {
        var handler = new StubHandler("""{"data":[]}""");
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync("openai-completions", "groq", null, "sk-test", null, http);

        Assert.True(result.Success, result.Error);
        Assert.Equal("https://api.groq.com/openai/v1/models", handler.Requests[0].RequestUri!.ToString());
    }

    [Fact]
    public async Task Custom_provider_without_api_still_reports_missing_api()
    {
        var handler = new StubHandler("""{"data":[]}""");
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync(null, "my-proxy", "http://127.0.0.1:9999/v1", "sk-test", null, http);

        Assert.False(result.Success);
        Assert.Contains("未设置 api", result.Error);
        Assert.Empty(handler.Requests);
    }
}