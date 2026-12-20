using System.Collections;
using System.Collections.ObjectModel;
using System.Text.Json.Nodes;

namespace PiWizard;

internal enum ModelIdSortDirection
{
    None,
    Ascending,
    Descending,
}

/// <summary>模型表格的 ID 排序、拖动选区和数组重排辅助逻辑。</summary>
internal static class ModelOrdering
{
    private sealed class ModelIdComparer(bool descending) : IComparer
    {
        public int Compare(object? x, object? y)
        {
            var left = (x as ModelRow)?.Id ?? "";
            var right = (y as ModelRow)?.Id ?? "";
            var result = StringComparer.OrdinalIgnoreCase.Compare(left, right);
            if (result == 0) result = StringComparer.Ordinal.Compare(left, right);
            return descending ? -result : result;
        }
    }

    public static IComparer CreateIdComparer(bool descending) => new ModelIdComparer(descending);

    /// <summary>判断选中索引是否连续无空档；空集合返回 false。</summary>
    public static bool TryGetContiguousRange(IEnumerable<int> indices, out int start, out int count)
    {
        var ordered = indices.Distinct().OrderBy(i => i).ToList();
        if (ordered.Count == 0)
        {
            start = 0;
            count = 0;
            return false;
        }

        start = ordered[0];
        count = ordered.Count;
        return ordered[^1] - start + 1 == count;
    }

    /// <summary>把 [start, start + count) 连续块移动到 gap（原列表中的插入缝隙索引）。原位或落入块内返回 false。</summary>
    public static bool MoveContiguousBlock<T>(IList<T> items, int start, int count, int gap)
    {
        if (count <= 0 || start < 0 || start + count > items.Count) return false;
        gap = Math.Clamp(gap, 0, items.Count);
        if (gap >= start && gap <= start + count) return false;

        var block = new List<T>(count);
        for (var i = 0; i < count; i++) block.Add(items[start + i]);
        for (var i = 0; i < count; i++) items.RemoveAt(start);

        var insertAt = gap > start + count ? gap - count : gap;
        for (var i = 0; i < count; i++) items.Insert(insertAt + i, block[i]);
        return true;
    }

    /// <summary>用 Move 操作把 ObservableCollection 调整为指定顺序（保持元素引用）。</summary>
    public static void ApplyObservableOrder<T>(ObservableCollection<T> collection, IReadOnlyList<T> target)
        where T : class
    {
        if (collection.Count != target.Count) return;
        for (var i = 0; i < target.Count; i++)
        {
            var currentIndex = collection.IndexOf(target[i]);
            if (currentIndex >= 0 && currentIndex != i) collection.Move(currentIndex, i);
        }
    }

    /// <summary>按给定节点顺序重排 models 数组；顺序未变化返回 false。</summary>
    public static bool ReorderModels(JsonArray models, IReadOnlyList<JsonObject> orderedNodes)
    {
        if (models.Count != orderedNodes.Count) return false;
        var same = true;
        for (var i = 0; i < models.Count; i++)
        {
            if (ReferenceEquals(models[i], orderedNodes[i])) continue;
            same = false;
            break;
        }
        if (same) return false;

        while (models.Count > 0) models.RemoveAt(0);
        foreach (var node in orderedNodes) models.Add(node);
        return true;
    }
}