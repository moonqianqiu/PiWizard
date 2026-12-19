using System.Globalization;
using System.Text.Json.Nodes;

namespace PiWizard.Core;

/// <summary>从上游 API 或 models.dev 拿到的模型元数据（null = 该来源没提供这一项）。</summary>
public sealed record ModelMetadata
{
    public string? Name { get; init; }
    public long? ContextWindow { get; init; }
    public long? MaxTokens { get; init; }
    public bool? Reasoning { get; init; }
    /// <summary>null = 来源未提供；空字典 = 显式提供且等于 pi 默认核心档位（无需写覆盖）。</summary>
    public IReadOnlyDictionary<string, string?>? ThinkingLevelMap { get; init; }
    /// <summary>上游明确只支持推理开关（无档位）时为 true；ThinkingLevelMap 会同时填入只保留 off / high 的映射。</summary>
    public bool ReasoningToggleOnly { get; init; }
    public string[]? Input { get; init; }
    public decimal? CostInput { get; init; }
    public decimal? CostOutput { get; init; }
    public decimal? CostCacheRead { get; init; }
    public decimal? CostCacheWrite { get; init; }

    public bool HasCost => CostInput is not null || CostOutput is not null || CostCacheRead is not null || CostCacheWrite is not null;

    public bool HasAny =>
        !string.IsNullOrWhiteSpace(Name) ||
        ContextWindow is not null ||
        MaxTokens is not null ||
        Reasoning is not null ||
        ThinkingLevelMap is not null ||
        Input is not null ||
        HasCost;

    public bool IsToggleOnlyReasoning => Reasoning == true && ReasoningToggleOnly && ThinkingLevelMap is { Count: > 0 };

    /// <summary>this 的字段优先，other 补空缺。</summary>
    public ModelMetadata MergeOver(ModelMetadata? other)
    {
        if (other is null) return this;
        var hasOwnMap = ThinkingLevelMap is not null;
        var map = hasOwnMap ? ThinkingLevelMap : other.ThinkingLevelMap;
        var toggleOnly = map is { Count: > 0 } && (hasOwnMap ? ReasoningToggleOnly : other.ReasoningToggleOnly);
        return new ModelMetadata
        {
            Name = !string.IsNullOrWhiteSpace(Name) ? Name : other.Name,
            ContextWindow = ContextWindow ?? other.ContextWindow,
            MaxTokens = MaxTokens ?? other.MaxTokens,
            Reasoning = Reasoning ?? other.Reasoning,
            ThinkingLevelMap = map,
            ReasoningToggleOnly = toggleOnly,
            Input = Input ?? other.Input,
            CostInput = CostInput ?? other.CostInput,
            CostOutput = CostOutput ?? other.CostOutput,
            CostCacheRead = CostCacheRead ?? other.CostCacheRead,
            CostCacheWrite = CostCacheWrite ?? other.CostCacheWrite,
        };
    }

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

/// <summary>可勾选的单个元数据字段预览（只包含候选来源实际提供的字段）。</summary>
public sealed record MetaFieldPlan(
    string Key,
    string Field,
    string Current,
    string NewValue,
    bool HasCurrent,
    bool HasCandidate = true);

/// <summary>元数据在界面与预览表中的统一文本格式。</summary>
public static class MetaFormat
{
    public static string Input(IEnumerable<string> values) =>
        string.Join(" + ", values.Select(s => s switch { "text" => "文本", "image" => "图片", _ => s }));

    public static string Cost(decimal? input, decimal? output, decimal? cacheRead, decimal? cacheWrite, string separator) =>
        $"入 {Decimal(input ?? 0m)}{separator}出 {Decimal(output ?? 0m)}{separator}读缓存 {Decimal(cacheRead ?? 0m)}{separator}写缓存 {Decimal(cacheWrite ?? 0m)}";

    public static string Decimal(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}

/// <summary>把元数据填进一个模型的 JsonObject：默认只补空白字段，按字段勾选时只动选中的字段。</summary>
public static class ModelMetaApplier
{
    public const string KeyName = "name";
    public const string KeyContextWindow = "contextWindow";
    public const string KeyMaxTokens = "maxTokens";
    public const string KeyReasoning = "reasoning";
    public const string KeyThinkingLevelMap = "thinkingLevelMap";
    public const string KeyInput = "input";
    public const string KeyCost = "cost";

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

