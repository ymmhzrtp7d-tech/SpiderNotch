//
//  IslandAppearance.swift
//  SpiderNotch
//
//  The island's Liquid Glass look and its size, as saved settings.
//  Pure logic (no drawing), so the tests can check it: IslandBackdropView
//  draws whatever `GlassSettings.resolved()` asks for, and IslandMetrics
//  sizes the island with `IslandSize`.
//
//  Readability rule: the island's text is white. However light and clear the
//  glass is set, `resolved()` keeps a dark "contrast floor" behind the content,
//  so text stays readable even over a white page.
//
//  About blur: macOS's live blur (NSVisualEffectView) has one fixed strength,
//  and it stops blurring if it's faded. So blur is on or off; how frosted the
//  glass looks comes from its opacity, tint and the intensity slider.
//

import AppKit

// MARK: - Glass

/// How see-through the glass is. Picking one sets the blur and opacity sliders.
enum GlassTransparency: String, CaseIterable, Identifiable {
    case transparent, clear, medium, frosted, opaque, solid

    var id: String { rawValue }

    var title: String {
        switch self {
        case .transparent: return "Fully Transparent"
        case .clear: return "Clear Glass"
        case .medium: return "Medium"
        case .frosted: return "Frosted Glass"
        case .opaque: return "More Opaque"
        case .solid: return "Solid (Classic Black)"
        }
    }

    /// (blur on = 1 / off = 0, opacity 0…1) this choice stands for.
    var presetValues: (blur: Double, opacity: Double) {
        switch self {
        case .transparent: return (0.0, 0.0)
        case .clear: return (0.0, 0.2)
        case .medium: return (1.0, 0.15)
        case .frosted: return (1.0, 0.4)
        case .opaque: return (1.0, 0.75)
        case .solid: return (0.0, 1.0)
        }
    }
}

/// The colour of the glass.
enum GlassTint: String, CaseIterable, Identifiable {
    case dark, neutral, light, white

    var id: String { rawValue }

    var title: String {
        switch self {
        case .dark: return "Dark"
        case .neutral: return "Neutral"
        case .light: return "Light"
        case .white: return "Bright White"
        }
    }

    /// Grey level of the tint (0 = black, 1 = white).
    var level: CGFloat {
        switch self {
        case .dark: return 0.02
        case .neutral: return 0.22
        case .light: return 0.62
        case .white: return 0.95
        }
    }
}

/// Every glass setting, read from UserDefaults.
struct GlassSettings: Equatable {
    var transparency: GlassTransparency = .frosted
    var tint: GlassTint = .dark
    /// The overall Liquid Glass effect: blur, rim light and reflection (0 subtle … 1 strong).
    var intensity: Double = 0.6
    var blur: Double = 1.0
    var opacity: Double = 0.45
    var whiteTint: Double = 0.0
    var border: Double = 0.45
    var reflection: Double = 0.45
    var shadow: Double = 0.5
    var cornerRadius: Double = 30

    static let keys = [
        Preferences.Key.glassTransparency, Preferences.Key.glassTint, Preferences.Key.glassIntensity,
        Preferences.Key.glassBlur, Preferences.Key.glassOpacity, Preferences.Key.glassWhiteTint,
        Preferences.Key.glassBorder, Preferences.Key.glassReflection, Preferences.Key.glassShadow,
        Preferences.Key.glassCornerRadius,
    ]

    static var defaultValues: [String: Any] {
        let d = GlassSettings()
        return [
            Preferences.Key.glassTransparency: d.transparency.rawValue,
            Preferences.Key.glassTint: d.tint.rawValue,
            Preferences.Key.glassIntensity: d.intensity,
            Preferences.Key.glassBlur: d.blur,
            Preferences.Key.glassOpacity: d.opacity,
            Preferences.Key.glassWhiteTint: d.whiteTint,
            Preferences.Key.glassBorder: d.border,
            Preferences.Key.glassReflection: d.reflection,
            Preferences.Key.glassShadow: d.shadow,
            Preferences.Key.glassCornerRadius: d.cornerRadius,
        ]
    }

