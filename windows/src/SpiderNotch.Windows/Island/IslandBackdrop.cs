// IslandBackdrop.cs
// Draws the island's glass body (the Windows side of the Mac's IslandGlass).
// From back to front:
//
//   shadow      a soft shadow around the island
//   tint        the glass colour (dark … bright white)
//   floor       a dark shade that keeps white text readable (see GlassSettings)
//   reflection  a light sheen across the top of the glass
//   notch blend black at the very top, so the island melts into the notch
//   rim         a thin light edge
//
// Windows can't blur what's behind a see-through window like this, so the
// glass is a tint, and the contrast floor assumes a white page behind it: the
// text stays readable over anything.
//
// Every layer shares one outline, and the outline springs (with Core's exact
// spring maths) when the island opens, closes or changes size.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using SpiderNotch.Core;

namespace SpiderNotch.Windows.Island;

/// <summary>One island outline: the left and right edges, how deep it reaches, its corner radius and the curved "shoulders" at the top.</summary>
internal readonly record struct IslandOutline(double Left, double Right, double Bottom, double Radius, double Shoulder)
{
    public static IslandOutline Notch(RectD notch) => new(notch.Left, notch.Right, notch.Bottom, Math.Min(10, notch.Height / 2), 6);

    public static IslandOutline Island(RectD island, double cornerRadius) => new(island.Left, island.Right, island.Bottom, cornerRadius, 10);

    public static IslandOutline Lerp(IslandOutline from, IslandOutline to, double progress) => new(
        from.Left + (to.Left - from.Left) * progress,
        from.Right + (to.Right - from.Right) * progress,
        from.Bottom + (to.Bottom - from.Bottom) * progress,
        from.Radius + (to.Radius - from.Radius) * progress,
        from.Shoulder + (to.Shoulder - from.Shoulder) * progress);

    public bool Contains(Point point) => point.X >= Left && point.X <= Right && point.Y >= 0 && point.Y <= Bottom;

    /// <summary>
    /// The outline (y down, the top edge at 0): a flat top that melts into the top
    /// of the screen, small curved shoulders, and round bottom corners. Every
    /// outline has the same pieces, so springing between them is smooth.
    /// </summary>
    public Geometry Geometry()
    {
        var s = Math.Max(0.5, Shoulder);
        var width = Right - Left;
        var r = Math.Max(0.5, Math.Min(Radius, Math.Min(Bottom - s - 0.5, width / 2 - 0.5)));
        const double k = 0.5523; // makes a cubic curve look like a quarter circle
        var geometry = new StreamGeometry();
        using (var c = geometry.Open())
        {
            c.BeginFigure(new Point(Left - s, 0), true, true);
            c.QuadraticBezierTo(new Point(Left, 0), new Point(Left, s), true, true);
            c.LineTo(new Point(Left, Bottom - r), true, true);
            c.BezierTo(new Point(Left, Bottom - r + k * r), new Point(Left + r - k * r, Bottom), new Point(Left + r, Bottom), true, true);
            c.LineTo(new Point(Right - r, Bottom), true, true);
            c.BezierTo(new Point(Right - r + k * r, Bottom), new Point(Right, Bottom - r + k * r), new Point(Right, Bottom - r), true, true);
            c.LineTo(new Point(Right, s), true, true);
            c.QuadraticBezierTo(new Point(Right, 0), new Point(Right + s, 0), true, true);
        }
        geometry.Freeze();
        return geometry;
    }
}

internal sealed class IslandBackdrop : Canvas
{
    private readonly Canvas shadowHolder = new();
    private readonly Path shadow = new() { Fill = Brushes.Black };
    private readonly Path tint = new();
    private readonly Path floor = new() { Fill = Brushes.Black };
    private readonly Path reflection = new();
    private readonly Path notchBlend = new();
    private readonly Path rim = new() { StrokeThickness = 1 };
    private readonly TranslateTransform shadowOffset = new(0, 5);

    private ResolvedGlass glass;
    private IslandSize size;
    private double notchHeight = 28;

    private IslandOutline current;
    private IslandOutline from;
    private IslandOutline target;
    private Spring? spring;
    private double springDuration;
    private TimeSpan? morphStart;
    private TimeSpan lastTime;
    private bool morphing;
    private Action? morphFinished;

    public IslandBackdrop()
    {
        IsHitTestVisible = false;
        shadow.Effect = new BlurEffect { Radius = 30, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance };
        shadow.RenderTransform = shadowOffset;
        shadowHolder.Children.Add(shadow);
        Children.Add(shadowHolder);
        Children.Add(tint);
        Children.Add(floor);
        Children.Add(reflection);
        Children.Add(notchBlend);
        Children.Add(rim);
        glass = GlassSettings.Current(AppServices.Settings).Resolved(blurAvailable: false);
        size = IslandSize.Current(AppServices.Settings);
        Apply();
    }

    /// <summary>The corner radius from the settings.</summary>
    public double CornerRadius => glass.CornerRadius;

    /// <summary>The outline as it is right now (mid-spring too).</summary>
    public IslandOutline Current => current;

    /// <summary>Re-reads the glass and size settings and redraws (no animation).</summary>
    public void ReloadSettings()
    {
        glass = GlassSettings.Current(AppServices.Settings).Resolved(blurAvailable: false);
        size = IslandSize.Current(AppServices.Settings);
        Apply();
    }

