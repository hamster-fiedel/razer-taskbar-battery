using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using RazerTaskbarBattery.Core;
using RazerTaskbarBattery.Core.Devices;
using RazerTaskbarBattery.Service;
using RazerTaskbarBattery.Widget.Interop;
using RazerTaskbarBattery.Widget.Taskbar;

namespace RazerTaskbarBattery.Widget;

/// <summary>
/// Keeps exactly one <see cref="OverlayWindow"/> per visible taskbar and keeps each one positioned,
/// above its taskbar in z-order, and hidden while that monitor shows a fullscreen app.
///
/// Positioning approach (Windows 11 has no API for putting content into the taskbar):
///  * taskbars = Shell_TrayWnd + Shell_SecondaryTrayWnd windows, rect via GetWindowRect (physical px);
///  * the anchor (Widgets button / tray) comes from UI Automation, cached by <see cref="TaskbarAnchorProbe"/>;
///  * the overlay is a topmost WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW window placed with SetWindowPos.
/// Clicking the taskbar raises it above other topmost windows, so the overlay re-raises itself
/// on foreground changes and on a short timer, but only when the taskbar is actually above it.
/// Re-layout happens on: timer (500 ms), TaskbarCreated (Explorer restart), WM_DISPLAYCHANGE,
/// WM_SETTINGCHANGE, WM_DPICHANGED, and foreground-window changes.
/// </summary>
internal sealed unsafe class OverlayManager : IDisposable
{
    public static string LogPath => Path.Combine(WidgetSettings.DataDirectory, "widget.log");

    private static OverlayManager? s_instance; // for the static WinEvent callback

    private WidgetSettings _settings;
    private BatteryPollingService _service;
    private DeviceCatalog _catalog;
    private ReportWindow? _reportWindow;
    private readonly WidgetViewModel _viewModel;
    private readonly LogSink _log;
    private readonly Dictionary<nint, OverlayWindow> _overlays = new();
    private readonly TaskbarAnchorProbe _anchors;
    private readonly DispatcherTimer _timer;
    private readonly HwndSource _messageSink;
    private readonly uint _taskbarCreatedMessage;
    private HashSet<nint> _fullscreenMonitors = [];
    private nint _foregroundHook;
    private bool _layoutQueued;

    public OverlayManager(WidgetSettings settings, BatteryPollingService service, DeviceCatalog catalog, WidgetViewModel viewModel, LogSink log)
    {
        _settings = settings;
        _service = service;
        _catalog = catalog;
        _viewModel = viewModel;
        _log = log;
        s_instance = this;

        _viewModel.SetTheme(IsLightTaskbar());
        _anchors = new TaskbarAnchorProbe(TimeSpan.FromSeconds(2), log);

        // Hidden top-level window: receives broadcast messages (TaskbarCreated, display/setting changes).
        // A message-only window would not receive broadcasts.
        _taskbarCreatedMessage = User32.RegisterWindowMessage("TaskbarCreated");
        _messageSink = new HwndSource(new HwndSourceParameters("RazerTaskbarBatteryWidget.MessageSink")
        {
            Width = 0, Height = 0, WindowStyle = unchecked((int)0x80000000), // WS_POPUP, never shown
            ExtendedWindowStyle = (int)User32.WS_EX_TOOLWINDOW,
        });
        _messageSink.AddHook(WndProc);

        _foregroundHook = User32.SetWinEventHook(User32.EVENT_SYSTEM_FOREGROUND, User32.EVENT_SYSTEM_FOREGROUND, 0,
            &OnForegroundChanged, 0, 0, User32.WINEVENT_OUTOFCONTEXT | User32.WINEVENT_SKIPOWNPROCESS);

        _service.Publisher.StateChanged += OnStateChanged;

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += (_, _) => Layout();
        _timer.Start();

        Layout();
    }

    /// <summary>The device report uses the current service, so that must not be replaced while it is open.</summary>
    public bool IsReportOpen => _reportWindow is not null;

    /// <summary>Uses changed settings from now on. The service may be the same one as before.</summary>
    public void Apply(WidgetSettings settings, BatteryPollingService service, DeviceCatalog catalog)
    {
        _settings = settings;
        _catalog = catalog;
        if (!ReferenceEquals(_service, service))
        {
            _service.Publisher.StateChanged -= OnStateChanged;
            _service = service;
            _service.Publisher.StateChanged += OnStateChanged;
        }
        _viewModel.Apply(settings, service.Options.PollInterval);
        Layout();
    }

