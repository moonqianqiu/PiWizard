using System.Windows;
using System.Windows.Threading;
using PiWizard.Core;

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
        MessageBox.Show("发生未处理的错误：\n\n" + e.Exception.Message, "PiWizard",
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}