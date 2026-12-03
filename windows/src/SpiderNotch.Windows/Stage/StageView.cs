// StageView.cs
// The little stage where the character performs (the Windows side of the
// Mac's SpiderStageView): under the pretend notch, and in Settings' preview. StageAnimator (in Core) works
// out every move; this window just puts the pictures where it says, once per
// screen refresh, and only while something is moving.
//
// The pieces, from the outside in (the same as the Mac's layers):
//
//   root ─┬─ clip        hides everything above the bottom edge of the notch
//         │   └─ body    fades in and out
//         │       ├─ thread   the silk thread (only for "Drop on a Thread")
//         │       └─ sticker  the picture (breathes, blinks, wiggles)
//         └─ notch       the small black pretend notch the character lives in
//

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using SpiderNotch.Core;

namespace SpiderNotch.Windows.Stage;

internal sealed class StageView : Canvas
{
    private readonly StageAnimator animator = new();
    private readonly Canvas clip = new();
    private readonly Canvas body = new();
    private readonly Line thread = new();
    private readonly Image sticker = new();
    private readonly Path notch = new();
    private readonly MatrixTransform stickerTransform = new();
    private readonly MatrixTransform threadTransform = new();

    private StageLayout? layout;
    private Sticker? art;
    private double displayScale = 1;
    private BitmapSource? openFace;
    private BitmapSource? blinkFace;
    private BitmapSource? happyFace;
    private bool rendering;
    private TimeSpan? lastFrame;
    private Matrix stickerMatrix = Matrix.Identity;
    private bool characterHidden;
    private int facesHeight;

    /// <summary>You clicked the character.</summary>
    public event Action? StickerClicked;
    /// <summary>The pointer left the stage.</summary>
    public event Action? PointerLeft;

    public StageView()
    {
        Background = Brushes.Transparent;
        Children.Add(clip);
        Children.Add(notch);
        clip.Children.Add(body);
        body.Children.Add(thread);  // the thread goes behind…
        body.Children.Add(sticker); // …the sticker

        // The thread: a thin silk line with a soft shadow, so it shows on light and dark backgrounds.
        thread.Stroke = new SolidColorBrush(Color.FromArgb(242, 255, 255, 255));
        thread.StrokeThickness = 1.4;
        thread.StrokeStartLineCap = PenLineCap.Round;
        thread.StrokeEndLineCap = PenLineCap.Round;
        thread.Effect = new DropShadowEffect { Color = Colors.Black, Opacity = 0.5, BlurRadius = 2.4, ShadowDepth = 0 };
        thread.RenderTransform = threadTransform;

        // The sticker, with a soft drop shadow. Caching it as a bitmap draws the
        // shadow once and reuses it, instead of recalculating it every frame.
        sticker.Stretch = Stretch.Fill;
        sticker.Effect = new DropShadowEffect { Color = Colors.Black, Opacity = 0.3, BlurRadius = 6, ShadowDepth = 2, Direction = 270 };
        sticker.RenderTransform = stickerTransform;
        RenderOptions.SetBitmapScalingMode(sticker, BitmapScalingMode.HighQuality);

        notch.Fill = Brushes.Black;
        notch.Opacity = 0;

        MouseLeftButtonDown += OnMouseDown;
        MouseLeave += (_, _) => PointerLeft?.Invoke();
    }

    public StagePhase Phase => animator.Phase;
    /// <summary>True while the character is out below the notch (or on its way out).</summary>
    public bool IsOut => animator.IsOut;
    public StageLayout? Layout => layout;

    /// <summary>Hides the character completely (Settings → Show sticker off). The island still opens on hover.</summary>
    public bool CharacterHidden
    {
        get => characterHidden;
        set
        {
            characterHidden = value;
            clip.Visibility = value ? Visibility.Hidden : Visibility.Visible;
            notch.Visibility = value || layout?.DrawsFakeNotch != true ? Visibility.Hidden : Visibility.Visible;
        }
    }

