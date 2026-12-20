using System.Collections.ObjectModel;
using System.Text.Json.Nodes;

namespace PiWizard.Tests;

public class ModelOrderingTests
{
    private static JsonObject Node(string id, string? name = null)
    {
        var node = new JsonObject { ["id"] = id, ["reasoning"] = true, ["x-extra"] = "keep" };
        if (name is not null) node["name"] = name;
        return node;
    }

    private static ModelRow Row(string id) => new(Node(id));

    [Fact]
    public void Id_comparer_orders_case_insensitively_with_ordinal_tiebreak()
    {
        var rows = new[] { Row("beta/model"), Row("Alpha/Model"), Row("alpha/model") };

        static IEnumerable<string> Order(IEnumerable<ModelRow> rows, bool descending)
        {
            var comparer = ModelOrdering.CreateIdComparer(descending);
            return rows.OrderBy(x => x, Comparer<ModelRow>.Create((a, b) => comparer.Compare(a, b))).Select(r => r.Id);
        }

        Assert.Equal(new[] { "Alpha/Model", "alpha/model", "beta/model" }, Order(rows, descending: false));
        Assert.Equal(new[] { "beta/model", "alpha/model", "Alpha/Model" }, Order(rows, descending: true));
    }

    [Fact]
    public void Contiguous_range_requires_selected_indices_without_gaps()
    {
        Assert.False(ModelOrdering.TryGetContiguousRange(Array.Empty<int>(), out _, out _));

        Assert.True(ModelOrdering.TryGetContiguousRange(new[] { 3 }, out var start, out var count));
        Assert.Equal(3, start);
        Assert.Equal(1, count);

        Assert.True(ModelOrdering.TryGetContiguousRange(new[] { 4, 2, 3, 2 }, out start, out count));
        Assert.Equal(2, start);
        Assert.Equal(3, count);

        Assert.False(ModelOrdering.TryGetContiguousRange(new[] { 1, 3 }, out _, out _));
    }

    [Fact]
    public void Move_contiguous_block_handles_single_row_boundaries_and_noop()
    {
        var up = new List<string> { "A", "B", "C", "D" };
        Assert.True(ModelOrdering.MoveContiguousBlock(up, 1, 1, 0));
        Assert.Equal(new[] { "B", "A", "C", "D" }, up);

        var down = new List<string> { "A", "B", "C", "D" };
        Assert.True(ModelOrdering.MoveContiguousBlock(down, 1, 1, 4));
        Assert.Equal(new[] { "A", "C", "D", "B" }, down);

        var same = new List<string> { "A", "B", "C", "D" };
        Assert.False(ModelOrdering.MoveContiguousBlock(same, 1, 1, 1));
        Assert.False(ModelOrdering.MoveContiguousBlock(same, 1, 1, 2));
        Assert.Equal(new[] { "A", "B", "C", "D" }, same);

        var firstToEnd = new List<string> { "A", "B", "C", "D", "E" };
        Assert.True(ModelOrdering.MoveContiguousBlock(firstToEnd, 0, 1, 5));
        Assert.Equal(new[] { "B", "C", "D", "E", "A" }, firstToEnd);
    }

    [Fact]
    public void Move_contiguous_group_preserves_internal_order_in_both_directions()
    {
        var up = new List<string> { "A", "B", "C", "D", "E" };
        Assert.True(ModelOrdering.MoveContiguousBlock(up, 2, 2, 0));
        Assert.Equal(new[] { "C", "D", "A", "B", "E" }, up);

        var down = new List<string> { "A", "B", "C", "D", "E" };
        Assert.True(ModelOrdering.MoveContiguousBlock(down, 1, 2, 5));
        Assert.Equal(new[] { "A", "D", "E", "B", "C" }, down);

        Assert.False(ModelOrdering.MoveContiguousBlock(down, 3, 2, 7));
        Assert.Equal(new[] { "A", "D", "E", "B", "C" }, down);
    }

    [Fact]
    public void Apply_observable_order_uses_moves_and_keeps_item_instances()
    {
        var items = new ObservableCollection<string> { "A", "B", "C", "D", "E" };
        var moves = 0;
        items.CollectionChanged += (_, e) => { if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Move) moves++; };

        ModelOrdering.ApplyObservableOrder(items, new[] { "C", "D", "A", "B", "E" });

        Assert.Equal(new[] { "C", "D", "A", "B", "E" }, items);
        Assert.True(moves > 0);
        ModelOrdering.ApplyObservableOrder(items, new[] { "C", "D", "A", "B", "E" });
        Assert.Equal(new[] { "C", "D", "A", "B", "E" }, items);
    }

    [Fact]
    public void Reorder_models_moves_original_nodes_and_preserves_fields()
    {
        var a = Node("a");
        var b = Node("b", "Bee");
        var c = Node("c");
        var models = new JsonArray(a, b, c);

        Assert.True(ModelOrdering.ReorderModels(models, new[] { c, a, b }));

        Assert.Equal(3, models.Count);
        Assert.Same(c, models[0]);
        Assert.Same(a, models[1]);
        Assert.Same(b, models[2]);
        Assert.Equal("Bee", b["name"]!.GetValue<string>());
        Assert.Equal("keep", b["x-extra"]!.GetValue<string>());
        Assert.False(ModelOrdering.ReorderModels(models, new[] { c, a, b }));
    }
}