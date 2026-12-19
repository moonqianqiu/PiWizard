namespace PiWizard.Core;

/// <summary>
/// 新建 Provider 时的默认值策略：内置 Provider 留空 api，跟随 pi 内置协议；
/// 自定义 Provider 默认补 openai-completions（用户手动改过 API 时不覆盖）。
/// </summary>
public static class ProviderDefaults
{
    public const string CommonApi = "openai-completions";

    public static string AutoApiFor(string? providerId)
    {
        if (string.IsNullOrWhiteSpace(providerId)) return "";
        return BuiltinProviders.IsBuiltin(providerId.Trim()) ? "" : CommonApi;
    }

    /// <summary>
    /// 根据 Provider ID 计算自动填充的 API：仅当 API 输入框为空或仍是上一次自动填充的值时才更新，
    /// 用户手动输入的 API 保持不变。
    /// </summary>
    public static string ResolveAutoApi(string? providerId, string currentApi, string lastAutoApi)
    {
        var desired = AutoApiFor(providerId);
        var current = currentApi.Trim();
        return current.Length == 0 || string.Equals(current, lastAutoApi, StringComparison.Ordinal)
            ? desired
            : current;
    }
}