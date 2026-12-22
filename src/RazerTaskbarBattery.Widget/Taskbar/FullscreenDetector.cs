using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using RazerTaskbarBattery.Widget.Interop;

namespace RazerTaskbarBattery.Widget.Taskbar;

/// <param name="HasFrame">Has a title bar or a sizing border, unlike a real fullscreen window.</param>
internal readonly record struct WindowSnapshot(nint Hwnd, RECT Rect, nint Monitor, bool IsMaximized, bool HasFrame);

internal readonly record struct MonitorSnapshot(nint Handle, RECT Rect, RECT WorkArea);

/// <summary>
/// Finds the monitors that show a fullscreen window (game, video, presentation). Every monitor is checked
/// on its own, so a game stays "fullscreen" while the user works on another monitor.
/// </summary>
internal static unsafe class FullscreenDetector
{
    private static readonly HashSet<string> ShellClasses =
    [
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "MultitaskingViewFrame", "ForegroundStaging",
    ];

    /// <summary>Monitor handle and the fullscreen window on it.</summary>
    public static Dictionary<nint, nint> Find(IEnumerable<nint> monitors)
    {
        var windows = SnapshotWindows();
        var result = new Dictionary<nint, nint>();
        foreach (var handle in monitors.Distinct())
        {
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!User32.GetMonitorInfo(handle, ref info)) continue;
            if (FindFullscreenWindow(windows, new(handle, info.rcMonitor, info.rcWork)) is { } window)
                result[handle] = window.Hwnd;
        }
        return result;
    }

    /// <summary>
    /// The frontmost window that fills the monitor or is maximized on it decides; smaller windows in front are ignored.
    /// </summary>
    internal static WindowSnapshot? FindFullscreenWindow(IEnumerable<WindowSnapshot> topToBottom, MonitorSnapshot monitor)
    {
        // With an auto-hidden taskbar the work area is the whole monitor, so a normal maximized window covers it too.
        bool taskbarReservesNoSpace = Covers(monitor.WorkArea, monitor.Rect);

        foreach (var w in topToBottom)
        {
            if (Covers(w.Rect, monitor.Rect))
                return taskbarReservesNoSpace && w.IsMaximized && w.HasFrame ? null : w;
            if (w.IsMaximized && w.Monitor == monitor.Handle) return null;
        }
        return null;
    }

    private static bool Covers(RECT r, RECT m) =>
        r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;

    private static List<WindowSnapshot> SnapshotWindows()
    {
        var handles = new List<nint>();
        var gc = GCHandle.Alloc(handles);
        try { User32.EnumWindows(&Collect, GCHandle.ToIntPtr(gc)); } // front to back
        finally { gc.Free(); }

        var foreground = User32.GetForegroundWindow();
        var result = new List<WindowSnapshot>();
        foreach (var hwnd in handles)
        {
            if (!User32.IsWindowVisible(hwnd) || User32.IsIconic(hwnd)) continue;

            // Overlays of graphics card tools and the like are often invisible windows as large as the monitor.
            long ex = User32.GetWindowLongPtr(hwnd, User32.GWL_EXSTYLE);
            if (hwnd != foreground && (ex & (User32.WS_EX_TRANSPARENT | User32.WS_EX_TOOLWINDOW | User32.WS_EX_NOACTIVATE)) != 0) continue;

            // Cloaked: exists but is not shown, e.g. on another virtual desktop or a suspended Store app.
            if (User32.DwmGetWindowAttribute(hwnd, User32.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) continue;

            User32.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == (uint)Environment.ProcessId || ShellClasses.Contains(User32.GetClassName(hwnd))) continue;
            if (!User32.GetWindowRect(hwnd, out var rect) || rect.IsEmpty) continue;

            long style = User32.GetWindowLongPtr(hwnd, User32.GWL_STYLE);
            bool hasFrame = (style & User32.WS_CAPTION) == User32.WS_CAPTION || (style & User32.WS_THICKFRAME) != 0;
            result.Add(new(hwnd, rect, User32.MonitorFromWindow(hwnd, User32.MONITOR_DEFAULTTONULL), User32.IsZoomed(hwnd), hasFrame));
        }
        return result;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Collect(nint hwnd, nint context)
    {
        if (GCHandle.FromIntPtr(context).Target is List<nint> handles) handles.Add(hwnd);
        return 1;
    }
}
