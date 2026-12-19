using System.Windows;
using System.Windows.Threading;
using PiWizard.Core;
using PiWizard.Dialogs;

namespace PiWizard;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandledException;
        base.OnStartup(e);
        ApplyTheme(AppSettings.Load().Theme);
    }

    public static void ApplyTheme(string? theme)
    {
        if (Current is null) return;
        Current.ThemeMode = theme switch
        {
            "Light" => ThemeMode.Light,
            "Dark" => ThemeMode.Dark,
            _ => ThemeMode.System,
        };
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var message = "发生未处理的错误：\n\n" + e.Exception.Message;
        try
        {
            MessageDialog.Show(null, message, "发生错误", MessageKind.Error);
        }
        catch
        {
            // 极端情况下自绘弹窗本身失败，退回系统弹窗保证错误可见
            MessageBox.Show(message, "PiWizard", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        e.Handled = true;
    }
}