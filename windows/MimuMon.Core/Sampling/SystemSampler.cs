using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using MimuMon.Core.Models;

namespace MimuMon.Core.Sampling;

public sealed class SystemSampler : IDisposable
{
    private readonly object _lock = new();
    private readonly PdhCounters _pdh = new();
    private readonly DiskIoSampler _diskIo = new();
    private readonly GpuSampler _gpu;
    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private bool _cpuPrimed;
    private Dictionary<string, (long Recv, long Sent, long Ticks)> _prevNet = new();

    public SystemSampler()
    {
        _gpu = new GpuSampler(_pdh);
    }

    public StatsSnapshot Sample()
    {
        lock (_lock)
        {
            return new StatsSnapshot
            {
                Ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                Host = SampleHost(),
                Cpu = SampleCpu(),
                Memory = SampleMemory(out var swap),
                Swap = swap,
                Gpu = _gpu.Sample(),
                Disks = SampleDisks(),
                Network = SampleNetwork()
            };
        }
    }

    private static HostInfo SampleHost()
    {
        NativeMethods.GetSystemInfo(out var info);
        var arch = info.ProcessorArchitecture switch
        {
            NativeMethods.PROCESSOR_ARCHITECTURE_AMD64 => "x64",
            NativeMethods.PROCESSOR_ARCHITECTURE_ARM64 => "arm64",
            NativeMethods.PROCESSOR_ARCHITECTURE_INTEL => "x86",
            _ => RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()
        };

        return new HostInfo
        {
            Name = Environment.MachineName,
            Os = "windows",
            Arch = arch
        };
    }

    private CpuInfo SampleCpu()
    {
        var logical = Environment.ProcessorCount;
        var physical = EstimatePhysicalCores(logical);

        if (!NativeMethods.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            return new CpuInfo { UsagePercent = 0, CoresLogical = logical, CoresPhysical = physical };
        }

        var idleT = idle.ToUInt64();
        var kernelT = kernel.ToUInt64();
        var userT = user.ToUInt64();

        double usage = 0;
        if (_cpuPrimed)
        {
            var idleDelta = idleT - _prevIdle;
            var totalDelta = (kernelT - _prevKernel) + (userT - _prevUser);
            if (totalDelta > 0)
            {
                usage = 100.0 * (1.0 - (double)idleDelta / totalDelta);
                usage = Math.Clamp(usage, 0, 100);
            }
        }

        _prevIdle = idleT;
        _prevKernel = kernelT;
        _prevUser = userT;
        _cpuPrimed = true;

        return new CpuInfo
        {
            UsagePercent = Math.Round(usage, 1),
            CoresLogical = logical,
            CoresPhysical = physical
        };
    }

    private static int EstimatePhysicalCores(int logical)
    {
        if (logical >= 4 && logical % 2 == 0) return logical / 2;
        return logical;
    }

    private static MemoryInfo SampleMemory(out SwapInfo swap)
    {
        var status = new NativeMethods.MEMORYSTATUSEX
        {
            DwLength = (uint)Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>()
        };

        if (!NativeMethods.GlobalMemoryStatusEx(ref status))
        {
            swap = new SwapInfo();
            return new MemoryInfo();
        }

        var total = (long)status.UllTotalPhys;
        var available = (long)status.UllAvailPhys;
        var used = Math.Max(0, total - available);
        var usage = total > 0 ? Math.Round(100.0 * used / total, 1) : 0;

        var pageTotal = (long)status.UllTotalPageFile;
        var pageAvail = (long)status.UllAvailPageFile;
        var swapTotal = Math.Max(0, pageTotal - total);
        var swapAvail = Math.Max(0, pageAvail - available);
        var swapUsed = Math.Max(0, swapTotal - swapAvail);
        var swapUsage = swapTotal > 0 ? Math.Round(100.0 * swapUsed / swapTotal, 1) : 0;

        swap = new SwapInfo
        {
            TotalBytes = swapTotal,
            UsedBytes = swapUsed,
            UsagePercent = swapUsage
        };

        return new MemoryInfo
        {
            TotalBytes = total,
            UsedBytes = used,
            AvailableBytes = available,
            UsagePercent = usage
        };
    }

    private IReadOnlyList<DiskInfo> SampleDisks()
    {
        var drives = new List<DriveInfo>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.IsReady && drive.DriveType == DriveType.Fixed)
                    drives.Add(drive);
            }
            catch
            {
                // skip
            }
        }

        var rates = _diskIo.Sample(drives.Select(d => d.Name));
        var list = new List<DiskInfo>(drives.Count);
        foreach (var drive in drives)
        {
            try
            {
                var total = drive.TotalSize;
                var free = drive.TotalFreeSpace;
                var used = Math.Max(0, total - free);
                var usage = total > 0 ? Math.Round(100.0 * used / total, 1) : 0;
                rates.TryGetValue(drive.Name, out var rw);
                list.Add(new DiskInfo
                {
                    Name = drive.Name,
                    TotalBytes = total,
                    UsedBytes = used,
                    UsagePercent = usage,
                    BytesReadPerSec = Math.Round(rw.Read, 0),
                    BytesWritePerSec = Math.Round(rw.Write, 0)
                });
            }
            catch
            {
                // skip inaccessible volumes
            }
        }

        return list;
    }

    private NetworkInfo SampleNetwork()
    {
        var now = Environment.TickCount64;
        var interfaces = new List<NetworkInterfaceInfo>();
        double totalRecv = 0;
        double totalSent = 0;
        var next = new Dictionary<string, (long Recv, long Sent, long Ticks)>();

        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            try
            {
                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    continue;
                if (nic.OperationalStatus != OperationalStatus.Up) continue;

                var stats = nic.GetIPv4Statistics();
                var recv = stats.BytesReceived;
                var sent = stats.BytesSent;
                next[nic.Id] = (recv, sent, now);

                double recvRate = 0;
                double sentRate = 0;
                if (_prevNet.TryGetValue(nic.Id, out var prev))
                {
                    var dt = (now - prev.Ticks) / 1000.0;
                    if (dt > 0)
                    {
                        recvRate = Math.Max(0, (recv - prev.Recv) / dt);
                        sentRate = Math.Max(0, (sent - prev.Sent) / dt);
                    }
                }

                interfaces.Add(new NetworkInterfaceInfo
                {
                    Name = nic.Name,
                    BytesRecvPerSec = Math.Round(recvRate, 0),
                    BytesSentPerSec = Math.Round(sentRate, 0)
                });
                totalRecv += recvRate;
                totalSent += sentRate;
            }
            catch
            {
                // skip
            }
        }

        _prevNet = next;
        return new NetworkInfo
        {
            BytesRecvPerSec = Math.Round(totalRecv, 0),
            BytesSentPerSec = Math.Round(totalSent, 0),
            Interfaces = interfaces
        };
    }

    public void Dispose()
    {
        _pdh.Dispose();
        _diskIo.Dispose();
    }
}
