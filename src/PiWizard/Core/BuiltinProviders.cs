namespace PiWizard.Core;

/// <summary>
/// pi 的内置 provider（已知列表，仅用于校验时判断"非内置 provider 必须写 baseUrl/api"以及给 apiKey 提供环境变量提示）。
/// 列表不是完备的：未知 ID 一律按自定义 provider 处理。
/// </summary>
public static class BuiltinProviders
{
    private static readonly Dictionary<string, string?> EnvVars = new(StringComparer.OrdinalIgnoreCase)
    {
        ["anthropic"] = "ANTHROPIC_API_KEY",
        ["ant-ling"] = "ANT_LING_API_KEY",
        ["openai"] = "OPENAI_API_KEY",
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
        ["meta"] = "META_API_KEY",
        ["minimax"] = "MINIMAX_API_KEY",
        ["minimax-cn"] = "MINIMAX_CN_API_KEY",
        ["moonshot"] = "MOONSHOT_API_KEY",
        ["qwen-token-plan"] = "QWEN_TOKEN_PLAN_API_KEY",
        ["qwen-token-plan-cn"] = "QWEN_TOKEN_PLAN_CN_API_KEY",
        ["xiaomi"] = "XIAOMI_API_KEY",
        ["xiaomi-mimo"] = "XIAOMI_API_KEY",
        ["xiaomi-token-plan"] = "XIAOMI_TOKEN_PLAN_CN_API_KEY",
        ["xiaomi-token-plan-ams"] = "XIAOMI_TOKEN_PLAN_AMS_API_KEY",
        ["xiaomi-token-plan-sgp"] = "XIAOMI_TOKEN_PLAN_SGP_API_KEY",
        ["amazon-bedrock"] = null,
        ["azure"] = "AZURE_OPENAI_API_KEY",
        ["google-vertex"] = "GOOGLE_CLOUD_API_KEY",
        ["cloudflare-ai-gateway"] = "CLOUDFLARE_API_KEY",
        ["cloudflare-workers-ai"] = "CLOUDFLARE_API_KEY",
    };

    public static bool IsBuiltin(string providerId) => EnvVars.ContainsKey(providerId);

    /// <summary>给出该 provider 可用的环境变量引用提示（可能为 null）。</summary>
    public static string? SuggestEnvReference(string providerId) =>
        EnvVars.TryGetValue(providerId, out var env) && !string.IsNullOrEmpty(env) ? "$" + env : null;
}