    /// <summary>Lays everything out for a new size or character (at this display scaling). It starts tucked away.</summary>
    public void Configure(StageLayout newLayout, Sticker newArt, double scale)
    {
        var artChanged = !ReferenceEquals(art, newArt);
        layout = newLayout;
        art = newArt;
        animator.Configure(newLayout, newArt.Blink != null, newArt.Happy != null);

        var frame = newLayout.PanelFrame;
        Width = frame.Width;
        Height = frame.Height;
        clip.Width = frame.Width;
        clip.Height = frame.Height;
        clip.Clip = new RectangleGeometry(new Rect(0, newLayout.NotchHeight, frame.Width, Math.Max(frame.Height - newLayout.NotchHeight, 0)));

        var size = newLayout.StickerSize;
        sticker.Width = size.Width;
        sticker.Height = size.Height;
        var attach = new Point(newLayout.Anchor.X * size.Width, newLayout.Anchor.Y * size.Height);
        // The thread starts just inside the sticker and runs far up past the top of
        // the screen. Only the part below the notch ever shows, so it seems to grow
        // out of the notch as the character drops.
        thread.X1 = attach.X;
        thread.Y1 = attach.Y + 3;
        thread.X2 = attach.X;
        thread.Y2 = attach.Y - 2000;
        thread.Visibility = newLayout.ShowsThread ? Visibility.Visible : Visibility.Collapsed;

        var notchRect = new Rect(newLayout.NotchMidX - newLayout.NotchWidth / 2, 0, newLayout.NotchWidth, newLayout.NotchHeight);
        notch.Data = NotchShape(notchRect);
        CharacterHidden = characterHidden;

        // Faces are re-made for a new character, size or display scaling.
        displayScale = scale;
        if (artChanged || openFace == null || facesHeight != FacePixelHeight)
        {
            RenderFaces();
        }
        RenderFrame();
    }

    /// <summary>Copies of the faces at exactly the pixel size this monitor needs (a little extra so it stays crisp while it bounces).</summary>
    private int FacePixelHeight => layout == null ? 0 : (int)Math.Ceiling(layout.StickerSize.Height * displayScale * 1.3);

    private void RenderFaces()
    {
        if (layout == null || art == null) return;
        var pixelHeight = FacePixelHeight;
        facesHeight = pixelHeight;
        openFace = StickerArt.ScaledToHeight(art.Image, pixelHeight);
        blinkFace = art.Blink == null ? null : StickerArt.ScaledToHeight(art.Blink, pixelHeight);
        happyFace = art.Happy == null ? null : StickerArt.ScaledToHeight(art.Happy, pixelHeight);
        sticker.Source = openFace;
        sticker.CacheMode = new BitmapCache { RenderAtScale = displayScale * 1.3, SnapsToDevicePixels = false };
    }

    // MARK: - Moves

    /// <summary>The character comes out of the notch, in the style chosen in Settings.</summary>
    public void DropCharacter()
    {
        animator.Drop();
        KeepRendering();
    }

    /// <summary>A happy hop (you clicked it).</summary>
    public void Celebrate()
    {
        animator.Celebrate();
        KeepRendering();
    }

    /// <summary>The pointer bumped into it.</summary>
    public void Poke(double deltaX)
    {
        animator.Poke(deltaX);
        KeepRendering();
    }

    /// <summary>Climbs back into the notch; <paramref name="completion"/> runs once it's gone.</summary>
    public void Climb(Action completion)
    {
        animator.Climb(completion);
        KeepRendering();
    }

    public void HideNow()
    {
        animator.HideNow();
        RenderFrame();
    }

    public void ShowHanging()
    {
        animator.ShowHanging();
        KeepRendering();
    }

    // MARK: - Drawing

