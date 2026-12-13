import Foundation

public struct AppConfig: Codable, Sendable {
    public var port: Int = 18888
    public var bind: String = "0.0.0.0"
    public var cacheTtlMs: Int = 800
    public var rateLimitPerSec: Double = 5
    public var rateLimitBurst: Double = 10
    public var autoStart: Bool = true

    public init(
        port: Int = 18888,
        bind: String = "0.0.0.0",
        cacheTtlMs: Int = 800,
        rateLimitPerSec: Double = 5,
        rateLimitBurst: Double = 10,
        autoStart: Bool = true
    ) {
        self.port = port
        self.bind = bind
        self.cacheTtlMs = cacheTtlMs
        self.rateLimitPerSec = rateLimitPerSec
        self.rateLimitBurst = rateLimitBurst
        self.autoStart = autoStart
    }

    public static var configDirectory: URL {
        let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
        return base.appendingPathComponent("mimu-mon", isDirectory: true)
    }

    public static var configPath: URL {
        configDirectory.appendingPathComponent("config.json")
    }

    public static func loadOrCreate() -> AppConfig {
        let fm = FileManager.default
        try? fm.createDirectory(at: configDirectory, withIntermediateDirectories: true)
        guard fm.fileExists(atPath: configPath.path) else {
            let created = AppConfig()
            created.save()
            return created
        }
        do {
            let data = try Data(contentsOf: configPath)
            var cfg = try JSONDecoder().decode(AppConfig.self, from: data)
            cfg.normalize()
            return cfg
        } catch {
            return AppConfig()
        }
    }

    public func save() {
        try? FileManager.default.createDirectory(at: Self.configDirectory, withIntermediateDirectories: true)
        var copy = self
        copy.normalize()
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        guard let data = try? encoder.encode(copy) else { return }
        try? data.write(to: Self.configPath, options: .atomic)
    }

    public mutating func normalize() {
        if port < 1 || port > 65535 { port = 18888 }
        if bind.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty { bind = "0.0.0.0" }
        if cacheTtlMs < 100 { cacheTtlMs = 100 }
        if rateLimitPerSec < 0.1 { rateLimitPerSec = 0.1 }
        if rateLimitBurst < 1 { rateLimitBurst = 1 }
    }
}
