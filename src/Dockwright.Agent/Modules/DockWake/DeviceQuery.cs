using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Dockwright.Core.DockWake;
using Windows.Win32;
using Windows.Win32.Devices.DeviceAndDriverInstallation;
using Windows.Win32.Devices.Properties;
using Windows.Win32.Foundation;

namespace Dockwright.Agent.Modules.DockWake;

static unsafe class DeviceQuery
{
    static readonly string[] DockBuses = ["USB", "USB4"];

    /// <summary>Present devices that may identify a dock; ids only, which is fast.</summary>
    public static List<DeviceInfo> PresentDockDevices()
        => [.. DockBuses.SelectMany(PresentIds).Select(id => new DeviceInfo(id, "", "", null))];

    /// <summary>All present devices with their properties, for learning.</summary>
    public static List<DeviceInfo> PresentDevices() => [.. PresentIds(null).Select(Describe)];

    static List<string> PresentIds(string? enumerator)
    {
        var flags = PInvoke.CM_GETIDLIST_FILTER_PRESENT | (enumerator is null ? 0 : PInvoke.CM_GETIDLIST_FILTER_ENUMERATOR);
        fixed (char* filter = enumerator)
        {
            while (true)
            {
                uint length;
                if (PInvoke.CM_Get_Device_ID_List_Size(&length, filter, flags) != CONFIGRET.CR_SUCCESS) return [];
                var buffer = new char[length];
                CONFIGRET result;
                fixed (char* p = buffer) result = PInvoke.CM_Get_Device_ID_List(filter, p, length, flags);
                // The list can grow between the two calls.
                if (result == CONFIGRET.CR_BUFFER_SMALL) continue;
                return result == CONFIGRET.CR_SUCCESS ? [.. new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries)] : [];
            }
        }
    }

    static readonly string[] AnalysisBuses = ["USB", "USB4", "PCI"];

    /// <summary>Everything <see cref="DockDetector"/> looks at.</summary>
    public static List<DeviceInfo> DevicesForAnalysis() => [.. AnalysisBuses.SelectMany(PresentIds).Select(Describe)];

    static DeviceInfo Describe(string id)
    {
        const uint ExpectNoRemoval = 1;
        uint node;
        fixed (char* p = id)
            if (PInvoke.CM_Locate_DevNode(&node, p, 0) != CONFIGRET.CR_SUCCESS) return new(id, "", "", null);
        return new(id, Text(node, PInvoke.DEVPKEY_Device_Class) ?? "",
            Text(node, PInvoke.DEVPKEY_Device_FriendlyName) ?? Text(node, PInvoke.DEVPKEY_Device_DeviceDesc) ?? "",
            Container(node), Text(node, PInvoke.DEVPKEY_Device_Parent), Number(node, PInvoke.DEVPKEY_Device_RemovalPolicy) > ExpectNoRemoval,
            Text(node, PInvoke.DEVPKEY_Device_BusReportedDeviceDesc), Text(node, PInvoke.DEVPKEY_Device_Service));
    }

    static uint Number(uint node, DEVPROPKEY key)
    {
        uint value = 0;
        uint size = sizeof(uint);
        DEVPROPTYPE type;
        return PInvoke.CM_Get_DevNode_Property(node, &key, &type, (byte*)&value, &size, 0) == CONFIGRET.CR_SUCCESS ? value : 0;
    }

    static string? Text(uint node, DEVPROPKEY key)
    {
        var buffer = stackalloc char[512];
        uint size = 512 * sizeof(char);
        DEVPROPTYPE type;
        return PInvoke.CM_Get_DevNode_Property(node, &key, &type, (byte*)buffer, &size, 0) == CONFIGRET.CR_SUCCESS && type == DEVPROPTYPE.DEVPROP_TYPE_STRING
            ? new string(buffer) : null;
    }

    static string? Container(uint node)
    {
        var key = PInvoke.DEVPKEY_Device_ContainerId;
        Guid id;
        var size = (uint)sizeof(Guid);
        DEVPROPTYPE type;
        return PInvoke.CM_Get_DevNode_Property(node, &key, &type, (byte*)&id, &size, 0) == CONFIGRET.CR_SUCCESS ? id.ToString("B") : null;
    }
}

/// <summary>Calls back (on a system thread) whenever any device comes or goes.</summary>
sealed unsafe class DeviceWatcher : IDisposable
{
    readonly Action _changed;
    readonly GCHandle _self;
    readonly HCMNOTIFICATION _registration;

    public DeviceWatcher(Action changed)
    {
        _changed = changed;
        _self = GCHandle.Alloc(this);
        var filter = new CM_NOTIFY_FILTER
        {
            cbSize = (uint)sizeof(CM_NOTIFY_FILTER),
            Flags = PInvoke.CM_NOTIFY_FILTER_FLAG_ALL_DEVICE_INSTANCES,
            FilterType = CM_NOTIFY_FILTER_TYPE.CM_NOTIFY_FILTER_TYPE_DEVICEINSTANCE,
        };
        HCMNOTIFICATION registration;
        var result = PInvoke.CM_Register_Notification(&filter, (void*)GCHandle.ToIntPtr(_self), &Callback, &registration);
        if (result != CONFIGRET.CR_SUCCESS) { _self.Free(); throw new InvalidOperationException($"CM_Register_Notification: {result}"); }
        _registration = registration;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static uint Callback(HCMNOTIFICATION h, void* context, CM_NOTIFY_ACTION action, CM_NOTIFY_EVENT_DATA* data, uint size)
    {
        if (GCHandle.FromIntPtr((nint)context).Target is DeviceWatcher w) w._changed();
        return 0;
    }

    public void Dispose()
    {
        // Waits for running callbacks.
        PInvoke.CM_Unregister_Notification(_registration);
        _self.Free();
    }
}
