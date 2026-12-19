using System.Text.RegularExpressions;

namespace PiWizard.Core;

public sealed record MatchCandidate(CatalogEntry Entry, int Score, string Reason);

/// <summary>
/// models.dev 匹配：精确 id → 去掉 "xxx/" 前缀 → 小写/分隔符归一化 → 模糊候选。
/// </summary>
public static partial class ModelMatcher
{
    public static IReadOnlyList<MatchCandidate> Match(ModelsDevCatalog catalog, string modelId, int limit = 30)
    {
        if (string.IsNullOrWhiteSpace(modelId)) return Array.Empty<MatchCandidate>();

        var raw = modelId.Trim();
        var normRaw = Normalize(raw);
        var normStripped = Normalize(StripVendor(raw));
        var scored = new List<MatchCandidate>();

        foreach (var e in catalog.Entries)
        {
            var eNorm = Normalize(e.ModelId);
            var eStripped = Normalize(StripVendor(e.ModelId));
            int score;
            string reason;

            if (string.Equals(raw, e.ModelId, StringComparison.Ordinal))
            {
                score = 1000;
                reason = "ID 完全一致";
            }
            else if (normStripped == eStripped)
            {
                score = 850;
                reason = "归一化后一致";
            }
            else if (normRaw == eNorm)
            {
                score = 840;
                reason = "归一化后一致";
            }
            else
            {
                // 极短 ID（如 o1 / r1）做模糊/包含匹配会命中大量无关的长模型名，只保留精确与归一化匹配
                if (normStripped.Length < 4) continue;
                var sim = Similarity(normStripped, eStripped);
                if (sim < 0.62) continue;
                score = (int)(sim * 600);
                reason = "模糊匹配";
            }

            scored.Add(new MatchCandidate(e, score, reason));
        }

        return scored
            .OrderByDescending(c => c.Score)
            .ThenBy(c => c.Entry.ModelId.Length)
            .ThenBy(c => c.Entry.ProviderId, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .ToList();
    }

    /// <summary>去掉最后一个 '/' 之前的前缀，如 "minimax-code/MiniMax-M3.1-Flash" → "MiniMax-M3.1-Flash"。</summary>
    public static string StripVendor(string id)
    {
        var i = id.LastIndexOf('/');
        return i >= 0 && i < id.Length - 1 ? id[(i + 1)..] : id;
    }

    /// <summary>小写，并把分隔符（空格、下划线、连字符等）折叠成单个 '-'；保留数字和点（版本号）。</summary>
    public static string Normalize(string id)
    {
        var lower = id.Trim().ToLowerInvariant();
        var replaced = SeparatorRegex().Replace(lower, "-");
        return replaced.Trim('-');
    }

    private static double Similarity(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0) return 0;
        if (a == b) return 1;

        var maxLen = Math.Max(a.Length, b.Length);
        var dist = Levenshtein(a, b);
        var sim = 1.0 - (double)dist / maxLen;

        if (a.Contains(b, StringComparison.Ordinal) || b.Contains(a, StringComparison.Ordinal))
        {
            var ratio = (double)Math.Min(a.Length, b.Length) / maxLen;
            sim = Math.Max(sim, 0.7 + 0.3 * ratio);
        }
        return sim;
    }

    private static int Levenshtein(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) prev[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }

    [GeneratedRegex("[^a-z0-9.]+")]
    private static partial Regex SeparatorRegex();
}