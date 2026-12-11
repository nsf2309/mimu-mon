using MimuMon.Core.Models;

namespace MimuMon.Core.Sampling;

/// <summary>
/// GPU discovery + enrichment.
/// Names from display-class registry (PCI only). NVIDIA util/VRAM from NVML when present.
/// Other adapters: PDH GPU Engine / Adapter Memory. Sorted discrete-first for gpu[0].
/// </summary>
internal sealed class GpuSampler
{
    private readonly PdhCounters _pdh;
    private readonly HashSet<string> _nvmlUsed = new(StringComparer.OrdinalIgnoreCase);

    public GpuSampler(PdhCounters pdh) => _pdh = pdh;

    public IReadOnlyList<GpuInfo> Sample()
    {
        var registry = ReadPciAdapters();
        var nvml = Nvml.TrySample();
        var pdh = _pdh.SampleGpuByPhys();
        _nvmlUsed.Clear();

        var merged = new List<GpuInfo>(registry.Count);
        for (var i = 0; i < registry.Count; i++)
        {
            var reg = registry[i];
            pdh.TryGetValue(i, out var metrics);

            if (IsNvidiaName(reg.Name) && TryMatchNvml(nvml, reg) is { } n)
            {
                // Take the higher of NVML vs PDH-max so a quiet NVML sample doesn't stick at 0
                // when Task Manager already shows engine activity.
                var usage = MaxNullable(n.UsagePercent, metrics.Usage);
                var vramUsed = n.VramUsedBytes ?? metrics.DedicatedUsed;
                merged.Add(new GpuInfo
                {
                    Name = n.Name,
                    UsagePercent = usage,
                    VramTotalBytes = n.VramTotalBytes ?? reg.VramTotalBytes,
                    VramUsedBytes = vramUsed
                });
                continue;
            }

            merged.Add(new GpuInfo
            {
                Name = reg.Name,
                UsagePercent = metrics.Usage,
                VramTotalBytes = reg.VramTotalBytes,
                VramUsedBytes = metrics.DedicatedUsed
            });
        }

        // Any NVML devices not matched to registry (rare) — append.
        foreach (var n in nvml)
        {
            if (_nvmlUsed.Contains(n.Name)) continue;
            if (merged.Any(m => NamesLooselyEqual(m.Name, n.Name))) continue;
            merged.Add(n);
        }

        if (merged.Count == 0)
            return nvml.Count > 0 ? nvml : registry;

        return merged
            .OrderByDescending(Score)
            .ThenByDescending(g => g.VramTotalBytes ?? 0)
            .ToList();
    }

    private GpuInfo? TryMatchNvml(IReadOnlyList<GpuInfo> nvml, GpuInfo registry)
    {
        GpuInfo? Pick(GpuInfo n)
        {
            _nvmlUsed.Add(n.Name);
            return new GpuInfo
            {
                Name = string.IsNullOrWhiteSpace(n.Name) ? registry.Name : n.Name,
                UsagePercent = n.UsagePercent,
                VramTotalBytes = n.VramTotalBytes ?? registry.VramTotalBytes,
                VramUsedBytes = n.VramUsedBytes
            };
        }

        foreach (var n in nvml)
        {
            if (_nvmlUsed.Contains(n.Name)) continue;
            if (NamesLooselyEqual(registry.Name, n.Name))
                return Pick(n);
        }

        var leftover = nvml.FirstOrDefault(x => !_nvmlUsed.Contains(x.Name));
        return leftover is null ? null : Pick(leftover);
    }

    private static double? MaxNullable(double? a, double? b)
    {
        if (a is null) return b;
        if (b is null) return a;
        return Math.Max(a.Value, b.Value);
    }

    private static bool NamesLooselyEqual(string a, string b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        if (a.Contains(b, StringComparison.OrdinalIgnoreCase) || b.Contains(a, StringComparison.OrdinalIgnoreCase))
            return true;
        // "NVIDIA GeForce RTX 3090" vs "GeForce RTX 3090"
        var na = Normalize(a);
        var nb = Normalize(b);
        return na.Contains(nb, StringComparison.OrdinalIgnoreCase) || nb.Contains(na, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string s) =>
        s.Replace("NVIDIA", "", StringComparison.OrdinalIgnoreCase).Trim();

    private static bool IsNvidiaName(string name) =>
        name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)
        || name.Contains("GeForce", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Quadro", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Tesla", StringComparison.OrdinalIgnoreCase)
        || name.Contains("RTX ", StringComparison.OrdinalIgnoreCase)
        || name.Contains("GTX ", StringComparison.OrdinalIgnoreCase);

    private static int Score(GpuInfo g)
    {
        var name = g.Name;
        var score = 0;
        if (IsNvidiaName(name)) score += 300;
        if (name.Contains("AMD", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Radeon", StringComparison.OrdinalIgnoreCase))
            score += 250;
        if (name.Contains("Intel", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Arc", StringComparison.OrdinalIgnoreCase))
            score += 100;
        if (g.UsagePercent is not null) score += 20;
        if (g.VramUsedBytes is not null) score += 10;
        if (g.VramTotalBytes is > 2L * 1024 * 1024 * 1024) score += 30;
        return score;
    }

    private static List<GpuInfo> ReadPciAdapters()
    {
        var list = new List<GpuInfo>();
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (key is null) return list;

            foreach (var subName in key.GetSubKeyNames().OrderBy(s => s, StringComparer.Ordinal))
            {
                if (subName.Length == 0 || !char.IsDigit(subName[0])) continue;
                using var sub = key.OpenSubKey(subName);
                if (sub is null) continue;

                var name = sub.GetValue("DriverDesc") as string;
                if (string.IsNullOrWhiteSpace(name)) continue;
                if (IsVirtualDisplay(name)) continue;

                var matching = (sub.GetValue("MatchingDeviceId") as string) ?? "";
                if (!matching.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase)
                    && !matching.StartsWith("pci\\", StringComparison.OrdinalIgnoreCase))
                    continue;

                list.Add(new GpuInfo
                {
                    Name = name.Trim(),
                    UsagePercent = null,
                    VramTotalBytes = ReadVram(sub),
                    VramUsedBytes = null
                });
            }
        }
        catch
        {
            // ignore
        }

        return list;
    }

    private static long? ReadVram(Microsoft.Win32.RegistryKey sub)
    {
        switch (sub.GetValue("HardwareInformation.qwMemorySize"))
        {
            case long qw when qw > 0:
                return qw;
            case int i when i > 0:
                return i;
            case byte[] bytes when bytes.Length >= 8:
                var v = BitConverter.ToInt64(bytes, 0);
                return v > 0 ? v : null;
        }

        switch (sub.GetValue("HardwareInformation.MemorySize"))
        {
            case int mem when mem > 0:
                return mem;
            case byte[] memBytes when memBytes.Length >= 4:
                var v = BitConverter.ToUInt32(memBytes, 0);
                return v > 0 ? v : null;
        }

        return null;
    }

    private static bool IsVirtualDisplay(string name)
    {
        string[] skip =
        [
            "Microsoft Basic Render",
            "Remote Desktop",
            "DisplayLink",
            "OrayIdd",
            "Parsec",
            "Virtual Display",
            "Indirect Display",
            "TeamViewer",
            "Sunshine"
        ];
        return skip.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase));
    }
}
