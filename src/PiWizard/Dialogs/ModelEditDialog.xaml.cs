using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using PiWizard.Core;

namespace PiWizard.Dialogs;

public partial class ModelEditDialog : Window
{
    private readonly string _providerId;
    private readonly JsonObject _provider;
    private readonly JsonObject _orig;
    private readonly JsonObject _working;
    private readonly bool _isOverride;
    private readonly HashSet<string> _reservedIds;
    private readonly IReadOnlyList<ThinkingLevelItem> _thinkingLevels = new[]
    {
        new ThinkingLevelItem("off", "关闭 off", "默认开启；取消选中会写入 null 隐藏该档"),
        new ThinkingLevelItem("minimal", "极低 minimal", "默认开启；取消选中会写入 null 隐藏该档"),
        new ThinkingLevelItem("low", "低 low", "默认开启；取消选中会写入 null 隐藏该档"),
        new ThinkingLevelItem("medium", "中 medium", "默认开启；取消选中会写入 null 隐藏该档"),
        new ThinkingLevelItem("high", "高 high", "默认开启；取消选中会写入 null 隐藏该档"),
        new ThinkingLevelItem("xhigh", "超高 xhigh", "默认不提供；选中后写入同名值启用，可展开高级自定义"),
        new ThinkingLevelItem("max", "最大 max", "默认不提供；选中后写入同名值启用，可展开高级自定义"),
    };
    private bool _loadingThinking;
    private bool _thinkingResetMode;
    private string _id;

    public string ResultId { get; private set; } = "";
    public JsonObject? ResultModel { get; private set; }

    public ModelEditDialog(string providerId, JsonObject provider, JsonObject? model, bool isOverride, IEnumerable<string> reservedIds, string? currentKey = null)
    {
        InitializeComponent();

        _providerId = providerId;
        _provider = (JsonObject)provider.DeepClone();
        _isOverride = isOverride;
        _reservedIds = new HashSet<string>(reservedIds, StringComparer.Ordinal);
        _orig = model is null ? new JsonObject() : (JsonObject)model.DeepClone();
        _working = (JsonObject)_orig.DeepClone();

        _id = model is null ? "" : isOverride ? currentKey ?? "" : J.Str(_orig, "id") ?? "";

        Title = isOverride
            ? (model is null ? "添加内置模型覆盖" : $"编辑内置模型覆盖 — {_id}")
            : (model is null ? "添加模型" : $"编辑模型 — {_id}");

        if (isOverride)
        {
            ConnectionExpander.Visibility = Visibility.Collapsed;
        }
        else
        {
            ApiBox.ItemsSource = DialogHelpers.CreateApiChoices();
        }

        foreach (var item in _thinkingLevels) item.PropertyChanged += ThinkingItem_Changed;
        ReasoningBox.Checked += (_, _) => UpdateThinkingUi();
        ReasoningBox.Unchecked += (_, _) => UpdateThinkingUi();
        ReasoningBox.Indeterminate += (_, _) => UpdateThinkingUi();
        ThinkingLevelsHost.ItemsSource = _thinkingLevels;
        ThinkingValuesHost.ItemsSource = _thinkingLevels;
        LoadFormFromWorking();
    }

    // ---------- 表单 <-> JsonObject ----------

