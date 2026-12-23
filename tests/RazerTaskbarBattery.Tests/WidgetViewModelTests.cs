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

    [Theory]
    [InlineData(100, ChargingStatus.NotCharging, false, false)]
    [InlineData(100, ChargingStatus.Charging, true, false)]
    [InlineData(16, ChargingStatus.NotCharging, false, false)]
    [InlineData(15, ChargingStatus.NotCharging, false, true)]
    [InlineData(15, ChargingStatus.Charging, true, false)]
    [InlineData(0, ChargingStatus.NotCharging, false, true)]
    public void Battery_shows_level_charging_and_low(int percent, ChargingStatus charging, bool isCharging, bool isLow)
    {
        var vm = Show(percent, charging);
        Assert.Equal(percent, vm.Percent);
        Assert.Equal(isCharging, vm.IsCharging);
        Assert.Equal(isLow, vm.IsLow);
    }

    [Fact]
    public void Unknown_level_is_neither_zero_nor_low()
    {
        var vm = new WidgetViewModel(new WidgetSettings(), TimeSpan.FromSeconds(10));
        vm.Update(BatteryState.Initial, force: true);
        Assert.Null(vm.Percent);
        Assert.False(vm.IsLow);
    }

    [Fact]
    public void Hidden_percentage_is_still_in_the_tooltip()
    {
        var vm = Show(85, ChargingStatus.NotCharging, settings: new WidgetSettings { ShowPercentage = false });
        Assert.False(vm.ShowPercentage);
        Assert.Contains("85%", vm.ToolTipText);
    }

    [Fact]
    public void Changed_settings_are_shown_without_a_new_reading()
    {
        var vm = Show(50, ChargingStatus.NotCharging);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.Apply(new WidgetSettings { Label = "Mouse", LowBatteryPercent = 60, ShowPercentage = false }, TimeSpan.FromSeconds(10));

        Assert.Equal(("Mouse", true, false, 50), (vm.DetailText, vm.IsLow, vm.ShowPercentage, vm.Percent));
        Assert.Contains(nameof(vm.ShowPercentage), changed);
    }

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