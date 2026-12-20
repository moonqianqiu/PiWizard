using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using PiWizard.Core;

namespace PiWizard.Dialogs;

public partial class UpstreamDialog : Window
{
    internal sealed class Row : INotifyPropertyChanged
    {
        private bool _isChecked;

        public required UpstreamModel Model { get; init; }
        public bool IsConfigured { get; init; }
        public string Display { get; init; } = "";
        public string MetaStatusText { get; init; } = "";
        public string MetaStatusKind { get; init; } = nameof(MetaCompletenessKind.None);
        public string SearchText { get; init; } = "";

        public bool CanCheck => !IsConfigured;

        public bool IsChecked
        {
            get => _isChecked;
            set
            {
                if (_isChecked == value) return;
                _isChecked = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private readonly List<Row> _rows;
    private List<Row> _visibleRows = new();
    public List<UpstreamModel> SelectedModels { get; } = new();

    public UpstreamDialog(string providerId, IReadOnlyList<UpstreamModel> models, IReadOnlyList<string> configuredIds)
    {
        InitializeComponent();
        Title = $"从上游添加模型 — {providerId}";

        var configured = new HashSet<string>(configuredIds, StringComparer.Ordinal);
        var upstreamIds = new HashSet<string>(models.Select(m => m.Id), StringComparer.Ordinal);
        var orphans = configuredIds.Where(id => !upstreamIds.Contains(id)).ToList();
        var assessments = models.Select(MetaCompleteness.Evaluate).ToList();
        var (complete, incomplete, none) = MetaCompleteness.CountByKind(assessments);

        SummaryText.Text = $"上游返回 {models.Count} 个模型（元数据完整 {complete} · 不全 {incomplete} · 无元数据 {none}）；当前已配置 {configuredIds.Count} 个";

        if (orphans.Count > 0)
        {
            OrphanBox.Visibility = Visibility.Visible;
            OrphanText.Text = $"⚠ 已配置但上游列表中没有的模型（{orphans.Count} 个）：\n" + string.Join("\n", orphans.Select(o => "  • " + o));
        }

        _rows = models.Select((m, i) =>
        {
            var assessment = assessments[i];
            var display = m.Id
                          + (string.IsNullOrWhiteSpace(m.Name) || m.Name == m.Id ? "" : $"  —  {m.Name}")
                          + (configured.Contains(m.Id) ? "   [已配置]" : "");
            return new Row
            {
                Model = m,
                IsConfigured = configured.Contains(m.Id),
                Display = display,
                MetaStatusText = assessment.StatusText,
                MetaStatusKind = assessment.KindName,
                SearchText = $"{m.Id} {m.Name} {display} {assessment.StatusText}",
            };
        }).ToList();

        foreach (var row in _rows)
            row.PropertyChanged += Row_PropertyChanged;
        ApplyFilter();
    }

    private void Row_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Row.IsChecked)) UpdateOkEnabled();
    }

    private void UpdateOkEnabled() => OkButton.IsEnabled = ShouldEnableOk(_rows);

    private void ApplyFilter()
    {
        var q = SearchBox.Text.Trim();
        var onlyUnconfigured = OnlyUnconfiguredBox.IsChecked == true;
        _visibleRows = FilterRows(_rows, q, onlyUnconfigured);
        ModelList.ItemsSource = _visibleRows;
        UpdateOkEnabled();
    }

    internal static List<Row> FilterRows(IEnumerable<Row> rows, string? query, bool onlyUnconfigured)
    {
        var q = (query ?? "").Trim();
        return rows.Where(r =>
            (!onlyUnconfigured || !r.IsConfigured) &&
            (q.Length == 0 || r.SearchText.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
    }

    internal static List<Row> SelectAllTargets(IEnumerable<Row> visibleRows) =>
        visibleRows.Where(r => r.CanCheck).ToList();

    internal static bool ShouldEnableOk(IEnumerable<Row> rows) =>
        rows.Any(r => r.CanCheck && r.IsChecked);

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || SearchBox is null || OnlyUnconfiguredBox is null) return;
        ApplyFilter();
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in UpstreamDialog.SelectAllTargets(_visibleRows)) r.IsChecked = true;
        UpdateOkEnabled();
    }

    private void ClearAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _rows) r.IsChecked = false;
        UpdateOkEnabled();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        SelectedModels.Clear();
        SelectedModels.AddRange(_rows.Where(r => r.CanCheck && r.IsChecked).Select(r => r.Model));
        DialogResult = true;
    }
}