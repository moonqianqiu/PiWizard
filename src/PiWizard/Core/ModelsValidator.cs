using System.Text.Json.Nodes;

namespace PiWizard.Core;

public sealed record ValidationIssue(bool IsError, string Message);

/// <summary>保存前的轻量校验（不依赖官方 JSON Schema，但覆盖最容易出错的规则）。</summary>
public static class ModelsValidator
{
    private static readonly string[] CostRequired = { "input", "output", "cacheRead", "cacheWrite" };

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

                if (mo.TryGetPropertyValue("cost", out var costNode) && costNode is not null)
                {
                    if (costNode is JsonObject cost)
                    {
                        foreach (var key in CostRequired)
                        {
                            var value = J.Decimal(cost, key);
                            if (value is null)
                                issues.Add(new ValidationIssue(false, $"模型 \"{label}\" 的 cost 缺少 {key}（schema 要求四项必填）"));
                            else if (value < 0)
                                issues.Add(new ValidationIssue(false, $"模型 \"{label}\" 的 cost.{key} 不能为负数"));
                        }
                    }
                    else
                    {
                        issues.Add(new ValidationIssue(false, $"模型 \"{label}\" 的 cost 不是对象"));
                    }
                }

                if (mo.TryGetPropertyValue("input", out var inputNode) && inputNode is not null)
                {
                    if (inputNode is not JsonArray input)
                    {
                        issues.Add(new ValidationIssue(false, $"模型 \"{label}\" 的 input 不是数组"));
                    }
                    else
                    {
                        foreach (var item in input)
                        {
                            var s = item is JsonValue v && v.TryGetValue<string>(out var ss) ? ss : null;
                            if (s is not ("text" or "image"))
                            {
                                issues.Add(new ValidationIssue(false, $"模型 \"{label}\" 的 input 含有非 text/image 的值"));
                                break;
                            }
                        }
                    }
                }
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
                        if (mv is not JsonObject)
                            issues.Add(new ValidationIssue(false, $"Provider \"{pid}\" 的 modelOverrides \"{mid}\" 不是对象"));
                    }
                }
            }
        }

        return issues;
    }
}