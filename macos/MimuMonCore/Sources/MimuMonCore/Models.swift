import Foundation

public struct HealthResponse: Codable, Sendable {
    public var ok: Bool = true
    public var version: String = AppInfo.version
}

public struct StatsSnapshot: Codable, Sendable {
    public var ts: Int64
    public var host: HostInfo
    public var cpu: CpuInfo
    public var memory: MemoryInfo
    public var swap: SwapInfo
    public var gpu: [GpuInfo]
    public var disks: [DiskInfo]
    public var network: NetworkInfo
}

public struct HostInfo: Codable, Sendable {
    public var name: String
    public var os: String
    public var arch: String
}

public struct CpuInfo: Codable, Sendable {
    public var usagePercent: Double
    public var coresLogical: Int
    public var coresPhysical: Int
}

public struct MemoryInfo: Codable, Sendable {
    public var totalBytes: Int64
    public var usedBytes: Int64
    public var availableBytes: Int64
    public var usagePercent: Double
}

public struct SwapInfo: Codable, Sendable {
    public var totalBytes: Int64
    public var usedBytes: Int64
    public var usagePercent: Double
}

public struct GpuInfo: Codable, Sendable {
    public var name: String
    public var usagePercent: Double?
    public var vramTotalBytes: Int64?
    public var vramUsedBytes: Int64?
}

public struct DiskInfo: Codable, Sendable {
    public var name: String
    public var totalBytes: Int64
    public var usedBytes: Int64
    public var usagePercent: Double
    public var bytesReadPerSec: Double
    public var bytesWritePerSec: Double
}

public struct NetworkInfo: Codable, Sendable {
    public var bytesRecvPerSec: Double
    public var bytesSentPerSec: Double
    public var interfaces: [NetworkInterfaceInfo]
}

public struct NetworkInterfaceInfo: Codable, Sendable {
    public var name: String
    public var bytesRecvPerSec: Double
    public var bytesSentPerSec: Double
}

public enum AppInfo {
    public static let version = "1.0.0"
    public static let launchAgentLabel = "com.mimumon.service"
}
