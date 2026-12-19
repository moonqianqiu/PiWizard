using System.Text.Json.Nodes;
using PiWizard.Core;

namespace PiWizard;

/// <summary>左侧 Provider 列表的展示行。</summary>
public sealed class ProviderRow
{
    public string Id { get; init; } = "";
    public bool IsBuiltin { get; init; }
    public int ModelCount { get; init; }
    public int OverrideCount { get; init; }

    public string Display =>
        (IsBuiltin ? $"{Id}  [内置]" : Id) + $"  ·  {ModelCount} 模型 / {OverrideCount} 覆盖";

    public string Initial
    {
        get
        {
            var s = Id.Trim();
            return s.Length == 0 ? "?" : s[..1].ToUpperInvariant();
        }
    }

    public string MetaText => $"{ModelCount} 模型 · {OverrideCount} 覆盖";

    public override string ToString() => Display;
}

/// <summary>模型表格 / 覆盖表格的展示行，包装原始 JsonObject（表格只读，编辑走弹窗）。</summary>
public sealed class ModelRow
{
    public JsonObject Node { get; }
    public string Id { get; }
    public string Name { get; }
    public string Context { get; }
    public string MaxTokens { get; }
    public string Reasoning { get; }
    public string Inputs { get; }
    public string Cost { get; }

    public ModelRow(JsonObject node, string? overrideKey = null)
    {
        Node = node;
        Id = overrideKey ?? J.Str(node, "id") ?? "";
        var name = J.Str(node, "name");
        Name = string.IsNullOrWhiteSpace(name) ? "—" : name;
        Context = J.Long(node, "contextWindow") is long c ? c.ToString("N0") : "—";
        MaxTokens = J.Long(node, "maxTokens") is long m ? m.ToString("N0") : "—";

        var r = J.Bool(node, "reasoning");
        Reasoning = r switch
        {
            null => "默认",
            true => "是",
            false => "否",
        };
        Inputs = FormatInputs(J.Array(node, "input"));

        var cost = J.Object(node, "cost");
        Cost = cost is null
            ? "—"
            : $"{J.Decimal(cost, "input") ?? 0m} / {J.Decimal(cost, "output") ?? 0m}";
    }

    private static string FormatInputs(JsonArray? inputs)
    {
        if (inputs is null) return "默认";
        var parts = inputs.OfType<JsonValue>()
            .Select(v => v.TryGetValue<string>(out var s) ? s : null)
            .Where(s => s is not null)
            .Select(s => s switch { "image" => "图片", "text" => "文本", _ => s! })
            .ToList();
        return parts.Count == 0 ? "（空）" : string.Join(" + ", parts);
    }
}