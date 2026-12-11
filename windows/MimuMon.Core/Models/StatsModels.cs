using System.Text.Json.Serialization;

namespace MimuMon.Core.Models;

public sealed class HealthResponse
{
    [JsonPropertyName("ok")]
    public bool Ok { get; init; } = true;

    [JsonPropertyName("version")]
    public string Version { get; init; } = AppInfo.Version;
}

public sealed class StatsSnapshot
{
    [JsonPropertyName("ts")]
    public long Ts { get; init; }

    [JsonPropertyName("host")]
    public HostInfo Host { get; init; } = new();

    [JsonPropertyName("cpu")]
    public CpuInfo Cpu { get; init; } = new();

    [JsonPropertyName("memory")]
    public MemoryInfo Memory { get; init; } = new();

    [JsonPropertyName("swap")]
    public SwapInfo Swap { get; init; } = new();

    [JsonPropertyName("gpu")]
    public IReadOnlyList<GpuInfo> Gpu { get; init; } = Array.Empty<GpuInfo>();

    [JsonPropertyName("disks")]
    public IReadOnlyList<DiskInfo> Disks { get; init; } = Array.Empty<DiskInfo>();

    [JsonPropertyName("network")]
    public NetworkInfo Network { get; init; } = new();
}

public sealed class HostInfo
{
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("os")]
    public string Os { get; init; } = "windows";

    [JsonPropertyName("arch")]
    public string Arch { get; init; } = "";
}

public sealed class CpuInfo
{
    [JsonPropertyName("usagePercent")]
    public double UsagePercent { get; init; }

    [JsonPropertyName("coresLogical")]
    public int CoresLogical { get; init; }

    [JsonPropertyName("coresPhysical")]
    public int CoresPhysical { get; init; }
}

public sealed class MemoryInfo
{
    [JsonPropertyName("totalBytes")]
    public long TotalBytes { get; init; }

    [JsonPropertyName("usedBytes")]
    public long UsedBytes { get; init; }

    [JsonPropertyName("availableBytes")]
    public long AvailableBytes { get; init; }

    [JsonPropertyName("usagePercent")]
    public double UsagePercent { get; init; }
}

public sealed class SwapInfo
{
    [JsonPropertyName("totalBytes")]
    public long TotalBytes { get; init; }

    [JsonPropertyName("usedBytes")]
    public long UsedBytes { get; init; }

    [JsonPropertyName("usagePercent")]
    public double UsagePercent { get; init; }
}

public sealed class GpuInfo
{
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("usagePercent")]
    public double? UsagePercent { get; init; }

    [JsonPropertyName("vramTotalBytes")]
    public long? VramTotalBytes { get; init; }

    [JsonPropertyName("vramUsedBytes")]
    public long? VramUsedBytes { get; init; }
}

public sealed class DiskInfo
{
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("totalBytes")]
    public long TotalBytes { get; init; }

    [JsonPropertyName("usedBytes")]
    public long UsedBytes { get; init; }

    [JsonPropertyName("usagePercent")]
    public double UsagePercent { get; init; }

    [JsonPropertyName("bytesReadPerSec")]
    public double BytesReadPerSec { get; init; }

    [JsonPropertyName("bytesWritePerSec")]
    public double BytesWritePerSec { get; init; }
}

public sealed class NetworkInfo
{
    [JsonPropertyName("bytesRecvPerSec")]
    public double BytesRecvPerSec { get; init; }

    [JsonPropertyName("bytesSentPerSec")]
    public double BytesSentPerSec { get; init; }

    [JsonPropertyName("interfaces")]
    public IReadOnlyList<NetworkInterfaceInfo> Interfaces { get; init; } = Array.Empty<NetworkInterfaceInfo>();
}

public sealed class NetworkInterfaceInfo
{
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("bytesRecvPerSec")]
    public double BytesRecvPerSec { get; init; }

    [JsonPropertyName("bytesSentPerSec")]
    public double BytesSentPerSec { get; init; }
}

public static class AppInfo
{
    public const string Version = "1.0.0";
    public const string ServiceName = "MimuMon";
    public const string DisplayName = "mimu-mon Resource Monitor";
}
