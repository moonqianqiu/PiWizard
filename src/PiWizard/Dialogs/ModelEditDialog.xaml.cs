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
            IdLabel.Text = "模型 ID（modelOverrides 的键，对应内置/扩展模型）*";
            IdHint.Text = "pi 内置或扩展已注册模型的 ID；未知 ID 会被 pi 忽略";
            ApiPanel.Visibility = Visibility.Collapsed;
        }
        else
        {
            ApiBox.ItemsSource = DialogHelpers.CreateApiChoices();
        }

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
        }

        ContextBox.Text = J.Long(_working, "contextWindow")?.ToString() ?? "";
        MaxTokensBox.Text = J.Long(_working, "maxTokens")?.ToString() ?? "";
        ReasoningBox.IsChecked = J.Bool(_working, "reasoning");

        var input = J.Array(_working, "input");
        TextInputBox.IsChecked = HasModality(input, "text");
        ImageInputBox.IsChecked = HasModality(input, "image");

        var cost = J.Object(_working, "cost");
        CostInputBox.Text = FmtDecimal(cost, "input");
        CostOutputBox.Text = FmtDecimal(cost, "output");
        CostCacheReadBox.Text = FmtDecimal(cost, "cacheRead");
        CostCacheWriteBox.Text = FmtDecimal(cost, "cacheWrite");

        AdvThinkingLevelMap.Text = DialogHelpers.Pretty(_working["thinkingLevelMap"]);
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

        // input：未设置且都没勾 = 保持不写入；否则按勾选写入 ["text","image"] 子集
        var desired = new List<string>();
        if (TextInputBox.IsChecked == true) desired.Add("text");
        if (ImageInputBox.IsChecked == true) desired.Add("image");

        var origInput = J.Array(_orig, "input")?.OfType<JsonValue>()
            .Select(v => v.TryGetValue<string>(out var s) ? s : null)
            .Where(s => s is not null)
            .Select(s => s!)
            .ToList();

        if (origInput is null && desired.Count == 0)
        {
            // 保持不写入
        }
        else if (origInput is not null && origInput.SequenceEqual(desired))
        {
            // 与原来一致
        }
        else if (desired.Count == 0)
        {
            _working.Remove("input");
        }
        else
        {
            var arr = new JsonArray();
            foreach (var s in desired) arr.Add(s);
            _working["input"] = arr;
        }

        if (!ApplyCost(out err)) return Fail(err!);

        if (!DialogHelpers.ApplyJson(_working, "thinkingLevelMap", AdvThinkingLevelMap.Text, _orig, "thinkingLevelMap", out err)) return Fail(err!);
        if (!DialogHelpers.ApplyJson(_working, "inputLimits", AdvInputLimits.Text, _orig, "inputLimits", out err)) return Fail(err!);
        if (!DialogHelpers.ApplyJson(_working, "promptCache", AdvPromptCache.Text, _orig, "promptCache", out err)) return Fail(err!);
        if (!DialogHelpers.ApplyJson(_working, "samplingParams", AdvSamplingParams.Text, _orig, "samplingParams", out err)) return Fail(err!);
        if (!DialogHelpers.ApplyJson(_working, "samplingParamsByThinkingLevel", AdvSamplingParamsByThinkingLevel.Text, _orig, "samplingParamsByThinkingLevel", out err)) return Fail(err!);
        if (!DialogHelpers.ApplyJson(_working, "headers", AdvHeaders.Text, _orig, "headers", out err)) return Fail(err!);
        if (!DialogHelpers.ApplyJson(_working, "compat", AdvCompat.Text, _orig, "compat", out err)) return Fail(err!);

        _id = id;
        return true;
    }

    private bool ApplyCost(out string? error)
    {
        error = null;
        var boxes = new (string Key, string Text, string Label)[]
        {
            ("input", CostInputBox.Text, "价格 input"),
            ("output", CostOutputBox.Text, "价格 output"),
            ("cacheRead", CostCacheReadBox.Text, "价格 cacheRead"),
            ("cacheWrite", CostCacheWriteBox.Text, "价格 cacheWrite"),
        };

        var any = boxes.Any(b => b.Text.Trim().Length > 0);
        var origCost = J.Object(_orig, "cost");

        if (!any)
        {
            if (origCost is not null) _working.Remove("cost");
            return true;
        }

        var values = new Dictionary<string, decimal>();
        foreach (var (key, text, label) in boxes)
        {
            var cur = text.Trim();
            var v = 0m;
            if (cur.Length > 0 &&
                (!decimal.TryParse(cur, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v < 0))
            {
                error = $"{label} 必须是非负数（或留空按 0 处理）。";
                return false;
            }
            values[key] = v;
        }

        var sameAsOrig = origCost is not null && boxes.All(b => (J.Decimal(origCost, b.Key) ?? 0m) == values[b.Key]);
        if (sameAsOrig) return true;

        if (_working["cost"] is not JsonObject cost)
        {
            cost = new JsonObject();
            _working["cost"] = cost;
        }
        foreach (var (key, _, _) in boxes) cost[key] = values[key];
        return true;
    }

    private static bool HasModality(JsonArray? arr, string modality) =>
        arr is not null && arr.OfType<JsonValue>().Any(v => v.TryGetValue<string>(out var s) && s == modality);

    private static string FmtDecimal(JsonObject? o, string key) =>
        o is not null && J.Decimal(o, key) is decimal d ? d.ToString(CultureInfo.InvariantCulture) : "";

    // ---------- 按钮 ----------

    private void SmartFill_Click(object sender, RoutedEventArgs e)
    {
        if (!ApplyFormToWorking()) return;

        var dlg = new FillDialog(_providerId, _provider, _working, _id) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.ResultMeta is null) return;

        ModelMetaApplier.Apply(_working, dlg.ResultMeta, dlg.ForceOverwrite);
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