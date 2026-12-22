using Dockwright.Core.DockWake;

namespace Dockwright.Core.Tests;

/// <summary>
/// Device lists for dock detection. <see cref="HpThunderboltDock"/> was read from real hardware
/// (serial numbers shortened, service names added); all others are RECONSTRUCTED from typical layouts.
/// </summary>
static class DeviceTrees
{
    const string Internal = "{00000000-0000-0000-ffff-ffffffffffff}";
    const string Root2 = @"USB\ROOT_HUB30\4&6640DE6&0&0", Root3 = @"USB\ROOT_HUB30\4&2A1D102F&0&0", Router = @"USB4\ROOT_DEVICE_ROUTER&VID_8086&PID_7EC2\4&1BAE3532&0&0";

    static DeviceInfo Ext(string id, string parent, string cls, string container, string name = "", string? service = null)
        => new(id, cls, name, container, parent, Removable: true, BusName: name, Service: service);
    static DeviceInfo Hub(string id, string parent, string container, string name = "USB2.0 Hub") => Ext(id, parent, "USB", container, name, "USBHUB3");
    static DeviceInfo Int(string id, string? parent, string cls, string name = "", string? service = null)
        => new(id, cls, name, Internal, parent, Removable: false, BusName: name, Service: service);

    /// <summary>The bare laptop, real.</summary>
    public static readonly DeviceInfo[] Laptop =
    [
        Int(Root2, @"PCI\VEN_8086&DEV_7E7D\3&1", "USB", "", "USBHUB3"),
        Int(Root3, @"PCI\VEN_8086&DEV_7EC0\3&1", "USB", "", "USBHUB3"),
        Int(Router, @"PCI\VEN_8086&DEV_7EC2\3&1", "USB"),
        Int(@"USB4\VIRTUAL_POWER_PDO\4&1BAE3532&0&0", @"PCI\VEN_8086&DEV_7EC2\3&1", ""),
        Int(@"USB\VID_0E8D&PID_7922\0000", Root2, "USB", "Wireless_Device", "usbccgp"),
        Int(@"USB\VID_0E8D&PID_7922&MI_00\6&E8791B3&0&0000", @"USB\VID_0E8D&PID_7922\0000", "Bluetooth", "BT_FUNCTION"),
        Int(@"USB\VID_3277&PID_00FA\2009", Root2, "USB", "USB Camera", "usbccgp"),
        Int(@"USB\VID_3277&PID_00FA&MI_00\6&1A53888E&0&0000", @"USB\VID_3277&PID_00FA\2009", "Camera", "USB Camera"),
    ];

    static readonly DeviceInfo[] Headset =
    [
        Ext(@"USB\VID_0B0E&PID_2E51\6CFB", Root2, "USB", "{e661}", "Jabra Link 390", "usbccgp"),
        Ext(@"USB\VID_0B0E&PID_2E51&MI_00\6&1B352671&0&0000", @"USB\VID_0B0E&PID_2E51\6CFB", "MEDIA", "{e661}", "Jabra Link 390"),
    ];

