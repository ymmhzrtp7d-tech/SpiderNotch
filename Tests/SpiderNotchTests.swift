//
//  SpiderNotchTests.swift
//  SpiderNotch unit tests
//
//  A tiny test runner that needs only the Command Line Tools (no Xcode, no
//  XCTest). scripts/test.sh compiles it together with every app source file,
//  with -D SPIDERNOTCH_TESTS so the app's own @main is left out.
//
//  Add a test: write a `func testSomething()` below and list it in `all`.
//

import AppKit

@main
@MainActor
enum TestRunner {
    static var failures = 0
    static var checks = 0

    static func expect(_ condition: @autoclosure () -> Bool, _ message: String,
                       file: StaticString = #fileID, line: UInt = #line) {
        checks += 1
        if !condition() {
            failures += 1
            print("  ✗ \(message) (\(file):\(line))")
        }
    }

    static let all: [(String, () -> Void)] = [
        ("Stage layout keeps the character inside its window", testStageLayout),
        ("Stage layout works for every entrance style and position", testStageLayoutVariants),
        ("Notch hot zone surrounds the notch", testHotZone),
        ("App links point at the GitHub repository", testAppLinks),
        ("Default settings are sensible", testDefaults),
        ("Hovering opens the island even when nothing plays", testHoverIslandWithoutMedia),
        ("The notch handle only shows on screens without a notch", testNotchHandle),
        ("Cocoon adds, pins, rearranges and removes without touching files", testCocoonBasics),
        ("Cocoon remembers its files after restarting", testCocoonPersistence),
        ("Cocoon follows moved files and notices missing ones", testCocoonMovedAndMissing),
        ("Cocoon lets old recent files expire, keeps pinned ones", testCocoonExpiry),
        ("Recent downloads: newest first, skips unfinished", testRecentDownloads),
        ("Version numbers compare correctly", testVersionCompare),
        ("Updates are labelled major / features / fixes", testUpdateKind),
        ("Release notes highlights from Markdown and HTML", testReleaseHighlights),
        ("GitHub release list is read correctly", testGitHubReleases),
        ("Liquid Glass keeps text readable at every setting", testGlassReadability),
        ("Glass presets and the classic solid look", testGlassPresets),
        ("Island sizes fit on every screen and below the notch", testIslandSizesFit),
        ("Island presets keep their order and sizes", testIslandPresets),
        ("Hiding or stilling the sticker keeps everything else", testStickerVisibilityAndMotion),
        ("Reset customization never touches files or stickers", testResetCustomization),
        ("Energy Modes are read correctly from pmset", testEnergyModeParsing),
        ("Profiles only offer what the Mac supports", testProfileSupport),
        ("Sensor values are decoded, junk is ignored", testSensorDecoding),
        ("Fan helper requests are strict", testFanRequests),
        ("Fan speeds always stay between minimum and maximum", testFanTargets),
        ("Fans go back to automatic when it's unsafe", testFanSafety),
        ("The fan helper can only write fan keys", testFanWriteAllowList),
    ]

    static func main() {
        for (name, test) in all {
            let before = failures
            test()
            print(failures == before ? "✓ \(name)" : "✗ \(name)")
        }
        print("\n\(checks) checks, \(failures) failed")
        exit(failures == 0 ? 0 : 1)
    }

    // MARK: - Helpers

    static func makeSticker(width: Int = 120, height: Int = 100) -> Sticker {
        let context = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: 0,
                                space: CGColorSpaceCreateDeviceRGB(),
                                bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
        context.setFillColor(CGColor(red: 0, green: 0, blue: 0, alpha: 1))
        context.fill(CGRect(x: 0, y: 0, width: width, height: height))
        return Sticker(image: context.makeImage()!, blinkImage: nil, happyImage: nil,
                       anchor: CGPoint(x: 0.5, y: 1))
    }

    static func makeGeometry() -> NotchGeometry {
        // A 14-inch MacBook Pro style screen.
        let screen = NSRect(x: 0, y: 0, width: 1512, height: 982)
        let notch = NSRect(x: 1512 / 2 - 100, y: 982 - 32, width: 200, height: 32)
        return NotchGeometry(screenFrame: screen, notchRect: notch, isHardwareNotch: true, backingScale: 2)
    }

    static func settings(entrance: EntranceStyle = .thread, position: StickerPosition = .center) -> SpiderSettings {
        SpiderSettings(enabled: true, stickerSize: 78, webLength: 72, swing: 1, bounce: 0.55, virtualNotch: true,
                       speed: 1, entrance: entrance, floatAmount: 1, border: .white, position: position,
                       characterID: "builtin:spider", nowPlaying: true)
    }

