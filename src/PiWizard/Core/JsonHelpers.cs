using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PiWizard.Core;

/// <summary>JSON 小工具：安全取字符串/数值（兼容 JsonNode 由不同 CLR 数值类型创建的情况）。</summary>
public static class J
{
    public static string? Str(JsonObject? o, string key) =>
        o is not null && o.TryGetPropertyValue(key, out var node) && node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    public static long? Long(JsonObject? o, string key) =>
        o is not null && o.TryGetPropertyValue(key, out var node) ? ToLong(node) : null;

    public static decimal? Decimal(JsonObject? o, string key) =>
        o is not null && o.TryGetPropertyValue(key, out var node) ? ToDecimal(node) : null;

    public static bool? Bool(JsonObject? o, string key)
    {
        if (o is null || !o.TryGetPropertyValue(key, out var node) || node is not JsonValue v) return null;
        if (v.TryGetValue<bool>(out var b)) return b;
        if (v.TryGetValue<JsonElement>(out var el) && (el.ValueKind == JsonValueKind.True || el.ValueKind == JsonValueKind.False))
            return el.GetBoolean();
        return null;
    }

    public static bool Has(JsonObject? o, string key) => o is not null && o.ContainsKey(key);

    public static JsonArray? Array(JsonObject? o, string key) =>
        o is not null && o.TryGetPropertyValue(key, out var node) ? node as JsonArray : null;

    public static JsonObject? Object(JsonObject? o, string key) =>
        o is not null && o.TryGetPropertyValue(key, out var node) ? node as JsonObject : null;

    /// <summary>安全转 long：超出范围或非有限数值返回 null，不抛溢出异常。</summary>
    public static long? ToLong(JsonNode? node)
    {
        if (node is not JsonValue v) return null;
        if (v.TryGetValue<long>(out var l)) return l;
        if (v.TryGetValue<int>(out var i)) return i;
        if (v.TryGetValue<decimal>(out var dec)) return TruncateToLong(dec);
        if (v.TryGetValue<double>(out var d)) return DoubleToLong(d);
        if (v.TryGetValue<string>(out var s) && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var p)) return p;
        if (v.TryGetValue<JsonElement>(out var el) && el.ValueKind == JsonValueKind.Number)
        {
            if (el.TryGetInt64(out var jl)) return jl;
            if (el.TryGetDecimal(out var jdec)) return TruncateToLong(jdec);
            if (el.TryGetDouble(out var jd)) return DoubleToLong(jd);
        }
        return null;
    }

    /// <summary>安全转 decimal：超出范围或非有限数值返回 null，不抛溢出异常。</summary>
    public static decimal? ToDecimal(JsonNode? node)
    {
        if (node is not JsonValue v) return null;
        if (v.TryGetValue<decimal>(out var dec)) return dec;
        if (v.TryGetValue<double>(out var d)) return DoubleToDecimal(d);
        if (v.TryGetValue<long>(out var l)) return l;
        if (v.TryGetValue<int>(out var i)) return i;
        if (v.TryGetValue<string>(out var s) && decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var p)) return p;
        if (v.TryGetValue<JsonElement>(out var el) && el.ValueKind == JsonValueKind.Number)
        {
            if (el.TryGetDecimal(out var jd)) return jd;
            if (el.TryGetDouble(out var jdd)) return DoubleToDecimal(jdd);
        }
        return null;
    }

    private static long? TruncateToLong(decimal dec)
    {
        if (dec < long.MinValue || dec > long.MaxValue) return null;
        return (long)decimal.Truncate(dec);
    }

    private static long? DoubleToLong(double d)
    {
        if (double.IsNaN(d) || double.IsInfinity(d)) return null;
        // [-2^63, 2^63) 之外不能安全转换为 Int64
        if (d < -9223372036854775808.0 || d >= 9223372036854775808.0) return null;
        return (long)d;
    }

    private static decimal? DoubleToDecimal(double d)
    {
        if (double.IsNaN(d) || double.IsInfinity(d)) return null;
        try { return (decimal)d; }
        catch (OverflowException) { return null; }
    }
}

/// <summary>pi 支持的 API 类型。</summary>
public static class AiApis
{
    /// <summary>日常最常用的 4 种协议。</summary>
    public static readonly string[] Common =
    {
        "openai-completions",
        "openai-responses",
        "anthropic-messages",
        "google-generative-ai",
    };

    /// <summary>专用 / 少见的协议适配器，界面上归到「专用 API」分组。</summary>
    public static readonly string[] Specialized =
    {
        "bedrock-converse-stream",
        "mistral-conversations",
        "azure-openai-responses",
        "openai-codex-responses",
        "typesafe-system-one",
        "cloudflare-workers-ai-system-one",
    };

    public static readonly string[] All = Common.Concat(Specialized).ToArray();

    public static bool IsKnown(string? api) => api is not null && Array.IndexOf(All, api) >= 0;

    /// <summary>归到探测协议族：openai / anthropic / gemini / unknown。</summary>
    public static string Family(string? api) => api switch
    {
        "openai-completions" or "openai-responses" or "azure-openai-responses" or "openai-codex-responses" => "openai",
        "anthropic-messages" => "anthropic",
        "google-generative-ai" => "gemini",
        _ => "unknown",
    };

    public static string FamilyLabel(string family) => family switch
    {
        "openai" => "OpenAI 兼容 GET {baseUrl}/models",
        "anthropic" => "Anthropic GET {baseUrl}/v1/models",
        "gemini" => "Gemini GET {baseUrl}/v1beta/models",
        _ => "不支持上游探测",
    };
}