    /// <summary>Real: HP Thunderbolt 4 100W G6 with webcam and receiver plugged into it.</summary>
    public static readonly DeviceInfo[] HpThunderboltDock =
    [
        .. Laptop, .. Headset,
        Int(@"USB4\VID_8087&PID_0B26\5&BCB34DA&0&1", Router, "USB", "USB4-Router (1.0), HP – Thunderbolt 4 100W G6"),
        Hub(@"USB\VID_03F0&PID_3BAF\5&2E8856C4&0&1", Root2, "{903c}"),
        Ext(@"USB\VID_03F0&PID_0BAF\1H96", @"USB\VID_03F0&PID_3BAF\5&2E8856C4&0&1", "USB", "{02be}", "HP Thunderbolt 4 100W G6 Dock", "usbccgp"),
        Ext(@"USB\VID_03F0&PID_0BAF&MI_00\7&22A40222&0&0000", @"USB\VID_03F0&PID_0BAF\1H96", "HIDClass", "{02be}", "HP CFU Device"),
        Ext(@"USB\VID_03F0&PID_0BAF&MI_02\7&22A40222&0&0002", @"USB\VID_03F0&PID_0BAF\1H96", "USBDevice", "{02be}", "HP Thunderbolt 4 100W G6 Dock"),
        Hub(@"USB\VID_03F0&PID_1BAF\6&32B21004&0&3", @"USB\VID_03F0&PID_3BAF\5&2E8856C4&0&1", "{20b9}", "4-Port USB 2.0 Hub"),
        Hub(@"USB\VID_03F0&PID_1BAF\7&290F49B&0&4", @"USB\VID_03F0&PID_1BAF\6&32B21004&0&3", "{20b9}", "USB2.1 Hub"),
        Ext(@"USB\VID_046D&PID_082D\C6B0571F", @"USB\VID_03F0&PID_1BAF\7&290F49B&0&4", "USB", "{2c3e}", "HD Pro Webcam C920", "usbccgp"),
        Ext(@"USB\VID_046D&PID_082D&MI_00\9&B2577D1&0&0000", @"USB\VID_046D&PID_082D\C6B0571F", "Image", "{2c3e}", "HD Pro Webcam C920"),
        Ext(@"USB\VID_046D&PID_082D&MI_02\9&B2577D1&0&0002", @"USB\VID_046D&PID_082D\C6B0571F", "MEDIA", "{2c3e}", "HD Pro Webcam C920"),
        Ext(@"USB\VID_046D&PID_C548\8&1287463F&0&1", @"USB\VID_03F0&PID_1BAF\7&290F49B&0&4", "USB", "{16bb}", "USB Receiver", "usbccgp"),
        Ext(@"HID\VID_046D&PID_C548&MI_01\A&1&0&0", @"USB\VID_046D&PID_C548\8&1287463F&0&1", "Mouse", "{16bb}", "mouse"),
        Hub(@"USB\VID_8087&PID_0B40\5&2E8DFDCE&0&2", Root3, "{d607}", "USB3.0 Hub"),
        Hub(@"USB\VID_03F0&PID_4BAF\6&37B4126A&0&1", @"USB\VID_8087&PID_0B40\5&2E8DFDCE&0&2", "{20b9}", "4-Port USB 3.0 Hub"),
        Hub(@"USB\VID_03F0&PID_4BAF\7&9C4D1B2&0&4", @"USB\VID_03F0&PID_4BAF\6&37B4126A&0&1", "{20b9}", "USB3.2 Hub"),
        Ext(@"USB\VID_0BDA&PID_8156\1313", @"USB\VID_03F0&PID_4BAF\7&9C4D1B2&0&4", "Net", "{1b7f}", "USB 10/100/1G/2.5G LAN"),
    ];

    /// <summary>Reconstructed.</summary>
    public static readonly DeviceInfo[] UsbCDock =
    [
        .. Laptop,
        Hub(@"USB\VID_17EF&PID_A391\5&1&0&1", Root2, "{a}", "USB2.0 Hub"),
        Ext(@"USB\VID_17EF&PID_A396\11AD", @"USB\VID_17EF&PID_A391\5&1&0&1", "USB", "{b}", "ThinkPad USB-C Dock Audio", "usbccgp"),
        Ext(@"USB\VID_17EF&PID_A396&MI_00\7&1&0&0", @"USB\VID_17EF&PID_A396\11AD", "MEDIA", "{b}", "ThinkPad USB-C Dock Audio"),
        Hub(@"USB\VID_17EF&PID_A387\5&2&0&1", Root3, "{a}", "USB3.1 Hub"),
        Ext(@"USB\VID_17EF&PID_A387\3010", @"USB\VID_17EF&PID_A387\5&2&0&1", "Net", "{c}", "USB-C Dock Ethernet"),
    ];

    /// <summary>Reconstructed.</summary>
    public static readonly DeviceInfo[] DisplayLinkDock =
    [
        .. Laptop,
        Hub(@"USB\VID_2109&PID_0817\5&2&0&1", Root3, "{a}", "USB3.0 Hub"),
        Ext(@"USB\VID_17E9&PID_6006\DL01", @"USB\VID_2109&PID_0817\5&2&0&1", "USB", "{b}", "Universal Docking Station", "usbccgp"),
        Ext(@"USB\VID_17E9&PID_6006&MI_00\7&1&0&0", @"USB\VID_17E9&PID_6006\DL01", "USBDevice", "{b}", "DisplayLink"),
        Ext(@"USB\VID_17E9&PID_6006&MI_05\7&1&0&5", @"USB\VID_17E9&PID_6006\DL01", "Net", "{b}", "DisplayLink Network"),
    ];

