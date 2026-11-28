//
//  PerformanceCenter.swift
//  SpiderNotch
//
//  The live model behind the Performance Center (Settings) and the
//  performance readout in Quick Settings. It samples the sensors every two
//  seconds, but ONLY while one of those views is on screen (watchers count),
//  so SpiderNotch costs nothing extra the rest of the time.
//

import AppKit
import Combine

@MainActor
final class PerformanceCenter: ObservableObject {
    static let shared = PerformanceCenter()

    @Published private(set) var snapshot = HardwareSnapshot()
    /// The last two minutes, for the charts.
    @Published private(set) var cpuHistory: [Double] = []
    @Published private(set) var memoryHistory: [Double] = []
    @Published private(set) var temperatureHistory: [Double] = []
    @Published private(set) var gpuTemperatureHistory: [Double] = []
    @Published private(set) var energy = EnergyStatus()
    @Published private(set) var isApplying = false
    @Published var message: String?

    let mac = MacInfo.current
    private(set) var hasSensors = false
    private let sensors = HardwareSensors()
    private let queue = DispatchQueue(label: "SpiderNotch.sensors", qos: .utility)
    private var timer: Timer?
    private var watchers = 0
    private static let historyLength = 60
    static let interval: TimeInterval = 2

    private init() {
        hasSensors = sensors.hasSMC
    }

    /// A view that shows readings appeared (pair with `stopWatching`).
    func startWatching() {
        watchers += 1
        guard watchers == 1 else { return }
        refreshEnergy()
        sample()
        let timer = Timer(timeInterval: PerformanceCenter.interval, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.sample() }
        }
        timer.tolerance = 0.5
        RunLoop.main.add(timer, forMode: .common)
        self.timer = timer
    }

    func stopWatching() {
        watchers = max(watchers - 1, 0)
        guard watchers == 0 else { return }
        timer?.invalidate()
        timer = nil
    }

    private func sample() {
        let sensors = self.sensors
        queue.async {
            let shot = sensors.snapshot()
            DispatchQueue.main.async { [weak self] in
                MainActor.assumeIsolated { self?.record(shot) }
            }
        }
    }

    private func record(_ shot: HardwareSnapshot) {
        snapshot = shot
        func push(_ value: Double?, into history: inout [Double]) {
            guard let value = value else { return }
            history.append(value)
            if history.count > PerformanceCenter.historyLength {
                history.removeFirst(history.count - PerformanceCenter.historyLength)
            }
        }
        push(shot.cpuUsage, into: &cpuHistory)
        push(shot.memoryUsage, into: &memoryHistory)
        push(shot.cpuTemperature, into: &temperatureHistory)
        push(shot.gpuTemperature, into: &gpuTemperatureHistory)
    }

    // MARK: - Energy Mode (profiles)

    func refreshEnergy() {
        DispatchQueue.global(qos: .utility).async {
            let status = EnergyModes.read()
            DispatchQueue.main.async { [weak self] in
                MainActor.assumeIsolated { self?.energy = status }
            }
        }
    }

    var currentProfile: PerformanceProfile? { energy.profile }

    /// Switches to a profile (macOS asks for an administrator password).
    func choose(_ profile: PerformanceProfile) {
        guard let mode = profile.mode else { return } // Custom: use setCustom
        guard energy.supports(profile), let args = energy.arguments(for: mode, source: "-a") else {
            message = profile == .cooling
                ? "High Power Mode isn't available on this Mac, so the Cooling profile can't be used. Fans still speed up automatically when needed."
                : "This Mac doesn't support Energy Modes."
            return
        }
        apply([args], done: "\(profile.title) profile is on.")
    }

    /// Custom: one Energy Mode on battery, another on the power adapter.
    func setCustom(battery: EnergyMode, adapter: EnergyMode) {
        var changes: [[String]] = []
        if energy.hasBattery, let args = energy.arguments(for: battery, source: "-b") { changes.append(args) }
        if let args = energy.arguments(for: adapter, source: "-c") { changes.append(args) }
        guard !changes.isEmpty else {
            message = "This Mac doesn't support that Energy Mode."
            return
        }
        apply(changes, done: "Custom Energy Modes saved.")
    }

    /// One click back to Apple's automatic behaviour everywhere.
    func restoreAutomatic() {
        choose(.balanced)
    }

    private func apply(_ changes: [[String]], done: String) {
        guard !isApplying else { return }
        isApplying = true
        message = "Waiting for your administrator password…"
        EnergyModes.apply(changes) { result in
            DispatchQueue.main.async { [weak self] in
                MainActor.assumeIsolated {
                    guard let self = self else { return }
                    self.isApplying = false
                    switch result {
                    case .success: self.message = done
                    case .failure(let failure): self.message = failure.localizedDescription
                    }
                    self.refreshEnergy()
                }
            }
        }
    }

    // MARK: - Formatting

    static func temperature(_ celsius: Double?) -> String {
        guard let celsius = celsius else { return "—" }
        if UserDefaults.standard.string(forKey: Preferences.Key.temperatureUnit) == "fahrenheit" {
            return "\(Int((celsius * 9 / 5 + 32).rounded()))°F"
        }
        return "\(Int(celsius.rounded()))°C"
    }

    static func percent(_ value: Double?) -> String {
        guard let value = value else { return "—" }
        return "\(Int((value * 100).rounded()))%"
    }

    static func rpm(_ value: Double?) -> String {
        guard let value = value else { return "—" }
        return value < 1 ? "Off" : "\(Int(value.rounded())) RPM"
    }

    static func thermal(_ state: ProcessInfo.ThermalState) -> (title: String, detail: String, level: Int) {
        switch state {
        case .nominal: return ("Normal", "Running cool.", 0)
        case .fair: return ("Warm", "A little warm; the fans may speed up.", 1)
        case .serious: return ("Hot", "macOS is slowing things down a bit to cool off.", 2)
        case .critical: return ("Very Hot", "macOS is cooling the Mac down hard. Give it a break.", 3)
        @unknown default: return ("Unknown", "", 0)
        }
    }
}
