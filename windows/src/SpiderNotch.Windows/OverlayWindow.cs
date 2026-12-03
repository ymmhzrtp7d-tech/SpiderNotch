// OverlayWindow.cs
// The see-through, always-on-top windows SpiderNotch draws in (the character,
// the island, the handle): no frame, no taskbar button, not in Alt+Tab, and
// they don't take the keyboard focus unless asked to. They're placed in real
// pixels on one monitor, so they're sharp at every display scaling.

using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using SpiderNotch.Core;
using SpiderNotch.Windows.Native;

namespace SpiderNotch.Windows;

internal class OverlayWindow : Window
{
    private bool clickThrough;
    private bool noActivate = true;
    private MonitorInfo? monitor;
    private RectD frame;

    public OverlayWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Manual;
        UseLayoutRounding = true;
        Left = -32000;
        Top = -32000;
        Width = 1;
        Height = 1;
        SourceInitialized += (_, _) => ApplyStyles();
        DpiChanged += (_, _) =>
        {
            // WPF resizes the window for the new scaling: put it back exactly where it belongs.
            if (monitor != null) Dispatcher.BeginInvoke(() => PlaceNow());
        };
    }

    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    /// <summary>The monitor and frame (in that monitor's DIPs) the window was last placed at.</summary>
    public MonitorInfo? Monitor => monitor;
    public RectD Frame => frame;

    /// <summary>Clicks pass straight through to the apps below.</summary>
    public bool ClickThrough
    {
        get => clickThrough;
        set
        {
            if (clickThrough == value) return;
            clickThrough = value;
            ApplyStyles();
        }
    }

    /// <summary>Clicking the window doesn't take the focus from the app you're using.</summary>
    public bool NoActivate
    {
        get => noActivate;
        set
        {
            if (noActivate == value) return;
            noActivate = value;
            ApplyStyles();
        }
    }

    private void ApplyStyles()
    {
        var hwnd = Handle;
        if (hwnd == IntPtr.Zero) return;
        long on = Win32.WS_EX_TOOLWINDOW;
        long off = Win32.WS_EX_APPWINDOW;
        if (clickThrough) on |= Win32.WS_EX_TRANSPARENT; else off |= Win32.WS_EX_TRANSPARENT;
        if (noActivate) on |= Win32.WS_EX_NOACTIVATE; else off |= Win32.WS_EX_NOACTIVATE;
        Win32.ChangeExStyle(hwnd, on, off);
    }

    /// <summary>Puts the window at <paramref name="dips"/> on <paramref name="target"/> (in that monitor's DIPs).</summary>
    public void Place(MonitorInfo target, RectD dips)
    {
        monitor = target;
        frame = dips;
        // WPF's own idea of the size (in its DIPs), so layout matches before the first frame.
        Width = Math.Max(dips.Width, 1);
        Height = Math.Max(dips.Height, 1);
        PlaceNow();
    }

    private void PlaceNow()
    {
        if (monitor == null) return;
        if (Handle == IntPtr.Zero)
        {
            // Not created yet: make the window (still invisible) so it has a handle.
            new WindowInteropHelper(this).EnsureHandle();
            ApplyStyles();
        }
        var pixels = monitor.ToPixels(frame);
        Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, pixels.Left, pixels.Top,
                           Math.Max(pixels.Width, 1), Math.Max(pixels.Height, 1),
                           Win32.SWP_NOACTIVATE | Win32.SWP_NOOWNERZORDER);
    }

    /// <summary>Shows the window without taking the focus, on top of everything.</summary>
    public void ShowQuietly()
    {
        if (!IsVisible) Show();
        if (monitor != null) PlaceNow();
        Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0,
                           Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);
    }

    /// <summary>Takes the keyboard focus (for the app switcher's arrow keys).</summary>
    public void TakeFocus()
    {
        if (!IsVisible) Show();
        Win32.SetForegroundWindow(Handle);
        Activate();
        Focus();
    }
}
