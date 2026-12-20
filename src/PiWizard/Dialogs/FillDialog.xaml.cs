using System.ComponentModel;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using PiWizard.Core;

namespace PiWizard.Dialogs;

public partial class FillDialog : Window
{
    private sealed class CandidateItem
    {
        public MatchCandidate Candidate { get; }
        public string Display { get; }
        public string SearchText { get; }

        public CandidateItem(MatchCandidate candidate)
        {
            Candidate = candidate;
            var e = candidate.Entry;
            var namePart = e.ModelName != e.ModelId ? $" — {e.ModelName}" : "";
            Display = $"{e.ProviderName} / {e.ModelId}{namePart}";
            SearchText = $"{e.ProviderId} {e.ProviderName} {e.ModelId} {e.ModelName}";
        }

        public override string ToString() => Display;
    }

    private readonly string _providerId;
    private readonly JsonObject _provider;
    private readonly JsonObject _model;
    private readonly string _modelId;
    private readonly FillPreviewState _preview;

    private readonly CancellationTokenSource _cts = new();
    private bool _closed;
    private bool _ready;
    private bool _catalogLoading;
    private bool _catalogLoaded;
    private bool _suppressSearch;
    private bool _suppressSelection;
    private bool _suppressForce;
    private ModelMetadata? _upstreamMeta;
    private string _catalogSourceText = "";
    private string _catalogFailureText = "";
    private List<CandidateItem> _allCandidateItems = new();
    private int _visibleCandidateCount;
    private List<MetaPreviewRow> _rows = new();

    public IReadOnlyList<string> SelectedKeys { get; private set; } = Array.Empty<string>();

    public FillDialog(string providerId, JsonObject provider, JsonObject model, string modelId)
    {
        InitializeComponent();
        _providerId = providerId;
        _provider = (JsonObject)provider.DeepClone();
        _model = (JsonObject)model.DeepClone();
        _modelId = modelId;
        _preview = new FillPreviewState(_model);
        _ready = true;
        ApplyButton.IsEnabled = false;
        TitleText.Text = $"智能填充：{modelId}（{providerId}）";
        PreviewEmptyText.Text = "正在读取上游元数据…";
        PreviewEmptyText.Visibility = Visibility.Visible;
        Closed += (_, _) =>
        {
            _closed = true;
            try { _cts.Cancel(); } catch { /* 已释放则忽略 */ }
        };
        Loaded += async (_, _) => await LoadUpstreamAsync();
    }

    private void ShowUpstreamUnavailable(string tabText, string message)
    {
        _upstreamMeta = null;
        UpstreamTabButton.Content = tabText;
        UpstreamEmptyText.Text = message;
        UpstreamEmptyText.Visibility = Visibility.Visible;
        UpstreamMetrics.Visibility = Visibility.Collapsed;
    }

    private async Task LoadUpstreamAsync()
    {
        var ct = _cts.Token;
        try
        {
            var settings = AppSettings.Load();
            using var http = HttpClients.Create(settings.ProxyUrl);

            UpstreamTabButton.Content = "上游 API · 探测中…";
            UpstreamMetrics.Visibility = Visibility.Collapsed;
            UpstreamEmptyText.Text = "正在读取上游元数据…";
            UpstreamEmptyText.Visibility = Visibility.Visible;

            var api = J.Str(_provider, "api");
            var baseUrl = J.Str(_provider, "baseUrl");
            var keyRaw = J.Str(_provider, "apiKey");
            var headers = J.Object(_provider, "headers");

            var result = await UpstreamClient.FetchAsync(api, _providerId, baseUrl, keyRaw, headers, http, ct);
            if (_closed) return;
            ApplyUpstreamResult(result);
            if (_upstreamMeta is null) SetForceCheckSilently(false);
            RefreshPlan();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // 窗口已关闭，取消后续更新
        }
        catch (Exception ex)
        {
            if (_closed) return;
            ShowUpstreamUnavailable("上游 API · 加载失败", ex.Message);
            SetForceCheckSilently(false);
            RefreshPlan();
        }
    }