    /// <summary>Uses these values instead of the saved ones (the live preview in Settings).</summary>
    public void Show(ResolvedGlass preview)
    {
        glass = preview;
        Apply();
    }

    public void SetNotchHeight(double height)
    {
        notchHeight = height;
        LayoutGradients();
    }

    private void Apply()
    {
        tint.Fill = IslandStyle.Frozen(Color.FromArgb(ToByte(glass.TintAlpha), ToByte(glass.TintWhite), ToByte(glass.TintWhite), ToByte(glass.TintWhite)));
        floor.Opacity = glass.ContrastFloor;
        floor.Visibility = glass.ContrastFloor <= 0.001 ? Visibility.Collapsed : Visibility.Visible;
        rim.Stroke = IslandStyle.Frozen(Color.FromArgb(ToByte(glass.BorderAlpha), 255, 255, 255));
        rim.Visibility = glass.BorderAlpha <= 0.001 ? Visibility.Collapsed : Visibility.Visible;
        reflection.Visibility = glass.ReflectionAlpha <= 0.001 ? Visibility.Collapsed : Visibility.Visible;
        shadowHolder.Opacity = glass.ShadowOpacity;
        shadowHolder.Visibility = glass.ShadowOpacity <= 0.001 ? Visibility.Collapsed : Visibility.Visible;
        LayoutGradients();
    }

    private static byte ToByte(double value) => (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var result = base.ArrangeOverride(arrangeSize);
        LayoutGradients();
        return result;
    }

    private void LayoutGradients()
    {
        var height = Math.Max(ActualHeight > 0 ? ActualHeight : Height, 1);
        if (double.IsNaN(height)) height = 1;
        var reflectionAlpha = glass.ReflectionAlpha;
        var sheen = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(0, height) };
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(ToByte(reflectionAlpha), 255, 255, 255), 0));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(ToByte(reflectionAlpha * 0.25), 255, 255, 255), 0.35));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.7));
        sheen.Freeze();
        reflection.Fill = sheen;

        // Solid black down to the notch's bottom edge, then fading over 14 DIPs.
        var solidEnd = Math.Min(1, notchHeight / height);
        var fadeEnd = Math.Min(1, (notchHeight + 14) / height);
        var blend = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(0, height) };
        blend.GradientStops.Add(new GradientStop(Colors.Black, 0));
        blend.GradientStops.Add(new GradientStop(Colors.Black, solidEnd));
        blend.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), fadeEnd));
        blend.Freeze();
        notchBlend.Fill = blend;
    }

    /// <summary>Sets the outline straight away, with no animation.</summary>
    public void SetShape(IslandOutline outline)
    {
        StopMorph();
        current = outline;
        target = outline;
        Draw(outline);
    }

    /// <summary>Springs the outline to a new shape. "Bouncy" overshoots a little, like on iPhone.</summary>
    public void Morph(IslandOutline outline, bool bouncy, Action? finished = null)
    {
        var settings = size.Spring(bouncy);
        target = outline;
        if (settings is not { } values)
        {
            // "Instant".
            StopMorph();
            current = outline;
            Draw(outline);
            finished?.Invoke();
            return;
        }
        from = current;
        spring = Core.Spring.WithRatio(values.Stiffness, values.DampingRatio);
        springDuration = Math.Min(spring.Value.SettlingDuration, 3);
        morphStart = null;
        morphFinished = finished; // a morph that gets replaced never "finishes"
        if (!morphing)
        {
            morphing = true;
            CompositionTarget.Rendering += OnRendering;
        }
    }

    /// <summary>How long a morph takes with the current settings (to time the content fades).</summary>
    public double MorphDuration => size.Spring(false) is { } values ? Core.Spring.WithRatio(values.Stiffness, values.DampingRatio).SettlingDuration : 0;

    private void OnRendering(object? sender, EventArgs e)
    {
        var now = e is RenderingEventArgs args ? args.RenderingTime : TimeSpan.FromTicks(DateTime.Now.Ticks);
        if (morphStart == null)
        {
            morphStart = now;
            lastTime = now;
        }
        if (now == lastTime && now != morphStart) return;
        lastTime = now;
        var elapsed = (now - morphStart.Value).TotalSeconds;
        if (spring is not { } motion || elapsed >= springDuration)
        {
            current = target;
            Draw(current);
            var done = morphFinished;
            StopMorph();
            done?.Invoke();
            return;
        }
        var progress = 1 - motion.Displacement(elapsed);
        current = IslandOutline.Lerp(from, target, progress);
        Draw(current);
    }

    private void StopMorph()
    {
        if (morphing) CompositionTarget.Rendering -= OnRendering;
        morphing = false;
        morphFinished = null;
        spring = null;
    }

    private void Draw(IslandOutline outline)
    {
        var geometry = outline.Geometry();
        tint.Data = geometry;
        floor.Data = geometry;
        reflection.Data = geometry;
        notchBlend.Data = geometry;
        rim.Data = geometry;
        shadow.Data = geometry;
        // The shadow only shows outside the glass, so the glass looks the same everywhere.
        var width = double.IsNaN(Width) ? ActualWidth : Width;
        var height = double.IsNaN(Height) ? ActualHeight : Height;
        var outside = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(-50, -50, width + 100, height + 100)), geometry);
        outside.Freeze();
        shadowHolder.Clip = outside;
    }
}
