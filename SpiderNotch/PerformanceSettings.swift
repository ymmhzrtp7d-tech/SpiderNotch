//
//  PerformanceSettings.swift
//  SpiderNotch
//
//  Settings → Performance: the Mac Performance Center. Live temperatures,
//  fans, CPU and memory with small charts, the thermal state, and performance
//  profiles (Apple's Energy Modes). Only values the Mac really reports are
//  shown; fans always stay under macOS's automatic control.
//  (No @State: see the note at the top of SettingsWindow.swift.)
//

import AppKit
import SwiftUI

struct PerformanceSection: View {
    @ObservedObject var center = PerformanceCenter.shared
    @AppStorage(Preferences.Key.performanceInIsland) private var inIsland = Preferences.Default.performanceInIsland
    @AppStorage(Preferences.Key.temperatureUnit) private var unit = Preferences.Default.temperatureUnit
    @ObservedObject private var custom = CustomEnergyChoice.shared

    var body: some View {
        Form {
            Section {
                HStack(spacing: 12) {
                    Image(systemName: "gauge.with.dots.needle.67percent")
                        .font(.system(size: 30))
                        .foregroundStyle(Color.accentColor)
                    VStack(alignment: .leading, spacing: 2) {
                        Text("Performance Center").font(.title2.weight(.semibold))
                        Text("\(center.mac.chip) · \(center.mac.model) · \(coresText) · \(memoryText(center.mac.memory)) memory")
                            .font(.callout).foregroundStyle(.secondary)
                    }
                    Spacer()
                    thermalBadge
                }
                .padding(.vertical, 4)
            }

            Section("Live") {
                LazyVGrid(columns: [GridItem(.flexible(), spacing: 10), GridItem(.flexible(), spacing: 10)], spacing: 10) {
                    GaugeCard(title: "CPU", value: PerformanceCenter.percent(center.snapshot.cpuUsage),
                              fraction: center.snapshot.cpuUsage, history: center.cpuHistory, range: 0...1, color: .blue,
                              symbol: "cpu")
                    GaugeCard(title: "Memory", value: PerformanceCenter.percent(center.snapshot.memoryUsage),
                              detail: memoryDetail, fraction: center.snapshot.memoryUsage, history: center.memoryHistory,
                              range: 0...1, color: .purple, symbol: "memorychip")
                    GaugeCard(title: "CPU temperature", value: PerformanceCenter.temperature(center.snapshot.cpuTemperature),
                              fraction: center.snapshot.cpuTemperature.map { $0 / 105 }, history: center.temperatureHistory,
                              range: 20...105, color: temperatureColor(center.snapshot.cpuTemperature), symbol: "thermometer.medium",
                              unavailable: center.hasSensors ? nil : "This Mac doesn't share its temperature sensors.")
                    GaugeCard(title: "GPU temperature", value: PerformanceCenter.temperature(center.snapshot.gpuTemperature),
                              fraction: center.snapshot.gpuTemperature.map { $0 / 105 }, history: center.gpuTemperatureHistory, range: 20...105,
                              color: temperatureColor(center.snapshot.gpuTemperature), symbol: "cpu.fill",
                              unavailable: center.snapshot.gpuTemperature == nil ? "Not reported by this Mac." : nil)
                }
                .padding(.vertical, 4)
            }

            Section {
                if center.snapshot.fans.isEmpty {
                    Label(center.hasSensors ? "This Mac has no fans (or doesn't report them)." : "Fan information isn't available on this Mac.",
                          systemImage: "fan.slash")
                        .foregroundStyle(.secondary)
                } else {
                    ForEach(center.snapshot.fans) { fan in
                        FanRow(fan: fan, count: center.snapshot.fans.count)
                    }
                }
                if !center.snapshot.fans.isEmpty {
                    FanControlPanel(fans: center.snapshot.fans)
                }
            } header: {
                Text(center.snapshot.fans.count == 1 ? "Fan" : "Fans (\(center.snapshot.fans.count))")
            } footer: {
                Text(fanFootnote).font(.caption).foregroundStyle(.secondary)
            }

            Section {
                HStack(spacing: 8) {
                    ForEach(PerformanceProfile.allCases) { profile in
                        ProfileCard(profile: profile,
                                    isCurrent: center.currentProfile == profile,
                                    isSupported: center.energy.supports(profile)) {
                            if profile == .custom {
                                custom.isEditing = true
                            } else {
                                custom.isEditing = false
                                center.choose(profile)
                            }
                        }
                    }
                }
                .disabled(center.isApplying)
                if custom.isEditing || center.currentProfile == .custom {
                    customEditor
                }
                if let message = center.message {
                    Label(message, systemImage: center.isApplying ? "hourglass" : "info.circle")
                        .font(.callout)
                        .foregroundStyle(.secondary)
                }
                HStack {
                    Button {
                        custom.isEditing = false
                        center.restoreAutomatic()
                    } label: {
                        Label("Restore Automatic", systemImage: "arrow.uturn.backward.circle.fill")
                    }
                    .buttonStyle(.borderedProminent)
                    .tint(.red)
                    .disabled(center.isApplying || !center.energy.supportsLowPower)
                    .help("Emergency restore: puts the Energy Mode back to Automatic everywhere.")
                    Spacer()
                    Text("Changing the profile asks for an administrator password.")
                        .font(.caption).foregroundStyle(.secondary)
                }
            } header: {
                Text("Performance profile")
            } footer: {
                Text(profileFootnote).font(.caption).foregroundStyle(.secondary)
            }

            Section("Options") {
                Toggle("Show performance in Quick Settings", isOn: $inIsland)
                Picker("Temperature", selection: $unit) {
                    Text("Celsius (°C)").tag("celsius")
                    Text("Fahrenheit (°F)").tag("fahrenheit")
                }
                .pickerStyle(.segmented)
                Text("Readings update every 2 seconds, only while this page or Quick Settings is open.")
                    .font(.caption).foregroundStyle(.secondary)
            }
        }
        .formStyle(.grouped)
        .onAppear {
            center.startWatching()
            FanControl.shared.startWatching()
        }
        .onDisappear {
            center.stopWatching()
            FanControl.shared.stopWatching()
        }
    }

