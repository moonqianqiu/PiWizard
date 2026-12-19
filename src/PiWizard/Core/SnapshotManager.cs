using System.Globalization;

namespace PiWizard.Core;

/// <summary>快照管理：存放在程序目录的 .piwizard-backups 下，按时间戳命名，可配置保留份数。</summary>
public sealed class SnapshotManager
{
    public string DirectoryPath { get; }

    public SnapshotManager(string directoryPath)
    {
        DirectoryPath = directoryPath;
    }

    public IReadOnlyList<FileInfo> List()
    {
        if (!Directory.Exists(DirectoryPath)) return Array.Empty<FileInfo>();
        try
        {
            return new DirectoryInfo(DirectoryPath)
                .GetFiles("*.json")
                .OrderByDescending(f => f.Name, StringComparer.Ordinal)
                .ToList();
        }
        catch
        {
            return Array.Empty<FileInfo>();
        }
    }

    /// <summary>把 sourceFile 复制一份快照；源文件不存在时返回 null。suffix 用于 pre-restore 之类的标记。</summary>
    public string? CreateSnapshot(string sourceFile, string? suffix = null)
    {
        if (!File.Exists(sourceFile)) return null;
        Directory.CreateDirectory(DirectoryPath);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var prefix = suffix is null ? $"models-{stamp}" : $"models-{stamp}-{suffix}";
        var dest = Path.Combine(DirectoryPath, prefix + ".json");
        var n = 2;
        while (File.Exists(dest))
            dest = Path.Combine(DirectoryPath, $"{prefix}-{n++}.json");
        File.Copy(sourceFile, dest, overwrite: false);
        return dest;
    }

    /// <summary>只保留最新的 keep 份（keep &lt;= 0 时不做任何事）。</summary>
    public void Rotate(int keep)
    {
        if (keep <= 0) return;
        foreach (var f in List().Skip(keep))
        {
            try { f.Delete(); } catch { /* 单个快照删不掉不影响保存 */ }
        }
    }

    /// <summary>回滚：先把当前文件快照一份（pre-restore），再把快照覆盖回去。</summary>
    public void Restore(string snapshotPath, string targetFile, int keep)
    {
        CreateSnapshot(targetFile, "pre-restore");
        var dir = Path.GetDirectoryName(targetFile);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = Path.Combine(dir ?? "", "." + Path.GetFileName(targetFile) + ".restore.tmp");
        try
        {
            File.Copy(snapshotPath, tmp, overwrite: true);
            File.Move(tmp, targetFile, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* 清理失败不掩盖原始异常 */ }
            throw;
        }
        Rotate(keep);
    }

    public static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => string.Format(CultureInfo.InvariantCulture, "{0:0.#} KB", bytes / 1024.0),
        _ => string.Format(CultureInfo.InvariantCulture, "{0:0.##} MB", bytes / 1024.0 / 1024.0),
    };
}