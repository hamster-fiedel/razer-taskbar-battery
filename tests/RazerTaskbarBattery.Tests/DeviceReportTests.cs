using RazerTaskbarBattery.Core.Devices;
using RazerTaskbarBattery.Core.Models;
using RazerTaskbarBattery.Core.Protocol;
using RazerTaskbarBattery.Hardware;
using RazerTaskbarBattery.Service.Diagnostics;
using Xunit;

namespace RazerTaskbarBattery.Tests;

public class DeviceReportTests
{
    private static RazerHidInterface Unlisted(ushort pid) =>
        new($@"\\?\hid#vid_1532&pid_{pid:x4}&mi_03#7&SECRET&0&0000#", pid, null, null, 1, 2, 91, "not in the device map");

    private static QueryResult Answer(RazerCommand command, byte? value) =>
        new(command, value is not null, value ?? 0, value is null ? ResponseKind.Timeout : ResponseKind.Valid, 1, false, value is null ? "timeout" : null);

    private static ProbeAnswer Battery(byte tid, byte? raw, byte? charging = 0) =>
        new(tid, 60, Answer(RazerCommand.GetBatteryLevel, raw), raw is null ? null : Answer(RazerCommand.GetChargingStatus, charging), true);

    private static ReportStep Step(ConnectionType connection, params ProbeResult[] results) =>
        new(connection.ToString(), connection, results.Select(r => r.Channel).ToList(), results);

    [Fact]
    public void Suggested_entry_is_a_valid_map_with_receiver_and_cable()
    {
        var receiver = new ProbeResult(Unlisted(0x0F01), [Battery(0x1F, null), Battery(0x3F, 128)]);
        var silentReceiver = new ProbeResult(Unlisted(0x0F01), [Battery(0x1F, null)]);
        var cable = new ProbeResult(Unlisted(0x0F02), [Battery(0x1F, 128, charging: 1)]);

        var text = DeviceReport.Format([Step(ConnectionType.Wireless24GHz, receiver), Step(ConnectionType.Wired, silentReceiver, cable)]);
        var model = Assert.Single(DeviceCatalog.Parse(text[text.IndexOf('{')..]));

        Assert.True(model.ReportsCharging);
        Assert.Equal(
            [(0x0F01, ConnectionType.Wireless24GHz, 0x3F), (0x0F02, ConnectionType.Wired, 0x1F)],
            model.Products.Select(p => ((int)p.ProductId, p.Connection, (int)p.TransactionId)));
    }

    [Fact]
    public void Report_contains_no_device_path()
    {
        var text = DeviceReport.Format([Step(ConnectionType.Wireless24GHz, new ProbeResult(Unlisted(0x0F01), [Battery(0x1F, 128)]))]);
        Assert.Contains("interface 03", text);
        Assert.DoesNotContain("SECRET", text);
        Assert.DoesNotContain("hid#", text);
    }

    [Fact]
    public void Nothing_is_suggested_without_an_answer()
    {
        var text = DeviceReport.Format([Step(ConnectionType.Wireless24GHz, new ProbeResult(Unlisted(0x0F01), [Battery(0x1F, null)]))]);
        Assert.DoesNotContain("{", text);
        Assert.Contains("timeout", text);
    }

    [Fact]
    public void Real_level_is_preferred_over_zero() =>
        Assert.Equal(0x3F, new ProbeResult(Unlisted(1), [Battery(0x1F, 0), Battery(0x3F, 200)]).Best!.TransactionId);

    private static ProbeAnswer Unrelated() =>
        new(0x1F, 60, new(RazerCommand.GetBatteryLevel, false, 0, ResponseKind.Unrelated, 2, false, "unrelated response"), null, true);

    // Regression: when Windows did not recognise the cable, the receiver was tested a second time instead.
    [Fact]
    public void Only_a_new_device_counts_as_the_cable()
    {
        var receiver = Step(ConnectionType.Wireless24GHz, new ProbeResult(Unlisted(0x0090), [Battery(0x1F, 124)]));
        Assert.Empty(DeviceReport.NewSince(receiver, [Unlisted(0x0090)]));
        Assert.Equal(0x008F, Assert.Single(DeviceReport.NewSince(receiver, [Unlisted(0x0090), Unlisted(0x008F)])).ProductId);
    }

    [Fact]
    public void Missing_cable_is_explained()
    {
        var step = new ReportStep("Cable", ConnectionType.Wired, [], [], CableFound: false);
        Assert.Contains("another cable", step.Problem);
        Assert.Contains("no cable connection", DeviceReport.Format([step]));
    }

    [Fact]
    public void Problem_names_the_cause()
    {
        Assert.Null(Step(ConnectionType.Wired, new ProbeResult(Unlisted(1), [Battery(0x1F, 128)])).Problem);
        Assert.Contains("Synapse", Step(ConnectionType.Wired, new ProbeResult(Unlisted(1), [Unrelated()])).Problem);
        Assert.Contains("wake it up", Step(ConnectionType.Wired, new ProbeResult(Unlisted(1), [Battery(0x1F, null)])).Problem);
        Assert.Contains("plugged in", Step(ConnectionType.Wired).Problem);
    }

    [Fact]
    public void Busy_device_is_tested_again_but_a_silent_one_is_not()
    {
        ProbeResult busy = new(Unlisted(1), [Unrelated()]), silent = new(Unlisted(1), [Battery(0x1F, null)]), good = new(Unlisted(1), [Battery(0x1F, 128)]);

        (ProbeResult Result, int Waits) Run(params ProbeResult[] rounds)
        {
            int next = 0, waits = 0;
            return (DeviceProbe.RetryWhile(r => r.Busy, () => rounds[next++], () => waits++), waits);
        }

        Assert.Equal((good, 1), Run(busy, good));
        Assert.Equal((silent, 0), Run(silent));
        Assert.Equal((busy, DeviceProbe.BusyRetries), Run(busy, busy, busy));
    }

    // Regression: a charging question interrupted by Synapse was suggested as "does not report charging".
    [Theory]
    [InlineData(ResponseKind.Valid, true)]
    [InlineData(ResponseKind.NotSupported, false)]
    [InlineData(ResponseKind.Unrelated, true)]
    [InlineData(ResponseKind.Timeout, true)]
    public void Charging_is_only_switched_off_if_the_device_says_so(ResponseKind kind, bool expected)
    {
        var charging = new QueryResult(RazerCommand.GetChargingStatus, kind == ResponseKind.Valid, 0, kind, 1, false, kind.ToString());
        var result = new ProbeResult(Unlisted(1), [new(0x1F, 60, Answer(RazerCommand.GetBatteryLevel, 128), charging, true)]);
        Assert.Equal(expected, Assert.Single(DeviceCatalog.Parse(DeviceReport.MapEntry([(result, ConnectionType.Wired)]))).ReportsCharging);
    }

    [Fact]
    public void Interrupted_charging_question_is_asked_again()
    {
        QueryResult[] replies = [Unrelated().Battery, Answer(RazerCommand.GetChargingStatus, 1)];
        int next = 0, waits = 0;
        var result = DeviceProbe.RetryWhile(q => q.LastKind == ResponseKind.Unrelated, () => replies[next++], () => waits++);
        Assert.Equal((true, (byte)1, 1), (result.Success, result.Value, waits));
    }
}