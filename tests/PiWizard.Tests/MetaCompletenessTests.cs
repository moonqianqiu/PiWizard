using PiWizard.Core;

namespace PiWizard.Tests;

public class MetaCompletenessTests
{
    private static UpstreamModel Model(ModelMetadata? meta) => new("m", "Model Name", meta);

    private static ModelMetadata Full() => new()
    {
        ContextWindow = 128000,
        MaxTokens = 8192,
        Reasoning = true,
        ThinkingLevelMap = new Dictionary<string, string?> { ["high"] = "high", ["max"] = "max" },
        Input = new[] { "text", "image" },
        CostInput = 0.2m,
        CostOutput = 0.8m,
    };

    [Fact]
    public void Full_meta_with_thinking_levels_is_complete()
    {
        var a = MetaCompleteness.Evaluate(Model(Full()));

        Assert.Equal(MetaCompletenessKind.Complete, a.Kind);
        Assert.Empty(a.MissingFields);
        Assert.True(a.HasThinkingLevels);
        Assert.False(a.ReasoningWithoutLevels);
        Assert.Equal("✓ 元数据完整 · 含推理档位", a.StatusText);
    }

    [Fact]
    public void Complete_meta_without_levels_notes_levels_missing_but_stays_complete()
    {
        var meta = Full() with { ThinkingLevelMap = null };

        var a = MetaCompleteness.Evaluate(Model(meta));

        Assert.Equal(MetaCompletenessKind.Complete, a.Kind);
        Assert.False(a.HasThinkingLevels);
        Assert.True(a.ReasoningWithoutLevels);
        Assert.Equal("✓ 元数据完整 · 推理档位未提供", a.StatusText);
    }

    [Fact]
    public void Explicit_default_standard_levels_with_empty_map_count_as_levels_provided()
    {
        var meta = Full() with { ThinkingLevelMap = new Dictionary<string, string?>() };

        var a = MetaCompleteness.Evaluate(Model(meta));

        Assert.Equal(MetaCompletenessKind.Complete, a.Kind);
        Assert.True(a.HasThinkingLevels);
        Assert.False(a.ReasoningWithoutLevels);
        Assert.Equal("✓ 元数据完整 · 含推理档位", a.StatusText);
    }

    [Fact]
    public void Explicit_empty_standard_level_map_overrides_fallback_toggle_map()
    {
        var own = new ModelMetadata { ThinkingLevelMap = new Dictionary<string, string?>() };
        var other = new ModelMetadata
        {
            ThinkingLevelMap = ReasoningLevelMapper.CreateToggleOnlyMap(),
            ReasoningToggleOnly = true,
        };

        var merged = own.MergeOver(other);

        Assert.NotNull(merged.ThinkingLevelMap);
        Assert.Empty(merged.ThinkingLevelMap!);
        Assert.False(merged.ReasoningToggleOnly);
        Assert.False(merged.IsToggleOnlyReasoning);
    }

    [Fact]
    public void Incomplete_meta_lists_missing_core_fields()
    {
        var meta = new ModelMetadata { ContextWindow = 128000, Reasoning = true };

        var a = MetaCompleteness.Evaluate(Model(meta));

        Assert.Equal(MetaCompletenessKind.Incomplete, a.Kind);
        Assert.Equal(new[] { "最大输出", "输入模态", "成本" }, a.MissingFields);
        Assert.Contains("△ 元数据不全：缺 最大输出、输入模态、成本", a.StatusText);
    }

    [Fact]
    public void Missing_or_name_only_meta_is_none()
    {
        var a1 = MetaCompleteness.Evaluate(Model(null));
        var a2 = MetaCompleteness.Evaluate(new UpstreamModel("m", "Only Name", null));

        Assert.Equal(MetaCompletenessKind.None, a1.Kind);
        Assert.Equal(MetaCompletenessKind.None, a2.Kind);
        Assert.Equal("○ 无元数据（仅 ID / 名称）", a1.StatusText);
    }

    [Fact]
    public void Toggle_only_reasoning_is_complete_and_notes_toggle_without_levels()
    {
        var meta = Full() with
        {
            ReasoningToggleOnly = true,
            ThinkingLevelMap = ReasoningLevelMapper.CreateToggleOnlyMap(),
        };

        var a = MetaCompleteness.Evaluate(Model(meta));

        Assert.Equal(MetaCompletenessKind.Complete, a.Kind);
        Assert.True(a.HasThinkingLevels);
        Assert.True(a.ToggleOnlyReasoning);
        Assert.False(a.ReasoningWithoutLevels);
        Assert.Equal("✓ 元数据完整 · 仅开关（无档位）", a.StatusText);
    }

    [Fact]
    public void Reasoning_false_without_levels_does_not_claim_levels_missing()
    {
        var meta = Full() with { Reasoning = false, ThinkingLevelMap = null };

        var a = MetaCompleteness.Evaluate(Model(meta));

        Assert.Equal(MetaCompletenessKind.Complete, a.Kind);
        Assert.False(a.ReasoningWithoutLevels);
        Assert.Equal("✓ 元数据完整", a.StatusText);
    }
}