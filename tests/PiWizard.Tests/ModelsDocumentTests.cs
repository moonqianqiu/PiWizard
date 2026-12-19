using System.Text;
using System.Text.Json.Nodes;
using PiWizard.Core;

namespace PiWizard.Tests;

public class ModelsDocumentTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "piwizard-tests-" + Guid.NewGuid().ToString("N"));

    public ModelsDocumentTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* ignore */ }
    }

    private const string SampleJson = """
    {
      "providers": {
        "z-provider": {
          "x-future-field": { "keep": true },
          "baseUrl": "https://example.com/v1",
          "api": "openai-completions",
          "models": [
            {
              "id": "m1",
              "x-model-extra": [1, 2, 3],
              "contextWindow": 128000
            }
          ]
        },
        "a-provider": {
          "baseUrl": "https://example.org/v1",
          "api": "anthropic-messages",
          "models": []
        }
      }
    }
    """;

    [Fact]
    public void Load_serialize_preserves_unknown_fields_and_key_order()
    {
        var path = Path.Combine(_dir, "models.json");
        File.WriteAllText(path, SampleJson);

        var doc = ModelsDocument.Load(path);
        var text = doc.Serialize();

        Assert.Contains("\"x-future-field\"", text);
        Assert.Contains("\"x-model-extra\"", text);
        // 键顺序原样保留（不是按字母排序）
        Assert.True(text.IndexOf("z-provider", StringComparison.Ordinal) < text.IndexOf("a-provider", StringComparison.Ordinal));
        Assert.True(text.IndexOf("x-future-field", StringComparison.Ordinal) < text.IndexOf("baseUrl", StringComparison.Ordinal));
    }

    [Fact]
    public void Editing_one_field_keeps_everything_else()
    {
        var path = Path.Combine(_dir, "models.json");
        File.WriteAllText(path, SampleJson);

        var doc = ModelsDocument.Load(path);
        var provider = (JsonObject)doc.Providers["z-provider"]!;
        var model = (JsonObject)((JsonArray)provider["models"]!)[0]!;
        model["contextWindow"] = 200000;

        Assert.Equal(200000L, J.Long(model, "contextWindow"));
        Assert.NotNull(model["x-model-extra"]);
        Assert.True((bool)provider["x-future-field"]!["keep"]!);
        Assert.NotNull(provider["x-future-field"]);

        var text = doc.Serialize();
        Assert.Contains("\"x-future-field\"", text);
        Assert.Contains("\"x-model-extra\"", text);
    }

    [Fact]
    public void RenameProvider_keeps_position()
    {
        var path = Path.Combine(_dir, "models.json");
        File.WriteAllText(path, SampleJson);

        var doc = ModelsDocument.Load(path);
        doc.RenameProvider("z-provider", "z2");

        Assert.Equal(new[] { "z2", "a-provider" }, doc.Providers.Select(kv => kv.Key).ToArray());
        Assert.NotNull(doc.Providers["z2"]!["models"]);
    }

    [Fact]
    public void CreateEmpty_adds_schema_and_providers()
    {
        var doc = ModelsDocument.CreateEmpty();
        Assert.Equal(ModelsDocument.SchemaUrl, J.Str(doc.Root, "$schema"));
        Assert.NotNull(doc.Providers);
        Assert.Empty(doc.Providers);
    }

    [Fact]
    public void Save_writes_utf8_without_bom_and_uses_lf()
    {
        var doc = ModelsDocument.CreateEmpty();
        doc.Providers["自定义"] = new JsonObject { ["baseUrl"] = "https://x/v1", ["api"] = "openai-completions" };

        var outPath = Path.Combine(_dir, "out", "models.json");
        doc.Save(outPath);

        var bytes = File.ReadAllBytes(outPath);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        var text = Encoding.UTF8.GetString(bytes);
        Assert.Contains("自定义", text); // 中文不转义
        Assert.DoesNotContain("\r\n", text);
        Assert.Contains("\n  \"providers\"", text);
    }

    [Fact]
    public void Save_cleans_up_temp_file_when_replace_fails()
    {
        var doc = ModelsDocument.CreateEmpty();
        // 目标路径已存在同名目录，写入临时文件后替换目标必然失败
        var target = Path.Combine(_dir, "blocked", "models.json");
        Directory.CreateDirectory(target);

        Assert.ThrowsAny<Exception>(() => doc.Save(target));

        var tmp = Path.Combine(Path.GetDirectoryName(target)!, ".models.json.tmp");
        Assert.False(File.Exists(tmp));
    }

    [Fact]
    public void Load_duplicate_json_keys_throws_InvalidDataException()
    {
        var path = Path.Combine(_dir, "dup.json");
        File.WriteAllText(path, """{"providers":{"p":{},"p":{}}}""");
        Assert.Throws<InvalidDataException>(() => ModelsDocument.Load(path));
    }

    [Fact]
    public void Load_invalid_root_throws()
    {
        var path = Path.Combine(_dir, "bad.json");
        File.WriteAllText(path, "[1,2,3]");
        Assert.Throws<InvalidDataException>(() => ModelsDocument.Load(path));
    }

    [Fact]
    public void Load_missing_providers_creates_empty_object()
    {
        var path = Path.Combine(_dir, "empty.json");
        File.WriteAllText(path, "{}");
        var doc = ModelsDocument.Load(path);
        Assert.Empty(doc.Providers);
    }
}