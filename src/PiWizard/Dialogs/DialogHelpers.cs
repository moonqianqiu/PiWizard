using System.Globalization;
using System.Text.Json.Nodes;
using PiWizard.Core;

namespace PiWizard.Dialogs;

/// <summary>弹窗通用的"只回写改动字段"工具：把表单值和打开时的原始值比较，一致就不碰 DOM。</summary>
internal static class DialogHelpers
{
    public static string Pretty(JsonNode? node) => node is null ? "" : node.ToJsonString(ModelsDocument.WriteOptions);

    public static void ApplyString(JsonObject working, string key, string text, JsonObject orig)
    {
        var origVal = J.Str(orig, key) ?? "";
        var cur = text.Trim();
        if (cur == origVal) return;
        if (cur.Length == 0) working.Remove(key);
        else working[key] = cur;
    }

    public static void ApplyBool(JsonObject working, string key, bool? desired, JsonObject orig)
    {
        var origVal = J.Bool(orig, key);
        if (desired == origVal) return;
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
        if (desired == origVal) return true;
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
            if (orig.ContainsKey(key)) working.Remove(key);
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
            if (orig.ContainsKey(key)) working.Remove(key);
            return true;
        }

        if (orig.TryGetPropertyValue(key, out var origNode) && origNode is not null && JsonNode.DeepEquals(origNode, parsed))
            return true;

        working[key] = parsed.DeepClone();
        return true;
    }
}