using System.Text.Json;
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

    private static List<ThinkingLevelItem> ThinkingItems()
    {
        var items = new List<ThinkingLevelItem>();
        foreach (var key in new[] { "off", "minimal", "low", "medium", "high", "xhigh", "max" })
            items.Add(new ThinkingLevelItem(key, key, ""));
        return items;
    }

    private static List<ThinkingLevelItem> LoadThinkingItems(JsonObject model)
    {
        var items = ThinkingItems();
        foreach (var item in items) item.Load(J.Object(model, "thinkingLevelMap"));
        return items;
    }

    [Fact]
    public void ThinkingItems_default_to_off_through_high_enabled_and_extended_disabled()
    {
        var items = LoadThinkingItems(Parse("""{"reasoning":true}"""));
        Assert.Equal(new[] { "off", "minimal", "low", "medium", "high" }, items.Where(i => i.Selected).Select(i => i.Key));
    }

    [Fact]
    public void ApplyThinkingLevelMap_writes_manual_selection_rules_and_preserves_unknown_keys()
    {
        var orig = Parse("""{"reasoning":true,"thinkingLevelMap":{"high":"high","legacy":"keep"}}""");
        var working = (JsonObject)orig.DeepClone();
        var items = LoadThinkingItems(orig);

        Assert.True(items.Single(i => i.Key == "high").Selected);
        Assert.Equal("high", items.Single(i => i.Key == "high").CustomValue);
        Assert.True(items.Single(i => i.Key == "low").Selected);
        Assert.False(items.Single(i => i.Key == "xhigh").Selected);

        items.Single(i => i.Key == "low").Selected = false;
        items.Single(i => i.Key == "xhigh").Selected = true;
        items.Single(i => i.Key == "xhigh").CustomValue = " xhigh ";

        Assert.True(DialogHelpers.ApplyThinkingLevelMap(working, orig, items, false, out var err));
        Assert.Null(err);

        var map = (JsonObject)working["thinkingLevelMap"]!;
        Assert.Equal("high", map["high"]!.GetValue<string>());
        Assert.Null(map["low"]);
        Assert.Equal("xhigh", map["xhigh"]!.GetValue<string>());
        Assert.Equal("keep", map["legacy"]!.GetValue<string>());
        Assert.False(map.ContainsKey("minimal"));
        Assert.False(map.ContainsKey("max"));
    }

    [Fact]
    public void ApplyThinkingLevelMap_max_selected_writes_same_name_and_unselected_extended_is_omitted()
    {
        var orig = Parse("""{"reasoning":true}""");
        var working = (JsonObject)orig.DeepClone();
        var items = LoadThinkingItems(orig);

        items.Single(i => i.Key == "off").Selected = false;
        items.Single(i => i.Key == "max").Selected = true;

        Assert.True(DialogHelpers.ApplyThinkingLevelMap(working, orig, items, false, out _));
        var map = J.Object(working, "thinkingLevelMap")!;
        Assert.Null(map["off"]);
        Assert.Equal("max", map["max"]!.GetValue<string>());
        Assert.False(map.ContainsKey("xhigh"));
        Assert.False(map.ContainsKey("low"));
    }

    [Fact]
    public void ApplyThinkingLevelMap_preserves_original_null_extended_key_when_untouched()
    {
        var orig = Parse("""{"reasoning":true,"thinkingLevelMap":{"xhigh":null}}""");
        var working = (JsonObject)orig.DeepClone();
        var items = LoadThinkingItems(orig);
        Assert.False(items.Single(i => i.Key == "xhigh").Selected);

        Assert.True(DialogHelpers.ApplyThinkingLevelMap(working, orig, items, false, out _));
        Assert.True(JsonNode.DeepEquals(orig["thinkingLevelMap"], working["thinkingLevelMap"]));
    }

    [Fact]
    public void ApplyThinkingLevelMap_custom_core_value_is_written_and_blank_restores_default()
    {
        var orig = Parse("""{"reasoning":true}""");
        var working = (JsonObject)orig.DeepClone();
        var items = LoadThinkingItems(orig);
        var high = items.Single(i => i.Key == "high");

        high.CustomValue = " deep ";
        Assert.True(DialogHelpers.ApplyThinkingLevelMap(working, orig, items, false, out _));
        Assert.Equal("deep", J.Object(working, "thinkingLevelMap")!["high"]!.GetValue<string>());

        high.CustomValue = "";
        Assert.True(DialogHelpers.ApplyThinkingLevelMap(working, orig, items, false, out _));
        Assert.False(working.ContainsKey("thinkingLevelMap"));
    }

    [Fact]
    public void ApplyThinkingLevelMap_rejects_no_selected_levels_only_when_reasoning_enabled()
    {
        var orig = Parse("""{"reasoning":true}""");
        var working = (JsonObject)orig.DeepClone();
        var items = LoadThinkingItems(orig);
        foreach (var item in items) item.Selected = false;

        Assert.False(DialogHelpers.ApplyThinkingLevelMap(working, orig, items, false, out var err));
        Assert.Contains("至少保留一个可用档位", err);

        working["reasoning"] = false;
        Assert.True(DialogHelpers.ApplyThinkingLevelMap(working, orig, items, false, out _));
    }

    [Fact]
    public void ApplyThinkingLevelMap_reset_removes_entire_map()
    {
        var orig = Parse("""{"reasoning":true,"thinkingLevelMap":{"off":null,"max":"max","legacy":"keep"}}""");
        var working = (JsonObject)orig.DeepClone();
        var items = LoadThinkingItems(orig);

        Assert.True(DialogHelpers.ApplyThinkingLevelMap(working, orig, items, true, out _));
        Assert.False(working.ContainsKey("thinkingLevelMap"));
    }

    [Fact]
    public void Reloading_thinking_items_after_smart_fill_keeps_original_baseline()
    {
        var orig = Parse("""{"reasoning":true}""");
        var working = (JsonObject)orig.DeepClone();
        var items = LoadThinkingItems(orig);

        // 模拟智能填充写入仅开关映射后，弹窗从 working 重新加载表单
        working["thinkingLevelMap"] = ReasoningLevelMapper.ToJsonObject(ReasoningLevelMapper.CreateToggleOnlyMap());
        foreach (var item in items) item.Load(J.Object(working, "thinkingLevelMap"));
        Assert.False(items.Single(i => i.Key == "minimal").Selected);

        Assert.True(DialogHelpers.ApplyThinkingLevelMap(working, orig, items, false, out var err));
        Assert.Null(err);
        Assert.True(working.ContainsKey("thinkingLevelMap"));
        var map = (JsonObject)working["thinkingLevelMap"]!;
        Assert.Null(map["minimal"]);
        Assert.Null(map["low"]);
        Assert.Null(map["medium"]);
        Assert.False(map.ContainsKey("off"));
        Assert.False(map.ContainsKey("high"));
    }

    [Fact]
    public void Reloading_thinking_items_keeps_manual_level_change_for_apply()
    {
        var orig = Parse("""{"reasoning":true}""");
        var working = (JsonObject)orig.DeepClone();
        var items = LoadThinkingItems(orig);

        items.Single(i => i.Key == "high").Selected = false;
        Assert.True(DialogHelpers.ApplyThinkingLevelMap(working, orig, items, false, out _));

        // 模拟智能填充只改了其它字段，弹窗随后从 working 重新加载表单
        working["name"] = "Filled";
        foreach (var item in items) item.Load(J.Object(working, "thinkingLevelMap"));

        Assert.True(DialogHelpers.ApplyThinkingLevelMap(working, orig, items, false, out _));
        Assert.True(working.ContainsKey("thinkingLevelMap"));
        Assert.Null(((JsonObject)working["thinkingLevelMap"]!)["high"]);
    }

    [Fact]
    public void ApplyThinkingLevelMap_invalid_original_is_preserved_until_changed()
    {
        var orig = Parse("""{"reasoning":true,"thinkingLevelMap":{"high":123}}""");
        var working = (JsonObject)orig.DeepClone();
        var items = LoadThinkingItems(orig);
        var high = items.Single(i => i.Key == "high");

        Assert.Equal("123", high.CustomValue);
        Assert.True(DialogHelpers.ApplyThinkingLevelMap(working, orig, items, false, out _));
        Assert.Equal(JsonValueKind.Number, J.Object(working, "thinkingLevelMap")!["high"]!.GetValueKind());

        high.CustomValue = "custom";
        Assert.True(DialogHelpers.ApplyThinkingLevelMap(working, orig, items, false, out _));
        Assert.Equal("custom", J.Object(working, "thinkingLevelMap")!["high"]!.GetValue<string>());
    }

    [Fact]
    public void ApplyCost_preserves_unknown_cost_fields_when_managed_boxes_are_empty()
    {
        var orig = Parse("""
        {"id":"m1","cost":{"input":1,"output":2,"cacheRead":0,"cacheWrite":0,"imageOutput":3,"tiers":[{"inputTokensAbove":200000,"input":2,"output":4,"cacheRead":0,"cacheWrite":0}]}}
        """);
        var working = (JsonObject)orig.DeepClone();
        var cleared = new (string Key, string Text, string Label)[]
        {
            ("input", "", "价格 input"),
            ("output", "", "价格 output"),
            ("cacheRead", "", "价格 cacheRead"),
            ("cacheWrite", "", "价格 cacheWrite"),
        };

        Assert.True(DialogHelpers.ApplyCost(working, orig, cleared, out var err));
        Assert.Null(err);

        var cost = J.Object(working, "cost");
        Assert.NotNull(cost);
        Assert.False(cost!.ContainsKey("input"));
        Assert.Equal(3m, J.Decimal(cost, "imageOutput"));
        Assert.IsType<JsonArray>(cost["tiers"]);

        // modelOverrides 允许只写额外价格字段，清空四项后不能删掉整个 cost
        var overrideOrig = Parse("""{"cost":{"imageOutput":3}}""");
        var overrideWorking = (JsonObject)overrideOrig.DeepClone();
        Assert.True(DialogHelpers.ApplyCost(overrideWorking, overrideOrig, cleared, out _));
        Assert.Equal(3m, J.Decimal(J.Object(overrideWorking, "cost"), "imageOutput"));
    }

    [Fact]
    public void ApplyCost_keeps_extra_fields_when_updating_managed_rates()
    {
        var orig = Parse("""{"cost":{"input":1,"output":2,"cacheRead":0,"cacheWrite":0,"imageOutput":3}}""");
        var working = (JsonObject)orig.DeepClone();
        var boxes = new (string Key, string Text, string Label)[]
        {
            ("input", "9", "价格 input"),
            ("output", "2", "价格 output"),
            ("cacheRead", "0", "价格 cacheRead"),
            ("cacheWrite", "0", "价格 cacheWrite"),
        };

        Assert.True(DialogHelpers.ApplyCost(working, orig, boxes, out _));
        var cost = J.Object(working, "cost")!;
        Assert.Equal(9m, J.Decimal(cost, "input"));
        Assert.Equal(3m, J.Decimal(cost, "imageOutput"));
    }
}