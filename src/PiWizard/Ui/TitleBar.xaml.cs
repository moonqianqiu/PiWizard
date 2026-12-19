using System.Windows;
using System.Windows.Controls;

namespace PiWizard.Ui;

/// <summary>自绘窗口标题栏：显示标题 + 最小化/最大化/关闭按钮，可随内容区域一起拖拽窗口。</summary>
public partial class TitleBar : UserControl
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(TitleBar),
            new PropertyMetadata("", (d, e) => ((TitleBar)d).TitleText.Text = e.NewValue as string ?? ""));

    public static readonly DependencyProperty ShowMinMaxProperty =
        DependencyProperty.Register(nameof(ShowMinMax), typeof(bool), typeof(TitleBar),
            new PropertyMetadata(false, (d, e) => ((TitleBar)d).ApplyShowMinMax((bool)e.NewValue)));

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public bool ShowMinMax
    {
        get => (bool)GetValue(ShowMinMaxProperty);
        set => SetValue(ShowMinMaxProperty, value);
    }

    public TitleBar()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private Window? OwnerWindow => Window.GetWindow(this);

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        TitleText.Text = Title;
        ApplyShowMinMax(ShowMinMax);
        if (OwnerWindow is { } w)
        {
            WindowMaximizeFix.Attach(w);
            w.StateChanged += OnWindowStateChanged;
            UpdateMaxGlyph(w);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (OwnerWindow is { } w) w.StateChanged -= OnWindowStateChanged;
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (sender is Window w) UpdateMaxGlyph(w);
    }

    private void UpdateMaxGlyph(Window w)
    {
        var maximized = w.WindowState == WindowState.Maximized;
        MaxGlyph.Text = maximized ? "\uE923" : "\uE922";
        MaxButton.ToolTip = maximized ? "还原" : "最大化";
    }

    private void ApplyShowMinMax(bool show)
    {
        MinButton.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        MaxButton.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Min_Click(object sender, RoutedEventArgs e)
    {
        if (OwnerWindow is { } w) SystemCommands.MinimizeWindow(w);
    }

    private void Max_Click(object sender, RoutedEventArgs e)
    {
        if (OwnerWindow is not { } w) return;
        if (w.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(w);
        else SystemCommands.MaximizeWindow(w);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => OwnerWindow?.Close();
}