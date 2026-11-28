//
//  IslandSettings.swift
//  SpiderNotch
//
//  Settings → Island & Glass: the Liquid Glass look and the island's size,
//  with a live preview drawn by the real glass renderer (IslandBackdropView).
//  (No @State: see the note at the top of SettingsWindow.swift.)
//

import AppKit
import SwiftUI

struct IslandSection: View {
    @ObservedObject var model: SettingsModel
    @AppStorage(Preferences.Key.glassTransparency) private var transparency = GlassTransparency.frosted
    @AppStorage(Preferences.Key.glassTint) private var tint = GlassTint.dark
    @AppStorage(Preferences.Key.glassIntensity) private var intensity = GlassSettings().intensity
    @AppStorage(Preferences.Key.glassBlur) private var blur = GlassSettings().blur
    @AppStorage(Preferences.Key.glassOpacity) private var opacity = GlassSettings().opacity
    @AppStorage(Preferences.Key.glassWhiteTint) private var whiteTint = GlassSettings().whiteTint
    @AppStorage(Preferences.Key.glassBorder) private var border = GlassSettings().border
    @AppStorage(Preferences.Key.glassReflection) private var reflection = GlassSettings().reflection
    @AppStorage(Preferences.Key.glassShadow) private var shadow = GlassSettings().shadow
    @AppStorage(Preferences.Key.glassCornerRadius) private var corner = GlassSettings().cornerRadius
    @AppStorage(Preferences.Key.islandPreset) private var preset = IslandPreset.balanced
    @AppStorage(Preferences.Key.islandScale) private var scale = 1.0
    @AppStorage(Preferences.Key.islandWidth) private var width = 1.0
    @AppStorage(Preferences.Key.islandHeight) private var height = 1.0
    @AppStorage(Preferences.Key.islandAnimationSpeed) private var animationSpeed = 1.0
    @AppStorage(Preferences.Key.islandExpansion) private var expansion = IslandExpansion.bouncy

    var body: some View {
        VStack(spacing: 0) {
            IslandLivePreview(glass: currentGlass, size: currentSize)
                .frame(height: 200)
                .padding(.horizontal, 20)
                .padding(.top, 18)
                .padding(.bottom, 6)
            Form {
                Section {
                    Picker("Transparency", selection: transparencyBinding) {
                        ForEach(GlassTransparency.allCases) { Text($0.title).tag($0) }
                    }
                    Picker("Glass", selection: $tint) {
                        ForEach(GlassTint.allCases) { Text($0.title).tag($0) }
                    }
                    .pickerStyle(.segmented)
                    sliderRow("Liquid Glass intensity", value: $intensity, low: "Subtle", high: "Strong")
                } header: {
                    Text("Liquid Glass")
                } footer: {
                    Text("Uses macOS's own live blur. Text always stays readable, even over a white page: light and clear settings keep a soft dark shade behind the content, so “Fully Transparent” is the clearest glass that's still readable. With Reduce Transparency on (Accessibility), the glass is drawn solid.")
                        .font(.caption).foregroundStyle(.secondary)
                }

                Section("Fine-tune the glass") {
                    Toggle("Background blur", isOn: Binding(get: { blur >= 0.5 }, set: { blur = $0 ? 1 : 0 }))
                        .help("macOS's own live blur. It has one strength, so it's on or off; opacity and tint set how frosted the glass looks.")
                    sliderRow("Glass opacity", value: $opacity, low: "Clear", high: "Solid")
                    sliderRow("White tint", value: $whiteTint, low: "None", high: "White")
                    sliderRow("Border brightness", value: $border, low: "Off", high: "Bright")
                    sliderRow("Reflection", value: $reflection, low: "Off", high: "Strong")
                    sliderRow("Shadow", value: $shadow, low: "Off", high: "Deep")
                    Slider(value: $corner, in: 12...44) { Text("Corner roundness") }
                        minimumValueLabel: { Text("Square").font(.caption2) }
                        maximumValueLabel: { Text("Round").font(.caption2) }
                }

                Section {
                    Picker("Size", selection: presetBinding) {
                        ForEach(IslandPreset.allCases) { Text($0.title).tag($0) }
                    }
                    .pickerStyle(.segmented)
                    Text(sizeDescription).font(.caption).foregroundStyle(.secondary)
                    Slider(value: custom($scale), in: IslandSize.scaleRange) { Text("Overall scale") }
                        minimumValueLabel: { Image(systemName: "minus.magnifyingglass") }
                        maximumValueLabel: { Image(systemName: "plus.magnifyingglass") }
                    Slider(value: custom($width), in: IslandSize.widthRange) { Text("Width") }
                        minimumValueLabel: { Text("Narrow").font(.caption2) }
                        maximumValueLabel: { Text("Wide").font(.caption2) }
                    Slider(value: custom($height), in: IslandSize.heightRange) { Text("Height") }
                        minimumValueLabel: { Text("Short").font(.caption2) }
                        maximumValueLabel: { Text("Tall").font(.caption2) }
                } header: {
                    Text("Island size")
                } footer: {
                    Text("The island keeps its proportions and always grows down from the notch, below the camera and the menu bar. If a size wouldn't fit your screen, it's scaled down to fit.")
                        .font(.caption).foregroundStyle(.secondary)
                }

                Section("Animation") {
                    Picker("Opening", selection: $expansion) {
                        ForEach(IslandExpansion.allCases) { Text($0.title).tag($0) }
                    }
                    .pickerStyle(.segmented)
                    Slider(value: $animationSpeed, in: 0.5...2) { Text("Animation speed") }
                        minimumValueLabel: { Image(systemName: "tortoise.fill") }
                        maximumValueLabel: { Image(systemName: "hare.fill") }
                        .disabled(expansion == .instant)
                }

                Section {
                    HStack {
                        Button("Try It at the Notch") {
                            NotificationCenter.default.post(name: .spiderNotchOpenQuickSettings, object: nil)
                        }
                        Spacer()
                        Button("Reset Island to Defaults") { resetIsland() }
                    }
                }
            }
            .formStyle(.grouped)
        }
    }

