using Dockwright.Core.DockWake;

namespace Dockwright.Core.Tests;

public class DockDetectorTests
{
    static DockFinding One(DeviceInfo[] devices) => Assert.Single(DockDetector.Analyze(devices));

    [Fact]
    public void Real_hp_dock_is_certain_and_recognized_by_its_built_in_devices()
    {
        var f = One(DeviceTrees.HpThunderboltDock);
        Assert.Equal((DockConfidence.Certain, "HP Thunderbolt 4 100W G6 Dock"), (f.Confidence, f.Name));
        Assert.Equal(["VID_03F0&PID_0BAF", "VID_03F0&PID_1BAF", "VID_03F0&PID_3BAF", "VID_03F0&PID_4BAF", "VID_0BDA&PID_8156", "VID_8087&PID_0B26", "VID_8087&PID_0B40"],
            f.Devices.Select(d => d.HardwareId).Order());
    }

    [Fact]
    public void Usb_c_dock_is_certain() => Assert.Equal(DockConfidence.Certain, One(DeviceTrees.UsbCDock).Confidence);

    [Fact]
    public void DisplayLink_dock_is_certain()
    {
        var f = One(DeviceTrees.DisplayLinkDock);
        Assert.Equal((DockConfidence.Certain, "Universal Docking Station"), (f.Confidence, f.Name));
    }

    [Fact]
    public void Adapter_with_network_is_uncertain_even_with_a_headset()
        => Assert.Equal(DockConfidence.Uncertain, One(DeviceTrees.UsbCAdapterWithNetwork).Confidence);

    [Fact]
    public void Monitors_with_a_hub_are_uncertain()
    {
        Assert.Equal(DockConfidence.Uncertain, One(DeviceTrees.MonitorWithHub).Confidence);
        Assert.Equal(DockConfidence.Uncertain, One(DeviceTrees.MonitorWithHubNetworkAndAudio).Confidence);
    }

    public static TheoryData<string> NoDocks => ["Laptop", "PlainHub", "NetworkAdapter", "ThunderboltDisk"];

    [Theory]
    [MemberData(nameof(NoDocks))]
    public void Everything_else_is_no_dock(string tree)
        => Assert.Empty(DockDetector.Analyze((DeviceInfo[])typeof(DeviceTrees).GetField(tree)!.GetValue(null)!));

    [Fact]
    public void Every_finding_is_matched_again_by_the_fast_matcher_and_gone_when_unplugged()
    {
        foreach (var tree in new[] { DeviceTrees.HpThunderboltDock, DeviceTrees.UsbCDock, DeviceTrees.DisplayLinkDock })
        {
            var dock = One(tree).ToProfile(DockOrigin.Automatic);
            Assert.Same(dock, DockMatcher.Find([dock], tree));
            Assert.Null(DockMatcher.Find([dock], DeviceTrees.Laptop));
        }
    }

    [Fact]
    public void Thunderbolt_disk_next_to_a_plain_hub_is_no_dock()
        => Assert.Empty(DockDetector.Analyze([.. DeviceTrees.PlainHub, .. DeviceTrees.ThunderboltDisk.Except(DeviceTrees.Laptop)]));

    [Fact]
    public void Order_of_devices_does_not_matter()
        => Assert.Equal("HP Thunderbolt 4 100W G6 Dock", One([.. DeviceTrees.HpThunderboltDock.Reverse()]).Name);

    [Fact]
    public void Parent_loop_does_not_hang()
        => DockDetector.Analyze([new(@"USB\VID_1&PID_1\1", "USB", "", "{a}", @"USB\VID_1&PID_2\1", true), new(@"USB\VID_1&PID_2\1", "USB", "", "{a}", @"USB\VID_1&PID_1\1", true)]);
}

public class DockBookTests
{
    readonly List<DockProfile> _docks = [];
    static DockFinding Finding(DeviceInfo[] tree) => DockDetector.Analyze(tree)[0];
    DockFinding? New(DeviceInfo[] tree) => DockBook.NewFinding(_docks, tree);