    // MARK: - Tests

    static func testStageLayout() {
        let geometry = makeGeometry()
        let layout = StageLayout(geometry: geometry, settings: settings(), sticker: makeSticker())
        expect(layout.panelFrame.width > 0 && layout.panelFrame.height > 0, "panel has a size")
        expect(layout.panelFrame.maxY <= geometry.screenFrame.maxY + 0.5, "panel doesn't go above the screen")
        expect(layout.hiddenY > layout.hangingY, "hidden position is above the hanging position")
        expect(abs(layout.stickerSize.height - 78) < 0.5, "sticker is as tall as the setting")
        expect(layout.maxSwingAngle > 0 && layout.maxSwingAngle < .pi / 2, "swing angle is reasonable")
    }

    static func testStageLayoutVariants() {
        let geometry = makeGeometry()
        for entrance in [EntranceStyle.thread, .peek, .pop] {
            for position in [StickerPosition.left, .center, .right] {
                let layout = StageLayout(geometry: geometry, settings: settings(entrance: entrance, position: position),
                                         sticker: makeSticker())
                expect(layout.panelFrame.intersects(geometry.notchRect), "\(entrance)/\(position): window covers the notch")
                expect(layout.notchMidX >= 0 && layout.notchMidX <= layout.panelFrame.width,
                       "\(entrance)/\(position): notch middle is inside the window")
            }
        }
        let open = StageLayout(geometry: geometry, settings: settings(), sticker: makeSticker(), extraDrop: 80)
        let closed = StageLayout(geometry: geometry, settings: settings(), sticker: makeSticker())
        expect(open.hangingY < closed.hangingY, "the character hangs lower while the island is open")
    }

    static func testHotZone() {
        let geometry = makeGeometry()
        expect(geometry.hotZone.contains(geometry.notchRect), "hot zone contains the notch")
        expect(geometry.hotZone.maxY > geometry.screenFrame.maxY, "hot zone reaches past the top edge")
    }

    static func testAppLinks() {
        expect(AppInfo.repository.contains("/"), "repository looks like owner/name")
        expect(AppInfo.repositoryURL.host == "github.com", "repository is on GitHub")
        expect(AppInfo.releasesURL.absoluteString.hasSuffix("/releases"), "releases link")
        let bug = AppInfo.bugReportURL.absoluteString
        expect(bug.contains("issues/new") && bug.contains("template=bug_report.yml"), "bug report link uses the form")
        expect(AppInfo.featureRequestURL.absoluteString.contains("feature_request.yml"), "feature request link")
    }

    // MARK: - Cocoon

    /// A fresh temporary folder with a few files to play with.
    static func makeSandbox() -> (folder: URL, files: [URL]) {
        let folder = FileManager.default.temporaryDirectory
            .appendingPathComponent("SpiderNotchTests-\(UUID().uuidString)", isDirectory: true)
        let docs = folder.appendingPathComponent("Docs", isDirectory: true)
        try! FileManager.default.createDirectory(at: docs, withIntermediateDirectories: true)
        let a = docs.appendingPathComponent("Report.pdf")
        let b = docs.appendingPathComponent("Photo.png")
        let c = docs.appendingPathComponent("Project", isDirectory: true)
        try! Data("pdf".utf8).write(to: a)
        try! Data("png".utf8).write(to: b)
        try! FileManager.default.createDirectory(at: c, withIntermediateDirectories: true)
        return (folder, [a, b, c])
    }

    static func testCocoonBasics() {
        let (folder, files) = makeSandbox()
        defer { try? FileManager.default.removeItem(at: folder) }
        let store = CocoonStore(folder: folder.appendingPathComponent("Support"))
        let added = store.add(files)
        expect(added.count == 3 && store.items.count == 3, "three items added (including a folder)")
        expect(store.items.contains { $0.isDirectory && $0.name == "Project" }, "folder is recognised")
        expect(store.add([files[0]]).count == 1 && store.items.count == 3, "adding the same file again doesn't duplicate it")
        expect(store.add([folder.appendingPathComponent("nope.txt")]).isEmpty, "files that don't exist are ignored")

        let report = store.items.first { $0.name == "Report.pdf" }!
        let photo = store.items.first { $0.name == "Photo.png" }!
        store.setPinned([report.id, photo.id], true)
        expect(store.pinned.count == 2 && store.items.first?.pinned == true, "pinned files come first")
        let firstPinned = store.pinned[0].id
        store.move(store.pinned[1].id, to: firstPinned)
        expect(store.pinned[1].id == firstPinned, "drag to rearrange pinned files")
        let projectID = store.recent[0].id
        store.move(projectID, to: firstPinned)
        expect(store.recent.first?.id == projectID, "a recent file can't be dragged among pinned ones")

        store.setPinned([report.id], false)
        expect(store.recent.contains { $0.id == report.id }, "unpinned files become recent")
        store.clearRecent()
        expect(store.items.map(\.name) == ["Photo.png"], "Clear Recent keeps pinned files")
        store.remove(Set(store.items.map(\.id)))
        expect(store.isEmpty, "remove empties the Cocoon")
        for file in files {
            expect(FileManager.default.fileExists(atPath: file.path), "original \(file.lastPathComponent) still exists")
        }
        expect(CocoonKind.of(files[0], isDirectory: false) == .pdf, "PDF kind")
        expect(CocoonKind.of(files[1], isDirectory: false) == .image, "image kind")
        expect(CocoonKind.of(files[2], isDirectory: true) == .folder, "folder kind")
    }