    private var currentGlass: GlassSettings {
        GlassSettings(transparency: transparency, tint: tint, intensity: intensity, blur: blur, opacity: opacity,
                      whiteTint: whiteTint, border: border, reflection: reflection, shadow: shadow, cornerRadius: corner)
    }

    private var currentSize: IslandSize {
        IslandSize(preset: preset, scale: scale, width: width, height: height, animationSpeed: animationSpeed, expansion: expansion)
    }

    private var sizeDescription: String {
        switch preset {
        case .minimal: return "Compact: snug and a little smaller."
        case .balanced: return "Standard: the original size."
        case .large: return "Expanded: bigger and roomier."
        case .extraLarge: return "Extra large: easiest to read and click."
        case .custom: return "Custom: your own scale, width and height."
        }
    }

    private func sliderRow(_ title: String, value: Binding<Double>, low: String, high: String) -> some View {
        Slider(value: value, in: 0...1) { Text(title) }
            minimumValueLabel: { Text(low).font(.caption2).foregroundStyle(.secondary) }
            maximumValueLabel: { Text(high).font(.caption2).foregroundStyle(.secondary) }
    }

    private var transparencyBinding: Binding<GlassTransparency> {
        Binding(get: { transparency }, set: { GlassSettings.choose($0) })
    }

    private var presetBinding: Binding<IslandPreset> {
        Binding(get: { preset }, set: { IslandSize.choose($0) })
    }

    /// Moving a size slider switches the preset to Custom.
    private func custom(_ binding: Binding<Double>) -> Binding<Double> {
        Binding(get: { binding.wrappedValue }, set: { value in
            binding.wrappedValue = value
            if preset != .custom { preset = .custom }
        })
    }

    private func resetIsland() {
        for key in GlassSettings.keys + IslandSize.keys {
            UserDefaults.standard.removeObject(forKey: key)
        }
    }
}

extension Notification.Name {
    /// Opens Quick Settings in the island (to see the look at the real notch).
    static let spiderNotchOpenQuickSettings = Notification.Name("SpiderNotchOpenQuickSettings")
}

// MARK: - Live preview

/// A pretend desktop with the island on it, drawn by the same code as the real island.
struct IslandLivePreview: View {
    let glass: GlassSettings
    let size: IslandSize

    var body: some View {
        GeometryReader { proxy in
            ZStack(alignment: .top) {
                PreviewWallpaper()
                IslandGlassRepresentable(glass: glass.resolved(), size: size, area: proxy.size)
            }
            .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
            .overlay(RoundedRectangle(cornerRadius: 14, style: .continuous).strokeBorder(Color.primary.opacity(0.12)))
        }
    }
}

/// Colourful shapes and text behind the preview, so blur and tint are easy to see.
struct PreviewWallpaper: View {
    var body: some View {
        ZStack {
            LinearGradient(colors: [Color(red: 0.98, green: 0.55, blue: 0.35), Color(red: 0.55, green: 0.35, blue: 0.95),
                                    Color(red: 0.2, green: 0.65, blue: 0.95)],
                           startPoint: .topLeading, endPoint: .bottomTrailing)
            Circle().fill(Color.yellow.opacity(0.85)).frame(width: 110).offset(x: -150, y: 10)
            Circle().fill(Color.white.opacity(0.9)).frame(width: 70).offset(x: 120, y: 40)
            RoundedRectangle(cornerRadius: 8).fill(Color.green.opacity(0.85)).frame(width: 90, height: 50).offset(x: 30, y: -10)
            Text("Hello from your desktop").font(.system(size: 20, weight: .heavy)).foregroundStyle(.white).offset(y: 70)
        }
    }
}