    [Fact]
    public void Certain_dock_is_stored_once()
    {
        var f = New(DeviceTrees.HpThunderboltDock)!;
        _docks.Add(f.ToProfile(DockOrigin.Automatic));
        Assert.Null(New(DeviceTrees.HpThunderboltDock));
    }

    [Theory]
    [InlineData(DockOrigin.Rejected)]
    [InlineData(DockOrigin.Undecided)]
    public void Rejected_or_undecided_docks_neither_match_nor_ask_again(DockOrigin origin)
    {
        _docks.Add(Finding(DeviceTrees.UsbCAdapterWithNetwork).ToProfile(origin));
        Assert.Null(DockMatcher.Find(_docks, DeviceTrees.UsbCAdapterWithNetwork));
        Assert.Null(New(DeviceTrees.UsbCAdapterWithNetwork));
    }

    [Fact]
    public void Rejection_beats_learned_and_learned_beats_automatic()
    {
        var f = Finding(DeviceTrees.HpThunderboltDock);
        _docks.Add(f.ToProfile(DockOrigin.Automatic) with { Id = "auto" });
        _docks.Add(f.ToProfile(DockOrigin.Learned) with { Id = "learned" });
        Assert.Equal("learned", DockMatcher.Find(_docks, DeviceTrees.HpThunderboltDock)?.Id);
        _docks.Add(f.ToProfile(DockOrigin.Rejected) with { Id = "no" });
        Assert.Null(DockMatcher.Find(_docks, DeviceTrees.HpThunderboltDock));
    }

    [Fact]
    public void Rejected_adapter_does_not_hide_a_real_dock()
    {
        _docks.Add(Finding(DeviceTrees.UsbCAdapterWithNetwork).ToProfile(DockOrigin.Rejected));
        var dock = Finding(DeviceTrees.HpThunderboltDock).ToProfile(DockOrigin.Automatic);
        _docks.Add(dock);
        Assert.Same(dock, DockMatcher.Find(_docks, DeviceTrees.HpThunderboltDock));
    }

    [Fact]
    public void Disabled_dock_is_known_but_does_not_match()
    {
        _docks.Add(Finding(DeviceTrees.HpThunderboltDock).ToProfile(DockOrigin.Automatic) with { Enabled = false });
        Assert.Null(DockMatcher.Find(_docks, DeviceTrees.HpThunderboltDock));
        Assert.Null(New(DeviceTrees.HpThunderboltDock));
    }

    [Fact]
    public void Learning_replaces_an_earlier_rejection_of_the_same_dock()
    {
        var f = Finding(DeviceTrees.HpThunderboltDock);
        _docks.Add(f.ToProfile(DockOrigin.Rejected));
        DockBook.AddLearned(_docks, f.ToProfile(DockOrigin.Learned));
        Assert.Equal(DockOrigin.Learned, Assert.Single(_docks).Origin);
    }

    [Fact]
    public void Docks_of_older_files_count_as_learned() => Assert.Equal(DockOrigin.Learned, new DockProfile().Origin);

    [Fact]
    public void Undecided_finding_becomes_a_dock_once_more_devices_make_it_certain()
    {
        // Drivers load one after the other: at first only hub and network are there.
        var early = DeviceTrees.UsbCDock.Where(d => !d.InstanceId.Contains("A396")).Select(d => d.Class == "Net" ? d with { BusName = "LAN" } : d).ToArray();
        DockBook.Add(_docks, New(early)!);
        Assert.Equal(DockOrigin.Undecided, Assert.Single(_docks).Origin);
        DockBook.Add(_docks, New(DeviceTrees.UsbCDock)!);
        Assert.Equal(DockOrigin.Automatic, Assert.Single(_docks).Origin);
    }

    [Fact]
    public void Removable_wlan_card_does_not_turn_an_adapter_into_a_dock()
    {
        DeviceInfo wlan = new(@"PCI\VEN_14C3&DEV_7922\4&1", "Net", "Wi-Fi", null, @"PCI\VEN_8086&DEV_7E3F\3&1", true);
        Assert.Equal(DockConfidence.Uncertain, DockDetector.Analyze([.. DeviceTrees.UsbCAdapterWithNetwork, wlan])[0].Confidence);
    }
}
