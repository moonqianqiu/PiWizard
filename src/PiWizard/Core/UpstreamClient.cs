using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace PiWizard.Core;

public sealed record UpstreamModel(string Id, string? Name, ModelMetadata? Meta);

public sealed record UpstreamResult(bool Success, string? Error, IReadOnlyList<UpstreamModel> Models)
{
    public static UpstreamResult Fail(string error) => new(false, error, Array.Empty<UpstreamModel>());
}

/// <summary>
/// 上游模型列表探测：
/// - OpenAI 兼容：GET {baseUrl}/models（Bearer）
/// - Anthropic：GET {baseUrl}/v1/models（x-api-key + anthropic-version，分页）
/// - Gemini：GET {baseUrl}/v1beta/models（x-goog-api-key，分页）
/// 上游响应里若带有上下文/价格/模态等元数据（如 OpenRouter 风格）会尽量解析，解析不到就留空。
/// </summary>
public static class UpstreamClient
{
    private static readonly Dictionary<string, string> OpenAiCompatDefaults = new(StringComparer.OrdinalIgnoreCase)
    {
        ["openai"] = "https://api.openai.com/v1",
        ["openrouter"] = "https://openrouter.ai/api/v1",
        ["deepseek"] = "https://api.deepseek.com/v1",
    };

    public static string? ResolveBaseUrl(string? api, string? providerId, string? providerBaseUrl)
    {
        if (!string.IsNullOrWhiteSpace(providerBaseUrl)) return providerBaseUrl.Trim();
        var family = AiApis.Family(api);
        if (family == "openai" && providerId is not null && OpenAiCompatDefaults.TryGetValue(providerId, out var u)) return u;
        return family switch
        {
            "openai" => "https://api.openai.com/v1",
            "anthropic" => "https://api.anthropic.com",
            "gemini" => "https://generativelanguage.googleapis.com",
            _ => null,
        };
    }

    public static async Task<UpstreamResult> FetchAsync(
        string? api, string? providerId, string? providerBaseUrl, string? apiKeyRaw,
        JsonObject? customHeaders, HttpClient http, CancellationToken ct = default)
    {
        var family = AiApis.Family(api);
        if (family == "unknown")
            return UpstreamResult.Fail(string.IsNullOrWhiteSpace(api)
                ? "未设置 api，无法探测上游"
                : $"该 API 类型（{api}）暂不支持上游探测（支持 openai-completions / openai-responses / anthropic-messages / google-generative-ai）");

        var baseUrl = ResolveBaseUrl(api, providerId, providerBaseUrl);
        if (string.IsNullOrWhiteSpace(baseUrl))
            return UpstreamResult.Fail("缺少 baseUrl，无法探测上游");

        var secret = SecretResolver.Resolve(apiKeyRaw);
        if (secret.Kind == SecretKind.Command)
            return UpstreamResult.Fail(secret.Problem!);
        if (secret.Kind == SecretKind.EnvRef && secret.Problem is not null)
            return UpstreamResult.Fail(secret.Problem!);

        try
        {
            var result = family switch
            {
                "anthropic" => await FetchAnthropicAsync(baseUrl!, secret.Value, customHeaders, http, ct),
                "gemini" => await FetchGeminiAsync(baseUrl!, secret.Value, customHeaders, http, ct),
                _ => await FetchOpenAiAsync(baseUrl!, secret.Value, customHeaders, http, ct),
            };
            return result.Success ? result with { Models = Deduplicate(result.Models) } : result;
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return UpstreamResult.Fail("请求超时（30 秒）");
        }
        catch (HttpRequestException ex)
        {
            return UpstreamResult.Fail("网络请求失败：" + ex.Message);
        }
        catch (Exception ex)
        {
            return UpstreamResult.Fail("上游探测失败：" + ex.Message);
        }
    }

    // ---------- OpenAI 兼容 ----------

    private static async Task<UpstreamResult> FetchOpenAiAsync(string baseUrl, string? key, JsonObject? customHeaders, HttpClient http, CancellationToken ct)
    {
        var url = baseUrl.TrimEnd('/') + "/models";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrEmpty(key))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        ApplyCustomHeaders(req, customHeaders);

        using var resp = await http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            return UpstreamResult.Fail($"上游返回 HTTP {(int)resp.StatusCode}：{Snippet(body)}");

        var root = TryParse(body);
        var arr = root is JsonObject ro ? (ro["data"] as JsonArray ?? ro["models"] as JsonArray) : root as JsonArray;
        if (arr is null)
            return UpstreamResult.Fail("上游响应格式无法识别（找不到 data/models 数组）");

