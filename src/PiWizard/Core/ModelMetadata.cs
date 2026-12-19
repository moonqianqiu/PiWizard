using System.Text.Json.Nodes;

namespace PiWizard.Core;

/// <summary>从上游 API 或 models.dev 拿到的模型元数据（null = 该来源没提供这一项）。</summary>
public sealed record ModelMetadata
{
    public long? ContextWindow { get; init; }
    public long? MaxTokens { get; init; }
    public bool? Reasoning { get; init; }
    public string[]? Input { get; init; }
    public decimal? CostInput { get; init; }
    public decimal? CostOutput { get; init; }
    public decimal? CostCacheRead { get; init; }
    public decimal? CostCacheWrite { get; init; }

    public bool HasCost => CostInput is not null || CostOutput is not null || CostCacheRead is not null || CostCacheWrite is not null;

    public bool HasAny => ContextWindow is not null || MaxTokens is not null || Reasoning is not null || Input is not null || HasCost;

    /// <summary>this 的字段优先，other 补空缺。</summary>
    public ModelMetadata MergeOver(ModelMetadata? other) => other is null ? this : new ModelMetadata
    {
        ContextWindow = ContextWindow ?? other.ContextWindow,
        MaxTokens = MaxTokens ?? other.MaxTokens,
        Reasoning = Reasoning ?? other.Reasoning,
        Input = Input ?? other.Input,
        CostInput = CostInput ?? other.CostInput,
        CostOutput = CostOutput ?? other.CostOutput,
        CostCacheRead = CostCacheRead ?? other.CostCacheRead,
        CostCacheWrite = CostCacheWrite ?? other.CostCacheWrite,
    };

    internal static string[]? ParseInputModalities(JsonNode? node)
    {
        if (node is not JsonArray arr) return null;
        var vals = arr.OfType<JsonValue>()
            .Select(v => v.TryGetValue<string>(out var s) ? s : null)
            .Where(s => s is "text" or "image")
            .Select(s => s!)
            .Distinct()
            .ToArray();
        return vals.Length > 0 ? vals : null;
    }
}

public sealed record FieldPlan(string Field, string Current, string NewValue, string Action);

/// <summary>把元数据填进一个模型的 JsonObject：默认只补空白字段，"强制覆盖"时才动已有值。</summary>
public static class ModelMetaApplier
{
    private static readonly string[] CostKeys = { "input", "output", "cacheRead", "cacheWrite" };

    public static List<FieldPlan> Plan(JsonObject model, ModelMetadata meta, bool forceOverwrite)
    {
        var plans = new List<FieldPlan>();

        plans.Add(LongPlan(model, "contextWindow", meta.ContextWindow, forceOverwrite));
        plans.Add(LongPlan(model, "maxTokens", meta.MaxTokens, forceOverwrite));

        // reasoning
        {
            var cur = J.Bool(model, "reasoning");
            var cand = meta.Reasoning;
            plans.Add(new FieldPlan("reasoning", cur?.ToString() ?? "—", cand?.ToString() ?? "—", Decide(cur is not null, cand is not null, forceOverwrite)));
        }

        // input
        {
            var cur = CurrentInput(model);
            var cand = meta.Input is { Length: > 0 } ? string.Join("+", meta.Input) : null;
            plans.Add(new FieldPlan("input", cur ?? "—", cand ?? "—", Decide(cur is not null, cand is not null, forceOverwrite)));
        }

        // cost（四项作为一个整体）
        {
            var cost = J.Object(model, "cost");
            var cand = FormatCandidateCost(meta);
            plans.Add(new FieldPlan("cost", FormatCurrentCost(cost), cand ?? "—", Decide(cost is not null, meta.HasCost, forceOverwrite)));
        }

        return plans;
    }

    public static void Apply(JsonObject model, ModelMetadata meta, bool forceOverwrite)
    {
        if (meta.ContextWindow is not null && (forceOverwrite || J.Long(model, "contextWindow") is null))
            model["contextWindow"] = meta.ContextWindow.Value;

        if (meta.MaxTokens is not null && (forceOverwrite || J.Long(model, "maxTokens") is null))
            model["maxTokens"] = meta.MaxTokens.Value;

        if (meta.Reasoning is not null && (forceOverwrite || J.Bool(model, "reasoning") is null))
            model["reasoning"] = meta.Reasoning.Value;

        if (meta.Input is { Length: > 0 } && (forceOverwrite || CurrentInput(model) is null))
        {
            var arr = new JsonArray();
            foreach (var s in meta.Input) arr.Add(s);
            model["input"] = arr;
        }

        if (meta.HasCost)
        {
            var exists = model["cost"] is JsonObject;
            if (!exists || forceOverwrite)
            {
                if (model["cost"] is not JsonObject cost)
                {
                    cost = new JsonObject();
                    model["cost"] = cost;
                }
                SetCost(cost, "input", meta.CostInput, exists);
                SetCost(cost, "output", meta.CostOutput, exists);
                SetCost(cost, "cacheRead", meta.CostCacheRead, exists);
                SetCost(cost, "cacheWrite", meta.CostCacheWrite, exists);
            }
        }
    }

    /// <summary>读取当前 input 数组中的有效模态；不存在、为空数组或没有有效项时返回 null（与 Plan 的"空白字段"判定保持一致）。</summary>
    private static string? CurrentInput(JsonObject model)
    {
        if (J.Array(model, "input") is not JsonArray arr) return null;
        var parts = arr.OfType<JsonValue>()
            .Select(v => v.TryGetValue<string>(out var s) ? s : null)
            .Where(s => !string.IsNullOrEmpty(s))
            .ToList();
        return parts.Count == 0 ? null : string.Join("+", parts);
    }

    private static void SetCost(JsonObject cost, string key, decimal? value, bool existed)
    {
        if (value is not null) cost[key] = value.Value;
        else if (!existed || !cost.ContainsKey(key)) cost[key] = 0m;
    }

    private static FieldPlan LongPlan(JsonObject model, string field, long? cand, bool force)
    {
        var cur = J.Long(model, field);
        return new FieldPlan(field, cur?.ToString() ?? "—", cand?.ToString() ?? "—", Decide(cur is not null, cand is not null, force));
    }

    private static string Decide(bool hasCurrent, bool hasCandidate, bool force)
    {
        if (!hasCandidate) return "保持";
        if (!hasCurrent) return "填充";
        return force ? "覆盖" : "跳过（已有值）";
    }

    private static string FormatCurrentCost(JsonObject? cost)
    {
        if (cost is null) return "—";
        return $"{J.Decimal(cost, "input") ?? 0m}/{J.Decimal(cost, "output") ?? 0m}/{J.Decimal(cost, "cacheRead") ?? 0m}/{J.Decimal(cost, "cacheWrite") ?? 0m}";
    }

    private static string? FormatCandidateCost(ModelMetadata meta)
    {
        if (!meta.HasCost) return null;
        return $"{meta.CostInput ?? 0m}/{meta.CostOutput ?? 0m}/{meta.CostCacheRead ?? 0m}/{meta.CostCacheWrite ?? 0m}";
    }
}