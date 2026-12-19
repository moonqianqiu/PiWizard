using System.Text.Json.Nodes;
using PiWizard.Core;
using PiWizard.Dialogs;

namespace PiWizard.Tests;

public class FillPreviewStateTests
{
    private static JsonObject Model(string json) => (JsonObject)JsonNode.Parse(json)!;

    [Fact]
    public void Active_page_shows_its_source_and_checked_row_stays_pinned_after_switch()
    {
        var model = Model("""{"id":"m","name":"Old","contextWindow":100,"maxTokens":5,"reasoning":true}""");
        var upstream = new ModelMetadata { Name = "Up", ContextWindow = 200, MaxTokens = 10, Reasoning = true };
        var catalog = new ModelMetadata { Name = "Cat", ContextWindow = 300, MaxTokens = 20, Reasoning = true };
        var state = new FillPreviewState(model);
        state.ActiveSource = FillPreviewState.SourceUpstream;

        var upstreamRows = state.Build(upstream, catalog);
        Assert.Equal(new[] { "name", "contextWindow", "maxTokens", "reasoning" }, upstreamRows.Select(r => r.Key));
        Assert.All(upstreamRows, r => Assert.Equal(FillPreviewState.SourceUpstream, r.Source));
        Assert.All(upstreamRows, r => Assert.False(r.IsSelected));

        // 在上游页主动勾选显示名称 → 固定为上游值与来源
        state.Toggle(upstreamRows.Single(r => r.Key == "name"), true);

        state.ActiveSource = FillPreviewState.SourceCatalog;
        var catalogRows = state.Build(upstream, catalog);

        var nameRow = catalogRows.Single(r => r.Key == "name");
        Assert.Equal(FillPreviewState.SourceUpstream, nameRow.Source);
        Assert.True(nameRow.IsSelected);
        Assert.Equal("Up", nameRow.NewValue);
        Assert.Same(upstream, nameRow.SelectedMeta);

        var contextRow = catalogRows.Single(r => r.Key == "contextWindow");
        Assert.Equal(FillPreviewState.SourceCatalog, contextRow.Source);
        Assert.False(contextRow.IsSelected);
        Assert.Equal("300", contextRow.NewValue);
        Assert.Same(catalog, contextRow.SelectedMeta);
    }

    [Fact]
    public void Unchecking_pinned_row_on_other_page_releases_it_to_active_source()
    {
        var model = Model("""{"id":"m","name":"Old"}""");
        var upstream = new ModelMetadata { Name = "Up" };
        var catalog = new ModelMetadata { Name = "Cat" };
        var state = new FillPreviewState(model);
        state.ActiveSource = FillPreviewState.SourceCatalog;

        var rows = state.Build(upstream, catalog);
        var nameRow = rows.Single(r => r.Key == "name");
        state.Toggle(nameRow, true);

        state.ActiveSource = FillPreviewState.SourceUpstream;
        rows = state.Build(upstream, catalog);
        Assert.Equal(FillPreviewState.SourceCatalog, rows.Single(r => r.Key == "name").Source);

        // 在上游页取消 models.dev 固定的显示名称 → 释放为上游自己的行（未勾选）
        state.Toggle(rows.Single(r => r.Key == "name"), false);
        rows = state.Build(upstream, catalog);
        var released = rows.Single(r => r.Key == "name");
        Assert.Equal(FillPreviewState.SourceUpstream, released.Source);
        Assert.False(released.IsSelected);
        Assert.Equal("Up", released.NewValue);
    }

    [Fact]
    public void Unchecking_pinned_row_without_active_source_field_removes_it()
    {
        var model = Model("""{"id":"m"}""");
        var upstream = new ModelMetadata { Reasoning = true };
        var catalog = new ModelMetadata { ContextWindow = 300 };
        var state = new FillPreviewState(model);
        state.ActiveSource = FillPreviewState.SourceUpstream;

        var rows = state.Build(upstream, catalog);
        state.Toggle(rows.Single(r => r.Key == "reasoning"), true);

        state.ActiveSource = FillPreviewState.SourceCatalog;
        rows = state.Build(upstream, catalog);
        var pinned = rows.Single(r => r.Key == "reasoning");
        Assert.Equal(FillPreviewState.SourceUpstream, pinned.Source);
        Assert.True(pinned.IsSelected);

        state.Toggle(pinned, false);
        rows = state.Build(upstream, catalog);
        Assert.DoesNotContain(rows, r => r.Key == "reasoning");
    }

