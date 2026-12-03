// MouseWatcher.cs
// Follows the pointer and the mouse buttons (the Mac's MouseWatcher). Windows
// has no "mouse moved anywhere" event for normal apps, so this asks for the
// pointer's position: about 60 times a second near the notch or while
// something is open, and only a few times a second when the pointer is far
// away, so it costs next to nothing.

using System.Windows.Threading;
using SpiderNotch.Core;
using SpiderNotch.Windows.Native;

namespace SpiderNotch.Windows;

internal sealed class MouseWatcher
{
    /// <summary>The pointer moved: its position in the watched monitor's DIPs, and how far it moved sideways.</summary>
    public event Action<PointD, double>? Moved;
    /// <summary>A mouse button went down somewhere (screen position in the watched monitor's DIPs).</summary>
    public event Action<PointD>? ButtonPressed;

    /// <summary>Far away from the watched monitor.</summary>
    public static readonly PointD Nowhere = new(-100000, -100000);

    private readonly DispatcherTimer timer;
    private Win32.POINT last = new() { X = int.MinValue, Y = int.MinValue };
    private bool wasPressed;

    /// <summary>The monitor whose DIPs positions are reported in.</summary>
    public MonitorInfo? Monitor { get; set; }

    /// <summary>Asked each time: should it watch closely right now (something is out or nearby)?</summary>
    public Func<PointD, bool>? IsBusy { get; set; }

    public bool IsRunning => timer.IsEnabled;

    /// <summary>True while the left button is held down (dragging something).</summary>
    public bool LeftButtonDown { get; private set; }

    public MouseWatcher()
    {
        timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) => Poll();
    }

    public void Start() => timer.Start();

    public void Stop()
    {
        timer.Stop();
        last = new Win32.POINT { X = int.MinValue, Y = int.MinValue };
    }

    /// <summary>Where the pointer is now, in the watched monitor's DIPs.</summary>
    public PointD Current
    {
        get
        {
            if (Monitor == null || !Win32.GetCursorPos(out var point)) return Nowhere;
            return Monitor.ContainsPixel(point) ? Monitor.ToDips(point) : Nowhere;
        }
    }

    private void Poll()
    {
        if (!Win32.GetCursorPos(out var point)) return;
        var monitor = Monitor;
        var location = monitor != null && monitor.ContainsPixel(point) ? monitor.ToDips(point) : Nowhere;

        // Mouse buttons (for clicks outside the island, and dragging files to the notch).
        var left = (Win32.GetAsyncKeyState(Win32.VK_LBUTTON) & 0x8000) != 0;
        var right = (Win32.GetAsyncKeyState(0x02) & 0x8000) != 0;
        var middle = (Win32.GetAsyncKeyState(0x04) & 0x8000) != 0;
        var pressed = left || right || middle;
        LeftButtonDown = left;
        if (pressed && !wasPressed) ButtonPressed?.Invoke(location);
        wasPressed = pressed;

        if (point.X != last.X || point.Y != last.Y)
        {
            var deltaX = last.X == int.MinValue || monitor == null ? 0 : (point.X - last.X) / monitor.Scale;
            last = point;
            Moved?.Invoke(location, deltaX);
        }

        // Watch closely only when it matters.
        var busy = IsBusy?.Invoke(location) ?? true;
        var wanted = TimeSpan.FromMilliseconds(busy ? 16 : 70);
        if (timer.Interval != wanted) timer.Interval = wanted;
    }
}
