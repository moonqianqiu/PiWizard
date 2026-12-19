using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using PiWizard.Core;

namespace PiWizard.Tests;

public class ReasoningLevelMapperTests
{
    private static void AssertMap(IReadOnlyDictionary<string, string?>? map, params (string Key, string? Value)[] expected)
    {
        Assert.NotNull(map);
        var actual = map!.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => (kv.Key, kv.Value)).ToArray();
        Assert.Equal(expected.OrderBy(e => e.Key, StringComparer.Ordinal).ToArray(), actual);
    }

    [Fact]
    public void Effort_options_map_same_name_levels_and_expose_xhigh_max()
    {
        var node = JsonNode.Parse("""
        [{"type":"toggle"},{"type":"effort","values":["low","medium","high","xhigh","max"]}]
        """);

        var map = ReasoningLevelMapper.FromReasoningOptions(node);

        AssertMap(map, ("minimal", null), ("xhigh", "xhigh"), ("max", "max"));
        Assert.Equal("off / low / medium / high / xhigh / max", ReasoningLevelMapper.Describe(map));
    }

    [Fact]
    public void None_effort_maps_to_off_with_provider_value()
    {
        var node = JsonNode.Parse("""
        [{"type":"effort","values":["none","low","medium","high","xhigh"]}]
        """);

        var map = ReasoningLevelMapper.FromReasoningOptions(node);

        AssertMap(map, ("off", "none"), ("minimal", null), ("xhigh", "xhigh"));
        Assert.Equal("off→none / low / medium / high / xhigh", ReasoningLevelMapper.Describe(map));
    }

    [Fact]
    public void Missing_core_levels_are_hidden_and_missing_extended_levels_stay_default_hidden()
    {
        var node = JsonNode.Parse("""
        [{"type":"effort","values":["low","max"]}]
        """);

        var map = ReasoningLevelMapper.FromReasoningOptions(node);

        AssertMap(map, ("minimal", null), ("medium", null), ("high", null), ("max", "max"));
        Assert.Equal("off / low / max", ReasoningLevelMapper.Describe(map));
    }

    [Fact]
    public void Toggle_only_or_budget_tokens_do_not_generate_thinking_level_map()
    {
        Assert.Null(ReasoningLevelMapper.FromReasoningOptions(JsonNode.Parse("""[{"type":"toggle"}]""")));
        Assert.Null(ReasoningLevelMapper.FromReasoningOptions(JsonNode.Parse("""[{"type":"budget_tokens"},{"type":"toggle"}]""")));
    }

    [Fact]
    public void Full_default_core_level_list_is_explicit_but_needs_no_overrides()
    {
        var map = ReasoningLevelMapper.FromReasoningOptions(JsonNode.Parse("""
        [{"type":"effort","values":["minimal","low","medium","high"]}]
        """));

        Assert.NotNull(map);
        Assert.Empty(map!);
        Assert.Equal("off / minimal / low / medium / high", ReasoningLevelMapper.Describe(map));
    }

    [Fact]
    public void Direct_thinking_level_map_round_trips_and_preserves_null()
    {
        var node = JsonNode.Parse("""{"xhigh":"xhigh","max":"max","off":null,"low":"low"}""");

        var map = ReasoningLevelMapper.FromThinkingLevelMapNode(node);
        AssertMap(map, ("xhigh", "xhigh"), ("max", "max"), ("off", null), ("low", "low"));
        Assert.Equal("minimal / low / medium / high / xhigh / max", ReasoningLevelMapper.Describe(map));

        var json = ReasoningLevelMapper.ToJsonObject(map!);
        Assert.Null(json["off"]);
        Assert.Equal("xhigh", (string?)json["xhigh"]);
        Assert.Equal("max", (string?)json["max"]);
        Assert.Equal("low", (string?)json["low"]);
        Assert.False(json.ContainsKey("high"));
    }

    [Fact]
    public void Models_dev_catalog_parses_reasoning_options_into_thinking_level_map()
    {
        const string json = """
        {
          "anthropic": {
            "name": "Anthropic",
            "models": {
              "claude-fable-5": {
                "name": "Claude Fable 5",
                "reasoning": true,
                "reasoning_options": [{"type":"effort","values":["low","medium","high","xhigh","max"]}],
                "limit": { "context": 200000, "output": 8192 },
                "modalities": { "input": ["text", "image"] }
              }
            }
          }
        }
        """;

        var catalog = ModelsDevLoader.Parse(json);
        var meta = Assert.Single(catalog.Entries).Meta;

        Assert.True(meta.Reasoning);
        AssertMap(meta.ThinkingLevelMap, ("minimal", null), ("xhigh", "xhigh"), ("max", "max"));
    }

    [Fact]
    public void Models_dev_catalog_toggle_only_generates_off_high_map()
    {
        const string json = """
        {
          "p": {
            "name": "P",
            "models": {
              "m": {
                "name": "M",
                "reasoning": true,
                "reasoning_options": [{"type":"toggle"}]
              }
            }
          }
        }
        """;

        var meta = Assert.Single(ModelsDevLoader.Parse(json).Entries).Meta;

        Assert.True(meta.Reasoning);
        Assert.True(meta.ReasoningToggleOnly);
        Assert.True(meta.IsToggleOnlyReasoning);
        AssertMap(meta.ThinkingLevelMap, ("minimal", null), ("low", null), ("medium", null));
        Assert.Equal("off / high", ReasoningLevelMapper.Describe(meta.ThinkingLevelMap));
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly string _json;
        public StubHandler(string json) => _json = json;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_json, Encoding.UTF8, "application/json"),
            });
    }

    [Fact]
    public async Task Upstream_response_reasoning_options_become_thinking_level_map()
    {
        var handler = new StubHandler("""
        {
          "data": [
            {
              "id": "deepseek-flash",
              "name": "DeepSeek Flash",
              "context_length": 128000,
              "reasoning": true,
              "reasoning_options": [
                {"type":"toggle"},
                {"type":"effort","values":["low","high","max"]}
              ]
            },
            {
              "id": "plain"
            }
          ]
        }
        """);
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync("openai-completions", "p", "http://127.0.0.1:9999/v1", "sk-test", null, http);

        Assert.True(result.Success, result.Error);
        var first = result.Models[0];
        Assert.Equal("DeepSeek Flash", first.EffectiveMeta!.Name);
        Assert.True(first.Meta!.Reasoning);
        AssertMap(first.Meta.ThinkingLevelMap, ("minimal", null), ("medium", null), ("max", "max"));
        Assert.Null(result.Models[1].Meta);
        Assert.Null(result.Models[1].EffectiveMeta);
    }

    [Fact]
    public async Task Upstream_without_reasoning_fields_keeps_thinking_map_null()
    {
        var handler = new StubHandler("""
        {"data":[{"id":"m","context_length":8192,"supported_parameters":["reasoning_effort"]}]}
        """);
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync("openai-completions", "p", "http://127.0.0.1:9999/v1", "sk-test", null, http);

        var meta = Assert.Single(result.Models).Meta;
        Assert.NotNull(meta);
        Assert.True(meta!.Reasoning);
        Assert.Null(meta.ThinkingLevelMap);
        Assert.False(meta.ReasoningToggleOnly);
        Assert.False(meta.IsToggleOnlyReasoning);
    }

    [Fact]
    public async Task Upstream_explicit_default_standard_levels_are_not_reported_as_missing()
    {
        var handler = new StubHandler("""
        {
          "data": [
            {
              "id": "standard-levels",
              "context_length": 128000,
              "max_output_tokens": 8192,
              "reasoning": true,
              "reasoning_levels": ["minimal", "low", "medium", "high"],
              "input_modalities": ["text"],
              "pricing": {"prompt": "0.000001", "completion": "0.000002"}
            }
          ]
        }
        """);
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync("openai-completions", "p", "http://127.0.0.1:9999/v1", "sk-test", null, http);

        Assert.True(result.Success, result.Error);
        var model = Assert.Single(result.Models);
        var meta = model.Meta!;
        Assert.True(meta.Reasoning);
        Assert.NotNull(meta.ThinkingLevelMap);
        Assert.Empty(meta.ThinkingLevelMap!);
        Assert.Equal("off / minimal / low / medium / high", ReasoningLevelMapper.Describe(meta.ThinkingLevelMap));
        var assessment = MetaCompleteness.Evaluate(model);
        Assert.True(assessment.HasThinkingLevels);
        Assert.False(assessment.ReasoningWithoutLevels);
        Assert.Contains("含推理档位", assessment.StatusText);
        Assert.DoesNotContain("推理档位未提供", assessment.StatusText);
    }

    [Fact]
    public async Task Upstream_nested_toggle_only_shapes_generate_off_high_map()
    {
        var handler = new StubHandler("""
        {
          "data": [
            {"id":"capability","reasoning":true,"capability":{"reasoning_options":[{"type":"toggle"}]}},
            {"id":"cap-options","reasoning":true,"capabilities":{"options":[{"type":"toggle"}]}},
            {"id":"cap-empty","reasoning":true,"capabilities":{"reasoning_levels":[]}},
            {"id":"reasoning-empty","reasoning":{"supported":true,"levels":[]}},
            {"id":"effort-wins","reasoning":true,"supported_parameters":["reasoning","reasoning_effort"],"capability":{"reasoning_options":[{"type":"toggle"}]}}
          ]
        }
        """);
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync("openai-completions", "p", "http://127.0.0.1:9999/v1", "sk-test", null, http);

        Assert.True(result.Success, result.Error);
        foreach (var id in new[] { "capability", "cap-options", "cap-empty", "reasoning-empty" })
        {
            var meta = result.Models.Single(m => m.Id == id).Meta!;
            Assert.True(meta.IsToggleOnlyReasoning, id);
            AssertMap(meta.ThinkingLevelMap, ("minimal", null), ("low", null), ("medium", null));
        }

        var effort = result.Models.Single(m => m.Id == "effort-wins").Meta!;
        Assert.True(effort.Reasoning);
        Assert.False(effort.ReasoningToggleOnly);
        Assert.Null(effort.ThinkingLevelMap);
    }

    [Fact]
    public async Task Upstream_reasoning_true_with_explicit_empty_levels_creates_toggle_only_map()
    {
        var handler = new StubHandler("""
        {
          "data": [
            {
              "id": "bailu",
              "reasoning": true,
              "reasoning_levels": [],
              "supported_reasoning_levels": [],
              "supported_parameters": ["tools", "tool_choice", "reasoning"]
            },
            {
              "id": "sage",
              "reasoning": false,
              "reasoning_levels": [],
              "supported_reasoning_levels": [],
              "supported_parameters": ["tools", "tool_choice"]
            },
            {
              "id": "effort-unknown",
              "reasoning": true,
              "reasoning_levels": [],
              "supported_parameters": ["reasoning", "reasoning_effort"]
            },
            {
              "id": "levels",
              "reasoning": true,
              "reasoning_levels": ["low", "high"],
              "supported_parameters": ["reasoning"]
            }
          ]
        }
        """);
        using var http = new HttpClient(handler);

        var result = await UpstreamClient.FetchAsync("openai-completions", "p", "http://127.0.0.1:9999/v1", "sk-test", null, http);

        Assert.True(result.Success, result.Error);
        var bailu = result.Models.Single(m => m.Id == "bailu").Meta!;
        Assert.True(bailu.IsToggleOnlyReasoning);
        AssertMap(bailu.ThinkingLevelMap, ("minimal", null), ("low", null), ("medium", null));
        Assert.Equal("off / high", ReasoningLevelMapper.Describe(bailu.ThinkingLevelMap));

        var sage = result.Models.Single(m => m.Id == "sage").Meta!;
        Assert.False(sage.Reasoning);
        Assert.False(sage.ReasoningToggleOnly);
        Assert.Null(sage.ThinkingLevelMap);

        var effortUnknown = result.Models.Single(m => m.Id == "effort-unknown").Meta!;
        Assert.True(effortUnknown.Reasoning);
        Assert.False(effortUnknown.ReasoningToggleOnly);
        Assert.Null(effortUnknown.ThinkingLevelMap);

        var levels = result.Models.Single(m => m.Id == "levels").Meta!;
        Assert.False(levels.ReasoningToggleOnly);
        AssertMap(levels.ThinkingLevelMap, ("minimal", null), ("medium", null));
        Assert.Equal("off / low / high", ReasoningLevelMapper.Describe(levels.ThinkingLevelMap));
    }
}