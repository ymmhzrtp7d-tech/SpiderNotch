//
//  IslandGlass.swift
//  SpiderNotch
//
//  Draws the island's Liquid Glass body. From back to front:
//
//    shadow      soft shadow under the island
//    material    NSVisualEffectView: macOS's own live blur of what's behind
//    tint        the glass colour (dark … bright white)
//    floor       a dark shade that keeps white text readable (see GlassSettings)
//    reflection  a light sheen across the top of the glass
//    notch blend black at the very top, so the island melts into the camera notch
//    rim         a thin light edge
//
//  Every layer shares one outline, and they all spring together when the island
//  opens, closes or changes size. If the blur isn't available (Reduce
//  Transparency, or no material wanted) the tint simply becomes more solid.
//

import AppKit
import QuartzCore

@MainActor
final class IslandBackdropView: NSView {
    private let shadowLayer = CAShapeLayer()
    private let material = NSVisualEffectView()
    private let materialMask = CAShapeLayer()
    private let tintLayer = CAShapeLayer()
    private let floorLayer = CAShapeLayer()
    private let reflection = CAGradientLayer()
    private let reflectionMask = CAShapeLayer()
    private let notchBlend = CAGradientLayer()
    private let notchBlendMask = CAShapeLayer()
    private let rim = CAShapeLayer()
    private var glass = GlassSettings.current().resolved()
    private var size = IslandSize.current()
    private var currentPath: CGPath?
    /// The notch's height, for the black blend at the top.
    private var notchHeight: CGFloat = 32

    /// `blending`: .behindWindow at the notch (blurs your desktop and apps),
    /// .withinWindow for the live preview in Settings.
    init(frame frameRect: NSRect, blending: NSVisualEffectView.BlendingMode = .behindWindow) {
        super.init(frame: frameRect)
        layer = CALayer()
        wantsLayer = true

        shadowLayer.fillColor = NSColor.clear.cgColor
        shadowLayer.shadowColor = NSColor.black.cgColor
        shadowLayer.shadowRadius = 16
        shadowLayer.shadowOffset = CGSize(width: 0, height: -5)
        layer?.addSublayer(shadowLayer)

        material.blendingMode = blending
        material.state = .active
        material.material = .hudWindow
        material.wantsLayer = true
        material.layer?.mask = materialMask
        material.autoresizingMask = [.width, .height]
        material.frame = bounds
        addSubview(material)

        // The other layers sit above the material, in a layer-hosting overlay view.
        let overlay = NSView(frame: bounds)
        overlay.layer = CALayer()
        overlay.wantsLayer = true
        overlay.autoresizingMask = [.width, .height]
        addSubview(overlay)
        for sub in [tintLayer, floorLayer] {
            sub.strokeColor = nil
            overlay.layer?.addSublayer(sub)
        }
        floorLayer.fillColor = NSColor.black.cgColor
        reflection.mask = reflectionMask
        reflection.startPoint = CGPoint(x: 0.5, y: 1)
        reflection.endPoint = CGPoint(x: 0.5, y: 0)
        overlay.layer?.addSublayer(reflection)
        notchBlend.mask = notchBlendMask
        overlay.layer?.addSublayer(notchBlend)
        rim.fillColor = NSColor.clear.cgColor
        rim.lineWidth = 1
        overlay.layer?.addSublayer(rim)
        apply()
    }

    required init?(coder: NSCoder) {
        fatalError("IslandBackdropView is only created in code.")
    }

