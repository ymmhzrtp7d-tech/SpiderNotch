// Later.cs
// "Do this in a moment, unless it's cancelled first": the Windows version of
// the Mac's `Task.sleep` timers, on the UI thread.

using System.Windows.Threading;

namespace SpiderNotch.Windows;

internal sealed class Later
{
    private DispatcherTimer? timer;

    private Later()
    {
    }

    public bool IsPending => timer != null;

    /// <summary>Runs <paramref name="action"/> once after <paramref name="seconds"/>, on the UI thread.</summary>
    public static Later Run(double seconds, Action action)
    {
        var later = new Later();
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(Math.Max(seconds, 0)) };
        later.timer = timer;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (later.timer != timer) return;
            later.timer = null;
            action();
        };
        timer.Start();
        return later;
    }

    public void Cancel()
    {
        timer?.Stop();
        timer = null;
    }
}
