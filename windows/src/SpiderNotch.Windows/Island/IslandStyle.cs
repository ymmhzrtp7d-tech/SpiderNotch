// IslandStyle.cs
// The island's look in one place: white text on dark glass, the Segoe icon
// font, and the small round buttons used everywhere inside the island.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SpiderNotch.Windows.Island;

internal static class IslandStyle
{
    public static readonly FontFamily Text = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily Display = new("Segoe UI Variable Display, Segoe UI");
    public static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static readonly Brush White = Brushes.White;
    public static readonly Brush Secondary = Frozen(Color.FromArgb(178, 255, 255, 255));
    public static readonly Brush Tertiary = Frozen(Color.FromArgb(115, 255, 255, 255));
    public static readonly Brush Fill = Frozen(Color.FromArgb(38, 255, 255, 255));
    public static readonly Brush FillHover = Frozen(Color.FromArgb(64, 255, 255, 255));
    public static readonly Brush FillPressed = Frozen(Color.FromArgb(90, 255, 255, 255));
    public static readonly Brush Accent = Frozen(Color.FromRgb(255, 214, 102));
    public static readonly Brush Selection = Frozen(Color.FromArgb(70, 120, 170, 255));

    // Segoe Fluent Icons / MDL2 glyphs.
    public const string GlyphMusic = "";
    public const string GlyphFolder = "";
    public const string GlyphSliders = "";
    public const string GlyphPlay = "";
    public const string GlyphPause = "";
    public const string GlyphNext = "";
    public const string GlyphPrevious = "";
    public const string GlyphVolume = "";
    public const string GlyphMute = "";
    public const string GlyphPin = "";
    public const string GlyphUnpin = "";
    public const string GlyphShare = "";
    public const string GlyphOpen = "";
    public const string GlyphReveal = "";
    public const string GlyphCopy = "";
    public const string GlyphDelete = "";
    public const string GlyphAdd = "";
    public const string GlyphSettings = "";
    public const string GlyphApps = "";
    public const string GlyphSearch = "";
    public const string GlyphClear = "";
    public const string GlyphDownload = "";
    public const string GlyphDocument = "";

    public static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public static TextBlock Label(string text, double size, Brush? brush = null, FontWeight? weight = null) => new()
    {
        Text = text,
        FontFamily = Text,
        FontSize = size,
        Foreground = brush ?? White,
        FontWeight = weight ?? FontWeights.Normal,
        TextTrimming = TextTrimming.CharacterEllipsis,
        TextWrapping = TextWrapping.NoWrap,
    };

    public static TextBlock Glyph(string glyph, double size, Brush? brush = null) => new()
    {
        Text = glyph,
        FontFamily = Icons,
        FontSize = size,
        Foreground = brush ?? White,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>A small round button with an icon (the island's buttons).</summary>
    public static IslandButton RoundButton(string glyph, double size, double glyphSize, string? tip = null, bool filled = true)
    {
        var button = new IslandButton(filled)
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Child = Glyph(glyph, glyphSize),
        };
        if (tip != null) button.ToolTip = tip;
        return button;
    }

    /// <summary>A pill-shaped button with an icon and a label.</summary>
    public static IslandButton PillButton(string glyph, string text, double height = 28)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (glyph.Length > 0) row.Children.Add(new TextBlock { Text = glyph, FontFamily = Icons, FontSize = 12, Foreground = White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        row.Children.Add(Label(text, 12, White, FontWeights.SemiBold));
        return new IslandButton(true)
        {
            Height = height,
            Padding = new Thickness(12, 0, 12, 0),
            CornerRadius = new CornerRadius(height / 2),
            Child = row,
        };
    }

    public static void Fade(UIElement element, double to, double seconds, Action? completed = null, bool easeOut = true)
    {
        var animation = new DoubleAnimation(to, TimeSpan.FromSeconds(seconds))
        {
            EasingFunction = easeOut ? new QuadraticEase { EasingMode = EasingMode.EaseOut } : null,
        };
        if (completed != null) animation.Completed += (_, _) => completed();
        element.BeginAnimation(UIElement.OpacityProperty, animation);
    }

    public static void SetOpacityNow(UIElement element, double value)
    {
        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.Opacity = value;
    }
}

/// <summary>A light, round-cornered button for the island: brightens on hover, dims when pressed.</summary>
internal sealed class IslandButton : Border
{
    private readonly bool filled;
    private bool pressed;
    private bool isEnabledLook = true;
    private Brush? resting;

    public event Action? Pressed;

    public IslandButton(bool filled)
    {
        this.filled = filled;
        Background = filled ? IslandStyle.Fill : Brushes.Transparent;
        Cursor = Cursors.Hand;
        Focusable = false;
        MouseEnter += (_, _) => Refresh();
        MouseLeave += (_, _) =>
        {
            pressed = false;
            Refresh();
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (!isEnabledLook) return;
            pressed = true;
            CaptureMouse();
            Refresh();
            e.Handled = true;
        };
        MouseLeftButtonUp += (_, e) =>
        {
            var wasPressed = pressed;
            pressed = false;
            ReleaseMouseCapture();
            Refresh();
            if (wasPressed && IsMouseOver && isEnabledLook)
            {
                e.Handled = true;
                Pressed?.Invoke();
            }
        };
    }

    /// <summary>Greyed out and not clickable.</summary>
    public bool Active
    {
        get => isEnabledLook;
        set
        {
            isEnabledLook = value;
            Opacity = value ? 1 : 0.35;
            Cursor = value ? Cursors.Hand : Cursors.Arrow;
        }
    }

    /// <summary>The colour when the pointer isn't on it (a chosen chip is white, for example).</summary>
    public Brush Resting
    {
        get => resting ?? (filled ? IslandStyle.Fill : Brushes.Transparent);
        set
        {
            resting = value;
            Refresh();
        }
    }

    public void SetGlyph(string glyph)
    {
        if (Child is TextBlock text) text.Text = glyph;
    }

    private void Refresh()
    {
        if (pressed) Background = IslandStyle.FillPressed;
        else if (IsMouseOver && isEnabledLook && resting == null) Background = IslandStyle.FillHover;
        else Background = Resting;
    }
}
