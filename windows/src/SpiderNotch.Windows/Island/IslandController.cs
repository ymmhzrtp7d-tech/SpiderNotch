// IslandController.cs
// Opens and closes the island (a port of the Mac's IslandController), in one
// of four modes:
//
// • The app switcher (click the character). It closes after you pick an app,
//   when you click outside it, when you press Esc, or a moment after the
//   pointer has wandered off.
// • Now Playing (hover the notch while media plays). It opens without taking
//   the keyboard from your app, and NotchController closes it when you leave.
// • The Cocoon (files you keep handy): on hover, or when you drag files to the
//   notch. It stays open while you use it, or as long as you like (pin button).
// • Quick Settings (its tab, or the tray menu).

using System.Windows.Input;
using SpiderNotch.Core;
using SpiderNotch.Windows.Media;
using SpiderNotch.Windows.Native;

namespace SpiderNotch.Windows.Island;

internal sealed class IslandController
{
    private readonly RunningApps apps = new();
    private IslandWindow? window;
    private IslandMetrics? metrics;
    private NotchGeometry? geometry;
    private IntPtr previousWindow;
    private Later? awayTask;
    private bool isClosing;
    private bool isPicking;

    /// <summary>How long the app switcher waits after the pointer leaves before closing by itself.</summary>
    private const double AwayDelay = 1.6;

    public bool IsOpen { get; private set; }
    public IslandMode Mode { get; private set; } = IslandMode.Apps;
    /// <summary>True while you're dragging one of the Now Playing sliders.</summary>
    public bool IsInteracting { get; private set; }
    /// <summary>The monitor the island opens on.</summary>
    public MonitorInfo? Monitor { get; set; }

    /// <summary>The island has finished closing.</summary>
    public event Action? Closed;
    /// <summary>A click beside the island (in its shadow), in the monitor's DIPs.</summary>
    public event Action<PointD>? ClickedBesideIsland;
    /// <summary>You clicked the song or video: open where it's playing.</summary>
    public event Action<MediaSession>? OpenMediaSource;
    /// <summary>Which tabs to show beside the notch.</summary>
    public Func<IslandTabs>? TabsAvailable { get; set; }

    private static CocoonModel Cocoon => CocoonModel.Shared;
    private static QuickSettingsModel Quick => QuickSettingsModel.Shared;
    private static IslandSize Size => IslandSize.Current(AppServices.Settings);

    /// <summary>True while the island must stay open even if the pointer wanders off.</summary>
    public bool HoldsOpen
    {
        get
        {
            if (!IsOpen || isClosing) return false;
            if (IsInteracting) return true;
            if (Mode == IslandMode.Files) return Cocoon.PinnedOpen || Cocoon.StayUntilClickOutside || Cocoon.IsDraggingFiles || Cocoon.DraggingID != null;
            if (Mode == IslandMode.Controls) return Quick.IsInteracting;
            return false;
        }
    }

    /// <summary>You clicked inside the Cocoon or Quick Settings: it waits longer before closing by itself.</summary>
    public bool IsEngaged => IsOpen && Mode switch
    {
        IslandMode.Files => Cocoon.Engaged,
        IslandMode.Controls => Quick.Engaged,
        _ => false,
    };

    public void Start() => Cocoon.Attach();

    /// <summary>The open island in the monitor's DIPs.</summary>
    public RectD? IslandScreenRect => IsOpen && metrics != null ? metrics.IslandScreenRect : null;

    /// <summary>How far the open island reaches below the notch (the character hangs below it).</summary>
    public double DepthBelowNotch => IsOpen && metrics != null ? metrics.DepthBelowNotch : 0;

    /// <summary>How far Now Playing (and the Cocoon) will reach below the notch, before it opens.</summary>
    public static double NowPlayingDepth(NotchGeometry geometry) => IslandMetrics.NowPlayingDepth(geometry, Size);

    // MARK: - Opening

    /// <summary>Opens the app switcher from the notch. <paramref name="previous"/> is the window you were using.</summary>
    public void Open(NotchGeometry notch, IntPtr previous)
    {
        if (IsOpen) return;
        RememberPrevious(previous);
        apps.Reload(previousWindow);
        Present(IslandMode.Apps, notch, new IslandMetrics(notch, ContentSizes.Apps(apps.Apps.Count), Size));
        // You clicked the character, so SpiderNotch takes the keyboard for a moment (arrow keys, Enter, Esc).
        if (window != null)
        {
            window.NoActivate = false;
            window.TakeFocus();
        }
    }

    public void OpenNowPlaying(NotchGeometry notch) => OpenHover(IslandMode.NowPlaying, notch);

    /// <summary>Opens the Cocoon. <paramref name="explicitly"/> (tray menu) takes the keyboard and stays until you click outside.</summary>
    public void OpenFiles(NotchGeometry notch, bool explicitly = false)
    {
        if (IsOpen)
        {
            if (Mode != IslandMode.Files) SwitchHover(IslandMode.Files);
        }
        else
        {
            OpenHover(IslandMode.Files, notch);
        }
        if (explicitly && window != null)
        {
            Cocoon.Engaged = true;
            window.NoActivate = false;
            window.TakeFocus();
        }
    }

