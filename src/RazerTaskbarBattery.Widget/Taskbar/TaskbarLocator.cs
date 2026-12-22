using RazerTaskbarBattery.Widget.Interop;

namespace RazerTaskbarBattery.Widget.Taskbar;

internal sealed record TaskbarInfo(nint Hwnd, bool IsPrimary, RECT Rect, nint Monitor, RECT MonitorRect, double Scale)
{
    public bool IsHorizontal => Rect.Width > Rect.Height;

    /// <summary>The part of the taskbar that is on screen (an auto-hidden taskbar is mostly off-screen).</summary>
    public RECT VisibleRect => RECT.Intersect(Rect, MonitorRect);

    public bool IsShown =>
        IsHorizontal && User32.IsWindowVisible(Hwnd) && VisibleRect.Height >= Rect.Height * 0.6;
}

/// <summary>
/// Finds every taskbar: the primary one ("Shell_TrayWnd") and one "Shell_SecondaryTrayWnd" per
/// extra monitor that shows a taskbar. These class names are not a documented API, but they have
/// been stable from Windows 7 through Windows 11 and are what Explorer itself registers.
/// </summary>
internal static class TaskbarLocator
{
    public static List<TaskbarInfo> FindAll()
    {
        var result = new List<TaskbarInfo>();

        var primary = User32.FindWindowEx(0, 0, "Shell_TrayWnd", null);
        if (primary != 0 && Describe(primary, true) is { } p) result.Add(p);

        nint secondary = 0;
        while ((secondary = User32.FindWindowEx(0, secondary, "Shell_SecondaryTrayWnd", null)) != 0)
        {
            if (Describe(secondary, false) is { } s) result.Add(s);
        }
        return result;
    }

    public static TaskbarInfo? Describe(nint hwnd, bool isPrimary)
    {
        if (!User32.GetWindowRect(hwnd, out var rect) || rect.IsEmpty) return null;
        var monitor = User32.MonitorFromWindow(hwnd, User32.MONITOR_DEFAULTTONEAREST);
        if (monitor == 0) return null;
        return new TaskbarInfo(hwnd, isPrimary, rect, monitor, User32.GetMonitorRect(monitor), User32.GetMonitorScale(monitor));
    }
}
