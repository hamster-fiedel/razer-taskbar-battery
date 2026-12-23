using RazerTaskbarBattery.Widget.Interop;

namespace RazerTaskbarBattery.Widget.Taskbar;

/// <summary>
/// Keeps the widget from jumping each time a program adds or removes a tray icon.
/// If the tray grows, the widget moves left at once, because it would cover an icon otherwise.
/// If the tray shrinks, the widget stays, and closes the gap only after <see cref="HoldTime"/>
/// without needing that space again.
/// </summary>
internal sealed class SteadyAnchor
{
    public static readonly TimeSpan HoldTime = TimeSpan.FromMinutes(10);

    private (bool IsWidgetsButton, int Left, int Right)? _context;
    private int _held;
    private TimeSpan? _unusedSince;
    private int _leftmostSince;

    /// <param name="now">Any clock that only runs forward.</param>
    /// <returns>The x coordinate to stay left of; null if none is known yet.</returns>
    public int? Update(TaskbarAnchors? anchors, RECT taskbar, TimeSpan now)
    {
        if ((anchors?.WidgetsButtonLeft ?? anchors?.TrayLeft) is not int current)
        {
            // Nothing found this time: stay, unless the taskbar itself has changed.
            return _context is { } c && c.Left == taskbar.Left && c.Right == taskbar.Right ? _held : null;
        }

        var context = (anchors!.WidgetsButtonLeft is not null, taskbar.Left, taskbar.Right);
        if (_context != context || current <= _held)
        {
            _context = context;
            _held = current;
            _unusedSince = null;
            return _held;
        }

        if (_unusedSince is not { } since)
        {
            _unusedSince = now;
            _leftmostSince = current;
            return _held;
        }

        _leftmostSince = Math.Min(_leftmostSince, current);
        if (now - since >= HoldTime)
        {
            _held = _leftmostSince;
            _unusedSince = null;
        }
        return _held;
    }
}
