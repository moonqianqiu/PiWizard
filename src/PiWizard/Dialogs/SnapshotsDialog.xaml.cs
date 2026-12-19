using System.Diagnostics;
using System.IO;
using System.Windows;
using PiWizard.Core;

namespace PiWizard.Dialogs;

public partial class SnapshotsDialog : Window
{
    private sealed class SnapItem
    {
        public required FileInfo File { get; init; }
        public string Display => $"{File.Name}      {File.LastWriteTime:yyyy-MM-dd HH:mm:ss}      {SnapshotManager.FormatSize(File.Length)}";
    }

    private readonly SnapshotManager _manager = new(AppPaths.SnapshotDir);
    private readonly string _targetFile;
    private readonly int _keepCount;

    public bool Restored { get; private set; }

    public SnapshotsDialog(string targetFile, int keepCount)
    {
        InitializeComponent();
        _targetFile = targetFile;
        _keepCount = keepCount;
        RefreshList();
    }

    private void RefreshList()
    {
        var files = _manager.List();
        var items = files.Select(f => new SnapItem { File = f }).ToList();
        SnapshotList.ItemsSource = items;
        SnapshotList.DisplayMemberPath = "Display";
        if (items.Count > 0) SnapshotList.SelectedIndex = 0;

        InfoText.Text = items.Count == 0
            ? $"还没有快照。保存 models.json 时会自动备份到：{AppPaths.SnapshotDir}"
            : $"共 {items.Count} 个快照（按新→旧排序）· 目录：{AppPaths.SnapshotDir}";
        InfoText.ToolTip = InfoText.Text;

        RollbackButton.IsEnabled = items.Count > 0;
    }

    private void OpenDir_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.SnapshotDir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.SnapshotDir}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "打开目录失败：" + ex.Message, "PiWizard", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Rollback_Click(object sender, RoutedEventArgs e)
    {
        if (SnapshotList.SelectedItem is not SnapItem item) return;
        if (string.IsNullOrWhiteSpace(_targetFile))
        {
            MessageBox.Show(this, "当前没有目标 models.json 路径，无法回滚。", "PiWizard", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (MessageBox.Show(this,
                $"确定把 {Path.GetFileName(_targetFile)} 回滚到：\n{item.File.Name}？\n\n回滚前，当前文件也会自动快照一份（pre-restore）以免后悔。",
                "回滚确认", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

        try
        {
            _manager.Restore(item.File.FullName, _targetFile, _keepCount);
            Restored = true;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "回滚失败：" + ex.Message, "PiWizard", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}