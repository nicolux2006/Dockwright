namespace Dockwright.Core.DockWake;

/// <summary>A present PnP device.</summary>
public sealed record DeviceInfo(string InstanceId, string Class, string Name, string? ContainerId);

/// <summary>Port-independent identity of a device built into a dock.</summary>
public sealed record DockFingerprint(string Bus, string HardwareId, string? Serial, string Name)
{
    /// <summary>Null if the device cannot identify a dock (root hubs, monitors, batteries, ...).</summary>
    public static DockFingerprint? From(DeviceInfo device)
    {
        var parts = device.InstanceId.Split('\\');
        if (parts.Length != 3 || parts[0].ToUpperInvariant() is not ("USB" or "USB4")) return null;
        var hardware = parts[1].ToUpperInvariant();
        // Interfaces (MI_xx) are already covered by their composite parent.
        if (!hardware.StartsWith("VID_", StringComparison.Ordinal) || hardware.Contains("&MI_")) return null;
        // Windows generates ids containing '&' from the port; everything else is a real serial number.
        var serial = parts[2].Contains('&') ? null : parts[2].ToUpperInvariant();
        return new(parts[0].ToUpperInvariant(), hardware, serial, device.Name);
    }

    public bool Matches(DockFingerprint present)
        => Bus == present.Bus && HardwareId == present.HardwareId && (Serial is null || Serial == present.Serial);
}

public sealed record DockProfile
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public List<DockFingerprint> Devices { get; set; } = [];
}

public static class DockMatcher
{
    /// <summary>The enabled dock with the largest share of present devices, at least half of them.</summary>
    public static DockProfile? Find(IEnumerable<DockProfile> docks, IEnumerable<DeviceInfo> present)
    {
        var fingerprints = present.Select(DockFingerprint.From).OfType<DockFingerprint>().ToList();
        return docks
            .Where(d => d.Enabled && d.Devices.Count > 0)
            .Select(d => (Dock: d, Share: d.Devices.Count(x => fingerprints.Exists(x.Matches)) / (double)d.Devices.Count))
            .Where(x => x.Share >= 0.5)
            .OrderByDescending(x => x.Share)
            .Select(x => x.Dock)
            .FirstOrDefault();
    }
}

/// <param name="Suggested">Looks built into the dock; others are offered but not preselected.</param>
public sealed record DockCandidate(DockFingerprint Fingerprint, bool Suggested);

public static class DockLearning
{
    static readonly HashSet<string> Peripheral = new(StringComparer.OrdinalIgnoreCase)
        { "Mouse", "Keyboard", "DiskDrive", "Monitor", "Camera", "Image", "MEDIA", "AudioEndpoint", "Printer", "WPD", "Bluetooth", "SmartCardReader" };

    // Everything Windows considers part of the computer shares one pseudo container.
    static bool HasOwnContainer(DeviceInfo d)
        => d.ContainerId is { } c && !c.StartsWith("{00000000-0000-0000-", StringComparison.Ordinal);

    /// <summary>Devices that appeared between the undocked and the docked snapshot.</summary>
    public static IReadOnlyList<DockCandidate> Compare(IEnumerable<DeviceInfo> undocked, IEnumerable<DeviceInfo> docked)
    {
        var known = undocked.Select(d => d.InstanceId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var added = docked.Where(d => !known.Contains(d.InstanceId)).ToList();
        // A mouse or stick consists of several devices sharing one container.
        var peripherals = added.Where(d => HasOwnContainer(d) && Peripheral.Contains(d.Class))
            .Select(d => d.ContainerId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. added
            .Select(d => (Device: d, Fingerprint: DockFingerprint.From(d)))
            .Where(x => x.Fingerprint is not null)
            .Select(x => new DockCandidate(x.Fingerprint!, !Peripheral.Contains(x.Device.Class) && !peripherals.Contains(x.Device.ContainerId)))
            .DistinctBy(c => (c.Fingerprint.Bus, c.Fingerprint.HardwareId, c.Fingerprint.Serial))];
    }
}
