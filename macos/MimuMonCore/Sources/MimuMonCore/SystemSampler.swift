import Darwin
import Foundation
import IOKit
import Metal

public final class SystemSampler: @unchecked Sendable {
    private let lock = NSLock()
    private var prevCpuTicks: (idle: UInt64, total: UInt64)?
    private var prevNet: [String: (recv: UInt64, sent: UInt64, t: CFAbsoluteTime)] = [:]
    private var prevDisk: [String: (read: UInt64, write: UInt64, t: CFAbsoluteTime)] = [:]

    public init() {}

    public func sample() -> StatsSnapshot {
        lock.lock()
        defer { lock.unlock() }
        let mem = sampleMemory()
        return StatsSnapshot(
            ts: Int64(Date().timeIntervalSince1970 * 1000),
            host: sampleHost(),
            cpu: sampleCpu(),
            memory: mem.memory,
            swap: mem.swap,
            gpu: sampleGpu(),
            disks: sampleDisks(),
            network: sampleNetwork()
        )
    }

    private func sampleHost() -> HostInfo {
        let name = Host.current().localizedName ?? ProcessInfo.processInfo.hostName
        let arch: String
#if arch(arm64)
        arch = "arm64"
#elseif arch(x86_64)
        arch = "x64"
#else
        arch = "unknown"
#endif
        return HostInfo(name: name, os: "macos", arch: arch)
    }

    private func sampleCpu() -> CpuInfo {
        let logical = ProcessInfo.processInfo.processorCount
        let physical = ProcessInfo.processInfo.activeProcessorCount

        var numCPUs: natural_t = 0
        var cpuInfo: processor_info_array_t?
        var numCpuInfo: mach_msg_type_number_t = 0
        let result = host_processor_info(mach_host_self(), PROCESSOR_CPU_LOAD_INFO, &numCPUs, &cpuInfo, &numCpuInfo)
        guard result == KERN_SUCCESS, let cpuInfo else {
            return CpuInfo(usagePercent: 0, coresLogical: logical, coresPhysical: physical)
        }
        defer {
            let size = vm_size_t(numCpuInfo) * vm_size_t(MemoryLayout<integer_t>.stride)
            vm_deallocate(mach_task_self_, vm_address_t(bitPattern: cpuInfo), size)
        }

        var idle: UInt64 = 0
        var total: UInt64 = 0
        let load = UnsafePointer<integer_t>(cpuInfo)
        for i in 0..<Int(numCPUs) {
            let offset = Int(CPU_STATE_MAX) * i
            let user = UInt64(load[offset + Int(CPU_STATE_USER)])
            let system = UInt64(load[offset + Int(CPU_STATE_SYSTEM)])
            let nice = UInt64(load[offset + Int(CPU_STATE_NICE)])
            let idleTick = UInt64(load[offset + Int(CPU_STATE_IDLE)])
            idle += idleTick
            total += user + system + nice + idleTick
        }

        var usage = 0.0
        if let prev = prevCpuTicks {
            let idleDelta = idle &- prev.idle
            let totalDelta = total &- prev.total
            if totalDelta > 0 {
                usage = 100.0 * (1.0 - Double(idleDelta) / Double(totalDelta))
                usage = min(100, max(0, usage))
            }
        }
        prevCpuTicks = (idle, total)
        return CpuInfo(usagePercent: (usage * 10).rounded() / 10, coresLogical: logical, coresPhysical: physical)
    }

