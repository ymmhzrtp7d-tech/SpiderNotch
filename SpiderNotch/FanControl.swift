//
//  FanControl.swift
//  SpiderNotch
//
//  The app's side of manual fan control: installs and removes the fan helper
//  (with the administrator password, asked by macOS), sends it requests, and
//  pings it every few seconds while manual mode is on. If SpiderNotch quits or
//  crashes, the pings stop and the helper gives the fans back to macOS.
//  The helper itself (FanHelper/) does all the hardware work and safety checks.
//

import AppKit
import Combine

@MainActor
final class FanControl: ObservableObject {
    static let shared = FanControl()

    enum HelperState: Equatable {
        case notInstalled
        case installedNotRunning
        case running(version: Int)
        case outdated
    }

    @Published private(set) var helper = HelperState.notInstalled
    @Published private(set) var status = FanProtocol.Status()
    @Published private(set) var isBusy = false
    @Published var message: String?
    /// The slider while you drag it (sent when you let go).
    @Published var percentDraft: Double = 30

    private var heartbeat: Timer?
    private var poller: Timer?
    private var watchers = 0

    var isManual: Bool { status.manual }

    // MARK: Watching (Settings → Performance is open)

    func startWatching() {
        watchers += 1
        guard watchers == 1 else { return }
        refresh()
        let timer = Timer(timeInterval: 3, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.refreshStatus() }
        }
        RunLoop.main.add(timer, forMode: .common)
        poller = timer
    }

    func stopWatching() {
        watchers = max(watchers - 1, 0)
        if watchers == 0 {
            poller?.invalidate()
            poller = nil
        }
    }

    /// Checks whether the helper is installed and answering.
    func refresh() {
        let installed = FileManager.default.fileExists(atPath: FanProtocol.installedHelperPath)
        guard installed else {
            helper = .notInstalled
            status = FanProtocol.Status()
            stopHeartbeat()
            return
        }
        send(.hello) { [weak self] reply in
            guard let self = self else { return }
            guard let reply = reply, reply.hasPrefix("ok ") else {
                self.helper = .installedNotRunning
                return
            }
            let version = reply.split(separator: " ").first { $0.hasPrefix("version=") }
                .flatMap { Int($0.dropFirst("version=".count)) } ?? 0
            self.helper = version == FanProtocol.version ? .running(version: version) : .outdated
            self.refreshStatus()
        }
    }

    private func refreshStatus() {
        guard case .running = helper else { return }
        send(.status) { [weak self] reply in
            guard let self = self, let reply = reply, let status = FanProtocol.Status.parse(reply) else { return }
            self.apply(status)
        }
    }

    private func apply(_ newStatus: FanProtocol.Status) {
        let wasManual = status.manual
        status = newStatus
        if newStatus.manual {
            startHeartbeat()
        } else {
            stopHeartbeat()
            if wasManual && newStatus.tripped {
                message = "The Mac got hot, so the fans went back to automatic. Manual control is paused for 2 minutes."
            }
        }
    }

    // MARK: Manual / automatic

    /// Manual mode with every fan at `percent` between its minimum and maximum.
    func setManual(percent: Int) {
        guard case .running = helper, !isBusy else { return }
        isBusy = true
        message = status.manual ? nil : "Switching the fans to manual (this can take a few seconds)…"
        send(.percent(percent), timeout: 30) { [weak self] reply in
            guard let self = self else { return }
            self.isBusy = false
            if let reply = reply, let status = FanProtocol.Status.parse(reply) {
                self.message = nil
                self.apply(status)
            } else {
                self.message = reply.map { $0.hasPrefix("error ") ? String($0.dropFirst(6)) : $0 }
                    ?? "The fan helper didn't answer. The fans stay automatic."
                self.refreshStatus()
            }
        }
    }

    /// One click back to macOS's automatic fan control.
    func restoreAutomatic() {
        guard case .running = helper else { return }
        send(.auto) { [weak self] _ in
            self?.message = "Fans are back under macOS's automatic control."
            self?.refreshStatus()
        }
    }

    /// Called when SpiderNotch quits: fans back to automatic straight away
    /// (the helper would also do it by itself a few seconds later).
    func restoreAutomaticBeforeQuitting() {
        guard status.manual else { return }
        _ = FanControl.exchange(FanProtocol.Request.auto.line, timeout: 1.5)
    }

    private func startHeartbeat() {
        guard heartbeat == nil else { return }
        let timer = Timer(timeInterval: FanSafety.heartbeatInterval, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated {
                self?.send(.ping) { reply in
                    if reply == nil { self?.refresh() }
                }
            }
        }
        RunLoop.main.add(timer, forMode: .common)
        heartbeat = timer
    }

    private func stopHeartbeat() {
        heartbeat?.invalidate()
        heartbeat = nil
    }

    // MARK: Install / remove (administrator password)

    /// The helper inside this copy of SpiderNotch.
    private var bundledHelper: URL {
        Bundle.main.bundleURL.appendingPathComponent("Contents/Helpers/\(FanProtocol.bundledHelperName)")
    }

    var canInstall: Bool { FileManager.default.isExecutableFile(atPath: bundledHelper.path) }

    func install() {
        let source = bundledHelper.path
        // The path goes into a shell command: refuse anything unusual rather than escape it.
        let safe = CharacterSet.alphanumerics.union(CharacterSet(charactersIn: "/ ._-"))
        guard canInstall, source.unicodeScalars.allSatisfy(safe.contains) else {
            message = "This copy of SpiderNotch doesn't include the fan helper. Install SpiderNotch from the .dmg and try again."
            return
        }
        let uid = getuid()
        let plist = FanProtocol.launchDaemonPath
        let target = FanProtocol.installedHelperPath
        let label = FanProtocol.label
        let commands = [
            "/bin/launchctl bootout system/\(label) 2>/dev/null; true",
            "/bin/mkdir -p /Library/PrivilegedHelperTools",
            "/bin/cp '\(source)' '\(target)'",
            "/usr/sbin/chown root:wheel '\(target)'",
            "/bin/chmod 755 '\(target)'",
            "/bin/rm -f '\(plist)'",
            "/usr/libexec/PlistBuddy -c 'Add :Label string \(label)' '\(plist)'",
            "/usr/libexec/PlistBuddy -c 'Add :ProgramArguments array' -c 'Add :ProgramArguments:0 string \(target)' -c 'Add :ProgramArguments:1 string \(uid)' '\(plist)'",
            "/usr/libexec/PlistBuddy -c 'Add :RunAtLoad bool true' -c 'Add :KeepAlive bool true' '\(plist)'",
            "/usr/sbin/chown root:wheel '\(plist)'",
            "/bin/chmod 644 '\(plist)'",
            "/bin/launchctl bootstrap system '\(plist)'",
        ]
        runAsAdmin(commands, prompt: "SpiderNotch wants to install its fan helper.") { [weak self] error in
            self?.message = error ?? "Fan helper installed. You can now set the fan speed yourself."
            Task { @MainActor in
                try? await Task.sleep(nanoseconds: 1_000_000_000)
                self?.refresh()
            }
        }
    }

    func uninstall() {
        if status.manual {
            _ = FanControl.exchange(FanProtocol.Request.auto.line, timeout: 1.5)
        }
        let commands = [
            "/bin/launchctl bootout system/\(FanProtocol.label) 2>/dev/null; true",
            "/bin/rm -f '\(FanProtocol.launchDaemonPath)' '\(FanProtocol.installedHelperPath)' '\(FanProtocol.socketPath)'",
        ]
        runAsAdmin(commands, prompt: "SpiderNotch wants to remove its fan helper.") { [weak self] error in
            self?.message = error ?? "Fan helper removed. The fans are under macOS's automatic control."
            self?.refresh()
        }
    }

    private func runAsAdmin(_ commands: [String], prompt: String, completion: @escaping @MainActor (String?) -> Void) {
        isBusy = true
        message = "Waiting for your administrator password…"
        let shell = commands.joined(separator: " && ").replacingOccurrences(of: "\\", with: "\\\\")
            .replacingOccurrences(of: "\"", with: "\\\"")
        let script = "do shell script \"\(shell)\" with prompt \"\(prompt)\" with administrator privileges"
        DispatchQueue.global(qos: .userInitiated).async {
            let process = Process()
            process.executableURL = URL(fileURLWithPath: "/usr/bin/osascript")
            process.arguments = ["-e", script]
            let errors = Pipe()
            process.standardError = errors
            process.standardOutput = Pipe()
            var failure: String?
            do {
                try process.run()
                process.waitUntilExit()
                let text = String(data: errors.fileHandleForReading.readDataToEndOfFile(), encoding: .utf8) ?? ""
                if process.terminationStatus != 0 {
                    failure = text.contains("-128") ? "Cancelled: nothing was changed." : "That didn't work: \(text)"
                }
            } catch {
                failure = error.localizedDescription
            }
            DispatchQueue.main.async {
                MainActor.assumeIsolated {
                    self.isBusy = false
                    completion(failure)
                }
            }
        }
    }

    // MARK: Talking to the helper

    private func send(_ request: FanProtocol.Request, timeout: TimeInterval = 4,
                      completion: @escaping @MainActor (String?) -> Void) {
        let line = request.line
        DispatchQueue.global(qos: .userInitiated).async {
            let reply = FanControl.exchange(line, timeout: timeout)
            DispatchQueue.main.async {
                MainActor.assumeIsolated { completion(reply) }
            }
        }
    }

    /// One request, one reply line, over the helper's Unix socket.
    nonisolated static func exchange(_ line: String, timeout: TimeInterval) -> String? {
        let fd = socket(AF_UNIX, SOCK_STREAM, 0)
        guard fd >= 0 else { return nil }
        defer { close(fd) }
        var time = timeval(tv_sec: Int(timeout), tv_usec: Int32((timeout - floor(timeout)) * 1_000_000))
        setsockopt(fd, SOL_SOCKET, SO_RCVTIMEO, &time, socklen_t(MemoryLayout<timeval>.size))
        setsockopt(fd, SOL_SOCKET, SO_SNDTIMEO, &time, socklen_t(MemoryLayout<timeval>.size))
        var address = sockaddr_un()
        address.sun_family = sa_family_t(AF_UNIX)
        _ = withUnsafeMutableBytes(of: &address.sun_path) { raw in
            FanProtocol.socketPath.utf8CString.withUnsafeBytes {
                raw.copyMemory(from: UnsafeRawBufferPointer(rebasing: $0.prefix(raw.count - 1)))
            }
        }
        let connected = withUnsafePointer(to: &address) {
            $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { connect(fd, $0, socklen_t(MemoryLayout<sockaddr_un>.size)) }
        }
        guard connected == 0 else { return nil }
        let message = line + "\n"
        let sent = message.withCString { write(fd, $0, strlen($0)) }
        guard sent > 0 else { return nil }
        var buffer = [UInt8](repeating: 0, count: 1024)
        var received = 0
        while received < buffer.count - 1 {
            let room = buffer.count - 1 - received
            let offset = received
            let n = buffer.withUnsafeMutableBytes { read(fd, $0.baseAddress! + offset, room) }
            if n <= 0 { break }
            received += n
            if buffer[0..<received].contains(10) { break }
        }
        guard received > 0 else { return nil }
        return String(decoding: buffer[0..<received], as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines)
    }
}
