using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using RazerTaskbarBattery.Core.Devices;
using RazerTaskbarBattery.Core.Models;
using RazerTaskbarBattery.Core.Protocol;
using RazerTaskbarBattery.Hardware.Native;
using static RazerTaskbarBattery.Hardware.Native.NativeMethods;

namespace RazerTaskbarBattery.Hardware;

/// <summary>One HID collection of a Razer device. Model/Product are null if the device map does not know it.</summary>
public sealed record RazerHidInterface(
    string DevicePath,
    ushort ProductId,
    RazerDeviceModel? Model,
    RazerProduct? Product,
    ushort UsagePage,
    ushort Usage,
    int FeatureReportLength,
    string? RejectReason)
{
    public ConnectionType Connection => Product?.Connection ?? ConnectionType.Unknown;
    public bool IsBatteryInterface => RejectReason is null && Model is not null && Product is not null;

    public override string ToString() =>
        $"{Model?.Name ?? "unknown model"} ({Connection})  PID 0x{ProductId:X4}  UsagePage 0x{UsagePage:X2} Usage 0x{Usage:X2} FeatureLen {FeatureReportLength}  " +
        (IsBatteryInterface ? "[battery interface]" : $"[ignored: {RejectReason}]") + $"\n    {DevicePath}";
}

/// <summary>
/// Lists present Razer HID collections and matches them against the device map. The command channel is
/// recognised by its 91-byte feature report. Collections are opened with zero access rights here, so
/// enumeration never interferes with Synapse or normal input.
/// </summary>
public static partial class HidDeviceEnumerator
{
    private static readonly Guid HidGuid = GetHidGuid();

    private static Guid GetHidGuid()
    {
        HidD_GetHidGuid(out var guid);
        return guid;
    }

    [GeneratedRegex(@"vid_1532&pid_([0-9a-f]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex RazerPath();

    /// <summary>Only the collections that can service battery commands, wired first.</summary>
    public static IReadOnlyList<RazerHidInterface> FindBatteryInterfaces(DeviceCatalog catalog) =>
        EnumerateInterfaces(catalog, includeRejected: false)
            .OrderBy(i => i.Connection == ConnectionType.Wired ? 0 : 1)
            .ToList();

    /// <summary>With <paramref name="includeRejected"/>, every collection of every Razer device; for diagnostics.</summary>
    public static IReadOnlyList<RazerHidInterface> EnumerateInterfaces(DeviceCatalog catalog, bool includeRejected)
    {
        var result = new List<RazerHidInterface>();
        foreach (var path in GetPresentHidInterfacePaths())
        {
            var match = RazerPath().Match(path);
            if (!match.Success) continue;
            var pid = ushort.Parse(match.Groups[1].ValueSpan, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);

            if (!catalog.TryFind(pid, out var model, out var product) && !includeRejected) continue;

            var info = Inspect(path, pid, model, product);
            if (info.IsBatteryInterface || includeRejected) result.Add(info);
        }
        return result;
    }

    private static RazerHidInterface Inspect(string path, ushort pid, RazerDeviceModel? model, RazerProduct? product)
    {
        RazerHidInterface Rejected(string reason) => new(path, pid, model, product, 0, 0, 0, reason);

        using var handle = CreateFile(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, 0, OPEN_EXISTING, 0, 0);
        if (handle.IsInvalid) return Rejected($"cannot open: {new Win32Exception().Message}");
        if (!HidD_GetPreparsedData(handle, out var preparsed)) return Rejected("HidD_GetPreparsedData failed");
        try
        {
            if (HidP_GetCaps(preparsed, out var caps) != HIDP_STATUS_SUCCESS) return Rejected("HidP_GetCaps failed");

            string? reject =
                caps.FeatureReportByteLength != RazerProtocol.ReportLength ? "no 91-byte feature report"
                : product is null ? "command channel found, but this product ID is not in the device map"
                : product.Interface is int mi && !path.Contains($"&mi_{mi:x2}", StringComparison.OrdinalIgnoreCase) ? $"not MI_{mi:X2}"
                : null;

            return new(path, pid, model, product, caps.UsagePage, caps.Usage, caps.FeatureReportByteLength, reject);
        }
        finally
        {
            HidD_FreePreparsedData(preparsed);
        }
    }

    private static unsafe List<string> GetPresentHidInterfacePaths()
    {
        // The list can grow between the size call and the list call (device plugged in), so loop.
        for (int attempt = 0; attempt < 5; attempt++)
        {
            uint cr = CM_Get_Device_Interface_List_Size(out uint length, HidGuid, 0, CM_GET_DEVICE_INTERFACE_LIST_PRESENT);
            if (cr != CR_SUCCESS) throw new InvalidOperationException($"CM_Get_Device_Interface_List_Size failed: CR 0x{cr:X}");
            if (length <= 1) return [];

            var buffer = new char[length];
            fixed (char* p = buffer)
            {
                cr = CM_Get_Device_Interface_List(HidGuid, 0, p, length, CM_GET_DEVICE_INTERFACE_LIST_PRESENT);
            }
            if (cr == CR_BUFFER_SMALL) continue;
            if (cr != CR_SUCCESS) throw new InvalidOperationException($"CM_Get_Device_Interface_List failed: CR 0x{cr:X}");

            return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries).ToList();
        }
        throw new InvalidOperationException("HID interface list kept changing while it was read.");
    }
}