    private func sampleMemory() -> (memory: MemoryInfo, swap: SwapInfo) {
        var stats = vm_statistics64()
        var count = mach_msg_type_number_t(MemoryLayout<vm_statistics64_data_t>.stride / MemoryLayout<integer_t>.stride)
        let kr = withUnsafeMutablePointer(to: &stats) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(count)) {
                host_statistics64(mach_host_self(), HOST_VM_INFO64, $0, &count)
            }
        }

        let pageSize = Int64(vm_kernel_page_size)
        let total = Int64(ProcessInfo.processInfo.physicalMemory)
        var available: Int64 = 0
        if kr == KERN_SUCCESS {
            available = (Int64(stats.free_count) + Int64(stats.external_page_count) + Int64(stats.purgeable_count)) * pageSize
        }
        let used = max(0, total - available)
        let usage = total > 0 ? (Double(used) / Double(total) * 1000).rounded() / 10 : 0

        var swap = SwapInfo(totalBytes: 0, usedBytes: 0, usagePercent: 0)
        var usageInfo = xsw_usage()
        var size = MemoryLayout<xsw_usage>.size
        if sysctlbyname("vm.swapusage", &usageInfo, &size, nil, 0) == 0 {
            let totalSwap = Int64(usageInfo.xsu_total)
            let usedSwap = Int64(usageInfo.xsu_used)
            let pct = totalSwap > 0 ? (Double(usedSwap) / Double(totalSwap) * 1000).rounded() / 10 : 0
            swap = SwapInfo(totalBytes: totalSwap, usedBytes: usedSwap, usagePercent: pct)
        }

        let memory = MemoryInfo(totalBytes: total, usedBytes: used, availableBytes: available, usagePercent: usage)
        return (memory, swap)
    }

    private func sampleGpu() -> [GpuInfo] {
        var list: [GpuInfo] = []
        for device in MTLCopyAllDevices() {
            let name = device.name
            var vram: Int64? = nil
            var used: Int64? = nil
            if device.recommendedMaxWorkingSetSize > 0 {
                vram = Int64(device.recommendedMaxWorkingSetSize)
            }
            // Best-effort current working set when available.
            let current = Int64(device.currentAllocatedSize)
            if current > 0 { used = current }
            list.append(GpuInfo(name: name, usagePercent: nil, vramTotalBytes: vram, vramUsedBytes: used))
        }
        return list.sorted {
            ($0.vramTotalBytes ?? 0) > ($1.vramTotalBytes ?? 0)
        }
    }

    private func sampleDisks() -> [DiskInfo] {
        let ioRates = sampleDiskIoTotals()
        var list: [DiskInfo] = []
        let keys: [URLResourceKey] = [
            .volumeNameKey,
            .volumeTotalCapacityKey,
            .volumeAvailableCapacityKey,
            .volumeIdentifierKey
        ]
        guard let volumes = FileManager.default.mountedVolumeURLs(includingResourceValuesForKeys: keys, options: [.skipHiddenVolumes]) else {
            return list
        }

        let now = CFAbsoluteTimeGetCurrent()
        var nextPrev: [String: (read: UInt64, write: UInt64, t: CFAbsoluteTime)] = [:]
        // Distribute whole-disk IO across volumes proportionally is hard; expose aggregate on root-like volumes.
        let (aggRead, aggWrite) = ioRates

        for url in volumes {
            guard let values = try? url.resourceValues(forKeys: Set(keys)) else { continue }
            guard let total = values.volumeTotalCapacity, let avail = values.volumeAvailableCapacity, total > 0 else { continue }
            if total < 1_000_000_000 { continue }
            let used = Int64(total - avail)
            let pct = (Double(used) / Double(total) * 1000).rounded() / 10
            let name = values.volumeName ?? url.path
            let key = url.path
            let readBytes = aggRead
            let writeBytes = aggWrite
            nextPrev[key] = (readBytes, writeBytes, now)

            var readRate = 0.0
            var writeRate = 0.0
            if let prev = prevDisk[key] {
                let dt = now - prev.t
                if dt > 0 {
                    readRate = Double(readBytes &- prev.read) / dt
                    writeRate = Double(writeBytes &- prev.write) / dt
                }
            }

            list.append(DiskInfo(
                name: name,
                totalBytes: Int64(total),
                usedBytes: used,
                usagePercent: pct,
                bytesReadPerSec: max(0, readRate).rounded(),
                bytesWritePerSec: max(0, writeRate).rounded()
            ))
        }
        prevDisk = nextPrev
        return list
    }

    /// Aggregate bytes read/written from IOBlockStorageDriver statistics.
    private func sampleDiskIoTotals() -> (read: UInt64, write: UInt64) {
        var read: UInt64 = 0
        var write: UInt64 = 0
        var iterator: io_iterator_t = 0
        guard let matching = IOServiceMatching("IOBlockStorageDriver") else { return (0, 0) }
        let kr = IOServiceGetMatchingServices(kIOMainPortDefault, matching, &iterator)
        guard kr == KERN_SUCCESS else { return (0, 0) }
        defer { IOObjectRelease(iterator) }

        var service = IOIteratorNext(iterator)
        while service != 0 {
            defer {
                IOObjectRelease(service)
                service = IOIteratorNext(iterator)
            }
            var props: Unmanaged<CFMutableDictionary>?
            guard IORegistryEntryCreateCFProperties(service, &props, kCFAllocatorDefault, 0) == KERN_SUCCESS,
                  let dict = props?.takeRetainedValue() as? [String: Any],
                  let stats = dict["Statistics"] as? [String: Any] else { continue }
            if let r = stats["Bytes (Read)"] as? UInt64 { read &+= r }
            else if let r = stats["Bytes (Read)"] as? Int64, r > 0 { read &+= UInt64(r) }
            if let w = stats["Bytes (Write)"] as? UInt64 { write &+= w }
            else if let w = stats["Bytes (Write)"] as? Int64, w > 0 { write &+= UInt64(w) }
        }
        return (read, write)
    }

    private func sampleNetwork() -> NetworkInfo {
        var ifaddr: UnsafeMutablePointer<ifaddrs>?
        guard getifaddrs(&ifaddr) == 0, let first = ifaddr else {
            return NetworkInfo(bytesRecvPerSec: 0, bytesSentPerSec: 0, interfaces: [])
        }
        defer { freeifaddrs(ifaddr) }

        let now = CFAbsoluteTimeGetCurrent()
        var interfaces: [NetworkInterfaceInfo] = []
        var totalRecv = 0.0
        var totalSent = 0.0
        var next: [String: (recv: UInt64, sent: UInt64, t: CFAbsoluteTime)] = [:]

        var ptr: UnsafeMutablePointer<ifaddrs>? = first
        while let current = ptr {
            defer { ptr = current.pointee.ifa_next }
            let name = String(cString: current.pointee.ifa_name)
            if name.hasPrefix("lo") { continue }
            guard let data = current.pointee.ifa_data else { continue }
            let addr = current.pointee.ifa_addr.pointee
            guard addr.sa_family == UInt8(AF_LINK) else { continue }

            let networkData = data.assumingMemoryBound(to: if_data.self)
            let recv = UInt64(networkData.pointee.ifi_ibytes)
            let sent = UInt64(networkData.pointee.ifi_obytes)
            next[name] = (recv, sent, now)

            var recvRate = 0.0
            var sentRate = 0.0
            if let prev = prevNet[name] {
                let dt = now - prev.t
                if dt > 0 {
                    recvRate = Double(recv &- prev.recv) / dt
                    sentRate = Double(sent &- prev.sent) / dt
                }
            }
            interfaces.append(NetworkInterfaceInfo(
                name: name,
                bytesRecvPerSec: recvRate.rounded(),
                bytesSentPerSec: sentRate.rounded()
            ))
            totalRecv += recvRate
            totalSent += sentRate
        }

        prevNet = next
        return NetworkInfo(
            bytesRecvPerSec: totalRecv.rounded(),
            bytesSentPerSec: totalSent.rounded(),
            interfaces: interfaces
        )
    }
}