    private void LoadFormFromWorking()
    {
        IdBox.Text = _id;
        NameBox.Text = J.Str(_working, "name") ?? "";

        if (!_isOverride)
        {
            ApiBox.Text = J.Str(_working, "api") ?? "";
            BaseUrlBox.Text = J.Str(_working, "baseUrl") ?? "";
            ConnectionExpander.IsExpanded = !string.IsNullOrWhiteSpace(ApiBox.Text) || !string.IsNullOrWhiteSpace(BaseUrlBox.Text);
        }

        ContextBox.Text = J.Long(_working, "contextWindow")?.ToString() ?? "";
        MaxTokensBox.Text = J.Long(_working, "maxTokens")?.ToString() ?? "";
        ReasoningBox.IsChecked = J.Bool(_working, "reasoning");

        var input = J.Array(_working, "input");
        TextInputBox.IsChecked = HasModality(input, "text");
        ImageInputBox.IsChecked = HasModality(input, "image");

        _loadingThinking = true;
        var thinkingMap = J.Object(_working, "thinkingLevelMap");
        foreach (var item in _thinkingLevels) item.Load(thinkingMap);
        _loadingThinking = false;
        _thinkingResetMode = false;
        // 默认始终折叠：只显示摘要 +「手动配置」；展开后才显示档位标签与「恢复默认」
        ThinkingEditorPanel.Visibility = Visibility.Collapsed;
        ThinkingAdvancedExpander.IsExpanded = false;
        UpdateThinkingUi();

        var cost = J.Object(_working, "cost");
        CostInputBox.Text = FmtDecimal(cost, "input");
        CostOutputBox.Text = FmtDecimal(cost, "output");
        CostCacheReadBox.Text = FmtDecimal(cost, "cacheRead");
        CostCacheWriteBox.Text = FmtDecimal(cost, "cacheWrite");

        AdvInputLimits.Text = DialogHelpers.Pretty(_working["inputLimits"]);
        AdvPromptCache.Text = DialogHelpers.Pretty(_working["promptCache"]);
        AdvSamplingParams.Text = DialogHelpers.Pretty(_working["samplingParams"]);
        AdvSamplingParamsByThinkingLevel.Text = DialogHelpers.Pretty(_working["samplingParamsByThinkingLevel"]);
        AdvHeaders.Text = DialogHelpers.Pretty(_working["headers"]);
        AdvCompat.Text = DialogHelpers.Pretty(_working["compat"]);
    }

    private bool ApplyFormToWorking()
    {
        var id = IdBox.Text.Trim();
        if (id.Length == 0) return Fail("模型 ID 不能为空。");
        if (_reservedIds.Contains(id)) return Fail($"已存在相同 ID 的模型：\"{id}\"");

        if (_isOverride) _working.Remove("id");
        else _working["id"] = id;

        DialogHelpers.ApplyString(_working, "name", NameBox.Text, _orig);
        if (!_isOverride)
        {
            DialogHelpers.ApplyString(_working, "api", ApiBox.Text, _orig);
            DialogHelpers.ApplyString(_working, "baseUrl", BaseUrlBox.Text, _orig);
        }

        if (!DialogHelpers.ApplyLong(_working, "contextWindow", ContextBox.Text, _orig, "上下文窗口 contextWindow", out var err))
            return Fail(err!);
        if (!DialogHelpers.ApplyLong(_working, "maxTokens", MaxTokensBox.Text, _orig, "最大输出 maxTokens", out err))
            return Fail(err!);

        DialogHelpers.ApplyBool(_working, "reasoning", ReasoningBox.IsChecked, _orig);
        if (!DialogHelpers.ApplyThinkingLevelMap(_working, _orig, _thinkingLevels, _thinkingResetMode, out var mapErr))
            return Fail(mapErr!);

        // input：未设置且都没勾 = 保持不写入；否则按勾选写入 ["text","image"] 子集
        var desired = new List<string>();
        if (TextInputBox.IsChecked == true) desired.Add("text");
        if (ImageInputBox.IsChecked == true) desired.Add("image");
        DialogHelpers.ApplyModality(_working, "input", desired, _orig);

        var costBoxes = new (string Key, string Text, string Label)[]
        {
            ("input", CostInputBox.Text, "价格 input"),
            ("output", CostOutputBox.Text, "价格 output"),
            ("cacheRead", CostCacheReadBox.Text, "价格 cacheRead"),
            ("cacheWrite", CostCacheWriteBox.Text, "价格 cacheWrite"),
        };
        if (!DialogHelpers.ApplyCost(_working, _orig, costBoxes, out err)) return Fail(err!);

        var advancedFields = new (string Key, string Text)[]
        {
            ("inputLimits", AdvInputLimits.Text),
            ("promptCache", AdvPromptCache.Text),
            ("samplingParams", AdvSamplingParams.Text),
            ("samplingParamsByThinkingLevel", AdvSamplingParamsByThinkingLevel.Text),
            ("headers", AdvHeaders.Text),
            ("compat", AdvCompat.Text),
        };
        foreach (var (key, text) in advancedFields)
        {
            if (!DialogHelpers.ApplyJson(_working, key, text, _orig, key, out var jsonErr)) return Fail(jsonErr!);
        }

        _id = id;
        return true;
    }

