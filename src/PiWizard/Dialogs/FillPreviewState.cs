using System.Text.Json.Nodes;
using PiWizard.Core;

namespace PiWizard.Dialogs;

/// <summary>某个来源对单个字段提供的候选值（勾选时作为快照固定下来）。</summary>
public sealed record MetaSourceValue(MetaFieldPlan Plan, ModelMetadata? Meta);

/// <summary>
/// 智能填充预览状态：当前页签决定未勾选行展示哪个来源；用户主动勾选后把该行的值和来源固定下来，
/// 切换页签或 models.dev 候选时保持不变；取消勾选才释放固定。
/// </summary>
public sealed class FillPreviewState
{
    public const string SourceUpstream = "上游";
    public const string SourceCatalog = "models.dev";

    private static readonly string[] KeyOrder =
    {
        ModelMetaApplier.KeyName,
        ModelMetaApplier.KeyContextWindow,
        ModelMetaApplier.KeyMaxTokens,
        ModelMetaApplier.KeyReasoning,
        ModelMetaApplier.KeyThinkingLevelMap,
        ModelMetaApplier.KeyInput,
        ModelMetaApplier.KeyCost,
    };

    private sealed record PinnedSelection(string Source, MetaSourceValue Value);

    private readonly JsonObject _model;
    private readonly Dictionary<string, PinnedSelection> _pins = new(StringComparer.Ordinal);
    private readonly HashSet<string> _manualUnchecked = new(StringComparer.Ordinal);
    private string _activeSource = SourceUpstream;
    private string? _pendingForceSource;

    public FillPreviewState(JsonObject model) => _model = model;

    public string ActiveSource
    {
        get => _activeSource;
        set
        {
            if (_activeSource == value) return;
            _activeSource = value;
            _pendingForceSource = null;
        }
    }

    public IReadOnlyList<MetaPreviewRow> Build(ModelMetadata? upstreamMeta, ModelMetadata? catalogMeta)
    {
        var activeMeta = ActiveMeta(upstreamMeta, catalogMeta);
        if (activeMeta is not null && _pendingForceSource == ActiveSource)
        {
            PinAllActive(activeMeta);
            _pendingForceSource = null;
        }

        var activePlans = activeMeta is null
            ? new Dictionary<string, MetaFieldPlan>(StringComparer.Ordinal)
            : ModelMetaApplier.BuildFieldPlan(_model, activeMeta).ToDictionary(p => p.Key, StringComparer.Ordinal);

        var rows = new List<MetaPreviewRow>();
        foreach (var key in KeyOrder)
        {
            if (_pins.TryGetValue(key, out var pin) && pin.Value.Plan.HasCandidate)
            {
                rows.Add(new MetaPreviewRow(pin.Value.Plan, pin.Source, true, pin.Value.Meta));
                continue;
            }

            if (activePlans.TryGetValue(key, out var plan))
            {
                // 显示名称是例外：即使当前为空也不默认勾选，避免仅因名称好看就覆盖用户的选择
                var selected = key != ModelMetaApplier.KeyName
                    && !plan.HasCurrent
                    && !_manualUnchecked.Contains(UncheckedKey(ActiveSource, key));
                rows.Add(new MetaPreviewRow(plan, ActiveSource, selected, activeMeta));
            }
        }
        return rows;
    }

    /// <summary>勾选时固定当前行展示的值与来源；取消勾选时释放固定，并记住当前页该字段是手动取消的。</summary>
    public void Toggle(MetaPreviewRow row, bool isChecked)
    {
        if (isChecked)
        {
            _pins[row.Key] = new PinnedSelection(row.Source, new MetaSourceValue(row.Plan, row.SelectedMeta));
            _manualUnchecked.Remove(UncheckedKey(row.Source, row.Key));
        }
        else
        {
            _pins.Remove(row.Key);
            _manualUnchecked.Add(UncheckedKey(ActiveSource, row.Key));
        }
    }

    /// <summary>全选当前页签的字段并固定到当前来源；其它来源已固定的行保持不动。</summary>
    public void SelectAllActive(ModelMetadata? upstreamMeta, ModelMetadata? catalogMeta)
    {
        var activeMeta = ActiveMeta(upstreamMeta, catalogMeta);
        if (activeMeta is null)
        {
            // 当前来源尚未就绪（例如上游仍在加载）：记下意图，等元数据可用时再固定
            _pendingForceSource = ActiveSource;
            return;
        }

        PinAllActive(activeMeta);
        _pendingForceSource = null;
    }

    public void CancelPendingForce() => _pendingForceSource = null;

    private void PinAllActive(ModelMetadata activeMeta)
    {
        foreach (var plan in ModelMetaApplier.BuildFieldPlan(_model, activeMeta))
        {
            if (_pins.TryGetValue(plan.Key, out var existing) && existing.Source != ActiveSource)
                continue;
            _pins[plan.Key] = new PinnedSelection(ActiveSource, new MetaSourceValue(plan, activeMeta));
            _manualUnchecked.Remove(UncheckedKey(ActiveSource, plan.Key));
        }
    }

    /// <summary>取消当前来源的固定与手动取消记忆（其它来源的固定保留），让当前页恢复默认勾选空白字段。</summary>
    public void ClearActiveSourcePins()
    {
        _pendingForceSource = null;
        foreach (var key in _pins.Where(kv => kv.Value.Source == ActiveSource).Select(kv => kv.Key).ToList())
            _pins.Remove(key);
        var prefix = ActiveSource + "\u001f";
        _manualUnchecked.RemoveWhere(k => k.StartsWith(prefix, StringComparison.Ordinal));
    }

    private ModelMetadata? ActiveMeta(ModelMetadata? upstreamMeta, ModelMetadata? catalogMeta) =>
        ActiveSource == SourceUpstream ? upstreamMeta : catalogMeta;

    private static string UncheckedKey(string source, string key) => source + "\u001f" + key;
}