//
//  HardwareSensors.swift
//  SpiderNotch
//
//  READ-ONLY access to the Mac's sensors for the Performance Center:
//  temperatures and fans (from the System Management Controller, "SMC"),
//  CPU and memory use (from macOS), and the thermal state.
//
//  Safety: this file can only READ. The SMC connection is opened by the user,
//  without administrator rights, and only the "read key info", "read value"
//  and "key at index" commands exist below. There is no code path that writes
//  to the SMC, changes fan speeds or touches thermal management: fans always
//  stay under Apple's automatic control. Values that a Mac doesn't report are
//  shown as unavailable, never guessed.
//

import Foundation
import IOKit

// MARK: - SMC (read-only)

/// A read-only connection to the System Management Controller.
final class SMCReader {
    private var connection: io_connect_t = 0

    /// The only commands this reader can send. (Writing would be 6; it's deliberately absent.)
    private enum Command: UInt8 {
        case readBytes = 5
        case keyAtIndex = 8
        case readKeyInfo = 9
    }

    struct Value {
        let key: String
        let type: String
        let bytes: [UInt8]

        /// The value as a number, for the types sensors use.
        var number: Double? {
            switch type {
            case "flt ":
                guard bytes.count >= 4 else { return nil }
                let raw = UInt32(bytes[0]) | UInt32(bytes[1]) << 8 | UInt32(bytes[2]) << 16 | UInt32(bytes[3]) << 24
                return Double(Float(bitPattern: raw))
            case "sp78":
                guard bytes.count >= 2 else { return nil }
                return Double(Int16(bitPattern: UInt16(bytes[0]) << 8 | UInt16(bytes[1]))) / 256
            case "fpe2":
                guard bytes.count >= 2 else { return nil }
                return Double(UInt16(bytes[0]) << 8 | UInt16(bytes[1])) / 4
            case "ui8 ":
                return bytes.first.map(Double.init)
            case "ui16":
                guard bytes.count >= 2 else { return nil }
                return Double(UInt16(bytes[0]) << 8 | UInt16(bytes[1]))
            case "ui32":
                guard bytes.count >= 4 else { return nil }
                return Double(UInt32(bytes[0]) << 24 | UInt32(bytes[1]) << 16 | UInt32(bytes[2]) << 8 | UInt32(bytes[3]))
            default:
                return nil
            }
        }
    }

    /// Opens the connection. Returns nil if this Mac has no readable SMC.
    init?() {
        let service = IOServiceGetMatchingService(kIOMainPortDefault, IOServiceMatching("AppleSMC"))
        guard service != 0 else { return nil }
        defer { IOObjectRelease(service) }
        guard IOServiceOpen(service, mach_task_self_, 0, &connection) == kIOReturnSuccess else { return nil }
    }

    deinit {
        if connection != 0 {
            IOServiceClose(connection)
        }
    }

    // The SMC talks in 80-byte messages (the C struct SMCKeyData_t):
    // key @0, keyInfo.dataSize @28, keyInfo.dataType @32, result @40,
    // data8 (the command) @42, data32 @44, bytes[32] @48.
    private static let messageSize = 80

    private func call(_ input: [UInt8]) -> [UInt8]? {
        var input = input
        var output = [UInt8](repeating: 0, count: SMCReader.messageSize)
        var outputSize = SMCReader.messageSize
        let status = input.withUnsafeMutableBytes { inPtr in
            output.withUnsafeMutableBytes { outPtr in
                IOConnectCallStructMethod(connection, 2, inPtr.baseAddress, SMCReader.messageSize,
                                          outPtr.baseAddress, &outputSize)
            }
        }
        guard status == kIOReturnSuccess, output[40] == 0 else { return nil }
        return output
    }

    private static func fourCC(_ text: String) -> UInt32 {
        text.utf8.prefix(4).reduce(UInt32(0)) { $0 << 8 | UInt32($1) }
    }

    private static func text(_ code: UInt32) -> String {
        let bytes = [UInt8(code >> 24 & 0xff), UInt8(code >> 16 & 0xff), UInt8(code >> 8 & 0xff), UInt8(code & 0xff)]
        return String(bytes: bytes, encoding: .ascii) ?? "????"
    }

    private func message(key: UInt32, command: Command, data32: UInt32 = 0, size: UInt32 = 0) -> [UInt8] {
        var bytes = [UInt8](repeating: 0, count: SMCReader.messageSize)
        withUnsafeBytes(of: key.littleEndian) { bytes.replaceSubrange(0..<4, with: $0) }
        withUnsafeBytes(of: size.littleEndian) { bytes.replaceSubrange(28..<32, with: $0) }
        bytes[42] = command.rawValue
        withUnsafeBytes(of: data32.littleEndian) { bytes.replaceSubrange(44..<48, with: $0) }
        return bytes
    }

