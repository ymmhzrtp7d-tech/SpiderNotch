// IslandWindow.cs
// The island that grows out of the notch (the Windows side of the Mac's
// IslandView + IslandPanel). It shows the app switcher, Now Playing, the
// Cocoon or Quick Settings. The glass outline springs from notch-size to full
// size (and back), and from one size to another when it switches content.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SpiderNotch.Core;
using SpiderNotch.Windows.Native;

namespace SpiderNotch.Windows.Island;

internal sealed class IslandWindow : OverlayWindow
{
    public AppSwitcherView Switcher { get; }
    public NowPlayingView NowPlaying { get; } = new();
    public CocoonView Cocoon { get; } = new();
    public QuickSettingsView Controls { get; } = new();

    private readonly Canvas root = new();
    private readonly IslandBackdrop backdrop = new();
    private readonly Dictionary<IslandMode, Border> holders = new();
    private readonly IslandButton mediaTab = IslandStyle.RoundButton(IslandStyle.GlyphMusic, 26, 12, "Now Playing", filled: false);
    private readonly IslandButton cocoonTab = IslandStyle.RoundButton(IslandStyle.GlyphFolder, 26, 12, "Cocoon: your files", filled: false);
    private readonly IslandButton controlsTab = IslandStyle.RoundButton(IslandStyle.GlyphSliders, 26, 12, "Quick Settings", filled: false);
    private IslandTabs tabs = IslandTabs.None;
    private IslandMetrics? metrics;
    private int fadeToken;

    public IslandMode Mode { get; private set; } = IslandMode.Apps;

    /// <summary>You clicked one of the tabs beside the notch.</summary>
    public event Action<IslandMode>? TabSelected;
    /// <summary>A click beside the island (in its shadow), in the monitor's DIPs.</summary>
    public event Action<PointD>? ClickedOutside;
    /// <summary>A key was pressed while the island has the keyboard; true when it was used.</summary>
    public Func<Key, bool>? KeyPressed { get; set; }