    /// <summary>Reconstructed.</summary>
    public static readonly DeviceInfo[] MonitorWithHub =
    [
        .. Laptop,
        Hub(@"USB\VID_0BDA&PID_5411\5&1&0&1", Root2, "{a}", "USB2.1 Hub"),
        Ext(@"USB\VID_0BDA&PID_1100\6&1&0&5", @"USB\VID_0BDA&PID_5411\5&1&0&1", "HIDClass", "{b}", "Dell Monitor RTK Hub Controls"),
        new(@"DISPLAY\DEL41A8\4&1&0&UID8261", "Monitor", "Dell U2722DE", "{m}", @"PCI\VEN_8086&DEV_7D45\3&1", true, "Dell U2722DE"),
    ];

    /// <summary>Reconstructed.</summary>
    public static readonly DeviceInfo[] MonitorWithHubNetworkAndAudio =
    [
        .. MonitorWithHub,
        Ext(@"USB\VID_0BDA&PID_8153\0010", @"USB\VID_0BDA&PID_5411\5&1&0&1", "Net", "{c}", "USB 10/100/1000 LAN"),
        Ext(@"USB\VID_0BDA&PID_4014&MI_00\7&1&0&0", @"USB\VID_0BDA&PID_5411\5&1&0&1", "MEDIA", "{d}", "USB Audio"),
    ];

    /// <summary>Reconstructed: hub with a stick and a mouse.</summary>
    public static readonly DeviceInfo[] PlainHub =
    [
        .. Laptop, .. Headset,
        Hub(@"USB\VID_05E3&PID_0610\5&1&0&1", Root2, "{a}"),
        Ext(@"USB\VID_0781&PID_5581\4C53", @"USB\VID_05E3&PID_0610\5&1&0&1", "USB", "{s}", "Ultra", "USBSTOR"),
        Ext(@"USBSTOR\DISK&VEN_SANDISK\4C53&0", @"USB\VID_0781&PID_5581\4C53", "DiskDrive", "{s}"),
        Ext(@"USB\VID_046D&PID_C077\6&1&0&2", @"USB\VID_05E3&PID_0610\5&1&0&1", "HIDClass", "{m}", "Mouse"),
        Ext(@"HID\VID_046D&PID_C077\7&1&0&0", @"USB\VID_046D&PID_C077\6&1&0&2", "Mouse", "{m}", "Mouse"),
    ];

    /// <summary>Reconstructed.</summary>
    public static readonly DeviceInfo[] NetworkAdapter = [.. Laptop, Ext(@"USB\VID_0BDA&PID_8153\0001", Root3, "Net", "{n}", "USB 10/100/1000 LAN")];

    /// <summary>Reconstructed: small USB-C adapter with HDMI, USB and network; a headset is plugged into it.</summary>
    public static readonly DeviceInfo[] UsbCAdapterWithNetwork =
    [
        .. Laptop,
        Hub(@"USB\VID_05E3&PID_0626\5&1&0&1", Root3, "{a}", "USB3.1 Hub"),
        Ext(@"USB\VID_0BDA&PID_8153\0001", @"USB\VID_05E3&PID_0626\5&1&0&1", "Net", "{n}", "USB 10/100/1000 LAN"),
        Ext(@"USB\VID_0B0E&PID_2E51\6CFB", @"USB\VID_05E3&PID_0626\5&1&0&1", "USB", "{e661}", "Jabra Link 390", "usbccgp"),
        Ext(@"USB\VID_0B0E&PID_2E51&MI_00\6&1B352671&0&0000", @"USB\VID_0B0E&PID_2E51\6CFB", "MEDIA", "{e661}", "Jabra Link 390"),
    ];

    /// <summary>Reconstructed: Thunderbolt SSD, a USB4 device without any dock function.</summary>
    public static readonly DeviceInfo[] ThunderboltDisk =
    [
        .. Laptop,
        Int(@"USB4\VID_01CC&PID_0001\5&1&0&1", Router, "USB", "USB4-Router (1.0), Fast SSD"),
        new(@"SCSI\DISK&VEN_NVME\5&1", "DiskDrive", "Fast SSD", "{q}", @"PCI\VEN_144D&DEV_A808\4&1", true),
    ];
}
