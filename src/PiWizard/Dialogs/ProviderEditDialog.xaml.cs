using System.Text.Json.Nodes;
using System.Windows;
using PiWizard.Core;

namespace PiWizard.Dialogs;

public partial class ProviderEditDialog : Window
{
    private readonly JsonObject _orig;
    private readonly JsonObject _working;
    private readonly HashSet<string> _reservedIds;

    public string ProviderId { get; private set; } = "";
    public JsonObject? ResultProvider { get; private set; }

    public ProviderEditDialog(string? existingId, JsonObject? provider, IEnumerable<string> reservedIds)
    {
        InitializeComponent();

        _reservedIds = new HashSet<string>(reservedIds, StringComparer.Ordinal);
        _orig = provider is null ? new JsonObject { ["api"] = "openai-completions" } : (JsonObject)provider.DeepClone();
        _working = (JsonObject)_orig.DeepClone();

        Title = existingId is null ? "新建 Provider" : $"编辑 Provider — {existingId}";
        IdBox.Text = existingId ?? "";
        NameBox.Text = J.Str(_orig, "name") ?? "";
        ApiBox.ItemsSource = AiApis.All;
        ApiBox.Text = J.Str(_orig, "api") ?? "";
        BaseUrlBox.Text = J.Str(_orig, "baseUrl") ?? "";
        KeyBox.Password = J.Str(_orig, "apiKey") ?? "";
        AuthHeaderBox.IsChecked = J.Bool(_orig, "authHeader");
        OauthBox.ItemsSource = new[] { "radius" };
        OauthBox.Text = J.Str(_orig, "oauth") ?? "";
        HeadersBox.Text = DialogHelpers.Pretty(J.Object(_orig, "headers"));
        CompatBox.Text = DialogHelpers.Pretty(J.Object(_orig, "compat"));

        UpdateKeyHint();
        IdBox.TextChanged += (_, _) => UpdateKeyHint();
    }

    private void UpdateKeyHint()
    {
        var id = IdBox.Text.Trim();
        var env = BuiltinProviders.SuggestEnvReference(id);
        var prefix = env is not null ? $"该 provider 可用环境变量引用：{env}。  " : "";
        KeyHint.Text = prefix + "也可以直接写明文（会以明文保存在 models.json 中）；!command 形式在探测上游时不会被自动执行。";
    }

    private void EyeToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (KeyBox is null) return;
        KeyBox.PasswordChar = EyeToggle.IsChecked == true ? '\0' : '●';
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var id = IdBox.Text.Trim();
        if (id.Length == 0) { SetError("Provider ID 不能为空。"); return; }
        if (id.Any(char.IsWhiteSpace)) { SetError("Provider ID 不能包含空白字符。"); return; }
        if (_reservedIds.Contains(id)) { SetError($"已存在 ID 为 \"{id}\" 的 Provider。"); return; }

        DialogHelpers.ApplyString(_working, "name", NameBox.Text, _orig);
        DialogHelpers.ApplyString(_working, "api", ApiBox.Text, _orig);
        DialogHelpers.ApplyString(_working, "baseUrl", BaseUrlBox.Text, _orig);
        DialogHelpers.ApplyString(_working, "apiKey", KeyBox.Password, _orig);
        DialogHelpers.ApplyString(_working, "oauth", OauthBox.Text, _orig);
        DialogHelpers.ApplyBool(_working, "authHeader", AuthHeaderBox.IsChecked, _orig);

        if (!DialogHelpers.ApplyJson(_working, "headers", HeadersBox.Text, _orig, "headers", out var err)) { SetError(err!); return; }
        if (!DialogHelpers.ApplyJson(_working, "compat", CompatBox.Text, _orig, "compat", out err)) { SetError(err!); return; }

        ProviderId = id;
        ResultProvider = _working;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void SetError(string message) => ErrorText.Text = message;
}