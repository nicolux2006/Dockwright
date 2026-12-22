using System.Text.RegularExpressions;

namespace Dockwright.Core.DockWake;

public enum DockConfidence { Uncertain, Certain }

public sealed record DockFinding(DockConfidence Confidence, string Name, List<DockFingerprint> Devices)
{
    public DockProfile ToProfile(DockOrigin origin) => new() { Id = Guid.NewGuid().ToString("N"), Name = Name, Origin = origin, Devices = Devices };
}

/// <summary>
/// Recognizes docks by their structure: an external hub tree or USB4 device with functions a dock
/// has built in. See docs/decisions.md for the scoring.
/// </summary>
public static partial class DockDetector
{
    const int CertainScore = 5;
    const string DisplayLink = "17E9", IntelThunderbolt = "8087";

    // Only supports other evidence, never decides alone. HP, Lenovo, Dell, CalDigit, Kensington, Microsoft, Belkin, StarTech, Anker.
    static readonly HashSet<string> DockVendors = ["03F0", "17EF", "413C", "2188", "047D", "045E", "050D", "14B0", "291A"];
    // Codecs soldered into docks; headsets carry the vendor id of their brand.
    static readonly HashSet<string> CodecVendors = ["0BDA", "0572", "06CB"];

    /// <summary>An external tree, possibly spread over several USB controllers.</summary>
    sealed class Cluster
    {
        public readonly List<DeviceInfo> Devices = [], Roots = [];
    }

    public static IReadOnlyList<DockFinding> Analyze(IReadOnlyCollection<DeviceInfo> devices)
    {
        var byId = new Dictionary<string, DeviceInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in devices) byId[d.InstanceId] = d;

