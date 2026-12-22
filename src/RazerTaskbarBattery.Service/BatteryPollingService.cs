using RazerTaskbarBattery.Core;
using RazerTaskbarBattery.Core.Devices;
using RazerTaskbarBattery.Core.Models;
using RazerTaskbarBattery.Core.Protocol;
using RazerTaskbarBattery.Hardware;

namespace RazerTaskbarBattery.Service;

public sealed record PollingOptions
{
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Wait after a device-change notification before polling.</summary>
    public TimeSpan DeviceChangeDebounce { get; init; } = TimeSpan.FromMilliseconds(750);

    /// <summary>How often an interface that keeps failing is re-probed while another interface works.</summary>
    public TimeSpan InactiveInterfaceRecheck { get; init; } = TimeSpan.FromSeconds(30);

    public QueryOptions Query { get; init; } = new();

    /// <summary>The device map; null = built-in map.</summary>
    public DeviceCatalog? Catalog { get; init; }

    /// <summary>Part of a model name to show only that device; empty = first one that answers.</summary>
    public string? PreferredDevice { get; init; }

    public bool EnableDeviceNotifications { get; init; } = true;
}

/// <summary>
/// Polls battery (0x07/0x80) and charging (0x07/0x84) on one background loop.
/// Polls are serialised, so two polls can never use the same HID handle at once.
///
/// Device selection: one device is shown. Once it has answered, the service stays with that model
/// while it is plugged in, so a sleeping mouse is not silently replaced by, say, a keyboard.
/// See <see cref="DeviceSelector"/>.
///
/// Connection selection: the wired interface is preferred when it answers; otherwise wireless.
/// The first interface that answers either query is used for the poll and the rest are not touched.
///
/// Retention: battery and charging each keep their last valid value and their own timestamp.
/// A failed query never replaces a value with 0 / NotCharging.
/// </summary>
public sealed class BatteryPollingService : IAsyncDisposable, IDisposable
{
    private readonly PollingOptions _options;
    private readonly LogSink _log;
    private readonly ReconnectionManager _connections;
    private readonly SemaphoreSlim _pollGate = new(1, 1);
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly CancellationTokenSource _cts = new();
    private DeviceMonitor? _deviceMonitor;
    private Task? _loop;

    public BatteryStatePublisher Publisher { get; }
    public BatteryState Current => Publisher.Current;
    public PollingOptions Options => _options;

    public BatteryPollingService(PollingOptions? options = null, LogSink? log = null)
    {
        _options = options ?? new PollingOptions();
        _log = log ?? Log.None;
        _connections = new ReconnectionManager(_options.Catalog ?? DeviceCatalog.Load(), _options.PreferredDevice, _options.Query, _options.InactiveInterfaceRecheck, _log);
        Publisher = new BatteryStatePublisher(_log);
    }