    static func testCocoonPersistence() {
        let (folder, files) = makeSandbox()
        defer { try? FileManager.default.removeItem(at: folder) }
        let support = folder.appendingPathComponent("Support")
        let store = CocoonStore(folder: support)
        store.add([files[0]], pin: true)
        store.add([files[1]])
        let reopened = CocoonStore(folder: support)
        expect(reopened.items.count == 2, "both files are back after a restart")
        expect(reopened.pinned.first?.name == "Report.pdf", "pinned stays pinned")
        expect(reopened.recent.first?.name == "Photo.png", "recent stays recent")

        try! Data("not json".utf8).write(to: support.appendingPathComponent("Cocoon.json"))
        let broken = CocoonStore(folder: support)
        expect(broken.isEmpty, "an unreadable file doesn't crash")
        expect(FileManager.default.fileExists(atPath: support.appendingPathComponent("Cocoon.unreadable.json").path),
               "and a copy of it is kept")
    }

    static func testCocoonMovedAndMissing() {
        let (folder, files) = makeSandbox()
        defer { try? FileManager.default.removeItem(at: folder) }
        let store = CocoonStore(folder: folder.appendingPathComponent("Support"))
        store.add([files[0], files[1]])
        let moved = files[0].deletingLastPathComponent().appendingPathComponent("Report (final).pdf")
        try! FileManager.default.moveItem(at: files[0], to: moved)
        try! FileManager.default.removeItem(at: files[1])
        store.refresh()
        let report = store.items.first { $0.path.hasSuffix(".pdf") }
        expect(report?.path == moved.standardizedFileURL.path, "follows a renamed file")
        expect(report?.name == "Report (final).pdf", "shows the new name")
        expect(store.missing.count == 1, "notices the deleted file")
        if let photo = store.items.first(where: { $0.name == "Photo.png" }) {
            expect(store.currentURL(for: photo) == nil, "a missing file has no location")
        }
    }

    static func testCocoonExpiry() {
        let (folder, files) = makeSandbox()
        defer { try? FileManager.default.removeItem(at: folder) }
        let key = Preferences.Key.cocoonRecentHours
        UserDefaults.standard.set(24.0, forKey: key)
        defer { UserDefaults.standard.removeObject(forKey: key) }
        let support = folder.appendingPathComponent("Support")
        let start = Date()
        let store = CocoonStore(folder: support, now: { start })
        store.add([files[0]], pin: true)
        store.add([files[1]])
        let later = CocoonStore(folder: support, now: { start.addingTimeInterval(2 * 24 * 3600) })
        later.refresh()
        expect(later.items.map(\.name) == ["Report.pdf"], "recent file expired after a day, pinned stayed")
        UserDefaults.standard.set(0.0, forKey: key)
        let keepAll = CocoonStore(folder: support, now: { start.addingTimeInterval(30 * 24 * 3600) })
        keepAll.add([files[1]])
        keepAll.refresh()
        expect(keepAll.items.count == 2, "“Until I clear them” keeps recent files")
    }

    static func testRecentDownloads() {
        let (folder, _) = makeSandbox()
        defer { try? FileManager.default.removeItem(at: folder) }
        let downloads = folder.appendingPathComponent("Downloads", isDirectory: true)
        try! FileManager.default.createDirectory(at: downloads, withIntermediateDirectories: true)
        for (index, name) in ["old.zip", "new.pdf", "partial.crdownload"].enumerated() {
            let url = downloads.appendingPathComponent(name)
            try! Data().write(to: url)
            try! FileManager.default.setAttributes([.creationDate: Date().addingTimeInterval(Double(index) * 60)], ofItemAtPath: url.path)
        }
        let newest = RecentDownloads.newest(limit: 5, in: downloads).map(\.lastPathComponent)
        expect(!newest.contains("partial.crdownload"), "unfinished downloads are skipped")
        expect(Set(newest) == ["old.zip", "new.pdf"], "finished downloads are listed")
    }