    private static func uint32(_ bytes: [UInt8], at offset: Int) -> UInt32 {
        UInt32(bytes[offset]) | UInt32(bytes[offset + 1]) << 8 | UInt32(bytes[offset + 2]) << 16 | UInt32(bytes[offset + 3]) << 24
    }

    /// Reads one key, like "F0Ac" (fan 0's actual speed).
    func read(_ key: String) -> Value? {
        let code = SMCReader.fourCC(key)
        guard let info = call(message(key: code, command: .readKeyInfo)) else { return nil }
        let size = SMCReader.uint32(info, at: 28)
        let type = SMCReader.text(SMCReader.uint32(info, at: 32))
        guard size > 0, size <= 32,
              let reply = call(message(key: code, command: .readBytes, size: size))
        else { return nil }
        return Value(key: key, type: type, bytes: Array(reply[48..<(48 + Int(size))]))
    }

    /// Every key name the SMC has (asked once, then remembered by the caller).
    func allKeys() -> [String] {
        guard let count = read("#KEY")?.number, count > 0, count < 10_000 else { return [] }
        var keys: [String] = []
        keys.reserveCapacity(Int(count))
        for index in 0..<UInt32(count) {
            if let reply = call(message(key: 0, command: .keyAtIndex, data32: index)) {
                keys.append(SMCReader.text(SMCReader.uint32(reply, at: 0)))
            }
        }
        return keys
    }
}

// MARK: - What the Performance Center shows

struct FanReading: Equatable, Identifiable {
    let id: Int
    let rpm: Double?
    let minRPM: Double?
    let maxRPM: Double?
}

struct HardwareSnapshot: Equatable {
    var date = Date()
    /// CPU use across all cores, 0…1.
    var cpuUsage: Double?
    /// Memory used (apps + wired + compressed) and the total, in bytes.
    var memoryUsed: UInt64?
    var memoryTotal: UInt64 = ProcessInfo.processInfo.physicalMemory
    var cpuTemperature: Double?
    var gpuTemperature: Double?
    var fans: [FanReading] = []
    var thermalState: ProcessInfo.ThermalState = ProcessInfo.processInfo.thermalState
    var lowPowerMode = ProcessInfo.processInfo.isLowPowerModeEnabled

    var memoryUsage: Double? {
        guard let used = memoryUsed, memoryTotal > 0 else { return nil }
        return Double(used) / Double(memoryTotal)
    }
}

/// Facts about this Mac that don't change.
struct MacInfo {
    let model: String
    let chip: String
    let isAppleSilicon: Bool
    let performanceCores: Int?
    let efficiencyCores: Int?
    let cores: Int
    let memory: UInt64
    let osVersion: String

    static let current: MacInfo = {
        func sysctlString(_ name: String) -> String? {
            var size = 0
            guard sysctlbyname(name, nil, &size, nil, 0) == 0, size > 0 else { return nil }
            var buffer = [CChar](repeating: 0, count: size)
            guard sysctlbyname(name, &buffer, &size, nil, 0) == 0 else { return nil }
            return String(cString: buffer)
        }
        func sysctlInt(_ name: String) -> Int? {
            var value: Int32 = 0
            var size = MemoryLayout<Int32>.size
            guard sysctlbyname(name, &value, &size, nil, 0) == 0 else { return nil }
            return Int(value)
        }
        #if arch(arm64)
        let appleSilicon = true
        #else
        // An Intel build running under Rosetta on Apple silicon still reports the real chip.
        let appleSilicon = sysctlInt("sysctl.proc_translated") == 1
        #endif
        return MacInfo(
            model: sysctlString("hw.model") ?? "Mac",
            chip: sysctlString("machdep.cpu.brand_string") ?? (appleSilicon ? "Apple silicon" : "Intel"),
            isAppleSilicon: appleSilicon,
            performanceCores: appleSilicon ? sysctlInt("hw.perflevel0.physicalcpu") : nil,
            efficiencyCores: appleSilicon ? sysctlInt("hw.perflevel1.physicalcpu") : nil,
            cores: ProcessInfo.processInfo.activeProcessorCount,
            memory: ProcessInfo.processInfo.physicalMemory,
            osVersion: ProcessInfo.processInfo.operatingSystemVersionString
        )
    }()
}

// MARK: - Reading everything

