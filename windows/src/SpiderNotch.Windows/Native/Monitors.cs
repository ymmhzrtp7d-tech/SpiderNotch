// Monitors.cs
// The monitors, their positions in real pixels and their display scaling, and
// the conversion between a monitor's own DIPs (what SpiderNotch.Core works in)
// and the pixels Windows places windows with.

using SpiderNotch.Core;

namespace SpiderNotch.Windows.Native;

internal sealed record MonitorInfo(IntPtr Handle, string DeviceName, Win32.RECT Bounds, Win32.RECT WorkArea, double Scale, bool IsPrimary)
{
    /// <summary>The monitor in its own DIPs: always starts at (0, 0).</summary>
    public RectD Frame => new(0, 0, Bounds.Width / Scale, Bounds.Height / Scale);

    /// <summary>A rectangle in this monitor's DIPs → screen pixels.</summary>
    public Win32.RECT ToPixels(RectD dips) => new()
    {
        Left = Bounds.Left + (int)Math.Round(dips.Left * Scale),
        Top = Bounds.Top + (int)Math.Round(dips.Top * Scale),
        Right = Bounds.Left + (int)Math.Round(dips.Right * Scale),
        Bottom = Bounds.Top + (int)Math.Round(dips.Bottom * Scale),
    };

    /// <summary>A point in screen pixels → this monitor's DIPs.</summary>
    public PointD ToDips(Win32.POINT pixels) => new((pixels.X - Bounds.Left) / Scale, (pixels.Y - Bounds.Top) / Scale);

    public bool ContainsPixel(Win32.POINT point) =>
        point.X >= Bounds.Left && point.X < Bounds.Right && point.Y >= Bounds.Top && point.Y < Bounds.Bottom;

    /// <summary>A friendly name for Settings: "Display 2 (2560 × 1440, 150 %)".</summary>
    public string Title
    {
        get
        {
            var number = DeviceName.Replace(@"\\.\DISPLAY", "", StringComparison.OrdinalIgnoreCase);
            var name = int.TryParse(number, out _) ? $"Display {number}" : DeviceName;
            return $"{name} ({Bounds.Width} × {Bounds.Height}, {Math.Round(Scale * 100)} %){(IsPrimary ? " · main" : "")}";
        }
    }
}

internal static class Monitors
{
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    public static IReadOnlyList<MonitorInfo> All()
    {
        var list = new List<MonitorInfo>();
        Win32.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr hdc, ref Win32.RECT rect, IntPtr data) =>
        {
            if (Describe(monitor) is { } info) list.Add(info);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static MonitorInfo? Describe(IntPtr monitor)
    {
        var info = new Win32.MONITORINFOEX { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.MONITORINFOEX>() };
        if (!Win32.GetMonitorInfo(monitor, ref info)) return null;
        double scale = 1;
        try
        {
            if (Win32.GetDpiForMonitor(monitor, 0, out var dpiX, out _) == 0 && dpiX > 0) scale = dpiX / 96.0;
        }
        catch
        {
            // Very old Windows: assume 100 %.
        }
        return new MonitorInfo(monitor, info.szDevice ?? "", info.rcMonitor, info.rcWork, scale, (info.dwFlags & 1) != 0);
    }

    /// <summary>The monitor chosen in Settings ("primary", or a device name), falling back to the main one.</summary>
    public static MonitorInfo? Chosen(string setting)
    {
        var all = All();
        if (all.Count == 0) return null;
        if (!string.IsNullOrEmpty(setting) && setting != "primary")
        {
            var match = all.FirstOrDefault(m => string.Equals(m.DeviceName, setting, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;
        }
        return all.FirstOrDefault(m => m.IsPrimary) ?? all[0];
    }

    public static MonitorInfo? ForWindow(IntPtr hwnd) => Describe(Win32.MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST));

    /// <summary>
    /// True when the app in front fills this whole monitor (a game, a film, a
    /// presentation). SpiderNotch then stays out of the way.
    /// </summary>
    public static bool FullScreenAppIsShowing(MonitorInfo monitor)
    {
        var front = Win32.GetForegroundWindow();
        if (front == IntPtr.Zero || front == Win32.GetShellWindow() || front == Win32.GetDesktopWindow()) return false;
        var className = Win32.ClassName(front);
        if (className is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;
        Win32.GetWindowThreadProcessId(front, out var processId);
        if (processId == Environment.ProcessId) return false;
        // A maximized window isn't full screen (even when the taskbar hides itself).
        if (Win32.IsZoomed(front)) return false;
        if (!Win32.GetWindowRect(front, out var rect)) return false;
        var bounds = monitor.Bounds;
        return rect.Left <= bounds.Left && rect.Top <= bounds.Top && rect.Right >= bounds.Right && rect.Bottom >= bounds.Bottom;
    }
}