    // MARK: - Updates

    static func testVersionCompare() {
        expect(ReleaseNotes.compare("1.10.0", "1.9.2") == .orderedDescending, "1.10.0 > 1.9.2")
        expect(ReleaseNotes.compare("1.4.0", "1.4.0-beta.2") == .orderedDescending, "release > beta")
        expect(ReleaseNotes.compare("1.4.0-beta.10", "1.4.0-beta.2") == .orderedDescending, "beta.10 > beta.2")
        expect(ReleaseNotes.compare("v1.3.0", "1.3") == .orderedSame, "v1.3.0 == 1.3")
        expect(ReleaseNotes.compare("1.3.0", "1.4.0") == .orderedAscending, "1.3.0 < 1.4.0")
    }

    static func testUpdateKind() {
        expect(ReleaseNotes.kind(from: "1.3.0", to: "2.0.0") == .major, "major")
        expect(ReleaseNotes.kind(from: "1.3.0", to: "1.4.0") == .feature, "features")
        expect(ReleaseNotes.kind(from: "1.3.0", to: "1.3.1") == .fixes, "fixes")
    }

    static func testReleaseHighlights() {
        let markdown = "- **Cocoon**: keep files handy.\n  More text.\n- Fixed a [bug](https://x.y).\n\n---\n\n- Download below"
        let lines = ReleaseNotes.highlights(fromMarkdown: markdown)
        expect(lines == ["Cocoon: keep files handy. More text.", "Fixed a bug."], "markdown bullets, joined and cleaned")
        let html = "<ul><li><b>Cocoon</b>: files &amp; more</li><li>Fix</li></ul>"
        expect(ReleaseNotes.highlights(fromHTML: html) == ["Cocoon: files & more", "Fix"], "html bullets")
        expect(ReleaseNotesText.bullets(markdown).count == 2, "release notes view stops at the download part")
    }

    static func testGitHubReleases() {
        let json = """
        [{"tag_name":"v1.4.0","name":"SpiderNotch 1.4.0","published_at":"2026-11-07T10:00:00Z","body":"- New","html_url":"https://github.com/a/b/releases/tag/v1.4.0","prerelease":false,"draft":false},
         {"tag_name":"v1.5.0-beta.1","name":"Beta","published_at":"2026-11-08T10:00:00Z","body":"","prerelease":true,"draft":false},
         {"tag_name":"v9.0.0","draft":true}]
        """
        let releases = ReleaseNotes.parseGitHubReleases(Data(json.utf8))
        expect(releases.count == 2, "drafts are skipped")
        expect(releases.first?.version == "1.4.0" && releases.first?.date != nil, "version and date")
        expect(releases.last?.isPrerelease == true, "betas are marked")
    }

    static func testHoverIslandWithoutMedia() {
        // Nothing playing (Music, Spotify and browsers closed): the file hub opens.
        expect(HoverIsland.choose(enabled: true, mediaAvailable: false, cocoonOnHover: true) == .files,
               "no media → the Cocoon opens")
        // Something playing: Now Playing first (the Cocoon is a tab away).
        expect(HoverIsland.choose(enabled: true, mediaAvailable: true, cocoonOnHover: true) == .nowPlaying,
               "media → Now Playing")
        expect(HoverIsland.choose(enabled: true, mediaAvailable: true, cocoonOnHover: false) == .nowPlaying,
               "media with the Cocoon off → Now Playing")
        // Only switched off by the person, never by media stopping.
        expect(HoverIsland.choose(enabled: true, mediaAvailable: false, cocoonOnHover: false) == .none,
               "Cocoon hover switched off and nothing playing → just the character")
        expect(HoverIsland.choose(enabled: false, mediaAvailable: true, cocoonOnHover: true) == .none,
               "SpiderNotch disabled → nothing")
        // The defaults open the Cocoon on hover.
        expect(Preferences.Default.cocoonEnabled && Preferences.Default.cocoonOpenOnHover,
               "Cocoon and open-on-hover are on by default")
    }

