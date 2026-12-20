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
    private bool _fetchingUpstream;

    private readonly ObservableCollection<ProviderRow> _providerRows = new();
    private readonly ObservableCollection<ModelRow> _modelRows = new();
    private readonly ICollectionView _providerView;
    private string _providerFilter = "";

    private SnapshotManager Snapshots => new(AppPaths.SnapshotDir, _configDir);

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
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
    }

    // ---------- 启动 / 加载 ----------

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _settings = AppSettings.Load();
        App.ApplyTheme(_settings.Theme);

        var outcome = ModelsWorkspace.ResolveStartup(_settings.ConfigDirectory, AppPaths.DefaultPiAgentDir);
        _configDir = outcome.ConfigDir;
        _filePath = outcome.FilePath;
        _doc = outcome.Document;
        _dirty = false;

        if (outcome.State == ModelsLoadState.Loaded)
        {
            var persistedDir = ModelsWorkspace.ResolvePersistedConfigDirectory(_settings.ConfigDirectory, outcome.ConfigDir);
            if (!string.Equals(persistedDir, _settings.ConfigDirectory, StringComparison.Ordinal))
            {
                _settings.ConfigDirectory = persistedDir;
                _settings.Save();
            }
            RefreshAll();
            SetStatus($"已加载：{_filePath}");
            return;
        }

        if (outcome.State == ModelsLoadState.Failed)
        {
            RefreshAll();
            SetStatus($"加载失败：{outcome.Error}（请修复 models.json 或重新选择配置目录）");
            MessageDialog.Show(this,
                "models.json 加载失败：\n\n" + outcome.Error + "\n\n为避免覆盖原文件，已停止加载；请修复文件或重新选择配置目录。",
                "加载失败", MessageKind.Error);
            return;
        }

        // 目标目录还没有 models.json：给一个空白文档（点保存后才真正写入）
        RefreshAll();
        SetStatus(Directory.Exists(_configDir)
            ? "该目录下还没有 models.json，已新建空白文档（点击「保存」后写入）"
            : "未找到 pi 配置目录，请点击左上角「配置目录」选择（默认 %USERPROFILE%\\.pi\\agent）");
    }

    private bool TryLoadDir(string dir, bool createIfMissing = false)
    {
        var outcome = ModelsWorkspace.LoadDirectory(dir);
        if (outcome.State == ModelsLoadState.Failed)
        {
            SetStatus($"加载失败：{outcome.Error}");
            MessageDialog.Show(this,
                "models.json 加载失败：\n\n" + outcome.Error + "\n\n为避免覆盖原文件，未加载该文件。",
                "加载失败", MessageKind.Error);
            return false;
        }

        if (outcome.State == ModelsLoadState.Missing)
        {
            if (!createIfMissing) return false;
            _doc = ModelsDocument.CreateEmpty();
        }
        else
        {
            _doc = outcome.Document;
        }

        _configDir = dir;
        _filePath = outcome.FilePath;
        _dirty = false;
        _settings.ConfigDirectory = dir;
        if (!_settings.TrySave(out var settingsError))
        {
            MessageDialog.Show(this,
                "已切换配置目录，但写入 settings.json 失败，下次启动可能不会记住该目录：\n\n" + settingsError,
                "设置保存失败", MessageKind.Warning);
        }
        RefreshAll();
        return true;
    }

    private bool ConfirmDiscardIfDirty()
    {
        if (!_dirty) return true;
        var r = MessageDialog.AskSave(this, "当前有未保存的更改，要先保存吗？");
        if (r == SavePromptResult.Cancel) return false;
        if (r == SavePromptResult.Save) return TrySave();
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
        if (_doc is null)
        {
            ProviderEmptyTitle.Text = "配置加载失败";
            ProviderEmptyHint.Text = "请修复 models.json 或重新选择目录";
        }
        else if (_providerRows.Count == 0)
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

        var pid = CurrentProviderId;
        var prov = CurrentProvider;

        if (pid is null || prov is null)
        {
            // 未选中 Provider：右侧只保留干净的空状态，不显示统计卡 / 工具栏 / 空表格
            ProviderHeader.Visibility = Visibility.Collapsed;
            StatsPanel.Visibility = Visibility.Collapsed;
            RightContent.Visibility = Visibility.Collapsed;
            RightEmptyPanel.Visibility = Visibility.Visible;

            var hasAny = _providerRows.Count > 0;
            if (_doc is null)
            {
                ShowRightEmptyState("\uE783", "SystemFillColorCriticalBackgroundBrush", "SystemFillColorCriticalBrush",
                    "配置加载失败", "无法读取 models.json，请修复文件或重新选择配置目录");
            }
            else if (!hasAny)
            {
                // 欢迎引导：不重复放“新建 Provider”按钮，统一指向左下角主按钮
                ShowRightEmptyState("\uE945", "AccentFillColorDefaultBrush", "TextOnAccentFillColorPrimaryBrush",
                    "欢迎使用 PiWizard", "还没有 Provider，点击左下角「新建 Provider」开始配置");
            }
            else if (_providerView.IsEmpty)
            {
                ShowRightEmptyState("\uE721", "ChipBackgroundBrush", "TextFillColorSecondaryBrush",
                    "没有匹配的 Provider", "换个关键词，或清空左侧搜索框");
            }
            else
            {
                ShowRightEmptyState("\uE8B7", "ChipBackgroundBrush", "TextFillColorSecondaryBrush",
                    "未选择 Provider", "在左侧选择一个 Provider 查看或编辑");
            }

            UpdateEmptyStates();
            UpdateChrome();
            return;
        }

        ProviderHeader.Visibility = Visibility.Visible;
        StatsPanel.Visibility = Visibility.Visible;
        RightContent.Visibility = Visibility.Visible;
        RightEmptyPanel.Visibility = Visibility.Collapsed;

        ProviderTitle.Text = pid;
        var isBuiltin = BuiltinProviders.IsBuiltin(pid);
        BuiltinBadge.Visibility = isBuiltin ? Visibility.Visible : Visibility.Collapsed;

        var api = J.Str(prov, "api") ?? "未设置";
        var baseUrl = J.Str(prov, "baseUrl") ?? "默认";
        var key = SecretResolver.Describe(J.Str(prov, "apiKey"));
        var mc = (prov["models"] as JsonArray)?.Count ?? 0;
        var oc = (prov["modelOverrides"] as JsonObject)?.Count ?? 0;

        // 内置模型覆盖作为工具栏按钮/弹窗：内置 Provider 始终可进；自定义 Provider 仅在已有覆盖数据时保留入口
        var showOverrides = isBuiltin || oc > 0;
        OverridesButton.Visibility = showOverrides ? Visibility.Visible : Visibility.Collapsed;
        OverridesButtonText.Text = (isBuiltin ? "内置模型覆盖" : "模型覆盖") + $" ({oc})";

        SummaryBaseUrlText.Text = "baseUrl · " + baseUrl;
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

        UpdateEmptyStates();
        UpdateChrome();
    }

    private void ShowRightEmptyState(string glyph, string backgroundKey, string foregroundKey, string title, string hint)
    {
        RightEmptyGlyph.Text = glyph;
        RightEmptyBadge.SetResourceReference(Border.BackgroundProperty, backgroundKey);
        RightEmptyGlyph.SetResourceReference(TextBlock.ForegroundProperty, foregroundKey);
        RightEmptyTitle.Text = title;
        RightEmptyHint.Text = hint;
    }

    private void UpdateEmptyStates()
    {
        ModelGrid.Visibility = _modelRows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ModelEmpty.Visibility = _modelRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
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
            if (!MessageDialog.Confirm(this,
                    $"所选目录下没有 {AppPaths.ModelsFileName}，是否在该目录新建一个空白 models.json？",
                    "新建 models.json", "新建", "取消", MessageKind.Question)) return;
            if (TryLoadDir(dir, createIfMissing: true))
                SetStatus($"已新建空白文档：{_filePath}（点击「保存」后写入）");
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e) => TrySave();

    private bool TrySave()
    {
        if (_doc is null)
        {
            SetStatus("无法保存：models.json 加载失败，请修复文件或重新选择配置目录");
            return false;
        }

        var issues = ModelsValidator.Validate(_doc.Root);
        var errors = issues.Where(i => i.IsError).ToList();
        var warnings = issues.Where(i => !i.IsError).ToList();

        if (errors.Count > 0)
        {
            MessageDialog.Show(this, "校验未通过，无法保存：\n\n" + JoinIssues(errors), "校验失败", MessageKind.Error);
            return false;
        }

        if (warnings.Count > 0)
        {
            if (!MessageDialog.Confirm(this,
                    "保存前有以下提醒：\n\n" + JoinIssues(warnings) + "\n\n仍要保存吗？",
                    "保存前提醒", "仍要保存", "取消", MessageKind.Warning)) return false;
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
                MessageDialog.Show(this, "创建快照失败（保存仍会继续）：" + ex.Message, "快照创建失败", MessageKind.Warning);
            }
        }

        try
        {
            _doc.Save(_filePath);
        }
        catch (Exception ex)
        {
            MessageDialog.Show(this, "保存失败：" + ex.Message, "保存失败", MessageKind.Error);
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
        if (!ConfirmDiscardIfDirty()) return;

        var dlg = new SnapshotsDialog(_filePath, _configDir, _settings.SnapshotCount) { Owner = this };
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
            // 回滚后的文件无法解析时，不要继续把旧内存文档当作当前文件的内容
            _doc = null;
            _dirty = false;
            RefreshAll();
            SetStatus("回滚后重新加载失败：" + ex.Message);
            MessageDialog.Show(this, "回滚后重新加载失败：" + ex.Message, "重新加载失败", MessageKind.Error);
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SettingsDialog(_settings) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        _settings = dlg.Result;
        var saved = _settings.TrySave(out var saveError);
        App.ApplyTheme(_settings.Theme);
        if (saved)
        {
            SetStatus("设置已保存");
        }
        else
        {
            SetStatus("设置已在本次运行生效，但写入 settings.json 失败：" + saveError);
            MessageDialog.Show(this,
                "设置已在本次运行生效，但写入 settings.json 失败，下次启动会恢复旧设置：\n\n" + saveError,
                "设置保存失败", MessageKind.Warning);
        }
    }

    // ---------- Provider 操作 ----------

    private void AddProvider_Click(object sender, RoutedEventArgs e)
    {
        if (_doc is null)
        {
            MessageDialog.Show(this, "当前没有加载有效的配置文档，无法新建 Provider。\n请修复 models.json 或重新选择配置目录。",
                "无法编辑", MessageKind.Info);
            return;
        }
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
        var updated = dlg.ResultProvider.DeepClone();
        if (newId != pid)
        {
            var rebuilt = new JsonObject();
            foreach (var (k, v) in _doc.Providers)
                rebuilt[k == pid ? newId : k] = k == pid ? updated : v?.DeepClone();
            _doc.Root["providers"] = rebuilt;
        }
        else
        {
            _doc.Providers[newId] = updated;
        }

        MarkDirty();
        RefreshAll(newId);
        SetStatus($"已更新 Provider \"{newId}\"（记得点保存）");
    }

    private void DeleteProvider_Click(object sender, RoutedEventArgs e)
    {
        var pid = CurrentProviderId;
        if (_doc is null || pid is null) return;
        if (!MessageDialog.Confirm(this, $"确定删除 Provider \"{pid}\" 及其下的所有模型和覆盖吗？",
                "删除确认", "删除", "取消", MessageKind.Warning)) return;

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

        var reserved = ModelIds(prov["models"]);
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

        var idx = IndexOfModel(arr, row.Node);
        if (idx < 0) return;

        var reserved = ModelIds(arr, row.Node);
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
        if (!MessageDialog.Confirm(this, $"确定删除选中的 {rows.Count} 个模型吗？",
                "删除确认", "删除", "取消", MessageKind.Warning)) return;

        var indices = new List<int>();
        foreach (var row in rows)
        {
            var i = IndexOfModel(arr, row.Node);
            if (i >= 0) indices.Add(i);
        }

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
        var doc = _doc;
        if (pid is null || prov is null || doc is null) return;

        if (_fetchingUpstream)
        {
            SetStatus("正在从上游拉取模型列表，请稍候…");
            return;
        }

        var api = J.Str(prov, "api");
        var baseUrl = J.Str(prov, "baseUrl");
        var keyRaw = J.Str(prov, "apiKey");
        var headers = J.Object(prov, "headers");

        _fetchingUpstream = true;
        Mouse.OverrideCursor = Cursors.Wait;
        SetStatus($"正在从上游拉取 \"{pid}\" 的模型列表…");
        UpstreamResult? result = null;
        string? unexpectedError = null;
        try
        {
            using var http = HttpClients.Create(_settings.ProxyUrl);
            result = await UpstreamClient.FetchAsync(api, pid, baseUrl, keyRaw, headers, http);
        }
        catch (Exception ex)
        {
            unexpectedError = ex.Message;
        }
        finally
        {
            _fetchingUpstream = false;
            Mouse.OverrideCursor = null;
        }

        if (unexpectedError is not null || result is null)
        {
            var msg = unexpectedError ?? "未知错误";
            SetStatus("上游探测失败：" + msg);
            MessageDialog.Show(this, "上游探测失败：\n\n" + msg, "上游探测失败", MessageKind.Warning);
            return;
        }

        if (!result.Success)
        {
            SetStatus("上游探测失败：" + result.Error);
            MessageDialog.Show(this, "上游探测失败：\n\n" + result.Error, "上游探测失败", MessageKind.Warning);
            return;
        }

        // 等待期间用户可能切换了配置目录或改写了当前 Provider，避免把结果写到错误的位置
        if (!ReferenceEquals(_doc, doc) || !ReferenceEquals(ModelsDocument.GetProvider(doc.Root, pid), prov))
        {
            SetStatus("Provider 或配置文档已变更，已放弃本次上游获取结果");
            return;
        }

        var live = ModelsDocument.GetProvider(doc.Root, pid);
        if (live is null)
        {
            SetStatus("Provider 已不存在，已放弃本次上游获取结果");
            return;
        }

        var configured = ModelIds(live["models"]).ToList();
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

        // 弹窗或等待期间同 ID 模型可能已被配置，过滤掉避免写入重复 ID
        var existingIds = new HashSet<string>(configured, StringComparer.Ordinal);
        var toAdd = selected.Where(m => existingIds.Add(m.Id)).ToList();
        if (toAdd.Count == 0)
        {
            SetStatus("所选模型均已配置，无需添加");
            return;
        }

        if (live["models"] is not JsonArray arr)
        {
            arr = new JsonArray();
            live["models"] = arr;
        }

        var (complete, incomplete, none) = MetaCompleteness.CountByKind(toAdd.Select(MetaCompleteness.Evaluate));

        foreach (var m in toAdd)
        {
            var node = new JsonObject { ["id"] = m.Id };
            if (!string.IsNullOrWhiteSpace(m.Name) && m.Name != m.Id) node["name"] = m.Name;
            if (m.Meta is not null) ModelMetaApplier.Apply(node, m.Meta, false);
            arr.Add(node);
        }

        MarkDirty();
        RefreshAll(pid);

        // 添加后选中并滚动到新增模型，方便在长列表里立刻定位
        var addedIds = new HashSet<string>(toAdd.Select(m => m.Id), StringComparer.Ordinal);
        var addedRows = _modelRows.Where(r => addedIds.Contains(r.Id)).ToList();
        if (addedRows.Count > 0)
        {
            ModelGrid.SelectedItems.Clear();
            foreach (var r in addedRows) ModelGrid.SelectedItems.Add(r);
            ModelGrid.UpdateLayout();
            ModelGrid.ScrollIntoView(addedRows[0]);
        }

        var skipped = selected.Count - toAdd.Count;
        SetStatus($"已从上游添加并选中 {toAdd.Count} 个模型（元数据完整 {complete}、不全 {incomplete}、无元数据 {none}）" +
                  (skipped > 0 ? $"（跳过 {skipped} 个已存在模型）" : "") +
                  $"（上游共 {result.Models.Count} 个，原已配置 {configured.Count} 个）");
    }

    private void SmartFill_Click(object sender, RoutedEventArgs e)
    {
        var pid = CurrentProviderId;
        var prov = CurrentProvider;
        if (pid is null || prov is null) return;

        var selected = ModelGrid.SelectedItems.OfType<ModelRow>().ToList();
        if (selected.Count != 1)
        {
            MessageDialog.Show(this, "请先在模型列表里选中 1 个模型。\n（要给多个模型批量刷新元数据，请用工具栏的「更新元数据」。）", "智能填充", MessageKind.Info);
            return;
        }

        var row = selected[0];
        var dlg = new FillDialog(pid, prov, row.Node, row.Id) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        var applied = dlg.ApplyTo(row.Node);
        if (applied == 0) return;
        MarkDirty();
        RefreshAll(pid);
        SetStatus($"已为 \"{row.Id}\" 更新 {applied} 个字段（{string.Join("、", dlg.SelectedKeys)}；记得点保存）");
    }

    private void UpdateMetadata_Click(object sender, RoutedEventArgs e)
    {
        var pid = CurrentProviderId;
        var prov = CurrentProvider;
        if (pid is null || prov is null) return;

        var selected = ModelGrid.SelectedItems.OfType<ModelRow>().ToList();
        if (selected.Count == 0)
        {
            MessageDialog.Show(this, "请先在模型列表里选中至少 1 个模型（支持多选），再从上游更新元数据。", "更新元数据", MessageKind.Info);
            return;
        }

        var dlg = new UpdateMetadataDialog(pid, prov, selected) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.AppliedFields == 0) return;

        MarkDirty();
        RefreshAll(pid);
        SetStatus($"已更新 {dlg.AppliedModels} 个模型、{dlg.AppliedFields} 个字段（只来自上游；记得点保存）");
    }

    private static IEnumerable<string> ModelIds(JsonNode? models, JsonObject? exclude = null)
    {
        if (models is not JsonArray arr) return Enumerable.Empty<string>();
        return arr.OfType<JsonObject>()
            .Where(m => !ReferenceEquals(m, exclude))
            .Select(m => J.Str(m, "id"))
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s!);
    }

    private static int IndexOfModel(JsonArray arr, JsonObject node)
    {
        for (var i = 0; i < arr.Count; i++)
            if (ReferenceEquals(arr[i], node)) return i;
        return -1;
    }

    // ---------- 内置模型覆盖（modelOverrides）弹窗 ----------

    private void Overrides_Click(object sender, RoutedEventArgs e)
    {
        var pid = CurrentProviderId;
        var prov = CurrentProvider;
        if (pid is null || prov is null) return;

        var dlg = new OverridesDialog(pid, prov) { Owner = this };
        if (dlg.ShowDialog() != true || !dlg.Changed) return;

        MarkDirty();
        RefreshAll(pid);
        SetStatus($"已更新 \"{pid}\" 的模型覆盖（记得点保存）");
    }
}