    private void KeepRendering()
    {
        if (rendering) return;
        rendering = true;
        lastFrame = null;
        CompositionTarget.Rendering += OnRendering;
        RenderFrame();
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        var now = e is RenderingEventArgs args ? args.RenderingTime : TimeSpan.FromTicks(DateTime.Now.Ticks);
        if (lastFrame is { } previous)
        {
            if (now == previous) return; // the same frame, reported twice
            // After a pause (a busy moment) jump ahead by at most a tenth of a second.
            animator.Advance(Math.Min((now - previous).TotalSeconds, 0.1));
        }
        lastFrame = now;
        RenderFrame();
        if (!animator.IsAnimating)
        {
            // Nothing is moving: rest until the next move.
            CompositionTarget.Rendering -= OnRendering;
            rendering = false;
        }
    }

    private void RenderFrame()
    {
        if (layout == null) return;
        var frame = animator.Snapshot();
        var size = layout.StickerSize;
        var anchor = new Point(layout.Anchor.X * size.Width, layout.Anchor.Y * size.Height);
        // The Mac turns anticlockwise for positive angles; WPF turns clockwise.
        var swing = -frame.TotalSwing * 180 / Math.PI;

        var bodyMatrix = Matrix.Identity;
        bodyMatrix.ScaleAt(frame.BodyScaleX, frame.BodyScaleY, anchor.X, anchor.Y);
        bodyMatrix.Translate(-anchor.X, frame.BodyDepth - anchor.Y);
        bodyMatrix.Rotate(swing);
        bodyMatrix.Translate(layout.Pivot.X, layout.Pivot.Y);
        threadTransform.Matrix = bodyMatrix;

        var stickerOnly = Matrix.Identity;
        stickerOnly.ScaleAt(frame.StickerScaleX, frame.StickerScaleY, anchor.X, anchor.Y);
        stickerOnly.RotateAt(-frame.StickerRotation * 180 / Math.PI, anchor.X, anchor.Y);
        stickerMatrix = stickerOnly * bodyMatrix;
        stickerTransform.Matrix = stickerMatrix;

        body.Opacity = frame.BodyOpacity;
        notch.Opacity = frame.NotchOpacity;
        var face = frame.Face switch
        {
            Faces.Blink => blinkFace,
            Faces.Happy => happyFace,
            _ => null,
        } ?? openFace;
        if (!ReferenceEquals(sticker.Source, face)) sticker.Source = face;
    }

    // MARK: - Clicking the character

    /// <summary>Is this point (the monitor's DIPs) on the character right now, even mid-swing?</summary>
    public bool StickerContains(PointD screenPoint)
    {
        if (!IsOut || characterHidden || layout == null) return false;
        var local = new Point(screenPoint.X - layout.PanelFrame.X, screenPoint.Y - layout.PanelFrame.Y);
        return StickerContainsLocal(local);
    }

    public bool StickerContainsLocal(Point local)
    {
        if (layout == null || !stickerMatrix.HasInverse) return false;
        var inverse = stickerMatrix;
        inverse.Invert();
        var inSticker = inverse.Transform(local);
        return inSticker.X >= 0 && inSticker.Y >= 0 && inSticker.X <= layout.StickerSize.Width && inSticker.Y <= layout.StickerSize.Height;
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (IsOut && !characterHidden && StickerContainsLocal(e.GetPosition(this)))
        {
            e.Handled = true;
            StickerClicked?.Invoke();
        }
    }

    /// <summary>The pretend notch: flat on top, round corners at the bottom.</summary>
    private static Geometry NotchShape(Rect rect)
    {
        var radius = Math.Min(10, Math.Min(rect.Height / 2, rect.Width / 2));
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(new Point(rect.Left, rect.Top), true, true);
            context.LineTo(new Point(rect.Left, rect.Bottom - radius), false, false);
            context.ArcTo(new Point(rect.Left + radius, rect.Bottom), new Size(radius, radius), 0, false, SweepDirection.Counterclockwise, false, false);
            context.LineTo(new Point(rect.Right - radius, rect.Bottom), false, false);
            context.ArcTo(new Point(rect.Right, rect.Bottom - radius), new Size(radius, radius), 0, false, SweepDirection.Counterclockwise, false, false);
            context.LineTo(new Point(rect.Right, rect.Top), false, false);
        }
        geometry.Freeze();
        return geometry;
    }
}
