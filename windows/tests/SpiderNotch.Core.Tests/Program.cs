// SpiderNotch for Windows: logic tests.
// No test framework, just checks (like Tests/SpiderNotchTests.swift).
//   dotnet run --project windows/tests/SpiderNotch.Core.Tests
// Add a test: write a static void method below and list it in All.

using System.Text.Json;
using SpiderNotch.Core;

internal static class Program
{
    private static int checks;
    private static int failures;

    private static readonly (string Name, Action Test)[] All =
    {
        ("Settings are saved with the Mac's names and read back", TestSettingsStore),
        ("Default settings are sensible (the same as on the Mac)", TestDefaults),
        ("Stage layout keeps the character inside its window", TestStageLayout),
        ("Stage layout works for every entrance style and position", TestStageLayoutVariants),
        ("The hot zone is a thin strip along the top edge", TestHotZone),
        ("The pretend notch can sit left, centre or right", TestNotchPlacement),
        ("Hovering opens the island even when nothing plays", TestHoverIslandWithoutMedia),
        ("Hiding or stilling the sticker keeps everything else", TestStickerVisibilityAndMotion),
        ("Reset customization never touches files or stickers", TestResetCustomization),
        ("Glass keeps text readable at every setting, with or without blur", TestGlassReadability),
        ("Glass presets and the classic solid look", TestGlassPresets),
        ("Island sizes fit on every screen", TestIslandSizesFit),
        ("Island presets keep their order and sizes", TestIslandPresets),
        ("Springs and easing behave like Core Animation", TestMotion),
        ("The character drops, hangs, reacts and climbs back", TestStageAnimator),
        ("Characters blink and smile on schedule", TestFaceLoop),
        ("The built-in character library is shared with the Mac", TestCharacterLibrary),
        ("Stickers are trimmed and get a thread anchor", TestStickerTrim),
        ("Sticker files match the Mac's format", TestStickerFormat),
        ("Cocoon adds, pins, rearranges and removes without touching files", TestCocoonBasics),
        ("Cocoon remembers its files in the Mac's format", TestCocoonPersistence),
        ("Cocoon notices missing files", TestCocoonMissing),
        ("Cocoon lets old recent files expire, keeps pinned ones", TestCocoonExpiry),
        ("Recent downloads: newest first, skips unfinished", TestRecentDownloads),
        ("Version numbers compare correctly", TestVersionCompare),
        ("Updates are labelled major / features / fixes", TestUpdateKind),
        ("Release notes highlights from Markdown", TestReleaseHighlights),
        ("GitHub release list is read correctly", TestGitHubReleases),
        ("App links point at the GitHub repository", TestAppLinks),
    };

    private static int Main()
    {
        foreach (var (name, test) in All)
        {
            var before = failures;
            try
            {
                test();
            }
            catch (Exception error)
            {
                Expect(false, $"crashed: {error}");
            }
            Console.WriteLine(failures == before ? $"✓ {name}" : $"✗ {name}");
        }
        Console.WriteLine($"\n{checks} checks, {failures} failed");
        return failures == 0 ? 0 : 1;
    }

    private static void Expect(bool condition, string message)
    {
        checks++;
        if (condition) return;
        failures++;
        Console.WriteLine($"   FAILED: {message}");
    }

    // MARK: - Helpers

    /// <summary>A 1920×1080 monitor at 100 %, with the pretend notch in the middle.</summary>
    private static NotchGeometry MakeGeometry(StickerPosition position = StickerPosition.Center) =>
        NotchGeometry.ForScreen(new RectD(0, 0, 1920, 1080), position, 0, 1);

    private static readonly StickerShape Shape = new(1.2, new PointD(0.5, 0), false);

    private static SpiderSettings MakeSettings(EntranceStyle entrance = EntranceStyle.Thread,
                                               StickerPosition position = StickerPosition.Center) =>
        new() { Entrance = entrance, Position = position };

