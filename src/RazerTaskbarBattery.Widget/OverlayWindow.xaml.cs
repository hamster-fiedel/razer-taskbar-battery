using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using RazerTaskbarBattery.Widget.Interop;
using RazerTaskbarBattery.Widget.Taskbar;

namespace RazerTaskbarBattery.Widget;

/// <summary>
/// One borderless, non-activating, topmost tool window per taskbar. It is not a tray icon and
/// does not appear in Alt+Tab or the taskbar. Its position is set in physical pixels by
/// <see cref="OverlayManager"/>; it never moves itself.
/// </summary>
public partial class OverlayWindow : Window
{
    private readonly OverlayManager _manager;

    public nint Handle { get; }
    public nint TaskbarHwnd { get; }
    internal SteadyAnchor Anchor { get; } = new();

    internal OverlayWindow(OverlayManager manager, WidgetViewModel viewModel, nint taskbarHwnd)
    {
        _manager = manager;
        TaskbarHwnd = taskbarHwnd;
        DataContext = viewModel;
        InitializeComponent();

        // The taskbar becomes this window's OWNER. Windows always keeps an owned window directly
        // above its owner, so when a click brings the taskbar to the front, the overlay moves with it
        // in the same z-order operation. No hide/re-raise gap means no flicker.
        var interop = new WindowInteropHelper(this) { Owner = taskbarHwnd };
        Handle = interop.EnsureHandle();
        long ex = User32.GetWindowLongPtr(Handle, User32.GWL_EXSTYLE);
        ex |= User32.WS_EX_TOOLWINDOW | User32.WS_EX_NOACTIVATE | User32.WS_EX_TOPMOST;
        User32.SetWindowLongPtr(Handle, User32.GWL_EXSTYLE, (nint)ex);

        DpiChanged += (_, _) => _manager.RequestLayout();
    }

    /// <summary>Width the content wants, in DIPs, for a given height.</summary>
    public double MeasureContentWidth(double heightDip)
    {
        Root.Measure(new Size(double.PositiveInfinity, heightDip));
        return Math.Ceiling(Root.DesiredSize.Width);
    }

    private void Root_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => _manager.RefreshNow();
    private void Refresh_Click(object sender, RoutedEventArgs e) => _manager.RefreshNow();
    private void Settings_Click(object sender, RoutedEventArgs e) => OverlayManager.OpenFile(WidgetSettings.FilePath);
    private void Log_Click(object sender, RoutedEventArgs e) => OverlayManager.OpenFile(OverlayManager.LogPath);
    private void Report_Click(object sender, RoutedEventArgs e) => _manager.ShowReport();
    private void Exit_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();
}
