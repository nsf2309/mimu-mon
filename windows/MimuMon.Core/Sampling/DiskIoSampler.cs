using System.Runtime.InteropServices;

namespace MimuMon.Core.Sampling;

/// <summary>
/// Per-volume read/write rates via IOCTL_DISK_PERFORMANCE cumulative counters (locale-independent).
/// Falls back to English PDH LogicalDisk counters when IOCTL is unavailable.
/// </summary>
internal sealed class DiskIoSampler : IDisposable
{
    private readonly Dictionary<string, (long Read, long Write, long Ticks)> _prev = new(StringComparer.OrdinalIgnoreCase);
    private readonly PdhEnglishQuery? _pdh;
    private readonly Dictionary<string, IntPtr> _pdhRead = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IntPtr> _pdhWrite = new(StringComparer.OrdinalIgnoreCase);
    private bool _pdhPrimed;

    public DiskIoSampler()
    {
        try { _pdh = new PdhEnglishQuery(); }
        catch { _pdh = null; }
    }

    public Dictionary<string, (double Read, double Write)> Sample(IEnumerable<string> driveNames)
    {
        var result = new Dictionary<string, (double Read, double Write)>(StringComparer.OrdinalIgnoreCase);
        var now = Environment.TickCount64;

        foreach (var drive in driveNames)
        {
            var instance = drive.TrimEnd('\\');
            if (TryIoctl(instance, out var readBytes, out var writeBytes))
            {
                result[drive] = RateFromDelta(drive, readBytes, writeBytes, now);
                continue;
            }

            if (TryPdh(drive, instance, out var readRate, out var writeRate))
            {
                result[drive] = (readRate, writeRate);
            }
        }

        _pdhPrimed = true;
        return result;
    }

    private (double Read, double Write) RateFromDelta(string key, long readBytes, long writeBytes, long now)
    {
        double readRate = 0, writeRate = 0;
        if (_prev.TryGetValue(key, out var prev))
        {
            var dt = (now - prev.Ticks) / 1000.0;
            if (dt > 0)
            {
                readRate = Math.Max(0, (readBytes - prev.Read) / dt);
                writeRate = Math.Max(0, (writeBytes - prev.Write) / dt);
            }
        }

        _prev[key] = (readBytes, writeBytes, now);
        return (readRate, writeRate);
    }

    private bool TryIoctl(string instance, out long readBytes, out long writeBytes)
    {
        readBytes = 0;
        writeBytes = 0;
        var path = @"\\.\" + instance.TrimEnd('\\');
        var handle = CreateFile(
            path,
            0,
            FileShare.ReadWrite,
            IntPtr.Zero,
            FileMode.Open,
            0,
            IntPtr.Zero);
        if (handle == IntPtr.Zero || handle == new IntPtr(-1))
            return false;

        try
        {
            var perf = new DISK_PERFORMANCE();
            var size = Marshal.SizeOf<DISK_PERFORMANCE>();
            if (!DeviceIoControl(handle, IOCTL_DISK_PERFORMANCE, IntPtr.Zero, 0, out perf, size, out _, IntPtr.Zero))
                return false;

            readBytes = perf.BytesRead;
            writeBytes = perf.BytesWritten;
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private bool TryPdh(string driveKey, string instance, out double readRate, out double writeRate)
    {
        readRate = 0;
        writeRate = 0;
        if (_pdh is null) return false;

        try
        {
            if (!_pdhRead.ContainsKey(driveKey))
            {
                var readPath = $@"\LogicalDisk({instance})\Disk Read Bytes/sec";
                var writePath = $@"\LogicalDisk({instance})\Disk Write Bytes/sec";
                if (!_pdh.AddEnglishCounter(readPath, out var readCounter)) return false;
                if (!_pdh.AddEnglishCounter(writePath, out var writeCounter)) return false;
                _pdhRead[driveKey] = readCounter;
                _pdhWrite[driveKey] = writeCounter;
                _pdh.Collect(); // prime
            }

            _pdh.Collect();
            if (!_pdhPrimed) return true; // primed this round; values next sample

            if (_pdh.TryGetValue(_pdhRead[driveKey], out readRate)
                && _pdh.TryGetValue(_pdhWrite[driveKey], out writeRate))
            {
                readRate = Math.Max(0, readRate);
                writeRate = Math.Max(0, writeRate);
                return true;
            }
        }
        catch
        {
            // ignore
        }

        return false;
    }

    public void Dispose() => _pdh?.Dispose();

    private const uint IOCTL_DISK_PERFORMANCE = 0x00070020;

    [StructLayout(LayoutKind.Sequential)]
    private struct DISK_PERFORMANCE
    {
        public long BytesRead;
        public long BytesWritten;
        public long ReadTime;
        public long WriteTime;
        public long IdleTime;
        public uint ReadCount;
        public uint WriteCount;
        public uint QueueDepth;
        public uint SplitCount;
        public long QueryTime;
        public uint StorageDeviceNumber;
        public short StorageManagerName0;
        public short StorageManagerName1;
        public short StorageManagerName2;
        public short StorageManagerName3;
        public short StorageManagerName4;
        public short StorageManagerName5;
        public short StorageManagerName6;
        public short StorageManagerName7;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFile(
        string lpFileName,
        uint dwDesiredAccess,
        FileShare dwShareMode,
        IntPtr lpSecurityAttributes,
        FileMode dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        IntPtr hDevice,
        uint dwIoControlCode,
        IntPtr lpInBuffer,
        int nInBufferSize,
        out DISK_PERFORMANCE lpOutBuffer,
        int nOutBufferSize,
        out int lpBytesReturned,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);
}
