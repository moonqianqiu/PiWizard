using System.Text.Json.Nodes;
using PiWizard.Core;

namespace PiWizard.Tests;

public class FieldSelectionTests
{
    [Fact]
    public void BuildFieldPlan_lists_only_provided_fields_with_readable_values()
    {
        var model = (JsonObject)JsonNode.Parse("""
        {
          "id": "m",
          "name": "Old Name",
          "contextWindow": 100,
          "thinkingLevelMap": { "off": null, "high": "high", "max": "max" }
        }
        """)!;
        var meta = new ModelMetadata
        {
            Name = "New Name",
            ContextWindow = 200,
            MaxTokens = 4096,
            Reasoning = true,
            ThinkingLevelMap = new Dictionary<string, string?>
            {
                ["off"] = "none",
                ["minimal"] = null,
                ["xhigh"] = "xhigh",
            },
            Input = new[] { "text", "image" },
            CostInput = 0.15m,
            CostOutput = 0.6m,
            CostCacheRead = 0.003m,
            CostCacheWrite = 0m,
        };

        var plans = ModelMetaApplier.BuildFieldPlan(model, meta);

        Assert.Equal(
            new[]
            {
                ModelMetaApplier.KeyName,
                ModelMetaApplier.KeyContextWindow,
                ModelMetaApplier.KeyMaxTokens,
                ModelMetaApplier.KeyReasoning,
                ModelMetaApplier.KeyThinkingLevelMap,
                ModelMetaApplier.KeyInput,
                ModelMetaApplier.KeyCost,
            },
            plans.Select(p => p.Key).ToArray());

        var mapPlan = plans.Single(p => p.Key == ModelMetaApplier.KeyThinkingLevelMap);
        Assert.True(mapPlan.HasCurrent);
        Assert.Equal("minimal / low / medium / high / max", mapPlan.Current);
        Assert.Equal("off→none / low / medium / high / xhigh", mapPlan.NewValue);

        var maxPlan = plans.Single(p => p.Key == ModelMetaApplier.KeyMaxTokens);
        Assert.False(maxPlan.HasCurrent);
        Assert.Equal("—", maxPlan.Current);
        Assert.Equal("4,096", maxPlan.NewValue);

        var inputPlan = plans.Single(p => p.Key == ModelMetaApplier.KeyInput);
        Assert.Equal("文本 + 图片", inputPlan.NewValue);
    }

    [Fact]
    public void BuildFieldPlan_omits_fields_the_source_does_not_provide()
    {
        var model = (JsonObject)JsonNode.Parse("""{"id":"m","thinkingLevelMap":{"high":"high","max":"max"}}""")!;
        var meta = new ModelMetadata { ContextWindow = 1000, Reasoning = true };

        var plans = ModelMetaApplier.BuildFieldPlan(model, meta);

        Assert.Equal(new[] { ModelMetaApplier.KeyContextWindow, ModelMetaApplier.KeyReasoning }, plans.Select(p => p.Key).ToArray());
    }

    [Fact]
    public void ApplyFields_only_touches_selected_keys_and_keeps_existing_thinking_map()
    {
        var model = (JsonObject)JsonNode.Parse("""
        {"id":"m","contextWindow":100,"reasoning":false,"thinkingLevelMap":{"off":null,"high":"high","max":"max"},"input":["text"]}
        """)!;
        var meta = new ModelMetadata
        {
            Name = "New Name",
            ContextWindow = 200,
            Reasoning = true,
            Input = new[] { "text", "image" },
        };

        var applied = ModelMetaApplier.ApplyFields(model, meta, new[] { ModelMetaApplier.KeyContextWindow });

        Assert.Equal(1, applied);
        Assert.Equal(200L, J.Long(model, "contextWindow"));
        Assert.False(J.Bool(model, "reasoning"));
        Assert.Null(J.Str(model, "name"));
        Assert.Equal(new[] { "text" }, ((JsonArray)model["input"]!).Select(n => (string)n!).ToArray());
        var map = (JsonObject)model["thinkingLevelMap"]!;
        Assert.Null(map["off"]);
        Assert.Equal("high", (string?)map["high"]);
        Assert.Equal("max", (string?)map["max"]);
        Assert.False(map.ContainsKey("xhigh"));
    }