    /// <summary>Opens Quick Settings (or switches to it).</summary>
    public void OpenControls(NotchGeometry notch)
    {
        if (IsOpen)
        {
            if (Mode == IslandMode.Apps) return;
            SwitchHover(IslandMode.Controls);
        }
        else
        {
            OpenHover(IslandMode.Controls, notch);
        }
        Quick.Engaged = true;
    }

    private IslandMetrics HoverMetrics(IslandMode mode, NotchGeometry notch) => IslandMetrics.ForHover(mode, notch, Size, apps.Apps.Count);

    /// <summary>The size or glass settings changed: resize and redraw the open island.</summary>
    public void Relayout()
    {
        if (!IsOpen || isClosing || geometry == null || window == null || Monitor == null) return;
        var newMetrics = Mode == IslandMode.Apps
            ? new IslandMetrics(geometry, ContentSizes.Apps(apps.Apps.Count), Size)
            : HoverMetrics(Mode, geometry);
        metrics = newMetrics;
        window.Relayout(Monitor, newMetrics);
    }

    private void OpenHover(IslandMode mode, NotchGeometry notch)
    {
        if (IsOpen) return;
        apps.Reload(Win32.GetForegroundWindow());
        Present(mode, notch, HoverMetrics(mode, notch));
        if (mode == IslandMode.NowPlaying) RefreshNowPlaying();
    }

    /// <summary>Switches between Now Playing, the Cocoon and Quick Settings (the tabs beside the notch).</summary>
    public void SwitchHover(IslandMode newMode)
    {
        if (!IsOpen || isClosing || newMode == Mode || newMode == IslandMode.Apps || Mode == IslandMode.Apps
            || geometry == null || window == null || Monitor == null) return;
        var newMetrics = HoverMetrics(newMode, geometry);
        Mode = newMode;
        IsInteracting = false;
        metrics = newMetrics;
        window.SwitchMode(newMode, Monitor, newMetrics);
        if (newMode == IslandMode.NowPlaying) RefreshNowPlaying();
    }

    /// <summary>Re-checks which tabs should show.</summary>
    public void RefreshTabs()
    {
        if (!IsOpen || isClosing || Mode == IslandMode.Apps || window == null || metrics == null) return;
        window.SetTabs(TabsAvailable?.Invoke() ?? IslandTabs.None, metrics);
    }

    /// <summary>From Now Playing, the Cocoon or Quick Settings to the app switcher (you clicked the character).</summary>
    public void SwitchToApps(IntPtr previous)
    {
        if (!IsOpen || isClosing || Mode == IslandMode.Apps || geometry == null || metrics == null || window == null || Monitor == null) return;
        RememberPrevious(previous);
        apps.Reload(previousWindow);
        var newMetrics = new IslandMetrics(geometry, ContentSizes.Apps(apps.Apps.Count), Size, metrics.PanelFrame.Size);
        Mode = IslandMode.Apps;
        IsInteracting = false;
        metrics = newMetrics;
        window.SetTabs(IslandTabs.None, newMetrics);
        window.SwitchMode(IslandMode.Apps, Monitor, newMetrics);
        window.NoActivate = false;
        window.TakeFocus();
    }

    private void RememberPrevious(IntPtr previous)
    {
        if (previous != IntPtr.Zero)
        {
            Win32.GetWindowThreadProcessId(previous, out var process);
            if (process != Environment.ProcessId)
            {
                previousWindow = previous;
                return;
            }
        }
        previousWindow = apps.ActiveApp?.Windows.FirstOrDefault() ?? IntPtr.Zero;
    }

    private void Present(IslandMode mode, NotchGeometry notch, IslandMetrics newMetrics)
    {
        if (Monitor == null) return;
        IsOpen = true;
        isClosing = false;
        isPicking = false;
        IsInteracting = false;
        Mode = mode;
        geometry = notch;
        metrics = newMetrics;

        if (window == null)
        {
            window = new IslandWindow(apps);
            window.Switcher.Picked += Pick;
            window.ClickedOutside += point => ClickedBesideIsland?.Invoke(point);
            window.TabSelected += SwitchHover;
            window.KeyPressed = HandleKey;
            window.Deactivated += (_, _) => WindowLostFocus();
            var media = MediaCenter.Shared;
            window.NowPlaying.OpenSource += session => OpenMediaSource?.Invoke(session);
            window.NowPlaying.Command += (command, session) => media.Perform(command, session);
            window.NowPlaying.Seek += (session, position) => media.Seek(session, position);
            window.NowPlaying.PickSession += id =>
            {
                media.Pin(id);
                RefreshNowPlaying();
            };
            window.NowPlaying.Interaction += active => IsInteracting = active;
        }
        window.NoActivate = true;
        window.ClickThrough = false;
        window.Expand(Monitor, newMetrics, mode);
        if (mode != IslandMode.Apps) window.SetTabs(TabsAvailable?.Invoke() ?? IslandTabs.None, newMetrics);
        else window.SetTabs(IslandTabs.None, newMetrics);
    }

