using System.Text.Json.Nodes;
using PiWizard.Core;
using PiWizard.Dialogs;

namespace PiWizard.Tests;

public class DialogHelpersTests
{
    private static JsonObject Parse(string json) => (JsonObject)JsonNode.Parse(json)!;

    [Fact]
    public void ApplyString_restores_original_when_field_is_reverted_after_an_earlier_apply()
    {
        var orig = Parse("""{"name":"Old"}""");
        var working = (JsonObject)orig.DeepClone();

        DialogHelpers.ApplyString(working, "name", "New", orig);
        Assert.Equal("New", J.Str(working, "name"));

        DialogHelpers.ApplyString(working, "name", "Old", orig);
        Assert.Equal("Old", J.Str(working, "name"));

        // 原文没有该字段：先写入再清空，必须回到“不写入”
        var emptyOrig = Parse("{}");
        var emptyWorking = (JsonObject)emptyOrig.DeepClone();
        DialogHelpers.ApplyString(emptyWorking, "name", "Temp", emptyOrig);
        Assert.Equal("Temp", J.Str(emptyWorking, "name"));
        DialogHelpers.ApplyString(emptyWorking, "name", "  ", emptyOrig);
        Assert.False(emptyWorking.ContainsKey("name"));
    }

    [Fact]
    public void ApplyBool_restores_original_when_reverted_after_an_earlier_apply()
    {
        var orig = Parse("{}");
        var working = (JsonObject)orig.DeepClone();

        DialogHelpers.ApplyBool(working, "reasoning", true, orig);
        Assert.True(J.Bool(working, "reasoning"));

        DialogHelpers.ApplyBool(working, "reasoning", null, orig);
        Assert.False(working.ContainsKey("reasoning"));
    }

    [Fact]
    public void ApplyLong_restores_original_when_reverted_after_an_earlier_apply()
    {
        var orig = Parse("{}");
        var working = (JsonObject)orig.DeepClone();

        Assert.True(DialogHelpers.ApplyLong(working, "contextWindow", "128000", orig, "ctx", out var err));
        Assert.Null(err);
        Assert.Equal(128000L, J.Long(working, "contextWindow"));

        Assert.True(DialogHelpers.ApplyLong(working, "contextWindow", "", orig, "ctx", out err));
        Assert.Null(err);
        Assert.False(working.ContainsKey("contextWindow"));
    }

    [Fact]
    public void ApplyJson_clears_stale_value_even_when_original_had_no_key()
    {
        var orig = Parse("""{"id":"m1"}""");
        var working = (JsonObject)orig.DeepClone();

        Assert.True(DialogHelpers.ApplyJson(working, "compat", """{"a":1}""", orig, "compat", out var err));
        Assert.Null(err);
        Assert.NotNull(working["compat"]);

        Assert.True(DialogHelpers.ApplyJson(working, "compat", "", orig, "compat", out err));
        Assert.Null(err);
        Assert.False(working.ContainsKey("compat"));
    }

    [Fact]
    public void ApplyModality_restores_original_when_reverted_after_an_earlier_apply()
    {
        var orig = Parse("""{"input":["text"]}""");
        var working = (JsonObject)orig.DeepClone();

        DialogHelpers.ApplyModality(working, "input", new[] { "text", "image" }, orig);
        Assert.Equal(new[] { "text", "image" }, ((JsonArray)working["input"]!).Select(n => (string)n!).ToArray());

        DialogHelpers.ApplyModality(working, "input", new[] { "text" }, orig);
        Assert.Equal(new[] { "text" }, ((JsonArray)working["input"]!).Select(n => (string)n!).ToArray());

        // 原文没有 input：先勾选文本再全部取消，应恢复为不写入
        var emptyOrig = Parse("{}");
        var emptyWorking = (JsonObject)emptyOrig.DeepClone();
        DialogHelpers.ApplyModality(emptyWorking, "input", new[] { "text" }, emptyOrig);
        Assert.True(emptyWorking.ContainsKey("input"));
        DialogHelpers.ApplyModality(emptyWorking, "input", Array.Empty<string>(), emptyOrig);
        Assert.False(emptyWorking.ContainsKey("input"));
    }

