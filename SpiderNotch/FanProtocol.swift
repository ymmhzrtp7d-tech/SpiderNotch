//
//  FanProtocol.swift
//  SpiderNotch
//
//  Shared by the app and the fan helper (FanHelper/). Pure logic, tested.
//
//  Manual fan control needs root, so it runs in a small helper daemon that the
//  user installs with their administrator password (Settings → Performance).
//  The app talks to it over a Unix socket, one text line per request:
//
//    hello            → ok version=<n> fans=<n>
//    status           → ok mode=auto|manual percent=<n> tripped=<0|1> fans=<id>:<rpm>:<min>:<max>,…
//    percent <0-100>  → manual mode, every fan at that point between its own min and max
//    auto             → back to macOS's automatic control
//    ping             → keeps manual mode alive (the app sends it every few seconds)
//
//  Safety rules the helper enforces (see FanSafety):
//    • speeds are always clamped to each fan's own minimum…maximum
//    • back to automatic if the app stops pinging, quits or crashes
//    • back to automatic (and manual refused for a while) if the CPU gets hot
//      or macOS reports a serious thermal state
//    • back to automatic when the helper starts and when it stops
//

import Foundation

enum FanProtocol {
    static let version = 1
    static let label = "com.huang.SpiderNotch.FanHelper"
    static let socketPath = "/var/run/com.huang.SpiderNotch.FanHelper.sock"
    static let installedHelperPath = "/Library/PrivilegedHelperTools/com.huang.SpiderNotch.FanHelper"
    static let launchDaemonPath = "/Library/LaunchDaemons/com.huang.SpiderNotch.FanHelper.plist"
    /// The helper's file name inside SpiderNotch.app/Contents/Helpers.
    static let bundledHelperName = "SpiderNotchFanHelper"

    enum Request: Equatable {
        case hello, status, auto, ping
        case percent(Int)

        init?(line: String) {
            let parts = line.trimmingCharacters(in: .whitespacesAndNewlines).split(separator: " ")
            guard let command = parts.first else { return nil }
            switch (command, parts.count) {
            case ("hello", 1): self = .hello
            case ("status", 1): self = .status
            case ("auto", 1): self = .auto
            case ("ping", 1): self = .ping
            case ("percent", 2):
                guard let value = Int(parts[1]), (0...100).contains(value) else { return nil }
                self = .percent(value)
            default: return nil
            }
        }

        var line: String {
            switch self {
            case .hello: return "hello"
            case .status: return "status"
            case .auto: return "auto"
            case .ping: return "ping"
            case .percent(let value): return "percent \(value)"
            }
        }
    }

    struct FanState: Equatable {
        let id: Int
        let rpm: Double
        let minRPM: Double
        let maxRPM: Double
    }

    struct Status: Equatable {
        var manual = false
        var percent = 0
        var tripped = false
        var fans: [FanState] = []

        var line: String {
            let fanText = fans.map { "\($0.id):\(Int($0.rpm)):\(Int($0.minRPM)):\(Int($0.maxRPM))" }.joined(separator: ",")
            return "ok mode=\(manual ? "manual" : "auto") percent=\(percent) tripped=\(tripped ? 1 : 0) fans=\(fanText)"
        }

        static func parse(_ line: String) -> Status? {
            guard line.hasPrefix("ok ") else { return nil }
            var status = Status()
            for field in line.dropFirst(3).split(separator: " ") {
                let pair = field.split(separator: "=", maxSplits: 1).map(String.init)
                guard pair.count == 2 else { continue }
                switch pair[0] {
                case "mode": status.manual = pair[1] == "manual"
                case "percent": status.percent = Int(pair[1]) ?? 0
                case "tripped": status.tripped = pair[1] == "1"
                case "fans":
                    status.fans = pair[1].split(separator: ",").compactMap { item in
                        let n = item.split(separator: ":").compactMap { Double($0) }
                        guard n.count == 4 else { return nil }
                        return FanState(id: Int(n[0]), rpm: n[1], minRPM: n[2], maxRPM: n[3])
                    }
                default: break
                }
            }
            return status
        }
    }
}

/// The safety limits, in one place.
enum FanSafety {
    /// Above this CPU temperature (°C), manual control ends and macOS takes over.
    static let maxTemperature: Double = 95
    /// After a safety stop, manual control is refused for this long.
    static let cooldown: TimeInterval = 120
    /// Manual mode ends if the app hasn't pinged for this long (quit, crash, hang).
    static let heartbeatTimeout: TimeInterval = 15
    /// How often the app pings while manual mode is on.
    static let heartbeatInterval: TimeInterval = 4

    /// The target for one fan: `percent` of the way from its minimum to its
    /// maximum, never outside that range.
    static func target(percent: Int, minRPM: Double, maxRPM: Double) -> Double {
        let low = max(minRPM, 0)
        let high = max(maxRPM, low)
        let p = Double(min(max(percent, 0), 100)) / 100
        return (low + (high - low) * p).rounded()
    }

    /// Should manual control stop right now?
    static func mustRestore(hottest celsius: Double?, thermal: ProcessInfo.ThermalState,
                            sinceHeartbeat: TimeInterval, sensorFailures: Int) -> String? {
        if sinceHeartbeat > heartbeatTimeout { return "SpiderNotch stopped responding" }
        if thermal == .serious || thermal == .critical { return "macOS reported the Mac is hot" }
        if let celsius = celsius, celsius >= maxTemperature { return "the CPU reached \(Int(celsius))°C" }
        if sensorFailures >= 5 { return "temperatures couldn't be read" }
        return nil
    }
}
