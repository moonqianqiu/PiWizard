using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace PiWizard.Core;

public sealed record UpstreamModel(string Id, string? Name, ModelMetadata? Meta)
{
    /// <summary>用于填充 / 更新预览的完整元数据：把上游单独的 name 字段合入，并由档位映射补齐 reasoning。</summary>
    public ModelMetadata? EffectiveMeta
    {
        get
        {
            var meta = Meta ?? new ModelMetadata();
            if (!string.IsNullOrWhiteSpace(Name)) meta = meta with { Name = Name };
            if (meta.Reasoning is null && meta.ThinkingLevelMap is not null) meta = meta with { Reasoning = true };
            return meta.HasAny ? meta : null;
        }
    }
}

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
    private const int MaxPages = 20;

    private static bool IsBuiltinProvider(string? providerId) =>
        BuiltinProviders.IsBuiltin(providerId?.Trim() ?? "");

    public static string? ResolveBaseUrl(string? api, string? providerId, string? providerBaseUrl)
    {
        if (!string.IsNullOrWhiteSpace(providerBaseUrl)) return providerBaseUrl.Trim();
        var family = AiApis.Family(api);
        if (family == "unknown") return null;

        var (_, builtinBase) = BuiltinProviders.ResolveEndpointDefaults(providerId, api);
        if (!string.IsNullOrWhiteSpace(builtinBase)) return builtinBase;

        // 已知内置 Provider 但找不到对应协议的默认地址时，不再误落到 OpenAI 公共端点。
        if (IsBuiltinProvider(providerId)) return null;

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
        var (defaultApi, _) = BuiltinProviders.ResolveEndpointDefaults(providerId, api);
        var effectiveApi = string.IsNullOrWhiteSpace(api) ? defaultApi : api.Trim();
        var family = AiApis.Family(effectiveApi);
        var builtinProvider = IsBuiltinProvider(providerId);
        if (family == "unknown")
        {
            if (!string.IsNullOrWhiteSpace(effectiveApi))
                return UpstreamResult.Fail($"该 API 类型（{effectiveApi}）暂不支持上游探测（支持 openai-completions / openai-responses / anthropic-messages / google-generative-ai）");
            var error = builtinProvider
                ? $"内置 Provider \"{providerId}\" 缺少可用的默认 api，请在 Provider 中显式填写 api 与 baseUrl"
                : "未设置 api，无法探测上游";
            return UpstreamResult.Fail(error);
        }

        var baseUrl = ResolveBaseUrl(effectiveApi, providerId, providerBaseUrl);
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            var error = builtinProvider && string.IsNullOrWhiteSpace(providerBaseUrl)
                ? $"内置 Provider \"{providerId}\" 缺少可用的默认 baseUrl，请在 Provider 中显式填写 baseUrl"
                : "缺少 baseUrl，无法探测上游";
            return UpstreamResult.Fail(error);
        }

        var secret = SecretResolver.Resolve(apiKeyRaw);
        if (secret.Problem is not null)
            return UpstreamResult.Fail(secret.Problem);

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
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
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

        var (body, error) = await ReadBodyAsync(req, http, ct);
        if (error is not null) return UpstreamResult.Fail(error);

        var root = TryParse(body!);
        var arr = root is JsonObject ro ? (ro["data"] as JsonArray ?? ro["models"] as JsonArray) : root as JsonArray;
        if (arr is null)
            return UpstreamResult.Fail("上游响应格式无法识别（找不到 data/models 数组）");

        var list = new List<UpstreamModel>();
        foreach (var item in arr)
        {
            if (item is not JsonObject o) continue;
            var id = J.Str(o, "id") ?? J.Str(o, "name");
            if (string.IsNullOrWhiteSpace(id)) continue;
            var meta = ExtractOpenAiMeta(o);
            list.Add(new UpstreamModel(id!, DisplayNameOrNull(id!, J.Str(o, "name")), meta is { HasAny: true } ? meta : null));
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

        var thinkingMap = ExtractThinkingMap(o);
        var reasoningNode = o["reasoning"];
        var reasoning = J.ToBool(reasoningNode);
        if (reasoning is null && reasoningNode is JsonObject robj)
            reasoning = J.ToBool(robj["supported"]) ?? true;
        if (reasoning is null && o["capabilities"] is JsonObject cap)
        {
            reasoning = J.ToBool(cap["reasoning"]);
            if (reasoning is null && cap["reasoning_options"] is JsonArray capOpts && capOpts.Count > 0)
                reasoning = true;
        }
        if (reasoning is null && o["supported_parameters"] is JsonArray sp &&
            sp.OfType<JsonValue>().Any(v => v.TryGetValue<string>(out var ps) &&
                ps is "reasoning" or "reasoning_effort" or "include_reasoning" or "thinking"))
        {
            reasoning = true;
        }
        if (reasoning is null && thinkingMap is not null) reasoning = true;

        var toggleOnly = reasoning == true
                         && thinkingMap is null
                         && !SupportsEffortParameter(o)
                         && (HasToggleOnlyOptions(o) || HasExplicitEmptyLevelArrays(o));
        if (toggleOnly) thinkingMap = ReasoningLevelMapper.CreateToggleOnlyMap();

        var modalities = (o["architecture"] as JsonObject)?["input_modalities"] as JsonArray
                         ?? (o["modalities"] as JsonObject)?["input"] as JsonArray
                         ?? o["input_modalities"] as JsonArray;
        var input = ModelMetadata.ParseInputModalities(modalities);

        var pr = o["pricing"] as JsonObject;
        var ci = ToPerMillion(Price(pr, "prompt", "input"));
        var co = ToPerMillion(Price(pr, "completion", "output"));
        var cr = ToPerMillion(Price(pr, "input_cache_read", "cache_read"));
        var cw = ToPerMillion(Price(pr, "input_cache_write", "cache_write"));

        return new ModelMetadata
        {
            ContextWindow = ctx,
            MaxTokens = maxTok,
            Reasoning = reasoning,
            ThinkingLevelMap = thinkingMap,
            ReasoningToggleOnly = toggleOnly,
            Input = input,
            CostInput = ci,
            CostOutput = co,
            CostCacheRead = cr,
            CostCacheWrite = cw,
        };
    }

    /// <summary>
    /// 尽量识别上游模型对象里的推理档位描述：直接 thinkingLevelMap、reasoning_options、
    /// 常见档位数组以及 capabilities 下的同名字段。识别不到时返回 null（后续不覆盖现有配置）。
    /// </summary>
    private static Dictionary<string, string?>? ExtractThinkingMap(JsonObject o) =>
        FromDirectOrOptions(o["thinkingLevelMap"], o["reasoning_options"])
        ?? FromEffortArrays(o)
        ?? FromNestedReasoningObject(o["reasoning"])
        ?? FromNestedObject(o["capabilities"])
        ?? FromNestedObject(o["capability"]);

    private static Dictionary<string, string?>? FromDirectOrOptions(JsonNode? direct, JsonNode? options) =>
        ReasoningLevelMapper.FromThinkingLevelMapNode(direct) ?? ReasoningLevelMapper.FromReasoningOptions(options);

    private static readonly string[] EffortArrayKeys = { "reasoning_effort_levels", "reasoning_efforts", "supported_reasoning_efforts", "reasoning_levels", "supported_reasoning_levels", "thinking_levels" };

    private static Dictionary<string, string?>? FromEffortArrays(JsonObject o)
    {
        foreach (var key in EffortArrayKeys)
        {
            if (o[key] is not JsonArray arr) continue;
            var values = ReadStringArray(arr);
            var map = ReasoningLevelMapper.FromEffortValues(values);
            if (map is not null) return map;
        }
        return null;
    }

    private static bool SupportsEffortParameter(JsonObject o)
    {
        if (o["supported_parameters"] is not JsonArray sp) return false;
        return sp.OfType<JsonValue>().Any(v => v.TryGetValue<string>(out var ps) &&
            ps is "reasoning_effort" or "reasoning.effort" or "reasoning_efforts" or "thinking_level" or "reasoning_level" or "thinking_budget" or "reasoning_max_tokens");
    }

    private static readonly string[] NestedReasoningArrayKeys = { "levels", "efforts", "values" };

    private static bool HasToggleOnlyOptions(JsonObject o)
    {
        if (ReasoningLevelMapper.IsToggleOnlyReasoningOptions(o["reasoning_options"])) return true;
        foreach (var (container, _) in NestedContainers(o))
        {
            if (ReasoningLevelMapper.IsToggleOnlyReasoningOptions(container["reasoning_options"] ?? container["options"]))
                return true;
        }
        return false;
    }

    /// <summary>按解析器支持的嵌套路径遍历 capabilities / capability / reasoning 子对象。</summary>
    private static IEnumerable<(JsonObject Obj, bool IsReasoning)> NestedContainers(JsonObject root)
    {
        var pending = new Stack<(JsonObject Obj, bool IsReasoning)>();
        void Push(JsonNode? node, bool isReasoning)
        {
            if (node is JsonObject obj) pending.Push((obj, isReasoning));
        }

        Push(root["reasoning"], true);
        Push(root["capabilities"], false);
        Push(root["capability"], false);

        while (pending.Count > 0)
        {
            var container = pending.Pop();
            yield return container;
            Push(container.Obj["reasoning"], true);
            Push(container.Obj["capabilities"], false);
            Push(container.Obj["capability"], false);
        }
    }

    /// <summary>上游明确给出档位列表字段，但其中没有任何有效档位值（例如 "reasoning_levels": []）。</summary>
    private static bool HasExplicitEmptyLevelArrays(JsonObject o)
    {
        var sawArray = false;
        if (!CheckLevelArrays(o, includeReasoningLists: false, ref sawArray)) return false;
        foreach (var (obj, isReasoning) in NestedContainers(o))
        {
            if (!CheckLevelArrays(obj, isReasoning, ref sawArray)) return false;
        }
        return sawArray;
    }

    private static bool CheckLevelArrays(JsonObject obj, bool includeReasoningLists, ref bool sawArray)
    {
        IEnumerable<string> keys = includeReasoningLists
            ? EffortArrayKeys.Concat(NestedReasoningArrayKeys)
            : EffortArrayKeys;
        foreach (var key in keys)
        {
            if (obj[key] is not JsonArray arr) continue;
            sawArray = true;
            if (ReadStringArray(arr).Count > 0) return false;
        }
        return true;
    }

    private static Dictionary<string, string?>? FromNestedReasoningObject(JsonNode? node)
    {
        if (node is not JsonObject obj) return null;
        if (FromNestedObject(obj) is { } nested) return nested;
        foreach (var key in NestedReasoningArrayKeys)
        {
            if (FromStringListProperty(obj, key) is { } map) return map;
        }
        return null;
    }

    private static Dictionary<string, string?>? FromNestedObject(JsonNode? node)
    {
        if (node is not JsonObject obj) return null;
        return FromDirectOrOptions(obj["thinkingLevelMap"], obj["reasoning_options"] ?? obj["options"])
               ?? FromNestedReasoningObject(obj["reasoning"])
               ?? FromEffortArrays(obj);
    }

    private static Dictionary<string, string?>? FromStringListProperty(JsonObject o, string key)
    {
        if (o[key] is not JsonArray arr) return null;
        return ReasoningLevelMapper.FromEffortValues(ReadStringArray(arr));
    }

    private static List<string> ReadStringArray(JsonArray arr) =>
        arr.OfType<JsonValue>()
            .Select(v => v.TryGetValue<string>(out var s) ? s : null)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s!)
            .ToList();

    // ---------- Anthropic ----------

    private static async Task<UpstreamResult> FetchAnthropicAsync(string baseUrl, string? key, JsonObject? customHeaders, HttpClient http, CancellationToken ct)
    {
        var b = baseUrl.TrimEnd('/');
        var modelsUrl = b.EndsWith("/v1", StringComparison.OrdinalIgnoreCase) ? b + "/models" : b + "/v1/models";

        var list = new List<UpstreamModel>();
        string? afterId = null;
        for (var page = 0; page < MaxPages; page++)
        {
            var url = modelsUrl + "?limit=1000" + (afterId is not null ? "&after_id=" + Uri.EscapeDataString(afterId) : "");
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrEmpty(key))
                req.Headers.TryAddWithoutValidation("x-api-key", key);
            req.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
            ApplyCustomHeaders(req, customHeaders);

            var (body, error) = await ReadBodyAsync(req, http, ct);
            if (error is not null) return UpstreamResult.Fail(error);

            if (TryParse(body!) is not JsonObject ro || ro["data"] is not JsonArray data)
                return UpstreamResult.Fail("Anthropic 响应格式无法识别（找不到 data 数组）");

            foreach (var item in data)
            {
                if (item is not JsonObject o) continue;
                var id = J.Str(o, "id");
                if (string.IsNullOrWhiteSpace(id)) continue;
                var meta = ExtractOpenAiMeta(o);
                list.Add(new UpstreamModel(id!, DisplayNameOrNull(id!, J.Str(o, "display_name")), meta is { HasAny: true } ? meta : null));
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
        for (var page = 0; page < MaxPages; page++)
        {
            var url = modelsUrl + "?pageSize=1000" + (pageToken is not null ? "&pageToken=" + Uri.EscapeDataString(pageToken) : "");
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrEmpty(key))
                req.Headers.TryAddWithoutValidation("x-goog-api-key", key);
            ApplyCustomHeaders(req, customHeaders);

            var (body, error) = await ReadBodyAsync(req, http, ct);
            if (error is not null) return UpstreamResult.Fail(error);

            if (TryParse(body!) is not JsonObject ro || ro["models"] is not JsonArray models)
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

                var ctx = FirstLong(m, "inputTokenLimit");
                var maxTok = FirstLong(m, "outputTokenLimit");
                var (reasoning, thinkingMap, toggleOnly) = ReasoningLevelMapper.ResolveReasoning(J.ToBool(m["reasoning"]), m["reasoning_options"]);
                var meta = ctx is not null || maxTok is not null || reasoning is not null || thinkingMap is not null
                    ? new ModelMetadata { ContextWindow = ctx, MaxTokens = maxTok, Reasoning = reasoning, ThinkingLevelMap = thinkingMap, ReasoningToggleOnly = toggleOnly }
                    : null;
                list.Add(new UpstreamModel(id, DisplayNameOrNull(id, J.Str(m, "displayName")), meta));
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

    private static async Task<(string? Body, string? Error)> ReadBodyAsync(
        HttpRequestMessage req, HttpClient http, CancellationToken ct)
    {
        using var resp = await http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        return resp.IsSuccessStatusCode
            ? (body, null)
            : (null, $"上游返回 HTTP {(int)resp.StatusCode}：{Snippet(body)}");
    }

    private static string? DisplayNameOrNull(string id, string? name) =>
        string.IsNullOrWhiteSpace(name) || name == id ? null : name;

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

    private static long? FirstLong(JsonObject o, params string[] keys)
    {
        foreach (var k in keys)
        {
            var l = J.Long(o, k);
            if (l is > 0) return l;
        }
        return null;
    }

    private static decimal? Price(JsonObject? pricing, string primaryKey, string fallbackKey) =>
        pricing is null ? null : J.ToDecimal(pricing[primaryKey]) ?? J.ToDecimal(pricing[fallbackKey]);

    /// <summary>价格换算：OpenRouter 风格是"每 token 美元"（极小的小数），×1e6 变成每百万 token；已经偏大的值视为每百万 token 原样保留。</summary>
    private static decimal? ToPerMillion(decimal? v)
    {
        if (v is not { } x) return null;
        return x > 0m && x < 0.01m ? Math.Round(x * 1_000_000m, 6) : x;
    }
}