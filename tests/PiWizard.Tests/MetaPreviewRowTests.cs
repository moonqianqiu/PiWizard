using System.Text.Json.Nodes;
using PiWizard.Core;
using PiWizard.Dialogs;

namespace PiWizard.Tests;

public class MetaPreviewRowTests
{
    [Fact]
    public void Row_exposes_plan_values_and_selected_meta()
    {
        var model = (JsonObject)JsonNode.Parse("""{"id":"m"}""")!;
        var meta = new ModelMetadata { ContextWindow = 200 };
        var plan = ModelMetaApplier.BuildFieldPlan(model, meta).Single();
        var row = new MetaPreviewRow(plan, "上游", false, meta);
        var changed = new List<string>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? "");

        Assert.Equal(ModelMetaApplier.KeyContextWindow, row.Key);
        Assert.Equal("上游", row.Source);
        Assert.Equal("200", row.NewValue);
        Assert.Equal("跳过", row.Action);
        Assert.True(row.CanSelect);
        Assert.Same(meta, row.SelectedMeta);

        row.IsSelected = true;
        Assert.Equal("填充", row.Action);
        Assert.Contains(nameof(MetaPreviewRow.IsSelected), changed);
        Assert.Contains(nameof(MetaPreviewRow.Action), changed);
    }

    [Fact]
    public void Toggle_only_metrics_present_toggle_hint_without_claiming_plain_support()
    {
        var meta = new ModelMetadata
        {
            Reasoning = true,
            ReasoningToggleOnly = true,
            ThinkingLevelMap = ReasoningLevelMapper.CreateToggleOnlyMap(),
        };

        var metrics = MetaPresentation.DescribeMetrics(meta);

        Assert.Contains(metrics, m => m.Label == "推理能力" && m.Value == "支持（仅开关，无档位）");
        Assert.DoesNotContain(metrics, m => m.Label == "推理档位");
    }

    [Fact]
    public void Legacy_constructor_keeps_source_and_action_without_meta()
    {
        var model = (JsonObject)JsonNode.Parse("""{"id":"m","contextWindow":100}""")!;
        var meta = new ModelMetadata { ContextWindow = 200 };
        var plan = ModelMetaApplier.BuildFieldPlan(model, meta).Single();

        var row = new MetaPreviewRow(plan, "上游", true);

        Assert.Equal("上游", row.Source);
        Assert.Equal("覆盖", row.Action);
        Assert.Null(row.SelectedMeta);
    }
}