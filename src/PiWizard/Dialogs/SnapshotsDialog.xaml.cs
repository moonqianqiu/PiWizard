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
        public string Display => $"{File.Name}      {SnapshotManager.GetSnapshotTime(File):yyyy-MM-dd HH:mm:ss}      {SnapshotManager.FormatSize(File.Length)}";
    }

    private readonly SnapshotManager _manager;
    private readonly string _targetFile;
    private readonly int _keepCount;

    public bool Restored { get; private set; }

    public SnapshotsDialog(string targetFile, string configDirectory, int keepCount)
    {
        InitializeComponent();
        _targetFile = targetFile;
        _keepCount = keepCount;
        _manager = new SnapshotManager(AppPaths.SnapshotDir, configDirectory);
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
            ? $"还没有当前配置目录的快照。保存 models.json 时会自动备份到：{_manager.DirectoryPath}"
            : $"共 {items.Count} 个快照（按新→旧排序）· 目录：{_manager.DirectoryPath}";
        InfoText.ToolTip = InfoText.Text;

        RollbackButton.IsEnabled = items.Count > 0;
    }

    private void OpenDir_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_manager.DirectoryPath);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_manager.DirectoryPath}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageDialog.Show(this, "打开目录失败：" + ex.Message, "打开目录失败", MessageKind.Error);
        }
    }

    private void Rollback_Click(object sender, RoutedEventArgs e)
    {
        if (SnapshotList.SelectedItem is not SnapItem item) return;
        if (string.IsNullOrWhiteSpace(_targetFile))
        {
            MessageDialog.Show(this, "当前没有目标 models.json 路径，无法回滚。", "无法回滚", MessageKind.Info);
            return;
        }

        var backupNote = _keepCount > 0
            ? "回滚前，当前文件也会自动快照一份（pre-restore）以免后悔。"
            : "当前快照保留份数为 0，本次回滚不会自动备份当前文件。";
        if (!MessageDialog.Confirm(this,
                $"确定把 {Path.GetFileName(_targetFile)} 回滚到：\n{item.File.Name}？\n\n{backupNote}",
                "回滚确认", "回滚", "取消", MessageKind.Warning)) return;

        try
        {
            _manager.Restore(item.File.FullName, _targetFile, _keepCount);
            Restored = true;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            MessageDialog.Show(this, "回滚失败：" + ex.Message, "回滚失败", MessageKind.Error);
        }
    }
}