    private var coresText: String {
        if let p = center.mac.performanceCores, let e = center.mac.efficiencyCores {
            return "\(p)P + \(e)E cores"
        }
        return "\(center.mac.cores) cores"
    }

    private func memoryText(_ bytes: UInt64) -> String {
        ByteCountFormatter.string(fromByteCount: Int64(bytes), countStyle: .memory)
    }

    private var memoryDetail: String? {
        guard let used = center.snapshot.memoryUsed else { return nil }
        return "\(memoryText(used)) of \(memoryText(center.snapshot.memoryTotal))"
    }

    private var thermalBadge: some View {
        let state = PerformanceCenter.thermal(center.snapshot.thermalState)
        let color: Color = [Color.green, .yellow, .orange, .red][min(state.level, 3)]
        return VStack(alignment: .trailing, spacing: 2) {
            Label(state.title, systemImage: "thermometer.sun.fill")
                .font(.headline)
                .foregroundStyle(color)
            Text(state.detail).font(.caption).foregroundStyle(.secondary)
            if center.snapshot.lowPowerMode {
                Text("Low Power Mode is on").font(.caption).foregroundStyle(.secondary)
            }
        }
    }

    private var fanFootnote: String {
        "Many MacBook Pro fans stop completely when the Mac is cool: that shows as “Off”. Fans are under macOS's automatic control unless you switch on manual control above."
    }

    private var profileFootnote: String {
        var text = "Profiles use Apple's Energy Modes (System Settings → Battery). Fans and thermal protection stay automatic on every profile. The mode is a system setting, so it stays as you left it after SpiderNotch quits."
        if !center.energy.supportsHighPower {
            text += " Cooling needs High Power Mode, which this Mac doesn't have."
        }
        return text
    }

    private func temperatureColor(_ celsius: Double?) -> Color {
        guard let celsius = celsius else { return .gray }
        switch celsius {
        case ..<60: return .green
        case ..<80: return .orange
        default: return .red
        }
    }

    private var customEditor: some View {
        VStack(alignment: .leading, spacing: 8) {
            if center.energy.hasBattery {
                Picker("On battery", selection: $custom.battery) {
                    ForEach(modes) { Text($0.title).tag($0) }
                }
            }
            Picker("On power adapter", selection: $custom.adapter) {
                ForEach(modes) { Text($0.title).tag($0) }
            }
            HStack {
                Spacer()
                Button("Apply Custom") {
                    center.setCustom(battery: custom.battery, adapter: custom.adapter)
                    custom.isEditing = false
                }
            }
        }
        .onAppear {
            custom.battery = center.energy.battery ?? .automatic
            custom.adapter = center.energy.adapter ?? .automatic
        }
    }

    private var modes: [EnergyMode] {
        center.energy.supportsHighPower ? [.low, .automatic, .high] : [.low, .automatic]
    }
}

/// The Custom profile's choices while you edit them (not saved until applied).
@MainActor
final class CustomEnergyChoice: ObservableObject {
    static let shared = CustomEnergyChoice()
    @Published var isEditing = false
    @Published var battery = EnergyMode.automatic
    @Published var adapter = EnergyMode.automatic
}

