namespace PiWizard.Core;

public enum ModelsLoadState
{
    Loaded,
    Missing,
    Failed,
}

public sealed record ModelsLoadOutcome(
    ModelsLoadState State,
    string ConfigDir,
    string FilePath,
    ModelsDocument? Document,
    string? Error);

/// <summary>解析配置目录与 models.json 的加载状态，避免加载失败时回退成空白文档覆盖原文件。</summary>
public static class ModelsWorkspace
{
    public static ModelsLoadOutcome LoadDirectory(string dir)
    {
        var path = Path.Combine(dir, AppPaths.ModelsFileName);
        if (!File.Exists(path))
            return new ModelsLoadOutcome(ModelsLoadState.Missing, dir, path, null, null);
        try
        {
            return new ModelsLoadOutcome(ModelsLoadState.Loaded, dir, path, ModelsDocument.Load(path), null);
        }
        catch (Exception ex)
        {
            return new ModelsLoadOutcome(ModelsLoadState.Failed, dir, path, null, ex.Message);
        }
    }

    /// <summary>
    /// 启动解析：优先用户配置目录（默认 .pi\agent）；配置目录不存在时先退回默认目录，再检查其中是否已有 models.json。
    /// 若目标目录已有 models.json 但加载失败，返回 Failed 且 Document 为 null，绝不回退成空白文档。
    /// </summary>
    public static ModelsLoadOutcome ResolveStartup(string? configuredDir, string defaultDir)
    {
        var startDir = !string.IsNullOrWhiteSpace(configuredDir) ? configuredDir!.Trim() : defaultDir;
        var dir = Directory.Exists(startDir) ? startDir : defaultDir;

        var existing = LoadDirectory(dir);
        if (existing.State != ModelsLoadState.Missing) return existing;

        return new ModelsLoadOutcome(ModelsLoadState.Missing, dir, existing.FilePath, ModelsDocument.CreateEmpty(), null);
    }

    /// <summary>
    /// 计算启动后应持久化的配置目录：用户已配置的路径即便临时不可用回退到默认目录也保留原值，
    /// 只有从未配置时才写入本次解析出的目录。
    /// </summary>
    public static string ResolvePersistedConfigDirectory(string? configuredDir, string resolvedDir) =>
        string.IsNullOrWhiteSpace(configuredDir) ? resolvedDir : configuredDir;
}