    static func current(_ defaults: UserDefaults = .standard) -> GlassSettings {
        func number(_ key: String, _ fallback: Double, _ range: ClosedRange<Double>) -> Double {
            guard let value = defaults.object(forKey: key) as? Double else { return fallback }
            return min(max(value, range.lowerBound), range.upperBound)
        }
        let d = GlassSettings()
        return GlassSettings(
            transparency: GlassTransparency(rawValue: defaults.string(forKey: Preferences.Key.glassTransparency) ?? "") ?? d.transparency,
            tint: GlassTint(rawValue: defaults.string(forKey: Preferences.Key.glassTint) ?? "") ?? d.tint,
            intensity: number(Preferences.Key.glassIntensity, d.intensity, 0...1),
            blur: number(Preferences.Key.glassBlur, d.blur, 0...1),
            opacity: number(Preferences.Key.glassOpacity, d.opacity, 0...1),
            whiteTint: number(Preferences.Key.glassWhiteTint, d.whiteTint, 0...1),
            border: number(Preferences.Key.glassBorder, d.border, 0...1),
            reflection: number(Preferences.Key.glassReflection, d.reflection, 0...1),
            shadow: number(Preferences.Key.glassShadow, d.shadow, 0...1),
            cornerRadius: number(Preferences.Key.glassCornerRadius, d.cornerRadius, 12...44)
        )
    }

    /// Picking a transparency moves the blur and opacity sliders to match.
    static func choose(_ transparency: GlassTransparency, in defaults: UserDefaults = .standard) {
        let values = transparency.presetValues
        defaults.set(transparency.rawValue, forKey: Preferences.Key.glassTransparency)
        defaults.set(values.blur, forKey: Preferences.Key.glassBlur)
        defaults.set(values.opacity, forKey: Preferences.Key.glassOpacity)
    }

    /// Exactly what to draw.
    func resolved() -> ResolvedGlass {
        let strength = 0.35 + intensity * 0.65 // the intensity slider scales the whole effect
        let solid = transparency == .solid
        let usesBlur = !solid && blur >= 0.5
        let light = tint == .light || tint == .white
        let tintLevel = min(1, tint.level + CGFloat(whiteTint) * (1 - tint.level))
        let tintAlpha: CGFloat = solid ? 1 : min(1, CGFloat(opacity) * CGFloat(0.75 + strength * 0.35))
        // How light the glass can get with a white page behind it.
        let behind = usesBlur ? ResolvedGlass.materialLightness(light: light) : 1
        let lightness = behind * (1 - tintAlpha) + tintLevel * tintAlpha
        let floor = lightness > ResolvedGlass.maxLightness ? 1 - ResolvedGlass.maxLightness / lightness : 0
        return ResolvedGlass(
            usesMaterial: usesBlur,
            lightMaterial: light,
            tintWhite: tintLevel,
            tintAlpha: tintAlpha,
            contrastFloor: min(max(floor, 0), 0.95),
            borderAlpha: solid ? CGFloat(border) * 0.25 : CGFloat(border * strength) * 0.55,
            reflectionAlpha: solid ? 0 : CGFloat(reflection * strength) * 0.35,
            shadowOpacity: Float(shadow * 0.55),
            cornerRadius: CGFloat(cornerRadius)
        )
    }
}

/// Ready-to-draw values for IslandBackdropView.
struct ResolvedGlass: Equatable {
    var usesMaterial: Bool
    /// Use the light version of the macOS material (for light and white glass).
    var lightMaterial: Bool
    /// Grey level and alpha of the colour layer.
    var tintWhite: CGFloat
    var tintAlpha: CGFloat
    /// The dark shade kept behind the content so white text stays readable.
    var contrastFloor: CGFloat
    var borderAlpha: CGFloat
    var reflectionAlpha: CGFloat
    var shadowOpacity: Float
    var cornerRadius: CGFloat

    /// The look before 1.5: a solid black island.
    static let classic = GlassSettings(transparency: .solid, tint: .dark, intensity: 0.6, blur: 0, opacity: 1,
                                       whiteTint: 0, border: 0, reflection: 0, shadow: 0.65, cornerRadius: 30).resolved()

    /// White text needs the area behind it at or below this lightness.
    static let maxLightness: CGFloat = 0.35

    /// How light the blurred material looks over a white page (measured on
    /// macOS: the dark header material ≈ 0.26, the HUD material ≈ 0.5).
    static func materialLightness(light: Bool) -> CGFloat {
        light ? 0.5 : 0.27
    }

    /// How light the area behind the text can get, with a white page behind
    /// the island (the worst case). Used by the tests.
    var worstCaseLightness: CGFloat {
        let behind = usesMaterial ? ResolvedGlass.materialLightness(light: lightMaterial) : 1
        let glass = behind * (1 - tintAlpha) + tintWhite * tintAlpha
        return glass * (1 - contrastFloor)
    }
}

// MARK: - Size

/// Ready-made island sizes.
enum IslandPreset: String, CaseIterable, Identifiable {
    case minimal, balanced, large, extraLarge, custom

    var id: String { rawValue }