    // Draw the outline at full Retina sharpness.
    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        updateScale()
    }

    override func viewDidChangeBackingProperties() {
        super.viewDidChangeBackingProperties()
        updateScale()
    }

    private func updateScale() {
        let scale = window?.backingScaleFactor ?? 2
        withoutAnimation {
            for sub in allShapeLayers + [reflection, notchBlend] as [CALayer] {
                sub.contentsScale = scale
            }
        }
    }

    private var allShapeLayers: [CAShapeLayer] {
        [shadowLayer, materialMask, tintLayer, floorLayer, reflectionMask, notchBlendMask, rim]
    }

    /// The island's corner radius from the settings.
    var cornerRadius: CGFloat { glass.cornerRadius }

    /// Re-reads the glass and size settings and redraws (no animation).
    func reloadSettings() {
        glass = GlassSettings.current().resolved()
        size = IslandSize.current()
        apply()
    }

    /// Uses these values instead of the saved ones (for the live preview).
    func show(_ glass: ResolvedGlass) {
        self.glass = glass
        apply()
    }

    func setNotchHeight(_ height: CGFloat) {
        notchHeight = height
        layoutGradients()
    }

    private func apply() {
        withoutAnimation {
            let reduceTransparency = NSWorkspace.shared.accessibilityDisplayShouldReduceTransparency
            let useMaterial = glass.usesMaterial && !reduceTransparency
            material.isHidden = !useMaterial
            // The blur only works at full opacity (a faded NSVisualEffectView stops blurring).
            material.alphaValue = 1
            material.appearance = NSAppearance(named: .darkAqua)
            // The darkest material for dark glass; the lighter HUD material for light glass.
            material.material = glass.lightMaterial ? .hudWindow : .headerView

            // Without the blur (Reduce Transparency), the glass is drawn more solid.
            let tintAlpha = useMaterial ? glass.tintAlpha : max(glass.tintAlpha, 0.85)
            tintLayer.fillColor = NSColor(white: glass.tintWhite, alpha: tintAlpha).cgColor
            floorLayer.fillColor = NSColor(white: 0, alpha: glass.contrastFloor).cgColor
            floorLayer.isHidden = glass.contrastFloor <= 0.001

            reflection.colors = [
                NSColor(white: 1, alpha: glass.reflectionAlpha).cgColor,
                NSColor(white: 1, alpha: glass.reflectionAlpha * 0.25).cgColor,
                NSColor(white: 1, alpha: 0).cgColor,
            ]
            reflection.locations = [0, 0.35, 0.7]
            reflection.isHidden = glass.reflectionAlpha <= 0.001

            rim.strokeColor = NSColor(white: 1, alpha: glass.borderAlpha).cgColor
            rim.isHidden = glass.borderAlpha <= 0.001

            notchBlend.colors = [NSColor.black.cgColor, NSColor.black.cgColor, NSColor.black.withAlphaComponent(0).cgColor]

            shadowLayer.shadowOpacity = glass.shadowOpacity
        }
        layoutGradients()
    }

    private func layoutGradients() {
        withoutAnimation {
            reflection.frame = bounds
            reflectionMask.frame = reflection.bounds
            notchBlend.frame = bounds
            notchBlendMask.frame = notchBlend.bounds
            // Solid black down to the notch's bottom edge, then fading over 14 pt.
            let height = max(bounds.height, 1)
            let solidEnd = min(1, notchHeight / height)
            let fadeEnd = min(1, (notchHeight + 14) / height)
            notchBlend.startPoint = CGPoint(x: 0.5, y: 1)
            notchBlend.endPoint = CGPoint(x: 0.5, y: 0)
            notchBlend.locations = [0, NSNumber(value: Double(solidEnd)), NSNumber(value: Double(fadeEnd))]
        }
    }

    override func layout() {
        super.layout()
        withoutAnimation {
            for sub in allShapeLayers where sub !== materialMask {
                sub.frame = bounds
            }
            materialMask.frame = material.bounds
        }
        layoutGradients()
    }

    /// Sets the outline straight away, with no animation.
    func setShape(_ path: CGPath) {
        withoutAnimation {
            for sub in allShapeLayers {
                sub.removeAllAnimations()
                sub.frame = bounds
                sub.path = path
            }
            shadowLayer.shadowPath = path
            shadowLayer.removeAllAnimations()
        }
        layoutGradients()
        currentPath = path
    }

    /// Springs the outline to a new shape. "Bouncy" overshoots a little, like on iPhone.
    func morph(to path: CGPath, bouncy: Bool) {
        let start = (rim.presentation() ?? rim).path ?? currentPath ?? path
        currentPath = path
        withoutAnimation {
            for sub in allShapeLayers {
                sub.path = path
            }
            shadowLayer.shadowPath = path
        }
        guard let spring = size.spring(bouncy: bouncy) else { return } // "Instant"
        for sub in allShapeLayers {
            sub.add(springAnimation("path", from: start, to: path, spring), forKey: "path")
        }
        shadowLayer.add(springAnimation("shadowPath", from: start, to: path, spring), forKey: "shadowPath")
    }

    /// How long a morph takes with the current settings (to time the content fades).
    var morphDuration: TimeInterval {
        guard let spring = size.spring(bouncy: false) else { return 0 }
        return TimeInterval(springAnimation("path", from: currentPath, to: currentPath, spring).settlingDuration)
    }

    private func springAnimation(_ keyPath: String, from: CGPath?, to: CGPath?,
                                 _ spring: (stiffness: CGFloat, dampingRatio: CGFloat)) -> CASpringAnimation {
        let animation = CASpringAnimation(keyPath: keyPath)
        animation.fromValue = from
        animation.toValue = to
        animation.mass = 1
        animation.stiffness = spring.stiffness
        animation.damping = 2 * spring.dampingRatio * spring.stiffness.squareRoot()
        animation.initialVelocity = 0
        animation.duration = animation.settlingDuration
        return animation
    }

    private func withoutAnimation(_ changes: () -> Void) {
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        changes()
        CATransaction.commit()
    }
}
