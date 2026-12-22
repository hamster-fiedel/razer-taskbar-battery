using RazerTaskbarBattery.Core.Devices;

namespace RazerTaskbarBattery.Core.Models;

/// <summary>
/// Immutable snapshot published by the polling service.
/// Battery and charging values are retained independently: a failed query never clears a
/// previous valid value, it only stops its timestamp from advancing.
/// </summary>
public sealed record BatteryState(
    int? BatteryPercent,
    byte? RawBattery,
    ChargingStatus Charging,
    ConnectionType Connection,
    ConnectionStatus Status,
    DateTimeOffset? LastBatteryUpdate,
    DateTimeOffset? LastChargingUpdate,
    DateTimeOffset? LastSuccessfulUpdate,
    string? LastError,
    int ConsecutiveFailedPolls = 0,
    RazerDeviceModel? Device = null,
    ushort? ProductId = null)
{
    public static BatteryState Initial { get; } = new(
        BatteryPercent: null,
        RawBattery: null,
        Charging: ChargingStatus.Unknown,
        Connection: ConnectionType.Unknown,
        Status: ConnectionStatus.Disconnected,
        LastBatteryUpdate: null,
        LastChargingUpdate: null,
        LastSuccessfulUpdate: null,
        LastError: null);

    public bool HasBatteryReading => BatteryPercent.HasValue;

    /// <summary>Equality that ignores timestamps and the failure counter, for "did anything visible change?".</summary>
    public bool IsSignificantlyDifferentFrom(BatteryState? other) =>
        other is null
        || BatteryPercent != other.BatteryPercent
        || Charging != other.Charging
        || Connection != other.Connection
        || !ReferenceEquals(Device, other.Device)
        || Status != other.Status
        || LastError != other.LastError;
}
