//
//  main.swift
//  SpiderNotch fan helper: a small root daemon (launchd) for manual fan speeds.
//
//  Installed only when you choose "Install Fan Helper…" in Settings →
//  Performance (macOS asks for your administrator password). It:
//    • listens on a Unix socket and only answers your user account (and root)
//    • sets fans to a point between their own minimum and maximum, never outside
//    • gives control back to macOS when SpiderNotch stops pinging (quit, crash),
//      when the CPU gets hot, when macOS reports a serious thermal state, and
//      whenever the helper starts or stops
//  See FanProtocol.swift for the messages and FanSafety for the limits.
//
//  Usage (from the launchd plist): SpiderNotchFanHelper <allowed-uid>
//

import Foundation
import Darwin

let allowedUID = CommandLine.arguments.count > 1 ? uid_t(CommandLine.arguments[1]) ?? 0 : 0

func log(_ text: String) {
    FileHandle.standardError.write("SpiderNotchFanHelper: \(text)\n".data(using: .utf8)!)
}

final class FanService {
    private let queue = DispatchQueue(label: "fan-service")
    private let smc = SMCFan()
    private let sensors = HardwareSensors()
    private var fanCount = 0
    private var modeKeys: [String] = []
    private var hasUnlock = false
    private var manual = false
    private var percent = 0
    private var lastPing = Date()
    private var trippedUntil = Date.distantPast
    private var sensorFailures = 0

    init() {
        queue.sync {
            guard let smc = smc else { log("no SMC"); return }
            fanCount = Int(smc.read("FNum") ?? 0)
            modeKeys = (0..<fanCount).map { smc.exists("F\($0)Md") ? "F\($0)Md" : "F\($0)md" }
            hasUnlock = smc.exists("Ftst")
            restoreLocked(reason: "helper started")
        }
    }

    // MARK: Requests

    func handle(_ request: FanProtocol.Request) -> String {
        queue.sync {
            switch request {
            case .hello:
                return "ok version=\(FanProtocol.version) fans=\(fanCount)"
            case .status:
                return statusLocked().line
            case .ping:
                lastPing = Date()
                return "ok"
            case .auto:
                restoreLocked(reason: "asked by SpiderNotch")
                return "ok"
            case .percent(let value):
                return setLocked(percent: value)
            }
        }
    }

    private func statusLocked() -> FanProtocol.Status {
        var status = FanProtocol.Status(manual: manual, percent: percent, tripped: Date() < trippedUntil)
        guard let smc = smc else { return status }
        status.fans = (0..<fanCount).map { id in
            FanProtocol.FanState(id: id, rpm: smc.read("F\(id)Ac") ?? 0,
                                 minRPM: smc.read("F\(id)Mn") ?? 0, maxRPM: smc.read("F\(id)Mx") ?? 0)
        }
        return status
    }

    private func setLocked(percent value: Int) -> String {
        guard let smc = smc, fanCount > 0 else { return "error This Mac has no fans SpiderNotch can control." }
        guard Date() >= trippedUntil else {
            return "error Manual control is paused for a moment because the Mac got hot. macOS is cooling it."
        }
        if !manual {
            // M1–M4: unlock first, then switch each fan to manual. macOS can take
            // a few seconds to let go, so keep trying for up to 8 seconds.
            if hasUnlock { smc.write("Ftst", 1) }
            for (id, key) in modeKeys.enumerated() {
                var switched = false
                for _ in 0..<32 {
                    smc.write(key, 1)
                    if smc.read(key) == 1 { switched = true; break }
                    Thread.sleep(forTimeInterval: 0.25)
                }
                if !switched {
                    restoreLocked(reason: "fan \(id) didn't accept manual mode")
                    return "error This Mac didn't accept manual fan control, so the fans stay automatic."
                }
            }
            manual = true
        }
        percent = value
        for id in 0..<fanCount {
            guard let low = smc.read("F\(id)Mn"), let high = smc.read("F\(id)Mx"), high > 0 else {
                restoreLocked(reason: "couldn't read fan \(id)'s limits")
                return "error Couldn't read the fan limits, so the fans stay automatic."
            }
            smc.write("F\(id)Tg", FanSafety.target(percent: value, minRPM: low, maxRPM: high))
        }
        lastPing = Date()
        return statusLocked().line
    }

