//
//  IslandView.swift
//  SpiderNotch
//
//  The black island that grows out of the notch. It shows the app switcher,
//  Now Playing, or the Cocoon (files you keep handy). The black shape is a Core Animation layer
//  whose outline springs from notch-size to full size (and back), and from one
//  size to another when it switches between the two, just like on iPhone.
//

import AppKit
import QuartzCore
import SwiftUI

enum IslandMode {
    case apps
    case nowPlaying
    /// The Cocoon: files you keep handy (CocoonView).
    case files
    /// Quick Settings: sticker, glass, size and performance (QuickSettingsView).
    case controls
}

/// Which tabs show beside the notch.
struct IslandTabs: Equatable {
    var media = false
    var cocoon = false
    var controls = false

    static let none = IslandTabs()
    var any: Bool { media || cocoon || controls }
}

@MainActor
final class IslandView: NSView {
    let switcher: AppSwitcherView
    let nowPlaying: NowPlayingView
    let cocoon: NSHostingView<CocoonView>
    let controls: NSHostingView<QuickSettingsView>
    private let backdrop: IslandBackdropView
    /// Little tabs on either side of the notch: Now Playing ⟷ Cocoon.
    private let mediaTab = IslandButton(symbol: "music.note", size: 12)
    private let cocoonTab = IslandButton(symbol: "circle.hexagongrid.fill", size: 12)
    private let controlsTab = IslandButton(symbol: "slider.horizontal.3", size: 12)
    /// You clicked one of the tabs.
    var onSelectTab: (@MainActor (IslandMode) -> Void)?
    private(set) var mode: IslandMode = .apps
    /// Clicks that land beside the island (in its shadow) go here, so the
    /// character hanging below can still be clicked.
    var onClickOutside: (@MainActor (NSPoint) -> Void)?
    private var islandRect = NSRect.zero

    init(frame frameRect: NSRect, apps: RunningApps) {
        switcher = AppSwitcherView(frame: .zero, apps: apps)
        nowPlaying = NowPlayingView(frame: .zero)
        cocoon = NSHostingView(rootView: CocoonView(model: CocoonModel.shared))
        controls = NSHostingView(rootView: QuickSettingsView(model: QuickSettingsModel.shared))
        backdrop = IslandBackdropView(frame: NSRect(origin: .zero, size: frameRect.size))
        super.init(frame: frameRect)
        wantsLayer = true
        cocoon.appearance = NSAppearance(named: .darkAqua)
        controls.appearance = NSAppearance(named: .darkAqua)
        addSubview(backdrop)
        for view in [switcher, nowPlaying, cocoon, controls] as [NSView] {
            addSubview(view)
            view.alphaValue = 0
            view.isHidden = true
        }
        mediaTab.onPress = { [weak self] in self?.onSelectTab?(.nowPlaying) }
        cocoonTab.onPress = { [weak self] in self?.onSelectTab?(.files) }
        controlsTab.onPress = { [weak self] in self?.onSelectTab?(.controls) }
        mediaTab.toolTip = "Now Playing"
        cocoonTab.toolTip = "Cocoon: your files"
        controlsTab.toolTip = "Quick Settings"
        for tab in [mediaTab, cocoonTab, controlsTab] {
            tab.isHidden = true
            tab.alphaValue = 0
            addSubview(tab)
        }
    }

    private var tabs = IslandTabs.none

    /// Shows the tabs beside the notch: Now Playing on the left (while something
    /// plays), the Cocoon and Quick Settings on the right.
    func setTabs(_ available: IslandTabs, metrics: IslandMetrics) {
        let side: CGFloat = 26
        let y = metrics.notchRect.midY - side / 2
        mediaTab.frame = NSRect(x: metrics.notchRect.minX - side - 12, y: y, width: side, height: side)
        // Cocoon right next to the notch; Quick Settings beside it (or in its place).
        let firstRight = metrics.notchRect.maxX + 12
        cocoonTab.frame = NSRect(x: firstRight, y: y, width: side, height: side)
        let controlsX = available.cocoon ? firstRight + side + 6 : firstRight
        controlsTab.frame = NSRect(x: controlsX, y: y, width: side, height: side)
        tabs = available
        mediaTab.isHidden = !available.media
        cocoonTab.isHidden = !available.cocoon
        controlsTab.isHidden = !available.controls
        updateTabHighlight()
    }

