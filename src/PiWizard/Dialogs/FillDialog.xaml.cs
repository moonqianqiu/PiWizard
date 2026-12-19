using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using PiWizard.Core;

namespace PiWizard.Dialogs;

public partial class FillDialog : Window
{
    private sealed class CandidateItem
    {
        public MatchCandidate Candidate { get; }
        public string Display { get; }

        public CandidateItem(MatchCandidate candidate)
        {
            Candidate = candidate;
            var e = candidate.Entry;
            var namePart = e.ModelName != e.ModelId ? $" — {e.ModelName}" : "";
            Display = $"[{candidate.Reason}] {e.ProviderName} / {e.ModelId}{namePart}";
        }
    }

    private readonly string _providerId;
    private readonly JsonObject _provider;
    private readonly JsonObject _model;
    private readonly string _modelId;

    private readonly CancellationTokenSource _cts = new();
    private bool _closed;
    private ModelMetadata? _upstreamMeta;
    private List<MatchCandidate> _candidates = new();
    private bool _loaded;

    public ModelMetadata? ResultMeta { get; private set; }
    public bool ForceOverwrite { get; private set; }

    public FillDialog(string providerId, JsonObject provider, JsonObject model, string modelId)
    {
        InitializeComponent();
        _providerId = providerId;
        _provider = (JsonObject)provider.DeepClone();
        _model = (JsonObject)model.DeepClone();
        _modelId = modelId;
        TitleText.Text = $"智能填充：{modelId}（{providerId}）";
        Closed += (_, _) =>
        {
            _closed = true;
            try { _cts.Cancel(); } catch { /* 已释放则忽略 */ }
        };
        Loaded += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        ApplyButton.IsEnabled = false;
        CandidateList.IsEnabled = false;
        var ct = _cts.Token;

        try
        {
            var settings = AppSettings.Load();
            using var http = HttpClients.Create(settings.ProxyUrl);

            // ① 上游 API
            UpstreamStatus.Text = "① 上游 API 元数据：正在探测…";
            var api = J.Str(_provider, "api");
            var baseUrl = J.Str(_provider, "baseUrl");
            var keyRaw = J.Str(_provider, "apiKey");
            var headers = J.Object(_provider, "headers");

            var result = await UpstreamClient.FetchAsync(api, _providerId, baseUrl, keyRaw, headers, http, ct);
            if (_closed) return;
            if (result.Success)
            {
                var hit = result.Models.FirstOrDefault(m => string.Equals(m.Id, _modelId, StringComparison.Ordinal));
                if (hit is null)
                {
                    UpstreamStatus.Text = "① 上游 API 元数据：未找到该模型";
                }
                else if (hit.Meta is null || !hit.Meta.HasAny)
                {
                    UpstreamStatus.Text = "① 上游 API 元数据：只有 id / 名称";
                }
                else
                {
                    _upstreamMeta = hit.Meta;
                    UpstreamStatus.Text = "① 上游 API 元数据：已获取";
                    UpstreamDetail.Text = DescribeMeta(hit.Meta);
                }
            }
            else
            {
                UpstreamStatus.Text = "① 上游 API 元数据：不可用（" + result.Error + "）";
            }

            // ② models.dev（读缓存，7 天有效；需要强制刷新可去「设置」）
            CatalogStatus.Text = "② models.dev：正在读取目录…";
            var cat = await ModelsDevLoader.LoadAsync(AppPaths.ModelsDevCachePath, http, forceRefresh: false, ct);
            if (_closed) return;
            if (cat.Catalog is null)
            {
                CatalogStatus.Text = "② models.dev：" + cat.Message;
            }
            else
            {
                _candidates = ModelMatcher.Match(cat.Catalog, _modelId).ToList();
                CandidateList.ItemsSource = _candidates.Select(c => new CandidateItem(c)).ToList();
                CandidateList.IsEnabled = _candidates.Count > 0;
                if (_candidates.Count > 0)
                {
                    CandidateList.SelectedIndex = 0;
                    CatalogStatus.Text = $"② models.dev：{cat.Message}；匹配到 {_candidates.Count} 个候选";
                }
                else
                {
                    CatalogStatus.Text = $"② models.dev：{cat.Message}；没有匹配到候选";
                }
            }

            _loaded = true;
            RefreshPlan();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // 窗口已关闭，取消后续更新
        }
        catch (Exception ex)
        {
            if (_closed) return;
            _loaded = true;
            UpstreamStatus.Text = "① 上游 API 元数据：加载失败";
            CatalogStatus.Text = "② models.dev：加载失败（" + ex.Message + "）";
            ResultMeta = null;
            PlanGrid.ItemsSource = new[] { new FieldPlan("（加载失败）", "—", "—", "无法填充") };
            ApplyButton.IsEnabled = false;
        }
    }

    private void RefreshPlan()
    {
        var catalogMeta = (CandidateList.SelectedItem as CandidateItem)?.Candidate.Entry.Meta;
        var merged = _upstreamMeta is not null ? _upstreamMeta.MergeOver(catalogMeta) : catalogMeta;

        if (merged is null || !merged.HasAny)
        {
            ResultMeta = null;
            PlanGrid.ItemsSource = new[] { new FieldPlan("（没有可用元数据）", "—", "—", "无法填充") };
            ApplyButton.IsEnabled = false;
            return;
        }

        var force = ForceCheck.IsChecked == true;
        var plan = ModelMetaApplier.Plan(_model, merged, force);
        PlanGrid.ItemsSource = plan;
        ResultMeta = merged;
        ApplyButton.IsEnabled = plan.Any(p => p.Action is "填充" or "覆盖");
    }

    private static string DescribeMeta(ModelMetadata meta)
    {
        var parts = new List<string>();
        if (meta.ContextWindow is not null) parts.Add($"contextWindow={meta.ContextWindow}");
        if (meta.MaxTokens is not null) parts.Add($"maxTokens={meta.MaxTokens}");
        if (meta.Reasoning is not null) parts.Add($"reasoning={meta.Reasoning.Value.ToString().ToLowerInvariant()}");
        if (meta.Input is not null) parts.Add("input=" + string.Join("+", meta.Input));
        if (meta.HasCost) parts.Add($"cost(入/出/读缓存/写缓存)={meta.CostInput ?? 0}/{meta.CostOutput ?? 0}/{meta.CostCacheRead ?? 0}/{meta.CostCacheWrite ?? 0}");
        return string.Join("，", parts);
    }

    private void CandidateList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loaded) RefreshPlan();
    }

    private void ForceCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loaded) RefreshPlan();
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        RefreshPlan();
        if (ResultMeta is null || !ApplyButton.IsEnabled) return;
        ForceOverwrite = ForceCheck.IsChecked == true;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}