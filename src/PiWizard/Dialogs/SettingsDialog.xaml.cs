using System.Globalization;
using System.IO;
using System.Windows;
using PiWizard.Core;

namespace PiWizard.Dialogs;

public partial class SettingsDialog : Window
{
    private readonly AppSettings _base;
    public AppSettings Result { get; private set; }

    public SettingsDialog(AppSettings current)
    {
        InitializeComponent();
        _base = current.Clone();
        Result = current.Clone();

        SnapshotBox.Text = current.SnapshotCount.ToString(CultureInfo.InvariantCulture);
        ProxyBox.Text = current.ProxyUrl;
        ThemeBox.SelectedIndex = current.Theme switch { "Light" => 1, "Dark" => 2, _ => 0 };
        UpdateCacheInfo();
    }

    private void UpdateCacheInfo()
    {
        try
        {
            var t = ModelsDevLoader.GetCacheTime(AppPaths.ModelsDevCachePath);
            if (t is null)
            {
                CacheInfo.Text = "本地缓存：无";
                return;
            }
            var len = new FileInfo(AppPaths.ModelsDevCachePath).Length;
            CacheInfo.Text = $"本地缓存：{t.Value:yyyy-MM-dd HH:mm}（{SnapshotManager.FormatSize(len)}，7 天内有效）";
        }
        catch
        {
            CacheInfo.Text = "本地缓存：无";
        }
    }

    private async void RefreshCatalog_Click(object sender, RoutedEventArgs e)
    {
        RefreshCatalogButton.IsEnabled = false;
        CacheInfo.Text = "正在拉取 models.dev 目录…";
        try
        {
            var proxy = ProxyBox.Text.Trim();
            if (!HttpClients.TryValidateProxy(proxy, out var proxyError))
            {
                CacheInfo.Text = "刷新失败：" + proxyError;
                return;
            }

            using var http = HttpClients.Create(proxy);
            var r = await ModelsDevLoader.LoadAsync(AppPaths.ModelsDevCachePath, http, forceRefresh: true);
            if (r.Catalog is not null)
                CacheInfo.Text = $"{r.Message}（共 {r.Catalog.Entries.Count} 个模型条目）\n" + FormatCacheLine();
            else
                CacheInfo.Text = r.Message;
        }
        catch (Exception ex)
        {
            CacheInfo.Text = "刷新失败：" + ex.Message;
        }
        finally
        {
            RefreshCatalogButton.IsEnabled = true;
        }
    }

    private static string FormatCacheLine()
    {
        var t = ModelsDevLoader.GetCacheTime(AppPaths.ModelsDevCachePath);
        return t is null ? "本地缓存：无" : $"本地缓存：{t.Value:yyyy-MM-dd HH:mm}";
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(SnapshotBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) ||
            count < 0 || count > 999)
        {
            ErrorText.Text = "快照保留份数必须是 0–999 的整数。";
            return;
        }

        var proxy = ProxyBox.Text.Trim();
        if (!HttpClients.TryValidateProxy(proxy, out var proxyError))
        {
            ErrorText.Text = proxyError!;
            return;
        }

        var theme = ThemeBox.SelectedIndex switch { 1 => "Light", 2 => "Dark", _ => "System" };

        Result = _base.Clone();
        Result.SnapshotCount = count;
        Result.ProxyUrl = proxy;
        Result.Theme = theme;
        DialogResult = true;
    }
}