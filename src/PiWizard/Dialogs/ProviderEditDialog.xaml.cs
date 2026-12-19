using System.Text.Json.Nodes;
using System.Windows;
using PiWizard.Core;

namespace PiWizard.Dialogs;

public partial class ProviderEditDialog : Window
{
    private const int ModeApiKey = 0;
    private const int ModeOAuth = 1;
    private const int ModeNone = 2;

    private readonly JsonObject _orig;
    private readonly JsonObject _working;
    private readonly HashSet<string> _reservedIds;
    private readonly int _initialMode;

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
        ApiBox.ItemsSource = DialogHelpers.CreateApiChoices();
        ApiBox.Text = J.Str(_orig, "api") ?? "";
        BaseUrlBox.Text = J.Str(_orig, "baseUrl") ?? "";
        KeyBox.Password = J.Str(_orig, "apiKey") ?? "";
        AuthHeaderBox.IsChecked = J.Bool(_orig, "authHeader") == true;
        OauthBox.ItemsSource = new[] { "radius" };
        OauthBox.Text = J.Str(_orig, "oauth") ?? "";
        HeadersBox.Text = DialogHelpers.Pretty(J.Object(_orig, "headers"));
        CompatBox.Text = DialogHelpers.Pretty(J.Object(_orig, "compat"));

        // 推断初始认证方式：新建时默认显示 API Key（留空同样不会写入任何字段）；
        // 已有配置有 oauth 视为 OAuth；有 apiKey 或 authHeader 视为 API Key；否则不写入。
        if (provider is null) _initialMode = ModeApiKey;
        else if (!string.IsNullOrWhiteSpace(J.Str(_orig, "oauth"))) _initialMode = ModeOAuth;
        else if (!string.IsNullOrWhiteSpace(J.Str(_orig, "apiKey")) || J.Bool(_orig, "authHeader") == true) _initialMode = ModeApiKey;
        else _initialMode = ModeNone;

        if (_initialMode == ModeOAuth) OAuthRadio.IsChecked = true;
        else if (_initialMode == ModeApiKey) ApiKeyRadio.IsChecked = true;
        else NoneRadio.IsChecked = true;

        UpdateKeyHint();
        UpdateAuthPanels();
        IdBox.TextChanged += (_, _) => UpdateKeyHint();
    }

    private int CurrentMode =>
        OAuthRadio.IsChecked == true ? ModeOAuth :
        ApiKeyRadio.IsChecked == true ? ModeApiKey : ModeNone;

    private void AuthMode_Changed(object sender, RoutedEventArgs e)
    {
        if (ApiKeyPanel is null) return;
        if (OAuthRadio.IsChecked == true && string.IsNullOrWhiteSpace(OauthBox.Text))
            OauthBox.Text = "radius";
        UpdateAuthPanels();
    }

    private void UpdateAuthPanels()
    {
        if (ApiKeyPanel is null) return;
        var mode = CurrentMode;
        ApiKeyPanel.Visibility = mode == ModeApiKey ? Visibility.Visible : Visibility.Collapsed;
        OAuthPanel.Visibility = mode == ModeOAuth ? Visibility.Visible : Visibility.Collapsed;
        NonePanel.Visibility = mode == ModeNone ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateKeyHint()
    {
        var id = IdBox.Text.Trim();
        var env = BuiltinProviders.SuggestEnvReference(id);
        KeyHint.Text = env is not null
            ? $"支持明文 / $ENV / !command；此内置 provider 可用 {env}"
            : "支持明文 / $ENV / !command；!command 探测上游时不会执行";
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

        var mode = CurrentMode;
        if (mode == ModeOAuth && string.IsNullOrWhiteSpace(BaseUrlBox.Text))
        {
            SetError("OAuth 登录流程需要填写 Base URL（如 radius 网关地址）。");
            return;
        }

        DialogHelpers.ApplyString(_working, "name", NameBox.Text, _orig);
        DialogHelpers.ApplyString(_working, "api", ApiBox.Text, _orig);
        DialogHelpers.ApplyString(_working, "baseUrl", BaseUrlBox.Text, _orig);

        switch (mode)
        {
            case ModeApiKey:
                DialogHelpers.ApplyString(_working, "apiKey", KeyBox.Password, _orig);
                ApplyAuthHeader();
                // 只有用户主动切换模式时才清理另一模式的字段；打开后直接确定会原样保留
                if (_initialMode != ModeApiKey) _working.Remove("oauth");
                break;

            case ModeOAuth:
                var oauth = OauthBox.Text.Trim();
                if (oauth.Length == 0) oauth = "radius";
                DialogHelpers.ApplyString(_working, "oauth", oauth, _orig);
                if (_initialMode != ModeOAuth)
                {
                    _working.Remove("apiKey");
                    _working.Remove("authHeader");
                }
                break;

            default:
                if (_initialMode != ModeNone)
                {
                    _working.Remove("apiKey");
                    _working.Remove("oauth");
                    _working.Remove("authHeader");
                }
                break;
        }

        if (!DialogHelpers.ApplyJson(_working, "headers", HeadersBox.Text, _orig, "headers", out var err)) { SetError(err!); return; }
        if (!DialogHelpers.ApplyJson(_working, "compat", CompatBox.Text, _orig, "compat", out err)) { SetError(err!); return; }

        ProviderId = id;
        ResultProvider = _working;
        DialogResult = true;
    }

    private void ApplyAuthHeader()
    {
        var origHas = _orig.TryGetPropertyValue("authHeader", out var node) && node is JsonValue v && v.TryGetValue<bool>(out var b) && b;
        if (AuthHeaderBox.IsChecked == true)
        {
            if (!origHas) _working["authHeader"] = true;
        }
        else if (origHas)
        {
            _working["authHeader"] = false;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void SetError(string message) => ErrorText.Text = message;
}