using System.Text;
using System.Text.RegularExpressions;
using RazerTaskbarBattery.Core;
using RazerTaskbarBattery.Core.Devices;
using RazerTaskbarBattery.Core.Models;
using RazerTaskbarBattery.Core.Protocol;
using RazerTaskbarBattery.Hardware;

namespace RazerTaskbarBattery.Service.Diagnostics;

/// <summary>Everything found in one step of the report (first the receiver, then the cable).</summary>
/// <param name="CableFound">False if no new USB device appeared in the cable step.</param>
public sealed record ReportStep(
    string Title, ConnectionType Connection, IReadOnlyList<RazerHidInterface> Interfaces, IReadOnlyList<ProbeResult> Results,
    bool CableFound = true)
{
    /// <summary>What the user can do if no device answered; null if one did.</summary>
    public string? Problem =>
        !CableFound ? "Windows found no cable connection. Check the plug, or try another cable or USB port. Some cables can only charge."
        : Results.Any(r => r.Best is not null) ? null
        : Results.Any(r => r.Busy) ? "Another program is using the device, probably Razer Synapse. Close it for the test, or try again in a moment."
        : Results.Count == 0 ? "No Razer device that can be tested was found. Is it plugged in?"
        : "The device did not answer. Move it to wake it up, then try again.";

    /// <summary>One line per tested device, for the user.</summary>
    public string Summary => Results.Count == 0
        ? "No Razer device that can be tested was found."
        : string.Join("\n", Results.Select(r => $"{r.Channel.Model?.Name ?? $"Unlisted device 0x{r.Channel.ProductId:X4}"}: "
            + (r.Best is { } b ? $"battery {RazerProtocol.RawBatteryToPercent(b.Battery.Value)}%" : "no answer")));
}

/// <summary>
/// Tests the connected Razer devices and builds the text for a GitHub issue. The text must stay free of
/// personal data: no device paths, no user name, no raw packets (an answer meant for Synapse could contain
/// the device's serial number).
/// </summary>
public static partial class DeviceReport
{
    [GeneratedRegex("&mi_([0-9a-f]{2})", RegexOptions.IgnoreCase)]
    private static partial Regex InterfaceNumber();

    private static readonly TimeSpan CableTimeout = TimeSpan.FromSeconds(10);

    public static ReportStep TestReceiver(DeviceCatalog catalog, LogSink log, CancellationToken ct = default)
    {
        var interfaces = HidDeviceEnumerator.EnumerateInterfaces(catalog, includeRejected: true);
        return new("Receiver", ConnectionType.Wireless24GHz, interfaces, DeviceProbe.TestAll(interfaces, log, ct));
    }

    /// <summary>Waits for the cable connection to appear and tests only that; the receiver is silent meanwhile.</summary>
    public static ReportStep TestCable(ReportStep receiver, DeviceCatalog catalog, LogSink log, CancellationToken ct = default)
    {
        IReadOnlyList<RazerHidInterface> Find() =>
            NewSince(receiver, HidDeviceEnumerator.EnumerateInterfaces(catalog, includeRejected: true));

        var found = Find();
        for (var waited = System.Diagnostics.Stopwatch.StartNew(); !found.Any(DeviceProbe.IsCommandChannel) && waited.Elapsed < CableTimeout; found = Find())
            DeviceProbe.Pause(TimeSpan.FromMilliseconds(500), ct);

        if (found.Count > 0)
        {
            DeviceProbe.Pause(TimeSpan.FromSeconds(1.5), ct); // let Windows and the device finish starting up
            found = Find();
        }
        return new("Cable", ConnectionType.Wired, found, DeviceProbe.TestAll(found, log, ct), CableFound: found.Count > 0);
    }

    /// <summary>Interfaces with a product ID that was not there in the receiver step.</summary>
    internal static IReadOnlyList<RazerHidInterface> NewSince(ReportStep receiver, IEnumerable<RazerHidInterface> now)
    {
        var known = receiver.Interfaces.Select(i => i.ProductId).ToHashSet();
        return now.Where(i => !known.Contains(i.ProductId)).ToList();
    }

    public static string Format(IReadOnlyList<ReportStep> steps)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Razer Taskbar Battery {typeof(DeviceReport).Assembly.GetName().Version?.ToString(3)}, Windows {Environment.OSVersion.Version}");

