using System.Text.RegularExpressions;

namespace MimuMon.Core.Sampling;

/// <summary>
/// GPU metrics via English PDH counters. Uses MAX across engines (Task Manager style), not average.
/// </summary>
internal sealed class PdhCounters : IDisposable
{
    private PdhEnglishQuery? _query;
    private readonly List<(int Phys, IntPtr Counter, string Instance)> _engine = [];
    private readonly List<(int Phys, IntPtr Counter)> _mem = [];
    private bool _primed;
    private bool _failed;
    private bool _initialized;

    public Dictionary<int, (double? Usage, long? DedicatedUsed)> SampleGpuByPhys()
    {
        var result = new Dictionary<int, (double? Usage, long? DedicatedUsed)>();
        if (_failed) return result;

        try
        {
            Ensure();
            if (_query is null) return result;

            _query.Collect();
            if (!_primed)
            {
                _primed = true;
                return result;
            }

            var maxUsage = new Dictionary<int, double>();
            foreach (var (phys, counter, _) in _engine)
            {
                if (!_query.TryGetValue(counter, out var v)) continue;
                v = Math.Clamp(v, 0, 100);
                if (!maxUsage.TryGetValue(phys, out var cur) || v > cur)
                    maxUsage[phys] = v;
            }

            var mem = new Dictionary<int, long>();
            foreach (var (phys, counter) in _mem)
            {
                if (!_query.TryGetValue(counter, out var v)) continue;
                var bytes = (long)Math.Max(0, v);
                if (!mem.TryGetValue(phys, out var cur) || bytes > cur)
                    mem[phys] = bytes;
            }

            foreach (var phys in maxUsage.Keys.Union(mem.Keys))
            {
                double? usage = maxUsage.TryGetValue(phys, out var u) ? Math.Round(u, 1) : null;
                long? dedicated = mem.TryGetValue(phys, out var m) && m > 0 ? m : null;
                result[phys] = (usage, dedicated);
            }
        }
        catch
        {
            _failed = true;
        }

        return result;
    }

    private void Ensure()
    {
        if (_initialized || _failed) return;
        _initialized = true;

        try
        {
            _query = new PdhEnglishQuery();

            foreach (var path in PdhEnglishQuery.ExpandEnglishWildcards(@"\GPU Engine(*)\Utilization Percentage"))
            {
                var phys = ParsePhys(path);
                if (phys is null) continue;
                // Prefer 3D / Compute / CUDA-like engines; still keep others for max().
                if (!_query.AddEnglishCounter(path, out var counter)) continue;
                _engine.Add((phys.Value, counter, path));
            }

            foreach (var path in PdhEnglishQuery.ExpandEnglishWildcards(@"\GPU Adapter Memory(*)\Dedicated Usage"))
            {
                var phys = ParsePhys(path);
                if (phys is null) continue;
                if (!_query.AddEnglishCounter(path, out var counter)) continue;
                _mem.Add((phys.Value, counter));
            }

            if (_engine.Count == 0 && _mem.Count == 0)
                _failed = true;
            else
                _query.Collect();
        }
        catch
        {
            _failed = true;
        }
    }

    private static readonly Regex PhysRegex = new(@"phys_(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static int? ParsePhys(string instance)
    {
        var m = PhysRegex.Match(instance);
        if (!m.Success) return null;
        return int.TryParse(m.Groups[1].Value, out var n) ? n : null;
    }

    public void Dispose() => _query?.Dispose();
}
