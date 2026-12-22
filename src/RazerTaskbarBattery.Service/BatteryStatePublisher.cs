using RazerTaskbarBattery.Core;
using RazerTaskbarBattery.Core.Models;

namespace RazerTaskbarBattery.Service;

public sealed class BatteryStateChangedEventArgs(BatteryState previous, BatteryState current) : EventArgs
{
    public BatteryState Previous { get; } = previous;
    public BatteryState Current { get; } = current;

    /// <summary>True when something a user would see changed (not just timestamps).</summary>
    public bool IsSignificant { get; } = current.IsSignificantlyDifferentFrom(previous);
}

/// <summary>Holds the latest immutable <see cref="BatteryState"/> and notifies subscribers after each poll.</summary>
public sealed class BatteryStatePublisher(LogSink? log = null)
{
    private readonly LogSink _log = log ?? Log.None;
    private BatteryState _current = BatteryState.Initial;

    public BatteryState Current => Volatile.Read(ref _current);

    /// <summary>Raised on the polling thread after every poll. UI subscribers must marshal to their own thread.</summary>
    public event EventHandler<BatteryStateChangedEventArgs>? StateChanged;

    internal void Publish(BatteryState state)
    {
        var previous = Interlocked.Exchange(ref _current, state);
        var handlers = StateChanged;
        if (handlers is null) return;

        var args = new BatteryStateChangedEventArgs(previous, state);
        foreach (EventHandler<BatteryStateChangedEventArgs> handler in handlers.GetInvocationList())
        {
            try { handler(this, args); }
            catch (Exception ex) { _log(LogLevel.Error, $"StateChanged subscriber threw: {ex}"); }
        }
    }
}