// MARK: - Pieces

struct GaugeCard: View {
    let title: String
    let value: String
    var detail: String? = nil
    let fraction: Double?
    let history: [Double]
    let range: ClosedRange<Double>
    let color: Color
    let symbol: String
    var unavailable: String? = nil

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack {
                Label(title, systemImage: symbol).font(.caption.weight(.semibold)).foregroundStyle(.secondary)
                Spacer()
            }
            if let unavailable = unavailable {
                Text("Unavailable").font(.title3.weight(.semibold)).foregroundStyle(.secondary)
                Text(unavailable).font(.caption).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
            } else {
                HStack(alignment: .firstTextBaseline) {
                    Text(value).font(.system(size: 26, weight: .semibold, design: .rounded)).monospacedDigit()
                    if let detail = detail {
                        Text(detail).font(.caption).foregroundStyle(.secondary)
                    }
                }
                Sparkline(values: history, range: range, color: color)
                    .frame(height: 34)
                ProgressView(value: min(max(fraction ?? 0, 0), 1))
                    .tint(color)
            }
        }
        .padding(12)
        .frame(maxWidth: .infinity, minHeight: 130, alignment: .topLeading)
        .background(RoundedRectangle(cornerRadius: 12, style: .continuous).fill(Color.primary.opacity(0.04)))
    }
}

/// A tiny line chart of the last two minutes.
struct Sparkline: View {
    let values: [Double]
    let range: ClosedRange<Double>
    let color: Color

    var body: some View {
        GeometryReader { proxy in
            let points = self.points(in: proxy.size)
            ZStack {
                if points.count > 1 {
                    Path { path in
                        path.move(to: CGPoint(x: points[0].x, y: proxy.size.height))
                        for point in points { path.addLine(to: point) }
                        path.addLine(to: CGPoint(x: points[points.count - 1].x, y: proxy.size.height))
                        path.closeSubpath()
                    }
                    .fill(LinearGradient(colors: [color.opacity(0.35), color.opacity(0.02)], startPoint: .top, endPoint: .bottom))
                    Path { path in
                        path.move(to: points[0])
                        for point in points.dropFirst() { path.addLine(to: point) }
                    }
                    .stroke(color, style: StrokeStyle(lineWidth: 1.6, lineCap: .round, lineJoin: .round))
                } else {
                    Text("Collecting…").font(.caption2).foregroundStyle(.tertiary)
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                }
            }
        }
    }

    private func points(in size: CGSize) -> [CGPoint] {
        guard values.count > 1 else { return [] }
        let span = max(range.upperBound - range.lowerBound, 0.0001)
        let step = size.width / CGFloat(59)
        let start = size.width - step * CGFloat(values.count - 1)
        return values.enumerated().map { index, value in
            let clamped = min(max(value, range.lowerBound), range.upperBound)
            let y = size.height - CGFloat((clamped - range.lowerBound) / span) * (size.height - 2) - 1
            return CGPoint(x: start + CGFloat(index) * step, y: y)
        }
    }
}

struct FanRow: View {
    let fan: FanReading
    let count: Int

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            HStack {
                Label(count > 1 ? (fan.id == 0 ? "Left fan" : fan.id == 1 ? "Right fan" : "Fan \(fan.id + 1)") : "Fan",
                      systemImage: "fan")
                Spacer()
                Text(PerformanceCenter.rpm(fan.rpm)).monospacedDigit().font(.body.weight(.semibold))
            }
            if let minRPM = fan.minRPM, let maxRPM = fan.maxRPM, maxRPM > minRPM {
                ProgressView(value: min(max(((fan.rpm ?? 0) - minRPM) / (maxRPM - minRPM), 0), 1))
                HStack {
                    Text("Minimum \(Int(minRPM)) RPM")
                    Spacer()
                    Text("Maximum \(Int(maxRPM)) RPM")
                }
                .font(.caption2)
                .foregroundStyle(.secondary)
            }
        }
        .padding(.vertical, 2)
    }
}

struct ProfileCard: View {
    let profile: PerformanceProfile
    let isCurrent: Bool
    let isSupported: Bool
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            VStack(alignment: .leading, spacing: 6) {
                HStack {
                    Image(systemName: profile.symbol).font(.title3)
                    Spacer()
                    if isCurrent { Image(systemName: "checkmark.circle.fill") }
                }
                Text(profile.title).font(.headline)
                Text(isSupported ? profile.explanation : "Not available on this Mac.")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                Spacer(minLength: 0)
            }
            .padding(10)
            .frame(maxWidth: .infinity, minHeight: 118, alignment: .topLeading)
            .background(RoundedRectangle(cornerRadius: 12, style: .continuous)
                .fill(isCurrent ? Color.accentColor.opacity(0.18) : Color.primary.opacity(0.04)))
            .overlay(RoundedRectangle(cornerRadius: 12, style: .continuous)
                .strokeBorder(isCurrent ? Color.accentColor : Color.primary.opacity(0.1), lineWidth: isCurrent ? 1.5 : 1))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .disabled(!isSupported)
        .opacity(isSupported ? 1 : 0.5)
    }
}