    static func testNotchHandle() {
        let real = makeGeometry()
        expect(NotchHandle.frame(for: real) == nil, "no handle on a real notch")
        let screen = NSRect(x: 0, y: 0, width: 2560, height: 1440)
        let pretend = NotchGeometry(screenFrame: screen, notchRect: NSRect(x: 1190, y: 1416, width: 180, height: 24),
                                    isHardwareNotch: false, backingScale: 2)
        if let frame = NotchHandle.frame(for: pretend) {
            expect(abs(frame.midX - 1280) < 0.5, "handle is centred on the pretend notch")
            expect(frame.maxY <= screen.maxY && frame.minY >= pretend.notchRect.minY, "handle sits in the menu bar")
            expect(pretend.hotZone.intersects(frame), "hovering the handle reaches the island's hot zone")
        } else {
            expect(false, "a screen without a notch gets a handle")
        }
    }

    static func testDefaults() {
        expect(Preferences.Default.characterID == "builtin:spider", "the spider is the default character")
        expect(Preferences.Default.stickerSize >= 40 && Preferences.Default.stickerSize <= 160, "default size in range")
        expect(Preferences.Default.enabled, "enabled by default")
        expect(Preferences.Default.cocoonEnabled && !Preferences.Default.cocoonShowDownloads,
               "Cocoon on, Downloads off until you allow it")
    }

    // MARK: - 1.5: glass, size, sticker, performance

    static func testGlassReadability() {
        for transparency in GlassTransparency.allCases {
            for tint in GlassTint.allCases {
                for intensity in [0.0, 0.5, 1.0] {
                    for white in [0.0, 1.0] {
                        var glass = GlassSettings(transparency: transparency, tint: tint, intensity: intensity)
                        let preset = transparency.presetValues
                        glass.blur = preset.blur
                        glass.opacity = preset.opacity
                        glass.whiteTint = white
                        let resolved = glass.resolved()
                        expect(resolved.worstCaseLightness <= ResolvedGlass.maxLightness + 0.001,
                               "\(transparency)/\(tint)/\(intensity)/\(white): text readable (\(resolved.worstCaseLightness))")
                        expect(resolved.contrastFloor >= 0 && resolved.contrastFloor <= 0.9, "floor in range")
                    }
                }
            }
        }
        // Extreme slider values too.
        let extreme = GlassSettings(transparency: .clear, tint: .white, intensity: 1, blur: 0, opacity: 1, whiteTint: 1)
        let dark = GlassSettings().resolved()
        expect(dark.usesMaterial && dark.contrastFloor < 0.05, "the default dark frosted glass needs no extra shade")
        expect(extreme.resolved().worstCaseLightness <= ResolvedGlass.maxLightness + 0.001, "solid white glass still gets a readable shade")
    }

    static func testGlassPresets() {
        let defaults = UserDefaults(suiteName: "SpiderNotchTests.glass")!
        defaults.removePersistentDomain(forName: "SpiderNotchTests.glass")
        GlassSettings.choose(.opaque, in: defaults)
        let glass = GlassSettings.current(defaults)
        expect(glass.transparency == .opaque, "transparency saved")
        expect(glass.opacity == GlassTransparency.opaque.presetValues.opacity, "picking a transparency sets opacity")
        expect(GlassSettings.current(defaults).cornerRadius == 30, "default corner radius")
        let solid = GlassSettings(transparency: .solid).resolved()
        expect(!solid.usesMaterial && solid.tintAlpha == 1 && solid.tintWhite < 0.1, "Solid is the classic black island")
        let transparent = GlassSettings(transparency: .transparent, blur: 0, opacity: 0).resolved()
        expect(!transparent.usesMaterial, "fully transparent uses no blur")
        defaults.set(5.0, forKey: Preferences.Key.glassIntensity)
        expect(GlassSettings.current(defaults).intensity == 1, "out-of-range values are clamped")
        defaults.removePersistentDomain(forName: "SpiderNotchTests.glass")
    }

