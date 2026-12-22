using RazerTaskbarBattery.Core;
using RazerTaskbarBattery.Core.Devices;
using RazerTaskbarBattery.Core.Models;
using RazerTaskbarBattery.Core.Protocol;

namespace RazerTaskbarBattery.Hardware;

public sealed record QueryOptions
{
    /// <summary>Send+read cycles per command.</summary>
    public int MaxAttempts { get; init; } = 4;

    /// <summary>Wait before attempt n (index 0 = first retry).</summary>
    public IReadOnlyList<TimeSpan> RetryDelays { get; init; } =
        [TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(150)];

    /// <summary>On Pending/Busy/Unrelated, re-read once (without re-sending) after this delay.</summary>
    public TimeSpan ReReadDelay { get; init; } = TimeSpan.FromMilliseconds(15);

    /// <summary>Reject responses whose CRC byte (index 89) does not match.</summary>
    public bool ValidateCrc { get; init; } = true;
}

public sealed record QueryResult(
    RazerCommand Command,
    bool Success,
    byte Value,
    ResponseKind LastKind,
    int Attempts,
    bool TransportFailed,
    string? Error);

/// <summary>
/// An open command channel of one Razer device that can run battery/charging queries.
/// All queries on one connection are serialised with a lock, so two polls never
/// interleave send/get pairs on the same handle.
/// </summary>
public sealed class RazerDeviceConnection : IDisposable
{
    private readonly HidFeatureReportTransport _transport;
    private readonly RazerProduct _product;
    private readonly bool _validateCrc;
    private readonly QueryOptions _options;
    private readonly LogSink _log;
    private readonly Lock _gate = new();

    public RazerHidInterface Interface { get; }
    public ConnectionType Connection => Interface.Connection;
    public bool IsBroken { get; private set; }

    private RazerDeviceConnection(RazerHidInterface hidInterface, HidFeatureReportTransport transport, QueryOptions options, LogSink log)
    {
        Interface = hidInterface;
        _transport = transport;
        _product = hidInterface.Product!;
        // Only known to be filled in by verified models, so it must not lock out the untested ones.
        _validateCrc = options.ValidateCrc && hidInterface.Model!.Verified;
        _options = options;
        _log = log;
    }

    public static RazerDeviceConnection Open(RazerHidInterface hidInterface, QueryOptions? options = null, LogSink? log = null)
    {
        if (!hidInterface.IsBatteryInterface)
            throw new ArgumentException($"Not a battery interface: {hidInterface.RejectReason}", nameof(hidInterface));
        var transport = HidFeatureReportTransport.Open(hidInterface.DevicePath);
        return new RazerDeviceConnection(hidInterface, transport, options ?? new QueryOptions(), log ?? Log.None);
    }

    public QueryResult Query(RazerCommand command)
    {
        lock (_gate)
        {
            if (IsBroken) return new(command, false, 0, ResponseKind.WrongLength, 0, true, "connection already broken");

            var request = FeatureReportBuilder.Build(command, _product.TransactionId);
            ValidationResult last = default;
            int attempt = 0;

            try
            {
                while (attempt < _options.MaxAttempts)
                {
                    if (attempt > 0)
                    {
                        var delays = _options.RetryDelays;
                        var delay = delays.Count == 0 ? TimeSpan.Zero : delays[Math.Min(attempt - 1, delays.Count - 1)];
                        if (delay > TimeSpan.Zero) Thread.Sleep(delay);
                    }
                    attempt++;

                    _log(LogLevel.Trace, $"[{Connection}] TX {command.Name} #{attempt}: {Hex(request, 16)}");
                    _transport.SendFeatureReport(request);
                    if (_product.ReadDelayMs > 0) Thread.Sleep(_product.ReadDelayMs);

                    last = ReadAndValidate(command, attempt);
                    if (last.IsValid) return new(command, true, last.Value, last.Kind, attempt, false, null);

                    // Reply may simply not be there yet, or belong to someone else: look again once before re-sending.
                    if (last.Kind is ResponseKind.Pending or ResponseKind.Busy or ResponseKind.Unrelated)
                    {
                        Thread.Sleep(_options.ReReadDelay);
                        last = ReadAndValidate(command, attempt);
                        if (last.IsValid) return new(command, true, last.Value, last.Kind, attempt, false, null);
                    }

                    _log(LogLevel.Trace, $"[{Connection}] {command.Name} attempt {attempt}: {last.Detail}");
                    if (!last.IsRetryable) break; // 0x03 failure / 0x05 unsupported: retrying will not help
                }
            }
            catch (HidTransportException ex)
            {
                IsBroken = true;
                _log(LogLevel.Warning, $"[{Connection}] transport failure during {command.Name}: {ex.Message}");
                return new(command, false, 0, last.Kind, attempt, true, ex.Message);
            }
            catch (ObjectDisposedException)
            {
                IsBroken = true;
                return new(command, false, 0, last.Kind, attempt, true, "connection closed");
            }

            return new(command, false, 0, last.Kind, attempt, false, $"{command.Name}: {last.Detail} after {attempt} attempt(s)");
        }
    }

    private ValidationResult ReadAndValidate(RazerCommand command, int attempt)
    {
        var response = _transport.GetFeatureReport(RazerProtocol.ReportId, RazerProtocol.ReportLength);
        var result = ResponseValidator.Validate(response, command, _product.TransactionId, _validateCrc);
        _log(LogLevel.Trace, $"[{Connection}] RX {command.Name} #{attempt}: {Hex(response, 16)} ... crc {response[RazerProtocol.IndexCrc]:X2} -> {result.Kind}");
        return result;
    }

    private static string Hex(byte[] data, int count) => Convert.ToHexString(data, 0, Math.Min(count, data.Length)).Chunk(2)
        .Aggregate(new System.Text.StringBuilder(), (sb, c) => sb.Append(c).Append(' '), sb => sb.ToString().TrimEnd());

    public void Dispose()
    {
        lock (_gate)
        {
            IsBroken = true;
            _transport.Dispose();
        }
    }
}
