using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using PiWizard.Core;

namespace PiWizard.Dialogs;

/// <summary>上游元数据卡片里的一项指标。</summary>
public sealed record MetaMetric(string Label, string Value);

/// <summary>多选「更新元数据」弹窗里按模型分组的一组字段。</summary>
public sealed class UpdateMetaGroup
{
    public string ModelId { get; init; } = "";
    public string Summary { get; init; } = "";
    public string Status { get; init; } = "";
    public JsonObject? Node { get; init; }
    public ModelMetadata? Meta { get; init; }
    public List<MetaPreviewRow> Rows { get; init; } = new();

    public Visibility StatusVisibility =>
        string.IsNullOrWhiteSpace(Status) ? Visibility.Collapsed : Visibility.Visible;

    public Visibility RowsVisibility =>
        Rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>字段预览表中的一行：固定展示某一来源的候选值。</summary>
public sealed class MetaPreviewRow : INotifyPropertyChanged
{
    private bool _isSelected;

    /// <summary>更新元数据弹窗使用的三参构造（不需要回写来源元数据）。</summary>
    public MetaPreviewRow(MetaFieldPlan plan, string source, bool selected)
        : this(plan, source, selected, null)
    {
    }

    public MetaPreviewRow(MetaFieldPlan plan, string source, bool selected, ModelMetadata? meta)
    {
        Plan = plan;
        Source = source;
        SelectedMeta = meta;
        _isSelected = selected;
    }

    public MetaFieldPlan Plan { get; }
    public string Source { get; }
    public ModelMetadata? SelectedMeta { get; }
    public string Key => Plan.Key;
    public string Field => Plan.Field;
    public string Current => Plan.Current;
    public string NewValue => Plan.NewValue;
    public bool HasCurrent => Plan.HasCurrent;
    public bool CanSelect => Plan.HasCandidate;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Action)));
        }
    }

    public string Action => !IsSelected ? "跳过" : HasCurrent ? "覆盖" : "填充";

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>把元数据格式化成弹窗里可读的指标卡片。</summary>
public static class MetaPresentation
{
    public static List<MetaMetric> DescribeMetrics(ModelMetadata meta)
    {
        var items = new List<MetaMetric>();
        if (!string.IsNullOrWhiteSpace(meta.Name))
            items.Add(new MetaMetric("显示名称", meta.Name));
        if (meta.ContextWindow is not null)
            items.Add(new MetaMetric("上下文窗口", meta.ContextWindow.Value.ToString("N0", CultureInfo.InvariantCulture)));
        if (meta.MaxTokens is not null)
            items.Add(new MetaMetric("最大输出", meta.MaxTokens.Value.ToString("N0", CultureInfo.InvariantCulture)));
        if (meta.Reasoning is not null)
        {
            var reasoning = "不支持";
            if (meta.Reasoning.Value)
                reasoning = meta.IsToggleOnlyReasoning ? "支持（仅开关，无档位）" : "支持";
            items.Add(new MetaMetric("推理能力", reasoning));
        }
        if (meta.ThinkingLevelMap is not null && !meta.IsToggleOnlyReasoning)
            items.Add(new MetaMetric("推理档位", ReasoningLevelMapper.Describe(meta.ThinkingLevelMap)));
        if (meta.Input is { Length: > 0 })
            items.Add(new MetaMetric("输入模态", MetaFormat.Input(meta.Input)));
        if (meta.HasCost)
        {
            items.Add(new MetaMetric(
                "成本（USD / 百万 tokens）",
                MetaFormat.Cost(meta.CostInput, meta.CostOutput, meta.CostCacheRead, meta.CostCacheWrite, " · ")));
        }
        return items;
    }
}