    private func restoreLocked(reason: String) {
        guard let smc = smc else { return }
        for key in modeKeys { smc.write(key, 0) }
        if hasUnlock { smc.write("Ftst", 0) }
        if manual { log("automatic control restored: \(reason)") }
        manual = false
        percent = 0
    }

    // MARK: Watchdog

    func checkSafety() {
        queue.sync {
            guard manual else { return }
            let shot = sensors.snapshot()
            sensorFailures = shot.cpuTemperature == nil ? sensorFailures + 1 : 0
            if let reason = FanSafety.mustRestore(hottest: shot.cpuTemperature, thermal: ProcessInfo.processInfo.thermalState,
                                                  sinceHeartbeat: Date().timeIntervalSince(lastPing),
                                                  sensorFailures: sensorFailures) {
                restoreLocked(reason: reason)
                if !reason.contains("stopped responding") {
                    trippedUntil = Date().addingTimeInterval(FanSafety.cooldown)
                }
            }
        }
    }

    func restoreNow(reason: String) {
        queue.sync { restoreLocked(reason: reason) }
    }
}

let service = FanService()

// Back to automatic on any normal stop.
for sig in [SIGTERM, SIGINT, SIGHUP, SIGQUIT] {
    signal(sig, SIG_IGN)
    let source = DispatchSource.makeSignalSource(signal: sig, queue: .main)
    source.setEventHandler {
        service.restoreNow(reason: "helper stopping")
        unlink(FanProtocol.socketPath)
        exit(0)
    }
    source.resume()
    _ = Unmanaged.passRetained(source)
}
atexit { service.restoreNow(reason: "helper exiting") }

// The watchdog: once a second.
let watchdog = DispatchSource.makeTimerSource(queue: .global(qos: .utility))
watchdog.schedule(deadline: .now() + 1, repeating: 1)
watchdog.setEventHandler { service.checkSafety() }
watchdog.resume()

// The socket.
unlink(FanProtocol.socketPath)
let server = socket(AF_UNIX, SOCK_STREAM, 0)
guard server >= 0 else { log("socket failed"); exit(1) }
var address = sockaddr_un()
address.sun_family = sa_family_t(AF_UNIX)
_ = withUnsafeMutableBytes(of: &address.sun_path) { raw in
    FanProtocol.socketPath.utf8CString.withUnsafeBytes { raw.copyMemory(from: UnsafeRawBufferPointer(rebasing: $0.prefix(raw.count - 1))) }
}
let bound = withUnsafePointer(to: &address) {
    $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { bind(server, $0, socklen_t(MemoryLayout<sockaddr_un>.size)) }
}
guard bound == 0, listen(server, 8) == 0 else { log("bind/listen failed: \(errno)"); exit(1) }
// Anyone may connect, but only the allowed user (and root) gets answers: see getpeereid below.
chmod(FanProtocol.socketPath, 0o666)

DispatchQueue.global(qos: .userInitiated).async {
    while true {
        let client = accept(server, nil, nil)
        guard client >= 0 else { continue }
        DispatchQueue.global(qos: .userInitiated).async {
            defer { close(client) }
            var uid: uid_t = 0
            var gid: gid_t = 0
            guard getpeereid(client, &uid, &gid) == 0, uid == allowedUID || uid == 0 else {
                _ = "error not allowed\n".withCString { write(client, $0, strlen($0)) }
                return
            }
            var timeout = timeval(tv_sec: 3, tv_usec: 0)
            setsockopt(client, SOL_SOCKET, SO_RCVTIMEO, &timeout, socklen_t(MemoryLayout<timeval>.size))
            var buffer = [UInt8](repeating: 0, count: 256)
            let count = read(client, &buffer, 255)
            guard count > 0 else { return }
            let line = String(decoding: buffer[0..<count], as: UTF8.self)
            let reply: String
            if let request = FanProtocol.Request(line: line) {
                reply = service.handle(request)
            } else {
                reply = "error unknown request"
            }
            _ = (reply + "\n").withCString { write(client, $0, strlen($0)) }
        }
    }
}

dispatchMain()
