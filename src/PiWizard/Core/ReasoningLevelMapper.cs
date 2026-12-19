using System.Text.Json.Nodes;

namespace PiWizard.Core;

/// <summary>
/// 把上游 / models.dev 的推理档位描述归一化为 pi 模型的 thinkingLevelMap。
/// pi 的核心档位为 off / minimal / low / medium / high，xhigh / max 需要显式映射才显示；
/// 映射值为 null 表示隐藏该档，未写的核心档使用 pi 默认发送值。
/// </summary>
public static class ReasoningLevelMapper
{
    public static readonly string[] OrderedLevels = { "off", "minimal", "low", "medium", "high", "xhigh", "max" };

    private static readonly string[] CoreLevels = { "minimal", "low", "medium", "high" };
    private static readonly string[] ExtendedLevels = { "xhigh", "max" };

    /// <summary>
    /// “仅开关、无档位”在 pi 中的表达：隐藏 minimal / low / medium，只保留 off 与 high。
    /// off / high 不写键，分别沿用 pi 默认值。
    /// </summary>
    public static Dictionary<string, string?> CreateToggleOnlyMap() => new(StringComparer.Ordinal)
    {
        ["minimal"] = null,
        ["low"] = null,
        ["medium"] = null,
    };

    /// <summary>判断 reasoning_options 是否明确只提供 toggle（没有 effort / budget 等组合选项）。</summary>
    public static bool IsToggleOnlyReasoningOptions(JsonNode? node)
    {
        if (node is not JsonArray arr || arr.Count == 0) return false;
        var hasToggle = false;
        foreach (var item in arr.OfType<JsonObject>())
        {
            var type = (J.Str(item, "type") ?? "").Trim().ToLowerInvariant();
            if (type == "toggle")
            {
                hasToggle = true;
                continue;
            }
            // 出现 toggle 以外的能力（effort / budget_tokens 等）就不算“明确仅开关”
            return false;
        }
        return hasToggle;
    }

    /// <summary>解析 pi schema 的 thinkingLevelMap 对象（string 或 null 值）。</summary>
    public static Dictionary<string, string?>? FromThinkingLevelMapNode(JsonNode? node)
    {
        if (node is not JsonObject obj) return null;
        var map = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (key, value) in obj)
        {
            if (!OrderedLevels.Contains(key, StringComparer.Ordinal)) continue;
            if (value is null)
            {
                map[key] = null;
                continue;
            }
            if (value is JsonValue v && v.TryGetValue<string>(out var s))
            {
                var trimmed = s.Trim();
                map[key] = trimmed.Length == 0 ? null : trimmed;
            }
        }
        return map.Count > 0 ? map : null;
    }

    /// <summary>
    /// 解析常见 reasoning_options 结构，例如：
    /// [{"type":"toggle"},{"type":"effort","values":["low","medium","high"]}]。
    /// 只有 effort 档位能生成 thinkingLevelMap；纯 toggle / budget_tokens 返回 null（不覆盖现有档位）。
    /// </summary>
    public static Dictionary<string, string?>? FromReasoningOptions(JsonNode? node)
    {
        if (node is JsonObject directMap)
            return FromThinkingLevelMapNode(directMap);

        if (node is not JsonArray arr) return null;

        var efforts = new List<string>();

        foreach (var item in arr.OfType<JsonObject>())
        {
            var type = (J.Str(item, "type") ?? "").Trim().ToLowerInvariant();
            if (type != "effort") continue;
            var values = item["values"] as JsonArray ?? item["levels"] as JsonArray;
            if (values is null) continue;
            foreach (var v in values)
            {
                if (v is JsonValue jv && jv.TryGetValue<string>(out var s))
                {
                    var trimmed = s.Trim();
                    if (trimmed.Length > 0) efforts.Add(trimmed);
                }
            }
        }

        return efforts.Count > 0 ? FromEffortValues(efforts) : null;
    }

    /// <summary>
    /// 从 reasoning 布尔值与 reasoning_options 推导最终档位映射与“仅开关”标记。
    /// 只提供显式档位列表时自动补齐 reasoning = true；纯 toggle 选项生成仅保留 off / high 的映射。
    /// </summary>
    public static (bool? Reasoning, Dictionary<string, string?>? Map, bool ToggleOnly) ResolveReasoning(
        bool? reasoning, JsonNode? options)
    {
        var map = FromReasoningOptions(options);
        if (reasoning is null && map is not null) reasoning = true;

        var toggleOnly = reasoning == true
                         && map is null
                         && IsToggleOnlyReasoningOptions(options);
        if (toggleOnly) map = CreateToggleOnlyMap();
        return (reasoning, map, toggleOnly);
    }

    /// <summary>
    /// 解析只有档位值的列表（如 reasoning_effort_levels: ["low","high","max"]）。
    /// 完全无法识别时返回 null；显式给出且正好等于 pi 默认四档时返回空字典（无需写覆盖）。
    /// </summary>
    public static Dictionary<string, string?>? FromEffortValues(IEnumerable<string> values)
    {
        var rawByLower = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var value in values)
        {
            var trimmed = value.Trim();
            if (trimmed.Length == 0) continue;
            var lower = trimmed.ToLowerInvariant();
            if (lower is "off" or "none" or "minimal" or "low" or "medium" or "high" or "xhigh" or "max")
                rawByLower.TryAdd(lower, trimmed);
        }
        if (rawByLower.Count == 0) return null;

        var map = new Dictionary<string, string?>(StringComparer.Ordinal);

        if (rawByLower.TryGetValue("none", out var noneRaw))
            map["off"] = noneRaw;
        else if (rawByLower.TryGetValue("off", out var offRaw))
            map["off"] = offRaw;
        // 没有 none / off 时不写 off 键：保留 pi 默认的关闭档，避免把"允许关闭推理"误隐藏

        foreach (var level in CoreLevels)
        {
            if (!rawByLower.ContainsKey(level))
                map[level] = null;
        }

        foreach (var level in ExtendedLevels)
        {
            if (rawByLower.TryGetValue(level, out var raw))
                map[level] = raw;
        }

        return map;
    }

    public static JsonObject ToJsonObject(IReadOnlyDictionary<string, string?> map)
    {
        var obj = new JsonObject();
        foreach (var level in OrderedLevels)
        {
            if (!map.TryGetValue(level, out var value)) continue;
            obj[level] = value is null ? null : JsonValue.Create(value);
        }
        return obj;
    }

    public static string Describe(IReadOnlyDictionary<string, string?>? map)
    {
        if (map is null) return "—";

        var enabled = new List<string>();
        foreach (var level in OrderedLevels)
        {
            if (map.TryGetValue(level, out var value))
            {
                if (value is null) continue;
                enabled.Add(value == level ? level : $"{level}→{value}");
            }
            else if (level is not ("xhigh" or "max"))
            {
                // pi 默认启用 off / minimal / low / medium / high
                enabled.Add(level);
            }
        }
        return enabled.Count == 0 ? "（无可用档位）" : string.Join(" / ", enabled);
    }

    public static string Describe(JsonObject? map) => Describe(FromThinkingLevelMapNode(map));
}