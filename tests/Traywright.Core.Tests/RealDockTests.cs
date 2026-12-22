using Traywright.Core.DockWake;

namespace Traywright.Core.Tests;

/// <summary>Device list as reported by an HP Thunderbolt 4 G6 dock with peripherals attached.</summary>
public class RealDockTests
{
    const string Internal = "{00000000-0000-0000-ffff-ffffffffffff}";
    static readonly DeviceInfo[] Docked =
    [
        new(@"USB4\VID_8087&PID_0B26\5&BCB34DA&0&1", "USB", "USB4 router", Internal),
        new(@"USB\VID_3277&PID_00FA&MI_00\6&1A53888E&0&0000", "Camera", "internal camera", Internal),
        new(@"USB\VID_03F0&PID_0BAF\1H96", "USB", "composite", "{02be}"),
        new(@"USB\VID_03F0&PID_0BAF&MI_00\7&22A40222&0&0000", "HIDClass", "input", "{02be}"),
        new(@"USB\VID_03F0&PID_0BAF&MI_02\7&22A40222&0&0002", "USBDevice", "HP dock", "{02be}"),
        new(@"USB\VID_0BDA&PID_8156\1313", "Net", "nic", "{1b7f}"),
        new(@"USB\VID_03F0&PID_1BAF\7&290F49B&0&4", "USB", "hub", "{20b9}"),
        new(@"USB\VID_03F0&PID_1BAF\6&32B21004&0&3", "USB", "hub", "{20b9}"),
        new(@"USB\VID_046D&PID_082D\C6B0", "USB", "composite", "{2c3e}"),
        new(@"USB\VID_046D&PID_082D&MI_00\9&B2577D1&0&0000", "Image", "C920", "{2c3e}"),
        new(@"USB\VID_0B0E&PID_2E51\6CFB", "USB", "composite", "{e661}"),
        new(@"USB\VID_0B0E&PID_2E51&MI_00\6&1B352671&0&0000", "MEDIA", "Jabra", "{e661}"),
    ];

    [Fact]
    public void Suggests_exactly_the_built_in_devices()
    {
        var suggested = DockLearning.Compare([], Docked).Where(c => c.Suggested).Select(c => c.Fingerprint.HardwareId).Order();
        Assert.Equal(["VID_03F0&PID_0BAF", "VID_03F0&PID_1BAF", "VID_0BDA&PID_8156", "VID_8087&PID_0B26"], suggested);
    }
}
