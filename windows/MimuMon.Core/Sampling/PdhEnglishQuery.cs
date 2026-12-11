using System.Runtime.InteropServices;
using System.Text;

namespace MimuMon.Core.Sampling;

/// <summary>
/// Locale-independent PDH helper using PdhAddEnglishCounterW.
/// </summary>
internal sealed class PdhEnglishQuery : IDisposable
{
    private readonly IntPtr _query;
    private bool _disposed;

    public PdhEnglishQuery()
    {
        var status = PdhOpenQuery(IntPtr.Zero, IntPtr.Zero, out _query);
        if (status != 0)
            throw new InvalidOperationException($"PdhOpenQuery failed: 0x{status:X8}");
    }

    public bool AddEnglishCounter(string englishPath, out IntPtr counter)
    {
        counter = IntPtr.Zero;
        var status = PdhAddEnglishCounter(_query, englishPath, IntPtr.Zero, out counter);
        return status == 0 && counter != IntPtr.Zero;
    }

    public void Collect() => PdhCollectQueryData(_query);

    public bool TryGetValue(IntPtr counter, out double value)
    {
        value = 0;
        var fmt = new PDH_FMT_COUNTERVALUE();
        var status = PdhGetFormattedCounterValue(counter, PDH_FMT_DOUBLE, IntPtr.Zero, ref fmt);
        if (status != 0) return false;
        value = fmt.DoubleValue;
        return true;
    }

    /// <summary>
    /// Expand a wildcard English counter path into concrete instance paths.
    /// </summary>
    public static string[] ExpandEnglishWildcards(string englishPath)
    {
        var size = 0u;
        var status = PdhExpandWildCardPathW(null, englishPath, null, ref size, 0);
        // PDH_MORE_DATA = 0x800007D2
        if (status != 0 && status != unchecked((uint)0x800007D2) && size == 0)
            return [];

        var buffer = new char[Math.Max(size, 256)];
        size = (uint)buffer.Length;
        status = PdhExpandWildCardPathW(null, englishPath, buffer, ref size, 0);
        if (status != 0)
            return [];

        var list = new List<string>();
        var start = 0;
        for (var i = 0; i < buffer.Length; i++)
        {
            if (buffer[i] != '\0') continue;
            if (i == start) break;
            list.Add(new string(buffer, start, i - start));
            start = i + 1;
        }

        return list.ToArray();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_query != IntPtr.Zero)
            PdhCloseQuery(_query);
    }

    private const uint PDH_FMT_DOUBLE = 0x00000200;

    // PDH_FMT_COUNTERVALUE: DWORD CStatus + union; double sits at offset 8 on x64.
    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct PDH_FMT_COUNTERVALUE
    {
        [FieldOffset(0)] public uint CStatus;
        [FieldOffset(8)] public double DoubleValue;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(IntPtr szDataSource, IntPtr dwUserData, out IntPtr phQuery);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr hQuery);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr hCounter, uint dwFormat, IntPtr lpdwType, ref PDH_FMT_COUNTERVALUE pValue);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr hQuery);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhExpandWildCardPathW(
        string? szDataSource,
        string szWildCardPath,
        [Out] char[]? mszExpandedPathList,
        ref uint pcchPathListLength,
        uint dwFlags);
}