        foreach (var step in steps)
        {
            sb.AppendLine().AppendLine($"== {step.Title} ==");
            if (!step.CableFound) sb.AppendLine("Windows found no cable connection (no new Razer USB device).");
            else if (step.Interfaces.Count == 0) sb.AppendLine("No Razer USB device found.");
            foreach (var group in step.Interfaces.GroupBy(i => i.ProductId))
            {
                sb.AppendLine(Name(group.First()));
                // Plain mouse/keyboard interfaces (usage read, but no feature report) are only counted.
                foreach (var i in group.Where(i => !IsPlainInput(i)))
                    sb.AppendLine($"  interface {Number(i)}, usage {i.UsagePage:X2}/{i.Usage:X2}, feature report {i.FeatureReportLength}"
                        + (i.RejectReason is null ? "" : $" ({i.RejectReason})"));
                if (group.Count(IsPlainInput) is > 0 and var count) sb.AppendLine($"  {count} more without a feature report");
            }
            foreach (var result in step.Results) sb.AppendLine().Append(Describe(result));
        }

        var entry = SuggestedProducts(steps);
        sb.AppendLine();
        if (entry.Count == 0)
        {
            sb.AppendLine("No unlisted device answered, so there is no suggested map entry.");
        }
        else
        {
            sb.AppendLine("== Suggested map entry (split it if these IDs belong to different devices) ==");
            sb.AppendLine(MapEntry(entry));
        }
        return sb.ToString();
    }

    /// <summary>Unlisted devices that answered. An ID already present without the cable is taken as the receiver.</summary>
    private static List<(ProbeResult Result, ConnectionType Connection)> SuggestedProducts(IReadOnlyList<ReportStep> steps) =>
        steps.SelectMany(s => s.Results)
            .Where(r => r.Channel.Product is null && r.Best is not null)
            .DistinctBy(r => r.Channel.ProductId)
            .Select(r => (r, steps.First(s => s.Interfaces.Any(i => i.ProductId == r.Channel.ProductId)).Connection))
            .ToList();

    public static string Describe(ProbeResult result)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Test of 0x{result.Channel.ProductId:X4}, interface {Number(result.Channel)}:");
        foreach (var a in result.Answers)
        {
            sb.Append($"  transaction ID 0x{a.TransactionId:X2}, delay {a.ReadDelayMs} ms: ");
            sb.AppendLine(a.Success
                ? $"battery {RazerProtocol.RawBatteryToPercent(a.Battery.Value)}% (raw {a.Battery.Value}), "
                    + $"charging {(a.Charging!.Success ? $"0x{a.Charging.Value:X2}" : $"failed ({a.Charging.Error})")}, "
                    + $"checksum {(a.ChecksumValid ? "ok" : "wrong")}"
                : a.Battery.Error);
        }
        return sb.ToString();
    }

    /// <summary>A complete devices.json with one device.</summary>
    public static string MapEntry(IReadOnlyList<(ProbeResult Result, ConnectionType Connection)> products)
    {
        // False only if the device itself said so. A wrong "true" shows as "unknown", a wrong "false" hides charging for good.
        var answers = products.Select(p => p.Result.Best!.Charging).ToList();
        bool charging = answers.Any(c => c?.Success == true) || !answers.Any(c => c?.LastKind == ResponseKind.NotSupported);
        var lines = products.Select(p =>
            $$"""        { "pid": "0x{{p.Result.Channel.ProductId:X4}}", "connection": "{{p.Connection}}", "transactionId": "0x{{p.Result.Best!.TransactionId:X2}}", "readDelayMs": {{p.Result.Best.ReadDelayMs}} }""");
        return $$"""
            {
              "devices": [
                {
                  "name": "YOUR MODEL", "label": "SHORT NAME", "kind": "mouse", "verified": false, "reportsCharging": {{(charging ? "true" : "false")}},
                  "products": [
            {{string.Join(",\n", lines)}}
                  ]
                }
              ]
            }
            """;
    }

    private static bool IsPlainInput(RazerHidInterface i) => i.UsagePage != 0 && i.FeatureReportLength == 0;

    private static string Name(RazerHidInterface i) =>
        $"0x{i.ProductId:X4} {(i.Model is { } m ? $"{m.Name} ({i.Connection}, listed{(m.Verified ? ", tested" : ", untested")})" : "not listed")}";

    private static string Number(RazerHidInterface i) =>
        InterfaceNumber().Match(i.DevicePath) is { Success: true } m ? m.Groups[1].Value : "-";
}