    /// <summary>生成弹窗里可勾选的字段列表；没有候选值的字段不会出现在列表里。</summary>
    public static List<MetaFieldPlan> BuildFieldPlan(JsonObject model, ModelMetadata meta)
    {
        var plans = new List<MetaFieldPlan>();

        if (!string.IsNullOrWhiteSpace(meta.Name))
        {
            var cur = J.Str(model, "name");
            plans.Add(new MetaFieldPlan(KeyName, "显示名称 name", BlankAsDash(cur), meta.Name, !string.IsNullOrWhiteSpace(cur)));
        }

        if (meta.ContextWindow is not null)
        {
            var cur = J.Long(model, "contextWindow");
            plans.Add(new MetaFieldPlan(KeyContextWindow, "上下文窗口 contextWindow", FormatCount(cur), FormatCount(meta.ContextWindow), cur is not null));
        }

        if (meta.MaxTokens is not null)
        {
            var cur = J.Long(model, "maxTokens");
            plans.Add(new MetaFieldPlan(KeyMaxTokens, "最大输出 maxTokens", FormatCount(cur), FormatCount(meta.MaxTokens), cur is not null));
        }

        if (meta.Reasoning is not null)
        {
            var cur = J.Bool(model, "reasoning");
            plans.Add(new MetaFieldPlan(KeyReasoning, "推理 reasoning", FormatBool(cur), FormatBool(meta.Reasoning), cur is not null));
        }

        if (meta.ThinkingLevelMap is { Count: > 0 })
        {
            var hasCurrent = TryGetCurrentThinkingMap(model, out var currentDisplay);
            var newValue = meta.IsToggleOnlyReasoning
                ? "仅开关（off / high）"
                : ReasoningLevelMapper.Describe(meta.ThinkingLevelMap);
            plans.Add(new MetaFieldPlan(
                KeyThinkingLevelMap,
                "推理档位 thinkingLevelMap",
                hasCurrent ? currentDisplay : "—",
                newValue,
                hasCurrent));
        }

        if (meta.Input is { Length: > 0 })
        {
            var cur = CurrentInputList(model);
            plans.Add(new MetaFieldPlan(KeyInput, "输入模态 input", cur.Count == 0 ? "—" : MetaFormat.Input(cur), MetaFormat.Input(meta.Input), cur.Count > 0));
        }

        if (meta.HasCost)
        {
            var cost = J.Object(model, "cost");
            plans.Add(new MetaFieldPlan(
                KeyCost,
                "成本 cost（USD/M）",
                cost is null ? "—" : FormatReadableCost(cost),
                FormatReadableCost(meta),
                cost is not null));
        }

        return plans;
    }

    /// <summary>按勾选的字段应用元数据；未列出的字段（包括现有 thinkingLevelMap）完全不动。</summary>
    public static int ApplyFields(JsonObject model, ModelMetadata meta, IEnumerable<string> keys)
    {
        var selected = new HashSet<string>(keys, StringComparer.Ordinal);
        var applied = 0;

        if (selected.Contains(KeyName) && !string.IsNullOrWhiteSpace(meta.Name))
        {
            model["name"] = meta.Name;
            applied++;
        }

        if (selected.Contains(KeyContextWindow) && meta.ContextWindow is not null)
        {
            model["contextWindow"] = meta.ContextWindow.Value;
            applied++;
        }

        if (selected.Contains(KeyMaxTokens) && meta.MaxTokens is not null)
        {
            model["maxTokens"] = meta.MaxTokens.Value;
            applied++;
        }

        if (selected.Contains(KeyReasoning) && meta.Reasoning is not null)
        {
            model["reasoning"] = meta.Reasoning.Value;
            applied++;
        }

        if (selected.Contains(KeyThinkingLevelMap) && meta.ThinkingLevelMap is { Count: > 0 })
        {
            model["thinkingLevelMap"] = ReasoningLevelMapper.ToJsonObject(meta.ThinkingLevelMap);
            applied++;
        }

        if (selected.Contains(KeyInput) && meta.Input is { Length: > 0 })
        {
            var arr = new JsonArray();
            foreach (var s in meta.Input) arr.Add(s);
            model["input"] = arr;
            applied++;
        }

        if (selected.Contains(KeyCost) && meta.HasCost)
        {
            ApplyCost(model, meta, overwriteExisting: true);
            applied++;
        }

        return applied;
    }

