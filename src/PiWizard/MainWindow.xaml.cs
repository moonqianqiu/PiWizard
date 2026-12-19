using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Microsoft.Win32;
using PiWizard.Core;
using PiWizard.Dialogs;

namespace PiWizard;

public partial class MainWindow : Window
{
    private AppSettings _settings = new();
    private ModelsDocument? _doc;
    private string _configDir = "";
    private string _filePath = "";
    private bool _dirty;
    private bool _suppressSelection;

    private readonly ObservableCollection<ProviderRow> _providerRows = new();
    private readonly ObservableCollection<ModelRow> _modelRows = new();
    private readonly ObservableCollection<ModelRow> _overrideRows = new();
    private readonly ICollectionView _providerView;
    private string _providerFilter = "";

    private SnapshotManager Snapshots => new(AppPaths.SnapshotDir);

    public MainWindow()
    {
        InitializeComponent();

        // 屏幕工作区不够大时自动收缩，避免窗口超出屏幕
        var workArea = SystemParameters.WorkArea;
        if (Width > workArea.Width - 20) Width = Math.Max(MinWidth, workArea.Width - 20);
        if (Height > workArea.Height - 20) Height = Math.Max(MinHeight, workArea.Height - 20);

        _providerView = CollectionViewSource.GetDefaultView(_providerRows);
        _providerView.Filter = o => o is ProviderRow r &&
            (_providerFilter.Length == 0 || r.Id.Contains(_providerFilter, StringComparison.OrdinalIgnoreCase));
        ProviderList.ItemsSource = _providerView;
        ModelGrid.ItemsSource = _modelRows;
        OverrideGrid.ItemsSource = _overrideRows;
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
    }

    // ---------- 启动 / 加载 ----------

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _settings = AppSettings.Load();
        App.ApplyTheme(_settings.Theme);

        var startDir = !string.IsNullOrWhiteSpace(_settings.ConfigDirectory)
            ? _settings.ConfigDirectory!
            : AppPaths.DefaultPiAgentDir;

        if (File.Exists(Path.Combine(startDir, AppPaths.ModelsFileName)) && TryLoadDir(startDir))
        {
            SetStatus($"已加载：{_filePath}");
            return;
        }

