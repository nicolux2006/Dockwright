using Dockwright.Core.DockWake;

namespace Dockwright.Core.Tests;

public class DockTests
{
    static DeviceInfo Dev(string id, string cls = "USB", string name = "x", string? container = null) => new(id, cls, name, container);
    static readonly DeviceInfo Hub = Dev(@"USB\VID_03F0&PID_3BAF\5&2E8856C4&0&1");
    static readonly DeviceInfo Nic = Dev(@"USB\VID_0BDA&PID_8156\1313000001", "Net");
    static readonly DeviceInfo Router = Dev(@"USB4\VID_8087&PID_0B26\5&BCB34DA&0&1");

    [Fact]
    public void Fingerprint_ignores_port_dependent_ids_but_keeps_serials()
    {
        Assert.Equal(new DockFingerprint("USB", "VID_03F0&PID_3BAF", null, "x"), DockFingerprint.From(Hub));
        Assert.Equal(new DockFingerprint("USB", "VID_0BDA&PID_8156", "1313000001", "x"), DockFingerprint.From(Nic));
        Assert.Null(DockFingerprint.From(Dev(@"USB\ROOT_HUB30\4&2A1D102F&0&0")));
        Assert.Null(DockFingerprint.From(Dev(@"DISPLAY\GSM5B09\5&1")));
    }

    [Fact]
    public void Learning_suggests_new_built_in_devices_only()
    {
        var before = new[] { Dev(@"USB\VID_8087&PID_0033\5&1&0&10", "Bluetooth") };
        DeviceInfo[] after = [.. before, Hub, Nic, Router,
            Dev(@"USB\VID_046D&PID_C52B\5&2&0&3", "USB", "receiver", "{m}"),
            Dev(@"HID\VID_046D&PID_C52B&MI_00\7&1&0&0", "Mouse", "mouse", "{m}"),
            Dev(@"USB\VID_0781&PID_5581\4C5300", "USB", "stick", "{s}"),
            Dev(@"USBSTOR\DISK&VEN_X\4C5300&0", "DiskDrive", "disk", "{s}"),
            Dev(@"DISPLAY\GSM5B09\5&1", "Monitor")];
        var c = DockLearning.Compare(before, after);
        Assert.Equal(["VID_03F0&PID_3BAF", "VID_0BDA&PID_8156", "VID_8087&PID_0B26"], c.Where(x => x.Suggested).Select(x => x.Fingerprint.HardwareId).Order());
        Assert.Equal(["VID_046D&PID_C52B", "VID_0781&PID_5581"], c.Where(x => !x.Suggested).Select(x => x.Fingerprint.HardwareId).Order());
    }

    [Fact]
    public void Charger_or_monitor_alone_is_not_a_dock()
        => Assert.Empty(DockLearning.Compare([], [Dev(@"DISPLAY\GSM5B09\5&1", "Monitor"), Dev(@"ACPI\ACPI0003\1", "Battery")]));

    static DockProfile Profile(string name, params DeviceInfo[] d) => new() { Id = name, Name = name, Devices = [.. d.Select(x => DockFingerprint.From(x)!)] };

    [Fact]
    public void Matches_when_at_least_half_is_present_even_on_another_port()
    {
        var p = Profile("Office", Hub, Nic, Router);
        Assert.Null(DockMatcher.Find([p], [Hub]));
        Assert.Equal("Office", DockMatcher.Find([p], [Dev(@"USB\VID_03F0&PID_3BAF\9&FFFF&0&7"), Nic])?.Name);
    }

    [Fact]
    public void Serial_must_match()
        => Assert.Null(DockMatcher.Find([Profile("Office", Nic)], [Dev(@"USB\VID_0BDA&PID_8156\999")]));

    [Fact]
    public void Best_match_wins_and_disabled_or_empty_docks_are_ignored()
    {
        var a = Profile("A", Hub, Nic);
        var b = Profile("B", Hub, Router);
        Assert.Equal("B", DockMatcher.Find([a, b], [Hub, Router])?.Name);
        Assert.Null(DockMatcher.Find([b with { Enabled = false }, Profile("Empty")], [Hub, Router]));
    }
}
