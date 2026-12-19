using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PiWizard.Core;

/// <summary>保存在程序目录 settings.json 的便携设置。</summary>
public sealed class AppSettings
{
    public string? ConfigDirectory { get; set; }

    /// <summary>快照保留份数；0 = 不创建快照。</summary>
    public int SnapshotCount { get; set; } = 10;

    /// <summary>代理地址（如 http://127.0.0.1:9909）；留空 = 跟随系统。</summary>
    public string ProxyUrl { get; set; } = "";

    /// <summary>System / Light / Dark。</summary>
    public string Theme { get; set; } = "System";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsPath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsPath), JsonOptions) ?? new AppSettings();
        }
        catch
        {
            // 设置损坏时回退默认值，不阻塞启动。
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(AppPaths.SettingsPath, JsonSerializer.Serialize(this, JsonOptions), new UTF8Encoding(false));
        }
        catch
        {
            // 程序目录不可写时忽略，不影响主流程。
        }
    }

    public AppSettings Clone() => (AppSettings)MemberwiseClone();
}