    [Fact]
    public void Checked_row_keeps_old_candidate_value_when_candidate_changes()
    {
        var model = Model("""{"id":"m"}""");
        var oldCatalog = new ModelMetadata { Name = "Old Candidate", ContextWindow = 100 };
        var newCatalog = new ModelMetadata { Name = "New Candidate", ContextWindow = 200 };
        var state = new FillPreviewState(model);
        state.ActiveSource = FillPreviewState.SourceCatalog;

        var rows = state.Build(null, oldCatalog);
        state.Toggle(rows.Single(r => r.Key == "name"), true);

        rows = state.Build(null, newCatalog);
        var nameRow = rows.Single(r => r.Key == "name");
        Assert.True(nameRow.IsSelected);
        Assert.Equal("Old Candidate", nameRow.NewValue);
        Assert.Equal("Old Candidate", nameRow.SelectedMeta?.Name);

        var contextRow = rows.Single(r => r.Key == "contextWindow");
        Assert.Equal("200", contextRow.NewValue);
        Assert.Same(newCatalog, contextRow.SelectedMeta);
    }

    [Fact]
    public void Default_checked_blank_fields_recompute_for_active_page()
    {
        var model = Model("""{"id":"m"}""");
        var upstream = new ModelMetadata { ContextWindow = 200, MaxTokens = 10 };
        var catalog = new ModelMetadata { ContextWindow = 300, Reasoning = true };
        var state = new FillPreviewState(model);

        var rows = state.Build(upstream, catalog);
        Assert.Equal(new[] { "contextWindow", "maxTokens" }, rows.Select(r => r.Key));
        Assert.All(rows, r => Assert.True(r.IsSelected));

        state.ActiveSource = FillPreviewState.SourceCatalog;
        rows = state.Build(upstream, catalog);
        Assert.Equal(new[] { "contextWindow", "reasoning" }, rows.Select(r => r.Key));
        Assert.All(rows, r => Assert.True(r.IsSelected));
        Assert.All(rows, r => Assert.Equal(FillPreviewState.SourceCatalog, r.Source));
    }

    [Fact]
    public void Blank_name_is_not_default_checked_but_other_blank_fields_are()
    {
        var model = Model("""{"id":"m"}""");
        var upstream = new ModelMetadata { Name = "Up", ContextWindow = 200 };
        var state = new FillPreviewState(model);

        var rows = state.Build(upstream, null);
        var nameRow = rows.Single(r => r.Key == "name");
        Assert.False(nameRow.IsSelected);
        Assert.Equal("跳过", nameRow.Action);
        Assert.True(rows.Single(r => r.Key == "contextWindow").IsSelected);

        state.Toggle(nameRow, true);
        rows = state.Build(upstream, null);
        Assert.True(rows.Single(r => r.Key == "name").IsSelected);

        state.ClearActiveSourcePins();
        rows = state.Build(upstream, null);
        Assert.False(rows.Single(r => r.Key == "name").IsSelected);
    }

    [Fact]
    public void Select_all_active_still_includes_blank_name()
    {
        var model = Model("""{"id":"m"}""");
        var upstream = new ModelMetadata { Name = "Up", ContextWindow = 200 };
        var state = new FillPreviewState(model);
        state.ActiveSource = FillPreviewState.SourceUpstream;

        Assert.False(state.Build(upstream, null).Single(r => r.Key == "name").IsSelected);

        state.SelectAllActive(upstream, null);
        Assert.All(state.Build(upstream, null), r => Assert.True(r.IsSelected));
    }

    [Fact]
    public void Manually_unchecked_blank_field_stays_unchecked_on_that_page()
    {
        var model = Model("""{"id":"m"}""");
        var catalog = new ModelMetadata { ContextWindow = 300, Reasoning = true };
        var state = new FillPreviewState(model);
        state.ActiveSource = FillPreviewState.SourceCatalog;

        var rows = state.Build(null, catalog);
        var reasoning = rows.Single(r => r.Key == "reasoning");
        Assert.True(reasoning.IsSelected);

        state.Toggle(reasoning, false);
        rows = state.Build(null, catalog);
        Assert.False(rows.Single(r => r.Key == "reasoning").IsSelected);
        Assert.True(rows.Single(r => r.Key == "contextWindow").IsSelected);
    }

