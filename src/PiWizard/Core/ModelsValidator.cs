using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;

namespace PiWizard.Core;

public sealed record ValidationIssue(bool IsError, string Message);

/// <summary>保存前的轻量校验（不依赖官方 JSON Schema，但覆盖最容易出错的规则）。</summary>
public static class ModelsValidator
{
    private static readonly string[] ProviderStringFields = { "name", "baseUrl", "apiKey", "api" };
    private static readonly string[] ModelStringFields = { "name", "api", "baseUrl" };
    private static readonly string[] CostRequired = { "input", "output", "cacheRead", "cacheWrite" };
    private static readonly string[] TierRequired = { "inputTokensAbove", "input", "output", "cacheRead", "cacheWrite" };
    private static readonly string[] SamplingLevels = { "off", "minimal", "low", "medium", "high", "xhigh", "max" };
    private static readonly string[] PromptCacheFields = { "short", "long" };

    private static bool TryGetNonNull(JsonObject obj, string key, [NotNullWhen(true)] out JsonNode? node) =>
        obj.TryGetPropertyValue(key, out node) && node is not null;

    private static bool TryGetNumber(JsonNode? node, out decimal value)
    {
        value = 0;
        if (node is not JsonValue v || v.GetValueKind() != System.Text.Json.JsonValueKind.Number) return false;
        if (J.ToDecimal(node) is not decimal parsed) return false;
        value = parsed;
        return true;
    }

    private static void ValidateNonEmptyString(
        List<ValidationIssue> issues, string label, JsonObject obj, string field)
    {
        if (!TryGetNonNull(obj, field, out var node)) return;
        var text = J.Str(obj, field);
        if (text is null)
            issues.Add(new ValidationIssue(false, $"{label} 的 {field} 必须是字符串"));
        else if (string.IsNullOrWhiteSpace(text))
            issues.Add(new ValidationIssue(false, $"{label} 的 {field} 不能为空"));
    }

    private static JsonObject? GetObjectField(
        List<ValidationIssue> issues, string label, JsonObject parent, string field, string path)
    {
        if (!TryGetNonNull(parent, field, out var node)) return null;
        if (node is JsonObject obj) return obj;
        issues.Add(new ValidationIssue(false, $"{label} 的 {path} 不是对象"));
        return null;
    }

