namespace PiWizard.Core;

/// <summary>绿色便携：所有配置、缓存、快照都放在程序所在目录，不碰注册表与 AppData。</summary>
public static class AppPaths
{
    /// <summary>程序所在目录（exe 同级）。</summary>
    public static string BaseDir => AppContext.BaseDirectory;

    public static string SettingsPath => Path.Combine(BaseDir, "settings.json");

    /// <summary>快照目录：程序所在目录下的 .piwizard-backups。</summary>
    public static string SnapshotDir => Path.Combine(BaseDir, ".piwizard-backups");

    public static string CacheDir => Path.Combine(BaseDir, "cache");

    public static string ModelsDevCachePath => Path.Combine(CacheDir, "models.dev.json");

    /// <summary>pi 默认的 agent 目录：%USERPROFILE%\.pi\agent。</summary>
    public static string DefaultPiAgentDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".pi", "agent");

    public static string ModelsFileName => "models.json";
}