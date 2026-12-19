using System.ComponentModel;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using PiWizard.Core;

namespace PiWizard.Dialogs;

public partial class UpdateMetadataDialog : Window
{
    private readonly string _providerId;
    private readonly JsonObject _provider;
    private readonly List<(string Id, JsonObject Node)> _targets;

    private readonly CancellationTokenSource _cts = new();
    private bool _closed;
    private bool _ready;
    private List<UpdateMetaGroup> _groups = new();

    public int AppliedModels { get; private set; }
    public int AppliedFields { get; private set; }

    public UpdateMetadataDialog(string providerId, JsonObject provider, IReadOnlyList<ModelRow> rows)
    {
        InitializeComponent();
        _providerId = providerId;
        _provider = (JsonObject)provider.DeepClone();
        _targets = rows.Select(r => (r.Id, r.Node)).ToList();
        _ready = true;

        Title = $"更新元数据 — {providerId}";
        TitleText.Text = Title;
        InfoText.Text = $"将从上游 API 刷新选中的 {_targets.Count} 个模型（只使用上游元数据，不读取 models.dev；上游没有提供的字段保持原样）。";
        ApplyButton.IsEnabled = false;
        EmptyText.Text = "正在从上游获取模型列表…";
        EmptyText.Visibility = Visibility.Visible;

        Closed += (_, _) =>
        {
            _closed = true;
            try { _cts.Cancel(); } catch { /* 已释放则忽略 */ }
        };
        Loaded += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        var ct = _cts.Token;
        try
        {
            var settings = AppSettings.Load();
            using var http = HttpClients.Create(settings.ProxyUrl);

            var api = J.Str(_provider, "api");
            var baseUrl = J.Str(_provider, "baseUrl");
            var keyRaw = J.Str(_provider, "apiKey");
            var headers = J.Object(_provider, "headers");

            var result = await UpstreamClient.FetchAsync(api, _providerId, baseUrl, keyRaw, headers, http, ct);
            if (_closed) return;
            ApplyResult(result);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // 窗口已关闭
        }
        catch (Exception ex)
        {
            if (_closed) return;
            ShowFatal("无法从上游获取元数据：" + ex.Message);
        }
    }

    private void ApplyResult(UpstreamResult result)
    {
        if (!result.Success)
        {
            ShowFatal("上游探测失败：" + (result.Error ?? "未知错误"));
            return;
        }

        var byId = new Dictionary<string, UpstreamModel>(StringComparer.Ordinal);
        foreach (var model in result.Models) byId.TryAdd(model.Id, model);

        var groups = new List<UpdateMetaGroup>();
        var matched = 0;
        var force = ForceCheck.IsChecked == true;

        foreach (var (id, node) in _targets)
        {
            if (!byId.TryGetValue(id, out var hit))
            {
                groups.Add(EmptyGroup(id, node, "上游未找到", "该模型不在上游返回的列表中，现有配置保持不变。"));
                continue;
            }

            var meta = hit.EffectiveMeta;
            if (meta is null)
            {
                groups.Add(EmptyGroup(id, node, "无可更新字段", "上游只返回了模型 id / 名称。"));
                continue;
            }

            var plans = ModelMetaApplier.BuildFieldPlan(node, meta);
            if (plans.Count == 0)
            {
                groups.Add(EmptyGroup(id, node, "无可更新字段", "上游返回的元数据没有可写入的字段，现有配置保持不变。"));
                continue;
            }

            var previewRows = plans.Select(plan =>
            {
                var row = new MetaPreviewRow(plan, "上游", force || IsDefaultChecked(plan));
                row.PropertyChanged += Row_PropertyChanged;
                return row;
            }).ToList();

            matched++;
            groups.Add(new UpdateMetaGroup
            {
                ModelId = id,
                Summary = $"上游提供 {previewRows.Count} 项",
                Node = node,
                Meta = meta,
                Rows = previewRows,
            });
        }

        _groups = groups;
        GroupsHost.ItemsSource = groups;
        EmptyText.Visibility = Visibility.Collapsed;

        InfoText.Text = $"上游返回 {result.Models.Count} 个模型；选中 {_targets.Count} 个，其中 {matched} 个有可更新字段（只展示上游实际提供的字段）。";
        UpdateSummary();
    }

    private static UpdateMetaGroup EmptyGroup(string id, JsonObject node, string summary, string status) => new()
    {
        ModelId = id,
        Node = node,
        Summary = summary,
        Status = status,
    };

    private void ShowFatal(string message)
    {
        _groups = new List<UpdateMetaGroup>();
        GroupsHost.ItemsSource = null;
        InfoText.Text = "无法从上游获取元数据，未修改任何模型。";
        EmptyText.Text = message;
        EmptyText.Visibility = Visibility.Visible;
        UpdateSummary();
    }

    private void Row_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MetaPreviewRow.IsSelected)) UpdateSummary();
    }

    private void UpdateSummary()
    {
        var all = _groups.SelectMany(g => g.Rows).Where(r => r.CanSelect).ToList();
        var selected = all.Count(r => r.IsSelected);
        ApplySummaryText.Text = all.Count == 0 ? "没有可更新的字段" : $"已选 {selected} / {all.Count} 项";
        ApplyButton.IsEnabled = selected > 0;
    }

    private void ForceCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready || _closed) return;
        var force = ForceCheck.IsChecked == true;
        foreach (var row in _groups.SelectMany(g => g.Rows))
            row.IsSelected = force || IsDefaultChecked(row.Plan);
        UpdateSummary();
    }

    // 显示名称即使当前为空也不默认勾选；勾选「覆盖已有值」全选时仍可手动选中它
    private static bool IsDefaultChecked(MetaFieldPlan plan) =>
        !plan.HasCurrent && plan.Key != ModelMetaApplier.KeyName;

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        AppliedModels = 0;
        AppliedFields = 0;

        foreach (var group in _groups)
        {
            if (group.Node is null || group.Meta is null) continue;
            var keys = group.Rows.Where(r => r.CanSelect && r.IsSelected).Select(r => r.Key).ToList();
            if (keys.Count == 0) continue;

            var applied = ModelMetaApplier.ApplyFields(group.Node, group.Meta, keys);
            if (applied == 0) continue;
            AppliedFields += applied;
            AppliedModels++;
        }

        if (AppliedFields == 0) return;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}