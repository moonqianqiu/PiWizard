using PiWizard.Core;

namespace PiWizard.Tests;

public class CatalogAndMatcherTests
{
    private const string CatalogJson = """
    {
      "minimax": {
        "id": "minimax",
        "name": "MiniMax",
        "models": {
          "MiniMax-M3.1-Flash": {
            "name": "MiniMax M3.1 Flash",
            "reasoning": true,
            "cost": { "input": 0.15, "output": 0.6, "cache_read": 0.015, "cache_write": 0 },
            "limit": { "context": 1048576, "output": 524288 },
            "modalities": { "input": ["text", "image"], "output": ["text"] }
          }
        }
      },
      "deepseek": {
        "id": "deepseek",
        "name": "DeepSeek",
        "models": {
          "deepseek-v4.1-flash": {
            "name": "DeepSeek V4.1 Flash",
            "limit": { "context": 1000000, "output": 128000 },
            "modalities": { "input": ["text"] }
          }
        }
      }
    }
    """;

    [Fact]
    public void Parse_maps_models_dev_fields()
    {
        var catalog = ModelsDevLoader.Parse(CatalogJson);
        Assert.Equal(2, catalog.Entries.Count);

        var e = catalog.Entries.Single(x => x.ModelId == "MiniMax-M3.1-Flash");
        Assert.Equal("minimax", e.ProviderId);
        Assert.Equal("MiniMax", e.ProviderName);
        Assert.Equal("MiniMax M3.1 Flash", e.ModelName);
        Assert.Equal(1048576, e.Meta.ContextWindow);
        Assert.Equal(524288, e.Meta.MaxTokens);
        Assert.True(e.Meta.Reasoning);
        Assert.Equal(new[] { "text", "image" }, e.Meta.Input);
        Assert.Equal(0.15m, e.Meta.CostInput);
        Assert.Equal(0.6m, e.Meta.CostOutput);
        Assert.Equal(0.015m, e.Meta.CostCacheRead);
        Assert.Equal(0m, e.Meta.CostCacheWrite);

        var d = catalog.Entries.Single(x => x.ModelId == "deepseek-v4.1-flash");
        Assert.Null(d.Meta.Reasoning);
        Assert.Equal(new[] { "text" }, d.Meta.Input);
    }

    [Fact]
    public void StripVendor_and_Normalize()
    {
        Assert.Equal("MiniMax-M3.1-Flash", ModelMatcher.StripVendor("minimax-code/MiniMax-M3.1-Flash"));
        Assert.Equal("gemini-2.5-pro", ModelMatcher.StripVendor("models/gemini-2.5-pro"));
        Assert.Equal("plain", ModelMatcher.StripVendor("plain"));
        Assert.Equal("minimax-m3.1-flash", ModelMatcher.Normalize("MiniMax M3.1 Flash"));
        Assert.Equal("deepseek-v4.1-flash", ModelMatcher.Normalize("deepseek_v4.1_flash"));
    }

    [Fact]
    public void Match_strips_provider_prefix_and_normalizes()
    {
        var catalog = ModelsDevLoader.Parse(CatalogJson);

        var m1 = ModelMatcher.Match(catalog, "minimax-code/MiniMax-M3.1-Flash");
        Assert.NotEmpty(m1);
        Assert.Equal("MiniMax-M3.1-Flash", m1[0].Entry.ModelId);
        Assert.Equal(850, m1[0].Score);

        var m2 = ModelMatcher.Match(catalog, "officeace/deepseek-v4.1-flash");
        Assert.Equal("deepseek-v4.1-flash", m2[0].Entry.ModelId);

        var m3 = ModelMatcher.Match(catalog, "MiniMax M3.1 Flash");
        Assert.Equal("MiniMax-M3.1-Flash", m3[0].Entry.ModelId);
    }

    [Fact]
    public void Match_exact_id_beats_normalized()
    {
        var catalog = ModelsDevLoader.Parse(CatalogJson);
        var m = ModelMatcher.Match(catalog, "deepseek-v4.1-flash");
        Assert.Equal(1000, m[0].Score);
        Assert.Equal("ID 完全一致", m[0].Reason);
    }

    [Fact]
    public void Match_fuzzy_finds_small_typo()
    {
        var catalog = ModelsDevLoader.Parse(CatalogJson);
        var m = ModelMatcher.Match(catalog, "deepseek-v4.1-flsh");
        Assert.Contains(m, c => c.Entry.ModelId == "deepseek-v4.1-flash" && c.Reason == "模糊匹配");
    }

    [Fact]
    public void Match_returns_empty_for_blank()
    {
        var catalog = ModelsDevLoader.Parse(CatalogJson);
        Assert.Empty(ModelMatcher.Match(catalog, "   "));
    }

    private const string ShortIdCatalogJson = """
    {
      "vendor": {
        "id": "vendor",
        "name": "Vendor",
        "models": {
          "o1": { "name": "o1" },
          "o1-pro": { "name": "o1 pro" },
          "gpt-4o-mini": { "name": "GPT-4o mini" },
          "deepseek-r1": { "name": "DeepSeek R1" }
        }
      }
    }
    """;

    [Fact]
    public void Match_short_id_keeps_exact_match_without_fuzzy_noise()
    {
        var catalog = ModelsDevLoader.Parse(ShortIdCatalogJson);
        var m = ModelMatcher.Match(catalog, "o1");

        Assert.Single(m);
        Assert.Equal("o1", m[0].Entry.ModelId);
        Assert.Equal("ID 完全一致", m[0].Reason);
    }

    [Fact]
    public void Match_short_unknown_id_is_not_substring_matched()
    {
        var catalog = ModelsDevLoader.Parse(ShortIdCatalogJson);
        Assert.Empty(ModelMatcher.Match(catalog, "r1"));
        Assert.Empty(ModelMatcher.Match(catalog, "o1x"));
    }
}