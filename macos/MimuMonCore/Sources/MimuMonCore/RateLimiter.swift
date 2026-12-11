import Foundation

public final class RateLimiter: @unchecked Sendable {
    private var perSec: Double
    private var burst: Double
    private var buckets: [String: Bucket] = [:]
    private let lock = NSLock()

    public init(perSec: Double, burst: Double) {
        self.perSec = perSec
        self.burst = burst
    }

    public func update(perSec: Double, burst: Double) {
        lock.lock()
        defer { lock.unlock() }
        self.perSec = perSec
        self.burst = burst
    }

    public func tryAcquire(_ key: String) -> Bool {
        lock.lock()
        defer { lock.unlock() }
        var bucket = buckets[key] ?? Bucket(tokens: burst)
        let ok = bucket.tryTake(perSec: perSec, burst: burst)
        buckets[key] = bucket
        return ok
    }

    private struct Bucket {
        var tokens: Double
        var last: CFAbsoluteTime = CFAbsoluteTimeGetCurrent()

        mutating func tryTake(perSec: Double, burst: Double) -> Bool {
            let now = CFAbsoluteTimeGetCurrent()
            let elapsed = now - last
            last = now
            tokens = min(burst, tokens + elapsed * perSec)
            guard tokens >= 1 else { return false }
            tokens -= 1
            return true
        }
    }
}