    /// <summary>Keeps the island above the character's window (the character hangs below it).</summary>
    public void KeepOnTop()
    {
        if (IsOpen && window != null) window.ShowQuietly();
    }

    /// <summary>Shows the latest media in Now Playing.</summary>
    public void RefreshNowPlaying()
    {
        if (!IsOpen || Mode != IslandMode.NowPlaying || window == null) return;
        var media = MediaCenter.Shared;
        window.NowPlaying.Show(media.CurrentSession, media.Sessions);
    }

    // MARK: - Closing

    /// <summary>Closes the island. <paramref name="returnFocus"/> gives the keyboard back to the window you were using.</summary>
    public void Close(bool returnFocus)
    {
        if (!IsOpen || isClosing || window == null || metrics == null) return;
        isClosing = true;
        IsInteracting = false;
        awayTask?.Cancel();
        awayTask = null;
        if (returnFocus && Mode == IslandMode.Apps) apps.ReturnFocus(previousWindow);
        var closing = window;
        closing.ClickThrough = true;
        closing.Collapse(metrics, () => FinishClosing(closing));
    }

    private void FinishClosing(IslandWindow closing)
    {
        closing.Hide();
        closing.NoActivate = true;
        IsOpen = false;
        isClosing = false;
        isPicking = false;
        IsInteracting = false;
        MediaCenter.Shared.Pin(null);
        Closed?.Invoke();
    }

    /// <summary>You picked an app: switch to it, let the highlight move, then close.</summary>
    private void Pick(RunningApp app)
    {
        if (!IsOpen || isClosing || isPicking) return;
        isPicking = true;
        window?.Switcher.ShowAsActive(app);
        apps.Activate(app);
        Later.Run(0.22, () => Close(returnFocus: false));
    }

    // MARK: - Keys

    private bool HandleKey(Key key)
    {
        if (window == null) return false;
        if (key == Key.Escape)
        {
            Cocoon.PinnedOpen = false;
            Close(returnFocus: true);
            return true;
        }
        if (Mode == IslandMode.Files) return window.Cocoon.HandleKey(key);
        if (Mode != IslandMode.Apps) return false;
        switch (key)
        {
            case Key.Left:
                window.Switcher.MoveSelection(-1);
                return true;
            case Key.Right:
            case Key.Tab:
                window.Switcher.MoveSelection(1);
                return true;
            case Key.Enter:
                return window.Switcher.PickSelection();
            default:
                return false;
        }
    }

    // MARK: - Clicks outside, and wandering off

    /// <summary>A mouse button went down somewhere (the monitor's DIPs). Clicks outside close the island.</summary>
    public void ClickedAt(PointD point)
    {
        if (!IsOpen || isClosing || metrics == null) return;
        if (metrics.IslandScreenRect.Contains(point)) return;
        // A pinned-open Cocoon stays until you unpin it or press Esc.
        if (Mode == IslandMode.Files && Cocoon.PinnedOpen) return;
        // Clicks on SpiderNotch's own menus (a tile's right-click menu) don't count.
        if (Mode != IslandMode.Apps && OwnWindowIsInFront()) return;
        var wasApps = Mode == IslandMode.Apps;
        Close(returnFocus: false);
        if (!wasApps) return;
        // If the click didn't land in another app, give the focus back to the one you were using.
        Later.Run(0.15, () =>
        {
            Win32.GetWindowThreadProcessId(Win32.GetForegroundWindow(), out var process);
            if (process == Environment.ProcessId) apps.ReturnFocus(previousWindow);
        });
    }

    private static bool OwnWindowIsInFront()
    {
        var front = Win32.GetForegroundWindow();
        if (front == IntPtr.Zero) return false;
        Win32.GetWindowThreadProcessId(front, out var process);
        return process == Environment.ProcessId && Win32.ClassName(front).Contains("Popup", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Called on every pointer move: makes the island clickable only where it is, and times the app switcher out.</summary>
    public void PointerMoved(PointD point)
    {
        if (!IsOpen || window == null || metrics == null) return;
        var onIsland = metrics.IslandScreenRect.Contains(point);
        if (!isClosing) window.ClickThrough = !onIsland;
        if (isClosing || Mode != IslandMode.Apps) return;
        var nearby = metrics.IslandScreenRect.Inflate(40, 40).Contains(point);
        if (nearby)
        {
            awayTask?.Cancel();
            awayTask = null;
        }
        else if (awayTask == null)
        {
            awayTask = Later.Run(AwayDelay, () =>
            {
                awayTask = null;
                Close(returnFocus: true);
            });
        }
    }

    /// <summary>The island lost the keyboard: another app came forward because you clicked it.</summary>
    private void WindowLostFocus()
    {
        if (IsOpen && !isClosing && !isPicking && Mode == IslandMode.Apps) Close(returnFocus: false);
    }
}