    static func testIslandSizesFit() {
        let screens: [NotchGeometry] = [
            makeGeometry(),
            // 13" MacBook Air
            NotchGeometry(screenFrame: NSRect(x: 0, y: 0, width: 1470, height: 956),
                          notchRect: NSRect(x: 735 - 92, y: 956 - 32, width: 184, height: 32), isHardwareNotch: true, backingScale: 2),
            // A small external display with the pretend notch
            NotchGeometry(screenFrame: NSRect(x: 1512, y: 0, width: 1024, height: 640),
                          notchRect: NSRect(x: 1512 + 512 - 90, y: 640 - 25, width: 180, height: 25), isHardwareNotch: false, backingScale: 1),
        ]
        let contents = [NowPlayingMetrics.contentSize, CocoonMetrics.contentSize, QuickSettingsMetrics.contentSize,
                        IslandMetrics.appsContentSize(appCount: 40)]
        for geometry in screens {
            for preset in IslandPreset.allCases where preset != .custom {
                let v = preset.values!
                let size = IslandSize(preset: preset, scale: v.scale, width: v.width, height: v.height)
                for content in contents {
                    let m = IslandMetrics(geometry: geometry, contentSize: content, size: size)
                    let screen = geometry.screenFrame
                    let island = m.islandScreenRect
                    expect(island.minX >= screen.minX - 0.5 && island.maxX <= screen.maxX + 0.5,
                           "\(preset) \(content): island stays on screen")
                    expect(island.height <= max(screen.height * 0.45, geometry.notchRect.height + 120) + 1,
                           "\(preset) \(content): island not too deep")
                    expect(m.islandRect.contains(m.contentRect.insetBy(dx: 0.5, dy: 0.5)), "\(preset): content inside the island")
                    expect(m.contentRect.maxY <= m.notchRect.minY + 0.5, "\(preset): content below the camera notch")
                    expect(m.panelFrame.maxY == screen.maxY, "\(preset): grows from the top edge")
                    expect(abs(m.contentRect.width - m.contentSize.width * m.scale) <= 1, "content scaled evenly")
                }
            }
        }
        // Extreme custom values still fit.
        let huge = IslandSize(preset: .custom, scale: 1.35, width: 2, height: 2)
        let small = screens[2]
        let m = IslandMetrics(geometry: small, contentSize: CocoonMetrics.contentSize, size: huge)
        expect(m.islandScreenRect.width <= small.screenFrame.width - 79, "huge custom size is scaled down to fit")
        // The standard size matches the original 1.4 layout.
        let standard = IslandMetrics(geometry: screens[0], contentSize: NowPlayingMetrics.contentSize, size: IslandSize())
        expect(standard.scale == 1 && standard.contentRect.height == NowPlayingMetrics.contentSize.height, "standard size unchanged")
    }

    static func testIslandPresets() {
        let order: [IslandPreset] = [.minimal, .balanced, .large, .extraLarge]
        let geometry = makeGeometry()
        var last: CGFloat = 0
        for preset in order {
            let v = preset.values!
            let m = IslandMetrics(geometry: geometry, contentSize: NowPlayingMetrics.contentSize,
                                  size: IslandSize(preset: preset, scale: v.scale, width: v.width, height: v.height))
            expect(m.islandRect.width > last, "\(preset) is bigger than the one before")
            last = m.islandRect.width
        }
        let defaults = UserDefaults(suiteName: "SpiderNotchTests.size")!
        defaults.removePersistentDomain(forName: "SpiderNotchTests.size")
        IslandSize.choose(.large, in: defaults)
        expect(IslandSize.current(defaults).scale == IslandPreset.large.values!.scale, "preset sets the scale slider")
        IslandSize.choose(.custom, in: defaults)
        expect(IslandSize.current(defaults).scale == IslandPreset.large.values!.scale, "Custom keeps your sliders")
        expect(IslandSize(expansion: .instant).spring(bouncy: true) == nil, "Instant has no animation")
        let fast = IslandSize(animationSpeed: 2).spring(bouncy: false)!.stiffness
        let slow = IslandSize(animationSpeed: 0.5).spring(bouncy: false)!.stiffness
        expect(fast > slow, "faster animation = stiffer spring")
        defaults.removePersistentDomain(forName: "SpiderNotchTests.size")
    }

    static func testStickerVisibilityAndMotion() {
        var still = settings()
        still.animated = false
        let motion = still.effectiveMotion
        expect(motion.swing == 0 && motion.bounce == 0 && motion.floatAmount == 0, "animation off: no swing, bounce or float")
        let layout = StageLayout(geometry: makeGeometry(), settings: motion, sticker: makeSticker())
        expect(!layout.animated, "the stage knows animation is off")
        var hidden = settings()
        hidden.stickerVisible = false
        // Hiding the sticker must never stop the island from opening.
        expect(HoverIsland.choose(enabled: hidden.enabled, mediaAvailable: false, cocoonOnHover: true) == .files,
               "hidden sticker: the Cocoon still opens on hover")
        expect(HoverIsland.choose(enabled: hidden.enabled, mediaAvailable: true, cocoonOnHover: true) == .nowPlaying,
               "hidden sticker: Now Playing still opens on hover")
        var moved = settings()
        moved.offsetX = 60
        let centred = StageLayout(geometry: makeGeometry(), settings: settings(), sticker: makeSticker())
        let shifted = StageLayout(geometry: makeGeometry(), settings: moved, sticker: makeSticker())
        expect(abs((shifted.panelFrame.minX + shifted.pivot.x) - (centred.panelFrame.minX + centred.pivot.x) - 60) < 0.5,
               "fine-tune moves the character")
        moved.offsetX = 5000
        let far = StageLayout(geometry: makeGeometry(), settings: moved, sticker: makeSticker())
        expect(far.panelFrame.minX + far.pivot.x < makeGeometry().screenFrame.maxX, "fine-tune never leaves the screen")
    }

