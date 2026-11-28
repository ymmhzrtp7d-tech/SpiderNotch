//
//  QuickSettingsView.swift
//  SpiderNotch
//
//  Quick Settings: the slider tab in the island. The few settings you change
//  most (character on/off, glass, island size, performance profile) plus a
//  live readout, with links to the full Settings for everything else.
//  (No @State: see the note at the top of SettingsWindow.swift.)
//

import AppKit
import SwiftUI

enum QuickSettingsMetrics {
    /// Same height as Now Playing and the Cocoon, so the character hangs in the same place.
    static let contentSize = CGSize(width: 560, height: 142)
}

@MainActor
final class QuickSettingsModel: ObservableObject {
    static let shared = QuickSettingsModel()

    /// You're dragging a slider: the island stays open.
    @Published var isInteracting = false
    /// You clicked something: the island waits longer before closing.
    var engaged = false
    private var watching = false

    /// macOS is showing its password dialog for an Energy Mode change.
    var isWaitingForSystem: Bool { PerformanceCenter.shared.isApplying }

    func willAppear() {
        engaged = false
        if UserDefaults.standard.bool(forKey: Preferences.Key.performanceInIsland), !watching {
            watching = true
            PerformanceCenter.shared.startWatching()
        }
    }

    func didDisappear() {
        isInteracting = false
        engaged = false
        if watching {
            watching = false
            PerformanceCenter.shared.stopWatching()
        }
    }

    func openSettings(_ section: String) {
        NotificationCenter.default.post(name: .spiderNotchOpenSettings, object: section)
    }

    func openAppSwitcher() {
        NotificationCenter.default.post(name: .spiderNotchOpenAppSwitcher, object: nil)
    }
}

extension Notification.Name {
    /// Turns the open island into the app switcher (from Quick Settings).
    static let spiderNotchOpenAppSwitcher = Notification.Name("SpiderNotchOpenAppSwitcher")
}

struct QuickSettingsView: View {
    @ObservedObject var model: QuickSettingsModel
    @ObservedObject var performance = PerformanceCenter.shared
    @AppStorage(Preferences.Key.stickerVisible) private var stickerVisible = Preferences.Default.stickerVisible
    @AppStorage(Preferences.Key.stickerAnimated) private var stickerAnimated = Preferences.Default.stickerAnimated
    @AppStorage(Preferences.Key.glassIntensity) private var intensity = GlassSettings().intensity
    @AppStorage(Preferences.Key.islandPreset) private var preset = IslandPreset.balanced
    @AppStorage(Preferences.Key.performanceInIsland) private var showPerformance = Preferences.Default.performanceInIsland

    var body: some View {
        VStack(spacing: 8) {
            HStack(alignment: .top, spacing: 8) {
                card("Character", symbol: "pawprint.fill") {
                    Toggle("Show", isOn: tracked($stickerVisible))
                    Toggle("Animate", isOn: tracked($stickerAnimated))
                        .disabled(!stickerVisible)
                }
                card("Island", symbol: "drop.halffull") {
                    HStack(spacing: 6) {
                        Image(systemName: "circle.dotted").font(.system(size: 9))
                        Slider(value: $intensity, in: 0...1) { editing in
                            model.isInteracting = editing
                            model.engaged = true
                        }
                        Image(systemName: "circle.hexagongrid.fill").font(.system(size: 9))
                    }
                    .help("Liquid Glass intensity")
                    Picker("Size", selection: presetBinding) {
                        Text("S").tag(IslandPreset.minimal)
                        Text("M").tag(IslandPreset.balanced)
                        Text("L").tag(IslandPreset.large)
                        Text("XL").tag(IslandPreset.extraLarge)
                    }
                    .pickerStyle(.segmented)
                    .labelsHidden()
                    .help(preset == .custom ? "Custom size (change it in Settings → Island)" : "Island size")
                }
                card("Performance", symbol: "gauge.with.dots.needle.33percent") {
                    if showPerformance {
                        readout
                    } else {
                        Text("Monitoring is off").foregroundStyle(.secondary)
                    }
                    profileMenu
                }
            }
            HStack(spacing: 8) {
                Button { model.openSettings("island") } label: { Label("Appearance…", systemImage: "paintbrush") }
                Button { model.openSettings("performance") } label: { Label("Performance Center…", systemImage: "gauge.medium") }
                Spacer(minLength: 0)
                Button { model.openAppSwitcher() } label: { Label("App Switcher", systemImage: "square.grid.3x1.below.line.grid.1x2") }
            }
            .buttonStyle(.borderless)
            .font(.system(size: 11, weight: .medium))
            .foregroundStyle(.white.opacity(0.85))
        }
        .toggleStyle(.switch)
        .controlSize(.mini)
        .font(.system(size: 11))
        .foregroundStyle(.white)
        .frame(width: QuickSettingsMetrics.contentSize.width, height: QuickSettingsMetrics.contentSize.height)
        .environment(\.colorScheme, .dark)
    }