/// Collects readings. Cheap enough to call every couple of seconds, and only
/// runs while the Performance Center or Quick Settings is on screen.
final class HardwareSensors {
    private let smc = SMCReader()
    private var cpuKeys: [String] = []
    private var gpuKeys: [String] = []
    private var fanCount = 0
    private var previousTicks: [UInt32]?
    private var discovered = false

    /// True when this Mac lets apps read its SMC (fans and temperatures).
    var hasSMC: Bool { smc != nil }

    /// Finds the temperature sensors once. Key names differ between Mac models,
    /// so they're found by their prefix and type rather than hard-coded.
    private func discover() {
        guard !discovered else { return }
        discovered = true
        guard let smc = smc else { return }
        fanCount = Int(smc.read("FNum")?.number ?? 0)
        let isAppleSilicon = MacInfo.current.isAppleSilicon
        for key in smc.allKeys() where key.hasPrefix("T") {
            let isCPU = isAppleSilicon ? (key.hasPrefix("Tp") || key.hasPrefix("Te")) : key.hasPrefix("TC")
            let isGPU = isAppleSilicon ? key.hasPrefix("Tg") : key.hasPrefix("TG")
            guard isCPU || isGPU, let value = smc.read(key), value.type == "flt " || value.type == "sp78",
                  let celsius = value.number, HardwareSensors.plausible(celsius)
            else { continue }
            if isCPU { cpuKeys.append(key) } else { gpuKeys.append(key) }
        }
    }

    /// Real sensor values are between 5 and 125 °C; anything else is a placeholder.
    static func plausible(_ celsius: Double) -> Bool {
        celsius.isFinite && celsius > 5 && celsius < 125
    }

    func snapshot() -> HardwareSnapshot {
        discover()
        var shot = HardwareSnapshot()
        shot.cpuUsage = cpuUsage()
        shot.memoryUsed = memoryUsed()
        if let smc = smc {
            shot.cpuTemperature = hottest(cpuKeys, smc)
            shot.gpuTemperature = hottest(gpuKeys, smc)
            shot.fans = (0..<fanCount).map { index in
                FanReading(id: index,
                           rpm: smc.read("F\(index)Ac")?.number,
                           minRPM: smc.read("F\(index)Mn")?.number,
                           maxRPM: smc.read("F\(index)Mx")?.number)
            }
        }
        return shot
    }

    /// The hottest of these sensors (what the fans respond to).
    private func hottest(_ keys: [String], _ smc: SMCReader) -> Double? {
        keys.compactMap { smc.read($0)?.number }.filter(HardwareSensors.plausible).max()
    }

    /// CPU use since the last reading, across all cores.
    private func cpuUsage() -> Double? {
        var count: natural_t = 0
        var info: processor_info_array_t?
        var infoCount: mach_msg_type_number_t = 0
        guard host_processor_info(mach_host_self(), PROCESSOR_CPU_LOAD_INFO, &count, &info, &infoCount) == KERN_SUCCESS,
              let info = info
        else { return nil }
        defer {
            vm_deallocate(mach_task_self_, vm_address_t(bitPattern: info), vm_size_t(Int(infoCount) * MemoryLayout<integer_t>.stride))
        }
        let ticks = (0..<Int(infoCount)).map { UInt32(bitPattern: info[$0]) }
        defer { previousTicks = ticks }
        guard let previous = previousTicks, previous.count == ticks.count else { return nil }
        var busy: UInt64 = 0
        var total: UInt64 = 0
        let states = Int(CPU_STATE_MAX)
        for cpu in 0..<Int(count) {
            for state in 0..<states {
                let delta = UInt64(ticks[cpu * states + state] &- previous[cpu * states + state])
                total += delta
                if state != Int(CPU_STATE_IDLE) { busy += delta }
            }
        }
        return total > 0 ? Double(busy) / Double(total) : nil
    }

    /// Memory in use, the way Activity Monitor counts it: app memory + wired + compressed.
    private func memoryUsed() -> UInt64? {
        var stats = vm_statistics64()
        var count = mach_msg_type_number_t(MemoryLayout<vm_statistics64>.stride / MemoryLayout<integer_t>.stride)
        let status = withUnsafeMutablePointer(to: &stats) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(count)) {
                host_statistics64(mach_host_self(), HOST_VM_INFO64, $0, &count)
            }
        }
        guard status == KERN_SUCCESS else { return nil }
        let page = UInt64(vm_kernel_page_size)
        let app = UInt64(stats.internal_page_count) - min(UInt64(stats.purgeable_count), UInt64(stats.internal_page_count))
        return (app + UInt64(stats.wire_count) + UInt64(stats.compressor_page_count)) * page
    }
}