    /// The tab for what's showing is bright; the others are dimmed.
    private func updateTabHighlight() {
        // Only show tabs when there's somewhere else to go.
        let count = [tabs.media, tabs.cocoon, tabs.controls].filter { $0 }.count
        let show = count >= 2 || (count == 1 && !isShowingOnlyTab)
        NSAnimationContext.runAnimationGroup { context in
            context.duration = 0.2
            mediaTab.animator().alphaValue = show && tabs.media ? (mode == .nowPlaying ? 1 : 0.4) : 0
            cocoonTab.animator().alphaValue = show && tabs.cocoon ? (mode == .files ? 1 : 0.4) : 0
            controlsTab.animator().alphaValue = show && tabs.controls ? (mode == .controls ? 1 : 0.4) : 0
        }
    }

    /// True when the one available tab is the view already showing.
    private var isShowingOnlyTab: Bool {
        (tabs.media && mode == .nowPlaying) || (tabs.cocoon && mode == .files) || (tabs.controls && mode == .controls)
    }

    required init?(coder: NSCoder) {
        fatalError("IslandView is only created in code.")
    }

    private var moveTracking: NSTrackingArea?

    // Makes sure mouse moves over the island are always reported, so it knows
    // you're still using it.
    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let old = moveTracking {
            removeTrackingArea(old)
        }
        let area = NSTrackingArea(rect: .zero,
                                  options: [.mouseMoved, .activeAlways, .inVisibleRect],
                                  owner: self,
                                  userInfo: nil)
        addTrackingArea(area)
        moveTracking = area
    }

    override func mouseDown(with event: NSEvent) {
        let point = convert(event.locationInWindow, from: nil)
        if !islandRect.contains(point), let window = window {
            onClickOutside?(window.convertPoint(toScreen: event.locationInWindow))
        }
    }

    private func content(for mode: IslandMode) -> NSView {
        switch mode {
        case .apps: return switcher
        case .nowPlaying: return nowPlaying
        case .files: return cocoon
        case .controls: return controls
        }
    }

    /// Puts content where the metrics say, scaled to the island size setting.
    private func place(_ view: NSView, metrics: IslandMetrics) {
        view.frame = metrics.contentRect
        if abs(metrics.scale - 1) > 0.001 {
            // A bounds size different from the frame size scales the drawing (and clicks).
            view.bounds = NSRect(origin: .zero, size: metrics.contentSize)
        }
    }

    /// The island's outline when fully open.
    private func openShape(_ metrics: IslandMetrics) -> CGPath {
        IslandShape.island(metrics.islandRect, cornerRadius: backdrop.cornerRadius * min(max(metrics.scale, 0.85), 1.25))
    }

    /// Glass or size settings changed while the island is open: redraw and resize.
    func relayout(with metrics: IslandMetrics) {
        islandRect = metrics.islandRect
        backdrop.frame = bounds
        backdrop.reloadSettings()
        backdrop.setNotchHeight(metrics.notchRect.height)
        backdrop.morph(to: openShape(metrics), bouncy: false)
        place(content(for: mode), metrics: metrics)
        setTabs(tabs, metrics: metrics)
    }

    /// Starts and stops whatever the content needs while it's on screen.
    private func willShow(_ mode: IslandMode) {
        switch mode {
        case .apps:
            switcher.reloadApps()
            switcher.scrollToActive()
        case .nowPlaying:
            nowPlaying.startTicking()
        case .files:
            CocoonModel.shared.willAppear()
        case .controls:
            QuickSettingsModel.shared.willAppear()
        }
    }

    private func didHide(_ mode: IslandMode) {
        switch mode {
        case .apps: break
        case .nowPlaying: nowPlaying.stopTicking()
        case .files: CocoonModel.shared.didDisappear()
        case .controls: QuickSettingsModel.shared.didDisappear()
        }
    }

    /// Grows the island out of the notch, then fades its content in.
    func expand(with metrics: IslandMetrics, mode: IslandMode) {
        self.mode = mode
        islandRect = metrics.islandRect
        backdrop.frame = bounds
        backdrop.reloadSettings()
        backdrop.setNotchHeight(metrics.notchRect.height)
        backdrop.setShape(IslandShape.notch(metrics.notchRect))
        backdrop.morph(to: openShape(metrics), bouncy: true)

        let shown = content(for: mode)
        for other in [switcher, nowPlaying, cocoon, controls] as [NSView] where other !== shown {
            other.isHidden = true
            other.alphaValue = 0
        }
        place(shown, metrics: metrics)
        shown.isHidden = false
        shown.alphaValue = 0
        willShow(mode)

        Task { @MainActor [weak self] in
            // Wait until the island has mostly opened.
            try? await Task.sleep(nanoseconds: 140_000_000)
            self?.fadeIn(shown)
        }
    }

    /// Switches between Now Playing and the app switcher while open: the island
    /// springs to its new size and the content cross-fades.
    func switchMode(to newMode: IslandMode, metrics: IslandMetrics) {
        guard newMode != mode else { return }
        let old = content(for: mode)
        let new = content(for: newMode)
        let oldMode = mode
        mode = newMode
        islandRect = metrics.islandRect
        backdrop.morph(to: openShape(metrics), bouncy: true)
        didHide(oldMode)
        willShow(newMode)
        updateTabHighlight()
        fadeOut(old)
        place(new, metrics: metrics)
        new.isHidden = false
        new.alphaValue = 0
        Task { @MainActor [weak self] in
            try? await Task.sleep(nanoseconds: 120_000_000)
            self?.fadeIn(new)
        }
    }

    /// Fades content in. (Kept as a plain, non-async function on purpose:
    /// inside async code Swift would pick the "async" version of this animation call.)
    private func fadeIn(_ view: NSView) {
        NSAnimationContext.runAnimationGroup { context in
            context.duration = 0.22
            context.timingFunction = CAMediaTimingFunction(name: .easeOut)
            view.animator().alphaValue = 1
        }
    }

    private func fadeOut(_ view: NSView) {
        NSAnimationContext.runAnimationGroup { context in
            context.duration = 0.1
            view.animator().alphaValue = 0
        } completionHandler: {
            MainActor.assumeIsolated {
                if view.alphaValue == 0 {
                    view.isHidden = true
                }
            }
        }
    }

    /// Fades the content out and shrinks the island back into the notch.
    func collapse(with metrics: IslandMetrics, completion: @escaping @MainActor @Sendable () -> Void) {
        didHide(mode)
        let shown = content(for: mode)
        NSAnimationContext.runAnimationGroup { context in
            context.duration = 0.12
            shown.animator().alphaValue = 0
            mediaTab.animator().alphaValue = 0
            cocoonTab.animator().alphaValue = 0
            controlsTab.animator().alphaValue = 0
        }
        backdrop.morph(to: IslandShape.notch(metrics.notchRect), bouncy: false)
        // Wait for the shrink to finish (it follows the island animation speed).
        let wait = min(max(backdrop.morphDuration, 0.15), 0.9)
        Task { @MainActor in
            try? await Task.sleep(nanoseconds: UInt64(wait * 1_000_000_000))
            completion()
        }
    }
}

