using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PiWizard.Dialogs;

public enum MessageKind
{
    Info,
    Warning,
    Error,
    Question,
}

public enum SavePromptResult
{
    Save,
    Discard,
    Cancel,
}

/// <summary>统一 Fluent 风格的提示 / 确认弹窗，替代系统原生 MessageBox。</summary>
public partial class MessageDialog : Window
{
    private readonly string _message;

    /// <summary>0 = 取消 / 关闭，1 = 主按钮，2 = 次按钮。</summary>
    public int Choice { get; private set; }

    private MessageDialog(Window? owner, string title, string message, MessageKind kind)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        _message = message;
        MessageText.Text = message;
        ApplyKind(kind);

        if (owner is not null)
        {
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = true;
        }
    }

    private void ApplyKind(MessageKind kind)
    {
        if (kind == MessageKind.Info)
        {
            // 信息使用固定 Fluent 蓝（系统 Attention 色会跟随主题强调色，这台机器是绿色）
            var dark = IsDarkTheme();
            IconGlyphText.Text = "\uE946";
            IconBadge.Background = new SolidColorBrush(dark
                ? Color.FromRgb(0x1B, 0x33, 0x48)
                : Color.FromRgb(0xE5, 0xF1, 0xFB));
            IconGlyphText.Foreground = new SolidColorBrush(dark
                ? Color.FromRgb(0x6C, 0xB8, 0xF6)
                : Color.FromRgb(0x00, 0x67, 0xC0));
            return;
        }

        var (glyph, bgKey, fgKey) = kind switch
        {
            MessageKind.Warning => ("\uE7BA", "SystemFillColorCautionBackgroundBrush", "SystemFillColorCautionBrush"),
            MessageKind.Error => ("\uE783", "SystemFillColorCriticalBackgroundBrush", "SystemFillColorCriticalBrush"),
            _ => ("\uE897", "SystemFillColorSuccessBackgroundBrush", "SystemFillColorSuccessBrush"),
        };
        IconGlyphText.Text = glyph;
        IconBadge.SetResourceReference(Border.BackgroundProperty, bgKey);
        IconGlyphText.SetResourceReference(TextBlock.ForegroundProperty, fgKey);
    }

    private static bool IsDarkTheme()
    {
        if (Application.Current?.TryFindResource("SolidBackgroundFillColorBaseBrush") is SolidColorBrush b)
        {
            var c = b.Color;
            return 0.299 * c.R + 0.587 * c.G + 0.114 * c.B < 128;
        }
        return false;
    }

    private void CopyMessage_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(_message); }
        catch { /* 剪贴板被占用时忽略 */ }
    }

    // ---------- 静态入口 ----------

    /// <summary>单按钮提示（知道了）。</summary>
    public static void Show(Window? owner, string message, string title = "提示", MessageKind kind = MessageKind.Info)
    {
        var dlg = new MessageDialog(owner, title, message, kind);
        dlg.ConfigureOk();
        dlg.ShowDialog();
    }

    /// <summary>是 / 否确认；返回 true 表示点击了确认按钮。</summary>
    public static bool Confirm(Window? owner, string message, string title = "请确认",
        string confirmText = "确定", string cancelText = "取消", MessageKind kind = MessageKind.Question)
    {
        var dlg = new MessageDialog(owner, title, message, kind);
        dlg.ConfigureConfirm(confirmText, cancelText);
        dlg.ShowDialog();
        return dlg.Choice == 1;
    }

    /// <summary>三选一：保存 / 不保存 / 取消。</summary>
    public static SavePromptResult AskSave(Window? owner, string message, string title = "未保存的更改")
    {
        var dlg = new MessageDialog(owner, title, message, MessageKind.Question);
        dlg.ConfigureAskSave();
        dlg.ShowDialog();
        return dlg.Choice switch
        {
            1 => SavePromptResult.Save,
            2 => SavePromptResult.Discard,
            _ => SavePromptResult.Cancel,
        };
    }

    // ---------- 按钮配置 ----------

    private void ConfigureOk()
    {
        PrimaryButton.Content = "知道了";
        PrimaryButton.Visibility = Visibility.Visible;
        PrimaryButton.IsDefault = true;
        PrimaryButton.IsCancel = true;
        Loaded += (_, _) => PrimaryButton.Focus();
    }

    private void ConfigureConfirm(string confirmText, string cancelText)
    {
        CancelButton.Content = cancelText;
        CancelButton.Visibility = Visibility.Visible;
        CancelButton.IsDefault = true;
        CancelButton.IsCancel = true;

        PrimaryButton.Content = confirmText;
        PrimaryButton.Visibility = Visibility.Visible;
        PrimaryButton.IsDefault = false;

        // 默认焦点停在“取消”，避免误按 Enter 直接删除
        Loaded += (_, _) => CancelButton.Focus();
    }

    private void ConfigureAskSave()
    {
        CancelButton.Content = "取消";
        CancelButton.Visibility = Visibility.Visible;
        CancelButton.IsCancel = true;

        SecondaryButton.Content = "不保存";
        SecondaryButton.Visibility = Visibility.Visible;

        PrimaryButton.Content = "保存";
        PrimaryButton.Visibility = Visibility.Visible;
        PrimaryButton.IsDefault = true;

        Loaded += (_, _) => PrimaryButton.Focus();
    }

    private void Primary_Click(object sender, RoutedEventArgs e)
    {
        Choice = 1;
        DialogResult = true;
    }

    private void Secondary_Click(object sender, RoutedEventArgs e)
    {
        Choice = 2;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Choice = 0;
        DialogResult = false;
    }
}