    public static List<ValidationIssue> Validate(JsonObject root)
    {
        var issues = new List<ValidationIssue>();
        if (root["providers"] is not JsonObject providers)
        {
            issues.Add(new ValidationIssue(true, "根节点缺少 providers 对象"));
            return issues;
        }

        foreach (var (pid, pnode) in providers)
        {
            if (string.IsNullOrWhiteSpace(pid))
                issues.Add(new ValidationIssue(true, "存在空的 provider ID"));

            if (pnode is not JsonObject prov)
            {
                issues.Add(new ValidationIssue(true, $"Provider \"{pid}\" 不是对象"));
                continue;
            }

            var builtin = BuiltinProviders.IsBuiltin(pid);
            var provBase = J.Str(prov, "baseUrl");
            var provApi = J.Str(prov, "api");

            ValidateProviderFields(issues, pid, prov);

            var modelNodes = new List<(int Index, JsonObject Model)>();
            if (prov.TryGetPropertyValue("models", out var modelsNode) && modelsNode is not null)
            {
                if (modelsNode is not JsonArray arr)
                {
                    issues.Add(new ValidationIssue(true, $"Provider \"{pid}\" 的 models 不是数组"));
                }
                else
                {
                    for (var i = 0; i < arr.Count; i++)
                    {
                        if (arr[i] is JsonObject mo) modelNodes.Add((i, mo));
                        else issues.Add(new ValidationIssue(true, $"Provider \"{pid}\" 的第 {i + 1} 个模型不是对象"));
                    }
                }
            }

            if (!builtin)
            {
                var baseOk = !string.IsNullOrWhiteSpace(provBase) ||
                             (modelNodes.Count > 0 && modelNodes.All(m => !string.IsNullOrWhiteSpace(J.Str(m.Model, "baseUrl"))));
                var apiOk = !string.IsNullOrWhiteSpace(provApi) ||
                            (modelNodes.Count > 0 && modelNodes.All(m => !string.IsNullOrWhiteSpace(J.Str(m.Model, "api"))));
                if (!baseOk) issues.Add(new ValidationIssue(true, $"Provider \"{pid}\" 不是内置 provider，缺少 baseUrl"));
                if (!apiOk) issues.Add(new ValidationIssue(true, $"Provider \"{pid}\" 不是内置 provider，缺少 api"));
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (i, mo) in modelNodes)
            {
                var id = J.Str(mo, "id");
                var label = string.IsNullOrWhiteSpace(id) ? $"#{i + 1}" : id!;

                if (string.IsNullOrWhiteSpace(id))
                    issues.Add(new ValidationIssue(true, $"Provider \"{pid}\" 的第 {i + 1} 个模型缺少 id"));
                else if (!seen.Add(id))
                    issues.Add(new ValidationIssue(true, $"Provider \"{pid}\" 中存在重复的模型 id：\"{id}\""));

                var api = J.Str(mo, "api") ?? provApi;
                if (!string.IsNullOrWhiteSpace(api) && !AiApis.IsKnown(api))
                    issues.Add(new ValidationIssue(false, $"Provider \"{pid}\" 模型 \"{label}\" 使用了未知 api：\"{api}\""));

                ValidateModelFields(issues, $"模型 \"{label}\"", mo, isOverride: false);
            }

            if (prov.TryGetPropertyValue("modelOverrides", out var ovNode) && ovNode is not null)
            {
                if (ovNode is not JsonObject ov)
                {
                    issues.Add(new ValidationIssue(true, $"Provider \"{pid}\" 的 modelOverrides 不是对象"));
                }
                else
                {
                    foreach (var (mid, mv) in ov)
                    {
                        if (string.IsNullOrWhiteSpace(mid))
                            issues.Add(new ValidationIssue(true, $"Provider \"{pid}\" 的 modelOverrides 存在空键"));
                        if (mv is not JsonObject overrideObj)
                        {
                            issues.Add(new ValidationIssue(false, $"Provider \"{pid}\" 的 modelOverrides \"{mid}\" 不是对象"));
                            continue;
                        }
                        ValidateModelFields(issues, $"模型覆盖 \"{mid}\"", overrideObj, isOverride: true);
                    }
                }
            }
        }

        return issues;
    }

    private static void ValidateProviderFields(List<ValidationIssue> issues, string pid, JsonObject prov)
    {
        var label = $"Provider \"{pid}\"";
        if (TryGetNonNull(prov, "oauth", out _))
        {
            if (J.Str(prov, "oauth") != "radius")
                issues.Add(new ValidationIssue(false, $"{label} 的 oauth 仅支持 \"radius\""));
            if (string.IsNullOrWhiteSpace(J.Str(prov, "baseUrl")))
                issues.Add(new ValidationIssue(false, $"{label} 启用 oauth 时缺少 baseUrl"));
        }

        if (TryGetNonNull(prov, "authHeader", out var authHeaderNode) && J.ToBool(authHeaderNode) is null)
            issues.Add(new ValidationIssue(false, $"{label} 的 authHeader 必须是布尔值"));

        ValidateHeaders(issues, label, prov);
        ValidateOptionalObject(issues, label, prov, "compat");

        foreach (var field in ProviderStringFields)
            ValidateNonEmptyString(issues, label, prov, field);
    }