/// The island's outline: a flat top that melts into the top edge of the screen,
/// small curved "shoulders" where it meets the menu bar, and round bottom corners.
/// Every outline is built from the same pieces, so Core Animation can morph
/// smoothly between the notch-sized one and the big ones.
enum IslandShape {
    static func notch(_ rect: NSRect) -> CGPath {
        path(in: rect, cornerRadius: min(10, rect.height / 2), shoulder: 6)
    }

    static func island(_ rect: NSRect, cornerRadius: CGFloat = 30) -> CGPath {
        path(in: rect, cornerRadius: cornerRadius, shoulder: 10)
    }

    static func path(in rect: NSRect, cornerRadius: CGFloat, shoulder: CGFloat) -> CGPath {
        let s = max(0.5, shoulder)
        let r = max(0.5, min(cornerRadius, rect.height - s - 0.5, rect.width / 2 - 0.5))
        let k: CGFloat = 0.5523 // makes a cubic curve look like a quarter circle
        let left = rect.minX
        let right = rect.maxX
        let top = rect.maxY
        let bottom = rect.minY

        let path = CGMutablePath()
        path.move(to: CGPoint(x: left - s, y: top))
        path.addQuadCurve(to: CGPoint(x: left, y: top - s), control: CGPoint(x: left, y: top))
        path.addLine(to: CGPoint(x: left, y: bottom + r))
        path.addCurve(to: CGPoint(x: left + r, y: bottom),
                      control1: CGPoint(x: left, y: bottom + r - k * r),
                      control2: CGPoint(x: left + r - k * r, y: bottom))
        path.addLine(to: CGPoint(x: right - r, y: bottom))
        path.addCurve(to: CGPoint(x: right, y: bottom + r),
                      control1: CGPoint(x: right - r + k * r, y: bottom),
                      control2: CGPoint(x: right, y: bottom + r - k * r))
        path.addLine(to: CGPoint(x: right, y: top - s))
        path.addQuadCurve(to: CGPoint(x: right + s, y: top), control: CGPoint(x: right, y: top))
        path.closeSubpath()
        return path
    }
}
