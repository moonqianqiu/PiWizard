using System.Text.Json.Nodes;
using PiWizard.Core;

namespace PiWizard.Tests;

public class ModelsValidatorTests
{
    private static JsonObject Parse(string json) => (JsonObject)JsonNode.Parse(json)!;

    [Fact]
    public void Missing_id_is_error()
    {
        var root = Parse("""
        {"providers":{"p":{"baseUrl":"https://x/v1","api":"openai-completions","models":[{"name":"no id"}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => i.IsError && i.Message.Contains("缺少 id"));
    }

    [Fact]
    public void Duplicate_ids_are_error()
    {
        var root = Parse("""
        {"providers":{"p":{"baseUrl":"https://x/v1","api":"openai-completions","models":[{"id":"dup"},{"id":"dup"}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => i.IsError && i.Message.Contains("重复的模型 id"));
    }

    [Fact]
    public void Custom_provider_without_baseUrl_and_api_is_error()
    {
        var root = Parse("""
        {"providers":{"my-proxy":{"models":[{"id":"m1"}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => i.IsError && i.Message.Contains("缺少 baseUrl"));
        Assert.Contains(issues, i => i.IsError && i.Message.Contains("缺少 api"));
    }

    [Fact]
    public void Model_level_overrides_satisfy_custom_provider_requirements()
    {
        var root = Parse("""
        {"providers":{"my-proxy":{"models":[{"id":"m1","baseUrl":"https://x/v1","api":"openai-completions"}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.DoesNotContain(issues, i => i.IsError);
    }

    [Fact]
    public void Builtin_provider_without_baseUrl_is_ok()
    {
        var root = Parse("""
        {"providers":{"openai":{"apiKey":"$OPENAI_API_KEY","models":[{"id":"gpt-x"}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.DoesNotContain(issues, i => i.IsError);
    }

    [Fact]
    public void Unknown_api_is_warning_not_error()
    {
        var root = Parse("""
        {"providers":{"p":{"baseUrl":"https://x/v1","api":"weird-api","models":[{"id":"m1"}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("未知 api"));
        Assert.DoesNotContain(issues, i => i.IsError);
    }

    [Fact]
    public void Cost_missing_required_fields_is_warning()
    {
        var root = Parse("""
        {"providers":{"p":{"baseUrl":"https://x/v1","api":"openai-completions","models":[{"id":"m1","cost":{"input":1,"output":2}}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("cost 缺少 cacheRead"));
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("cost 缺少 cacheWrite"));
    }

    [Fact]
    public void ModelOverrides_not_object_is_warning()
    {
        var root = Parse("""
        {"providers":{"openai":{"modelOverrides":{"gpt-x":"oops"}}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("modelOverrides"));
    }

    [Fact]
    public void Input_with_invalid_modality_is_warning()
    {
        var root = Parse("""
        {"providers":{"p":{"baseUrl":"https://x/v1","api":"openai-completions","models":[{"id":"m1","input":["text","audio"]}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("非 text/image"));
    }

    [Fact]
    public void Input_not_an_array_is_warning()
    {
        var root = Parse("""
        {"providers":{"p":{"baseUrl":"https://x/v1","api":"openai-completions","models":[{"id":"m1","input":"text"}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("input 不是数组"));
    }

    [Fact]
    public void Negative_cost_is_warning()
    {
        var root = Parse("""
        {"providers":{"p":{"baseUrl":"https://x/v1","api":"openai-completions","models":[{"id":"m1","cost":{"input":-1,"output":2,"cacheRead":0,"cacheWrite":0}}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("cost.input 不能为负数"));
    }

    [Fact]
    public void Partial_override_cost_does_not_require_all_four_rates()
    {
        var root = Parse("""
        {"providers":{"openai":{"modelOverrides":{"gpt-x":{"cost":{"imageOutput":3}}}}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.DoesNotContain(issues, i => i.Message.Contains("cost 缺少"));
        Assert.DoesNotContain(issues, i => i.Message.Contains("imageOutput"));
    }

    [Fact]
    public void ThinkingLevelMap_values_must_be_string_or_null()
    {
        var root = Parse("""
        {"providers":{"p":{"baseUrl":"https://x/v1","api":"openai-completions","models":[{"id":"m1","reasoning":true,"thinkingLevelMap":{"high":"high","low":null,"max":123}}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("thinkingLevelMap.max"));
        Assert.DoesNotContain(issues, i => i.Message.Contains("thinkingLevelMap.high"));
    }

    [Fact]
    public void Cost_imageOutput_and_tiers_are_validated()
    {
        var root = Parse("""
        {"providers":{"p":{"baseUrl":"https://x/v1","api":"openai-completions","models":[{"id":"m1","cost":{"input":1,"output":2,"cacheRead":0,"cacheWrite":0,"imageOutput":-1,"tiers":[{"inputTokensAbove":200000,"input":2}]}}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("cost.imageOutput"));
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("cost.tiers[0].output"));
    }

    [Fact]
    public void Invalid_headers_and_oauth_are_warnings()
    {
        var root = Parse("""
        {"providers":{"p":{"baseUrl":"","api":"openai-completions","oauth":"other","authHeader":"yes","headers":{"X-Test":123},"models":[{"id":"m1"}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("oauth 仅支持"));
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("启用 oauth 时缺少 baseUrl"));
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("authHeader 必须是布尔值"));
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("headers.X-Test 必须是字符串"));
    }

    [Fact]
    public void Google_vertex_api_is_known()
    {
        var root = Parse("""
        {"providers":{"google-vertex":{"baseUrl":"https://example/v1","api":"google-vertex","models":[{"id":"gemini-x"}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.DoesNotContain(issues, i => i.Message.Contains("未知 api"));
    }

    [Fact]
    public void Non_positive_context_and_max_tokens_are_warnings()
    {
        var root = Parse("""
        {"providers":{"p":{"baseUrl":"https://x/v1","api":"openai-completions","models":[{"id":"m1","contextWindow":0,"maxTokens":"big"}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("contextWindow 必须是正数"));
        Assert.Contains(issues, i => !i.IsError && i.Message.Contains("maxTokens 必须是正数"));
    }

    [Fact]
    public void Numeric_strings_are_rejected_for_number_fields()
    {
        var root = Parse("""
        {"providers":{"p":{"baseUrl":"https://x/v1","api":"openai-completions","models":[{"id":"m1","contextWindow":"128000","maxTokens":"4096","cost":{"input":"1","output":2,"cacheRead":0,"cacheWrite":0}}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => i.Message.Contains("contextWindow 必须是正数"));
        Assert.Contains(issues, i => i.Message.Contains("maxTokens 必须是正数"));
        Assert.Contains(issues, i => i.Message.Contains("cost.input 必须是数字"));
        Assert.DoesNotContain(issues, i => i.Message.Contains("cost 缺少 input"));
    }

    [Fact]
    public void Jpeg_quality_must_be_an_integer_in_range()
    {
        var root = Parse("""
        {"providers":{"p":{"baseUrl":"https://x/v1","api":"openai-completions","models":[{"id":"m1","inputLimits":{"images":{"resize":{"jpegQuality":85.5}}}}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => i.Message.Contains("jpegQuality"));
    }

    [Fact]
    public void Model_cost_missing_field_message_is_not_used_for_wrong_type()
    {
        var root = Parse("""
        {"providers":{"openai":{"modelOverrides":{"gpt-x":{"cost":{"input":"1"}}}}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => i.Message.Contains("cost.input 必须是数字"));
        Assert.DoesNotContain(issues, i => i.Message.Contains("cost 缺少"));
    }

    [Fact]
    public void Provider_string_fields_must_be_non_empty_strings()
    {
        var root = Parse("""
        {"providers":{"p":{"name":123,"baseUrl":"","apiKey":"","api":"openai-completions","models":[{"id":"m1"}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => i.Message.Contains("Provider \"p\" 的 name 必须是字符串"));
        Assert.Contains(issues, i => i.Message.Contains("Provider \"p\" 的 baseUrl 不能为空"));
        Assert.Contains(issues, i => i.Message.Contains("Provider \"p\" 的 apiKey 不能为空"));
    }

    [Fact]
    public void Model_name_and_override_fields_must_be_non_empty_strings()
    {
        var root = Parse("""
        {"providers":{"p":{"baseUrl":"https://x/v1","api":"openai-completions","models":[{"id":"m1","name":"","api":12,"baseUrl":"   "}]}}}
        """);
        var issues = ModelsValidator.Validate(root);
        Assert.Contains(issues, i => i.Message.Contains("的 name 不能为空"));
        Assert.Contains(issues, i => i.Message.Contains("的 api 必须是字符串"));
        Assert.Contains(issues, i => i.Message.Contains("的 baseUrl 不能为空"));
    }
}