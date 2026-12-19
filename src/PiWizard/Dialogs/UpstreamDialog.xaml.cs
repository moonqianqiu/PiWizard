using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using PiWizard.Core;

namespace PiWizard.Dialogs;

public partial class UpstreamDialog : Window
{
    private sealed class Row : INotifyPropertyChanged
    {
        private bool _isChecked;

        public required UpstreamModel Model { get; init; }
        public bool IsConfigured { get; init; }
        public string Display { get; init; } = "";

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
    public List<UpstreamModel> SelectedModels { get; } = new();

    public UpstreamDialog(string providerId, IReadOnlyList<UpstreamModel> models, IReadOnlyList<string> configuredIds)
    {
        InitializeComponent();
        Title = $"从上游获取 — {providerId}";

        var configured = new HashSet<string>(configuredIds, StringComparer.Ordinal);
        var upstreamIds = new HashSet<string>(models.Select(m => m.Id), StringComparer.Ordinal);
        var orphans = configuredIds.Where(id => !upstreamIds.Contains(id)).ToList();

        SummaryText.Text = $"上游返回 {models.Count} 个模型；当前已配置 {configuredIds.Count} 个";

        if (orphans.Count > 0)
        {
            OrphanBox.Visibility = Visibility.Visible;
            OrphanText.Text = $"⚠ 已配置但上游列表中没有的模型（{orphans.Count} 个）：\n" + string.Join("\n", orphans.Select(o => "  • " + o));
        }

        _rows = models.Select(m =>
        {
            var hasMeta = m.Meta is { HasAny: true };
            var display = m.Id
                          + (string.IsNullOrWhiteSpace(m.Name) || m.Name == m.Id ? "" : $"  —  {m.Name}")
                          + (configured.Contains(m.Id) ? "   [已配置]" : "")
                          + (hasMeta ? "   ⚡有元数据" : "");
            return new Row { Model = m, IsConfigured = configured.Contains(m.Id), Display = display };
        }).ToList();

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var q = SearchBox.Text.Trim();
        var onlyUnconfigured = OnlyUnconfiguredBox.IsChecked == true;
        var filtered = _rows.Where(r =>
            (!onlyUnconfigured || !r.IsConfigured) &&
            (q.Length == 0 || r.Display.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
        ModelList.ItemsSource = filtered;
        OkButton.IsEnabled = _rows.Any(r => r.CanCheck);
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || SearchBox is null || OnlyUnconfiguredBox is null) return;
        ApplyFilter();
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _rows.Where(r => r.CanCheck)) r.IsChecked = true;
    }

    private void ClearAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _rows) r.IsChecked = false;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        SelectedModels.Clear();
        SelectedModels.AddRange(_rows.Where(r => r.CanCheck && r.IsChecked).Select(r => r.Model));
        DialogResult = true;
    }
}