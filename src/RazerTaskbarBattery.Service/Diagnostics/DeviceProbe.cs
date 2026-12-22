using RazerTaskbarBattery.Core;
using RazerTaskbarBattery.Core.Devices;
using RazerTaskbarBattery.Core.Models;
using RazerTaskbarBattery.Core.Protocol;
using RazerTaskbarBattery.Hardware;

namespace RazerTaskbarBattery.Service.Diagnostics;

/// <summary>What a device answered to one transaction ID. Charging is null if the battery query already failed.</summary>
public sealed record ProbeAnswer(byte TransactionId, int ReadDelayMs, QueryResult Battery, QueryResult? Charging, bool ChecksumValid)
{
    public bool Success => Battery.Success;
}

/// <summary>All answers of one command channel.</summary>
public sealed record ProbeResult(RazerHidInterface Channel, IReadOnlyList<ProbeAnswer> Answers)
{
    /// <summary>The answer to build a map entry from. A real level is preferred over 0, which can be an empty reply.</summary>
    public ProbeAnswer? Best => Answers.FirstOrDefault(a => a.Success && a.Battery.Value > 0) ?? Answers.FirstOrDefault(a => a.Success);

    /// <summary>No answer, and the replies belonged to commands of another program (usually Razer Synapse).</summary>
    public bool Busy => Best is null && Answers.Any(a => a.Battery.LastKind == ResponseKind.Unrelated);
}

/// <summary>
/// Finds out how to talk to a device: sends only the two read-only "get" commands, with the
/// transaction IDs that Razer devices are known to use.
/// </summary>
public static class DeviceProbe
{
    private const int NormalDelayMs = 60;
    private const int SlowDelayMs = 400; // needed by some battery-powered models, e.g. Atheris and Orochi V2
    internal const int BusyRetries = 2;
    private static readonly TimeSpan BusyWait = TimeSpan.FromSeconds(3);
    private static readonly byte[] KnownTransactionIds = [0x1F, 0x3F, 0x9F, 0xFF];

    /// <summary>Tests every command channel. Listed devices are asked with their map values first.</summary>
    public static IReadOnlyList<ProbeResult> TestAll(IEnumerable<RazerHidInterface> interfaces, LogSink log, CancellationToken ct = default) =>
        interfaces.Where(IsCommandChannel).Select(i => Test(i, log, ct)).ToList();

    internal static bool IsCommandChannel(RazerHidInterface i) =>
        i.IsBatteryInterface || (i.Product is null && i.FeatureReportLength == RazerProtocol.ReportLength);

    private static ProbeResult Test(RazerHidInterface channel, LogSink log, CancellationToken ct) =>
        RetryWhile(r => r.Busy, () => TestOnce(channel, log, ct), () => Pause(BusyWait, ct));

    /// <summary>Another program usually needs the device only for a moment, so wait and test again.</summary>
    internal static T RetryWhile<T>(Func<T, bool> busy, Func<T> ask, Action wait)
    {
        var result = ask();
        for (int retry = 0; retry < BusyRetries && busy(result); retry++)
        {
            wait();
            result = ask();
        }
        return result;
    }

    internal static void Pause(TimeSpan time, CancellationToken ct)
    {
        ct.WaitHandle.WaitOne(time);
        ct.ThrowIfCancellationRequested();
    }

    private static ProbeResult TestOnce(RazerHidInterface channel, LogSink log, CancellationToken ct)
    {
        var answers = new List<ProbeAnswer>();
        if (channel.Product is { } known)
        {
            answers.Add(Ask(channel, known.TransactionId, known.ReadDelayMs, log, ct));
            if (answers[0].Success) return new(channel, answers);
        }
        foreach (int delay in new[] { NormalDelayMs, SlowDelayMs })
        {
            foreach (byte tid in KnownTransactionIds)
            {
                ct.ThrowIfCancellationRequested();
                answers.Add(Ask(channel, tid, delay, log, ct));
            }
            if (answers.Any(a => a.Success)) break;
        }
        return new(channel, answers);
    }

    private static ProbeAnswer Ask(RazerHidInterface channel, byte tid, int delayMs, LogSink log, CancellationToken ct)
    {
        var answer = Ask(channel, tid, delayMs, checkCrc: true, log, ct);
        return answer.Battery.LastKind == ResponseKind.BadCrc ? Ask(channel, tid, delayMs, checkCrc: false, log, ct) : answer;
    }

    private static ProbeAnswer Ask(RazerHidInterface channel, byte tid, int delayMs, bool checkCrc, LogSink log, CancellationToken ct)
    {
        var product = new RazerProduct(channel.ProductId, ConnectionType.Unknown, tid, delayMs, null);
        var model = new RazerDeviceModel($"PID 0x{channel.ProductId:X4}", "Razer", "device", Verified: checkCrc, ReportsCharging: true, [product]);
        try
        {
            using var connection = RazerDeviceConnection.Open(
                channel with { Model = model, Product = product, RejectReason = null }, new QueryOptions { MaxAttempts = 2 }, log);
            var battery = connection.Query(RazerCommand.GetBatteryLevel);
            if (!battery.Success) return new(tid, delayMs, battery, null, checkCrc);

            // Only this question is repeated, so that the battery answer is not lost.
            var charging = RetryWhile(q => q.LastKind == ResponseKind.Unrelated,
                () => connection.Query(RazerCommand.GetChargingStatus), () => Pause(BusyWait, ct));
            return new(tid, delayMs, battery, charging, checkCrc);
        }
        catch (HidTransportException ex)
        {
            return new(tid, delayMs, new(RazerCommand.GetBatteryLevel, false, 0, ResponseKind.WrongLength, 0, true, ex.Message), null, checkCrc);
        }
    }
}