        var list = new List<UpstreamModel>();
        foreach (var item in arr)
        {
            if (item is not JsonObject o) continue;
            var id = J.Str(o, "id") ?? J.Str(o, "name");
            if (string.IsNullOrWhiteSpace(id)) continue;
            var name = J.Str(o, "name");
            var meta = ExtractOpenAiMeta(o);
            list.Add(new UpstreamModel(id!, string.IsNullOrWhiteSpace(name) || name == id ? null : name, meta is { HasAny: true } ? meta : null));
        }
        return new UpstreamResult(true, null, list);
    }

    /// <summary>尽量从各家 OpenAI 兼容 /models 响应里提取常见字段，认不出的就返回 null。</summary>
    private static ModelMetadata? ExtractOpenAiMeta(JsonObject o)
    {
        var top = o["top_provider"] as JsonObject;

        var ctx = FirstLong(o, "context_length", "context_window", "contextWindow", "max_context_length", "max_model_len", "input_token_limit", "inputTokenLimit");
        if (ctx is null && top is not null) ctx = FirstLong(top, "context_length", "context_window");

        var maxTok = FirstLong(o, "max_completion_tokens", "max_output_tokens", "maxCompletionTokens", "output_token_limit", "outputTokenLimit");
        if (maxTok is null && top is not null) maxTok = FirstLong(top, "max_completion_tokens", "max_output_tokens");

        bool? reasoning = null;
        if (o["reasoning"] is JsonValue rv && rv.TryGetValue<bool>(out var rb))
        {
            reasoning = rb;
        }
        else if (o["capabilities"] is JsonObject cap && cap["reasoning"] is JsonValue crv && crv.TryGetValue<bool>(out var crb))
        {
            reasoning = crb;
        }
        else if (o["supported_parameters"] is JsonArray sp)
        {
            foreach (var p in sp)
            {
                if (p is JsonValue pv && pv.TryGetValue<string>(out var ps) &&
                    ps is "reasoning" or "reasoning_effort" or "include_reasoning" or "thinking")
                {
                    reasoning = true;
                    break;
                }
            }
        }

        string[]? input = null;
        if (o["architecture"] is JsonObject arch && arch["input_modalities"] is JsonArray am)
            input = FilterModalities(am);
        else if (o["modalities"] is JsonObject mod && mod["input"] is JsonArray mi)
            input = FilterModalities(mi);
        else if (o["input_modalities"] is JsonArray im)
            input = FilterModalities(im);

        decimal? ci = null, co = null, cr = null, cw = null;
        if (o["pricing"] is JsonObject pr)
        {
            ci = ToPerMillion(Num(pr["prompt"]) ?? Num(pr["input"]));
            co = ToPerMillion(Num(pr["completion"]) ?? Num(pr["output"]));
            cr = ToPerMillion(Num(pr["input_cache_read"]) ?? Num(pr["cache_read"]));
            cw = ToPerMillion(Num(pr["input_cache_write"]) ?? Num(pr["cache_write"]));
        }

        return new ModelMetadata
        {
            ContextWindow = ctx,
            MaxTokens = maxTok,
            Reasoning = reasoning,
            Input = input,
            CostInput = ci,
            CostOutput = co,
            CostCacheRead = cr,
            CostCacheWrite = cw,
        };
    }

    private static string[]? FilterModalities(JsonArray arr)
    {
        var vals = arr.OfType<JsonValue>()
            .Select(v => v.TryGetValue<string>(out var s) ? s : null)
            .Where(s => s is "text" or "image")
            .Select(s => s!)
            .Distinct()
            .ToArray();
        return vals.Length > 0 ? vals : null;
    }

    // ---------- Anthropic ----------

    private static async Task<UpstreamResult> FetchAnthropicAsync(string baseUrl, string? key, JsonObject? customHeaders, HttpClient http, CancellationToken ct)
    {
        var b = baseUrl.TrimEnd('/');
        var modelsUrl = b.EndsWith("/v1", StringComparison.OrdinalIgnoreCase) ? b + "/models" : b + "/v1/models";

        var list = new List<UpstreamModel>();
        string? afterId = null;
        for (var page = 0; page < 20; page++)
        {
            var url = modelsUrl + "?limit=1000" + (afterId is not null ? "&after_id=" + Uri.EscapeDataString(afterId) : "");
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrEmpty(key))
                req.Headers.TryAddWithoutValidation("x-api-key", key);
            req.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
            ApplyCustomHeaders(req, customHeaders);

            using var resp = await http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
                return UpstreamResult.Fail($"上游返回 HTTP {(int)resp.StatusCode}：{Snippet(body)}");

            if (TryParse(body) is not JsonObject ro || ro["data"] is not JsonArray data)
                return UpstreamResult.Fail("Anthropic 响应格式无法识别（找不到 data 数组）");

            foreach (var item in data)
            {
                if (item is not JsonObject o) continue;
                var id = J.Str(o, "id");
                if (string.IsNullOrWhiteSpace(id)) continue;
                var display = J.Str(o, "display_name");
                list.Add(new UpstreamModel(id!, string.IsNullOrWhiteSpace(display) || display == id ? null : display, null));
            }

            var hasMore = ro["has_more"] is JsonValue hv && hv.TryGetValue<bool>(out var hb) && hb;
            afterId = J.Str(ro, "last_id");
            if (!hasMore || string.IsNullOrEmpty(afterId)) break;
        }
        return new UpstreamResult(true, null, list);
    }

    // ---------- Gemini ----------

    private static async Task<UpstreamResult> FetchGeminiAsync(string baseUrl, string? key, JsonObject? customHeaders, HttpClient http, CancellationToken ct)
    {
        var b = baseUrl.TrimEnd('/');
        string modelsUrl;
        if (b.EndsWith("/v1beta", StringComparison.OrdinalIgnoreCase) || b.EndsWith("/v1alpha", StringComparison.OrdinalIgnoreCase) || b.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
            modelsUrl = b + "/models";
        else
            modelsUrl = b + "/v1beta/models";

        var list = new List<UpstreamModel>();
        string? pageToken = null;
        for (var page = 0; page < 20; page++)
        {
            var url = modelsUrl + "?pageSize=1000" + (pageToken is not null ? "&pageToken=" + Uri.EscapeDataString(pageToken) : "");
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrEmpty(key))
                req.Headers.TryAddWithoutValidation("x-goog-api-key", key);
            ApplyCustomHeaders(req, customHeaders);

            using var resp = await http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
                return UpstreamResult.Fail($"上游返回 HTTP {(int)resp.StatusCode}：{Snippet(body)}");

            if (TryParse(body) is not JsonObject ro || ro["models"] is not JsonArray models)
                return UpstreamResult.Fail("Gemini 响应格式无法识别（找不到 models 数组）");

            foreach (var item in models)
            {
                if (item is not JsonObject m) continue;
                var rawName = J.Str(m, "name");
                if (string.IsNullOrWhiteSpace(rawName)) continue;
                var id = rawName.StartsWith("models/", StringComparison.Ordinal) ? rawName["models/".Length..] : rawName;

                // 过滤掉只支持 embedding 等非对话用途的模型
                if (m["supportedGenerationMethods"] is JsonArray methods && methods.Count > 0)
                {
                    var supportsChat = methods.OfType<JsonValue>()
                        .Any(v => v.TryGetValue<string>(out var s) && s == "generateContent");
                    if (!supportsChat) continue;
                }

                var display = J.Str(m, "displayName");
                var ctx = FirstLong(m, "inputTokenLimit");
                var maxTok = FirstLong(m, "outputTokenLimit");
                var meta = ctx is not null || maxTok is not null
                    ? new ModelMetadata { ContextWindow = ctx, MaxTokens = maxTok }
                    : null;
                list.Add(new UpstreamModel(id, string.IsNullOrWhiteSpace(display) || display == id ? null : display, meta));
            }

            pageToken = J.Str(ro, "nextPageToken");
            if (string.IsNullOrEmpty(pageToken)) break;
        }
        return new UpstreamResult(true, null, list);
    }

    // ---------- 通用小工具 ----------

    /// <summary>按 ID 去重并保留首次出现的顺序（分页重叠或上游重复条目）；重复项补齐名称与缺失元数据。</summary>
    private static IReadOnlyList<UpstreamModel> Deduplicate(IReadOnlyList<UpstreamModel> models)
    {
        var result = new List<UpstreamModel>(models.Count);
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var m in models)
        {
            if (!index.TryGetValue(m.Id, out var i))
            {
                index[m.Id] = result.Count;
                result.Add(m);
                continue;
            }

            var existing = result[i];
            result[i] = existing with
            {
                Name = existing.Name ?? m.Name,
                Meta = existing.Meta is null ? m.Meta : existing.Meta.MergeOver(m.Meta),
            };
        }
        return result;
    }

    private static void ApplyCustomHeaders(HttpRequestMessage req, JsonObject? headers)
    {
        if (headers is null) return;
        foreach (var (k, v) in headers)
        {
            if (v is not JsonValue val || !val.TryGetValue<string>(out var raw)) continue;
            var resolved = SecretResolver.Resolve(raw);
            // $ENV 能解就带上；!command 不执行，直接跳过这一条 header
            if (resolved.Kind == SecretKind.Command || resolved.Value is null) continue;
            req.Headers.TryAddWithoutValidation(k, resolved.Value);
        }
    }

    private static JsonNode? TryParse(string text)
    {
        try { return JsonNode.Parse(text); }
        catch { return null; }
    }

    private static string Snippet(string body)
    {
        var s = body.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return s.Length <= 200 ? s : s[..200] + "…";
    }

    private static decimal? Num(JsonNode? node) => J.ToDecimal(node);

    private static long? ToLong(JsonNode? node) => J.ToLong(node);

    private static long? FirstLong(JsonObject o, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (o.TryGetPropertyValue(k, out var n))
            {
                var l = ToLong(n);
                if (l is > 0) return l;
            }
        }
        return null;
    }

    /// <summary>价格换算：OpenRouter 风格是"每 token 美元"（极小的小数），×1e6 变成每百万 token；已经偏大的值视为每百万 token 原样保留。</summary>
    private static decimal? ToPerMillion(decimal? v)
    {
        if (v is null) return null;
        if (v.Value <= 0m) return v.Value;
        return v.Value < 0.01m ? Math.Round(v.Value * 1_000_000m, 6) : v.Value;
    }
}