//
//  PerformanceProfiles.swift
//  SpiderNotch
//
//  Performance profiles, using Apple's own Energy Modes (the same switch as
//  System Settings → Battery → Energy Mode), set with Apple's `pmset` tool:
//
//    Quiet     → Low Power Mode: the Mac runs cooler, so the fans stay quieter
//    Balanced  → Automatic: Apple's normal behaviour
//    Cooling   → High Power Mode, on Macs that have it (some 14"/16" MacBook Pro
//                with M1 Max or later Max/Pro chips): more headroom when hot
//    Custom    → choose separately for battery and power adapter
//
//  Why not set fan speeds directly? On Apple silicon there's no documented,
//  supported way to control fans; tools that do it write undocumented SMC
//  values as root. SpiderNotch never does that: the fans and thermal protection
//  always stay under macOS's automatic control, on every profile. Changing the
//  Energy Mode needs an administrator password, which macOS asks for itself.
//  The mode is a system setting, so it stays as you left it after SpiderNotch quits.
//

import Foundation

enum EnergyMode: Int, CaseIterable, Identifiable {
    case low = 1, automatic = 0, high = 2

    var id: Int { rawValue }

    var title: String {
        switch self {
        case .low: return "Low Power"
        case .automatic: return "Automatic"
        case .high: return "High Power"
        }
    }
}

enum PerformanceProfile: String, CaseIterable, Identifiable {
    case quiet, balanced, cooling, custom

    var id: String { rawValue }

    var title: String {
        switch self {
        case .quiet: return "Quiet"
        case .balanced: return "Balanced"
        case .cooling: return "Cooling"
        case .custom: return "Custom"
        }
    }

    var symbol: String {
        switch self {
        case .quiet: return "leaf.fill"
        case .balanced: return "dial.medium.fill"
        case .cooling: return "snowflake"
        case .custom: return "slider.horizontal.3"
        }
    }

    var explanation: String {
        switch self {
        case .quiet: return "Low Power Mode: the Mac runs cooler and the fans stay quieter."
        case .balanced: return "Automatic: Apple's normal thermal and fan behaviour."
        case .cooling: return "High Power Mode: more performance headroom; the fans may run faster when hot."
        case .custom: return "Pick the Energy Mode for battery and for the power adapter."
        }
    }

    /// The Energy Mode this profile uses (Custom has its own per-source choices).
    var mode: EnergyMode? {
        switch self {
        case .quiet: return .low
        case .balanced: return .automatic
        case .cooling: return .high
        case .custom: return nil
        }
    }
}

/// What this Mac's Energy Mode supports, and what it's set to.
struct EnergyStatus: Equatable {
    /// `pmset` knows "lowpowermode" (Low Power Mode on/off).
    var hasLowPower = false
    /// `pmset` knows "powermode" (Automatic / Low / High Power).
    var hasPowerMode = false
    var battery: EnergyMode?
    var adapter: EnergyMode?
    /// This Mac has a battery (a MacBook).
    var hasBattery = false

    var supportsHighPower: Bool { hasPowerMode }
    var supportsLowPower: Bool { hasLowPower || hasPowerMode }

    func supports(_ profile: PerformanceProfile) -> Bool {
        switch profile {
        case .quiet: return supportsLowPower
        case .balanced: return supportsLowPower || supportsHighPower
        case .cooling: return supportsHighPower
        case .custom: return supportsLowPower
        }
    }

    /// Which profile matches the current settings.
    var profile: PerformanceProfile? {
        guard let battery = battery ?? adapter else { return nil }
        let adapter = self.adapter ?? battery
        if battery == adapter {
            switch battery {
            case .low: return .quiet
            case .automatic: return .balanced
            case .high: return .cooling
            }
        }
        return .custom
    }

