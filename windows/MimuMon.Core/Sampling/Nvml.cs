using System.Runtime.InteropServices;
using System.Text;
using MimuMon.Core.Models;

namespace MimuMon.Core.Sampling;

/// <summary>
/// Optional NVIDIA metrics via dynamic nvml.dll (no compile-time SDK dependency).
/// </summary>
internal static class Nvml
{
    private static readonly object Gate = new();
    private static bool _tried;
    private static bool _ok;
    private static IntPtr _lib;

    private delegate int NvmlInit();
    private delegate int NvmlShutdown();
    private delegate int NvmlDeviceGetCount(out uint count);
    private delegate int NvmlDeviceGetHandleByIndex(uint index, out IntPtr device);
    private delegate int NvmlDeviceGetName(IntPtr device, byte[] name, uint length);
    private delegate int NvmlDeviceGetUtilizationRates(IntPtr device, out NvmlUtilization utilization);
    private delegate int NvmlDeviceGetMemoryInfo(IntPtr device, out NvmlMemory memory);

    private static NvmlInit? _init;
    private static NvmlShutdown? _shutdown;
    private static NvmlDeviceGetCount? _getCount;
    private static NvmlDeviceGetHandleByIndex? _getHandle;
    private static NvmlDeviceGetName? _getName;
    private static NvmlDeviceGetUtilizationRates? _getUtil;
    private static NvmlDeviceGetMemoryInfo? _getMem;

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlUtilization
    {
        public uint Gpu;
        public uint Memory;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlMemory
    {
        public ulong Total;
        public ulong Free;
        public ulong Used;
    }

    public static IReadOnlyList<GpuInfo> TrySample()
    {
        if (!Ensure()) return Array.Empty<GpuInfo>();

        try
        {
            if (_getCount!(out var count) != 0 || count == 0) return Array.Empty<GpuInfo>();
            var list = new List<GpuInfo>((int)count);
            for (uint i = 0; i < count; i++)
            {
                if (_getHandle!(i, out var dev) != 0) continue;
                var nameBuf = new byte[96];
                var name = _getName!(dev, nameBuf, (uint)nameBuf.Length) == 0
                    ? Encoding.UTF8.GetString(nameBuf).TrimEnd('\0').Trim()
                    : $"NVIDIA GPU {i}";

                double? usage = null;
                if (_getUtil!(dev, out var util) == 0)
                    usage = util.Gpu;

                long? total = null;
                long? used = null;
                if (_getMem!(dev, out var mem) == 0)
                {
                    total = (long)mem.Total;
                    used = (long)mem.Used;
                }

                list.Add(new GpuInfo
                {
                    Name = name,
                    UsagePercent = usage,
                    VramTotalBytes = total,
                    VramUsedBytes = used
                });
            }

            return list;
        }
        catch
        {
            return Array.Empty<GpuInfo>();
        }
    }

    private static bool Ensure()
    {
        lock (Gate)
        {
            if (_tried) return _ok;
            _tried = true;

            foreach (var path in CandidatePaths())
            {
                if (!File.Exists(path)) continue;
                _lib = LoadLibrary(path);
                if (_lib == IntPtr.Zero) continue;

                _init = Get<NvmlInit>("nvmlInit_v2") ?? Get<NvmlInit>("nvmlInit");
                _shutdown = Get<NvmlShutdown>("nvmlShutdown");
                _getCount = Get<NvmlDeviceGetCount>("nvmlDeviceGetCount_v2") ?? Get<NvmlDeviceGetCount>("nvmlDeviceGetCount");
                _getHandle = Get<NvmlDeviceGetHandleByIndex>("nvmlDeviceGetHandleByIndex_v2")
                             ?? Get<NvmlDeviceGetHandleByIndex>("nvmlDeviceGetHandleByIndex");
                _getName = Get<NvmlDeviceGetName>("nvmlDeviceGetName");
                _getUtil = Get<NvmlDeviceGetUtilizationRates>("nvmlDeviceGetUtilizationRates");
                _getMem = Get<NvmlDeviceGetMemoryInfo>("nvmlDeviceGetMemoryInfo");

                if (_init is null || _getCount is null || _getHandle is null || _getName is null
                    || _getUtil is null || _getMem is null)
                {
                    FreeLibrary(_lib);
                    _lib = IntPtr.Zero;
                    continue;
                }

                if (_init() != 0)
                {
                    FreeLibrary(_lib);
                    _lib = IntPtr.Zero;
                    continue;
                }

                _ok = true;
                return true;
            }

            return false;
        }
    }

    private static IEnumerable<string> CandidatePaths()
    {
        yield return Path.Combine(Environment.SystemDirectory, "nvml.dll");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "NVIDIA Corporation", "NVSMI", "nvml.dll");
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrEmpty(pf86))
            yield return Path.Combine(pf86, "NVIDIA Corporation", "NVSMI", "nvml.dll");
    }

    private static T? Get<T>(string name) where T : Delegate
    {
        var p = GetProcAddress(_lib, name);
        return p == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<T>(p);
    }

    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadLibrary(string lpFileName);

    [DllImport("kernel32", SetLastError = true)]
    private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

    [DllImport("kernel32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FreeLibrary(IntPtr hModule);
}