    private func card<Content: View>(_ title: String, symbol: String, @ViewBuilder content: () -> Content) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            Label(title, systemImage: symbol)
                .font(.system(size: 10, weight: .semibold))
                .foregroundStyle(.white.opacity(0.6))
                .textCase(.uppercase)
            content()
            Spacer(minLength: 0)
        }
        .padding(9)
        .frame(maxWidth: .infinity, minHeight: 104, maxHeight: 104, alignment: .topLeading)
        .background(RoundedRectangle(cornerRadius: 14, style: .continuous).fill(Color.white.opacity(0.08)))
        .overlay(RoundedRectangle(cornerRadius: 14, style: .continuous).strokeBorder(Color.white.opacity(0.08)))
    }

    private var readout: some View {
        let shot = performance.snapshot
        let fan = shot.fans.compactMap(\.rpm).max()
        return HStack(spacing: 10) {
            stat(PerformanceCenter.percent(shot.cpuUsage), "CPU")
            stat(PerformanceCenter.temperature(shot.cpuTemperature), "Temp")
            if !shot.fans.isEmpty {
                stat(fan.map { $0 < 1 ? "Off" : "\(Int(($0 / 100).rounded()) * 100)" } ?? "—", "Fans")
            } else {
                stat(PerformanceCenter.percent(shot.memoryUsage), "Memory")
            }
        }
    }

    private func stat(_ value: String, _ label: String) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            Text(value).font(.system(size: 13, weight: .semibold, design: .rounded)).monospacedDigit()
            Text(label).font(.system(size: 9)).foregroundStyle(.white.opacity(0.55))
        }
    }

    private var profileMenu: some View {
        Menu {
            ForEach(PerformanceProfile.allCases.filter { $0 != .custom }) { profile in
                Button {
                    model.engaged = true
                    performance.choose(profile)
                } label: {
                    Label(profile.title, systemImage: profile.symbol)
                }
                .disabled(!performance.energy.supports(profile))
            }
            Divider()
            Button("Restore Automatic") { performance.restoreAutomatic() }
        } label: {
            Label(performance.isApplying ? "Waiting…" : (performance.currentProfile?.title ?? "Profile"),
                  systemImage: performance.currentProfile?.symbol ?? "dial.medium")
        }
        .menuStyle(.borderlessButton)
        .fixedSize()
        .help("Performance profile (Energy Mode). Changing it asks for your administrator password.")
    }

    /// Picking S/M/L/XL also moves the size sliders in Settings.
    private var presetBinding: Binding<IslandPreset> {
        Binding(get: { preset }, set: { value in
            model.engaged = true
            IslandSize.choose(value)
        })
    }

    private func tracked(_ binding: Binding<Bool>) -> Binding<Bool> {
        Binding(get: { binding.wrappedValue }, set: { value in
            model.engaged = true
            binding.wrappedValue = value
        })
    }
}
