using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Input;
using PiWizard.Core;

namespace PiWizard.Dialogs;

public partial class OverridesDialog : Window
{
    private readonly string _providerId;
    private readonly JsonObject _provider;
    private readonly JsonObject _working;
    private readonly string _originalJson;
    private readonly ObservableCollection<ModelRow> _rows = new();

    /// <summary>点击「完成」且内容确实有变化时为 true。</summary>
    public bool Changed { get; private set; }

    public OverridesDialog(string providerId, JsonObject provider)
    {
        InitializeComponent();

        _providerId = providerId;
        _provider = provider;
        var orig = provider["modelOverrides"] as JsonObject;
        _originalJson = orig?.ToJsonString() ?? "{}";
        _working = orig is null ? new JsonObject() : (JsonObject)orig.DeepClone();

        var isBuiltin = BuiltinProviders.IsBuiltin(providerId);
        var header = isBuiltin ? "内置模型覆盖" : "模型覆盖";
        HeaderText.Text = header;
        Title = $"{header} — {providerId}";
        SubtitleText.Text = $"Provider \"{providerId}\" · 只微调内置/扩展已注册模型，不新增模型；未知 ID 会被 pi 忽略";
        SubtitleText.ToolTip = SubtitleText.Text;

        OverrideGrid.ItemsSource = _rows;
        RefreshRows();
    }

    private void RefreshRows()
    {
        _rows.Clear();
        foreach (var (key, value) in _working)
            if (value is JsonObject obj)
                _rows.Add(new ModelRow(obj, key));

        OverrideGrid.Visibility = _rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        OverrideEmpty.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CountText.Text = $"共 {_rows.Count} 条覆盖";
    }

    // ---------- 操作 ----------

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var reserved = _working.Select(kv => kv.Key).ToList();
        var dlg = new ModelEditDialog(_providerId, _provider, null, true, reserved) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultModel is null) return;

        _working[dlg.ResultId] = dlg.ResultModel;
        RefreshRows();
    }

    private void OverrideGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => EditSelected();

    private void Edit_Click(object sender, RoutedEventArgs e) => EditSelected();

    private void EditSelected()
    {
        if (OverrideGrid.SelectedItem is not ModelRow row) return;

        var reserved = _working.Select(kv => kv.Key).Where(k => k != row.Id).ToList();
        var dlg = new ModelEditDialog(_providerId, _provider, row.Node, true, reserved, row.Id) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultModel is null) return;

        var newId = dlg.ResultId;
        if (newId != row.Id)
        {
            var rebuilt = new JsonObject();
            foreach (var (k, v) in _working)
            {
                if (k == row.Id) rebuilt[newId] = dlg.ResultModel.DeepClone();
                else rebuilt[k] = v?.DeepClone();
            }
            _working.Clear();
            foreach (var (k, v) in rebuilt) _working[k] = v?.DeepClone();
        }
        else
        {
            _working[row.Id] = dlg.ResultModel.DeepClone();
        }
        RefreshRows();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var rows = OverrideGrid.SelectedItems.OfType<ModelRow>().ToList();
        if (rows.Count == 0) return;

        if (MessageBox.Show(this, $"确定删除选中的 {rows.Count} 条模型覆盖吗？", "删除确认",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

        foreach (var row in rows) _working.Remove(row.Id);
        RefreshRows();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var newJson = _working.ToJsonString();
        Changed = newJson != _originalJson;
        if (Changed)
        {
            if (_working.Count == 0) _provider.Remove("modelOverrides");
            else _provider["modelOverrides"] = _working.DeepClone();
        }
        DialogResult = true;
    }
}