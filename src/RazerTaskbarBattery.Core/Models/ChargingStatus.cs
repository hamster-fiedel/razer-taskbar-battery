namespace RazerTaskbarBattery.Core.Models;

public enum ChargingStatus
{
    /// <summary>No valid charging response received yet.</summary>
    Unknown,
    /// <summary>0x07/0x84 returned 0x01 (verified with USB attached).</summary>
    Charging,
    /// <summary>0x07/0x84 returned 0x00 (verified with USB unplugged).</summary>
    NotCharging,
    /// <summary>
    /// Reserved. Not produced: no protocol signal for "full" has been verified, and
    /// 100 % plus Charging is NOT treated as full.
    /// </summary>
    FullyCharged,
}
