// IslandSlider.cs
// A slim white slider in the island's style (progress, volume, Quick
// Settings). Drag it or click anywhere on it; it grows a little while you use it.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SpiderNotch.Windows.Island;

internal sealed class IslandSlider : Canvas
{
    private readonly Rectangle track = new() { Fill = IslandStyle.Frozen(Color.FromArgb(64, 255, 255, 255)) };
    private readonly Rectangle fill = new() { Fill = Brushes.White };
    private readonly Ellipse thumb = new() { Fill = Brushes.White, Width = 12, Height = 12, Visibility = Visibility.Hidden };
    private double value;
    private bool dragging;

    /// <summary>The value moved while you drag (0…1).</summary>
    public event Action<double>? ValueChanging;
    /// <summary>You let go: the final value (0…1).</summary>
    public event Action<double>? ValueCommitted;
    /// <summary>You started (true) or stopped (false) dragging.</summary>
    public event Action<bool>? Interaction;

    public IslandSlider()
    {
        Height = 14;
        Background = Brushes.Transparent; // so the whole height can be clicked
        Cursor = Cursors.Hand;
        Children.Add(track);
        Children.Add(fill);
        Children.Add(thumb);
        SizeChanged += (_, _) => Layout();
        MouseEnter += (_, _) => Layout();
        MouseLeave += (_, _) => Layout();
        MouseLeftButtonDown += (_, e) =>
        {
            if (!IsEnabled) return;
            dragging = true;
            CaptureMouse();
            Interaction?.Invoke(true);
            Move(e.GetPosition(this).X);
            e.Handled = true;
        };
        MouseMove += (_, e) =>
        {
            if (dragging) Move(e.GetPosition(this).X);
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (!dragging) return;
            dragging = false;
            ReleaseMouseCapture();
            Move(e.GetPosition(this).X);
            ValueCommitted?.Invoke(value);
            Interaction?.Invoke(false);
            Layout();
            e.Handled = true;
        };
        LostMouseCapture += (_, _) =>
        {
            if (!dragging) return;
            dragging = false;
            ValueCommitted?.Invoke(value);
            Interaction?.Invoke(false);
            Layout();
        };
        IsEnabledChanged += (_, _) => Opacity = IsEnabled ? 1 : 0.4;
    }

    public bool IsDragging => dragging;

    /// <summary>0…1. Setting it while you drag is ignored (your finger wins).</summary>
    public double Value
    {
        get => value;
        set
        {
            if (dragging) return;
            this.value = Math.Clamp(double.IsFinite(value) ? value : 0, 0, 1);
            Layout();
        }
    }

    private void Move(double x)
    {
        var width = Math.Max(ActualWidth, 1);
        value = Math.Clamp(x / width, 0, 1);
        Layout();
        ValueChanging?.Invoke(value);
    }

    private void Layout()
    {
        var width = ActualWidth;
        var height = ActualHeight > 0 ? ActualHeight : Height;
        var active = dragging || IsMouseOver;
        var bar = active ? 6 : 4;
        var top = (height - bar) / 2;
        track.Width = Math.Max(width, 0);
        track.Height = bar;
        track.RadiusX = track.RadiusY = bar / 2;
        SetTop(track, top);
        fill.Width = Math.Max(width * value, 0);
        fill.Height = bar;
        fill.RadiusX = fill.RadiusY = bar / 2;
        SetTop(fill, top);
        thumb.Visibility = active && IsEnabled ? Visibility.Visible : Visibility.Hidden;
        SetLeft(thumb, Math.Clamp(width * value - 6, -2, Math.Max(width - 10, 0)));
        SetTop(thumb, (height - 12) / 2);
    }
}