    public void RefreshNow() => _service.RequestRefresh();

    public void RequestLayout()
    {
        if (_layoutQueued) return;
        _layoutQueued = true;
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => { _layoutQueued = false; Layout(); });
    }

    private void OnStateChanged(object? sender, BatteryStateChangedEventArgs e)
    {
        if (e.IsSignificant) _log(LogLevel.Info, $"State: {e.Current.Status} {e.Current.Connection} {e.Current.BatteryPercent?.ToString() ?? "--"}% {e.Current.Charging}" + (e.Current.LastError is null ? "" : $" ({e.Current.LastError})"));
        _messageSink.Dispatcher.BeginInvoke(() => { _viewModel.Update(_service.Current); RequestLayout(); });
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnForegroundChanged(nint hook, uint evt, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        // Out-of-context hooks are delivered on the thread that installed them (the UI thread).
        try { s_instance?.Layout(); } catch { /* never throw into native code */ }
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if ((uint)msg == _taskbarCreatedMessage)
        {
            _log(LogLevel.Info, "TaskbarCreated: Explorer restarted, rebuilding overlays.");
            _anchors.ProbeSoon();
            RequestLayout();
        }
        else if (msg == User32.WM_DISPLAYCHANGE)
        {
            _anchors.ProbeSoon();
            RequestLayout();
        }
        else if (msg == User32.WM_SETTINGCHANGE)
        {
            string? area = lParam != 0 ? Marshal.PtrToStringUni(lParam) : null;
            if (area == "ImmersiveColorSet") _viewModel.SetTheme(IsLightTaskbar());
            _anchors.ProbeSoon();
            RequestLayout();
        }
        else if (msg == User32.WM_POWERBROADCAST && wParam == User32.PBT_APMRESUMEAUTOMATIC)
        {
            _log(LogLevel.Info, "Resumed from sleep, refreshing.");
            _service.RequestRefresh();
        }
        return 0;
    }

    private void Layout()
    {
        _viewModel.Update(_service.Current); // keeps relative times / freshness current

        var taskbars = TaskbarLocator.FindAll()
            .Where(t => t.IsPrimary || _settings.ShowOnSecondaryTaskbars)
            .ToList();
        _anchors.SetTaskbars(taskbars.Select(t => t.Hwnd));

        // Close overlays whose taskbar is gone (monitor removed, Explorer restarted -> new HWNDs).
        // Also drop overlays whose own window died: the taskbar is their owner, and Windows destroys
        // owned windows together with their owner (Explorer restart).
        var liveTaskbars = taskbars.Select(t => t.Hwnd).ToHashSet();
        foreach (var (hwnd, stale) in _overlays.Where(kv => !liveTaskbars.Contains(kv.Key) || !User32.IsWindow(kv.Value.Handle)).ToList())
        {
            _overlays.Remove(hwnd);
            try { stale.Close(); } catch (InvalidOperationException) { /* already closing / destroyed */ }
            _log(LogLevel.Info, $"Removed overlay for taskbar 0x{hwnd:X}.");
        }

        HashSet<nint> fullscreenMonitors = _settings.HideOverFullscreenApps ? FindFullscreenMonitors(taskbars) : [];

        foreach (var taskbar in taskbars)
        {
            if (!_overlays.TryGetValue(taskbar.Hwnd, out var overlay))
            {
                overlay = new OverlayWindow(this, _viewModel, taskbar.Hwnd);
                _overlays[taskbar.Hwnd] = overlay;
                var created = overlay;
                created.Closed += (_, _) =>
                {
                    if (_overlays.TryGetValue(created.TaskbarHwnd, out var current) && ReferenceEquals(current, created))
                    {
                        _overlays.Remove(created.TaskbarHwnd);
                        RequestLayout(); // recreate promptly if the taskbar still/again exists
                    }
                };
                _log(LogLevel.Info, $"Created overlay for {(taskbar.IsPrimary ? "primary" : "secondary")} taskbar 0x{taskbar.Hwnd:X} at {taskbar.Rect} (scale {taskbar.Scale:0.##}).");
            }

            bool show = taskbar.IsShown && !fullscreenMonitors.Contains(taskbar.Monitor);
            if (!show)
            {
                if (overlay.IsVisible) overlay.Hide();
                continue;
            }

            Position(overlay, taskbar);
            if (!overlay.IsVisible) overlay.Show();
            EnsureAboveTaskbar(overlay, taskbar.Hwnd);
        }
    }

    private void Position(OverlayWindow overlay, TaskbarInfo taskbar)
    {
        double scale = taskbar.Scale;
        var bar = taskbar.VisibleRect;

        // Same vertical inset as the taskbar's own buttons (4 DIP top and bottom).
        int inset = (int)Math.Round(4 * scale);
        int height = Math.Max(16, bar.Height - 2 * inset);
        double heightDip = height / scale;
        int width = (int)Math.Ceiling(overlay.MeasureContentWidth(heightDip) * scale);
        int gap = (int)Math.Round(_settings.Gap * scale);
        int offset = (int)Math.Round(_settings.OffsetX * scale);

        int x;
        if (_settings.Placement == WidgetPlacement.FarLeft)
        {
            x = bar.Left + gap + offset;
        }
        else
        {
            int anchorRight = overlay.Anchor.Update(_anchors.Get(taskbar.Hwnd), bar, TimeSpan.FromMilliseconds(Environment.TickCount64))
                ?? bar.Right - (int)Math.Round(260 * scale); // until the first UIA probe completes
            x = anchorRight - gap - width + offset;
        }
        int y = bar.Top + (bar.Height - height) / 2;

        User32.GetWindowRect(overlay.Handle, out var current);
        if (current.Left != x || current.Top != y || current.Width != width || current.Height != height)
            User32.SetWindowPos(overlay.Handle, 0, x, y, width, height,
                User32.SWP_NOZORDER | User32.SWP_NOACTIVATE | User32.SWP_NOOWNERZORDER);
    }

    /// <summary>Re-raise into the topmost band only if the taskbar has come above us (e.g. after a taskbar click).</summary>
    private static void EnsureAboveTaskbar(OverlayWindow overlay, nint taskbarHwnd)
    {
        bool taskbarAbove = false;
        int guard = 0;
        for (nint w = User32.GetWindow(overlay.Handle, User32.GW_HWNDPREV); w != 0 && guard < 512; w = User32.GetWindow(w, User32.GW_HWNDPREV), guard++)
        {
            if (w == taskbarHwnd) { taskbarAbove = true; break; }
        }
        if (taskbarAbove)
            User32.SetWindowPos(overlay.Handle, User32.HWND_TOPMOST, 0, 0, 0, 0,
                User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOACTIVATE | User32.SWP_NOOWNERZORDER);
    }

    /// <summary>Monitors that show a fullscreen window. Changes are logged, to explain a hidden widget.</summary>
    private HashSet<nint> FindFullscreenMonitors(IEnumerable<TaskbarInfo> taskbars)
    {
        var found = FullscreenDetector.Find(taskbars.Select(t => t.Monitor));
        var monitors = found.Keys.ToHashSet();
        if (!monitors.SetEquals(_fullscreenMonitors))
        {
            _log(LogLevel.Info, found.Count == 0
                ? "No fullscreen window."
                : "Fullscreen window: " + string.Join(", ", found.Select(f => $"{User32.GetClassName(f.Value)} on monitor 0x{f.Key:X}")));
            _fullscreenMonitors = monitors;
        }
        return monitors;
    }

    private static bool IsLightTaskbar()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int v && v != 0;
    }

    public static void OpenFile(string path)
    {
        try { if (File.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch { /* nothing useful to do */ }
    }

    public void ShowReport()
    {
        if (_reportWindow is null)
        {
            _reportWindow = new ReportWindow(_service, _catalog, _log);
            _reportWindow.Closed += (_, _) => _reportWindow = null;
            _reportWindow.Show();
        }
        _reportWindow.Activate();
    }

    public void Dispose()
    {
        _timer.Stop();
        _service.Publisher.StateChanged -= OnStateChanged;
        if (_foregroundHook != 0) { User32.UnhookWinEvent(_foregroundHook); _foregroundHook = 0; }
        _anchors.Dispose();
        var overlays = _overlays.Values.ToList();
        _overlays.Clear(); // before Close(): the Closed handler must not see them
        foreach (var o in overlays)
        {
            try { o.Close(); } catch (InvalidOperationException) { }
        }
        _messageSink.RemoveHook(WndProc);
        _messageSink.Dispose();
        s_instance = null;
    }
}
