using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using RazerTaskbarBattery.Core.Protocol;
using static RazerTaskbarBattery.Hardware.Native.NativeMethods;

namespace RazerTaskbarBattery.Hardware;

/// <summary>
/// Raises <see cref="Changed"/> when a Razer (VID 1532) HID interface arrives or is removed.
/// Uses CM_Register_Notification, so no window is needed. The event fires on a system
/// thread-pool thread; handlers must be quick and must not block.
/// </summary>
public sealed unsafe class DeviceChangeNotifier : IDisposable
{
    private nint _notifyHandle;
    private GCHandle _self;

    public event Action<bool /*arrival*/, string /*path*/>? Changed;

    public bool IsActive => _notifyHandle != 0;

    /// <summary>Returns false (and stays inactive) if registration fails; callers then rely on polling only.</summary>
    public bool Start()
    {
        if (IsActive) return true;

        HidD_GetHidGuid(out var hidGuid);
        nint filter = Marshal.AllocHGlobal(CM_NOTIFY_FILTER_SIZE);
        try
        {
            new Span<byte>((void*)filter, CM_NOTIFY_FILTER_SIZE).Clear();
            Marshal.WriteInt32(filter, 0, CM_NOTIFY_FILTER_SIZE);                                // cbSize
            Marshal.WriteInt32(filter, 4, 0);                                                    // Flags
            Marshal.WriteInt32(filter, 8, (int)CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE);           // FilterType
            Marshal.StructureToPtr(hidGuid, filter + 16, false);                                 // u.DeviceInterface.ClassGuid

            _self = GCHandle.Alloc(this);
            uint cr = CM_Register_Notification(filter, GCHandle.ToIntPtr(_self), &OnNotification, out _notifyHandle);
            if (cr != CR_SUCCESS)
            {
                _notifyHandle = 0;
                _self.Free();
                return false;
            }
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(filter);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint OnNotification(nint hNotify, nint context, uint action, nint eventData, uint eventDataSize)
    {
        try
        {
            if (action is not (CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL or CM_NOTIFY_ACTION_DEVICEINTERFACEREMOVAL))
                return 0;

            // CM_NOTIFY_EVENT_DATA: FilterType(4) Reserved(4) ClassGuid(16) SymbolicLink[...]
            string path = Marshal.PtrToStringUni(eventData + 24) ?? string.Empty;
            if (!path.Contains($"vid_{RazerProtocol.VendorId:x4}", StringComparison.OrdinalIgnoreCase))
                return 0;

            if (GCHandle.FromIntPtr(context).Target is DeviceChangeNotifier self)
                self.Changed?.Invoke(action == CM_NOTIFY_ACTION_DEVICEINTERFACEARRIVAL, path);
        }
        catch
        {
            // Never let an exception cross the native boundary.
        }
        return 0;
    }

    public void Dispose()
    {
        if (_notifyHandle != 0)
        {
            CM_Unregister_Notification(_notifyHandle); // waits for in-flight callbacks
            _notifyHandle = 0;
        }
        if (_self.IsAllocated) _self.Free();
    }
}