        // 目标目录还没有 models.json：给一个空白文档（点保存后才真正写入）
        _configDir = Directory.Exists(startDir) ? startDir : AppPaths.DefaultPiAgentDir;
        _filePath = Path.Combine(_configDir, AppPaths.ModelsFileName);
        _doc = ModelsDocument.CreateEmpty();
        _dirty = false;
        RefreshAll();
        SetStatus(Directory.Exists(_configDir)
            ? "该目录下还没有 models.json，已新建空白文档（点击「保存」后写入）"
            : "未找到 pi 配置目录，请点击左上角「配置目录」选择（默认 %USERPROFILE%\\.pi\\agent）");
    }

    private bool TryLoadDir(string dir, bool createIfMissing = false)
    {
        var path = Path.Combine(dir, AppPaths.ModelsFileName);
        if (!File.Exists(path))
        {
            if (!createIfMissing) return false;
            _doc = ModelsDocument.CreateEmpty();
            _dirty = false;
        }
        else
        {
            try
            {
                _doc = ModelsDocument.Load(path);
                _dirty = false;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "加载失败", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }

        _configDir = dir;
        _filePath = path;
        _settings.ConfigDirectory = dir;
        _settings.Save();
        RefreshAll();
        return true;
    }

    private bool ConfirmDiscardIfDirty()
    {
        if (!_dirty) return true;
        var r = MessageBox.Show(this, "当前有未保存的更改，要先保存吗？", "PiWizard",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (r == MessageBoxResult.Cancel) return false;
        if (r == MessageBoxResult.Yes) return TrySave();
        return true;
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!ConfirmDiscardIfDirty()) e.Cancel = true;
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            e.Handled = true;
            TrySave();
        }
    }

    // ---------- 刷新界面 ----------

    private void RefreshAll(string? selectProviderId = null)
    {
        var prev = selectProviderId ?? CurrentProviderId;

        _suppressSelection = true;
        _providerRows.Clear();
        if (_doc is not null)
        {
            foreach (var (pid, pnode) in _doc.Providers)
            {
                if (pnode is not JsonObject prov) continue;
                _providerRows.Add(new ProviderRow
                {
                    Id = pid,
                    IsBuiltin = BuiltinProviders.IsBuiltin(pid),
                    ModelCount = (prov["models"] as JsonArray)?.Count ?? 0,
                    OverrideCount = (prov["modelOverrides"] as JsonObject)?.Count ?? 0,
                });
            }
        }
        _suppressSelection = false;
        ProviderCountText.Text = _providerRows.Count.ToString();

        if (_providerRows.Count == 0)
        {
            ProviderList.SelectedItem = null;
            RefreshDetail();
            UpdateProviderEmptyState();
            return;
        }

        var target = _providerRows.FirstOrDefault(p => p.Id == prev) ?? _providerRows[0];
        if (!_providerView.Contains(target))
            target = _providerView.Cast<ProviderRow>().FirstOrDefault()!;
        ProviderList.SelectedItem = target;
        RefreshDetail();
        UpdateProviderEmptyState();
    }

    private void ProviderSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsInitialized) return;
        _providerFilter = ProviderSearch.Text.Trim();
        _providerView.Refresh();
        UpdateProviderEmptyState();

        var current = ProviderList.SelectedItem as ProviderRow;
        if (current is null || !_providerView.Contains(current))
            ProviderList.SelectedItem = _providerView.Cast<ProviderRow>().FirstOrDefault();
        RefreshDetail();
    }

    private void UpdateProviderEmptyState()
    {
        ProviderEmpty.Visibility = _providerView.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        if (_providerRows.Count == 0)
        {
            ProviderEmptyTitle.Text = "还没有 Provider";
            ProviderEmptyHint.Text = "点击下方按钮新建一个";
        }
        else
        {
            ProviderEmptyTitle.Text = "没有匹配的 Provider";
            ProviderEmptyHint.Text = "换个关键词试试";
        }
    }

    private string? CurrentProviderId => (ProviderList.SelectedItem as ProviderRow)?.Id;

    private JsonObject? CurrentProvider =>
        _doc is not null && CurrentProviderId is not null ? ModelsDocument.GetProvider(_doc.Root, CurrentProviderId) : null;

    private void ProviderList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection) return;
        RefreshDetail();
    }

    private void RefreshDetail()
    {
        _modelRows.Clear();
        _overrideRows.Clear();

        var pid = CurrentProviderId;
        var prov = CurrentProvider;

        if (pid is null || prov is null)
        {
            ProviderTitle.Text = "未选择 Provider";
            BuiltinBadge.Visibility = Visibility.Collapsed;
            SummaryPanel.Visibility = Visibility.Collapsed;
            ProviderHint.Text = _doc is null ? "" : _providerRows.Count == 0
                ? "在左侧点击「新建 Provider」开始添加。"
                : "在左侧选择一个 Provider 查看或编辑。";
            ProviderHint.Visibility = ProviderHint.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            StatModels.Text = "0";
            StatOverrides.Text = "0";
            StatApi.Text = "—";
            StatKey.Text = "—";
            StatApi.ToolTip = null;
            StatKey.ToolTip = null;
            OverrideTab.Visibility = Visibility.Collapsed;
            RightTabs.SelectedIndex = 0;
            UpdateEmptyStates();
            UpdateChrome();
            return;
        }

        ProviderTitle.Text = pid;
        ProviderHint.Visibility = Visibility.Collapsed;
        SummaryPanel.Visibility = Visibility.Visible;
        var isBuiltin = BuiltinProviders.IsBuiltin(pid);
        BuiltinBadge.Visibility = isBuiltin ? Visibility.Visible : Visibility.Collapsed;

        var api = J.Str(prov, "api") ?? "未设置";
        var baseUrl = J.Str(prov, "baseUrl") ?? "默认";
        var key = SecretResolver.Describe(J.Str(prov, "apiKey"));
        var mc = (prov["models"] as JsonArray)?.Count ?? 0;
        var oc = (prov["modelOverrides"] as JsonObject)?.Count ?? 0;

        // 自定义 Provider 只用 models；「内置模型覆盖」仅对内置 Provider 有意义（若文件里已有覆盖数据也保留显示）
        var showOverrides = isBuiltin || oc > 0;
        OverrideTab.Visibility = showOverrides ? Visibility.Visible : Visibility.Collapsed;
        if (!showOverrides && RightTabs.SelectedIndex == 1) RightTabs.SelectedIndex = 0;

        SummaryApiText.Text = "api · " + api;
        SummaryBaseUrlText.Text = "baseUrl · " + baseUrl;
        SummaryKeyText.Text = "key · " + key;
        SummaryBaseUrlText.ToolTip = baseUrl;
        StatModels.Text = mc.ToString();
        StatOverrides.Text = oc.ToString();
        StatApi.Text = api;
        StatApi.ToolTip = "api: " + api;
        StatKey.Text = key;
        StatKey.ToolTip = "apiKey: " + key;

        if (prov["models"] is JsonArray arr)
            foreach (var n in arr)
                if (n is JsonObject mo) _modelRows.Add(new ModelRow(mo));

        if (prov["modelOverrides"] is JsonObject ov)
            foreach (var (k, v) in ov)
                if (v is JsonObject mo) _overrideRows.Add(new ModelRow(mo, k));

        UpdateEmptyStates();
        UpdateChrome();
    }

    private void UpdateEmptyStates()
    {
        ModelGrid.Visibility = _modelRows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ModelEmpty.Visibility = _modelRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        OverrideGrid.Visibility = _overrideRows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        OverrideEmpty.Visibility = _overrideRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateChrome()
    {
        DirtyText.Visibility = _dirty ? Visibility.Visible : Visibility.Collapsed;
        FileNameText.Text = AppPaths.ModelsFileName;
        FilePathText.Text = string.IsNullOrEmpty(_configDir) ? "未选择配置目录" : _configDir;
        FilePathText.ToolTip = string.IsNullOrEmpty(_configDir)
            ? null
            : Path.Combine(_configDir, AppPaths.ModelsFileName);
        Title = (_dirty ? "● " : "") + "PiWizard — " + FilePathText.Text;
    }

    private void MarkDirty()
    {
        _dirty = true;
        UpdateChrome();
    }

    private void SetStatus(string text) => StatusText.Text = text;

    // ---------- 顶部工具栏 ----------

    private void PickConfigDir_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscardIfDirty()) return;

        var initialDir = Directory.Exists(_configDir) ? _configDir
            : Directory.Exists(AppPaths.DefaultPiAgentDir) ? AppPaths.DefaultPiAgentDir
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var dlg = new OpenFolderDialog
        {
            Title = "选择 pi 的 agent 配置目录（包含 models.json）",
            InitialDirectory = initialDir,
        };
        if (dlg.ShowDialog(this) != true) return;

        var dir = dlg.FolderName;
        if (TryLoadDir(dir)) { SetStatus($"已加载：{_filePath}"); return; }

        var modelPath = Path.Combine(dir, AppPaths.ModelsFileName);
        if (!File.Exists(modelPath))
        {
            if (MessageBox.Show(this, $"所选目录下没有 {AppPaths.ModelsFileName}，是否在该目录新建一个空白 models.json？",
                    "PiWizard", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            TryLoadDir(dir, createIfMissing: true);
            SetStatus($"已新建空白文档：{_filePath}（点击「保存」后写入）");
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e) => TrySave();

    private bool TrySave()
    {
        if (_doc is null) return false;

        var issues = ModelsValidator.Validate(_doc.Root);
        var errors = issues.Where(i => i.IsError).ToList();
        var warnings = issues.Where(i => !i.IsError).ToList();

        if (errors.Count > 0)
        {
            MessageBox.Show(this, "校验未通过，无法保存：\n\n" + JoinIssues(errors), "校验失败",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }

        if (warnings.Count > 0)
        {
            if (MessageBox.Show(this, "保存前有以下提醒：\n\n" + JoinIssues(warnings) + "\n\n仍要保存吗？", "PiWizard",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return false;
        }

        string? snap = null;
        if (_settings.SnapshotCount > 0 && File.Exists(_filePath))
        {
            try
            {
                snap = Snapshots.CreateSnapshot(_filePath);
                Snapshots.Rotate(_settings.SnapshotCount);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "创建快照失败（保存仍会继续）：" + ex.Message, "PiWizard",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        try
        {
            _doc.Save(_filePath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "保存失败：" + ex.Message, "PiWizard", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }

        _dirty = false;
        UpdateChrome();
        SetStatus(snap is null ? $"已保存：{_filePath}" : $"已保存：{_filePath}（快照 {Path.GetFileName(snap)}）");
        return true;
    }

    private static string JoinIssues(List<ValidationIssue> issues)
    {
        var lines = issues.Take(15).Select(i => (i.IsError ? "✖ " : "⚠ ") + i.Message).ToList();
        if (issues.Count > 15) lines.Add($"…还有 {issues.Count - 15} 条");
        return string.Join("\n", lines);
    }

    private void Snapshots_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SnapshotsDialog(_filePath, _settings.SnapshotCount) { Owner = this };
        dlg.ShowDialog();
        if (!dlg.Restored) return;

        try
        {
            _doc = ModelsDocument.Load(_filePath);
            _dirty = false;
            RefreshAll();
            SetStatus("已回滚并重新加载");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "回滚后重新加载失败：" + ex.Message, "PiWizard", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SettingsDialog(_settings) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        _settings = dlg.Result;
        _settings.Save();
        App.ApplyTheme(_settings.Theme);
        SetStatus("设置已保存");
    }

    // ---------- Provider 操作 ----------

    private void AddProvider_Click(object sender, RoutedEventArgs e)
    {
        if (_doc is null) return;
        var dlg = new ProviderEditDialog(null, null, _doc.Providers.Select(kv => kv.Key)) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultProvider is null) return;

        _doc.Providers[dlg.ProviderId] = dlg.ResultProvider;
        MarkDirty();
        RefreshAll(dlg.ProviderId);
        SetStatus($"已添加 Provider \"{dlg.ProviderId}\"（记得点保存）");
    }

    private void EditProvider_Click(object sender, RoutedEventArgs e)
    {
        var pid = CurrentProviderId;
        var prov = CurrentProvider;
        if (_doc is null || pid is null || prov is null) return;

        var others = _doc.Providers.Select(kv => kv.Key).Where(k => k != pid).ToList();
        var dlg = new ProviderEditDialog(pid, prov, others) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultProvider is null) return;

        var newId = dlg.ProviderId;
        if (newId != pid)
        {
            var rebuilt = new JsonObject();
            foreach (var (k, v) in _doc.Providers)
            {
                if (k == pid) rebuilt[newId] = dlg.ResultProvider.DeepClone();
                else rebuilt[k] = v?.DeepClone();
            }
            _doc.Root["providers"] = rebuilt;
        }
        else
        {
            _doc.Providers[newId] = dlg.ResultProvider.DeepClone();
        }

        MarkDirty();
        RefreshAll(newId);
        SetStatus($"已更新 Provider \"{newId}\"（记得点保存）");
    }

    private void DeleteProvider_Click(object sender, RoutedEventArgs e)
    {
        var pid = CurrentProviderId;
        if (_doc is null || pid is null) return;
        if (MessageBox.Show(this, $"确定删除 Provider \"{pid}\" 及其下的所有模型和覆盖吗？", "删除确认",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

        _doc.Providers.Remove(pid);
        MarkDirty();
        RefreshAll();
        SetStatus($"已删除 Provider \"{pid}\"（记得点保存）");
    }

    // ---------- 模型操作 ----------

    private void AddModel_Click(object sender, RoutedEventArgs e)
    {
        var pid = CurrentProviderId;
        var prov = CurrentProvider;
        if (pid is null || prov is null) return;

        var reserved = (prov["models"] as JsonArray)?.OfType<JsonObject>()
            .Select(m => J.Str(m, "id")).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!) ?? Enumerable.Empty<string>();

        var dlg = new ModelEditDialog(pid, prov, null, false, reserved) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultModel is null) return;

        if (prov["models"] is not JsonArray arr)
        {
            arr = new JsonArray();
            prov["models"] = arr;
        }
        arr.Add(dlg.ResultModel);
        MarkDirty();
        RefreshAll(pid);
        SetStatus($"已添加模型 \"{dlg.ResultId}\"（记得点保存）");
    }

    private void ModelGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => EditModel(ModelGrid.SelectedItem as ModelRow);

    private void EditModel(ModelRow? row)
    {
        var pid = CurrentProviderId;
        var prov = CurrentProvider;
        if (row is null || pid is null || prov is null || prov["models"] is not JsonArray arr) return;

        var idx = -1;
        for (var i = 0; i < arr.Count; i++)
            if (ReferenceEquals(arr[i], row.Node)) { idx = i; break; }
        if (idx < 0) return;

        var reserved = arr.OfType<JsonObject>().Where(m => !ReferenceEquals(m, row.Node))
            .Select(m => J.Str(m, "id")).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!);

        var dlg = new ModelEditDialog(pid, prov, row.Node, false, reserved) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultModel is null) return;

        arr[idx] = dlg.ResultModel;
        MarkDirty();
        RefreshAll(pid);
        SetStatus($"已更新模型 \"{dlg.ResultId}\"（记得点保存）");
    }

    private void DeleteModels_Click(object sender, RoutedEventArgs e)
    {
        var pid = CurrentProviderId;
        var prov = CurrentProvider;
        if (pid is null || prov is null || prov["models"] is not JsonArray arr) return;

        var rows = ModelGrid.SelectedItems.OfType<ModelRow>().ToList();
        if (rows.Count == 0) return;
        if (MessageBox.Show(this, $"确定删除选中的 {rows.Count} 个模型吗？", "删除确认",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

        var indices = new List<int>();
        foreach (var row in rows)
            for (var i = 0; i < arr.Count; i++)
                if (ReferenceEquals(arr[i], row.Node)) { indices.Add(i); break; }

        foreach (var i in indices.Distinct().OrderByDescending(i => i))
            arr.RemoveAt(i);

        MarkDirty();
        RefreshAll(pid);
        SetStatus($"已删除 {indices.Count} 个模型（记得点保存）");
    }

    private async void FetchUpstream_Click(object sender, RoutedEventArgs e)
    {
        var pid = CurrentProviderId;
        var prov = CurrentProvider;
        if (pid is null || prov is null) return;

        var api = J.Str(prov, "api");
        var baseUrl = J.Str(prov, "baseUrl");
        var keyRaw = J.Str(prov, "apiKey");
        var headers = J.Object(prov, "headers");

        Mouse.OverrideCursor = Cursors.Wait;
        SetStatus($"正在从上游拉取 \"{pid}\" 的模型列表…");
        UpstreamResult result;
        try
        {
            using var http = HttpClients.Create(_settings.ProxyUrl);
            result = await UpstreamClient.FetchAsync(api, pid, baseUrl, keyRaw, headers, http);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }

        if (!result.Success)
        {
            SetStatus("上游探测失败：" + result.Error);
            MessageBox.Show(this, "上游探测失败：\n\n" + result.Error, "从上游获取", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var live = ModelsDocument.GetProvider(_doc!.Root, pid);
        if (live is null) return;

        var configured = (live["models"] as JsonArray)?.OfType<JsonObject>()
            .Select(m => J.Str(m, "id")).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!).ToList()
            ?? new List<string>();

        var dlg = new UpstreamDialog(pid, result.Models, configured) { Owner = this };
        if (dlg.ShowDialog() != true)
        {
            SetStatus($"上游返回 {result.Models.Count} 个模型（未修改）");
            return;
        }

        var selected = dlg.SelectedModels;
        if (selected.Count == 0)
        {
            SetStatus("未选择任何模型");
            return;
        }

        if (live["models"] is not JsonArray arr)
        {
            arr = new JsonArray();
            live["models"] = arr;
        }

        foreach (var m in selected)
        {
            var node = new JsonObject { ["id"] = m.Id };
            if (!string.IsNullOrWhiteSpace(m.Name) && m.Name != m.Id) node["name"] = m.Name;
            if (m.Meta is not null) ModelMetaApplier.Apply(node, m.Meta, false);
            arr.Add(node);
        }

        MarkDirty();
        RefreshAll(pid);
        SetStatus($"已从上游添加 {selected.Count} 个模型（上游共 {result.Models.Count} 个，原已配置 {configured.Count} 个）");
    }

    private void SmartFill_Click(object sender, RoutedEventArgs e)
    {
        var pid = CurrentProviderId;
        var prov = CurrentProvider;
        if (pid is null || prov is null) return;

        var selected = ModelGrid.SelectedItems.OfType<ModelRow>().ToList();
        if (selected.Count != 1)
        {
            MessageBox.Show(this, "请先在模型列表里选中 1 个模型。", "智能填充", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var row = selected[0];
        var dlg = new FillDialog(pid, prov, row.Node, row.Id) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultMeta is null) return;

        ModelMetaApplier.Apply(row.Node, dlg.ResultMeta, dlg.ForceOverwrite);
        MarkDirty();
        RefreshAll(pid);
        SetStatus($"已为 \"{row.Id}\" 填充元数据（{(dlg.ForceOverwrite ? "强制覆盖" : "只补空白字段")}）");
    }

    // ---------- 内置模型覆盖（modelOverrides）----------

    private void AddOverride_Click(object sender, RoutedEventArgs e)
    {
        var pid = CurrentProviderId;
        var prov = CurrentProvider;
        if (pid is null || prov is null) return;

        var reserved = (prov["modelOverrides"] as JsonObject)?.Select(kv => kv.Key) ?? Enumerable.Empty<string>();
        var dlg = new ModelEditDialog(pid, prov, null, true, reserved) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultModel is null) return;

        if (prov["modelOverrides"] is not JsonObject ov)
        {
            ov = new JsonObject();
            prov["modelOverrides"] = ov;
        }
        ov[dlg.ResultId] = dlg.ResultModel;
        MarkDirty();
        RefreshAll(pid);
        SetStatus($"已添加内置模型覆盖 \"{dlg.ResultId}\"（记得点保存）");
    }

    private void OverrideGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => EditOverride(OverrideGrid.SelectedItem as ModelRow);

    private void EditOverride_Click(object sender, RoutedEventArgs e) => EditOverride(OverrideGrid.SelectedItem as ModelRow);

    private void EditOverride(ModelRow? row)
    {
        var pid = CurrentProviderId;
        var prov = CurrentProvider;
        if (row is null || pid is null || prov is null || prov["modelOverrides"] is not JsonObject ov) return;

        var reserved = ov.Select(kv => kv.Key).Where(k => k != row.Id);
        var dlg = new ModelEditDialog(pid, prov, row.Node, true, reserved, row.Id) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultModel is null) return;

        var newId = dlg.ResultId;
        if (newId != row.Id)
        {
            var rebuilt = new JsonObject();
            foreach (var (k, v) in ov)
            {
                if (k == row.Id) rebuilt[newId] = dlg.ResultModel.DeepClone();
                else rebuilt[k] = v?.DeepClone();
            }
            prov["modelOverrides"] = rebuilt;
        }
        else
        {
            ov[row.Id] = dlg.ResultModel.DeepClone();
        }

        MarkDirty();
        RefreshAll(pid);
        SetStatus($"已更新内置模型覆盖 \"{newId}\"（记得点保存）");
    }

    private void DeleteOverrides_Click(object sender, RoutedEventArgs e)
    {
        var pid = CurrentProviderId;
        var prov = CurrentProvider;
        if (pid is null || prov is null || prov["modelOverrides"] is not JsonObject ov) return;

        var rows = OverrideGrid.SelectedItems.OfType<ModelRow>().ToList();
        if (rows.Count == 0) return;
        if (MessageBox.Show(this, $"确定删除选中的 {rows.Count} 条内置模型覆盖吗？", "删除确认",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

        foreach (var row in rows) ov.Remove(row.Id);
        MarkDirty();
        RefreshAll(pid);
        SetStatus($"已删除 {rows.Count} 条内置模型覆盖（记得点保存）");
    }
}