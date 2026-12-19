using PiWizard.Core;

namespace PiWizard.Tests;

public class SnapshotTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "piwizard-snap-" + Guid.NewGuid().ToString("N"));
    private readonly string _source;

    public SnapshotTests()
    {
        Directory.CreateDirectory(_dir);
        _source = Path.Combine(_dir, "models.json");
        File.WriteAllText(_source, "{\"v\":1}");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* ignore */ }
    }

    [Fact]
    public void CreateSnapshot_copies_content_and_never_overwrites()
    {
        var mgr = new SnapshotManager(Path.Combine(_dir, ".piwizard-backups"));

        var a = mgr.CreateSnapshot(_source);
        var b = mgr.CreateSnapshot(_source);

        Assert.NotNull(a);
        Assert.NotNull(b);
        Assert.NotEqual(a, b);
        Assert.Equal("{\"v\":1}", File.ReadAllText(a!));
        Assert.Equal(2, mgr.List().Count);
    }

    [Fact]
    public void CreateSnapshot_returns_null_when_source_missing()
    {
        var mgr = new SnapshotManager(Path.Combine(_dir, "snaps"));
        Assert.Null(mgr.CreateSnapshot(Path.Combine(_dir, "missing.json")));
    }

    [Fact]
    public void Rotate_keeps_newest_n()
    {
        var snapDir = Path.Combine(_dir, ".piwizard-backups");
        Directory.CreateDirectory(snapDir);
        foreach (var name in new[]
                 {
                     "models-20260101-000001.json",
                     "models-20260101-000002.json",
                     "models-20260101-000003.json",
                 })
        {
            File.WriteAllText(Path.Combine(snapDir, name), "{}");
        }

        var mgr = new SnapshotManager(snapDir);
        mgr.Rotate(2);

        var names = mgr.List().Select(f => f.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "models-20260101-000002.json", "models-20260101-000003.json" }, names);
    }

    [Fact]
    public void Restore_backs_up_current_file_then_restores()
    {
        var snapDir = Path.Combine(_dir, ".piwizard-backups");
        var mgr = new SnapshotManager(snapDir);

        var snap = mgr.CreateSnapshot(_source)!;
        File.WriteAllText(_source, "{\"v\":2}");

        mgr.Restore(snap, _source, keep: 10);

        Assert.Equal("{\"v\":1}", File.ReadAllText(_source));
        var pre = mgr.List().Single(f => f.Name.Contains("pre-restore"));
        Assert.Equal("{\"v\":2}", File.ReadAllText(pre.FullName));
    }

    [Fact]
    public void Restore_cleans_up_temp_file_when_replace_fails()
    {
        var snapDir = Path.Combine(_dir, ".piwizard-backups");
        var mgr = new SnapshotManager(snapDir);
        var snap = mgr.CreateSnapshot(_source)!;

        // 目标路径是指向快照的目录，替换目标必然失败
        var blockedDir = Path.Combine(_dir, "blocked");
        Directory.CreateDirectory(blockedDir);
        var target = Path.Combine(blockedDir, "models.json");
        Directory.CreateDirectory(target);

        Assert.ThrowsAny<Exception>(() => mgr.Restore(snap, target, keep: 10));

        var tmp = Path.Combine(blockedDir, ".models.json.restore.tmp");
        Assert.False(File.Exists(tmp));
    }

    [Fact]
    public void List_sorts_newest_first()
    {
        var snapDir = Path.Combine(_dir, ".piwizard-backups");
        Directory.CreateDirectory(snapDir);
        File.WriteAllText(Path.Combine(snapDir, "models-20260101-000001.json"), "{}");
        File.WriteAllText(Path.Combine(snapDir, "models-20260202-000001.json"), "{}");

        var mgr = new SnapshotManager(snapDir);
        Assert.StartsWith("models-20260202", mgr.List()[0].Name);
    }
}