using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PiWizard.Core;

/// <summary>
/// 快照管理：存放在程序目录的 .piwizard-backups/&lt;目录名&gt;-&lt;路径哈希&gt;/ 下，按配置目录隔离，
/// 文件按时间戳命名，可配置保留份数。根目录下的旧版全局快照保留但不混入当前列表。
/// </summary>
public sealed class SnapshotManager
{
    private const string SnapshotPrefix = "models-";
    private const string TimestampFormat = "yyyyMMdd-HHmmss";

    /// <summary>快照根目录（程序目录下的 .piwizard-backups）。</summary>
    public string RootPath { get; }

    /// <summary>当前配置目录对应的隔离快照目录。</summary>
    public string DirectoryPath { get; }

    /// <summary>当前配置目录的隔离目录名（目录名-哈希）。</summary>
    public string ScopeName { get; }

    public SnapshotManager(string backupRoot, string configDirectory)
    {
        RootPath = backupRoot;
        ScopeName = BuildScopeName(configDirectory);
        DirectoryPath = Path.Combine(backupRoot, ScopeName);
    }

    /// <summary>
    /// 为配置目录生成稳定且可读的隔离目录名：&lt;目录名&gt;-&lt;规范化路径 SHA-256 前 8 位&gt;。
    /// 路径比较不区分大小写并忽略末尾分隔符，保证同一目录总是映射到同一个子目录。
    /// </summary>
    public static string BuildScopeName(string? configDirectory)
    {
        var raw = configDirectory?.Trim() ?? "";
        string full;
        try
        {
            full = raw.Length == 0 ? "" : Path.GetFullPath(raw);
        }
        catch
        {
            full = raw;
        }

        var normalized = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (normalized.Length == 0 && full.Length > 0) normalized = full;
        normalized = normalized.ToLowerInvariant();

        var leaf = Path.GetFileName(normalized);
        if (string.IsNullOrWhiteSpace(leaf)) leaf = "root";
        var safe = SanitizeLeaf(leaf);
        if (safe.Length > 32) safe = safe[..32].TrimEnd(' ', '.');
        if (safe.Length == 0) safe = "config";

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..8].ToLowerInvariant();
        return $"{safe}-{hash}";
    }

    private static string SanitizeLeaf(string leaf)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(leaf.Length);
        foreach (var c in leaf)
            sb.Append(char.IsControl(c) || Array.IndexOf(invalid, c) >= 0 ? '_' : c);
        return sb.ToString().Trim().TrimEnd('.', ' ');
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
        var stamp = DateTime.Now.ToString(TimestampFormat);
        var prefix = suffix is null ? $"{SnapshotPrefix}{stamp}" : $"{SnapshotPrefix}{stamp}-{suffix}";
        var dest = Path.Combine(DirectoryPath, prefix + ".json");
        var n = 2;
        while (File.Exists(dest))
            dest = Path.Combine(DirectoryPath, $"{prefix}-{n++}.json");
        File.Copy(sourceFile, dest, overwrite: false);
        return dest;
    }

    /// <summary>只保留当前配置目录下最新的 keep 份（keep &lt;= 0 时不做任何事）。</summary>
    public void Rotate(int keep)
    {
        if (keep <= 0) return;
        foreach (var f in List().Skip(keep))
        {
            try { f.Delete(); } catch { /* 单个快照删不掉不影响保存 */ }
        }
    }

    /// <summary>回滚：保留份数大于 0 时先把当前文件快照一份（pre-restore），再把快照覆盖回去。</summary>
    public void Restore(string snapshotPath, string targetFile, int keep)
    {
        if (keep > 0) CreateSnapshot(targetFile, "pre-restore");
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

    /// <summary>快照的展示时间：优先取文件名里的创建时间戳，无法解析时退回文件最后写入时间。</summary>
    public static DateTime GetSnapshotTime(FileInfo file)
    {
        var name = file.Name;
        if (name.StartsWith(SnapshotPrefix, StringComparison.Ordinal) &&
            name.Length >= SnapshotPrefix.Length + TimestampFormat.Length &&
            DateTime.TryParseExact(
                name.Substring(SnapshotPrefix.Length, TimestampFormat.Length),
                TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var stamped))
        {
            return stamped;
        }
        return file.LastWriteTime;
    }
}