    static func testResetCustomization() {
        let defaults = UserDefaults(suiteName: "SpiderNotchTests.reset")!
        defaults.removePersistentDomain(forName: "SpiderNotchTests.reset")
        defaults.set(false, forKey: Preferences.Key.stickerVisible)
        defaults.set("white", forKey: Preferences.Key.glassTint)
        defaults.set(1.3, forKey: Preferences.Key.islandScale)
        defaults.set("builtin:cat", forKey: Preferences.Key.characterID)
        defaults.set(false, forKey: Preferences.Key.cocoonEnabled)
        Preferences.resetCustomization(defaults)
        expect(defaults.object(forKey: Preferences.Key.stickerVisible) == nil, "sticker visibility reset")
        expect(defaults.object(forKey: Preferences.Key.glassTint) == nil, "glass reset")
        expect(defaults.object(forKey: Preferences.Key.islandScale) == nil, "size reset")
        expect(defaults.string(forKey: Preferences.Key.characterID) == "builtin:cat", "your character is kept")
        expect(defaults.object(forKey: Preferences.Key.cocoonEnabled) as? Bool == false, "Cocoon settings are kept")
        expect(!Preferences.customizationKeys.contains { $0.lowercased().contains("cocoon") }, "no Cocoon keys in the reset list")
        defaults.removePersistentDomain(forName: "SpiderNotchTests.reset")
    }

    static func testEnergyModeParsing() {
        // An M1 Pro MacBook Pro: Low Power Mode only.
        let cap = "Capabilities for Battery Power:\n displaysleep\n sleep\n lowpowermode\n"
        let custom = "Battery Power:\n lowpowermode         1\n sleep 1\nAC Power:\n lowpowermode         0\n"
        let m1 = EnergyStatus.parse(capabilities: cap, custom: custom)
        expect(m1.hasLowPower && !m1.hasPowerMode && m1.hasBattery, "M1 Pro: Low Power only")
        expect(m1.battery == .low && m1.adapter == .automatic, "per-source modes read")
        expect(m1.profile == .custom, "different modes = Custom")
        expect(m1.arguments(for: .low, source: "-a") == ["-a", "lowpowermode", "1"], "Low Power arguments")
        expect(m1.arguments(for: .high, source: "-a") == nil, "no High Power on this Mac")
        // A Mac with High Power Mode.
        let capHigh = "Capabilities for AC Power:\n powermode\n sleep\n"
        let customHigh = "Battery Power:\n powermode 2\nAC Power:\n powermode 2\n"
        let max = EnergyStatus.parse(capabilities: capHigh, custom: customHigh)
        expect(max.supportsHighPower && max.profile == .cooling, "High Power read as Cooling")
        expect(max.arguments(for: .automatic, source: "-c") == ["-c", "powermode", "0"], "powermode arguments")
        // A desktop Mac with nothing.
        let none = EnergyStatus.parse(capabilities: "Capabilities for AC Power:\n sleep\n", custom: "AC Power:\n sleep 1\n")
        expect(!none.supportsLowPower && none.profile == nil, "no Energy Modes: nothing claimed")
    }

    static func testProfileSupport() {
        let m1 = EnergyStatus(hasLowPower: true, hasPowerMode: false, battery: .automatic, adapter: .automatic, hasBattery: true)
        expect(m1.supports(.quiet) && m1.supports(.balanced) && !m1.supports(.cooling), "Cooling hidden without High Power")
        expect(m1.profile == .balanced, "automatic everywhere = Balanced")
        let none = EnergyStatus()
        expect(PerformanceProfile.allCases.allSatisfy { !none.supports($0) }, "nothing offered without Energy Modes")
    }

    static func testSensorDecoding() {
        let float = SMCReader.Value(key: "Tp01", type: "flt ", bytes: Array(withUnsafeBytes(of: Float(51.5).bitPattern.littleEndian) { Array($0) }))
        expect(float.number == 51.5, "Apple silicon float temperature")
        let sp78 = SMCReader.Value(key: "TC0P", type: "sp78", bytes: [0x2D, 0x80])
        expect(sp78.number == 45.5, "Intel sp78 temperature")
        let fpe2 = SMCReader.Value(key: "F0Ac", type: "fpe2", bytes: [0x17, 0x70])
        expect(fpe2.number == 1500, "Intel fpe2 fan speed")
        expect(SMCReader.Value(key: "X", type: "ch8*", bytes: [1]).number == nil, "unknown types are ignored")
        expect(!HardwareSensors.plausible(0) && !HardwareSensors.plausible(-1) && !HardwareSensors.plausible(200),
               "placeholder temperatures are ignored")
        expect(HardwareSensors.plausible(48), "real temperatures are kept")
        expect(PerformanceCenter.rpm(0) == "Off" && PerformanceCenter.rpm(nil) == "—", "stopped fans show Off, unknown shows —")
    }

