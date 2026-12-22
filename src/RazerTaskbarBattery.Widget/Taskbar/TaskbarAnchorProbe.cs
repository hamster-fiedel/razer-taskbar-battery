using System.Collections.Concurrent;
using System.Windows.Automation;
using RazerTaskbarBattery.Core;

namespace RazerTaskbarBattery.Widget.Taskbar;

/// <summary>Physical-pixel x coordinates of things on one taskbar, read through UI Automation.</summary>
internal sealed record TaskbarAnchors(int? WidgetsButtonLeft, int? TrayLeft, DateTimeOffset ProbedAt);

/// <summary>
/// Windows exposes no API for the Widgets button position, so read it through UI Automation
/// (AutomationId "WidgetsButton"; tray buttons are "SystemTrayIcon"/"NotifyItemIcon").
/// UIA talks to Explorer cross-process and could stall if Explorer hangs, so it runs on a
/// background timer and the UI only reads the cached result.
/// </summary>
internal sealed class TaskbarAnchorProbe : IDisposable
{
    private readonly ConcurrentDictionary<nint, TaskbarAnchors> _cache = new();
    private readonly LogSink _log;
    private readonly Timer _timer;
    private volatile nint[] _taskbars = [];
    private int _running;
    private readonly Dictionary<nint, string> _lastErrors = []; // only used by Probe, which never runs twice at once

    private static readonly Condition WidgetsCondition =
        new PropertyCondition(AutomationElement.AutomationIdProperty, "WidgetsButton");

    private static readonly Condition TrayCondition = new OrCondition(
        new PropertyCondition(AutomationElement.AutomationIdProperty, "SystemTrayIcon"),
        new PropertyCondition(AutomationElement.AutomationIdProperty, "NotifyItemIcon"));

    public TaskbarAnchorProbe(TimeSpan interval, LogSink log)
    {
        _log = log;
        _timer = new Timer(_ => Probe(), null, TimeSpan.Zero, interval);
    }

    public void SetTaskbars(IEnumerable<nint> hwnds)
    {
        var set = hwnds.ToArray();
        _taskbars = set;
        foreach (var stale in _cache.Keys.Except(set)) _cache.TryRemove(stale, out _);
    }

    public void ProbeSoon() => _timer.Change(TimeSpan.FromMilliseconds(300), TimeSpan.FromSeconds(2));

    public TaskbarAnchors? Get(nint hwnd) => _cache.TryGetValue(hwnd, out var a) ? a : null;

    private void Probe()
    {
        if (Interlocked.Exchange(ref _running, 1) == 1) return;
        try
        {
            foreach (var hwnd in _taskbars)
            {
                try
                {
                    var taskbar = AutomationElement.FromHandle(hwnd);

                    int? widgets = null;
                    var w = taskbar.FindFirst(TreeScope.Descendants, WidgetsCondition);
                    if (w is not null)
                    {
                        var r = w.Current.BoundingRectangle;
                        if (!r.IsEmpty && r.Width > 0 && !w.Current.IsOffscreen) widgets = (int)Math.Round(r.Left);
                    }

                    int? tray = null;
                    foreach (AutomationElement e in taskbar.FindAll(TreeScope.Descendants, TrayCondition))
                    {
                        var r = e.Current.BoundingRectangle;
                        if (r.IsEmpty || r.Width <= 0) continue;
                        int left = (int)Math.Round(r.Left);
                        tray = tray is null ? left : Math.Min(tray.Value, left);
                    }

                    var anchors = new TaskbarAnchors(widgets, tray, DateTimeOffset.Now);
                    var previous = Get(hwnd);
                    _cache[hwnd] = anchors;
                    _lastErrors.Remove(hwnd);
                    if (previous is null || previous.WidgetsButtonLeft != widgets || previous.TrayLeft != tray)
                        _log(LogLevel.Info, $"Taskbar 0x{hwnd:X}: widgets button left={widgets?.ToString() ?? "none"}, tray left={tray?.ToString() ?? "none"}");
                }
                catch (Exception ex)
                {
                    // Catch everything: an exception that escapes a timer callback ends the whole process.
                    // The last known position stays in use until a later probe succeeds.
                    string error = $"UIA probe of taskbar 0x{hwnd:X} failed: {ex.GetType().Name}: {ex.Message}";
                    _log(_lastErrors.GetValueOrDefault(hwnd) == error ? LogLevel.Trace : LogLevel.Warning, error);
                    _lastErrors[hwnd] = error;
                }
            }
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }

    public void Dispose() => _timer.Dispose();
}
