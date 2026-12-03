// NotchController.cs
// The "brain" (a port of the Mac's NotchController): it puts the character's
// window at the pretend notch, follows the pointer, tells the character when
// to come out and when to go back, opens the island when you hover, and opens
// the app switcher when you click the character.
//
//   push the pointer to the notch     → the island opens with the Cocoon (your
//                                       file hub), and the character hangs below
//                                       it. It never depends on anything playing.
//   ... while media is playing        → the island opens on Now Playing instead,
//                                       with a tab to switch to the Cocoon
//   media stops while it's open       → the island switches to the Cocoon
//   drag files to the notch           → the Cocoon opens with its drop zones
//   click the character               → the app switcher
//   click the song / video            → jump to where it's playing
//   move away                         → everything goes back into the notch
//
// A game, film or presentation that fills the screen is left alone.

using Microsoft.Win32;
using SpiderNotch.Core;
using SpiderNotch.Windows.Island;
using SpiderNotch.Windows.Media;
using SpiderNotch.Windows.Native;
using SpiderNotch.Windows.Stage;

namespace SpiderNotch.Windows;

internal sealed class NotchController
{
    private readonly MouseWatcher watcher = new();
    private readonly NotchHandleWindow handle = new();
    private readonly IslandController island = new();
    private readonly MediaCenter media = MediaCenter.Shared;
    private readonly CocoonModel cocoon = CocoonModel.Shared;
    private StageWindow? stage;
    private MonitorInfo? monitor;
    private NotchGeometry? geometry;
    private StageLayout? layout;
    private Sticker? sticker;
    private SpiderSettings settings = SpiderSettings.Current(AppServices.Settings);
    private GlassSettings glass = GlassSettings.Current(AppServices.Settings);
    private IslandSize islandSize = IslandSize.Current(AppServices.Settings);
    private (string Monitor, string Position, double Offset, bool Handle) placement;

    /// <summary>A character you're trying on ("Try on Notch"), shown until it goes back in.</summary>
    private string? trialID;
    /// <summary>Extra room below the notch for the character (while the island is open).</summary>
    private double extraDrop;

    private Later? dropTask;
    private Later? retractTask;
    private DateTime demoUntil = DateTime.MinValue;
    private bool cursorWasOnSpider;
    private DateTime lastPoke = DateTime.MinValue;
    private bool stickerClickable;
    /// <summary>The left button went down away from the notch (maybe dragging files towards it).</summary>
    private bool dragStartedElsewhere;

    /// <summary>How long the pointer must rest at the notch before anything happens (avoids accidents).</summary>
    private const double HoverDelay = 0.09;
    /// <summary>How long it waits after you move away before going back in.</summary>
    private const double LeaveDelay = 0.35;
    /// <summary>The same, while the island is open (a little more forgiving).</summary>
    private const double IslandLeaveDelay = 0.45;
    /// <summary>The same, after you've clicked something in the Cocoon.</summary>
    private const double EngagedLeaveDelay = 2.5;

    private static SettingsStore Store => AppServices.Settings;
    private bool CocoonEnabled => Store.GetBool(Preferences.Key.CocoonEnabled);

    /// <summary>Hovering opens the Cocoon, even when it's empty and nothing is playing.</summary>
    private bool CocoonOnHover => CocoonEnabled && Store.GetBool(Preferences.Key.CocoonOpenOnHover);

    /// <summary>Something is playing that the Now Playing island can show.</summary>
    private bool MediaAvailable => settings.NowPlaying && media.HasSomethingToShow && media.CurrentSession != null;

    // MARK: - Start & stop

    public void Start()
    {
        SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        AppServices.StickerChanged += OnStickerChanged;
        AppServices.DemoRequested += id => ShowDemo(characterID: id);
        AppServices.AppSwitcherRequested += OnAppSwitcherRequested;
        AppServices.QuickSettingsRequested += OpenQuickSettings;
        AppServices.CocoonRequested += () => OpenCocoon(explicitly: true);
        AppServices.SettingsRequested += _ => OnSettingsOpening();

        watcher.Moved += MouseMoved;
        watcher.ButtonPressed += point => island.ClickedAt(point);
        watcher.IsBusy = IsWatchingClosely;

        island.Closed += IslandDidClose;
        island.ClickedBesideIsland += ClickedBesideIsland;
        island.OpenMediaSource += OpenMediaSource;
        island.TabsAvailable = () => new IslandTabs(MediaAvailable, CocoonEnabled, true);
        island.Start();

        media.Changed += MediaChanged;
        media.Start();

        placement = CurrentPlacement();
        LoadSticker();
        Rebuild();
        UpdateWatcher();
    }

