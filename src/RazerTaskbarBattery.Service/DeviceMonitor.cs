using RazerTaskbarBattery.Core;
using RazerTaskbarBattery.Hardware;

namespace RazerTaskbarBattery.Service;

/// <summary>
/// Watches for Razer HID interfaces appearing/disappearing (cable plugged, receiver removed,
/// mouse switching mode) and asks for a poll after a short debounce, because Windows announces
/// several collections per device and the device needs a moment to initialise.
/// If notifications cannot be registered, the regular poll interval still catches changes.
/// </summary>
public sealed class DeviceMonitor : IDisposable
{
    private readonly DeviceChangeNotifier _notifier = new();
    private readonly Action _onDevicesChanged;
    private readonly TimeSpan _debounce;
    private readonly LogSink _log;
    private readonly Timer _timer;

    public DeviceMonitor(Action onDevicesChanged, TimeSpan debounce, LogSink? log = null)
    {
        _onDevicesChanged = onDevicesChanged;
        _debounce = debounce;
        _log = log ?? Log.None;
        _timer = new Timer(_ => _onDevicesChanged(), null, Timeout.Infinite, Timeout.Infinite);
        _notifier.Changed += OnChanged;
    }

    public bool Start()
    {
        bool ok = _notifier.Start();
        _log(ok ? LogLevel.Info : LogLevel.Warning,
            ok ? "Device-change notifications active." : "Device-change notifications unavailable; relying on polling.");
        return ok;
    }

    private void OnChanged(bool arrival, string path)
    {
        _log(LogLevel.Trace, $"Device {(arrival ? "arrived" : "removed")}: {path}");
        _timer.Change(_debounce, Timeout.InfiniteTimeSpan);
    }

    public void Dispose()
    {
        _notifier.Changed -= OnChanged;
        _notifier.Dispose();
        _timer.Dispose();
    }
}