    private static void ValidateModelFields(List<ValidationIssue> issues, string label, JsonObject model, bool isOverride)
    {
        if (!isOverride)
        {
            foreach (var field in ModelStringFields)
                ValidateNonEmptyString(issues, label, model, field);
        }
        else
        {
            ValidateNonEmptyString(issues, label, model, "name");
        }

        if (TryGetNonNull(model, "reasoning", out var reasoningNode) && J.ToBool(reasoningNode) is null)
            issues.Add(new ValidationIssue(false, $"{label} 的 reasoning 必须是布尔值"));

        ValidateThinkingLevelMap(issues, label, model);
        ValidatePositiveNumber(issues, label, model, "contextWindow");
        ValidatePositiveNumber(issues, label, model, "maxTokens");

        if (TryGetNonNull(model, "input", out var inputNode))
        {
            if (inputNode is not JsonArray input)
            {
                issues.Add(new ValidationIssue(false, $"{label} 的 input 不是数组"));
            }
            else
            {
                foreach (var item in input)
                {
                    var s = item is JsonValue v && v.TryGetValue<string>(out var ss) ? ss : null;
                    if (s is not ("text" or "image"))
                    {
                        issues.Add(new ValidationIssue(false, $"{label} 的 input 含有非 text/image 的值"));
                        break;
                    }
                }
            }
        }

        ValidateCost(issues, label, model, requireFullCost: !isOverride);
        ValidatePromptCache(issues, label, model);
        ValidateInputLimits(issues, label, model);

        ValidateHeaders(issues, label, model);
        ValidateOptionalObject(issues, label, model, "compat");
        ValidateOptionalObject(issues, label, model, "samplingParams");
        ValidateSamplingParamsByThinkingLevel(issues, label, model);
    }

    private static void ValidateThinkingLevelMap(List<ValidationIssue> issues, string label, JsonObject model)
    {
        var map = GetObjectField(issues, label, model, "thinkingLevelMap", "thinkingLevelMap");
        if (map is null) return;

        foreach (var (key, value) in map)
        {
            if (value is not null && !(value is JsonValue v && v.TryGetValue<string>(out _)))
                issues.Add(new ValidationIssue(false, $"{label} 的 thinkingLevelMap.{key} 必须是字符串或 null"));
        }
    }

    private static void ValidatePositiveNumber(List<ValidationIssue> issues, string label, JsonObject model, string field)
    {
        if (!model.TryGetPropertyValue(field, out var node)) return;
        if (!TryGetNumber(node, out var value) || value <= 0)
            issues.Add(new ValidationIssue(false, $"{label} 的 {field} 必须是正数"));
    }

    private static void ValidateCost(List<ValidationIssue> issues, string label, JsonObject model, bool requireFullCost)
    {
        var cost = GetObjectField(issues, label, model, "cost", "cost");
        if (cost is null) return;

        foreach (var key in CostRequired)
        {
            if (!cost.TryGetPropertyValue(key, out var node) || node is null)
            {
                if (requireFullCost)
                    issues.Add(new ValidationIssue(false, $"{label} 的 cost 缺少 {key}（schema 要求四项必填）"));
                continue;
            }
            if (!TryGetNumber(node, out var value))
                issues.Add(new ValidationIssue(false, $"{label} 的 cost.{key} 必须是数字"));
            else if (value < 0)
                issues.Add(new ValidationIssue(false, $"{label} 的 cost.{key} 不能为负数"));
        }

        if (TryGetNonNull(cost, "imageOutput", out var imageOutputNode) &&
            (!TryGetNumber(imageOutputNode, out var imageOutput) || imageOutput < 0))
        {
            issues.Add(new ValidationIssue(false, $"{label} 的 cost.imageOutput 必须是非负数"));
        }

        if (!TryGetNonNull(cost, "tiers", out var tiersNode)) return;
        if (tiersNode is not JsonArray tiers)
        {
            issues.Add(new ValidationIssue(false, $"{label} 的 cost.tiers 不是数组"));
            return;
        }

        for (var i = 0; i < tiers.Count; i++)
        {
            if (tiers[i] is not JsonObject tier)
            {
                issues.Add(new ValidationIssue(false, $"{label} 的 cost.tiers[{i}] 不是对象"));
                continue;
            }

            foreach (var key in TierRequired)
            {
                if (!TryGetNumber(tier[key], out var value) || value < 0)
                    issues.Add(new ValidationIssue(false, $"{label} 的 cost.tiers[{i}].{key} 必须是非负数"));
            }
        }
    }

