using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using PiWizard.Core;
using PiWizard.Dialogs;

namespace PiWizard;

public partial class App : Application
{
    private static string _themeSetting = "System";
    private static bool _themeEventsHooked;

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandledException;
        base.OnStartup(e);
        HookThemeEvents();
        ApplyTheme(AppSettings.Load().Theme);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_themeEventsHooked)
        {
            try { SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; } catch { /* 退出阶段忽略 */ }
            _themeEventsHooked = false;
        }
        base.OnExit(e);
    }

    private static void HookThemeEvents()
    {
        if (_themeEventsHooked) return;
        try
        {
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            _themeEventsHooked = true;
        }
        catch
        {
            // 系统事件不可用时保持启动时读取的主题，不影响主流程。
        }
    }

    private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (!string.Equals(_themeSetting, "System", StringComparison.Ordinal)) return;
        try
        {
            var dispatcher = Current?.Dispatcher;
            if (dispatcher is null || dispatcher.HasShutdownStarted) return;
            dispatcher.BeginInvoke(new Action(() =>
            {
                if (string.Equals(_themeSetting, "System", StringComparison.Ordinal)) ApplyTheme("System");
            }));
        }
        catch
        {
            // 事件到达时应用正在退出，忽略。
        }
    }

    public static void ApplyTheme(string? theme)
    {
        if (Current is null) return;
        _themeSetting = theme switch
        {
            "Light" => "Light",
            "Dark" => "Dark",
            _ => "System",
        };
        Current.ThemeMode = _themeSetting switch
        {
            "Light" => ThemeMode.Light,
            "Dark" => ThemeMode.Dark,
            _ => ThemeMode.System,
        };

        var isDark = _themeSetting == "Dark" || (_themeSetting == "System" && SystemPrefersDark());
        ApplyPalette(isDark ? DarkPalette : LightPalette);
    }

    // 浅色：暖白纸感（侧栏略深、卡片近白、描边偏暖灰）
    private static readonly (string Key, string Hex)[] LightPalette =
    {
        ("SolidBackgroundFillColorBaseBrush", "#F5F4F1"),
        ("SolidBackgroundFillColorBaseAltBrush", "#EAE9E4"),
        ("SolidBackgroundFillColorSecondaryBrush", "#FAF9F7"),
        ("SolidBackgroundFillColorTertiaryBrush", "#FDFCFA"),
        ("SolidBackgroundFillColorQuarternaryBrush", "#FFFFFF"),
        ("LayerFillColorDefaultBrush", "#FCFBF9"),
        ("LayerFillColorAltBrush", "#F7F6F3"),
        ("CardBackgroundFillColorDefaultBrush", "#FDFCFA"),
        ("CardBackgroundFillColorSecondaryBrush", "#F5F4F0"),
        ("ControlFillColorDefaultBrush", "#FFFFFF"),
        ("ControlFillColorSecondaryBrush", "#F3F1ED"),
        ("ControlFillColorTertiaryBrush", "#E9E6E0"),
        ("ControlFillColorDisabledBrush", "#EFEEEA"),
        ("SubtleFillColorSecondaryBrush", "#EBE8E1"),
        ("SubtleFillColorTertiaryBrush", "#F1EFEA"),
        ("ControlStrokeColorDefaultBrush", "#DDD9D1"),
        ("ControlStrokeColorSecondaryBrush", "#CFCBC2"),
        ("CardStrokeColorDefaultBrush", "#E3E0D8"),
        ("CardStrokeColorDefaultSolidBrush", "#E3E0D8"),
        ("DividerStrokeColorDefaultBrush", "#E1DED6"),
        ("TextFillColorPrimaryBrush", "#201F1C"),
        ("TextFillColorSecondaryBrush", "#5E5951"),
        ("TextFillColorTertiaryBrush", "#8C867C"),
        ("TextFillColorDisabledBrush", "#B2ADA3"),
        ("TextOnAccentFillColorPrimaryBrush", "#FFFFFF"),
        ("SystemFillColorSuccessBrush", "#1B6E45"),
        ("SystemFillColorSuccessBackgroundBrush", "#E4F2E9"),
        ("SystemFillColorCautionBrush", "#8A5A00"),
        ("SystemFillColorCautionBackgroundBrush", "#FAEFD6"),
        ("SystemFillColorCriticalBrush", "#B3261E"),
        ("SystemFillColorCriticalBackgroundBrush", "#FBE8E6"),
        ("SidebarBackgroundBrush", "#EFEEEA"),
        ("ChipBackgroundBrush", "#EBE8E1"),
        ("SelectedItemBrush", "#E3E0D9"),
        ("HoverItemBrush", "#EAE8E1"),
        ("PressedItemBrush", "#DDD9D1"),
    };

    // 深色：中性暖炭灰（不用纯黑，保留层次但不刺眼）
    private static readonly (string Key, string Hex)[] DarkPalette =
    {
        ("SolidBackgroundFillColorBaseBrush", "#272625"),
        ("SolidBackgroundFillColorBaseAltBrush", "#21201F"),
        ("SolidBackgroundFillColorSecondaryBrush", "#2E2D2B"),
        ("SolidBackgroundFillColorTertiaryBrush", "#353331"),
        ("SolidBackgroundFillColorQuarternaryBrush", "#3C3A37"),
        ("LayerFillColorDefaultBrush", "#2C2B29"),
        ("LayerFillColorAltBrush", "#343230"),
        ("CardBackgroundFillColorDefaultBrush", "#31302E"),
        ("CardBackgroundFillColorSecondaryBrush", "#383633"),
        ("ControlFillColorDefaultBrush", "#393735"),
        ("ControlFillColorSecondaryBrush", "#45423E"),
        ("ControlFillColorTertiaryBrush", "#4F4B46"),
        ("ControlFillColorDisabledBrush", "#302F2D"),
        ("SubtleFillColorSecondaryBrush", "#43403B"),
        ("SubtleFillColorTertiaryBrush", "#363431"),
        ("ControlStrokeColorDefaultBrush", "#484440"),
        ("ControlStrokeColorSecondaryBrush", "#403C38"),
        ("CardStrokeColorDefaultBrush", "#423F3A"),
        ("CardStrokeColorDefaultSolidBrush", "#423F3A"),
        ("DividerStrokeColorDefaultBrush", "#3D3A36"),
        ("TextFillColorPrimaryBrush", "#F2EEE8"),
        ("TextFillColorSecondaryBrush", "#C8C1B7"),
        ("TextFillColorTertiaryBrush", "#999287"),
        ("TextFillColorDisabledBrush", "#706B64"),
        ("TextOnAccentFillColorPrimaryBrush", "#10241A"),
        ("SystemFillColorSuccessBrush", "#86D8AA"),
        ("SystemFillColorSuccessBackgroundBrush", "#253C2E"),
        ("SystemFillColorCautionBrush", "#EAC174"),
        ("SystemFillColorCautionBackgroundBrush", "#403421"),
        ("SystemFillColorCriticalBrush", "#F1968C"),
        ("SystemFillColorCriticalBackgroundBrush", "#472927"),
        ("SidebarBackgroundBrush", "#232221"),
        ("ChipBackgroundBrush", "#43403B"),
        ("SelectedItemBrush", "#3B3835"),
        ("HoverItemBrush", "#2F2D2B"),
        ("PressedItemBrush", "#47433F"),
    };

    private static void ApplyPalette((string Key, string Hex)[] palette)
    {
        if (Current is null) return;
        var res = Current.Resources;
        foreach (var (key, hex) in palette)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            res[key] = brush;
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