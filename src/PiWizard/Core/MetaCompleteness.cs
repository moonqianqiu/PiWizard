namespace PiWizard.Core;

public enum MetaCompletenessKind
{
    None,
    Incomplete,
    Complete,
}

/// <summary>单个上游模型的元数据完整度评估：核心字段是否齐全、是否含推理档位。</summary>
public sealed record MetaAssessment(
    MetaCompletenessKind Kind,
    IReadOnlyList<string> MissingFields,
    bool HasThinkingLevels,
    bool ReasoningWithoutLevels,
    bool ToggleOnlyReasoning = false)
{
    public string KindName => Kind.ToString();

    public string StatusText
    {
        get
        {
            if (Kind == MetaCompletenessKind.None)
                return "○ 无元数据（仅 ID / 名称）";

            var suffix = "";
            if (ToggleOnlyReasoning) suffix = " · 仅开关（无档位）";
            else if (HasThinkingLevels) suffix = " · 含推理档位";
            else if (ReasoningWithoutLevels) suffix = " · 推理档位未提供";

            var prefix = Kind == MetaCompletenessKind.Complete
                ? "✓ 元数据完整"
                : "△ 元数据不全：缺 " + string.Join("、", MissingFields);
            return prefix + suffix;
        }
    }
}

public static class MetaCompleteness
{
    public static MetaAssessment Evaluate(UpstreamModel model) => Evaluate(model.EffectiveMeta);

    public static (int Complete, int Incomplete, int None) CountByKind(IEnumerable<MetaAssessment> assessments)
    {
        var list = assessments as IList<MetaAssessment> ?? assessments.ToList();
        return (
            list.Count(a => a.Kind == MetaCompletenessKind.Complete),
            list.Count(a => a.Kind == MetaCompletenessKind.Incomplete),
            list.Count(a => a.Kind == MetaCompletenessKind.None));
    }

    public static MetaAssessment Evaluate(ModelMetadata? meta)
    {
        var hasStructured = meta is not null && (
            meta.ContextWindow is not null ||
            meta.MaxTokens is not null ||
            meta.Reasoning is not null ||
            meta.ThinkingLevelMap is not null ||
            meta.Input is { Length: > 0 } ||
            meta.HasCost);

        if (!hasStructured)
            return new MetaAssessment(MetaCompletenessKind.None,
                new[] { "上下文窗口", "最大输出", "推理能力", "输入模态", "成本" }, false, false);

        var missing = new List<string>();
        if (meta!.ContextWindow is null) missing.Add("上下文窗口");
        if (meta.MaxTokens is null) missing.Add("最大输出");
        if (meta.Reasoning is null) missing.Add("推理能力");
        if (meta.Input is not { Length: > 0 }) missing.Add("输入模态");
        if (!meta.HasCost) missing.Add("成本");

        var hasLevels = meta.ThinkingLevelMap is not null;
        var toggleOnly = meta.IsToggleOnlyReasoning;
        var reasoningWithoutLevels = meta.Reasoning == true && !hasLevels;
        var kind = missing.Count == 0 ? MetaCompletenessKind.Complete : MetaCompletenessKind.Incomplete;
        return new MetaAssessment(kind, missing, hasLevels, reasoningWithoutLevels, toggleOnly);
    }
}