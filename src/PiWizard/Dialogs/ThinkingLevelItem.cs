using System.ComponentModel;
using System.Text.Json.Nodes;

namespace PiWizard.Dialogs;

/// <summary>推理等级标签（可供手动配置）的编辑状态。</summary>
public sealed class ThinkingLevelItem : INotifyPropertyChanged
{
    private static readonly HashSet<string> ExtendedLevels = new(StringComparer.Ordinal) { "xhigh", "max" };

    private bool _selected;
    private string _customValue = "";
    private bool _hasBaseline;

    public string Key { get; }
    public string Label { get; }
    public string Hint { get; }
    public bool IsExtended => ExtendedLevels.Contains(Key);

    public bool OriginalPresent { get; private set; }
    public bool OriginalSelected { get; private set; }
    public string OriginalCustomValue { get; private set; } = "";
    public bool IsChanged => Selected != OriginalSelected || CustomValue != OriginalCustomValue;

    public ThinkingLevelItem(string key, string label, string hint)
    {
        Key = key;
        Label = label;
        Hint = hint;
    }

    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            OnPropertyChanged(nameof(Selected));
        }
    }

    public string CustomValue
    {
        get => _customValue;
        set
        {
            if (_customValue == value) return;
            _customValue = value;
            OnPropertyChanged(nameof(CustomValue));
        }
    }

    /// <summary>刷新显示值；首次调用建立原始基线，后续调用（如智能填充后重载）保留基线。</summary>
    public void Load(JsonObject? map)
    {
        JsonNode? node = null;
        var present = map is not null && map.TryGetPropertyValue(Key, out node);

        if (!present)
        {
            Selected = !IsExtended;
            CustomValue = "";
        }
        else if (node is null)
        {
            Selected = false;
            CustomValue = "";
        }
        else if (node is JsonValue v && v.TryGetValue<string>(out var s))
        {
            Selected = true;
            CustomValue = s;
        }
        else
        {
            // 非法类型不静默丢弃：显示原始 JSON，未改动时原样保留
            Selected = true;
            CustomValue = node.ToJsonString();
        }

        if (_hasBaseline) return;
        OriginalPresent = present;
        OriginalSelected = Selected;
        OriginalCustomValue = CustomValue;
        _hasBaseline = true;
    }

    /// <summary>恢复为 pi 默认有效状态：off～high 开启，xhigh/max 关闭，清空自定义值。</summary>
    public void ResetToDefault()
    {
        Selected = !IsExtended;
        CustomValue = "";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged(string name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}