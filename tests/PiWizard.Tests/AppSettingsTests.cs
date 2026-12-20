using PiWizard.Core;

namespace PiWizard.Tests;

public class AppSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "piwizard-settings-" + Guid.NewGuid().ToString("N"));

    public AppSettingsTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* ignore */ }
    }

    [Fact]
    public void TrySaveTo_writes_settings_and_reports_success()
    {
        var path = Path.Combine(_dir, "settings.json");
        var settings = new AppSettings { ConfigDirectory = _dir, SnapshotCount = 3, ProxyUrl = "http://127.0.0.1:9909", Theme = "Dark" };

        var ok = settings.TrySaveTo(path, out var error);

        Assert.True(ok);
        Assert.Null(error);
        var text = File.ReadAllText(path);
        Assert.Contains("\"SnapshotCount\": 3", text);
        Assert.Contains("\"Theme\": \"Dark\"", text);
    }

    [Fact]
    public void TrySaveTo_returns_false_and_error_when_target_is_not_writable()
    {
        var settings = new AppSettings();

        // 目标路径是已存在的目录，写入必然失败
        var ok = settings.TrySaveTo(_dir, out var error);

        Assert.False(ok);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}