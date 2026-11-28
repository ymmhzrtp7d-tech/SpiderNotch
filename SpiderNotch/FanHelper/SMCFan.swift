//
//  SMCFan.swift
//  SpiderNotch fan helper (runs as root)
//
//  THE ONLY CODE IN SPIDERNOTCH THAT WRITES TO THE SMC. It can write exactly
//  these keys and nothing else:
//    Ftst      diagnostic unlock (Apple silicon M1–M4), so macOS lets go of the fans
//    F<n>Md / F<n>md   a fan's mode: 1 = manual, 0 = automatic
//    F<n>Tg    a fan's target speed (always clamped to F<n>Mn…F<n>Mx by the caller)
//  Any other key is refused (see `allowedToWrite`).
//

import Foundation
import IOKit

final class SMCFan {
    private var connection: io_connect_t = 0
    private static let messageSize = 80

    private enum Command: UInt8 {
        case readBytes = 5
        case writeBytes = 6
        case keyAtIndex = 8
        case readKeyInfo = 9
    }

    struct KeyInfo {
        let size: UInt32
        let type: String
    }

    init?() {
        let service = IOServiceGetMatchingService(kIOMainPortDefault, IOServiceMatching("AppleSMC"))
        guard service != 0 else { return nil }
        defer { IOObjectRelease(service) }
        guard IOServiceOpen(service, mach_task_self_, 0, &connection) == kIOReturnSuccess else { return nil }
    }

    deinit {
        if connection != 0 { IOServiceClose(connection) }
    }

    private func call(_ input: [UInt8]) -> [UInt8]? {
        var input = input
        var output = [UInt8](repeating: 0, count: SMCFan.messageSize)
        var outputSize = SMCFan.messageSize
        let status = input.withUnsafeMutableBytes { inPtr in
            output.withUnsafeMutableBytes { outPtr in
                IOConnectCallStructMethod(connection, 2, inPtr.baseAddress, SMCFan.messageSize, outPtr.baseAddress, &outputSize)
            }
        }
        guard status == kIOReturnSuccess, output[40] == 0 else { return nil }
        return output
    }

    private static func fourCC(_ text: String) -> UInt32 {
        text.utf8.prefix(4).reduce(UInt32(0)) { $0 << 8 | UInt32($1) }
    }

    private static func uint32(_ bytes: [UInt8], at offset: Int) -> UInt32 {
        UInt32(bytes[offset]) | UInt32(bytes[offset + 1]) << 8 | UInt32(bytes[offset + 2]) << 16 | UInt32(bytes[offset + 3]) << 24
    }

    private func message(key: String, command: Command, size: UInt32 = 0, data: [UInt8] = []) -> [UInt8] {
        var bytes = [UInt8](repeating: 0, count: SMCFan.messageSize)
        withUnsafeBytes(of: SMCFan.fourCC(key).littleEndian) { bytes.replaceSubrange(0..<4, with: $0) }
        withUnsafeBytes(of: size.littleEndian) { bytes.replaceSubrange(28..<32, with: $0) }
        bytes[42] = command.rawValue
        for (i, b) in data.prefix(32).enumerated() { bytes[48 + i] = b }
        return bytes
    }

    func info(_ key: String) -> KeyInfo? {
        guard let reply = call(message(key: key, command: .readKeyInfo)) else { return nil }
        let typeCode = SMCFan.uint32(reply, at: 32)
        let type = String(bytes: [UInt8(typeCode >> 24 & 0xff), UInt8(typeCode >> 16 & 0xff),
                                  UInt8(typeCode >> 8 & 0xff), UInt8(typeCode & 0xff)], encoding: .ascii) ?? "????"
        return KeyInfo(size: SMCFan.uint32(reply, at: 28), type: type)
    }

    func exists(_ key: String) -> Bool { info(key) != nil }

    func read(_ key: String) -> Double? {
        guard let info = info(key), info.size > 0, info.size <= 32,
              let reply = call(message(key: key, command: .readBytes, size: info.size))
        else { return nil }
        let bytes = Array(reply[48..<(48 + Int(info.size))])
        return SMCReader.Value(key: key, type: info.type, bytes: bytes).number
    }

    /// Only the fan keys listed at the top of this file may ever be written.
    static func allowedToWrite(_ key: String) -> Bool {
        if key == "Ftst" { return true }
        guard key.count == 4, key.hasPrefix("F"), key.dropFirst().first?.isNumber == true else { return false }
        let suffix = String(key.suffix(2))
        return suffix == "Md" || suffix == "md" || suffix == "Tg"
    }

    /// Encodes a number in the key's own format.
    static func encode(_ value: Double, type: String, size: UInt32) -> [UInt8]? {
        switch type {
        case "ui8 ": return [UInt8(max(0, min(255, value.rounded())))]
        case "ui16":
            let v = UInt16(max(0, min(65535, value.rounded())))
            return [UInt8(v >> 8), UInt8(v & 0xff)]
        case "flt ":
            return withUnsafeBytes(of: Float(value).bitPattern.littleEndian) { Array($0) }
        case "fpe2":
            let v = UInt16(max(0, min(16383, value * 4)))
            return [UInt8(v >> 8), UInt8(v & 0xff)]
        default:
            return nil
        }
    }

    @discardableResult
    func write(_ key: String, _ value: Double) -> Bool {
        guard SMCFan.allowedToWrite(key), let info = info(key),
              let data = SMCFan.encode(value, type: info.type, size: info.size), data.count == Int(info.size)
        else { return false }
        return call(message(key: key, command: .writeBytes, size: info.size, data: data)) != nil
    }
}
