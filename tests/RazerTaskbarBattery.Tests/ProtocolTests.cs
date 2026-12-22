using RazerTaskbarBattery.Core.Protocol;
using Xunit;

namespace RazerTaskbarBattery.Tests;

public class ProtocolTests
{
    private const byte Tid = 0x1F;

    private static byte[] Response(RazerCommand command, byte status, byte value, byte tid = Tid)
    {
        var r = FeatureReportBuilder.Build(command, tid);
        r[RazerProtocol.IndexStatus] = status;
        r[RazerProtocol.IndexArg1] = value;
        r[RazerProtocol.IndexCrc] = RazerProtocol.ComputeCrc(r);
        return r;
    }

    [Theory]
    [InlineData(0x1F)]
    [InlineData(0xFF)]
    public void Request_has_expected_layout(byte tid)
    {
        var r = FeatureReportBuilder.Build(RazerCommand.GetBatteryLevel, tid);
        Assert.Equal(91, r.Length);
        Assert.Equal(new byte[] { 0, 0, tid, 0, 0, 0, 2, 0x07, 0x80 }, r[..9]);
        Assert.Equal(0x02 ^ 0x07 ^ 0x80, r[89]);
    }

    // Raw value and CRC captured from a real Naga V3 Pro.
    [Fact]
    public void Accepts_captured_battery_response()
    {
        var r = Response(RazerCommand.GetBatteryLevel, 0x02, 0x73);
        Assert.Equal(0xF6, r[89]);
        var v = ResponseValidator.Validate(r, RazerCommand.GetBatteryLevel, Tid);
        Assert.True(v.IsValid);
        Assert.Equal(45, RazerProtocol.RawBatteryToPercent(v.Value));
    }

    [Theory]
    [InlineData(0x00, ResponseKind.Pending)]
    [InlineData(0x01, ResponseKind.Busy)]
    [InlineData(0x03, ResponseKind.Failure)]
    [InlineData(0x04, ResponseKind.Timeout)]
    [InlineData(0x05, ResponseKind.NotSupported)]
    [InlineData(0x77, ResponseKind.UnknownStatus)]
    public void Non_success_status_is_never_a_value(byte status, ResponseKind expected) =>
        Assert.Equal(expected, ResponseValidator.Validate(Response(RazerCommand.GetChargingStatus, status, 0), RazerCommand.GetChargingStatus, Tid).Kind);

    [Fact]
    public void Rejects_reply_to_another_command_or_transaction()
    {
        Assert.Equal(ResponseKind.Unrelated, ResponseValidator.Validate(Response(RazerCommand.GetBatteryLevel, 2, 1), RazerCommand.GetChargingStatus, Tid).Kind);
        Assert.Equal(ResponseKind.Unrelated, ResponseValidator.Validate(Response(RazerCommand.GetBatteryLevel, 2, 1, 0x02), RazerCommand.GetBatteryLevel, Tid).Kind);
    }

    [Fact]
    public void Checks_crc_unless_disabled()
    {
        var r = Response(RazerCommand.GetBatteryLevel, 2, 100);
        r[89] ^= 1;
        Assert.Equal(ResponseKind.BadCrc, ResponseValidator.Validate(r, RazerCommand.GetBatteryLevel, Tid).Kind);
        Assert.True(ResponseValidator.Validate(r, RazerCommand.GetBatteryLevel, Tid, validateCrc: false).IsValid);
    }
}