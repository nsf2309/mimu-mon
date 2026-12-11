using MimuMon.Core.Models;

namespace MimuMon.Core.Http;

public sealed class StatsCache
{
    private readonly object _lock = new();
    private StatsSnapshot? _snapshot;
    private string? _json;
    private long _expiresAt;

    public (StatsSnapshot Snapshot, string Json)? TryGet(int ttlMs)
    {
        lock (_lock)
        {
            if (_snapshot is null || _json is null) return null;
            if (Environment.TickCount64 > _expiresAt) return null;
            return (_snapshot, _json);
        }
    }

    public void Set(StatsSnapshot snapshot, string json, int ttlMs)
    {
        lock (_lock)
        {
            _snapshot = snapshot;
            _json = json;
            _expiresAt = Environment.TickCount64 + ttlMs;
        }
    }
}
