namespace PiWizard.Core;

/// <summary>某个内置 Provider 在某个 API 下的默认探测地址。</summary>
public sealed record BuiltinEndpoint(string Api, string BaseUrl);

/// <summary>
/// pi 的内置 provider（已知列表，用于校验时判断"非内置 provider 必须写 baseUrl/api"、给 apiKey 提供环境变量提示，
/// 以及为上游探测提供默认 api / baseUrl）。列表同时覆盖当前与历史内置 ID；未知 ID 仍按自定义 provider 处理。
/// </summary>
public static class BuiltinProviders
{
    private static readonly Dictionary<string, string?> EnvVars = new(StringComparer.OrdinalIgnoreCase)
    {
        ["anthropic"] = "ANTHROPIC_API_KEY",
        ["ant-ling"] = "ANT_LING_API_KEY",
        ["openai"] = "OPENAI_API_KEY",
        ["openai-codex"] = null,
        ["deepseek"] = "DEEPSEEK_API_KEY",
        ["nvidia"] = "NVIDIA_API_KEY",
        ["google"] = "GEMINI_API_KEY",
        ["github-copilot"] = "COPILOT_GITHUB_TOKEN",
        ["mistral"] = "MISTRAL_API_KEY",
        ["groq"] = "GROQ_API_KEY",
        ["cerebras"] = "CEREBRAS_API_KEY",
        ["xai"] = "XAI_API_KEY",
        ["openrouter"] = "OPENROUTER_API_KEY",
        ["vercel-ai-gateway"] = "AI_GATEWAY_API_KEY",
        ["zai"] = "ZAI_API_KEY",
        ["zai-coding-cn"] = "ZAI_CODING_CN_API_KEY",
        ["opencode"] = "OPENCODE_API_KEY",
        ["opencode-go"] = "OPENCODE_API_KEY",
        ["radius"] = "RADIUS_API_KEY",
        ["typesafe"] = "TYPESAFE_API_KEY",
        ["huggingface"] = "HF_TOKEN",
        ["fireworks"] = "FIREWORKS_API_KEY",
        ["together"] = "TOGETHER_API_KEY",
        ["baseten"] = "BASETEN_API_KEY",
        ["kimi"] = "KIMI_API_KEY",
        ["kimi-coding"] = "KIMI_API_KEY",
        ["meta"] = "META_API_KEY",
        ["minimax"] = "MINIMAX_API_KEY",
        ["minimax-cn"] = "MINIMAX_CN_API_KEY",
        ["moonshot"] = "MOONSHOT_API_KEY",
        ["moonshotai"] = "MOONSHOT_API_KEY",
        ["moonshotai-cn"] = "MOONSHOT_API_KEY",
        ["qwen-token-plan"] = "QWEN_TOKEN_PLAN_API_KEY",
        ["qwen-token-plan-cn"] = "QWEN_TOKEN_PLAN_CN_API_KEY",
        ["xiaomi"] = "XIAOMI_API_KEY",
        ["xiaomi-mimo"] = "XIAOMI_API_KEY",
        ["xiaomi-token-plan"] = "XIAOMI_TOKEN_PLAN_CN_API_KEY",
        ["xiaomi-token-plan-cn"] = "XIAOMI_TOKEN_PLAN_CN_API_KEY",
        ["xiaomi-token-plan-ams"] = "XIAOMI_TOKEN_PLAN_AMS_API_KEY",
        ["xiaomi-token-plan-sgp"] = "XIAOMI_TOKEN_PLAN_SGP_API_KEY",
        ["amazon-bedrock"] = null,
        ["azure"] = "AZURE_OPENAI_API_KEY",
        ["azure-openai-responses"] = "AZURE_OPENAI_API_KEY",
        ["google-vertex"] = "GOOGLE_CLOUD_API_KEY",
        ["cloudflare-ai-gateway"] = "CLOUDFLARE_API_KEY",
        ["cloudflare-workers-ai"] = "CLOUDFLARE_API_KEY",
    };