    public void Start()
    {
        if (_loop is not null) return;
        if (_options.EnableDeviceNotifications)
        {
            _deviceMonitor = new DeviceMonitor(RequestRefresh, _options.DeviceChangeDebounce, _log);
            _deviceMonitor.Start();
        }
        _loop = Task.Factory.StartNew(() => RunAsync(_cts.Token), _cts.Token,
            TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
    }

    /// <summary>Poll as soon as possible instead of waiting for the interval.</summary>
    public void RequestRefresh()
    {
        try { if (_wake.CurrentCount == 0) _wake.Release(); }
        catch (SemaphoreFullException) { }
        catch (ObjectDisposedException) { }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await PollOnceAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { _log(LogLevel.Error, $"Poll crashed: {ex}"); }

            try { await _wake.WaitAsync(_options.PollInterval, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
        }
    }

    public async Task<BatteryState> PollOnceAsync(CancellationToken ct = default)
    {
        await _pollGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var state = Poll(Publisher.Current, DateTimeOffset.Now);
            Publisher.Publish(state);
            return state;
        }
        finally
        {
            _pollGate.Release();
        }
    }

    /// <summary>
    /// Runs other device work on a background thread while polling waits. The token is cancelled when the service stops.
    /// </summary>
    public async Task<T> RunExclusiveAsync<T>(Func<CancellationToken, T> work)
    {
        var ct = _cts.Token;
        await _pollGate.WaitAsync(ct).ConfigureAwait(false);
        try { return await Task.Run(() => work(ct), ct).ConfigureAwait(false); }
        finally { _pollGate.Release(); }
    }

    private BatteryState Poll(BatteryState prev, DateTimeOffset now)
    {
        IReadOnlyList<RazerHidInterface> present;
        try
        {
            present = _connections.Refresh();
        }
        catch (Exception ex)
        {
            return prev with
            {
                Status = prev.Status == ConnectionStatus.Disconnected ? ConnectionStatus.Disconnected : ConnectionStatus.Stale,
                LastError = $"Enumeration failed: {ex.Message}",
                ConsecutiveFailedPolls = prev.ConsecutiveFailedPolls + 1,
            };
        }

        if (present.Count == 0)
        {
            _connections.CloseAll();
            return prev with
            {
                Connection = ConnectionType.Disconnected,
                Status = ConnectionStatus.Disconnected,
                LastError = "No supported Razer device found.",
                ConsecutiveFailedPolls = prev.ConsecutiveFailedPolls + 1,
            };
        }

        present = DeviceSelector.Candidates(present, prev);

        var errors = new List<string>();
        RazerHidInterface? responder = null;
        QueryResult? battery = null, charging = null;
        var tried = new List<RazerHidInterface>();

        foreach (var candidate in _connections.OrderForPoll(present, now))
        {
            tried.Add(candidate);
            var connection = _connections.GetOrOpen(candidate, out var openError);
            if (connection is null)
            {
                errors.Add(openError!);
                _connections.MarkFailed(candidate, now);
                continue;
            }

            var b = connection.Query(RazerCommand.GetBatteryLevel);
            if (b.TransportFailed)
            {
                _connections.Invalidate(connection);
                _connections.MarkFailed(candidate, now);
                errors.Add($"{candidate.Connection}: {b.Error}");
                continue;
            }

            var c = candidate.Model!.ReportsCharging ? connection.Query(RazerCommand.GetChargingStatus) : null;
            if (c?.TransportFailed == true) _connections.Invalidate(connection);

            if (b.Success || c?.Success == true)
            {
                responder = candidate;
                battery = b;
                charging = c;
                _connections.MarkSucceeded(candidate);
                if (!b.Success) errors.Add($"{candidate.Connection}: {b.Error}");
                if (c?.Success == false) errors.Add($"{candidate.Connection}: {c.Error}");
                break;
            }

            _connections.MarkFailed(candidate, now);
            errors.Add($"{candidate.Connection}: {b.Error}");
        }

        _connections.MarkNotUsed(present.Where(p => !ReferenceEquals(p, responder) && !tried.Contains(p)));

        if (responder is null)
        {
            // Interfaces exist but nothing answered: typically the receiver is present and the mouse is
            // asleep/off (status 0x04). That is NOT proof of disconnection: keep values, mark stale.
            var connection = present.Any(p => p.Connection == prev.Connection) ? prev.Connection : present[0].Connection;
            return prev with
            {
                Connection = connection,
                Device = prev.Device ?? present[0].Model,
                Status = ConnectionStatus.Stale,
                LastError = string.Join("; ", errors),
                ConsecutiveFailedPolls = prev.ConsecutiveFailedPolls + 1,
            };
        }

        // Never mix one device's reading with another's.
        if (!ReferenceEquals(prev.Device, responder.Model)) prev = BatteryState.Initial;

        var next = prev with
        {
            Device = responder.Model,
            ProductId = responder.ProductId,
            Connection = responder.Connection,
            Status = battery!.Success ? ConnectionStatus.Connected : ConnectionStatus.Stale,
            LastSuccessfulUpdate = now,
            LastError = errors.Count == 0 ? null : string.Join("; ", errors),
            ConsecutiveFailedPolls = battery.Success ? 0 : prev.ConsecutiveFailedPolls + 1,
        };

        if (battery.Success)
        {
            next = next with
            {
                RawBattery = battery.Value,
                BatteryPercent = RazerProtocol.RawBatteryToPercent(battery.Value),
                LastBatteryUpdate = now,
            };
        }

        if (charging?.Success == true)
        {
            var status = charging.Value switch
            {
                0x00 => ChargingStatus.NotCharging,
                0x01 => ChargingStatus.Charging,
                _ => ChargingStatus.Unknown, // unverified value: do not guess
            };
            if (status == ChargingStatus.Unknown)
                next = next with { LastError = AppendError(next.LastError, $"unrecognised charging value 0x{charging.Value:X2}") };
            next = next with { Charging = status, LastChargingUpdate = now };
        }

        return next;
    }

    private static string AppendError(string? existing, string add) =>
        string.IsNullOrEmpty(existing) ? add : existing + "; " + add;

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        if (_loop is not null)
        {
            try { await _loop.ConfigureAwait(false); } catch { /* shutting down */ }
        }
        _deviceMonitor?.Dispose();
        await _pollGate.WaitAsync().ConfigureAwait(false);
        _connections.Dispose();
        _cts.Dispose();
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();
}