    // MARK: - 1.6: manual fan control

    static func testFanRequests() {
        expect(FanProtocol.Request(line: "percent 40\n") == .percent(40), "percent parsed")
        expect(FanProtocol.Request(line: "percent 101") == nil, "over 100% refused")
        expect(FanProtocol.Request(line: "percent -5") == nil, "negative refused")
        expect(FanProtocol.Request(line: "percent 1e3") == nil, "junk number refused")
        expect(FanProtocol.Request(line: "write F0Md 1") == nil, "no raw SMC access through the socket")
        expect(FanProtocol.Request(line: "auto") == .auto && FanProtocol.Request(line: "ping") == .ping, "auto and ping")
        let status = FanProtocol.Status(manual: true, percent: 35, tripped: false,
                                        fans: [.init(id: 0, rpm: 2100, minRPM: 1499, maxRPM: 4296),
                                               .init(id: 1, rpm: 2200, minRPM: 1499, maxRPM: 4744)])
        expect(FanProtocol.Status.parse(status.line) == status, "status survives the trip over the socket")
        expect(FanProtocol.Status.parse("error nope") == nil, "errors aren't statuses")
    }

    static func testFanTargets() {
        expect(FanSafety.target(percent: 0, minRPM: 1499, maxRPM: 4296) == 1499, "0% = the fan's minimum")
        expect(FanSafety.target(percent: 100, minRPM: 1499, maxRPM: 4744) == 4744, "100% = the fan's maximum")
        expect(FanSafety.target(percent: 250, minRPM: 1499, maxRPM: 4296) == 4296, "never above maximum")
        expect(FanSafety.target(percent: -40, minRPM: 1499, maxRPM: 4296) == 1499, "never below minimum")
        expect(FanSafety.target(percent: 50, minRPM: 2000, maxRPM: 1000) == 2000, "broken limits never go below the minimum")
    }

    static func testFanSafety() {
        expect(FanSafety.mustRestore(hottest: 60, thermal: .nominal, sinceHeartbeat: 2, sensorFailures: 0) == nil, "normal: keep manual")
        expect(FanSafety.mustRestore(hottest: 96, thermal: .nominal, sinceHeartbeat: 2, sensorFailures: 0) != nil, "hot CPU: automatic")
        expect(FanSafety.mustRestore(hottest: 60, thermal: .serious, sinceHeartbeat: 2, sensorFailures: 0) != nil, "macOS says hot: automatic")
        expect(FanSafety.mustRestore(hottest: 60, thermal: .nominal, sinceHeartbeat: 20, sensorFailures: 0) != nil, "app gone: automatic")
        expect(FanSafety.mustRestore(hottest: nil, thermal: .nominal, sinceHeartbeat: 2, sensorFailures: 5) != nil, "blind: automatic")
        expect(FanSafety.heartbeatInterval * 3 < FanSafety.heartbeatTimeout, "pings come well within the timeout")
    }

    static func testFanWriteAllowList() {
        for key in ["Ftst", "F0Md", "F1Md", "F0md", "F0Tg", "F1Tg"] {
            expect(SMCFan.allowedToWrite(key), "\(key) may be written")
        }
        for key in ["F0Mn", "F0Mx", "F0Ac", "FNum", "TC0P", "Tp01", "MSAL", "CHWA", "B0AC", "FxMd", "F0Mdx", "", "Ft"] {
            expect(!SMCFan.allowedToWrite(key), "\(key) may never be written")
        }
        expect(SMCFan.encode(1, type: "ui8 ", size: 1) == [1], "mode byte")
        expect(SMCFan.encode(1500, type: "fpe2", size: 2) == [0x17, 0x70], "Intel fpe2 speed")
        let float = SMCFan.encode(2500, type: "flt ", size: 4)!
        expect(SMCReader.Value(key: "F0Tg", type: "flt ", bytes: float).number == 2500, "Apple silicon float speed round-trips")
        expect(SMCFan.encode(1, type: "ch8*", size: 1) == nil, "unknown formats are never written")
    }
}
