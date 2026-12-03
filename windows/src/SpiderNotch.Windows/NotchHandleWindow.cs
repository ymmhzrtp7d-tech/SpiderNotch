// NotchHandleWindow.cs
// Windows screens have no camera notch, so a slim dark handle marks the spot
// at the top edge where the character lives (the Mac's NotchHandle). Clicks
// pass straight through it. Settings → General → "Show the handle" hides it.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SpiderNotch.Core;
using SpiderNotch.Windows.Native;

namespace SpiderNotch.Windows;

internal sealed class NotchHandleWindow : OverlayWindow
{
    public NotchHandleWindow()
    {
        Title = "SpiderNotch Handle";
        ClickThrough = true;
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(209, 0, 0, 0)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(89, 255, 255, 255)),
            BorderThickness = new Thickness(0.5),
            CornerRadius = new CornerRadius(NotchGeometry.HandleSize.Height / 2),
        };
    }

    public void Update(NotchGeometry? geometry, MonitorInfo? monitor, bool visible)
    {
        if (!visible || geometry == null || monitor == null)
        {
            Hide();
            return;
        }
        Place(monitor, geometry.HandleRect);
        ShowQuietly();
    }
}
