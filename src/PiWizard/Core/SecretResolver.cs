namespace PiWizard.Core;

public enum SecretKind
{
    Empty,
    Literal,
    EnvRef,
    Command,
}

/// <summary>解析后的密钥：Value 为 null 时 Problem 说明原因。</summary>
public sealed record ResolvedSecret(SecretKind Kind, string? Value, string? Problem);

/// <summary>
/// pi 的 apiKey 支持三种写法：字面量、"$NAME" 环境变量引用、"!command"。
/// PiWizard 只读取字面量和 $ENV；!command 永不自动执行。
/// </summary>
public static class SecretResolver
{
    public static SecretKind Classify(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return SecretKind.Empty;
        return raw[0] switch
        {
            '$' => SecretKind.EnvRef,
            '!' => SecretKind.Command,
            _ => SecretKind.Literal,
        };
    }

    public static ResolvedSecret Resolve(string? raw)
    {
        switch (Classify(raw))
        {
            case SecretKind.Empty:
                return new ResolvedSecret(SecretKind.Empty, null, null);
            case SecretKind.Literal:
                return new ResolvedSecret(SecretKind.Literal, raw, null);
            case SecretKind.EnvRef:
            {
                var name = raw![1..].Trim();
                if (string.IsNullOrEmpty(name))
                    return new ResolvedSecret(SecretKind.EnvRef, null, "环境变量名为空");
                var value = Environment.GetEnvironmentVariable(name);
                return string.IsNullOrEmpty(value)
                    ? new ResolvedSecret(SecretKind.EnvRef, null, $"环境变量 {name} 未设置")
                    : new ResolvedSecret(SecretKind.EnvRef, value, null);
            }
            default:
                return new ResolvedSecret(SecretKind.Command, null, "apiKey 是 !command 形式，PiWizard 不会自动执行命令，已跳过上游探测");
        }
    }

    /// <summary>给界面看的来源描述（不含明文）。</summary>
    public static string Describe(string? raw) => Classify(raw) switch
    {
        SecretKind.Empty => "未设置",
        SecretKind.EnvRef => $"{raw}（环境变量）",
        SecretKind.Command => "!command（探测时不执行）",
        _ => "明文",
    };

    /// <summary>打码展示：$ENV / !command 原样显示（本身不是秘密），字面量只露头尾。</summary>
    public static string Mask(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        if (Classify(raw) != SecretKind.Literal) return raw;
        if (raw.Length <= 8) return new string('•', raw.Length);
        return raw[..3] + "••••" + raw[^4..];
    }
}