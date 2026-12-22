using RazerTaskbarBattery.Core;
using RazerTaskbarBattery.Core.Devices;
using RazerTaskbarBattery.Core.Models;
using RazerTaskbarBattery.Hardware;

namespace RazerTaskbarBattery.Service;

/// <summary>
/// Owns the open HID handles. Re-enumerates on every poll (cheap), closes handles whose
/// interface vanished or whose transport broke, and reopens them on demand. Also tracks
/// per-interface health so an interface that keeps failing while another one works is only
/// re-probed occasionally instead of on every poll.
/// </summary>
public sealed class ReconnectionManager(DeviceCatalog catalog, string? preferredDevice, QueryOptions queryOptions, TimeSpan inactiveRecheckInterval, LogSink? log = null) : IDisposable
{
    private sealed class Health
    {
        public int ConsecutiveFailures;
        public DateTimeOffset NextProbe = DateTimeOffset.MinValue;
        public bool LastSucceeded;
    }

    private readonly LogSink _log = log ?? Log.None;
    private readonly Dictionary<string, RazerDeviceConnection> _open = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Health> _health = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Enumerates present battery interfaces and drops state for ones that disappeared.</summary>
    public IReadOnlyList<RazerHidInterface> Refresh()
    {
        var present = HidDeviceEnumerator.FindBatteryInterfaces(catalog)
            .Where(p => string.IsNullOrWhiteSpace(preferredDevice)
                || p.Model!.Name.Contains(preferredDevice.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();
        var presentPaths = present.Select(p => p.DevicePath).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var path in _open.Keys.Where(p => !presentPaths.Contains(p)).ToList())
        {
            _log(LogLevel.Info, $"Interface removed, closing handle: {_open[path].Connection}");
            _open[path].Dispose();
            _open.Remove(path);
        }
        foreach (var path in _health.Keys.Where(p => !presentPaths.Contains(p)).ToList())
            _health.Remove(path);

        return present;
    }

    /// <summary>
    /// Order in which to try interfaces this poll. Preference: wired before wireless.
    /// An interface that failed twice in a row is skipped until its next probe time, but only
    /// while some other interface is healthy - otherwise everything is tried.
    /// </summary>
    public IReadOnlyList<RazerHidInterface> OrderForPoll(IReadOnlyList<RazerHidInterface> present, DateTimeOffset now)
    {
        var ordered = present.OrderBy(p => p.Connection == ConnectionType.Wired ? 0 : 1).ToList();
        bool anyHealthy = ordered.Any(p => HealthOf(p).LastSucceeded);
        if (!anyHealthy) return ordered;

        return ordered.Where(p =>
        {
            var h = HealthOf(p);
            return h.LastSucceeded || h.ConsecutiveFailures < 2 || now >= h.NextProbe;
        }).ToList();
    }

    public RazerDeviceConnection? GetOrOpen(RazerHidInterface hidInterface, out string? error)
    {
        error = null;
        if (_open.TryGetValue(hidInterface.DevicePath, out var existing))
        {
            if (!existing.IsBroken) return existing;
            existing.Dispose();
            _open.Remove(hidInterface.DevicePath);
        }

        try
        {
            var connection = RazerDeviceConnection.Open(hidInterface, queryOptions, _log);
            _open[hidInterface.DevicePath] = connection;
            _log(LogLevel.Info, $"Opened {hidInterface.Model!.Name}, {hidInterface.Connection} (PID 0x{hidInterface.ProductId:X4}{(hidInterface.Model.Verified ? "" : ", model not verified yet")}).");
            return connection;
        }
        catch (Exception ex)
        {
            error = $"open {hidInterface.Connection} failed: {ex.Message}";
            return null;
        }
    }

    public void Invalidate(RazerDeviceConnection connection)
    {
        if (_open.Remove(connection.Interface.DevicePath))
            _log(LogLevel.Info, $"Closing broken {connection.Connection} handle; will reopen.");
        connection.Dispose();
    }

    public void MarkSucceeded(RazerHidInterface p)
    {
        var h = HealthOf(p);
        h.ConsecutiveFailures = 0;
        h.LastSucceeded = true;
        h.NextProbe = DateTimeOffset.MinValue;
    }

    public void MarkFailed(RazerHidInterface p, DateTimeOffset now)
    {
        var h = HealthOf(p);
        h.ConsecutiveFailures++;
        h.LastSucceeded = false;
        h.NextProbe = now + inactiveRecheckInterval;
    }

    /// <summary>Clear "healthy" flags for interfaces that were not the responder this poll.</summary>
    public void MarkNotUsed(IEnumerable<RazerHidInterface> notUsed)
    {
        foreach (var p in notUsed) HealthOf(p).LastSucceeded = false;
    }

    private Health HealthOf(RazerHidInterface p)
    {
        if (!_health.TryGetValue(p.DevicePath, out var h))
            _health[p.DevicePath] = h = new Health();
        return h;
    }

    public void CloseAll()
    {
        foreach (var c in _open.Values) c.Dispose();
        _open.Clear();
    }

    public void Dispose() => CloseAll();
}
