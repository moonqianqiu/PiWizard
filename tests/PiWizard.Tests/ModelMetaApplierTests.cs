using System.Text.Json.Nodes;
using PiWizard.Core;

namespace PiWizard.Tests;

public class ModelMetaApplierTests
{
    [Fact]
    public void Apply_only_fills_blank_fields_by_default()
    {
        var model = (JsonObject)JsonNode.Parse("""{"id":"m1","contextWindow":100,"x-keep":1}""")!;
        var meta = new ModelMetadata
        {
            ContextWindow = 200,
            MaxTokens = 4096,
            Reasoning = true,
            Input = new[] { "text", "image" },
            CostInput = 0.5m,
            CostOutput = 1m,
            CostCacheRead = 0.05m,
        };

        ModelMetaApplier.Apply(model, meta, forceOverwrite: false);

        Assert.Equal(100L, J.Long(model, "contextWindow")); // 已有值不动
        Assert.Equal(4096L, J.Long(model, "maxTokens"));
        Assert.True(J.Bool(model, "reasoning"));
        Assert.Equal(new[] { "text", "image" }, ((JsonArray)model["input"]!).Select(n => (string)n!).ToArray());
        Assert.Equal(1, model["x-keep"]!.GetValue<int>());

        var cost = (JsonObject)model["cost"]!;
        Assert.Equal(0.5m, J.Decimal(cost, "input"));
        Assert.Equal(1m, J.Decimal(cost, "output"));
        Assert.Equal(0.05m, J.Decimal(cost, "cacheRead"));
        Assert.Equal(0m, J.Decimal(cost, "cacheWrite")); // schema 四项必填，缺失补 0
    }

    [Fact]
    public void Force_overwrite_replaces_existing_values()
    {
        var model = (JsonObject)JsonNode.Parse("""{"id":"m1","contextWindow":100,"reasoning":false,"input":["text"]}""")!;
        var meta = new ModelMetadata { ContextWindow = 999, Reasoning = true, Input = new[] { "text", "image" } };

        ModelMetaApplier.Apply(model, meta, forceOverwrite: true);

        Assert.Equal(999L, J.Long(model, "contextWindow"));
        Assert.True(J.Bool(model, "reasoning"));
        Assert.Equal(new[] { "text", "image" }, ((JsonArray)model["input"]!).Select(n => (string)n!).ToArray());
    }

    [Fact]
    public void Force_overwrite_keeps_unknown_cost_fields_like_tiers()
    {
        var model = (JsonObject)JsonNode.Parse("""
        {"id":"m1","cost":{"input":1,"output":2,"cacheRead":0,"cacheWrite":0,"tiers":[{"inputTokensAbove":100,"input":0.5,"output":1,"cacheRead":0,"cacheWrite":0}]}}
        """)!;
        var meta = new ModelMetadata { CostInput = 9m, CostOutput = 10m, CostCacheRead = 0m, CostCacheWrite = 0m };

        ModelMetaApplier.Apply(model, meta, forceOverwrite: true);

        var cost = (JsonObject)model["cost"]!;
        Assert.Equal(9m, J.Decimal(cost, "input"));
        Assert.NotNull(cost["tiers"]);
    }

    [Fact]
    public void Plan_reports_fill_skip_and_keep()
    {
        var model = (JsonObject)JsonNode.Parse("""{"id":"m1","contextWindow":100}""")!;
        var meta = new ModelMetadata { ContextWindow = 200, MaxTokens = 4096 };

        var plan = ModelMetaApplier.Plan(model, meta, forceOverwrite: false);

        Assert.Equal("跳过（已有值）", plan.Single(p => p.Field == "contextWindow").Action);
        Assert.Equal("填充", plan.Single(p => p.Field == "maxTokens").Action);
        Assert.Equal("保持", plan.Single(p => p.Field == "reasoning").Action);

        var forced = ModelMetaApplier.Plan(model, meta, forceOverwrite: true);
        Assert.Equal("覆盖", forced.Single(p => p.Field == "contextWindow").Action);
    }

    [Fact]
    public void Apply_fills_null_reasoning_and_empty_or_null_input_consistently_with_plan()
    {
        var nullReasoning = (JsonObject)JsonNode.Parse("""{"id":"m1","reasoning":null,"input":[]}""")!;
        var meta = new ModelMetadata { Reasoning = true, Input = new[] { "text", "image" } };

        var plan = ModelMetaApplier.Plan(nullReasoning, meta, forceOverwrite: false);
        Assert.Equal("填充", plan.Single(p => p.Field == "reasoning").Action);
        Assert.Equal("填充", plan.Single(p => p.Field == "input").Action);

        ModelMetaApplier.Apply(nullReasoning, meta, forceOverwrite: false);

        Assert.True(J.Bool(nullReasoning, "reasoning"));
        Assert.Equal(new[] { "text", "image" }, ((JsonArray)nullReasoning["input"]!).Select(n => (string)n!).ToArray());

        var nullInput = (JsonObject)JsonNode.Parse("""{"id":"m2","input":null}""")!;
        ModelMetaApplier.Apply(nullInput, meta, forceOverwrite: false);
        Assert.Equal(new[] { "text", "image" }, ((JsonArray)nullInput["input"]!).Select(n => (string)n!).ToArray());
    }

    [Fact]
    public void Apply_does_not_overwrite_existing_non_null_reasoning_or_input_without_force()
    {
        var model = (JsonObject)JsonNode.Parse("""{"id":"m1","reasoning":false,"input":["text"]}""")!;
        var meta = new ModelMetadata { Reasoning = true, Input = new[] { "text", "image" } };

        ModelMetaApplier.Apply(model, meta, forceOverwrite: false);

        Assert.False(J.Bool(model, "reasoning"));
        Assert.Equal(new[] { "text" }, ((JsonArray)model["input"]!).Select(n => (string)n!).ToArray());
    }

    [Fact]
    public void MergeOver_prefers_this_then_other()
    {
        var upstream = new ModelMetadata { ContextWindow = 1000, Reasoning = true };
        var catalog = new ModelMetadata { ContextWindow = 2000, MaxTokens = 500, CostInput = 1m };

        var merged = upstream.MergeOver(catalog);

        Assert.Equal(1000, merged.ContextWindow);
        Assert.Equal(500, merged.MaxTokens);
        Assert.True(merged.Reasoning);
        Assert.Equal(1m, merged.CostInput);
    }
}