/// Hosts an IslandBackdropView (blending within the window) plus sample content.
struct IslandGlassRepresentable: NSViewRepresentable {
    let glass: ResolvedGlass
    let size: IslandSize
    let area: CGSize

    func makeNSView(context: Context) -> IslandPreviewHost {
        IslandPreviewHost()
    }

    func updateNSView(_ view: IslandPreviewHost, context: Context) {
        view.update(glass: glass, size: size, area: area)
    }
}

@MainActor
final class IslandPreviewHost: NSView {
    private let backdrop = IslandBackdropView(frame: .zero, blending: .withinWindow)
    private let sample = NSHostingView(rootView: PreviewIslandContent())

    init() {
        super.init(frame: .zero)
        wantsLayer = true
        addSubview(backdrop)
        sample.appearance = NSAppearance(named: .darkAqua)
        addSubview(sample)
    }

    required init?(coder: NSCoder) {
        fatalError("Only created in code.")
    }

    override var isFlipped: Bool { false }

    func update(glass: ResolvedGlass, size: IslandSize, area: CGSize) {
        frame = NSRect(origin: .zero, size: area)
        // A pretend 14" MacBook screen, shrunk to fit the preview.
        let screen = NSRect(x: 0, y: 0, width: 1512, height: 982)
        let notch = NSRect(x: 1512 / 2 - 95, y: 982 - 32, width: 190, height: 32)
        let geometry = NotchGeometry(screenFrame: screen, notchRect: notch, isHardwareNotch: true, backingScale: 2)
        let metrics = IslandMetrics(geometry: geometry, contentSize: NowPlayingMetrics.contentSize, size: size)
        let fit = min(1, (area.width - 20) / metrics.islandRect.width, (area.height - 8) / metrics.islandRect.height)
        // Draw in "screen points", then scale the whole thing down.
        let island = metrics.islandRect
        let canvas = NSSize(width: area.width / fit, height: area.height / fit)
        let offset = NSPoint(x: canvas.width / 2 - island.midX, y: canvas.height - (metrics.panelFrame.height))
        backdrop.frame = NSRect(origin: .zero, size: canvas)
        backdrop.bounds = NSRect(origin: .zero, size: canvas)
        bounds = NSRect(origin: .zero, size: canvas)
        backdrop.show(glass)
        backdrop.setNotchHeight(notch.height)
        let shape = IslandShape.island(island.offsetBy(dx: offset.x, dy: offset.y),
                                       cornerRadius: glass.cornerRadius * min(max(metrics.scale, 0.85), 1.25))
        backdrop.setShape(shape)
        backdrop.needsLayout = true
        sample.frame = metrics.contentRect.offsetBy(dx: offset.x, dy: offset.y)
        if abs(metrics.scale - 1) > 0.001 {
            sample.bounds = NSRect(origin: .zero, size: metrics.contentSize)
        }
    }
}

/// Stand-in island content for the preview (a Now Playing row).
struct PreviewIslandContent: View {
    var body: some View {
        HStack(spacing: 14) {
            RoundedRectangle(cornerRadius: 12).fill(LinearGradient(colors: [.pink, .orange], startPoint: .top, endPoint: .bottom))
                .frame(width: 70, height: 70)
                .overlay(Image(systemName: "music.note").font(.system(size: 26, weight: .bold)).foregroundStyle(.white))
            VStack(alignment: .leading, spacing: 4) {
                Text("Song Title").font(.system(size: 15, weight: .semibold))
                Text("Artist Name · Music").font(.system(size: 12)).foregroundStyle(.white.opacity(0.65))
                Capsule().fill(Color.white.opacity(0.25)).frame(height: 4)
                    .overlay(alignment: .leading) { Capsule().fill(Color.white).frame(width: 120, height: 4) }
                HStack(spacing: 22) {
                    Image(systemName: "backward.fill")
                    Image(systemName: "pause.fill").font(.system(size: 20))
                    Image(systemName: "forward.fill")
                }
                .padding(.top, 4)
            }
            Spacer(minLength: 0)
        }
        .foregroundStyle(.white)
        .padding(.horizontal, 6)
        .frame(width: NowPlayingMetrics.contentSize.width, height: NowPlayingMetrics.contentSize.height)
    }
}