    [Fact]
    public void ApplyFields_with_no_thinking_map_candidate_never_deletes_or_alters_existing_map()
    {
        var model = (JsonObject)JsonNode.Parse("""
        {"id":"m","contextWindow":100,"thinkingLevelMap":{"off":null,"high":"high","max":"max"}}
        """)!;
        var meta = new ModelMetadata { ContextWindow = 200, Reasoning = true };

        ModelMetaApplier.ApplyFields(model, meta, new[]
        {
            ModelMetaApplier.KeyContextWindow,
            ModelMetaApplier.KeyReasoning,
        });

        Assert.Equal(200L, J.Long(model, "contextWindow"));
        Assert.True(J.Bool(model, "reasoning"));
        var map = (JsonObject)model["thinkingLevelMap"]!;
        Assert.Null(map["off"]);
        Assert.Equal("high", (string?)map["high"]);
        Assert.Equal("max", (string?)map["max"]);
        Assert.Equal(3, map.Count);
    }

    [Fact]
    public void ApplyFields_selected_thinking_map_replaces_existing_map()
    {
        var model = (JsonObject)JsonNode.Parse("""
        {"id":"m","thinkingLevelMap":{"off":null,"high":"high","max":"max"}}
        """)!;
        var meta = new ModelMetadata
        {
            ThinkingLevelMap = new Dictionary<string, string?>
            {
                ["off"] = "none",
                ["minimal"] = null,
                ["xhigh"] = "xhigh",
            },
        };

        var applied = ModelMetaApplier.ApplyFields(model, meta, new[] { ModelMetaApplier.KeyThinkingLevelMap });

        Assert.Equal(1, applied);
        var map = (JsonObject)model["thinkingLevelMap"]!;
        Assert.Equal("none", (string?)map["off"]);
        Assert.Null(map["minimal"]);
        Assert.Equal("xhigh", (string?)map["xhigh"]);
        Assert.False(map.ContainsKey("high"));
        Assert.False(map.ContainsKey("max"));
    }

    [Fact]
    public void Toggle_only_meta_plans_toggle_label_and_applies_off_high_map()
    {
        var model = (JsonObject)JsonNode.Parse("""{"id":"m"}""")!;
        var meta = new ModelMetadata
        {
            Reasoning = true,
            ReasoningToggleOnly = true,
            ThinkingLevelMap = ReasoningLevelMapper.CreateToggleOnlyMap(),
        };

        var plans = ModelMetaApplier.BuildFieldPlan(model, meta);
        var reasoningPlan = plans.Single(p => p.Key == ModelMetaApplier.KeyReasoning);
        var mapPlan = plans.Single(p => p.Key == ModelMetaApplier.KeyThinkingLevelMap);
        Assert.Equal("是", reasoningPlan.NewValue);
        Assert.Equal("仅开关（off / high）", mapPlan.NewValue);
        Assert.False(mapPlan.HasCurrent);

        ModelMetaApplier.ApplyFields(model, meta, new[] { ModelMetaApplier.KeyReasoning, ModelMetaApplier.KeyThinkingLevelMap });
        Assert.True(J.Bool(model, "reasoning"));
        var map = (JsonObject)model["thinkingLevelMap"]!;
        Assert.Equal(3, map.Count);
        Assert.Null(map["minimal"]);
        Assert.Null(map["low"]);
        Assert.Null(map["medium"]);
        Assert.False(map.ContainsKey("off"));
        Assert.False(map.ContainsKey("high"));
        Assert.False(map.ContainsKey("xhigh"));
        Assert.False(map.ContainsKey("max"));
        Assert.Equal("off / high", ReasoningLevelMapper.Describe(model["thinkingLevelMap"] as JsonObject));
    }

    [Fact]
    public void Apply_does_not_overwrite_existing_map_without_force_but_fills_missing_map()
    {
        var existing = (JsonObject)JsonNode.Parse("""
        {"id":"m","thinkingLevelMap":{"off":null,"high":"high","max":"max"}}
        """)!;
        var empty = (JsonObject)JsonNode.Parse("""{"id":"m"}""")!;
        var meta = new ModelMetadata
        {
            ThinkingLevelMap = new Dictionary<string, string?>
            {
                ["off"] = "none",
                ["xhigh"] = "xhigh",
            },
        };

        ModelMetaApplier.Apply(existing, meta, forceOverwrite: false);
        Assert.Null(((JsonObject)existing["thinkingLevelMap"]!)["off"]);
        Assert.False(((JsonObject)existing["thinkingLevelMap"]!).ContainsKey("xhigh"));

        ModelMetaApplier.Apply(empty, meta, forceOverwrite: false);
        Assert.Equal("none", (string?)((JsonObject)empty["thinkingLevelMap"]!)["off"]);
        Assert.Equal("xhigh", (string?)((JsonObject)empty["thinkingLevelMap"]!)["xhigh"]);
    }
}