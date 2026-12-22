using RazerTaskbarBattery.Core.Devices;
using RazerTaskbarBattery.Core.Models;
using RazerTaskbarBattery.Hardware;
using RazerTaskbarBattery.Service;
using Xunit;

namespace RazerTaskbarBattery.Tests;

public class DeviceSelectorTests
{
    private static readonly DeviceCatalog Catalog = DeviceCatalog.Load();

    private static readonly RazerHidInterface Dongle = Interface(0x00B3);
    private static readonly RazerHidInterface ViperCable = Interface(0x00A5);
    private static readonly RazerHidInterface Keyboard = Interface(0x025A);

    private static RazerHidInterface Interface(ushort pid)
    {
        Assert.True(Catalog.TryFind(pid, out var model, out var product));
        return new($"path-{pid:X4}", pid, model, product, 1, 2, 91, null);
    }

    private static BatteryState Showing(RazerHidInterface device, int failedPolls) =>
        BatteryState.Initial with { BatteryPercent = 50, Device = device.Model, ConsecutiveFailedPolls = failedPolls };

    [Fact]
    public void Everything_is_tried_until_a_device_has_answered() =>
        Assert.Equal([Dongle, ViperCable, Keyboard], DeviceSelector.Candidates([Dongle, ViperCable, Keyboard], BatteryState.Initial));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Stays_with_the_current_device_while_it_answers(int failedPolls) =>
        Assert.Equal([Dongle], DeviceSelector.Candidates([ViperCable, Dongle, Keyboard], Showing(Dongle, failedPolls)));

    // Regression: a mouse moved from the dongle to its cable stayed on "no signal".
    [Fact]
    public void Silent_dongle_hands_over_to_the_cable_but_not_to_a_keyboard() =>
        Assert.Equal([Dongle, ViperCable], DeviceSelector.Candidates([ViperCable, Dongle, Keyboard], Showing(Dongle, 2)));

    [Fact]
    public void Unplugged_device_is_replaced_by_anything_present() =>
        Assert.Equal([Keyboard], DeviceSelector.Candidates([Keyboard], Showing(Dongle, 0)));
}
