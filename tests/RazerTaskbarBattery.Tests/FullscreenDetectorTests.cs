using RazerTaskbarBattery.Widget.Interop;
using RazerTaskbarBattery.Widget.Taskbar;
using Xunit;

namespace RazerTaskbarBattery.Tests;

public class FullscreenDetectorTests
{
    private static RECT Rect(int left, int top, int right, int bottom) => new() { Left = left, Top = top, Right = right, Bottom = bottom };

    private static readonly RECT LeftRect = Rect(-2560, 0, 0, 1440);
    private static readonly RECT RightRect = Rect(0, 0, 2560, 1440);
    private static readonly MonitorSnapshot Left = new(1, LeftRect, Rect(-2560, 0, 0, 1380));
    private static readonly MonitorSnapshot Right = new(2, RightRect, Rect(0, 0, 2560, 1380));
    private static readonly MonitorSnapshot RightAutoHide = new(2, RightRect, RightRect);

    private static readonly WindowSnapshot GameLeft = new(10, LeftRect, 1, false, false);
    private static readonly WindowSnapshot SmallOnLeft = new(11, Rect(-2000, 200, -1000, 900), 1, false, true);
    private static readonly WindowSnapshot BrowserRight = new(12, Rect(100, 100, 1500, 1000), 2, false, true);
    private static readonly WindowSnapshot MaximizedLeft = new(13, Rect(-2568, -8, 8, 1388), 1, true, true);
    private static readonly WindowSnapshot MaximizedAutoHideRight = new(14, Rect(-8, -8, 2568, 1448), 2, true, true);

    private static nint? Find(MonitorSnapshot monitor, params WindowSnapshot[] topToBottom) =>
        FullscreenDetector.FindFullscreenWindow(topToBottom, monitor)?.Hwnd;

    // Regression: clicking the other monitor brought the widget back over the game.
    [Fact]
    public void Game_stays_fullscreen_while_another_monitor_is_active()
    {
        Assert.Equal(10, Find(Left, BrowserRight, GameLeft));
        Assert.Null(Find(Right, BrowserRight, GameLeft));
    }

    [Fact]
    public void Small_window_in_front_does_not_end_fullscreen() => Assert.Equal(10, Find(Left, SmallOnLeft, GameLeft));

    [Fact]
    public void Maximized_window_in_front_of_a_game_shows_the_widget() => Assert.Null(Find(Left, MaximizedLeft, GameLeft));

    // Regression: the widget stayed hidden behind maximized windows when the taskbar hides automatically.
    [Fact]
    public void Maximized_window_is_not_fullscreen_with_an_auto_hidden_taskbar()
    {
        Assert.Null(Find(RightAutoHide, MaximizedAutoHideRight));
        Assert.Equal(20, Find(RightAutoHide, new WindowSnapshot(20, RightRect, 2, true, false)));
        Assert.Equal(21, Find(RightAutoHide, new WindowSnapshot(21, RightRect, 2, false, false)));
    }

    [Fact]
    public void Window_across_both_monitors_counts_on_both()
    {
        var spanning = new WindowSnapshot(30, Rect(-2560, 0, 2560, 1440), 1, false, false);
        Assert.Equal(30, Find(Left, spanning));
        Assert.Equal(30, Find(Right, spanning));
    }

    [Fact]
    public void Empty_desktop_is_not_fullscreen() => Assert.Null(Find(Left));
}