        var clusters = new Dictionary<string, Cluster>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in devices)
        {
            if (ExternalRoot(d, byId) is not { } root) continue;
            if (!clusters.TryGetValue(root.InstanceId, out var cluster)) clusters[root.InstanceId] = cluster = new() { Roots = { root } };
            cluster.Devices.Add(d);
        }
        // Windows shows USB4 routers as built in and without USB children; they join a hub tree below.
        var routers = devices.Where(IsExternalRouter).ToList();
        // Network chips of Thunderbolt 3 docks sit on PCI; so do WLAN cards that some laptops report as removable.
        var pciNetwork = devices.Where(d => clusters.Values.Any(c => c.Devices.Exists(h => Vendor(h) == IntelThunderbolt)) && d.Removable && Is(d, "Net") && d.InstanceId.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase)).ToList();

        var trees = Merge([.. clusters.Values.Where(c => c.Devices.Exists(IsHub))]);
        // Other USB4 devices such as disks do not turn an unrelated hub into a dock.
        var thunderbolt = routers.Count + pciNetwork.Count > 0
            ? trees.Where(t => t.Devices.Exists(d => Vendor(d) == IntelThunderbolt || Is(d, "Net"))).OrderByDescending(t => t.Devices.Exists(d => Vendor(d) == IntelThunderbolt)).FirstOrDefault()
            : null;
        thunderbolt?.Devices.AddRange([.. routers, .. pciNetwork]);

        return [.. trees.Select(t => Judge(t, byId, t == thunderbolt)).OfType<DockFinding>()];
    }

    static DockFinding? Judge(Cluster tree, Dictionary<string, DeviceInfo> byId, bool thunderbolt)
    {
        var peripherals = tree.Devices.Where(d => DockLearning.IsPeripheral(d) && DockLearning.HasOwnContainer(d) && !IsBuiltInAudio(d, tree))
            .Select(d => d.ContainerId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var own = tree.Devices.Where(d => !DockLearning.HasOwnContainer(d) || !peripherals.Contains(d.ContainerId)).ToList();

        var network = own.Where(d => Is(d, "Net")).ToList();
        var audio = own.Where(d => IsBuiltInAudio(d, tree)).ToList();
        var displayLink = own.Where(d => Vendor(d) == DisplayLink).ToList();
        var named = own.Where(d => !IsHub(d) && DockWord().IsMatch(d.BusName ?? "")).ToList();
        var monitor = own.Exists(d => !IsHub(d) && MonitorWord().IsMatch(d.BusName ?? ""));

        var score = (network.Count > 0 ? 2 : 0) + (audio.Count > 0 ? 3 : 0) + (displayLink.Count > 0 ? 3 : 0) + (named.Count > 0 ? 3 : 0)
            + (thunderbolt ? 3 : 0) + (monitor ? 1 : 0);
        if (score == 0) return null;
        if (tree.Devices.Exists(d => DockVendors.Contains(Vendor(d)))) score++;
        // A monitor with hub, network and audio looks like a dock but usually just sits on the desk.
        var certain = score >= CertainScore && (network.Count > 0 || displayLink.Count > 0) && (!monitor || named.Count > 0);

        // Hubs on the way to a built-in function belong to the dock, a hub plugged into it does not.
        DeviceInfo[] functions = [.. network, .. audio, .. displayLink, .. named];
        var builtIn = new HashSet<DeviceInfo>([.. functions, .. tree.Roots, .. tree.Devices.Where(IsExternalRouter)]);
        foreach (var f in functions)
            for (var p = Parent(f, byId); p is not null && tree.Devices.Contains(p) && builtIn.Add(p); p = Parent(p, byId)) { }
        var containers = builtIn.Where(d => IsHub(d) && DockLearning.HasOwnContainer(d)).Select(d => d.ContainerId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        builtIn.UnionWith(tree.Devices.Where(d => IsHub(d) && containers.Contains(d.ContainerId)));

        var fingerprints = builtIn.Select(DockFingerprint.From).OfType<DockFingerprint>().DistinctBy(f => (f.Bus, f.HardwareId, f.Serial)).ToList();
        return fingerprints.Count == 0 ? null : new(certain ? DockConfidence.Certain : DockConfidence.Uncertain, NameOf(tree, named, displayLink), fingerprints);
    }

    static string NameOf(Cluster tree, List<DeviceInfo> named, List<DeviceInfo> displayLink)
    {
        // The control device carries the product name, audio and network parts only add to it.
        var control = named.OrderBy(d => Is(d, "Net") || Is(d, "MEDIA")).ThenBy(d => d.InstanceId.Contains("&MI_")).Concat(displayLink).FirstOrDefault();
        if (control?.BusName is { Length: > 0 } name) return name.Trim();
        // "USB4-Router (1.0), Vendor – Model"
        if (tree.Devices.Find(IsExternalRouter)?.Name.Split(", ", 2) is [_, var router]) return router.Trim();
        return tree.Roots.Select(r => r.BusName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "USB dock";
    }

    /// <summary>The topmost removable device above, or null for parts of the laptop.</summary>
    static DeviceInfo? ExternalRoot(DeviceInfo d, Dictionary<string, DeviceInfo> byId)
    {
        DeviceInfo? root = null;
        var steps = 0;
        for (var p = d; p is not null && steps++ < 32; p = Parent(p, byId))
            if (p.Removable && p.InstanceId.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase)) root = p;
        return root;
    }

    /// <summary>USB 2 and USB 3 halves of one hub hang on different controllers but share a container.</summary>
    static List<Cluster> Merge(List<Cluster> clusters)
    {
        for (var i = 0; i < clusters.Count; i++)
            for (var j = clusters.Count - 1; j > i; j--)
            {
                var containers = HubContainers(clusters[i]);
                if (!containers.Overlaps(HubContainers(clusters[j]))) continue;
                clusters[i].Devices.AddRange(clusters[j].Devices);
                clusters[i].Roots.AddRange(clusters[j].Roots);
                clusters.RemoveAt(j);
                j = clusters.Count;
            }
        return clusters;
    }

    static HashSet<string?> HubContainers(Cluster c)
        => c.Devices.Where(d => IsHub(d) && DockLearning.HasOwnContainer(d)).Select(d => d.ContainerId).ToHashSet(StringComparer.OrdinalIgnoreCase);

    static bool IsBuiltInAudio(DeviceInfo d, Cluster tree)
        => Is(d, "MEDIA") && (CodecVendors.Contains(Vendor(d)) || DockWord().IsMatch(d.BusName ?? "") || tree.Devices.Exists(h => IsHub(h) && DockVendors.Contains(Vendor(h)) && Vendor(h) == Vendor(d)));

    static DeviceInfo? Parent(DeviceInfo d, Dictionary<string, DeviceInfo> byId) => d.ParentId is { } p ? byId.GetValueOrDefault(p) : null;
    static bool IsHub(DeviceInfo d) => d.Service?.StartsWith("usbhub", StringComparison.OrdinalIgnoreCase) == true;
    static bool IsExternalRouter(DeviceInfo d) => d.InstanceId.StartsWith(@"USB4\VID_", StringComparison.OrdinalIgnoreCase);
    static bool Is(DeviceInfo d, string cls) => cls.Equals(d.Class, StringComparison.OrdinalIgnoreCase);

    static string Vendor(DeviceInfo d)
    {
        var i = d.InstanceId.IndexOf("VID_", StringComparison.OrdinalIgnoreCase);
        return i >= 0 && d.InstanceId.Length >= i + 8 ? d.InstanceId.Substring(i + 4, 4).ToUpperInvariant() : "";
    }

    [GeneratedRegex(@"\bdock(ing)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DockWord();
    [GeneratedRegex(@"\b(monitor|display)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MonitorWord();
}

/// <summary>Rules for the list of known docks.</summary>
public static class DockBook
{
    /// <summary>
    /// The first detected dock that is not on the list yet. One that was undecided counts as new
    /// again when it has become certain.
    /// </summary>
    public static DockFinding? NewFinding(IReadOnlyCollection<DockProfile> known, IReadOnlyCollection<DeviceInfo> devices)
        => DockDetector.Analyze(devices)
            .Where(f => !known.Any(k => DockMatcher.Same(k.Devices, f.Devices) && !(k.Origin == DockOrigin.Undecided && f.Confidence == DockConfidence.Certain)))
            .OrderByDescending(f => f.Confidence).FirstOrDefault();

    public static DockProfile Add(List<DockProfile> known, DockFinding finding)
    {
        var dock = finding.ToProfile(finding.Confidence == DockConfidence.Certain ? DockOrigin.Automatic : DockOrigin.Undecided);
        known.RemoveAll(k => k.Origin == DockOrigin.Undecided && DockMatcher.Same(k.Devices, dock.Devices));
        known.Add(dock);
        return dock;
    }

    /// <summary>What the user teaches replaces earlier detections and rejections of the same dock.</summary>
    public static void AddLearned(List<DockProfile> known, DockProfile dock)
    {
        known.RemoveAll(k => k.Origin != DockOrigin.Learned && DockMatcher.Same(k.Devices, dock.Devices));
        known.Add(dock);
    }
}
