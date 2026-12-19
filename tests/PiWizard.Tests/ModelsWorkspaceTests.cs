using PiWizard.Core;

namespace PiWizard.Tests;

public class ModelsWorkspaceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "piwizard-ws-" + Guid.NewGuid().ToString("N"));

    public ModelsWorkspaceTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* ignore */ }
    }

    private string NewDir(string name)
    {
        var d = Path.Combine(_root, name);
        Directory.CreateDirectory(d);
        return d;
    }

    [Fact]
    public void LoadDirectory_reports_missing_loaded_and_failed()
    {
        var dir = NewDir("cfg");

        var missing = ModelsWorkspace.LoadDirectory(dir);
        Assert.Equal(ModelsLoadState.Missing, missing.State);
        Assert.Null(missing.Document);
        Assert.Null(missing.Error);

        File.WriteAllText(Path.Combine(dir, "models.json"), """{"providers":{"p":{"models":[]}}}""");
        var loaded = ModelsWorkspace.LoadDirectory(dir);
        Assert.Equal(ModelsLoadState.Loaded, loaded.State);
        Assert.NotNull(loaded.Document);
        Assert.NotNull(loaded.Document!.Providers["p"]);

        File.WriteAllText(Path.Combine(dir, "models.json"), "[1,2,3]");
        var failed = ModelsWorkspace.LoadDirectory(dir);
        Assert.Equal(ModelsLoadState.Failed, failed.State);
        Assert.Null(failed.Document);
        Assert.False(string.IsNullOrWhiteSpace(failed.Error));
    }

    [Fact]
    public void ResolveStartup_corrupt_models_json_returns_failed_and_never_a_blank_document()
    {
        var dir = NewDir("configured");
        var defaultDir = NewDir("default");
        var path = Path.Combine(dir, "models.json");
        File.WriteAllText(path, "{ not valid json");

        var outcome = ModelsWorkspace.ResolveStartup(dir, defaultDir);

        Assert.Equal(ModelsLoadState.Failed, outcome.State);
        Assert.Null(outcome.Document);
        Assert.Equal(path, outcome.FilePath);
        Assert.Equal(dir, outcome.ConfigDir);
        Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
    }

    [Fact]
    public void ResolveStartup_falls_back_to_default_dir_and_loads_existing_file_there()
    {
        var missingConfigured = Path.Combine(_root, "does-not-exist");
        var defaultDir = NewDir("default");
        File.WriteAllText(Path.Combine(defaultDir, "models.json"), """{"providers":{"a":{"models":[]}}}""");

        var outcome = ModelsWorkspace.ResolveStartup(missingConfigured, defaultDir);

        Assert.Equal(ModelsLoadState.Loaded, outcome.State);
        Assert.NotNull(outcome.Document);
        Assert.NotNull(outcome.Document!.Providers["a"]);
        Assert.Equal(defaultDir, outcome.ConfigDir);
        Assert.Equal(Path.Combine(defaultDir, "models.json"), outcome.FilePath);
    }

    [Fact]
    public void ResolveStartup_missing_file_returns_blank_document_in_configured_dir()
    {
        var dir = NewDir("configured");
        var defaultDir = NewDir("default");

        var outcome = ModelsWorkspace.ResolveStartup(dir, defaultDir);

        Assert.Equal(ModelsLoadState.Missing, outcome.State);
        Assert.NotNull(outcome.Document);
        Assert.Empty(outcome.Document!.Providers);
        Assert.Equal(dir, outcome.ConfigDir);
        Assert.Equal(Path.Combine(dir, "models.json"), outcome.FilePath);
    }
}