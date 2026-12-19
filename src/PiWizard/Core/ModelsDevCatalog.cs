using System.Text;
using System.Text.Json.Nodes;

namespace PiWizard.Core;

public sealed record CatalogEntry(string ProviderId, string ProviderName, string ModelId, string ModelName, ModelMetadata Meta);

public sealed class ModelsDevCatalog
{
    public IReadOnlyList<CatalogEntry> Entries { get; }
    public DateTimeOffset? FetchedAt { get; }

    public ModelsDevCatalog(IReadOnlyList<CatalogEntry> entries, DateTimeOffset? fetchedAt = null)
    {
        Entries = entries;
        FetchedAt = fetchedAt;
    }
}

public sealed record CatalogLoadResult(ModelsDevCatalog? Catalog, bool FromCache, bool Stale, string Message);

/// <summary>models.dev 目录：优先读本地缓存（7 天有效），过期或强制刷新才联网；拉取失败时退回旧缓存。</summary>
public static class ModelsDevLoader
{
    public const string CatalogUrl = "https://models.dev/api.json";
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    public static async Task<CatalogLoadResult> LoadAsync(string cachePath, HttpClient http, bool forceRefresh, CancellationToken ct = default)
    {
        var cacheExists = File.Exists(cachePath);
        var cacheTime = cacheExists ? File.GetLastWriteTimeUtc(cachePath) : default;
        var fresh = cacheExists && (DateTime.UtcNow - cacheTime) < MaxAge;

        if (!forceRefresh && fresh && TryReadCache(cachePath, cacheTime) is { } cached)
            return new CatalogLoadResult(cached, true, false, $"使用本地缓存（{cacheTime.ToLocalTime():MM-dd HH:mm}）");

        try
        {
            using var resp = await http.GetAsync(CatalogUrl, ct);
            resp.EnsureSuccessStatusCode();
            var text = await resp.Content.ReadAsStringAsync(ct);
            var catalog = Parse(text, DateTimeOffset.UtcNow);

            // 缓存写入失败（例如程序目录只读）不应丢弃已经成功拉取到的目录
            var cacheError = await TryWriteCacheAsync(cachePath, text, ct);
            var message = cacheError is null
                ? "已从 models.dev 更新目录"
                : $"已从 models.dev 获取目录（缓存写入失败：{Short(cacheError)}）";
            return new CatalogLoadResult(catalog, false, false, message);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            if (cacheExists && TryReadCache(cachePath, cacheTime) is { } stale)
                return new CatalogLoadResult(stale, true, true, $"models.dev 拉取失败（{Short(ex)}），已退回本地缓存（{cacheTime.ToLocalTime():MM-dd HH:mm}）");
            return new CatalogLoadResult(null, false, false, $"models.dev 不可用（{Short(ex)}）");
        }
    }

    private static ModelsDevCatalog? TryReadCache(string path, DateTime cacheTime)
    {
        try
        {
            return Parse(File.ReadAllText(path, Encoding.UTF8), new DateTimeOffset(cacheTime, TimeSpan.Zero));
        }
        catch
        {
            return null;
        }
    }

    private static async Task<Exception?> TryWriteCacheAsync(string cachePath, string text, CancellationToken ct)
    {
        var tmp = cachePath + ".tmp";
        try
        {
            var cacheDir = Path.GetDirectoryName(cachePath);
            if (!string.IsNullOrEmpty(cacheDir)) Directory.CreateDirectory(cacheDir);
            await File.WriteAllTextAsync(tmp, text, new UTF8Encoding(false), ct);
            File.Move(tmp, cachePath, overwrite: true);
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            TryDelete(tmp);
            throw;
        }
        catch (Exception ex)
        {
            TryDelete(tmp);
            return ex;
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* 清理失败不掩盖原始异常 */ }
    }

    /// <summary>读取缓存文件的最后更新时间（只读本地，不联网）。</summary>
    public static DateTime? GetCacheTime(string cachePath) =>
        File.Exists(cachePath) ? File.GetLastWriteTime(cachePath) : null;

    public static ModelsDevCatalog Parse(string json, DateTimeOffset? fetchedAt = null)
    {
        if (JsonNode.Parse(json) is not JsonObject root)
            throw new InvalidDataException("models.dev 数据不是 JSON 对象");

        var list = new List<CatalogEntry>();
        foreach (var (provId, provNode) in root)
        {
            if (provNode is not JsonObject prov) continue;
            var provName = J.Str(prov, "name") ?? provId;
            if (prov["models"] is not JsonObject models) continue;

            foreach (var (modelId, mNode) in models)
            {
                if (mNode is not JsonObject m) continue;
                var limit = m["limit"] as JsonObject;
                var cost = m["cost"] as JsonObject;
                var (reasoning, thinkingMap, toggleOnly) = ReasoningLevelMapper.ResolveReasoning(J.ToBool(m["reasoning"]), m["reasoning_options"]);

                var meta = new ModelMetadata
                {
                    ContextWindow = J.Long(limit, "context"),
                    MaxTokens = J.Long(limit, "output"),
                    Reasoning = reasoning,
                    ThinkingLevelMap = thinkingMap,
                    ReasoningToggleOnly = toggleOnly,
                    Input = ModelMetadata.ParseInputModalities((m["modalities"] as JsonObject)?["input"]),
                    CostInput = J.Decimal(cost, "input"),
                    CostOutput = J.Decimal(cost, "output"),
                    CostCacheRead = J.Decimal(cost, "cache_read"),
                    CostCacheWrite = J.Decimal(cost, "cache_write"),
                };

                list.Add(new CatalogEntry(provId, provName, modelId, J.Str(m, "name") ?? modelId, meta));
            }
        }

        return new ModelsDevCatalog(list, fetchedAt);
    }

    private static string Short(Exception ex) => ex is TaskCanceledException ? "请求超时" : ex.Message;
}