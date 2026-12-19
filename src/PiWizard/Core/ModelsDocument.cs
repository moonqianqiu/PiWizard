using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PiWizard.Core;

/// <summary>
/// pi 原生 models.json 的内存文档。
/// 用 JsonNode 做 DOM 级局部编辑：没被界面动过的字段、未知字段、键顺序都原样保留。
/// </summary>
public sealed class ModelsDocument
{
    public const string SchemaUrl = "https://pi.dev/schemas/models.schema.json";

    public static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonDocumentOptions DocOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    public JsonObject Root { get; private set; }

    /// <summary>始终从 Root 取，保证根节点被替换后引用依然有效。</summary>
    public JsonObject Providers => (JsonObject)Root["providers"]!;

    private ModelsDocument(JsonObject root)
    {
        Root = root;
    }

    public static ModelsDocument CreateEmpty()
    {
        var root = new JsonObject
        {
            ["$schema"] = SchemaUrl,
            ["providers"] = new JsonObject(),
        };
        return new ModelsDocument(root);
    }

    public static ModelsDocument Load(string path)
    {
        var text = File.ReadAllText(path, Encoding.UTF8);
        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(text, nodeOptions: new JsonNodeOptions { PropertyNameCaseInsensitive = false }, documentOptions: DocOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("models.json 不是合法的 JSON：" + ex.Message, ex);
        }

        if (parsed is not JsonObject root)
            throw new InvalidDataException("models.json 的根节点必须是 JSON 对象。");

        EnsureNoDuplicateKeys(text);

        if (!root.TryGetPropertyValue("providers", out var providersNode) || providersNode is null)
        {
            root["providers"] = new JsonObject();
        }
        else if (providersNode is not JsonObject)
        {
            throw new InvalidDataException("models.json 的 providers 字段必须是对象。");
        }

        return new ModelsDocument(root);
    }

    /// <summary>JsonNode 对重复字段名不会报错，但会生成访问即抛异常的坏 DOM，因此加载时显式拒绝。</summary>
    private static void EnsureNoDuplicateKeys(string text)
    {
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(text), new JsonReaderOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip,
        });
        var stack = new Stack<HashSet<string>>();
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                    stack.Push(new HashSet<string>(StringComparer.Ordinal));
                    break;
                case JsonTokenType.EndObject:
                    stack.Pop();
                    break;
                case JsonTokenType.PropertyName:
                    var name = reader.GetString() ?? "";
                    if (stack.Count > 0 && !stack.Peek().Add(name))
                        throw new InvalidDataException($"models.json 存在重复的字段名：\"{name}\"");
                    break;
            }
        }
    }

    public string Serialize() => Root.ToJsonString(WriteOptions);

    /// <summary>原子写入：先写同目录临时文件，再替换目标；失败时清理临时文件。</summary>
    public void Save(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var utf8NoBom = new UTF8Encoding(false);
        var tmp = Path.Combine(dir ?? "", "." + Path.GetFileName(path) + ".tmp");
        try
        {
            File.WriteAllText(tmp, Serialize() + "\n", utf8NoBom);
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* 清理失败不掩盖原始异常 */ }
            throw;
        }
    }

    /// <summary>重命名 provider 的 key，同时保持原有顺序。</summary>
    public void RenameProvider(string oldId, string newId)
    {
        if (oldId == newId) return;
        var oldProviders = Providers;
        var rebuilt = new JsonObject();
        foreach (var (key, value) in oldProviders)
        {
            if (key == oldId)
            {
                rebuilt[newId] = value?.DeepClone();
            }
            else
            {
                rebuilt[key] = value?.DeepClone();
            }
        }
        Root["providers"] = rebuilt;
    }

    public static JsonObject? GetProvider(JsonObject root, string providerId) =>
        root["providers"] is JsonObject providers && providers[providerId] is JsonObject p ? p : null;
}