    /// Reads `pmset -g cap` and `pmset -g custom` output (pure, so it's tested).
    static func parse(capabilities: String, custom: String) -> EnergyStatus {
        var status = EnergyStatus()
        let caps = Set(capabilities.split(whereSeparator: \.isNewline).map { $0.trimmingCharacters(in: .whitespaces) })
        status.hasLowPower = caps.contains("lowpowermode")
        status.hasPowerMode = caps.contains("powermode")
        status.hasBattery = custom.contains("Battery Power")
        var section = ""
        for raw in custom.split(whereSeparator: \.isNewline) {
            let line = raw.trimmingCharacters(in: .whitespaces)
            if line.hasPrefix("Battery Power") { section = "battery"; continue }
            if line.hasPrefix("AC Power") { section = "adapter"; continue }
            let parts = line.split(whereSeparator: \.isWhitespace)
            guard parts.count >= 2, let value = Int(parts[1]) else { continue }
            var mode: EnergyMode?
            if parts[0] == "powermode" && status.hasPowerMode {
                mode = EnergyMode(rawValue: value)
            } else if parts[0] == "lowpowermode" && !status.hasPowerMode {
                mode = value == 1 ? .low : .automatic
            }
            guard let found = mode else { continue }
            if section == "battery" { status.battery = found } else if section == "adapter" { status.adapter = found }
        }
        return status
    }

    /// The `pmset` arguments that set this mode ("-a", "-b" battery or "-c" charger).
    func arguments(for mode: EnergyMode, source: String) -> [String]? {
        if hasPowerMode {
            return [source, "powermode", String(mode.rawValue)]
        }
        guard hasLowPower, mode != .high else { return nil }
        return [source, "lowpowermode", mode == .low ? "1" : "0"]
    }
}

/// Reads and changes the Energy Mode.
enum EnergyModes {
    static func read() -> EnergyStatus {
        EnergyStatus.parse(capabilities: run(["-g", "cap"]) ?? "", custom: run(["-g", "custom"]) ?? "")
    }

    private static func run(_ arguments: [String]) -> String? {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/pmset")
        process.arguments = arguments
        let pipe = Pipe()
        process.standardOutput = pipe
        process.standardError = Pipe()
        do {
            try process.run()
        } catch {
            return nil
        }
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        return String(data: data, encoding: .utf8)
    }

    enum Failure: Error, LocalizedError {
        case unsupported
        case cancelled
        case failed(String)

        var errorDescription: String? {
            switch self {
            case .unsupported: return "This Mac doesn't support that Energy Mode."
            case .cancelled: return "No changes were made (the password request was cancelled)."
            case .failed(let message): return message
            }
        }
    }

    /// Applies several `pmset` changes with one administrator password prompt.
    /// Runs `osascript` in the background, so SpiderNotch keeps animating while
    /// macOS shows its password dialog. Only fixed `pmset` arguments are used.
    static func apply(_ changes: [[String]], completion: @escaping @Sendable (Result<Void, Failure>) -> Void) {
        let allowed = CharacterSet(charactersIn: "abcdefghijklmnopqrstuvwxyz0123456789-")
        guard !changes.isEmpty,
              changes.allSatisfy({ $0.allSatisfy { $0.unicodeScalars.allSatisfy(allowed.contains) } })
        else {
            completion(.failure(.unsupported))
            return
        }
        let command = changes.map { "/usr/bin/pmset " + $0.joined(separator: " ") }.joined(separator: " && ")
        let script = "do shell script \"\(command)\" with prompt \"SpiderNotch wants to change the Energy Mode.\" with administrator privileges"
        DispatchQueue.global(qos: .userInitiated).async {
            let process = Process()
            process.executableURL = URL(fileURLWithPath: "/usr/bin/osascript")
            process.arguments = ["-e", script]
            let errors = Pipe()
            process.standardError = errors
            process.standardOutput = Pipe()
            do {
                try process.run()
            } catch {
                completion(.failure(.failed(error.localizedDescription)))
                return
            }
            process.waitUntilExit()
            let message = String(data: errors.fileHandleForReading.readDataToEndOfFile(), encoding: .utf8) ?? ""
            if process.terminationStatus == 0 {
                completion(.success(()))
            } else if message.contains("-128") || message.lowercased().contains("cancel") {
                completion(.failure(.cancelled))
            } else {
                completion(.failure(.failed(message.isEmpty ? "pmset didn't accept the change." : message)))
            }
        }
    }
}