// MARK: - Manual fan control

struct FanControlPanel: View {
    let fans: [FanReading]
    @ObservedObject var control = FanControl.shared

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Text("Fan control")
                Spacer()
                Picker("Fan control", selection: modeBinding) {
                    Text("Automatic").tag(false)
                    Text("Manual").tag(true)
                }
                .pickerStyle(.segmented)
                .labelsHidden()
                .fixedSize()
                .disabled(!isRunning || control.isBusy)
            }

            switch control.helper {
            case .notInstalled, .outdated:
                helperInstallBox
            case .installedNotRunning:
                Label("The fan helper is installed but not answering.", systemImage: "exclamationmark.triangle")
                    .foregroundStyle(.secondary)
                HStack {
                    Button("Reinstall Fan Helper…") { confirmInstall() }
                    Button("Remove Fan Helper…") { control.uninstall() }
                }
            case .running:
                if control.isManual {
                    manualControls
                } else {
                    Text("macOS is controlling the fans. Choose Manual to set the speed yourself.")
                        .font(.callout).foregroundStyle(.secondary)
                }
            }

            if let message = control.message {
                Label(message, systemImage: control.isBusy ? "hourglass" : "info.circle")
                    .font(.callout).foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }

            if isRunning {
                HStack {
                    Button {
                        control.restoreAutomatic()
                    } label: {
                        Label("Restore Automatic Fans", systemImage: "arrow.uturn.backward.circle.fill")
                    }
                    .buttonStyle(.borderedProminent)
                    .tint(.red)
                    .disabled(!control.isManual)
                    Spacer()
                    Button("Remove Fan Helper…") { control.uninstall() }
                        .disabled(control.isBusy)
                }
            }
        }
        .padding(.vertical, 4)
    }

    private var isRunning: Bool {
        if case .running = control.helper { return true }
        return false
    }

    private var modeBinding: Binding<Bool> {
        Binding(get: { control.isManual }, set: { manual in
            if manual {
                control.setManual(percent: Int(control.percentDraft.rounded()))
            } else {
                control.restoreAutomatic()
            }
        })
    }

    private var manualControls: some View {
        VStack(alignment: .leading, spacing: 6) {
            Slider(value: $control.percentDraft, in: 0...100, step: 5,
                   label: { Text("Fan speed") },
                   minimumValueLabel: { Text("Min").font(.caption2) },
                   maximumValueLabel: { Text("Max").font(.caption2) },
                   onEditingChanged: { editing in
                       if !editing { control.setManual(percent: Int(control.percentDraft.rounded())) }
                   })
            .disabled(control.isBusy)
            Text(targetText).font(.caption).foregroundStyle(.secondary)
        }
    }

    private var targetText: String {
        let targets = fans.compactMap { fan -> String? in
            guard let low = fan.minRPM, let high = fan.maxRPM else { return nil }
            return "\(Int(FanSafety.target(percent: Int(control.percentDraft), minRPM: low, maxRPM: high))) RPM"
        }
        return "Target: " + targets.joined(separator: " / ") + ". Never below each fan's minimum or above its maximum."
    }

    private var helperInstallBox: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(control.helper == .outdated
                 ? "The fan helper is from an older SpiderNotch. Update it to use manual fan control."
                 : "Manual fan control needs a small helper that runs with administrator rights. It's only installed if you choose to, and you can remove it any time.")
                .font(.callout).foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
            Button(control.helper == .outdated ? "Update Fan Helper…" : "Install Fan Helper…") { confirmInstall() }
                .disabled(control.isBusy)
        }
    }

    private func confirmInstall() {
        let ok = Alerts.confirm(
            title: "Install the fan helper?",
            message: """
            Manual fan control writes to your Mac's fan controller, which Apple doesn't officially support. SpiderNotch keeps it safe:

            • Fans never go below their minimum or above their maximum speed.
            • Control goes back to macOS automatically if the CPU reaches \(Int(FanSafety.maxTemperature))°C, if macOS reports the Mac is hot, or if SpiderNotch quits or crashes.
            • "Restore Automatic Fans" works any time, and you can remove the helper whenever you like.

            The helper runs in the background as administrator. macOS will ask for your password and may show "Background Items Added".
            """,
            button: "Install")
        if ok { control.install() }
    }
}
