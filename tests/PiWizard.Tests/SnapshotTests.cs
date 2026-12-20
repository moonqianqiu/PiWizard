using PiWizard.Core;

namespace PiWizard.Tests;

public class SnapshotTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "piwizard-snap-" + Guid.NewGuid().ToString("N"));
    private readonly string _backupRoot;
    private readonly string _configDir;
    private readonly string _source;

    public SnapshotTests()
    {
        _configDir = Path.Combine(_dir, "config-a");
        Directory.CreateDirectory(_configDir);
        _backupRoot = Path.Combine(_dir, ".piwizard-backups");
        _source = Path.Combine(_configDir, "models.json");
        File.WriteAllText(_source, "{\"v\":1}");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* ignore */ }
    }

    private SnapshotManager NewManager(string? configDir = null) => new(_backupRoot, configDir ?? _configDir);

    [Fact]
    public void CreateSnapshot_copies_content_and_never_overwrites()
    {
        var mgr = NewManager();

        var a = mgr.CreateSnapshot(_source);
        var b = mgr.CreateSnapshot(_source);

        Assert.NotNull(a);
        Assert.NotNull(b);
        Assert.NotEqual(a, b);
        Assert.StartsWith(mgr.DirectoryPath, a!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("{\"v\":1}", File.ReadAllText(a!));
        Assert.Equal(2, mgr.List().Count);
    }

    [Fact]
    public void CreateSnapshot_returns_null_when_source_missing()
    {
        var mgr = NewManager(Path.Combine(_dir, "config-b"));
        Assert.Null(mgr.CreateSnapshot(Path.Combine(_dir, "missing.json")));
    }

    [Fact]
    public void Rotate_keeps_newest_n()
    {
        var mgr = NewManager();
        Directory.CreateDirectory(mgr.DirectoryPath);
        foreach (var name in new[]
                 {
                     "models-20260101-000001.json",
                     "models-20260101-000002.json",
                     "models-20260101-000003.json",
                 })
        {
            File.WriteAllText(Path.Combine(mgr.DirectoryPath, name), "{}");
        }

        mgr.Rotate(2);

        var names = mgr.List().Select(f => f.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "models-20260101-000002.json", "models-20260101-000003.json" }, names);
    }

    [Fact]
    public void Restore_backs_up_current_file_then_restores()
    {
        var mgr = NewManager();

        var snap = mgr.CreateSnapshot(_source)!;
        File.WriteAllText(_source, "{\"v\":2}");

        mgr.Restore(snap, _source, keep: 10);

        Assert.Equal("{\"v\":1}", File.ReadAllText(_source));
        var pre = mgr.List().Single(f => f.Name.Contains("pre-restore"));
        Assert.Equal("{\"v\":2}", File.ReadAllText(pre.FullName));
    }

    [Fact]
    public void Restore_with_zero_keep_does_not_create_pre_restore_snapshot()
    {
        var mgr = NewManager();
        var snap = mgr.CreateSnapshot(_source)!;
        File.WriteAllText(_source, "{\"v\":2}");

        mgr.Restore(snap, _source, keep: 0);

        Assert.Equal("{\"v\":1}", File.ReadAllText(_source));
        Assert.DoesNotContain(mgr.List(), f => f.Name.Contains("pre-restore"));
    }

    [Fact]
    public void Restore_cleans_up_temp_file_when_replace_fails()
    {
        var mgr = NewManager();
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
    public void Snapshot_display_time_prefers_timestamp_in_file_name_over_copied_source_mtime()
    {
        var path = Path.Combine(_dir, "models-20261220-103132-pre-restore.json");
        File.WriteAllText(path, "{}");
        File.SetLastWriteTime(path, new DateTime(2026, 12, 20, 10, 27, 0));
        var info = new FileInfo(path);

        Assert.Equal(new DateTime(2026, 12, 20, 10, 31, 32), SnapshotManager.GetSnapshotTime(info));
    }

    [Fact]
    public void Snapshot_display_time_falls_back_to_file_mtime_for_unexpected_name()
    {
        var path = Path.Combine(_dir, "custom-snapshot.json");
        File.WriteAllText(path, "{}");
        var expected = new DateTime(2026, 12, 20, 9, 8, 7);
        File.SetLastWriteTime(path, expected);

        Assert.Equal(expected, SnapshotManager.GetSnapshotTime(new FileInfo(path)));
    }

    [Fact]
    public void List_sorts_newest_first()
    {
        var mgr = NewManager();
        Directory.CreateDirectory(mgr.DirectoryPath);
        File.WriteAllText(Path.Combine(mgr.DirectoryPath, "models-20260101-000001.json"), "{}");
        File.WriteAllText(Path.Combine(mgr.DirectoryPath, "models-20260202-000001.json"), "{}");

        Assert.StartsWith("models-20260202", mgr.List()[0].Name);
    }

    [Fact]
    public void ScopeName_is_stable_for_case_and_trailing_separator_and_sanitizes_leaf()
    {
        var a = SnapshotManager.BuildScopeName(Path.Combine(_dir, "Agent"));
        var b = SnapshotManager.BuildScopeName(Path.Combine(_dir, "agent") + Path.DirectorySeparatorChar);

        Assert.Equal(a, b);
        Assert.Matches("^agent-[0-9a-f]{8}$", a);
        Assert.NotEqual(a, SnapshotManager.BuildScopeName(Path.Combine(_dir, "agent2")));
        Assert.Matches("^root-[0-9a-f]{8}$", SnapshotManager.BuildScopeName(Path.GetPathRoot(_dir)!));
    }

    [Fact]
    public void Snapshots_are_isolated_between_config_directories()
    {
        var dirB = Path.Combine(_dir, "config-b");
        Directory.CreateDirectory(dirB);
        var sourceB = Path.Combine(dirB, "models.json");
        File.WriteAllText(sourceB, "{\"b\":1}");

        var mgrA = NewManager();
        var mgrB = NewManager(dirB);

        var a = mgrA.CreateSnapshot(_source)!;
        var b = mgrB.CreateSnapshot(sourceB)!;
        mgrA.Rotate(10);
        mgrB.Rotate(10);

        Assert.NotEqual(mgrA.DirectoryPath, mgrB.DirectoryPath);
        Assert.StartsWith(_backupRoot + Path.DirectorySeparatorChar, mgrA.DirectoryPath);
        Assert.Single(mgrA.List());
        Assert.Single(mgrB.List());
        Assert.Equal("{\"v\":1}", File.ReadAllText(mgrA.List()[0].FullName));
        Assert.Equal("{\"b\":1}", File.ReadAllText(mgrB.List()[0].FullName));
        Assert.Equal(a, mgrA.List()[0].FullName);
        Assert.Equal(b, mgrB.List()[0].FullName);
    }

    [Fact]
    public void Rotate_and_restore_only_touch_current_config_directory()
    {
        var dirB = Path.Combine(_dir, "config-b");
        Directory.CreateDirectory(dirB);
        var sourceB = Path.Combine(dirB, "models.json");
        File.WriteAllText(sourceB, "{\"b\":1}");

        var mgrA = NewManager();
        var mgrB = NewManager(dirB);
        Directory.CreateDirectory(mgrA.DirectoryPath);
        Directory.CreateDirectory(mgrB.DirectoryPath);
        File.WriteAllText(Path.Combine(mgrA.DirectoryPath, "models-20260101-000001.json"), "{}");
        File.WriteAllText(Path.Combine(mgrA.DirectoryPath, "models-20260101-000002.json"), "{}");
        File.WriteAllText(Path.Combine(mgrB.DirectoryPath, "models-20260101-000001.json"), "{}");
        File.WriteAllText(Path.Combine(mgrB.DirectoryPath, "models-20260101-000002.json"), "{}");

        var snapA = mgrA.CreateSnapshot(_source)!;
        File.WriteAllText(_source, "{\"v\":2}");
        mgrA.Restore(snapA, _source, keep: 1);

        Assert.Equal("{\"v\":1}", File.ReadAllText(_source));
        Assert.Equal(2, mgrB.List().Count);
        Assert.DoesNotContain(mgrB.List(), f => f.Name.Contains("pre-restore"));
        Assert.Single(mgrA.List());
    }

    [Fact]
    public void Legacy_root_snapshots_are_kept_but_not_mixed_into_list()
    {
        Directory.CreateDirectory(_backupRoot);
        var legacy = Path.Combine(_backupRoot, "models-20260101-000001.json");
        File.WriteAllText(legacy, "{\"legacy\":true}");

        var mgr = NewManager();
        Assert.Empty(mgr.List());

        mgr.CreateSnapshot(_source);
        mgr.Rotate(1);

        Assert.Single(mgr.List());
        Assert.True(File.Exists(legacy));
        Assert.Equal("{\"legacy\":true}", File.ReadAllText(legacy));
    }
}