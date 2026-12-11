using System.Collections.Concurrent;

namespace MimuMon.Core.Http;

public sealed class RateLimiter
{
    private readonly ConcurrentDictionary<string, TokenBucket> _buckets = new();
    private double _perSec;
    private double _burst;

    public RateLimiter(double perSec, double burst)
    {
        _perSec = perSec;
        _burst = burst;
    }

    public void Update(double perSec, double burst)
    {
        _perSec = perSec;
        _burst = burst;
    }

    public bool TryAcquire(string key)
    {
        var bucket = _buckets.GetOrAdd(key, _ => new TokenBucket(_burst));
        return bucket.TryTake(_perSec, _burst);
    }

    private sealed class TokenBucket
    {
        private double _tokens;
        private long _lastTicks;
        private readonly object _lock = new();

        public TokenBucket(double burst)
        {
            _tokens = burst;
            _lastTicks = Environment.TickCount64;
        }

        public bool TryTake(double perSec, double burst)
        {
            lock (_lock)
            {
                var now = Environment.TickCount64;
                var elapsed = (now - _lastTicks) / 1000.0;
                _lastTicks = now;
                _tokens = Math.Min(burst, _tokens + elapsed * perSec);
                if (_tokens < 1.0) return false;
                _tokens -= 1.0;
                return true;
            }
        }
    }
}