    [Fact]
    public void ApplyCost_restores_or_removes_cost_when_reverted_after_an_earlier_apply()
    {
        var orig = Parse("""{"id":"m1"}""");
        var working = (JsonObject)orig.DeepClone();
        var boxes = new (string Key, string Text, string Label)[]
        {
            ("input", "1", "价格 input"),
            ("output", "2", "价格 output"),
            ("cacheRead", "0", "价格 cacheRead"),
            ("cacheWrite", "0", "价格 cacheWrite"),
        };

        Assert.True(DialogHelpers.ApplyCost(working, orig, boxes, out var err));
        Assert.Null(err);
        Assert.NotNull(working["cost"]);

        var cleared = boxes.Select(b => (b.Key, "", b.Label)).ToArray();
        Assert.True(DialogHelpers.ApplyCost(working, orig, cleared, out err));
        Assert.Null(err);
        Assert.False(working.ContainsKey("cost"));

        // 原文有 cost：第一次改成别的值，再改回原值，应恢复原始 cost 节点
        var origWithCost = Parse("""{"cost":{"input":1,"output":2,"cacheRead":0,"cacheWrite":0}}""");
        var workingWithCost = (JsonObject)origWithCost.DeepClone();
        var changed = boxes.Select(b => b.Key == "input" ? (b.Key, "9", b.Label) : b).ToArray();
        Assert.True(DialogHelpers.ApplyCost(workingWithCost, origWithCost, changed, out _));
        Assert.Equal(9m, J.Decimal((JsonObject)workingWithCost["cost"]!, "input"));
        var original = new (string Key, string Text, string Label)[]
        {
            ("input", "1", "价格 input"),
            ("output", "2", "价格 output"),
            ("cacheRead", "0", "价格 cacheRead"),
            ("cacheWrite", "0", "价格 cacheWrite"),
        };
        Assert.True(DialogHelpers.ApplyCost(workingWithCost, origWithCost, original, out _));
        Assert.Equal(1m, J.Decimal((JsonObject)workingWithCost["cost"]!, "input"));
    }

    [Fact]
    public void ApplyAuthChoice_clears_stale_auth_fields_when_switching_back_after_failed_attempt()
    {
        // 原始是 API Key 模式；尝试切到 OAuth 后失败，再切回 API Key 并恢复原 key
        var orig = Parse("""{"apiKey":"sk-old"}""");
        var working = (JsonObject)orig.DeepClone();

        DialogHelpers.ApplyAuthChoice(working, orig, DialogHelpers.AuthModeApiKey, DialogHelpers.AuthModeOAuth,
            "sk-old", false, "radius");
        Assert.Equal("radius", J.Str(working, "oauth"));
        Assert.False(working.ContainsKey("apiKey"));

        DialogHelpers.ApplyAuthChoice(working, orig, DialogHelpers.AuthModeApiKey, DialogHelpers.AuthModeApiKey,
            "sk-old", false, "radius");
        Assert.False(working.ContainsKey("oauth"));
        Assert.Equal("sk-old", J.Str(working, "apiKey"));

        // 切到“不写入”应清理所有认证字段
        DialogHelpers.ApplyAuthChoice(working, orig, DialogHelpers.AuthModeApiKey, DialogHelpers.AuthModeNone,
            "sk-old", false, "radius");
        Assert.False(working.ContainsKey("apiKey"));
        Assert.False(working.ContainsKey("oauth"));
        Assert.False(working.ContainsKey("authHeader"));
    }

    [Fact]
    public void ApplyJson_restores_original_when_reverted_to_same_json()
    {
        var orig = Parse("""{"compat":{"old":true}}""");
        var working = (JsonObject)orig.DeepClone();

        Assert.True(DialogHelpers.ApplyJson(working, "compat", """{"changed":1}""", orig, "compat", out _));
        Assert.True(DialogHelpers.ApplyJson(working, "compat", """{"old":true}""", orig, "compat", out _));

        Assert.True(JsonNode.DeepEquals(orig["compat"], working["compat"]));
    }
}