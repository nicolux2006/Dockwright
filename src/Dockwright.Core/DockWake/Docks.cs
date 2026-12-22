namespace Dockwright.Core.DockWake;

/// <summary>A present PnP device.</summary>
public sealed record DeviceInfo(string InstanceId, string Class, string Name, string? ContainerId,
    string? ParentId = null, bool Removable = false, string? BusName = null, string? Service = null);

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

public enum DockOrigin
{
    Learned,
    /// <summary>Recognized with certainty.</summary>
    Automatic,
    /// <summary>The user said yes.</summary>
    Confirmed,
    /// <summary>Might be a dock; the user was asked and has not answered yet. Never triggers anything.</summary>
    Undecided,
    /// <summary>The user said no.</summary>
    Rejected,
}

public sealed record DockProfile
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public DockOrigin Origin { get; set; }
    public List<DockFingerprint> Devices { get; set; } = [];
}

public static class DockMatcher
{
    /// <summary>
    /// The enabled dock with the largest share of present devices, at least half of them. What the
    /// user rejected never counts; learned and confirmed docks win over detected ones.
    /// </summary>
    public static DockProfile? Find(IEnumerable<DockProfile> docks, IEnumerable<DeviceInfo> present)
    {
        var fingerprints = present.Select(DockFingerprint.From).OfType<DockFingerprint>().ToList();
        var matches = docks.Where(d => d.Devices.Count > 0)
            .Select(d => (Dock: d, Share: Share(d.Devices, fingerprints)))
            .Where(x => x.Share >= 0.5).ToList();
        var rejected = matches.Where(x => x.Dock.Origin == DockOrigin.Rejected).Select(x => x.Dock).ToList();
        return matches
            .Where(x => x.Dock.Enabled && x.Dock.Origin is not (DockOrigin.Rejected or DockOrigin.Undecided))
            .Where(x => !rejected.Exists(r => Same(r.Devices, x.Dock.Devices)))
            .OrderBy(x => x.Dock.Origin == DockOrigin.Automatic)
            .ThenByDescending(x => x.Share)
            .Select(x => x.Dock)
            .FirstOrDefault();
    }

    /// <summary>Two device lists describe the same dock if they mostly overlap in both directions.</summary>
    internal static bool Same(List<DockFingerprint> a, List<DockFingerprint> b) => a.Count > 0 && b.Count > 0 && Share(a, b) >= 0.5 && Share(b, a) >= 0.5;

    static double Share(List<DockFingerprint> wanted, List<DockFingerprint> present)
        => wanted.Count(w => present.Exists(w.Matches)) / (double)wanted.Count;
}

/// <param name="Suggested">Looks built into the dock; others are offered but not preselected.</param>
public sealed record DockCandidate(DockFingerprint Fingerprint, bool Suggested);

public static class DockLearning
{
    static readonly HashSet<string> Peripheral = new(StringComparer.OrdinalIgnoreCase)
        { "Mouse", "Keyboard", "DiskDrive", "Monitor", "Camera", "Image", "MEDIA", "AudioEndpoint", "Printer", "WPD", "Bluetooth", "SmartCardReader" };

    internal static bool IsPeripheral(DeviceInfo d) => Peripheral.Contains(d.Class);

    // Everything Windows considers part of the computer shares one pseudo container.
    internal static bool HasOwnContainer(DeviceInfo d)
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