    public IslandWindow(RunningApps apps)
    {
        Title = "SpiderNotch Island";
        AllowDrop = true;
        Switcher = new AppSwitcherView(apps);
        Content = root;
        root.Children.Add(backdrop);
        Cocoon.Owner = () => this;
        foreach (var (mode, view) in new (IslandMode, FrameworkElement)[]
                 {
                     (IslandMode.Apps, Switcher), (IslandMode.NowPlaying, NowPlaying), (IslandMode.Files, Cocoon), (IslandMode.Controls, Controls),
                 })
        {
            var holder = new Border { Child = view, Opacity = 0, Visibility = Visibility.Collapsed };
            holders[mode] = holder;
            root.Children.Add(holder);
        }
        foreach (var (tab, mode) in new[] { (mediaTab, IslandMode.NowPlaying), (cocoonTab, IslandMode.Files), (controlsTab, IslandMode.Controls) })
        {
            tab.Visibility = Visibility.Collapsed;
            tab.Opacity = 0;
            var target = mode;
            tab.Pressed += () => TabSelected?.Invoke(target);
            root.Children.Add(tab);
        }
        root.MouseLeftButtonDown += (_, e) =>
        {
            if (metrics == null) return;
            var point = e.GetPosition(root);
            if (!metrics.IslandRect.Contains(new PointD(point.X, point.Y)))
            {
                ClickedOutside?.Invoke(new PointD(metrics.PanelFrame.X + point.X, metrics.PanelFrame.Y + point.Y));
            }
        };
        PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (Keyboard.FocusedElement is TextBox && key != Key.Escape) return; // typing in the search box
            if (KeyPressed?.Invoke(key) == true) e.Handled = true;
        };
    }

    private FrameworkElement View(IslandMode mode) => (FrameworkElement)holders[mode].Child;

    /// <summary>The island's outline when fully open.</summary>
    private IslandOutline OpenOutline(IslandMetrics m) =>
        IslandOutline.Island(m.IslandRect, backdrop.CornerRadius * Math.Clamp(m.Scale, 0.85, 1.25));

    private void Arrange(MonitorInfo monitor, IslandMetrics m)
    {
        metrics = m;
        Place(monitor, m.PanelFrame);
        root.Width = m.PanelFrame.Width;
        root.Height = m.PanelFrame.Height;
        backdrop.Width = m.PanelFrame.Width;
        backdrop.Height = m.PanelFrame.Height;
        backdrop.SetNotchHeight(m.NotchRect.Height);
    }

    /// <summary>Puts content where the metrics say, scaled to the island size setting.</summary>
    private void PlaceContent(IslandMode mode, IslandMetrics m)
    {
        var holder = holders[mode];
        var view = View(mode);
        view.Width = m.ContentSize.Width;
        view.Height = m.ContentSize.Height;
        holder.Width = m.ContentSize.Width;
        holder.Height = m.ContentSize.Height;
        holder.RenderTransform = Math.Abs(m.Scale - 1) > 0.001 ? new ScaleTransform(m.Scale, m.Scale) : Transform.Identity;
        Canvas.SetLeft(holder, m.ContentRect.X);
        Canvas.SetTop(holder, m.ContentRect.Y);
    }

    /// <summary>Shows the tabs beside the notch: Now Playing on the left (while something plays), the Cocoon and Quick Settings on the right.</summary>
    public void SetTabs(IslandTabs available, IslandMetrics m)
    {
        const double side = 26;
        var y = m.NotchRect.MidY - side / 2;
        Canvas.SetLeft(mediaTab, m.NotchRect.Left - side - 12);
        Canvas.SetTop(mediaTab, y);
        var firstRight = m.NotchRect.Right + 12;
        Canvas.SetLeft(cocoonTab, firstRight);
        Canvas.SetTop(cocoonTab, y);
        Canvas.SetLeft(controlsTab, available.Cocoon ? firstRight + side + 6 : firstRight);
        Canvas.SetTop(controlsTab, y);
        tabs = available;
        mediaTab.Visibility = available.Media ? Visibility.Visible : Visibility.Collapsed;
        cocoonTab.Visibility = available.Cocoon ? Visibility.Visible : Visibility.Collapsed;
        controlsTab.Visibility = available.Controls ? Visibility.Visible : Visibility.Collapsed;
        UpdateTabHighlight();
    }

    /// <summary>The tab for what's showing is bright; the others are dimmed. Only shown when there's somewhere else to go.</summary>
    private void UpdateTabHighlight()
    {
        var count = new[] { tabs.Media, tabs.Cocoon, tabs.Controls }.Count(t => t);
        var showingOnlyTab = (tabs.Media && Mode == IslandMode.NowPlaying) || (tabs.Cocoon && Mode == IslandMode.Files) || (tabs.Controls && Mode == IslandMode.Controls);
        var show = Mode != IslandMode.Apps && (count >= 2 || (count == 1 && !showingOnlyTab));
        IslandStyle.Fade(mediaTab, show && tabs.Media ? (Mode == IslandMode.NowPlaying ? 1 : 0.4) : 0, 0.2);
        IslandStyle.Fade(cocoonTab, show && tabs.Cocoon ? (Mode == IslandMode.Files ? 1 : 0.4) : 0, 0.2);
        IslandStyle.Fade(controlsTab, show && tabs.Controls ? (Mode == IslandMode.Controls ? 1 : 0.4) : 0, 0.2);
        mediaTab.IsHitTestVisible = show;
        cocoonTab.IsHitTestVisible = show;
        controlsTab.IsHitTestVisible = show;
    }

    // MARK: - Showing content

    private void WillShow(IslandMode mode)
    {
        switch (mode)
        {
            case IslandMode.Apps:
                Switcher.ReloadApps();
                break;
            case IslandMode.NowPlaying:
                NowPlaying.StartTicking();
                break;
            case IslandMode.Files:
                Cocoon.WillAppear();
                break;
            case IslandMode.Controls:
                Controls.WillAppear();
                break;
        }
    }

    private void DidHide(IslandMode mode)
    {
        switch (mode)
        {
            case IslandMode.NowPlaying:
                NowPlaying.StopTicking();
                break;
            case IslandMode.Files:
                Cocoon.DidHide();
                break;
            case IslandMode.Controls:
                Controls.DidHide();
                break;
        }
    }

    /// <summary>Grows the island out of the notch, then fades its content in.</summary>
    public void Expand(MonitorInfo monitor, IslandMetrics m, IslandMode mode)
    {
        Mode = mode;
        backdrop.ReloadSettings();
        Arrange(monitor, m);
        backdrop.SetShape(IslandOutline.Notch(m.NotchRect));
        ShowQuietly();
        backdrop.Morph(OpenOutline(m), bouncy: true);
        foreach (var (other, holder) in holders)
        {
            if (other == mode) continue;
            IslandStyle.SetOpacityNow(holder, 0);
            holder.Visibility = Visibility.Collapsed;
        }
        var shown = holders[mode];
        PlaceContent(mode, m);
        IslandStyle.SetOpacityNow(shown, 0);
        shown.Visibility = Visibility.Visible;
        WillShow(mode);
        var token = ++fadeToken;
        // Wait until the island has mostly opened.
        Later.Run(0.14, () =>
        {
            if (token == fadeToken) IslandStyle.Fade(shown, 1, 0.22);
        });
    }

    /// <summary>Switches content while open: the island springs to its new size and the content cross-fades.</summary>
    public void SwitchMode(IslandMode newMode, MonitorInfo monitor, IslandMetrics m)
    {
        if (newMode == Mode) return;
        var old = holders[Mode];
        var next = holders[newMode];
        var oldMode = Mode;
        Mode = newMode;
        Arrange(monitor, m);
        backdrop.Morph(OpenOutline(m), bouncy: true);
        DidHide(oldMode);
        WillShow(newMode);
        UpdateTabHighlight();
        IslandStyle.Fade(old, 0, 0.1, () =>
        {
            if (old.Opacity < 0.01 && !ReferenceEquals(old, holders[Mode])) old.Visibility = Visibility.Collapsed;
        });
        PlaceContent(newMode, m);
        IslandStyle.SetOpacityNow(next, 0);
        next.Visibility = Visibility.Visible;
        var token = ++fadeToken;
        Later.Run(0.12, () =>
        {
            if (token == fadeToken) IslandStyle.Fade(next, 1, 0.22);
        });
    }

    /// <summary>Glass or size settings changed while open: redraw and resize.</summary>
    public void Relayout(MonitorInfo monitor, IslandMetrics m)
    {
        backdrop.ReloadSettings();
        Arrange(monitor, m);
        backdrop.Morph(OpenOutline(m), bouncy: false);
        PlaceContent(Mode, m);
        SetTabs(tabs, m);
    }

    /// <summary>Fades the content out and shrinks the island back into the notch.</summary>
    public void Collapse(IslandMetrics m, Action completion)
    {
        DidHide(Mode);
        fadeToken++;
        IslandStyle.Fade(holders[Mode], 0, 0.12);
        foreach (var tab in new[] { mediaTab, cocoonTab, controlsTab }) IslandStyle.Fade(tab, 0, 0.12);
        backdrop.Morph(IslandOutline.Notch(m.NotchRect), bouncy: false);
        // Wait for the shrink to finish (it follows the island animation speed).
        var wait = Math.Clamp(backdrop.MorphDuration, 0.15, 0.9);
        Later.Run(wait, completion);
    }
}
