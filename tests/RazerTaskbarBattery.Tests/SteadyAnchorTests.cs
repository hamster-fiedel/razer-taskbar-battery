using RazerTaskbarBattery.Widget.Interop;
using RazerTaskbarBattery.Widget.Taskbar;
using Xunit;

namespace RazerTaskbarBattery.Tests;

public class SteadyAnchorTests
{
    private static readonly RECT Bar = new() { Left = 0, Top = 1380, Right = 2560, Bottom = 1440 };
    private readonly SteadyAnchor _anchor = new();

    private int? At(double minutes, int? tray, int? widgets = null, RECT? bar = null) =>
        _anchor.Update(new TaskbarAnchors(widgets, tray, default), bar ?? Bar, TimeSpan.FromMinutes(minutes));

    [Fact]
    public void Moves_at_once_when_the_tray_grows()
    {
        Assert.Equal(2198, At(0, 2198));
        Assert.Equal(2158, At(0.01, 2158));
    }

    [Fact]
    public void Opening_and_closing_programs_moves_it_only_once()
    {
        At(0, 2198);
        At(1, 2158);
        for (int minute = 2; minute < 60; minute++)
            Assert.Equal(2158, At(minute, minute % 8 == 0 ? 2158 : 2198));
    }

    [Fact]
    public void Closes_the_gap_after_the_hold_time()
    {
        At(0, 2158);
        Assert.Equal(2158, At(1, 2198));
        Assert.Equal(2158, At(10.9, 2198));
        Assert.Equal(2198, At(11, 2198));
    }

    [Fact]
    public void Closes_the_gap_only_as_far_as_the_space_was_unused()
    {
        At(0, 2118);
        At(1, 2198);
        At(5, 2158);
        Assert.Equal(2158, At(11, 2198));
    }

    [Fact]
    public void Follows_at_once_when_the_weather_button_or_the_taskbar_changes()
    {
        At(0, 2198, widgets: 2000);
        Assert.Equal(2198, At(1, 2198));
        Assert.Equal(1558, At(2, 1558, bar: Bar with { Right = 1920 }));
        Assert.Equal(2198, At(3, 2198));
    }

    [Fact]
    public void Stays_when_the_tray_is_briefly_not_found()
    {
        Assert.Null(_anchor.Update(null, Bar, TimeSpan.Zero));
        At(0, 2198);
        Assert.Equal(2198, At(1, null));
        Assert.Null(At(2, null, bar: Bar with { Right = 1920 }));
    }
}
