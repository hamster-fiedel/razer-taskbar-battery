namespace RazerTaskbarBattery.Core.Protocol;

/// <summary>
/// The Razer feature-report protocol, shared by all devices in the device map. What differs per
/// device (product IDs, transaction ID, timing) lives in devices.json, not here.
/// Verified on real hardware with a Naga V3 Pro and a Naga Pro, wired and wireless.
/// </summary>
public static class RazerProtocol
{
    public const ushort VendorId = 0x1532;

    /// <summary>90-byte Razer packet + 1 leading report-ID byte, as Windows HID requires.</summary>
    public const int ReportLength = 91;
    public const byte ReportId = 0x00;

    // Buffer indices (index 0 = report ID).
    public const int IndexReportId = 0;
    public const int IndexStatus = 1;
    public const int IndexTransactionId = 2;
    public const int IndexDataSize = 6;
    public const int IndexCommandClass = 7;
    public const int IndexCommandId = 8;
    public const int IndexArg0 = 9;
    public const int IndexArg1 = 10;
    public const int IndexCrc = 89;

    /// <summary>CRC = XOR of buffer[3..88] inclusive.</summary>
    public const int CrcStart = 3;
    public const int CrcEndExclusive = 89;

    public static byte ComputeCrc(ReadOnlySpan<byte> report)
    {
        if (report.Length < CrcEndExclusive)
            throw new ArgumentException($"Report must be at least {CrcEndExclusive} bytes.", nameof(report));

        byte crc = 0;
        for (int i = CrcStart; i < CrcEndExclusive; i++)
            crc ^= report[i];
        return crc;
    }

    /// <summary>raw 0..255 to 0..100 %. (0xFF = 100 % was verified on hardware.)</summary>
    public static int RawBatteryToPercent(byte raw) =>
        (int)Math.Round(raw * 100.0 / 255.0, MidpointRounding.AwayFromZero);
}

/// <summary>Status byte (buffer index 1). Values from OpenRazer razercommon.h.</summary>
public enum RazerStatus : byte
{
    /// <summary>0x00: our own request echoed back; the device has not answered yet.</summary>
    NewCommand = 0x00,
    Busy = 0x01,
    Success = 0x02,
    Failure = 0x03,
    Timeout = 0x04,
    NotSupported = 0x05,
}

/// <summary>A get-command: class, id and expected data size.</summary>
public sealed record RazerCommand(string Name, byte CommandClass, byte CommandId, byte DataSize)
{
    /// <summary>Battery level: class 0x07, id 0x80. Value at buffer[10], raw 0..255.</summary>
    public static readonly RazerCommand GetBatteryLevel = new("battery", 0x07, 0x80, 0x02);

    /// <summary>Charging status: class 0x07, id 0x84. buffer[10]: 0x00 = not charging, 0x01 = charging.</summary>
    public static readonly RazerCommand GetChargingStatus = new("charging", 0x07, 0x84, 0x02);
}
