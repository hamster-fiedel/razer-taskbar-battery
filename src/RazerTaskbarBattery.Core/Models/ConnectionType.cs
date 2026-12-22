namespace RazerTaskbarBattery.Core.Models;

public enum ConnectionType
{
    Unknown,
    Disconnected,
    /// <summary>Through the 2.4 GHz receiver.</summary>
    Wireless24GHz,
    /// <summary>Through the USB cable.</summary>
    Wired,
}

public enum ConnectionStatus
{
    /// <summary>No supported device interface is enumerated (no cable, no receiver).</summary>
    Disconnected,
    /// <summary>
    /// An interface exists, but the latest poll got no valid battery answer
    /// (e.g. the receiver times out because the mouse is asleep or switched off).
    /// Values shown are the last valid ones.
    /// </summary>
    Stale,
    /// <summary>The latest poll got a valid battery answer.</summary>
    Connected,
}
