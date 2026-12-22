using System.ComponentModel;
using Microsoft.Win32.SafeHandles;
using static RazerTaskbarBattery.Hardware.Native.NativeMethods;

namespace RazerTaskbarBattery.Hardware;

/// <summary>The handle broke (device unplugged, receiver removed, driver reset). The connection must be reopened.</summary>
public sealed class HidTransportException(string message, int win32Error)
    : IOException($"{message} (Win32 error {win32Error}: {new Win32Exception(win32Error).Message})")
{
    public int Win32Error { get; } = win32Error;
}

/// <summary>
/// Thin wrapper over HidD_SetFeature / HidD_GetFeature on one open HID collection.
/// Not thread-safe: <see cref="RazerDeviceConnection"/> serialises access.
/// </summary>
public sealed class HidFeatureReportTransport : IDisposable
{
    private readonly SafeFileHandle _handle;

    public string DevicePath { get; }

    private HidFeatureReportTransport(string devicePath, SafeFileHandle handle)
    {
        DevicePath = devicePath;
        _handle = handle;
    }

    /// <summary>
    /// Opens read/write like hidapi does, and falls back to zero access rights
    /// (feature reports still work with zero access).
    /// </summary>
    public static HidFeatureReportTransport Open(string devicePath)
    {
        var handle = CreateFile(devicePath, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, 0, OPEN_EXISTING, 0, 0);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            handle = CreateFile(devicePath, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, 0, OPEN_EXISTING, 0, 0);
        }
        if (handle.IsInvalid)
        {
            int error = System.Runtime.InteropServices.Marshal.GetLastPInvokeError();
            handle.Dispose();
            throw new HidTransportException("CreateFile failed", error);
        }
        return new HidFeatureReportTransport(devicePath, handle);
    }

    public bool IsClosed => _handle.IsClosed || _handle.IsInvalid;

    public void SendFeatureReport(byte[] report)
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);
        if (!HidD_SetFeature(_handle, report, (uint)report.Length))
            throw new HidTransportException("HidD_SetFeature failed", System.Runtime.InteropServices.Marshal.GetLastPInvokeError());
    }

    public byte[] GetFeatureReport(byte reportId, int length)
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);
        var buffer = new byte[length];
        buffer[0] = reportId;
        if (!HidD_GetFeature(_handle, buffer, (uint)buffer.Length))
            throw new HidTransportException("HidD_GetFeature failed", System.Runtime.InteropServices.Marshal.GetLastPInvokeError());
        return buffer;
    }

    public void Dispose() => _handle.Dispose();
}