    public void Stop()
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        watcher.Stop();
        island.Close(returnFocus: false);
        handle.Hide();
        stage?.Hide();
        media.Stop();
    }

    private static (string, string, double, bool) CurrentPlacement() => (
        Store.GetString(Preferences.Key.IslandMonitor),
        Store.GetString(Preferences.Key.IslandPosition),
        Store.GetDouble(Preferences.Key.IslandOffsetX),
        Store.GetBool(Preferences.Key.ShowHandle));

    /// <summary>Re-reads the settings and applies whatever changed.</summary>
    public void ReloadSettings()
    {
        ReloadIslandLook();
        var newPlacement = CurrentPlacement();
        var newSettings = SpiderSettings.Current(Store);
        if (newSettings == settings && newPlacement == placement)
        {
            island.RefreshTabs();
            return;
        }
        var old = settings;
        var oldPlacement = placement;
        settings = newSettings;
        placement = newPlacement;

        if (newSettings.Enabled != old.Enabled) UpdateWatcher();
        if (!newSettings.NowPlaying && island.IsOpen && island.Mode == IslandMode.NowPlaying)
        {
            // Now Playing is only an extra: fall back to the Cocoon when it's on.
            if (CocoonEnabled) island.SwitchHover(IslandMode.Files);
            else island.Close(returnFocus: false);
        }
        if (!CocoonEnabled && island.IsOpen && island.Mode == IslandMode.Files) island.Close(returnFocus: false);

        if (newPlacement != oldPlacement)
        {
            // The notch moved (another monitor, side or offset): start afresh there.
            island.Close(returnFocus: false);
            extraDrop = 0;
            Rebuild();
        }
        else if (newSettings.CharacterID != old.CharacterID || newSettings.Border != old.Border)
        {
            LoadSticker();
            Rebuild();
        }
        else if (newSettings.MotionAndLooks != old.MotionAndLooks || newSettings.Enabled != old.Enabled)
        {
            Rebuild(); // size, speed, style, position, swing, on/off… changed
        }
        island.RefreshTabs();
    }

    /// <summary>The glass or size settings changed: redraw the open island, and keep the character just below it.</summary>
    private void ReloadIslandLook()
    {
        var newGlass = GlassSettings.Current(Store);
        var newSize = IslandSize.Current(Store);
        if (newGlass == glass && newSize == islandSize) return;
        glass = newGlass;
        islandSize = newSize;
        island.Relayout();
        if (island.IsOpen && island.Mode != IslandMode.Apps && stage?.IsOut == true)
        {
            var depth = island.DepthBelowNotch;
            if (Math.Abs(depth - extraDrop) > 0.01)
            {
                extraDrop = depth;
                Rebuild();
            }
        }
    }

    // MARK: - Building the window

    private void LoadSticker() => sticker = Characters.LoadSticker(trialID ?? settings.CharacterID, settings.Border);

    private void Rebuild()
    {
        var wasOut = stage?.IsOut ?? false;
        monitor = Monitors.Chosen(placement.Monitor);
        if (monitor == null)
        {
            geometry = null;
            layout = null;
            handle.Hide();
            stage?.HideNow();
            stage?.Hide();
            return;
        }
        var position = Names.Parse(placement.Position, StickerPosition.Center);
        var newGeometry = NotchGeometry.ForScreen(monitor.Frame, position, placement.Offset, monitor.Scale);
        sticker ??= Characters.LoadSticker(trialID ?? settings.CharacterID, settings.Border);
        var newLayout = new StageLayout(newGeometry, settings.EffectiveMotion, sticker.Shape, extraDrop);
        geometry = newGeometry;
        layout = newLayout;
        watcher.Monitor = monitor;
        island.Monitor = monitor;
        handle.Update(newGeometry, monitor, settings.Enabled && placement.Handle);

        if (stage == null)
        {
            stage = new StageWindow();
            stage.StickerClicked += StickerClicked;
            stage.PointerLeft += () => SetStickerClickable(false);
        }
        stage.Configure(newLayout, sticker, monitor);
        stage.CharacterHidden = !settings.StickerVisible;

        if (wasOut)
        {
            stage.ShowQuietly();
            island.KeepOnTop();
            stage.ShowHanging();
        }
        else
        {
            stage.Hide();
        }
    }

    // MARK: - Mouse

    /// <summary>Watch the pointer closely only near the notch or while something is out.</summary>
    private bool IsWatchingClosely(PointD point)
    {
        if (island.IsOpen || stage?.IsOut == true || dropTask != null || retractTask != null) return true;
        if (geometry is not { } notch) return false;
        return point.Y < notch.HotZone.Bottom + 140 && point.X > notch.HotZone.Left - 300 && point.X < notch.HotZone.Right + 300;
    }

    private void MouseMoved(PointD point, double deltaX)
    {
        // The island is clickable only where it is (its shadow lets clicks through).
        island.PointerMoved(point);
        // While the app switcher is open, it decides what happens.
        if (island.IsOpen && island.Mode == IslandMode.Apps) return;
        if (!settings.Enabled || geometry is not { } notch || layout is not { } stageLayout || stage is not { } character) return;

        var isOut = character.IsOut;
        var islandRect = island.IsOpen ? island.IslandScreenRect : null;

        // Clicks may land on the character only while the pointer is right on it;
        // everywhere else they pass straight through to your apps.
        SetStickerClickable(isOut && settings.StickerVisible && character.StickerContains(point));

        // Dragging files towards the notch opens the Cocoon with its drop zones.
        // (Windows doesn't say what's being dragged, so any drag that started
        // elsewhere and reaches the notch counts.)
        var dragging = watcher.LeftButtonDown;
        if (!dragging)
        {
            dragStartedElsewhere = false;
            if (cocoon.IsDraggingFiles) cocoon.EndDrag();
        }
        else if (!dragStartedElsewhere && !notch.HotZone.Inflate(70, 34).Contains(point) && !(islandRect?.Contains(point) ?? false))
        {
            dragStartedElsewhere = true;
        }
        if (dragging && dragStartedElsewhere && CocoonEnabled)
        {
            var dragZone = notch.HotZone.Inflate(70, 34);
            if (dragZone.Contains(point) || (islandRect?.Contains(point) ?? false))
            {
                cocoon.IsDraggingFiles = true;
                CancelRetract();
                if (!island.IsOpen || island.Mode != IslandMode.Files) OpenCocoon(explicitly: false);
            }
        }

        // Quick exit: the pointer is far from the notch and nothing is happening.
        if (!isOut && dropTask == null && islandRect == null && point.Y > notch.HotZone.Bottom + 60) return;

        var inside = notch.HotZone.Contains(point) || (isOut && stageLayout.KeepAliveZone.Contains(point));
        if (islandRect is { } rect && rect.Inflate(18, 18).Contains(point)) inside = true;
        if (island.HoldsOpen) inside = true; // dragging a slider or files, or the Cocoon is pinned open

        if (inside)
        {
            CancelRetract();
            if (!isOut && dropTask == null && !island.IsOpen && monitor != null && Monitors.FullScreenAppIsShowing(monitor))
            {
                return; // a game or film fills the screen: stay out of the way
            }
            if (!isOut && dropTask == null) ScheduleDrop();
        }
        else
        {
            CancelDrop();
            if ((isOut || islandRect != null) && retractTask == null && DateTime.UtcNow >= demoUntil)
            {
                var delay = island.IsEngaged ? EngagedLeaveDelay : (islandRect != null ? IslandLeaveDelay : LeaveDelay);
                ScheduleRetract(delay);
            }
        }

        // Bumping into the character gives it a push.
        var onSpider = isOut && settings.StickerVisible && stageLayout.StickerZone.Contains(point);
        if (onSpider && !cursorWasOnSpider && (DateTime.UtcNow - lastPoke).TotalSeconds > 0.3)
        {
            lastPoke = DateTime.UtcNow;
            character.Poke(deltaX);
        }
        cursorWasOnSpider = onSpider;
    }

    private void ScheduleDrop()
    {
        dropTask = Later.Run(HoverDelay, () =>
        {
            dropTask = null;
            DropNow();
        });
    }

    private void ScheduleRetract(double delay)
    {
        retractTask = Later.Run(delay, () =>
        {
            retractTask = null;
            RetractNow();
        });
    }

    private void CancelDrop()
    {
        dropTask?.Cancel();
        dropTask = null;
    }

    private void CancelRetract()
    {
        retractTask?.Cancel();
        retractTask = null;
    }

    /// <summary>Brings the character out, and the island too.</summary>
    private void DropNow(bool allowIsland = true)
    {
        if (stage == null || geometry is not { } notch) return;
        var choice = allowIsland && !island.IsOpen
            ? HoverIslandRules.Choose(settings.Enabled, MediaAvailable, CocoonOnHover)
            : HoverIsland.None;
        var showMedia = choice == HoverIsland.NowPlaying;
        var showFiles = choice == HoverIsland.Files;

        // Make room for the island before the character comes out.
        // (Now Playing and the Cocoon are the same height, so this works for both.)
        if (!stage.IsOut)
        {
            double wanted = 0;
            if (showMedia || showFiles) wanted = IslandController.NowPlayingDepth(notch);
            else if (island.IsOpen && island.Mode != IslandMode.Apps) wanted = island.DepthBelowNotch;
            if (Math.Abs(wanted - extraDrop) > 0.01)
            {
                extraDrop = wanted;
                Rebuild();
            }
        }
        if (showMedia) island.OpenNowPlaying(notch);
        else if (showFiles) island.OpenFiles(notch);
        if (stage is not { } current) return;
        current.ShowQuietly();
        island.KeepOnTop();
        current.DropCharacter();
    }

    /// <summary>Sends everything back into the notch (the island too).</summary>
    private void RetractNow()
    {
        if (stage is not { } character) return;
        SetStickerClickable(false);
        if (island.IsOpen && island.Mode != IslandMode.Apps) island.Close(returnFocus: false);
        character.Climb(() =>
        {
            // Once it's gone, take the window off screen entirely: zero cost while hidden.
            if (!character.IsOut) character.Hide();
            FinishTrialIfNeeded();
        });
    }

    private void SetStickerClickable(bool clickable)
    {
        if (clickable == stickerClickable) return;
        stickerClickable = clickable;
        if (stage != null) stage.ClickThrough = !clickable;
    }

    // MARK: - Clicking

    /// <summary>You clicked the character: a happy hop, then the app switcher.</summary>
    private void StickerClicked()
    {
        if (stage is not { IsOut: true } character || geometry is not { } notch) return;
        // Remember the window you're using before SpiderNotch takes the focus.
        var previous = Win32.GetForegroundWindow();
        CancelDrop();
        CancelRetract();
        demoUntil = DateTime.UtcNow.AddSeconds(1.0); // stay out during the reaction
        if (island.IsOpen)
        {
            // Now Playing or the Cocoon is open: it turns into the app switcher.
            if (island.Mode == IslandMode.Apps) return;
            SetStickerClickable(false);
            character.Celebrate();
            Later.Run(0.18, () =>
            {
                island.SwitchToApps(previous);
                Later.Run(0.34, RetractNow);
            });
            return;
        }
        SetStickerClickable(false);
        character.Celebrate();
        Later.Run(0.18, () =>
        {
            island.Open(notch, previous);
            // The island now covers it, so it can quietly go back into the notch.
            Later.Run(0.34, RetractNow);
        });
    }

    /// <summary>A click in the island's shadow: maybe it was meant for the character.</summary>
    private void ClickedBesideIsland(PointD point)
    {
        if (stage is not { IsOut: true } character || !character.StickerContains(point)) return;
        StickerClicked();
    }

    /// <summary>You clicked the song or video: go to where it's playing.</summary>
    private void OpenMediaSource(MediaSession session)
    {
        media.OpenSource(session);
        CancelDrop();
        CancelRetract();
        RetractNow();
    }

    private void IslandDidClose()
    {
        cursorWasOnSpider = false;
        demoUntil = DateTime.MinValue;
        SetStickerClickable(false);
        // The character was hanging from the island: it goes back in too.
        if (extraDrop > 0 && stage?.IsOut == true) RetractNow();
        // If the pointer is still at the notch, the next move brings it out again.
    }

    /// <summary>Media is only an extra: when it stops while showing, the island switches to the Cocoon.</summary>
    private void MediaChanged()
    {
        if (island.IsOpen && island.Mode == IslandMode.NowPlaying && !MediaAvailable && CocoonEnabled)
        {
            island.SwitchHover(IslandMode.Files);
        }
        island.RefreshNowPlaying();
        island.RefreshTabs();
    }

    // MARK: - Cocoon and Quick Settings

    /// <summary>Opens the Cocoon with the character hanging below it. <paramref name="explicitly"/> (tray menu): stays until you click outside or press Esc.</summary>
    public void OpenCocoon(bool explicitly)
    {
        if (!CocoonEnabled) return;
        if (layout == null) Rebuild();
        if (geometry is not { } notch) return;
        CancelDrop();
        CancelRetract();
        if (island.IsOpen && island.Mode == IslandMode.Apps)
        {
            island.Close(returnFocus: false);
            return;
        }
        if (explicitly) cocoon.StayUntilClickOutside = true;
        var depth = IslandController.NowPlayingDepth(notch);
        if (stage?.IsOut != true && Math.Abs(extraDrop - depth) > 0.01)
        {
            extraDrop = depth;
            Rebuild();
        }
        island.OpenFiles(notch, explicitly);
        if (stage is { IsOut: false } character)
        {
            character.ShowQuietly();
            island.KeepOnTop();
            character.DropCharacter();
        }
    }

    /// <summary>Opens Quick Settings in the island (tray menu, or its tab).</summary>
    public void OpenQuickSettings()
    {
        if (layout == null) Rebuild();
        if (geometry is not { } notch) return;
        CancelDrop();
        CancelRetract();
        if (island.IsOpen && island.Mode == IslandMode.Apps)
        {
            island.Close(returnFocus: false);
            return;
        }
        var depth = IslandController.NowPlayingDepth(notch);
        if (stage?.IsOut != true && Math.Abs(extraDrop - depth) > 0.01)
        {
            extraDrop = depth;
            Rebuild();
        }
        island.OpenControls(notch);
        if (stage is { IsOut: false } character)
        {
            character.ShowQuietly();
            island.KeepOnTop();
            character.DropCharacter();
        }
    }

    // MARK: - Demo

    /// <summary>
    /// Brings the character out for a few seconds without hovering (first-launch
    /// hello, "Say Hi Now", Test Drop and "Try on Notch"). <paramref name="characterID"/>
    /// tries another character for this one demo.
    /// </summary>
    public void ShowDemo(double after = 0, string? characterID = null)
    {
        void Run()
        {
            if (characterID is { } id && id != settings.CharacterID && Characters.Exists(id))
            {
                if (island.IsOpen) island.Close(returnFocus: false);
                trialID = id;
                LoadSticker();
                extraDrop = 0;
                Rebuild();
            }
            else if (layout == null || (extraDrop > 0 && stage?.IsOut != true))
            {
                extraDrop = 0;
                Rebuild();
            }
            const double showFor = 3.5;
            demoUntil = DateTime.UtcNow.AddSeconds(showFor);
            CancelRetract();
            DropNow(allowIsland: false);
            Later.Run(showFor + 0.1, () =>
            {
                // Go back in, unless another demo started or the pointer is on it.
                if (DateTime.UtcNow < demoUntil || IsCursorNearby()) return;
                RetractNow();
            });
        }
        if (after > 0) Later.Run(after, Run);
        else Run();
    }

    /// <summary>After trying on a character, your own character comes back.</summary>
    private void FinishTrialIfNeeded()
    {
        if (trialID == null) return;
        trialID = null;
        LoadSticker();
        Rebuild();
    }

    private bool IsCursorNearby()
    {
        if (!settings.Enabled || geometry is not { } notch || layout is not { } stageLayout) return false;
        var point = watcher.Current;
        if (island.IslandScreenRect is { } rect && rect.Contains(point)) return true;
        return notch.HotZone.Contains(point) || stageLayout.KeepAliveZone.Contains(point);
    }

    // MARK: - System events

    private void OnDisplaysChanged(object? sender, EventArgs e) =>
        App.Current.Dispatcher.BeginInvoke(() =>
        {
            island.Close(returnFocus: false);
            extraDrop = 0;
            Rebuild();
        });

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) OnDisplaysChanged(sender, e);
    }

    private void OnStickerChanged()
    {
        LoadSticker();
        Rebuild();
    }

    /// <summary>Quick Settings' "App Switcher" button.</summary>
    private void OnAppSwitcherRequested()
    {
        if (!island.IsOpen || island.Mode == IslandMode.Apps) return;
        CancelDrop();
        CancelRetract();
        island.SwitchToApps(Win32.GetForegroundWindow());
        if (stage?.IsOut == true) RetractNow();
    }

    /// <summary>Settings is opening from inside the island: get out of its way.</summary>
    private void OnSettingsOpening()
    {
        if (island.IsOpen && island.Mode == IslandMode.Controls) island.Close(returnFocus: false);
    }

    private void UpdateWatcher()
    {
        if (settings.Enabled)
        {
            watcher.Start();
            handle.Update(geometry, monitor, placement.Handle);
        }
        else
        {
            watcher.Stop();
            CancelDrop();
            CancelRetract();
            island.Close(returnFocus: true);
            handle.Hide();
            if (stage?.IsOut == true) RetractNow();
        }
    }
}