    private static string MakeSandbox()
    {
        var folder = Path.Combine(Path.GetTempPath(), "SpiderNotchTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "Docs", "Project"));
        File.WriteAllText(Path.Combine(folder, "Docs", "Report.pdf"), "pdf");
        File.WriteAllText(Path.Combine(folder, "Docs", "Photo.png"), "png");
        return folder;
    }

    private static string[] SandboxFiles(string folder) => new[]
    {
        Path.Combine(folder, "Docs", "Report.pdf"),
        Path.Combine(folder, "Docs", "Photo.png"),
        Path.Combine(folder, "Docs", "Project"),
    };

    private static void Cleanup(string folder)
    {
        try { Directory.Delete(folder, true); } catch { }
    }

    /// <summary>The repository's top folder (where VERSION is).</summary>
    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "VERSION"))) folder = folder.Parent;
        return folder?.FullName ?? throw new InvalidOperationException("VERSION not found");
    }

    // MARK: - Settings

    private static void TestSettingsStore()
    {
        var folder = MakeSandbox();
        try
        {
            var path = Path.Combine(folder, "settings.json");
            using (var store = new SettingsStore(path))
            {
                Preferences.RegisterDefaults(store);
                Expect(store.GetDouble(Preferences.Key.StickerSize) == 78, "defaults come back before anything is saved");
                Expect(!store.HasValue(Preferences.Key.StickerSize), "defaults aren't written as your own values");
                var changed = new List<string>();
                store.Changed += changed.Add;
                store.Set(Preferences.Key.StickerSize, 100.0);
                store.Set(Preferences.Key.Entrance, "peek");
                store.Set(Preferences.Key.Enabled, false);
                store.Set(Preferences.Key.Enabled, false);
                Expect(changed.Count == 3, "each real change is announced once");
                store.Flush();
            }
            var json = File.ReadAllText(path);
            Expect(json.Contains("\"stickerSize\"") && json.Contains("\"entranceStyle\""), "saved under the Mac's names");
            using var reopened = new SettingsStore(path);
            Preferences.RegisterDefaults(reopened);
            Expect(reopened.GetDouble(Preferences.Key.StickerSize) == 100, "number read back");
            Expect(reopened.GetString(Preferences.Key.Entrance) == "peek", "text read back");
            Expect(!reopened.GetBool(Preferences.Key.Enabled), "true/false read back");
            reopened.Remove(Preferences.Key.StickerSize);
            Expect(reopened.GetDouble(Preferences.Key.StickerSize) == 78, "removing goes back to the default");

            File.WriteAllText(path, "not json");
            using var broken = new SettingsStore(path);
            Expect(File.Exists(Path.Combine(folder, "settings.unreadable.json")), "an unreadable file is kept, not overwritten");
        }
        finally
        {
            Cleanup(folder);
        }
    }

    private static void TestDefaults()
    {
        var store = SettingsStore.InMemory();
        var settings = SpiderSettings.Current(store);
        Expect(settings.CharacterID == "builtin:spider", "the spider is the default character");
        Expect(settings.StickerSize is >= 40 and <= 160, "default size in range");
        Expect(settings.Enabled && settings.NowPlaying && settings.StickerVisible && settings.Animated, "everything on by default");
        Expect(settings.Entrance == EntranceStyle.Thread && settings.Border == BorderStyle.White, "the classic spider look");
        Expect(store.GetBool(Preferences.Key.CocoonEnabled) && !store.GetBool(Preferences.Key.CocoonShowDownloads),
               "Cocoon on, Downloads off until you allow it");
        store.Set(Preferences.Key.StickerSize, 9999.0);
        Expect(SpiderSettings.Current(store).StickerSize == 160, "out-of-range sizes are clamped");
        store.Set(Preferences.Key.Entrance, "nonsense");
        Expect(SpiderSettings.Current(store).Entrance == EntranceStyle.Thread, "unknown names fall back");
        Expect(Names.Of(EntranceStyle.Thread) == "thread" && Names.Of(IslandPreset.ExtraLarge) == "extraLarge",
               "enum names match the Mac's raw values");
    }

    // MARK: - Layout

    private static void TestStageLayout()
    {
        var geometry = MakeGeometry();
        var layout = new StageLayout(geometry, MakeSettings(), Shape);
        Expect(layout.PanelFrame.Width > 0 && layout.PanelFrame.Height > 0, "panel has a size");
        Expect(layout.PanelFrame.Top >= geometry.ScreenFrame.Top - 0.5, "panel doesn't go above the screen");
        Expect(layout.HiddenDepth < layout.HangingDepth, "hidden position is above the hanging position");
        Expect(Math.Abs(layout.StickerSize.Height - 78) < 0.5, "sticker is as tall as the setting");
        Expect(layout.MaxSwingAngle > 0 && layout.MaxSwingAngle < Math.PI / 2, "swing angle is reasonable");
        var hiddenBottom = layout.HiddenDepth + layout.StickerSize.Height * (1 - layout.Anchor.Y);
        Expect(hiddenBottom <= layout.NotchHeight, "hidden: the sticker is tucked inside the notch");
        Expect(layout.PanelFrame.Contains(layout.StickerZone), "the hanging sticker is inside the window");
    }

    private static void TestStageLayoutVariants()
    {
        var geometry = MakeGeometry();
        foreach (var entrance in Enum.GetValues<EntranceStyle>())
        {
            foreach (var position in Enum.GetValues<StickerPosition>())
            {
                var layout = new StageLayout(geometry, MakeSettings(entrance, position), Shape);
                Expect(layout.PanelFrame.IntersectsWith(geometry.NotchRect), $"{entrance}/{position}: window covers the notch");
                Expect(layout.NotchMidX >= 0 && layout.NotchMidX <= layout.PanelFrame.Width,
                       $"{entrance}/{position}: notch middle is inside the window");
            }
        }
        var open = new StageLayout(geometry, MakeSettings(), Shape, extraDrop: 80);
        var closed = new StageLayout(geometry, MakeSettings(), Shape);
        Expect(open.HangingDepth > closed.HangingDepth, "the character hangs lower while the island is open");
    }

    private static void TestHotZone()
    {
        var geometry = MakeGeometry();
        var zone = geometry.HotZone;
        Expect(zone.Top < geometry.ScreenFrame.Top, "hot zone reaches past the top edge");
        Expect(zone.Contains(new PointD(geometry.NotchRect.MidX, 0)), "the very top edge above the notch counts");
        Expect(!zone.Contains(new PointD(geometry.NotchRect.MidX, 30)), "browser tabs just below the edge don't trigger it");
        Expect(zone.Left < geometry.NotchRect.Left && zone.Right > geometry.NotchRect.Right, "a little wider than the notch");
        Expect(zone.IntersectsWith(geometry.HandleRect), "hovering the handle reaches the hot zone");
        Expect(Math.Abs(geometry.HandleRect.MidX - geometry.NotchRect.MidX) < 0.5, "handle is centred on the notch");
    }

    private static void TestNotchPlacement()
    {
        var screen = new RectD(0, 0, 1920, 1080);
        var left = NotchGeometry.ForScreen(screen, StickerPosition.Left, 0, 1);
        var center = NotchGeometry.ForScreen(screen, StickerPosition.Center, 0, 1);
        var right = NotchGeometry.ForScreen(screen, StickerPosition.Right, 0, 1);
        Expect(left.NotchRect.MidX < center.NotchRect.MidX && center.NotchRect.MidX < right.NotchRect.MidX, "left < centre < right");
        Expect(Math.Abs(center.NotchRect.MidX - 960) < 1, "centre is the middle of the screen");
        var nudged = NotchGeometry.ForScreen(screen, StickerPosition.Center, 100, 1);
        Expect(Math.Abs(nudged.NotchRect.MidX - 1060) < 1, "the offset moves it");
        var far = NotchGeometry.ForScreen(screen, StickerPosition.Right, 5000, 1);
        Expect(far.NotchRect.Right <= screen.Right, "never leaves the screen");
        Expect(center.NotchRect.Top == 0, "at the top edge");
        foreach (var notchPosition in Enum.GetValues<StickerPosition>())
        {
            var geometry = NotchGeometry.ForScreen(screen, notchPosition, 0, 1);
            var metrics = new IslandMetrics(geometry, ContentSizes.Cocoon, new IslandSize());
            Expect(metrics.IslandScreenRect.Left >= 0 && metrics.IslandScreenRect.Right <= 1920,
                   $"island on the {notchPosition} stays on screen");
        }
    }

    private static void TestHoverIslandWithoutMedia()
    {
        Expect(HoverIslandRules.Choose(true, false, true) == HoverIsland.Files, "no media → the Cocoon opens");
        Expect(HoverIslandRules.Choose(true, true, true) == HoverIsland.NowPlaying, "media → Now Playing");
        Expect(HoverIslandRules.Choose(true, true, false) == HoverIsland.NowPlaying, "media with the Cocoon off → Now Playing");
        Expect(HoverIslandRules.Choose(true, false, false) == HoverIsland.None, "Cocoon hover off and nothing playing → just the character");
        Expect(HoverIslandRules.Choose(false, true, true) == HoverIsland.None, "SpiderNotch disabled → nothing");
        Expect(Preferences.Default.CocoonEnabled && Preferences.Default.CocoonOpenOnHover, "Cocoon and open-on-hover are on by default");
    }

    private static void TestStickerVisibilityAndMotion()
    {
        var still = MakeSettings() with { Animated = false };
        var motion = still.EffectiveMotion;
        Expect(motion.Swing == 0 && motion.Bounce == 0 && motion.FloatAmount == 0, "animation off: no swing, bounce or float");
        Expect(!new StageLayout(MakeGeometry(), motion, Shape).Animated, "the stage knows animation is off");
        var hidden = MakeSettings() with { StickerVisible = false };
        Expect(HoverIslandRules.Choose(hidden.Enabled, false, true) == HoverIsland.Files, "hidden sticker: the Cocoon still opens on hover");
        Expect(HoverIslandRules.Choose(hidden.Enabled, true, true) == HoverIsland.NowPlaying, "hidden sticker: Now Playing still opens");
        var centred = new StageLayout(MakeGeometry(), MakeSettings(), Shape);
        var shifted = new StageLayout(MakeGeometry(), MakeSettings() with { OffsetX = 60 }, Shape);
        Expect(Math.Abs(shifted.PanelFrame.X + shifted.Pivot.X - (centred.PanelFrame.X + centred.Pivot.X) - 60) < 0.5,
               "fine-tune moves the character");
        var far = new StageLayout(MakeGeometry(), MakeSettings() with { OffsetX = 5000 }, Shape);
        Expect(far.PanelFrame.X + far.Pivot.X < 1920, "fine-tune never leaves the screen");
    }

    private static void TestResetCustomization()
    {
        var store = SettingsStore.InMemory();
        store.Set(Preferences.Key.StickerVisible, false);
        store.Set(Preferences.Key.GlassTint, "white");
        store.Set(Preferences.Key.IslandScale, 1.3);
        store.Set(Preferences.Key.CharacterID, "builtin:cat");
        store.Set(Preferences.Key.CocoonEnabled, false);
        Preferences.ResetCustomization(store);
        Expect(!store.HasValue(Preferences.Key.StickerVisible) && store.GetBool(Preferences.Key.StickerVisible), "sticker visibility reset");
        Expect(!store.HasValue(Preferences.Key.GlassTint), "glass reset");
        Expect(!store.HasValue(Preferences.Key.IslandScale), "size reset");
        Expect(store.GetString(Preferences.Key.CharacterID) == "builtin:cat", "your character is kept");
        Expect(!store.GetBool(Preferences.Key.CocoonEnabled), "Cocoon settings are kept");
        Expect(!Preferences.CustomizationKeys.Any(k => k.Contains("cocoon", StringComparison.OrdinalIgnoreCase)), "no Cocoon keys in the reset list");
    }

    // MARK: - Glass and island

    private static void TestGlassReadability()
    {
        foreach (var blurAvailable in new[] { true, false })
        {
            foreach (var transparency in Enum.GetValues<GlassTransparency>())
            {
                foreach (var tint in Enum.GetValues<GlassTint>())
                {
                    foreach (var intensity in new[] { 0.0, 0.5, 1.0 })
                    {
                        foreach (var white in new[] { 0.0, 1.0 })
                        {
                            var (blur, opacity) = GlassNames.PresetValues(transparency);
                            var glass = new GlassSettings
                            {
                                Transparency = transparency, Tint = tint, Intensity = intensity,
                                Blur = blur, Opacity = opacity, WhiteTint = white,
                            };
                            var resolved = glass.Resolved(blurAvailable);
                            Expect(resolved.WorstCaseLightness <= ResolvedGlass.MaxLightness + 0.001,
                                   $"{transparency}/{tint}/{intensity}/{white}/blur {blurAvailable}: readable ({resolved.WorstCaseLightness})");
                            Expect(resolved.ContrastFloor is >= 0 and <= 0.95, "floor in range");
                            if (!blurAvailable) Expect(!resolved.UsesMaterial, "no blur is promised where Windows can't blur");
                        }
                    }
                }
            }
        }
        var dark = new GlassSettings().Resolved();
        Expect(dark.UsesMaterial && dark.ContrastFloor < 0.05, "the default dark frosted glass needs no extra shade (with blur)");
        var windows = new GlassSettings().Resolved(blurAvailable: false);
        Expect(windows.ContrastFloor > 0.2, "without blur, the default glass gets a readable shade");
    }

    private static void TestGlassPresets()
    {
        var store = SettingsStore.InMemory();
        GlassSettings.Choose(GlassTransparency.Opaque, store);
        var glass = GlassSettings.Current(store);
        Expect(glass.Transparency == GlassTransparency.Opaque, "transparency saved");
        Expect(glass.Opacity == GlassNames.PresetValues(GlassTransparency.Opaque).Opacity, "picking a transparency sets opacity");
        Expect(glass.CornerRadius == 30, "default corner radius");
        var solid = new GlassSettings { Transparency = GlassTransparency.Solid }.Resolved();
        Expect(!solid.UsesMaterial && solid.TintAlpha == 1 && solid.TintWhite < 0.1, "Solid is the classic black island");
        store.Set(Preferences.Key.GlassIntensity, 5.0);
        Expect(GlassSettings.Current(store).Intensity == 1, "out-of-range values are clamped");
    }

    private static void TestIslandSizesFit()
    {
        var screens = new[]
        {
            MakeGeometry(),
            NotchGeometry.ForScreen(new RectD(0, 0, 1366, 768), StickerPosition.Center, 0, 1),
            NotchGeometry.ForScreen(new RectD(0, 0, 1024, 640), StickerPosition.Right, 0, 1.25),
            NotchGeometry.ForScreen(new RectD(0, 0, 2560, 1440), StickerPosition.Left, 0, 1.5),
        };
        var contents = new[] { ContentSizes.NowPlaying, ContentSizes.Cocoon, ContentSizes.QuickSettings, ContentSizes.Apps(40) };
        foreach (var geometry in screens)
        {
            foreach (var preset in Enum.GetValues<IslandPreset>().Where(p => p != IslandPreset.Custom))
            {
                var v = IslandNames.Values(preset)!.Value;
                var size = new IslandSize { Preset = preset, Scale = v.Scale, Width = v.Width, Height = v.Height };
                foreach (var content in contents)
                {
                    var m = new IslandMetrics(geometry, content, size);
                    var screen = geometry.ScreenFrame;
                    var island = m.IslandScreenRect;
                    Expect(island.Left >= screen.Left - 0.5 && island.Right <= screen.Right + 0.5, $"{preset} {content}: island stays on screen");
                    Expect(island.Height <= Math.Max(screen.Height * 0.45, geometry.NotchRect.Height + 120) + 1, $"{preset} {content}: not too deep");
                    Expect(m.IslandRect.Contains(m.ContentRect.Inflate(-0.5, -0.5)), $"{preset}: content inside the island");
                    Expect(m.ContentRect.Top >= m.NotchRect.Bottom - 0.5, $"{preset}: content below the notch");
                    Expect(m.PanelFrame.Top == screen.Top, $"{preset}: grows from the top edge");
                    Expect(Math.Abs(m.ContentRect.Width - m.ContentSize.Width * m.Scale) <= 1, "content scaled evenly");
                }
            }
        }
        var huge = new IslandSize { Preset = IslandPreset.Custom, Scale = 1.35, Width = 2, Height = 2 };
        var small = screens[2];
        var metrics = new IslandMetrics(small, ContentSizes.Cocoon, huge);
        Expect(metrics.IslandScreenRect.Width <= small.ScreenFrame.Width - 79, "huge custom size is scaled down to fit");
        var standard = new IslandMetrics(screens[0], ContentSizes.NowPlaying, new IslandSize());
        Expect(standard.Scale == 1 && standard.ContentRect.Height == ContentSizes.NowPlaying.Height, "standard size unchanged");
        var hover = IslandMetrics.ForHover(IslandMode.NowPlaying, screens[0], new IslandSize(), 5);
        var cocoon = IslandMetrics.ForHover(IslandMode.Files, screens[0], new IslandSize(), 5);
        Expect(hover.PanelFrame.Size == cocoon.PanelFrame.Size, "hover modes share one window size (no jumping)");
        Expect(Math.Abs(hover.DepthBelowNotch - cocoon.DepthBelowNotch) < 0.5, "Now Playing and the Cocoon are equally deep");
    }

    private static void TestIslandPresets()
    {
        var geometry = MakeGeometry();
        double last = 0;
        foreach (var preset in new[] { IslandPreset.Minimal, IslandPreset.Balanced, IslandPreset.Large, IslandPreset.ExtraLarge })
        {
            var v = IslandNames.Values(preset)!.Value;
            var m = new IslandMetrics(geometry, ContentSizes.NowPlaying,
                                      new IslandSize { Preset = preset, Scale = v.Scale, Width = v.Width, Height = v.Height });
            Expect(m.IslandRect.Width > last, $"{preset} is bigger than the one before");
            last = m.IslandRect.Width;
        }
        var store = SettingsStore.InMemory();
        IslandSize.Choose(IslandPreset.Large, store);
        Expect(IslandSize.Current(store).Scale == IslandNames.Values(IslandPreset.Large)!.Value.Scale, "preset sets the scale slider");
        IslandSize.Choose(IslandPreset.Custom, store);
        Expect(IslandSize.Current(store).Scale == IslandNames.Values(IslandPreset.Large)!.Value.Scale, "Custom keeps your sliders");
        Expect(new IslandSize { Expansion = IslandExpansion.Instant }.Spring(true) == null, "Instant has no animation");
        var fast = new IslandSize { AnimationSpeed = 2 }.Spring(false)!.Value.Stiffness;
        var slow = new IslandSize { AnimationSpeed = 0.5 }.Spring(false)!.Value.Stiffness;
        Expect(fast > slow, "faster animation = stiffer spring");
    }

    // MARK: - Motion

    private static void TestMotion()
    {
        Expect(Math.Abs(TimingFunction.EaseInEaseOut.Apply(0.5) - 0.5) < 0.001, "ease-in-out is symmetric");
        Expect(TimingFunction.EaseIn.Apply(0.25) < 0.25 && TimingFunction.EaseOut.Apply(0.25) > 0.25, "ease in starts slow, ease out fast");
        Expect(TimingFunction.EaseOut.Apply(0) == 0 && Math.Abs(TimingFunction.EaseOut.Apply(1) - 1) < 1e-6, "easing keeps the ends");

        var bouncy = Spring.WithRatio(170, 0.5);
        var settle = bouncy.SettlingDuration;
        Expect(settle is > 0.5 and < 3, $"a bouncy spring settles in about a second ({settle:0.00} s)");
        Expect(Math.Abs(bouncy.Displacement(settle)) < 0.002, "and is at rest by then");
        var overshoots = Enumerable.Range(1, 200).Any(i => bouncy.Displacement(i * settle / 200) < 0);
        Expect(overshoots, "a bouncy spring overshoots");
        var firm = Spring.WithRatio(420, 1.0);
        Expect(Enumerable.Range(1, 200).All(i => firm.Displacement(i * firm.SettlingDuration / 200) >= -1e-9), "a critically damped spring never overshoots");

        var layer = new AnimatedLayer();
        layer.Model.Depth = 10;
        layer.Add("move", new BasicAnimation { Channel = Channel.Depth, From = 0, To = 100, Duration = 1 }, 0);
        Expect(Math.Abs(layer.Presentation(0.5).Depth - 50) < 1e-6, "basic animation halfway");
        Expect(layer.Presentation(2).Depth == 10, "back to the layer's own value when it ends");
        layer.Add("bob", Waves.Bob(4, 2), 0);
        Expect(Math.Abs(layer.Presentation(3).Depth - 14) < 1e-6, "an additive bob adds its depth to the layer's own");
        var keyframes = new KeyframeAnimation { Channel = Channel.Face, Mode = KeyframeMode.Discrete, Duration = 1, Values = new[] { 0.0, 1, 2 }, KeyTimes = new[] { 0, 0.5, 0.9, 1 } };
        layer.Add("faces", keyframes, 0);
        Expect(layer.Presentation(0.6).Face == 1 && layer.Presentation(0.95).Face == 2, "discrete keyframes switch on time");
        Expect(Math.Abs(Waves.SwingValue(1, Waves.SwingDuration)) < 1e-9, "a swing dies down to nothing");
    }

    private static void TestStageAnimator()
    {
        foreach (var entrance in Enum.GetValues<EntranceStyle>())
        {
            var layout = new StageLayout(MakeGeometry(), MakeSettings(entrance), Shape);
            var stage = new StageAnimator(new Random(1));
            stage.Configure(layout, hasBlinkFace: true, hasHappyFace: true);
            Expect(stage.Phase == StagePhase.Hidden && Math.Abs(stage.Snapshot().BodyDepth - layout.HiddenDepth) < 1e-6,
                   $"{entrance}: starts hidden");
            stage.Drop();
            Expect(stage.IsOut && stage.Phase == StagePhase.Dropping, $"{entrance}: dropping");
            for (var i = 0; i < 180; i++) stage.Advance(1.0 / 60);
            Expect(stage.Phase == StagePhase.Hanging, $"{entrance}: hanging after a few seconds");
            var depth = stage.Snapshot().BodyDepth;
            Expect(Math.Abs(depth - layout.HangingDepth) < 8 * layout.FloatAmount + 1, $"{entrance}: hangs where the layout says ({depth:0.0})");
            Expect(stage.Snapshot().NotchOpacity > 0.99, $"{entrance}: the pretend notch shows while it's out");
            stage.Celebrate();
            stage.Poke(12);
            stage.Advance(0.2);
            var done = false;
            stage.Climb(() => done = true);
            Expect(stage.Phase == StagePhase.Climbing, $"{entrance}: climbing");
            for (var i = 0; i < 90; i++) stage.Advance(1.0 / 60);
            Expect(done && stage.Phase == StagePhase.Hidden, $"{entrance}: back in and told so");
            Expect(Math.Abs(stage.Snapshot().BodyDepth - layout.HiddenDepth) < 1e-6, $"{entrance}: tucked away");
            for (var i = 0; i < 30; i++) stage.Advance(1.0 / 60);
            Expect(stage.Snapshot().NotchOpacity < 0.01, $"{entrance}: the pretend notch fades once it's gone");
        }

        // A swing never goes past the limit, however hard you poke.
        var thread = new StageLayout(MakeGeometry(), MakeSettings() with { Swing = 2 }, Shape);
        var pushy = new StageAnimator(new Random(2));
        pushy.Configure(thread, false, false);
        pushy.Drop();
        var widest = 0.0;
        for (var i = 0; i < 240; i++)
        {
            if (i % 10 == 0) pushy.Poke(40);
            pushy.Advance(1.0 / 60);
            widest = Math.Max(widest, Math.Abs(pushy.CurrentSwing));
        }
        Expect(widest <= thread.MaxSwingAngle + 0.02, $"swings stay within {thread.MaxSwingAngle:0.00} rad ({widest:0.00})");

        // Speed: at 2× everything takes half as long.
        var fastLayout = new StageLayout(MakeGeometry(), MakeSettings() with { Speed = 2 }, Shape);
        var fast = new StageAnimator(new Random(3));
        fast.Configure(fastLayout, false, false);
        fast.Drop();
        fast.Advance(1.4);
        Expect(fast.Phase == StagePhase.Hanging, "twice as fast settles in half the time");

        // Animation off: no idle motion at all.
        var stillLayout = new StageLayout(MakeGeometry(), (MakeSettings() with { Animated = false }).EffectiveMotion, Shape);
        var still = new StageAnimator(new Random(4));
        still.Configure(stillLayout, true, true);
        still.ShowHanging();
        still.Advance(2.3);
        var snapshot = still.Snapshot();
        Expect(snapshot.TotalSwing == 0 && Math.Abs(snapshot.BodyDepth - stillLayout.HangingDepth) < 1e-9 && snapshot.Face == Faces.Open,
               "animation off: it hangs perfectly still");

        // A photo is never squashed.
        var photoLayout = new StageLayout(MakeGeometry(), MakeSettings(), Shape with { IsPhoto = true });
        var photo = new StageAnimator(new Random(5));
        photo.Configure(photoLayout, false, false);
        photo.Drop();
        var even = true;
        for (var i = 0; i < 300; i++)
        {
            if (i == 100) photo.Celebrate();
            if (i == 150) photo.Poke(-20);
            photo.Advance(1.0 / 60);
            var s = photo.Snapshot();
            even &= Math.Abs(s.StickerScaleX - s.StickerScaleY) < 1e-9 && Math.Abs(s.BodyScaleX - s.BodyScaleY) < 1e-9;
        }
        Expect(even, "photos only grow and shrink evenly");
    }

    private static void TestFaceLoop()
    {
        var layout = new StageLayout(MakeGeometry(), MakeSettings(), Shape);
        var stage = new StageAnimator(new Random(6));
        stage.Configure(layout, hasBlinkFace: true, hasHappyFace: true);
        stage.ShowHanging();
        var start = stage.Now;
        int FaceAt(double seconds)
        {
            stage.Advance(seconds - (stage.Now - start));
            return stage.Snapshot().Face;
        }
        Expect(FaceAt(1) == Faces.Open, "eyes open at first");
        Expect(FaceAt(3.05) == Faces.Blink, "a blink after 3 seconds");
        Expect(FaceAt(3.5) == Faces.Open, "and open again");
        Expect(FaceAt(9.5) == Faces.Happy, "a smile around 9 seconds");
        Expect(FaceAt(11.5) == Faces.Open, "the loop starts again");

        var noBlink = new StageAnimator(new Random(7));
        noBlink.Configure(layout, hasBlinkFace: false, hasHappyFace: false);
        noBlink.ShowHanging();
        noBlink.Advance(3.05);
        Expect(noBlink.Snapshot().Face == Faces.Open, "characters without a blink face never blink");
    }

    // MARK: - Characters and stickers

    private static void TestCharacterLibrary()
    {
        var builtIn = Path.Combine(RepositoryRoot(), "SpiderNotch", "Resources", "Characters");
        var folder = MakeSandbox();
        try
        {
            var packs = Path.Combine(folder, "Character Packs");
            var pack = Path.Combine(packs, "Mine");
            Directory.CreateDirectory(pack);
            File.Copy(Path.Combine(builtIn, "cat.png"), Path.Combine(pack, "tiger.png"));
            File.WriteAllText(Path.Combine(pack, "Library.json"),
                """{"characters":[{"id":"tiger","name":"Tiger","category":"stripes","image":"tiger.png"},{"id":"ghost","name":"Missing","category":"pets","image":"nope.png"}]}""");
            var library = new CharacterLibrary(builtIn, packs);
            Expect(library.Characters.Count > 40, $"the built-in animals are found ({library.Characters.Count})");
            var spider = library.Character("builtin:spider");
            Expect(spider != null && spider.Faces.SequenceEqual(new[] { "open", "blink", "happy" }), "the spider has three faces");
            Expect(library.Categories.Any(c => c.ID == "pets"), "categories come from Library.json");
            var tiger = library.Character("pack:Mine/tiger");
            Expect(tiger != null && tiger.Faces.SequenceEqual(new[] { "open" }), "pack characters get pack IDs and a default face");
            Expect(library.Categories.Any(c => c.ID == "stripes" && c.Name == "Stripes"), "a new category from a pack");
            Expect(library.Character("pack:Mine/ghost") == null, "characters without a picture are skipped");
            Expect(library.InCategory("all").Count() == library.Characters.Count, "the All category shows everything");
        }
        finally
        {
            Cleanup(folder);
        }
    }

    private static void TestStickerTrim()
    {
        // A 100×80 picture: a body from (20,10) to (59,69) with a little head on top at x 39–40 from y 5.
        const int width = 100, height = 80;
        var alpha = new byte[width * height];
        for (var y = 10; y < 70; y++)
        {
            for (var x = 20; x < 60; x++) alpha[y * width + x] = 255;
        }
        for (var y = 5; y < 10; y++)
        {
            alpha[y * width + 39] = 255;
            alpha[y * width + 40] = 255;
        }
        var result = StickerTrim.Measure(alpha, width, height, width, height);
        Expect(result is { CropX: 20, CropY: 5 }, "crops to the visible part");
        Expect(result is { } r && r.CropWidth is >= 40 and <= 41 && r.CropHeight is >= 65 and <= 66, "keeps all of it");
        Expect(result is { } a && Math.Abs(a.Anchor.X - 0.5) < 0.05 && a.Anchor.Y < 0.05, "the thread attaches at the top middle");
        Expect(StickerTrim.Measure(new byte[16], 4, 4, 4, 4) == null, "a completely transparent picture has nothing to show");
        var padded = StickerTrim.PaddedAnchor(new PointD(0.5, 0), 100, 100, 10);
        Expect(Math.Abs(padded.X - 0.5) < 1e-9 && Math.Abs(padded.Y - 10.0 / 120) < 1e-9, "the edge moves the anchor with the picture");
        var (thickness, pad) = StickerTrim.BorderSize(BorderStyle.White, 200, 100);
        Expect(Math.Abs(thickness - 9) < 1e-9 && pad == 11, "white edge size like the Mac");
        Expect(StickerTrim.BorderSize(BorderStyle.None, 200, 100).Pad == 0, "no edge, no padding");
    }

    private static void TestStickerFormat()
    {
        var folder = MakeSandbox();
        try
        {
            var stickers = Path.Combine(folder, "Stickers");
            // Written by the Mac app (JSONEncoder: sorted keys, ISO 8601 dates).
            var macID = "6A2F1C3B-1111-2222-3333-444455556666";
            Directory.CreateDirectory(Path.Combine(stickers, macID));
            File.WriteAllText(Path.Combine(stickers, macID, "sticker.png"), "png");
            File.WriteAllText(Path.Combine(stickers, macID, "info.json"), """
                {
                  "created" : "2026-11-06T11:36:00Z",
                  "edit" : {
                    "cropSize" : 0.72,
                    "fillColor" : "#FFE3EC",
                    "offsetX" : 0.1,
                    "offsetY" : -0.05,
                    "removeBackground" : false,
                    "ringColor" : "#FFFFFF",
                    "ringStyle" : "dotted",
                    "zoom" : 1.4
                  },
                  "id" : "6A2F1C3B-1111-2222-3333-444455556666",
                  "kind" : "photo",
                  "modified" : "2026-11-06T11:40:00Z",
                  "name" : "Grandma",
                  "sourceFile" : "source.jpg"
                }
                """);
            var store = new StickerFolder(stickers);
            var mac = store.Sticker(macID);
            Expect(mac is { IsPhoto: true, Name: "Grandma" }, "a Mac sticker is read");
            Expect(mac?.Edit is { RingStyle: "dotted", Zoom: 1.4 }, "with its editor settings");
            Expect(mac?.Created == new DateTime(2026, 11, 6, 11, 36, 0, DateTimeKind.Utc), "dates read as UTC");

            var picture = new MySticker
            {
                ID = Guid.NewGuid().ToString().ToUpperInvariant(), Name = "Robot", Kind = MySticker.KindPicture,
                Created = DateTime.UtcNow, Modified = DateTime.UtcNow,
            };
            Directory.CreateDirectory(store.FolderFor(picture.ID));
            File.WriteAllText(store.StickerPath(picture.ID), "png");
            store.Save(picture);
            var json = File.ReadAllText(Path.Combine(store.FolderFor(picture.ID), "info.json"));
            Expect(!json.Contains("\"edit\"") && !json.Contains("sourceFile"), "empty fields are left out (as on the Mac)");
            Expect(System.Text.RegularExpressions.Regex.IsMatch(json, "\"created\": \"\\d{4}-\\d\\d-\\d\\dT\\d\\d:\\d\\d:\\d\\dZ\""),
                   "dates without fractions, which the Mac can read");
            var keys = JsonDocument.Parse(json).RootElement.EnumerateObject().Select(p => p.Name).ToList();
            Expect(keys.SequenceEqual(keys.OrderBy(k => k, StringComparer.Ordinal)), "keys in the Mac's (sorted) order");
            Expect(store.Stickers.Count == 2 && store.Stickers[0].ID == macID, "oldest first");
            Expect(store.UniqueName("Robot") == "Robot 2" && store.UniqueName("") == "My Sticker", "unique names");
            store.Rename(picture.ID, "  Robot  ");
            Expect(store.Sticker(picture.ID)?.Name == "Robot", "spaces around a name are trimmed");
            store.Rename(picture.ID, "   ");
            Expect(store.Sticker(picture.ID)?.Name == "My Sticker", "an empty name becomes My Sticker (as on the Mac)");
            store.Delete(picture.ID);
            Expect(store.Sticker(picture.ID) == null && !Directory.Exists(store.FolderFor(picture.ID)), "deleted");
            Expect(StickerFolder.CleanName(new string('x', 60)).Length == 40, "names are kept short");

            var frame = PhotoStickerGeometry.PhotoFrame(400, 200, new PhotoStickerEdit { Zoom = 1, CropSize = 1 }, 100, new PointD(50, 50));
            Expect(Math.Abs(frame.Height - 100) < 1e-9 && Math.Abs(frame.MidX - 50) < 1e-9, "the photo's shorter side fills the circle");
            var up = PhotoStickerGeometry.PhotoFrame(400, 200, new PhotoStickerEdit { CropSize = 1, OffsetY = 0.1 }, 100, new PointD(50, 50));
            Expect(up.MidY < 50, "a positive offsetY moves the photo up (as on the Mac)");
            Expect(HexColor.Parse("#FFE3EC") == (0xFF, 0xE3, 0xEC) && HexColor.Parse("nope") == null, "hex colours");
        }
        finally
        {
            Cleanup(folder);
        }
    }

    // MARK: - Cocoon

    private static void TestCocoonBasics()
    {
        var folder = MakeSandbox();
        try
        {
            var files = SandboxFiles(folder);
            var store = new CocoonStore(Path.Combine(folder, "Support"), () => 24);
            var added = store.Add(files);
            Expect(added.Count == 3 && store.Items.Count == 3, "three items added (including a folder)");
            Expect(store.Items.Any(i => i.IsDirectory && i.Name == "Project"), "folder is recognised");
            Expect(store.Add(new[] { files[0] }).Count == 1 && store.Items.Count == 3, "adding the same file again doesn't duplicate it");
            Expect(store.Add(new[] { Path.Combine(folder, "nope.txt") }).Count == 0, "files that don't exist are ignored");
            var report = store.Items.First(i => i.Name == "Report.pdf");
            var photo = store.Items.First(i => i.Name == "Photo.png");
            store.SetPinned(new[] { report.ID, photo.ID }, true);
            Expect(store.Pinned.Count() == 2 && store.Items[0].Pinned, "pinned files come first");
            var firstPinned = store.Pinned.First().ID;
            store.Move(store.Pinned.ElementAt(1).ID, firstPinned);
            Expect(store.Pinned.ElementAt(1).ID == firstPinned, "drag to rearrange pinned files");
            var projectID = store.Recent.First().ID;
            store.Move(projectID, firstPinned);
            Expect(store.Recent.First().ID == projectID, "a recent file can't be dragged among pinned ones");
            store.SetPinned(new[] { report.ID }, false);
            Expect(store.Recent.Any(i => i.ID == report.ID), "unpinned files become recent");
            store.ClearRecent();
            Expect(store.Items.Select(i => i.Name).SequenceEqual(new[] { "Photo.png" }), "Clear Recent keeps pinned files");
            store.Remove(store.Items.Select(i => i.ID).ToList());
            Expect(store.IsEmpty, "remove empties the Cocoon");
            foreach (var file in files)
            {
                Expect(File.Exists(file) || Directory.Exists(file), $"original {Path.GetFileName(file)} still exists");
            }
            Expect(CocoonKinds.Of(files[0], false) == CocoonKind.Pdf, "PDF kind");
            Expect(CocoonKinds.Of(files[1], false) == CocoonKind.Image, "image kind");
            Expect(CocoonKinds.Of(files[2], true) == CocoonKind.Folder, "folder kind");
            Expect(CocoonKinds.Of("setup.exe", false) == CocoonKind.App, "Windows programs are apps");
        }
        finally
        {
            Cleanup(folder);
        }
    }

    private static void TestCocoonPersistence()
    {
        var folder = MakeSandbox();
        try
        {
            var files = SandboxFiles(folder);
            var support = Path.Combine(folder, "Support");
            var store = new CocoonStore(support, () => 24);
            store.Add(new[] { files[0] }, pin: true);
            store.Add(new[] { files[1] });
            var reopened = new CocoonStore(support, () => 24);
            Expect(reopened.Items.Count == 2, "both files are back after a restart");
            Expect(reopened.Pinned.FirstOrDefault()?.Name == "Report.pdf", "pinned stays pinned");
            Expect(reopened.Recent.FirstOrDefault()?.Name == "Photo.png", "recent stays recent");

            var json = File.ReadAllText(Path.Combine(support, "Cocoon.json"));
            using var document = JsonDocument.Parse(json);
            var first = document.RootElement.GetProperty("items")[0];
            Expect(document.RootElement.GetProperty("version").GetInt32() == 1, "versioned file");
            Expect(first.GetProperty("addedAt").ValueKind == JsonValueKind.Number, "dates as seconds since 2001, like Swift");
            Expect(first.GetProperty("id").GetString() == first.GetProperty("id").GetString()!.ToUpperInvariant(), "upper-case IDs, like Swift");
            Expect(!first.TryGetProperty("bookmark", out _), "no macOS bookmark is invented");

            File.WriteAllText(Path.Combine(support, "Cocoon.json"), "not json");
            var broken = new CocoonStore(support, () => 24);
            Expect(broken.IsEmpty, "an unreadable file doesn't crash");
            Expect(File.Exists(Path.Combine(support, "Cocoon.unreadable.json")), "and a copy of it is kept");
        }
        finally
        {
            Cleanup(folder);
        }
    }

    private static void TestCocoonMissing()
    {
        var folder = MakeSandbox();
        try
        {
            var files = SandboxFiles(folder);
            var store = new CocoonStore(Path.Combine(folder, "Support"), () => 0);
            store.Add(new[] { files[0], files[1] });
            File.Delete(files[1]);
            store.Refresh();
            Expect(store.Missing.Count == 1, "notices the deleted file");
            var photo = store.Items.First(i => i.Name == "Photo.png");
            Expect(store.Missing.Contains(photo.ID) && CocoonStore.CurrentPath(photo) == null, "a missing file has no location");
            Expect(CocoonStore.CurrentPath(photo with { Path = @"C:\$Recycle.Bin\S-1\x.png" }) == null, "the Recycle Bin counts as gone");
            store.Remove(new[] { photo.ID });
            Expect(store.Missing.Count == 0, "removing it forgets that it was missing");
        }
        finally
        {
            Cleanup(folder);
        }
    }

    private static void TestCocoonExpiry()
    {
        var folder = MakeSandbox();
        try
        {
            var files = SandboxFiles(folder);
            var support = Path.Combine(folder, "Support");
            var start = DateTime.UtcNow;
            var store = new CocoonStore(support, () => 24, () => start);
            store.Add(new[] { files[0] }, pin: true);
            store.Add(new[] { files[1] });
            var later = new CocoonStore(support, () => 24, () => start.AddDays(2));
            later.Refresh();
            Expect(later.Items.Select(i => i.Name).SequenceEqual(new[] { "Report.pdf" }), "recent file expired after a day, pinned stayed");
            var keepAll = new CocoonStore(support, () => 0, () => start.AddDays(30));
            keepAll.Add(new[] { files[1] });
            keepAll.Refresh();
            Expect(keepAll.Items.Count == 2, "“Until I clear them” keeps recent files");
        }
        finally
        {
            Cleanup(folder);
        }
    }

    private static void TestRecentDownloads()
    {
        var folder = MakeSandbox();
        try
        {
            var downloads = Path.Combine(folder, "Downloads");
            Directory.CreateDirectory(downloads);
            var names = new[] { "old.zip", "new.pdf", "partial.crdownload" };
            for (var i = 0; i < names.Length; i++)
            {
                var path = Path.Combine(downloads, names[i]);
                File.WriteAllText(path, "");
                File.SetCreationTimeUtc(path, DateTime.UtcNow.AddMinutes(i));
            }
            var newest = RecentDownloads.Newest(downloads, 5).Select(Path.GetFileName).ToList();
            Expect(!newest.Contains("partial.crdownload"), "unfinished downloads are skipped");
            Expect(newest.ToHashSet().SetEquals(new[] { "old.zip", "new.pdf" }), "finished downloads are listed");
            Expect(RecentDownloads.Newest(Path.Combine(folder, "nope")).Count == 0, "a missing folder is just empty");
        }
        finally
        {
            Cleanup(folder);
        }
    }

    // MARK: - Updates

    private static void TestVersionCompare()
    {
        Expect(ReleaseNotes.Compare("1.10.0", "1.9.2") > 0, "1.10.0 > 1.9.2");
        Expect(ReleaseNotes.Compare("1.4.0", "1.4.0-beta.2") > 0, "release > beta");
        Expect(ReleaseNotes.Compare("1.4.0-beta.10", "1.4.0-beta.2") > 0, "beta.10 > beta.2");
        Expect(ReleaseNotes.Compare("v1.3.0", "1.3") == 0, "v1.3.0 == 1.3");
        Expect(ReleaseNotes.Compare("1.3.0", "1.4.0") < 0, "1.3.0 < 1.4.0");
    }

    private static void TestUpdateKind()
    {
        Expect(ReleaseNotes.Kind("1.3.0", "2.0.0") == UpdateKind.Major, "major");
        Expect(ReleaseNotes.Kind("1.3.0", "1.4.0") == UpdateKind.Feature, "features");
        Expect(ReleaseNotes.Kind("1.3.0", "1.3.1") == UpdateKind.Fixes, "fixes");
    }

    private static void TestReleaseHighlights()
    {
        var markdown = "- **Cocoon**: keep files handy.\n  More text.\n- Fixed a [bug](https://x.y).\n\n---\n\n- Download below";
        var lines = ReleaseNotes.Highlights(markdown);
        Expect(lines.SequenceEqual(new[] { "Cocoon: keep files handy. More text.", "Fixed a bug." }), "markdown bullets, joined and cleaned");
        Expect(ReleaseNotes.Highlights(markdown.Replace("\n", "\r\n")).Count == 2, "Windows line endings too");
    }

    private static void TestGitHubReleases()
    {
        var json = """
            [{"tag_name":"v1.4.0","name":"SpiderNotch 1.4.0","published_at":"2026-11-07T10:00:00Z","body":"- New","html_url":"https://github.com/a/b/releases/tag/v1.4.0","prerelease":false,"draft":false},
             {"tag_name":"v1.5.0-beta.1","name":"Beta","published_at":"2026-11-08T10:00:00Z","body":"","prerelease":true,"draft":false},
             {"tag_name":"v9.0.0","draft":true}]
            """;
        var releases = ReleaseNotes.ParseGitHubReleases(json);
        Expect(releases.Count == 2, "drafts are skipped");
        Expect(releases[0].Version == "1.4.0" && releases[0].Date != null, "version and date");
        Expect(releases[^1].IsPrerelease, "betas are marked");
        Expect(ReleaseNotes.ParseGitHubReleases("{\"message\":\"rate limited\"}").Count == 0, "an error answer is just empty");
    }

    private static void TestAppLinks()
    {
        var links = new AppLinks("ymmhzrtp7d-tech/SpiderNotch");
        Expect(links.Repository.Contains('/'), "repository looks like owner/name");
        Expect(new Uri(links.RepositoryUrl).Host == "github.com", "repository is on GitHub");
        Expect(links.ReleasesUrl.EndsWith("/releases"), "releases link");
        var bug = links.BugReportUrl("1.6.0", "Windows 11 (x64)");
        Expect(bug.Contains("issues/new") && bug.Contains("template=bug_report.yml") && bug.Contains("Windows%2011"), "bug report link uses the form");
        Expect(links.FeatureRequestUrl.Contains("feature_request.yml"), "feature request link");
        Expect(new AppLinks("").Repository.Contains('/'), "a missing repository falls back to the real one");
    }
}
