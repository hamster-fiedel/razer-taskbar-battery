using RazerTaskbarBattery.Core.Models;
using RazerTaskbarBattery.Hardware;

namespace RazerTaskbarBattery.Service;

/// <summary>Decides which of the connected devices may be asked in the next poll. No hardware access.</summary>
public static class DeviceSelector
{
    /// <summary>After this many failed polls in a row, other devices of the same kind are tried too.</summary>
    public const int FailuresBeforeSwitching = 2;

    /// <summary>
    /// Stays with the model that has answered while it is plugged in. If it stops answering, other devices of
    /// the same kind are added: a receiver and a cable can be listed as different models (HyperPolling dongle).
    /// A sleeping mouse is still not replaced by a keyboard.
    /// </summary>
    public static IReadOnlyList<RazerHidInterface> Candidates(IReadOnlyList<RazerHidInterface> present, BatteryState previous)
    {
        if (!previous.HasBatteryReading || previous.Device is not { } current) return present;

        var sameModel = present.Where(p => ReferenceEquals(p.Model, current)).ToList();
        if (sameModel.Count == 0) return present;
        if (previous.ConsecutiveFailedPolls < FailuresBeforeSwitching) return sameModel;

        return [.. sameModel, .. present.Where(p => !ReferenceEquals(p.Model, current)
            && string.Equals(p.Model?.Kind, current.Kind, StringComparison.OrdinalIgnoreCase))];
    }
}