    var title: String {
        switch self {
        case .minimal: return "Minimal"
        case .balanced: return "Balanced"
        case .large: return "Large"
        case .extraLarge: return "Extra Large"
        case .custom: return "Custom"
        }
    }

    /// Compact, Standard and Expanded are other names for the first three.
    var modeName: String {
        switch self {
        case .minimal: return "Compact"
        case .balanced: return "Standard"
        case .large: return "Expanded"
        case .extraLarge: return "Extra Large"
        case .custom: return "Custom"
        }
    }

    /// (scale, width, height) for this preset. Custom keeps your own values.
    var values: (scale: Double, width: Double, height: Double)? {
        switch self {
        case .minimal: return (0.88, 0.5, 0.6)
        case .balanced: return (1.0, 1.0, 1.0)
        case .large: return (1.12, 1.25, 1.2)
        case .extraLarge: return (1.25, 1.5, 1.4)
        case .custom: return nil
        }
    }
}

/// How the island opens.
enum IslandExpansion: String, CaseIterable, Identifiable {
    case bouncy, smooth, instant

    var id: String { rawValue }

    var title: String {
        switch self {
        case .bouncy: return "Bouncy"
        case .smooth: return "Smooth"
        case .instant: return "Instant"
        }
    }
}

/// The island's size settings.
struct IslandSize: Equatable {
    var preset: IslandPreset = .balanced
    /// Scales everything in the island (0.8 … 1.35).
    var scale: Double = 1.0
    /// Room beside the content: 0 = snug, 1 = standard, 2 = very wide.
    var width: Double = 1.0
    /// Room above and below the content: 0 = snug, 1 = standard, 2 = very tall.
    var height: Double = 1.0
    /// Animation speed (0.5 slow … 2 fast).
    var animationSpeed: Double = 1.0
    var expansion: IslandExpansion = .bouncy

    static let scaleRange: ClosedRange<Double> = 0.8...1.35
    static let widthRange: ClosedRange<Double> = 0...2
    static let heightRange: ClosedRange<Double> = 0...2

    static let keys = [
        Preferences.Key.islandPreset, Preferences.Key.islandScale, Preferences.Key.islandWidth,
        Preferences.Key.islandHeight, Preferences.Key.islandAnimationSpeed, Preferences.Key.islandExpansion,
    ]

    static var defaultValues: [String: Any] {
        let d = IslandSize()
        return [
            Preferences.Key.islandPreset: d.preset.rawValue,
            Preferences.Key.islandScale: d.scale,
            Preferences.Key.islandWidth: d.width,
            Preferences.Key.islandHeight: d.height,
            Preferences.Key.islandAnimationSpeed: d.animationSpeed,
            Preferences.Key.islandExpansion: d.expansion.rawValue,
        ]
    }

    static func current(_ defaults: UserDefaults = .standard) -> IslandSize {
        func number(_ key: String, _ fallback: Double, _ range: ClosedRange<Double>) -> Double {
            guard let value = defaults.object(forKey: key) as? Double else { return fallback }
            return min(max(value, range.lowerBound), range.upperBound)
        }
        let d = IslandSize()
        return IslandSize(
            preset: IslandPreset(rawValue: defaults.string(forKey: Preferences.Key.islandPreset) ?? "") ?? d.preset,
            scale: number(Preferences.Key.islandScale, d.scale, scaleRange),
            width: number(Preferences.Key.islandWidth, d.width, widthRange),
            height: number(Preferences.Key.islandHeight, d.height, heightRange),
            animationSpeed: number(Preferences.Key.islandAnimationSpeed, d.animationSpeed, 0.5...2),
            expansion: IslandExpansion(rawValue: defaults.string(forKey: Preferences.Key.islandExpansion) ?? "") ?? d.expansion
        )
    }

    /// Picking a preset moves the sliders to match.
    static func choose(_ preset: IslandPreset, in defaults: UserDefaults = .standard) {
        defaults.set(preset.rawValue, forKey: Preferences.Key.islandPreset)
        guard let values = preset.values else { return }
        defaults.set(values.scale, forKey: Preferences.Key.islandScale)
        defaults.set(values.width, forKey: Preferences.Key.islandWidth)
        defaults.set(values.height, forKey: Preferences.Key.islandHeight)
    }

    /// Spring settings for opening and switching (nil = no animation).
    func spring(bouncy: Bool) -> (stiffness: CGFloat, dampingRatio: CGFloat)? {
        let speed = CGFloat(animationSpeed)
        switch expansion {
        case .instant:
            return nil
        case .smooth:
            return (420 * speed * speed, 1.0)
        case .bouncy:
            return ((bouncy ? 320 : 420) * speed * speed, bouncy ? 0.7 : 1.0)
        }
    }
}