    private static void ValidatePromptCache(List<ValidationIssue> issues, string label, JsonObject model)
    {
        var cache = GetObjectField(issues, label, model, "promptCache", "promptCache");
        if (cache is null) return;

        foreach (var key in PromptCacheFields)
        {
            if (!TryGetNonNull(cache, key, out var valueNode)) continue;
            if (!TryGetNumber(valueNode, out var value) || value <= 0)
                issues.Add(new ValidationIssue(false, $"{label} 的 promptCache.{key} 必须是正数"));
        }
    }

    private static void ValidateInputLimits(List<ValidationIssue> issues, string label, JsonObject model)
    {
        var limits = GetObjectField(issues, label, model, "inputLimits", "inputLimits");
        if (limits is null) return;

        ValidatePositiveInteger(issues, label, limits, "maxRequestBytes", "inputLimits.maxRequestBytes");
        var images = GetObjectField(issues, label, limits, "images", "inputLimits.images");
        if (images is null) return;

        ValidatePositiveInteger(issues, label, images, "maxPerMessage", "inputLimits.images.maxPerMessage");
        ValidatePositiveInteger(issues, label, images, "maxPerRequest", "inputLimits.images.maxPerRequest");

        var resize = GetObjectField(issues, label, images, "resize", "inputLimits.images.resize");
        if (resize is null) return;

        ValidatePositiveInteger(issues, label, resize, "maxWidth", "inputLimits.images.resize.maxWidth");
        ValidatePositiveInteger(issues, label, resize, "maxHeight", "inputLimits.images.resize.maxHeight");
        ValidatePositiveInteger(issues, label, resize, "maxBytes", "inputLimits.images.resize.maxBytes");
        if (TryGetNonNull(resize, "jpegQuality", out var qualityNode) &&
            (!TryGetNumber(qualityNode, out var quality) || quality < 1 || quality > 100 || quality != decimal.Truncate(quality)))
        {
            issues.Add(new ValidationIssue(false, $"{label} 的 inputLimits.images.resize.jpegQuality 必须是 1 到 100 之间的整数"));
        }
    }

    private static void ValidatePositiveInteger(
        List<ValidationIssue> issues, string label, JsonObject obj, string field, string path)
    {
        if (!TryGetNonNull(obj, field, out var node)) return;
        if (!TryGetNumber(node, out var value) || value <= 0 || value != decimal.Truncate(value))
            issues.Add(new ValidationIssue(false, $"{label} 的 {path} 必须是正整数"));
    }

    private static void ValidateHeaders(List<ValidationIssue> issues, string label, JsonObject obj)
    {
        var headers = GetObjectField(issues, label, obj, "headers", "headers");
        if (headers is null) return;

        foreach (var (key, value) in headers)
        {
            if (value is not JsonValue v || !v.TryGetValue<string>(out _))
                issues.Add(new ValidationIssue(false, $"{label} 的 headers.{key} 必须是字符串"));
        }
    }

    private static void ValidateOptionalObject(List<ValidationIssue> issues, string label, JsonObject obj, string field)
    {
        if (TryGetNonNull(obj, field, out var node) && node is not JsonObject)
            issues.Add(new ValidationIssue(false, $"{label} 的 {field} 不是对象"));
    }

    private static void ValidateSamplingParamsByThinkingLevel(List<ValidationIssue> issues, string label, JsonObject model)
    {
        var map = GetObjectField(issues, label, model, "samplingParamsByThinkingLevel", "samplingParamsByThinkingLevel");
        if (map is null) return;

        foreach (var level in SamplingLevels)
        {
            if (map.TryGetPropertyValue(level, out var value) && value is not null && value is not JsonObject)
                issues.Add(new ValidationIssue(false, $"{label} 的 samplingParamsByThinkingLevel.{level} 不是对象"));
        }
    }
}