    private void ApplyUpstreamResult(UpstreamResult result)
    {
        if (!result.Success)
        {
            ShowUpstreamUnavailable("上游 API · 不可用", result.Error ?? "未知错误");
            return;
        }

        var hit = result.Models.FirstOrDefault(m => string.Equals(m.Id, _modelId, StringComparison.Ordinal));
        if (hit is null)
        {
            ShowUpstreamUnavailable("上游 API · 未找到", "上游列表中不包含这个模型，可以切到 models.dev 标签查找备选来源。");
            return;
        }

        var meta = hit.EffectiveMeta;
        if (meta is null)
        {
            ShowUpstreamUnavailable("上游 API · 只有 id / 名称", "上游没有提供可填充字段，可尝试 models.dev 或手动编辑。");
            return;
        }

        _upstreamMeta = meta;
        var metrics = MetaPresentation.DescribeMetrics(meta);
        UpstreamTabButton.Content = $"上游 API · 已获取（{metrics.Count} 项）";
        UpstreamMetrics.ItemsSource = metrics;
        UpstreamMetrics.Visibility = metrics.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpstreamEmptyText.Visibility = Visibility.Collapsed;
    }

    private void SourceTab_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready || UpstreamPanel is null || CatalogPanel is null) return;
        var showCatalog = ReferenceEquals(sender, CatalogTabButton);
        _preview.ActiveSource = showCatalog ? FillPreviewState.SourceCatalog : FillPreviewState.SourceUpstream;
        UpstreamPanel.Visibility = showCatalog ? Visibility.Collapsed : Visibility.Visible;
        CatalogPanel.Visibility = showCatalog ? Visibility.Visible : Visibility.Collapsed;
        SetForceCheckSilently(false);
        UpdateCatalogActionVisibility();
        if (showCatalog && !_catalogLoaded) ShowCatalogPrompt();
        if (_catalogLoaded && _allCandidateItems.Count > 0) UpdateCatalogCardTitle(_visibleCandidateCount);
        RefreshPlan();
    }

    private void ShowCatalogPrompt()
    {
        string text;
        if (!string.IsNullOrEmpty(_catalogFailureText)) text = "加载失败，请检查网络或代理后重试。";
        else if (_catalogLoading) text = "正在读取目录（首次可能需要几秒）…";
        else text = "点击右上角「查找 models.dev」加载目录喵。";

        CatalogEmptyText.Text = text;
        CatalogEmptyText.Visibility = Visibility.Visible;
    }

    private void ShowCatalogUnavailable(string message)
    {
        _catalogLoaded = false;
        _catalogFailureText = message;
        CatalogTabButton.Content = "models.dev · 不可用";
        FindCatalogButton.Content = "重试查找";
        ShowCatalogCard("models.dev 不可用", _catalogFailureText);
        CatalogSearchHost.Visibility = Visibility.Collapsed;
        CandidateList.Visibility = Visibility.Collapsed;
        ShowCatalogPrompt();
        SetForceCheckSilently(false);
        RefreshPlan();
    }

    private void UpdateCatalogActionVisibility()
    {
        var showButton = _preview.ActiveSource == FillPreviewState.SourceCatalog && !_catalogLoaded && !_catalogLoading;
        FindCatalogButton.Visibility = showButton ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowCatalogCard(string title, string subtitle)
    {
        CatalogCardTitle.Text = title;
        CatalogCardSubtitle.Text = subtitle;
        CatalogCardTitle.ToolTip = title;
        CatalogCardSubtitle.ToolTip = subtitle;
        CatalogOverviewCard.Visibility = Visibility.Visible;
    }

    private void HideCatalogCard() => CatalogOverviewCard.Visibility = Visibility.Collapsed;

    private void UpdateCatalogCardTitle(int visibleCount)
    {
        if (!_catalogLoaded || _allCandidateItems.Count == 0) return;
        var total = _allCandidateItems.Count;
        string title;
        if (_preview.ActiveSource != FillPreviewState.SourceCatalog) title = $"models.dev · {total} 个候选";
        else if (CandidateSearchBox.Text.Trim().Length > 0) title = $"筛选 {visibleCount} / {total} 个候选";
        else title = $"匹配 {total} 个候选";
        ShowCatalogCard(title, _catalogSourceText);
    }

    private async void FindCatalog_Click(object sender, RoutedEventArgs e)
    {
        if (_catalogLoading || _catalogLoaded) return;

        _catalogLoading = true;
        _catalogFailureText = "";
        FindCatalogButton.IsEnabled = false;
        FindCatalogButton.Content = "正在读取…";
        FindCatalogButton.Visibility = _preview.ActiveSource == FillPreviewState.SourceCatalog ? Visibility.Visible : Visibility.Collapsed;
        HideCatalogCard();
        CatalogTabButton.Content = "models.dev · 读取中…";
        CatalogSearchHost.Visibility = Visibility.Collapsed;
        CandidateList.Visibility = Visibility.Collapsed;
        ShowCatalogPrompt();
        var ct = _cts.Token;

        try
        {
            var settings = AppSettings.Load();
            using var http = HttpClients.Create(settings.ProxyUrl);
            var cat = await ModelsDevLoader.LoadAsync(AppPaths.ModelsDevCachePath, http, forceRefresh: false, ct);
            if (_closed) return;
            ApplyCatalog(cat);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // 窗口已关闭
        }
        catch (Exception ex)
        {
            if (_closed) return;
            ShowCatalogUnavailable("加载失败（" + ex.Message + "）");
        }
        finally
        {
            _catalogLoading = false;
            if (!_closed)
            {
                if (_catalogLoaded)
                {
                    FindCatalogButton.Content = "已查找";
                    FindCatalogButton.IsEnabled = false;
                }
                else
                {
                    FindCatalogButton.IsEnabled = true;
                    if (FindCatalogButton.Content?.ToString() == "正在读取…")
                        FindCatalogButton.Content = "查找 models.dev";
                }
                UpdateCatalogActionVisibility();
            }
        }
    }

    private void ApplyCatalog(CatalogLoadResult cat)
    {
        if (cat.Catalog is null)
        {
            ShowCatalogUnavailable(cat.Message);
            RefreshPlan();
            return;
        }

        _catalogLoaded = true;
        _catalogFailureText = "";
        _catalogSourceText = cat.Message;
        var matched = ModelMatcher.Match(cat.Catalog, _modelId).ToList();
        _allCandidateItems = matched.Select(c => new CandidateItem(c)).ToList();

        _suppressSearch = true;
        CandidateSearchBox.Text = "";
        CandidateSearchPlaceholder.Visibility = Visibility.Visible;
        _suppressSearch = false;

        if (_allCandidateItems.Count == 0)
        {
            CandidateList.ItemsSource = null;
            CandidateList.Visibility = Visibility.Collapsed;
            CatalogSearchHost.Visibility = Visibility.Collapsed;
            CatalogTabButton.Content = "models.dev · 无候选";
            CatalogEmptyText.Text = "没有匹配到候选，可以手动编辑模型，或换一个模型 ID 再试。";
            CatalogEmptyText.Visibility = Visibility.Visible;
            ShowCatalogCard("没有匹配到候选", _catalogSourceText);
            SetForceCheckSilently(false);
            RefreshPlan();
            return;
        }

        CatalogTabButton.Content = $"models.dev · {_allCandidateItems.Count} 候选";
        CatalogSearchHost.Visibility = Visibility.Visible;
        CatalogEmptyText.Visibility = Visibility.Collapsed;
        ApplyCandidateFilter("", cancelPendingForce: false);
    }

    private void CandidateSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready || _suppressSearch) return;
        CandidateSearchPlaceholder.Visibility = string.IsNullOrEmpty(CandidateSearchBox.Text)
            ? Visibility.Visible : Visibility.Collapsed;
        if (_catalogLoaded) ApplyCandidateFilter(CandidateSearchBox.Text);
    }

    private void ApplyCandidateFilter(string query, bool cancelPendingForce = true)
    {
        var q = (query ?? "").Trim();
        var filtered = q.Length == 0
            ? _allCandidateItems
            : _allCandidateItems.Where(c => c.SearchText.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        var previous = CandidateList.SelectedItem as CandidateItem;
        _suppressSelection = true;
        try
        {
            CandidateList.ItemsSource = filtered;

            if (filtered.Count == 0)
            {
                CandidateList.SelectedIndex = -1;
                CandidateList.Visibility = Visibility.Collapsed;
                CatalogEmptyText.Text = "没有匹配的候选，试试其它关键词。";
                CatalogEmptyText.Visibility = Visibility.Visible;
            }
            else
            {
                CatalogEmptyText.Visibility = Visibility.Collapsed;
                CandidateList.Visibility = Visibility.Visible;
                var idx = previous is not null ? filtered.IndexOf(previous) : -1;
                CandidateList.SelectedIndex = idx >= 0 ? idx : 0;
            }
        }
        finally
        {
            _suppressSelection = false;
        }

        _visibleCandidateCount = filtered.Count;
        UpdateCatalogCardTitle(filtered.Count);
        if (cancelPendingForce) SetForceCheckSilently(false);
        UpdateCatalogActionVisibility();
        RefreshPlan();
    }

    private void RefreshPlan()
    {
        if (!_ready || _closed) return;

        var catalogMeta = SelectedCatalogMeta();
        foreach (var old in _rows)
            old.PropertyChanged -= Row_PropertyChanged;

        _rows = _preview.Build(_upstreamMeta, catalogMeta).ToList();
        foreach (var row in _rows)
            row.PropertyChanged += Row_PropertyChanged;

        if (_rows.Count == 0)
        {
            PlanGrid.ItemsSource = null;
            PreviewEmptyText.Text = EmptyPreviewText(catalogMeta);
            PreviewEmptyText.Visibility = Visibility.Visible;
            UpdateSummary();
            return;
        }

        PlanGrid.ItemsSource = _rows;
        PreviewEmptyText.Visibility = Visibility.Collapsed;
        UpdateSummary();
    }

    private string EmptyPreviewText(ModelMetadata? catalogMeta)
    {
        if (_preview.ActiveSource == FillPreviewState.SourceCatalog)
        {
            if (!_catalogLoaded) return "先在 models.dev 页签点击「查找 models.dev」并选择候选模型喵。";
            if (catalogMeta is null) return "没有选中的 models.dev 候选，请重新搜索或选择一个候选喵。";
            return "这个候选没有可填充的字段喵。";
        }

        return _upstreamMeta is null
            ? "上游没有可更新字段。\n可以切到上方 models.dev 页签，点「查找 models.dev」手动查找候选。"
            : "没有可应用的元数据。";
    }

    private ModelMetadata? SelectedCatalogMeta()
    {
        if (!_catalogLoaded) return null;
        if (CandidateList.SelectedItem is not CandidateItem item) return null;
        var e = item.Candidate.Entry;
        var meta = e.Meta;
        if (!string.IsNullOrWhiteSpace(e.ModelName) && !string.Equals(e.ModelName, e.ModelId, StringComparison.Ordinal))
            meta = meta with { Name = e.ModelName };
        return meta;
    }

    private void Row_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MetaPreviewRow.IsSelected) || _closed || !_ready) return;
        if (sender is not MetaPreviewRow row) return;

        // 用户勾选/取消勾选：固定或释放该行的值与来源，再重建当前页预览
        _preview.Toggle(row, row.IsSelected);
        SetForceCheckSilently(false);
        Dispatcher.BeginInvoke(new Action(RefreshPlan), DispatcherPriority.Background);
    }

    private void UpdateSummary()
    {
        var selectable = _rows.Count(r => r.CanSelect);
        var selectedRows = _rows.Where(r => r.CanSelect && r.IsSelected).ToList();
        var selected = selectedRows.Count;
        var fromOther = selectedRows.Count(r => r.Source != _preview.ActiveSource);

        if (selectable == 0)
            ApplySummaryText.Text = "没有可应用的字段";
        else if (fromOther > 0)
            ApplySummaryText.Text = $"已选 {selected} / {selectable} 项（含 {fromOther} 项固定来源）";
        else
            ApplySummaryText.Text = $"已选 {selected} / {selectable} 项";
        ApplyButton.IsEnabled = selected > 0;
    }

    private List<MetaPreviewRow> SelectedRows() =>
        _rows.Where(r => r.CanSelect && r.IsSelected && r.SelectedMeta is not null).ToList();

    private void SetForceCheckSilently(bool isChecked)
    {
        if (!isChecked) _preview.CancelPendingForce();
        if (ForceCheck.IsChecked == isChecked) return;
        _suppressForce = true;
        try
        {
            ForceCheck.IsChecked = isChecked;
        }
        finally
        {
            _suppressForce = false;
        }
    }

    private void CandidateList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || _closed || _suppressSelection) return;
        SetForceCheckSilently(false);
        RefreshPlan();
    }

    private void ForceCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready || _closed || _suppressForce) return;
        if (ForceCheck.IsChecked == true)
            _preview.SelectAllActive(_upstreamMeta, SelectedCatalogMeta());
        else
            _preview.ClearActiveSourcePins();
        RefreshPlan();
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        var selected = SelectedRows();
        if (selected.Count == 0) return;
        SelectedKeys = selected.Select(r => r.Key).ToList();
        DialogResult = true;
    }

    /// <summary>把勾选字段按每行固定的来源写入模型；未勾选的字段完全不动。</summary>
    public int ApplyTo(JsonObject model)
    {
        var selected = SelectedRows();
        SelectedKeys = selected.Select(r => r.Key).ToList();

        var applied = 0;
        foreach (var row in selected)
        {
            if (row.SelectedMeta is { } meta)
                applied += ModelMetaApplier.ApplyFields(model, meta, new[] { row.Key });
        }
        return applied;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}