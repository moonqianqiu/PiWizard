using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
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

        var isDark = theme == "Dark" || (theme != "Light" && SystemPrefersDark());
        ApplyDarkPalette(isDark);
    }

    // 深色模式不直接使用 Fluent 默认的近纯黑，而是覆盖一套更柔和的中性暖灰调色板
    private static readonly (string Key, string Hex)[] DarkPalette =
    {
        ("SolidBackgroundFillColorBaseBrush", "#262524"),
        ("SolidBackgroundFillColorBaseAltBrush", "#222120"),
        ("SolidBackgroundFillColorSecondaryBrush", "#2B2A28"),
        ("SolidBackgroundFillColorTertiaryBrush", "#32302D"),
        ("SolidBackgroundFillColorQuarternaryBrush", "#393734"),
        ("LayerFillColorDefaultBrush", "#2C2B29"),
        ("LayerFillColorAltBrush", "#34322F"),
        ("CardBackgroundFillColorDefaultBrush", "#31302E"),
        ("CardBackgroundFillColorSecondaryBrush", "#383633"),
        ("ControlFillColorDefaultBrush", "#3A3835"),
        ("ControlFillColorSecondaryBrush", "#423F3B"),
        ("ControlFillColorTertiaryBrush", "#4B4843"),
        ("ControlFillColorDisabledBrush", "#302E2C"),
        ("SubtleFillColorSecondaryBrush", "#3D3A36"),
        ("SubtleFillColorTertiaryBrush", "#47443F"),
        ("ControlStrokeColorDefaultBrush", "#4D4943"),
        ("ControlStrokeColorSecondaryBrush", "#423F3A"),
        ("CardStrokeColorDefaultBrush", "#45413C"),
        ("CardStrokeColorDefaultSolidBrush", "#45413C"),
        ("DividerStrokeColorDefaultBrush", "#423E39"),
        ("TextFillColorPrimaryBrush", "#F0ECE6"),
        ("TextFillColorSecondaryBrush", "#C4BDB3"),
        ("TextFillColorTertiaryBrush", "#979087"),
        ("TextFillColorDisabledBrush", "#6F6A63"),
        ("TextOnAccentFillColorPrimaryBrush", "#10241A"),
    };

    private static void ApplyDarkPalette(bool dark)
    {
        if (Current is null) return;
        var res = Current.Resources;
        foreach (var (key, hex) in DarkPalette)
        {
            if (dark)
                res[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            else
                res.Remove(key);
        }
    }

    private static bool SystemPrefersDark()
    {
        try
        {
            var v = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1);
            return v is int i && i == 0;
        }
        catch
        {
            return false;
        }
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