using RazerTaskbarBattery.Core.Devices;
using RazerTaskbarBattery.Core.Models;
using RazerTaskbarBattery.Widget;
using Xunit;

namespace RazerTaskbarBattery.Tests;

public class WidgetViewModelTests
{
    private static WidgetViewModel Show(int percent, ChargingStatus charging, ushort pid = 0x00E7, WidgetSettings? settings = null)
    {
        DeviceCatalog.Load().TryFind(pid, out var model, out var product);
        var now = DateTimeOffset.Now;
        var vm = new WidgetViewModel(settings ?? new WidgetSettings(), TimeSpan.FromSeconds(10));
        vm.Update(new BatteryState(percent, 0, charging, product.Connection, ConnectionStatus.Connected, now, now, now, null, 0, model, pid));
        return vm;
    }

    // Regression: a full battery used to be drawn as an empty one with a charging bolt.
    [Theory]
    [InlineData(100, ChargingStatus.NotCharging, 0xE83F)]
    [InlineData(100, ChargingStatus.Charging, 0xEA93)]
    [InlineData(90, ChargingStatus.NotCharging, 0xE859)]
    [InlineData(90, ChargingStatus.Charging, 0xE83E)]
    [InlineData(0, ChargingStatus.NotCharging, 0xE850)]
    [InlineData(0, ChargingStatus.Charging, 0xE85A)]
    public void Uses_the_right_battery_symbol(int percent, ChargingStatus charging, int glyph) =>
        Assert.Equal(glyph, Show(percent, charging).Glyph[0]);

    [Fact]
    public void Label_comes_from_the_device_map_or_settings()
    {
        Assert.Equal("Naga", Show(50, ChargingStatus.NotCharging).DetailText);
        Assert.Equal("DeathAdder", Show(50, ChargingStatus.NotCharging, 0x00B7).DetailText);
        Assert.Equal("Mouse", Show(50, ChargingStatus.NotCharging, settings: new WidgetSettings { Label = "Mouse" }).DetailText);
        Assert.Contains("Razer DeathAdder V3 Pro", Show(50, ChargingStatus.NotCharging, 0x00B7).ToolTipText);
    }

    [Fact]
    public void Charging_and_connection_are_only_in_the_tooltip()
    {
        var vm = Show(50, ChargingStatus.Charging);
        Assert.Equal("Naga", vm.DetailText);
        Assert.Contains("Charging: yes", vm.ToolTipText);
        Assert.Contains("USB cable", vm.ToolTipText);
    }

    [Theory]
    [InlineData(ConnectionStatus.Stale, "no signal")]
    [InlineData(ConnectionStatus.Disconnected, "offline")]
    public void Problems_are_still_named_on_the_taskbar(ConnectionStatus status, string text)
    {
        var vm = new WidgetViewModel(new WidgetSettings(), TimeSpan.FromSeconds(10));
        vm.Update(BatteryState.Initial with { BatteryPercent = 50, Status = status, ConsecutiveFailedPolls = 2 });
        Assert.EndsWith(text, vm.DetailText);
    }
}