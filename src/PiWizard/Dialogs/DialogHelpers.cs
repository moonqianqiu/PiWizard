using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows.Data;
using PiWizard.Core;

namespace PiWizard.Dialogs;

/// <summary>API 下拉选项：常用 4 个排前面，其余归到「专用 API」分组。</summary>
internal sealed record ApiChoice(string Name, string Group)
{
    public override string ToString() => Name;
}

/// <summary>
/// 弹窗通用的"只回写改动字段"工具：把表单值写进工作副本时，与原始值一致就恢复原始节点。
/// 注意工作副本可能在一次校验失败或智能填充后已经偏离原始对象，因此不能简单地"与原始值相同就直接返回"。
/// </summary>
internal static class DialogHelpers
{
    public const int AuthModeApiKey = 0;
    public const int AuthModeOAuth = 1;
    public const int AuthModeNone = 2;

    public static ICollectionView CreateApiChoices()
    {
        var items = AiApis.Common.Select(a => new ApiChoice(a, "常用 API"))
            .Concat(AiApis.Specialized.Select(a => new ApiChoice(a, "专用 API")))
            .ToList();
        var view = new ListCollectionView(items);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ApiChoice.Group)));
        return view;
    }

    public static string Pretty(JsonNode? node) => node is null ? "" : node.ToJsonString(ModelsDocument.WriteOptions);

    /// <summary>把 working 的 key 恢复为原始节点的克隆；原始对象没有该 key 时移除。</summary>
    private static void RestoreKey(JsonObject working, string key, JsonObject orig)
    {
        if (orig.TryGetPropertyValue(key, out var origNode))
            working[key] = origNode?.DeepClone();
        else
            working.Remove(key);
    }

    public static void ApplyString(JsonObject working, string key, string text, JsonObject orig)
    {
        var origVal = J.Str(orig, key) ?? "";
        var cur = text.Trim();
        if (cur == origVal)
        {
            RestoreKey(working, key, orig);
            return;
        }
        if (cur.Length == 0) working.Remove(key);
        else working[key] = cur;
    }

    public static void ApplyBool(JsonObject working, string key, bool? desired, JsonObject orig)
    {
        var origVal = J.Bool(orig, key);
        if (desired == origVal)
        {
            RestoreKey(working, key, orig);
            return;
        }
        if (desired is null) working.Remove(key);
        else working[key] = desired.Value;
    }

    public static bool ApplyLong(JsonObject working, string key, string text, JsonObject orig, string label, out string? error)
    {
        error = null;
        var cur = text.Trim();
        long? desired = null;
        if (cur.Length > 0)
        {
            if (!long.TryParse(cur, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) || v <= 0)
            {
                error = $"{label} 必须是正整数（或留空表示不写入）。";
                return false;
            }
            desired = v;
        }

        var origVal = J.Long(orig, key);
        if (desired == origVal)
        {
            RestoreKey(working, key, orig);
            return true;
        }
        if (desired is null) working.Remove(key);
        else working[key] = desired.Value;
        return true;
    }

    public static bool ApplyJson(JsonObject working, string key, string text, JsonObject orig, string label, out string? error)
    {
        error = null;
        var cur = text.Trim();
        if (cur.Length == 0)
        {
            // 留空 = 不写入：无论原始对象有没有该 key，都要清掉工作副本里可能残留的旧值
            working.Remove(key);
            return true;
        }

        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(cur);
        }
        catch (Exception ex)
        {
            error = $"{label} 不是合法的 JSON：{ex.Message}";
            return false;
        }

        if (parsed is null)
        {
            working.Remove(key);
            return true;
        }

        if (orig.TryGetPropertyValue(key, out var origNode) && origNode is not null && JsonNode.DeepEquals(origNode, parsed))
        {
            RestoreKey(working, key, orig);
            return true;
        }

        working[key] = parsed.DeepClone();
        return true;
    }

    /// <summary>把勾选的输入模态写回 input；与原来一致时恢复原始节点，避免多次应用残留。</summary>
    public static void ApplyModality(JsonObject working, string key, IReadOnlyList<string> desired, JsonObject orig)
    {
        var origInput = J.Array(orig, key)?.OfType<JsonValue>()
            .Select(v => v.TryGetValue<string>(out var s) ? s : null)
            .Where(s => s is not null)
            .Select(s => s!)
            .ToList();

        var matchOriginal = origInput is null ? desired.Count == 0 : origInput.SequenceEqual(desired);
        if (matchOriginal)
        {
            RestoreKey(working, key, orig);
            return;
        }
        if (desired.Count == 0)
        {
            working.Remove(key);
            return;
        }

        var arr = new JsonArray();
        foreach (var s in desired) arr.Add(s);
        working[key] = arr;
    }

    /// <summary>
    /// 把推理档位选择写回 thinkingLevelMap。
    /// off～high 选中时不写键（隐藏才写 null）；xhigh/max 选中时写同名值，取消选中时移除键。
    /// 未改动任何档位时恢复原始节点，保留未知键与原始值。
    /// </summary>
    public static bool ApplyThinkingLevelMap(
        JsonObject working, JsonObject orig, IReadOnlyList<ThinkingLevelItem> items, bool resetToDefault, out string? error)
    {
        error = null;
        if (resetToDefault)
        {
            working.Remove("thinkingLevelMap");
            return true;
        }

        if (J.Bool(working, "reasoning") == true && !items.Any(i => i.Selected))
        {
            error = "推理等级至少保留一个可用档位，或关闭「支持思考」。";
            return false;
        }

        if (!items.Any(i => i.IsChanged))
        {
            RestoreKey(working, "thinkingLevelMap", orig);
            return true;
        }

        var origNode = orig.TryGetPropertyValue("thinkingLevelMap", out var node) ? node : null;
        var origMap = origNode as JsonObject;
        var map = origMap is not null ? (JsonObject)origMap.DeepClone() : new JsonObject();

        foreach (var item in items)
        {
            if (!item.IsChanged) continue;

            if (!item.Selected)
            {
                if (item.IsExtended) map.Remove(item.Key);
                else map[item.Key] = null;
                continue;
            }

            var custom = item.CustomValue.Trim();
            if (custom.Length > 0) map[item.Key] = custom;
            else if (item.IsExtended) map[item.Key] = item.Key;
            else map.Remove(item.Key);
        }

        if (map.Count == 0)
        {
            if (origNode is not null && (origMap is null || origMap.Count == 0))
                RestoreKey(working, "thinkingLevelMap", orig);
            else
                working.Remove("thinkingLevelMap");
            return true;
        }

        if (origMap is not null && JsonNode.DeepEquals(origMap, map))
            RestoreKey(working, "thinkingLevelMap", orig);
        else
            working["thinkingLevelMap"] = map;
        return true;
    }

    /// <summary>把四个价格输入框写回 cost；只增删这四项，保留 imageOutput / tiers 等额外字段。</summary>
    public static bool ApplyCost(JsonObject working, JsonObject orig, IReadOnlyList<(string Key, string Text, string Label)> boxes, out string? error)
    {
        error = null;
        var any = boxes.Any(b => b.Text.Trim().Length > 0);
        var origCost = J.Object(orig, "cost");

        if (!any)
        {
            if (working["cost"] is JsonObject workingCost)
            {
                foreach (var (key, _, _) in boxes) workingCost.Remove(key);
                if (workingCost.Count == 0)
                    working.Remove("cost");
                else if (origCost is not null && JsonNode.DeepEquals(origCost, workingCost))
                    RestoreKey(working, "cost", orig);
            }
            else if (origCost is null && orig.TryGetPropertyValue("cost", out var origInvalid) && origInvalid is not null)
            {
                RestoreKey(working, "cost", orig);
            }
            else
            {
                working.Remove("cost");
            }
            return true;
        }

        var values = new Dictionary<string, decimal>();
        foreach (var (key, text, label) in boxes)
        {
            var cur = text.Trim();
            var v = 0m;
            if (cur.Length > 0 &&
                (!decimal.TryParse(cur, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v < 0))
            {
                error = $"{label} 必须是非负数（或留空按 0 处理）。";
                return false;
            }
            values[key] = v;
        }

        var sameAsOrig = origCost is not null && boxes.All(b => (J.Decimal(origCost, b.Key) ?? 0m) == values[b.Key]);
        if (sameAsOrig)
        {
            RestoreKey(working, "cost", orig);
            return true;
        }

        if (working["cost"] is not JsonObject cost)
        {
            cost = new JsonObject();
            working["cost"] = cost;
        }
        foreach (var (key, _, _) in boxes) cost[key] = values[key];
        return true;
    }

    /// <summary>按认证方式写回 apiKey / authHeader / oauth，并清理/恢复另一模式可能残留的字段。</summary>
    public static void ApplyAuthChoice(
        JsonObject working, JsonObject orig, int initialMode, int mode,
        string apiKeyText, bool authHeaderChecked, string oauthText)
    {
        switch (mode)
        {
            case AuthModeApiKey:
                ApplyString(working, "apiKey", apiKeyText, orig);
                ApplyAuthHeader(working, orig, authHeaderChecked);
                // 只有用户主动切换模式时才清理另一模式的字段；打开后直接确定（或从失败尝试切回）会保留/恢复原样
                ClearOrRestore(working, orig, initialMode == AuthModeApiKey, "oauth");
                break;

            case AuthModeOAuth:
                var oauth = oauthText.Trim();
                if (oauth.Length == 0) oauth = "radius";
                ApplyString(working, "oauth", oauth, orig);
                ClearOrRestore(working, orig, initialMode == AuthModeOAuth, "apiKey", "authHeader");
                break;

            default:
                ClearOrRestore(working, orig, initialMode == AuthModeNone, "apiKey", "oauth", "authHeader");
                break;
        }
    }

    private static void ClearOrRestore(JsonObject working, JsonObject orig, bool restore, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (restore) RestoreKey(working, key, orig);
            else working.Remove(key);
        }
    }

    private static void ApplyAuthHeader(JsonObject working, JsonObject orig, bool checkedState)
    {
        var origVal = J.Bool(orig, "authHeader");
        if (checkedState)
        {
            if (origVal == true) RestoreKey(working, "authHeader", orig);
            else working["authHeader"] = true;
        }
        else
        {
            if (origVal == true) working["authHeader"] = false;
            else RestoreKey(working, "authHeader", orig);
        }
    }
}