    private static readonly Dictionary<string, BuiltinEndpoint[]> EndpointDefaults = new(StringComparer.OrdinalIgnoreCase)
    {
        ["anthropic"] = new[] { new BuiltinEndpoint("anthropic-messages", "https://api.anthropic.com") },
        ["openai"] = new[]
        {
            new BuiltinEndpoint("openai-responses", "https://api.openai.com/v1"),
            new BuiltinEndpoint("openai-completions", "https://api.openai.com/v1"),
        },
        ["deepseek"] = new[] { new BuiltinEndpoint("openai-completions", "https://api.deepseek.com") },
        ["google"] = new[] { new BuiltinEndpoint("google-generative-ai", "https://generativelanguage.googleapis.com/v1beta") },
        ["groq"] = new[] { new BuiltinEndpoint("openai-completions", "https://api.groq.com/openai/v1") },
        ["cerebras"] = new[] { new BuiltinEndpoint("openai-completions", "https://api.cerebras.ai/v1") },
        ["xai"] = new[] { new BuiltinEndpoint("openai-completions", "https://api.x.ai/v1") },
        ["openrouter"] = new[] { new BuiltinEndpoint("openai-completions", "https://openrouter.ai/api/v1") },
        ["huggingface"] = new[] { new BuiltinEndpoint("openai-completions", "https://router.huggingface.co/v1") },
        ["moonshotai"] = new[] { new BuiltinEndpoint("openai-completions", "https://api.moonshot.ai/v1") },
        ["moonshotai-cn"] = new[] { new BuiltinEndpoint("openai-completions", "https://api.moonshot.cn/v1") },
        ["zai"] = new[] { new BuiltinEndpoint("openai-completions", "https://api.z.ai/api/coding/paas/v4") },
        ["opencode-go"] = new[] { new BuiltinEndpoint("openai-completions", "https://opencode.ai/zen/go/v1") },
        ["opencode"] = new[]
        {
            new BuiltinEndpoint("openai-completions", "https://opencode.ai/zen/v1"),
            new BuiltinEndpoint("openai-responses", "https://opencode.ai/zen/v1"),
            new BuiltinEndpoint("google-generative-ai", "https://opencode.ai/zen/v1"),
            new BuiltinEndpoint("anthropic-messages", "https://opencode.ai/zen"),
        },
        ["kimi-coding"] = new[] { new BuiltinEndpoint("anthropic-messages", "https://api.kimi.com/coding") },
        ["minimax"] = new[] { new BuiltinEndpoint("anthropic-messages", "https://api.minimax.io/anthropic") },
        ["minimax-cn"] = new[] { new BuiltinEndpoint("anthropic-messages", "https://api.minimaxi.com/anthropic") },
        ["xiaomi"] = new[] { new BuiltinEndpoint("anthropic-messages", "https://api.xiaomimimo.com/anthropic") },
        ["xiaomi-token-plan"] = new[] { new BuiltinEndpoint("anthropic-messages", "https://token-plan-cn.xiaomimimo.com/anthropic") },
        ["xiaomi-token-plan-cn"] = new[] { new BuiltinEndpoint("anthropic-messages", "https://token-plan-cn.xiaomimimo.com/anthropic") },
        ["xiaomi-token-plan-ams"] = new[] { new BuiltinEndpoint("anthropic-messages", "https://token-plan-ams.xiaomimimo.com/anthropic") },
        ["xiaomi-token-plan-sgp"] = new[] { new BuiltinEndpoint("anthropic-messages", "https://token-plan-sgp.xiaomimimo.com/anthropic") },
        ["fireworks"] = new[] { new BuiltinEndpoint("anthropic-messages", "https://api.fireworks.ai/inference") },
        ["mistral"] = new[] { new BuiltinEndpoint("mistral-conversations", "https://api.mistral.ai") },
        ["vercel-ai-gateway"] = new[] { new BuiltinEndpoint("anthropic-messages", "https://ai-gateway.vercel.sh") },
    };

    public static bool IsBuiltin(string providerId) => EnvVars.ContainsKey(providerId);

    /// <summary>
    /// 解析内置 Provider 的默认 api / baseUrl：显式 api 优先；未写 api 时取该 Provider 的首选默认协议。
    /// 需要账号动态地址的内置 Provider 没有静态默认值，返回空交由调用方提示用户显式配置。
    /// </summary>
    public static (string? Api, string? BaseUrl) ResolveEndpointDefaults(string? providerId, string? configuredApi)
    {
        var id = providerId?.Trim() ?? "";
        var explicitApi = configuredApi?.Trim();
        if (id.Length == 0 || !EndpointDefaults.TryGetValue(id, out var options))
            return (string.IsNullOrEmpty(explicitApi) ? null : explicitApi, null);
        if (!string.IsNullOrEmpty(explicitApi))
        {
            var match = options.FirstOrDefault(o => string.Equals(o.Api, explicitApi, StringComparison.Ordinal));
            return (explicitApi, match?.BaseUrl);
        }
        return options.Length > 0 ? (options[0].Api, options[0].BaseUrl) : (null, null);
    }

    /// <summary>给出该 provider 可用的环境变量引用提示（可能为 null）。</summary>
    public static string? SuggestEnvReference(string providerId) =>
        EnvVars.TryGetValue(providerId, out var env) && !string.IsNullOrEmpty(env) ? "$" + env : null;
}