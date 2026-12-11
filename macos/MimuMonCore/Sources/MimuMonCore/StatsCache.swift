import Foundation

public final class StatsCache: @unchecked Sendable {
    private let lock = NSLock()
    private var json: String?
    private var expiresAt: CFAbsoluteTime = 0

    public init() {}

    public func tryGet(ttlMs: Int) -> String? {
        lock.lock()
        defer { lock.unlock() }
        guard let json else { return nil }
        if CFAbsoluteTimeGetCurrent() > expiresAt { return nil }
        return json
    }

    public func set(json: String, ttlMs: Int) {
        lock.lock()
        defer { lock.unlock() }
        self.json = json
        self.expiresAt = CFAbsoluteTimeGetCurrent() + Double(ttlMs) / 1000.0
    }
}