    [Fact]
    public void Select_all_pending_before_active_meta_arrives_applies_when_meta_becomes_available()
    {
        var model = Model("""{"id":"m","name":"Old","contextWindow":100,"maxTokens":5}""");
        var upstream = new ModelMetadata { Name = "Up", ContextWindow = 200, MaxTokens = 10 };
        var catalog = new ModelMetadata { Name = "Cat" };
        var state = new FillPreviewState(model);
        state.ActiveSource = FillPreviewState.SourceUpstream;

        // 上游还在加载时勾选「覆盖已有值」
        state.SelectAllActive(null, catalog);

        var rows = state.Build(upstream, catalog);
        Assert.Equal(new[] { "name", "contextWindow", "maxTokens" }, rows.Select(r => r.Key));
        Assert.All(rows, r => Assert.True(r.IsSelected));
        Assert.All(rows, r => Assert.Equal(FillPreviewState.SourceUpstream, r.Source));
        Assert.All(rows, r => Assert.Same(upstream, r.SelectedMeta));
    }

    [Fact]
    public void Pending_select_all_is_cancelled_when_active_source_changes_or_force_is_cleared()
    {
        var model = Model("""{"id":"m","contextWindow":100}""");
        var upstream = new ModelMetadata { ContextWindow = 200 };
        var catalog = new ModelMetadata { ContextWindow = 300 };
        var state = new FillPreviewState(model);
        state.ActiveSource = FillPreviewState.SourceUpstream;

        state.SelectAllActive(null, catalog);
        state.ActiveSource = FillPreviewState.SourceCatalog;
        state.ActiveSource = FillPreviewState.SourceUpstream;
        Assert.False(Assert.Single(state.Build(upstream, catalog)).IsSelected);

        state.SelectAllActive(null, catalog);
        state.ClearActiveSourcePins();
        Assert.False(Assert.Single(state.Build(upstream, catalog)).IsSelected);
    }

    [Fact]
    public void Select_all_active_and_clear_preserve_pins_from_other_source()
    {
        var model = Model("""{"id":"m","name":"Old","contextWindow":100,"maxTokens":5}""");
        var upstream = new ModelMetadata { Name = "Up", ContextWindow = 200 };
        var catalog = new ModelMetadata { Name = "Cat", ContextWindow = 300, MaxTokens = 20, Reasoning = true };
        var state = new FillPreviewState(model);
        state.ActiveSource = FillPreviewState.SourceUpstream;

        var rows = state.Build(upstream, catalog);
        state.Toggle(rows.Single(r => r.Key == "name"), true);

        state.ActiveSource = FillPreviewState.SourceCatalog;
        state.SelectAllActive(upstream, catalog);
        rows = state.Build(upstream, catalog);
        Assert.All(rows, r => Assert.True(r.IsSelected));
        Assert.Equal(FillPreviewState.SourceUpstream, rows.Single(r => r.Key == "name").Source);
        Assert.All(rows.Where(r => r.Key != "name"), r => Assert.Equal(FillPreviewState.SourceCatalog, r.Source));
        Assert.All(rows.Where(r => r.Key != "name"), r => Assert.Same(catalog, r.SelectedMeta));

        state.ClearActiveSourcePins();
        rows = state.Build(upstream, catalog);
        var nameRow = rows.Single(r => r.Key == "name");
        Assert.True(nameRow.IsSelected);
        Assert.Equal(FillPreviewState.SourceUpstream, nameRow.Source);
        Assert.False(rows.Single(r => r.Key == "contextWindow").IsSelected);
        Assert.False(rows.Single(r => r.Key == "maxTokens").IsSelected);
        // 取消当前来源固定后恢复默认：模型缺少 reasoning，因此回到 models.dev 的默认勾选
        var reasoningRow = rows.Single(r => r.Key == "reasoning");
        Assert.True(reasoningRow.IsSelected);
        Assert.Equal(FillPreviewState.SourceCatalog, reasoningRow.Source);
    }
}