    private static bool HasModality(JsonArray? arr, string modality) =>
        arr is not null && arr.OfType<JsonValue>().Any(v => v.TryGetValue<string>(out var s) && s == modality);

    private static string FmtDecimal(JsonObject? o, string key) =>
        o is not null && J.Decimal(o, key) is decimal d ? d.ToString(CultureInfo.InvariantCulture) : "";

    // ---------- 推理档位 ----------

    private void ThinkingItem_Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (_loadingThinking) return;
        _thinkingResetMode = false;
        UpdateThinkingUi();
    }

    private void UpdateThinkingUi()
    {
        ReasoningBox.Content = ReasoningBox.IsChecked switch
        {
            true => "支持思考",
            false => "不支持思考",
            null => "未设置（不写入）",
        };
        ReasoningLevelsPanel.Visibility = ReasoningBox.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        var editorVisible = ThinkingEditorPanel.Visibility == Visibility.Visible;
        var configured = !_thinkingResetMode &&
                         (J.Object(_orig, "thinkingLevelMap") is { Count: > 0 } || _thinkingLevels.Any(i => i.IsChanged));
        ToggleThinkingEditorButton.Content = editorVisible ? "收起" : "手动配置";
        ResetThinkingButton.Visibility = editorVisible && (configured || _thinkingResetMode)
            ? Visibility.Visible : Visibility.Collapsed;

        var selected = _thinkingLevels.Where(i => i.Selected).Select(i => i.Key).ToList();
        string summary;
        if (ReasonedToggleOnly(selected))
        {
            summary = "仅开关，无档位（off / high）";
        }
        else
        {
            var prefix = configured ? "手动配置" : "跟随 pi 默认";
            summary = selected.Count == 0
                ? $"{prefix}（未启用任何档位）"
                : $"{prefix}（{selected.Count} 档：{string.Join(" / ", selected)}）";
        }
        ThinkingSummaryText.Text = summary;
        ThinkingSummaryText.ToolTip = summary;
    }

    // 有效档位只剩 off / high 时，pi 侧等价于“仅开关、无档位”
    private static bool ReasonedToggleOnly(IReadOnlyList<string> selected) =>
        selected.Count == 2 && selected[0] == "off" && selected[1] == "high";

    private void ToggleThinkingEditor_Click(object sender, RoutedEventArgs e)
    {
        var show = ThinkingEditorPanel.Visibility != Visibility.Visible;
        ThinkingEditorPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) ThinkingAdvancedExpander.IsExpanded = false;
        UpdateThinkingUi();
    }

    private void ResetThinking_Click(object sender, RoutedEventArgs e)
    {
        _loadingThinking = true;
        foreach (var item in _thinkingLevels) item.ResetToDefault();
        _loadingThinking = false;
        _thinkingResetMode = true;
        ThinkingEditorPanel.Visibility = Visibility.Collapsed;
        ThinkingAdvancedExpander.IsExpanded = false;
        UpdateThinkingUi();
    }

    // ---------- 按钮 ----------

    private void SmartFill_Click(object sender, RoutedEventArgs e)
    {
        if (!ApplyFormToWorking()) return;

        var dlg = new FillDialog(_providerId, _provider, _working, _id) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        if (dlg.ApplyTo(_working) == 0) return;
        LoadFormFromWorking();
        ErrorText.Text = "";
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!ApplyFormToWorking()) return;
        ResultId = _id;
        ResultModel = _working;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private bool Fail(string message)
    {
        ErrorText.Text = message;
        return false;
    }
}