    public static void Apply(JsonObject model, ModelMetadata meta, bool forceOverwrite)
    {
        var keys = new List<string>();

        if (!string.IsNullOrWhiteSpace(meta.Name) && (forceOverwrite || string.IsNullOrWhiteSpace(J.Str(model, "name"))))
            keys.Add(KeyName);

        if (meta.ContextWindow is not null && (forceOverwrite || J.Long(model, "contextWindow") is null))
            keys.Add(KeyContextWindow);

        if (meta.MaxTokens is not null && (forceOverwrite || J.Long(model, "maxTokens") is null))
            keys.Add(KeyMaxTokens);

        if (meta.Reasoning is not null && (forceOverwrite || J.Bool(model, "reasoning") is null))
            keys.Add(KeyReasoning);

        if (meta.ThinkingLevelMap is { Count: > 0 } && (forceOverwrite || !HasExistingThinkingMap(model)))
            keys.Add(KeyThinkingLevelMap);

        if (meta.Input is { Length: > 0 } && (forceOverwrite || CurrentInputList(model).Count == 0))
            keys.Add(KeyInput);

        if (meta.HasCost && (forceOverwrite || model["cost"] is not JsonObject))
            keys.Add(KeyCost);

        ApplyFields(model, meta, keys);
    }

    private static void ApplyCost(JsonObject model, ModelMetadata meta, bool overwriteExisting)
    {
        var existedBefore = model["cost"] is JsonObject;
        if (existedBefore && !overwriteExisting) return;

        if (model["cost"] is not JsonObject cost)
        {
            cost = new JsonObject();
            model["cost"] = cost;
        }
        SetCost(cost, "input", meta.CostInput, existedBefore);
        SetCost(cost, "output", meta.CostOutput, existedBefore);
        SetCost(cost, "cacheRead", meta.CostCacheRead, existedBefore);
        SetCost(cost, "cacheWrite", meta.CostCacheWrite, existedBefore);
    }

    private static bool HasExistingThinkingMap(JsonObject model) => TryGetCurrentThinkingMap(model, out _);

    private static bool TryGetCurrentThinkingMap(JsonObject model, out string display)
    {
        display = "—";
        if (!model.TryGetPropertyValue("thinkingLevelMap", out var node) || node is null) return false;

        if (node is JsonObject obj)
        {
            if (obj.Count == 0) return false;
            display = ReasoningLevelMapper.Describe(obj);
            return true;
        }

        display = node.ToJsonString();
        return true;
    }

    /// <summary>读取当前 input 数组中的有效模态；不存在、为空数组或没有有效项时返回空列表。</summary>
    private static List<string> CurrentInputList(JsonObject model)
    {
        if (J.Array(model, "input") is not JsonArray arr) return new List<string>();
        return arr.OfType<JsonValue>()
            .Select(v => v.TryGetValue<string>(out var s) ? s : null)
            .Where(s => !string.IsNullOrEmpty(s))
            .Select(s => s!)
            .ToList();
    }

    /// <summary>读取当前 input 数组中的有效模态；不存在、为空数组或没有有效项时返回 null（与 Plan 的"空白字段"判定保持一致）。</summary>
    private static string? CurrentInput(JsonObject model)
    {
        var parts = CurrentInputList(model);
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

    private static string BlankAsDash(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value;

    private static string FormatCount(long? value) => value?.ToString("N0", CultureInfo.InvariantCulture) ?? "—";

    private static string FormatBool(bool? value)
    {
        if (value is null) return "—";
        return value.Value ? "是" : "否";
    }

    private static string FormatReadableCost(JsonObject cost) =>
        FormatReadableCost(J.Decimal(cost, "input"), J.Decimal(cost, "output"), J.Decimal(cost, "cacheRead"), J.Decimal(cost, "cacheWrite"));

    private static string FormatReadableCost(ModelMetadata meta) =>
        FormatReadableCost(meta.CostInput, meta.CostOutput, meta.CostCacheRead, meta.CostCacheWrite);

    private static string FormatReadableCost(decimal? input, decimal? output, decimal? cacheRead, decimal? cacheWrite) =>
        MetaFormat.Cost(input, output, cacheRead, cacheWrite, " / ");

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