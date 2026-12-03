// Layout.cs
// Where things go: the "notch" at the top of the screen, the character's
// window and swing room (StageLayout), the island's size (IslandMetrics), and
// what hovering opens (HoverIsland). Pure math, ported from the Mac app's
// NotchGeometry.swift, StageLayout.swift and IslandController.swift.
//
// Windows has no camera notch, so the island lives in a pretend notch at the
// top edge of the chosen monitor (left, centre or right, plus a fine offset).
// All values are in DIPs relative to that monitor's top-left corner, y down.

namespace SpiderNotch.Core;

/// <summary>The character's picture, as far as the layout cares.</summary>
/// <param name="AspectRatio">Width ÷ height.</param>
/// <param name="Anchor">Where the thread attaches, 0…1 (x from the left, y from the TOP).</param>
/// <param name="IsPhoto">A photo of a real face: only moved, turned and scaled evenly.</param>
public readonly record struct StickerShape(double AspectRatio, PointD Anchor, bool IsPhoto);

public sealed record NotchGeometry(RectD ScreenFrame, RectD NotchRect, double Scale)
{
    /// <summary>The pretend notch's size on Windows.</summary>
    public const double NotchWidth = 180;
    public const double NotchHeight = 28;

    /// <summary>
    /// How far below the top edge the cursor must be to count as "at the notch".
    /// Thin on purpose: on Windows the top of the screen is busy (title bars,
    /// browser tabs), so you push the pointer against the top edge to call it.
    /// </summary>
    public const double TriggerDepth = 8;

    /// <summary>Hovering here brings the character (and the island) out.</summary>
    public RectD HotZone => RectD.FromEdges(NotchRect.Left - 10, NotchRect.Top - 4,
                                            NotchRect.Right + 10, NotchRect.Top + TriggerDepth);

    /// <summary>The slim always-visible handle that marks the spot.</summary>
    public static readonly SizeD HandleSize = new(96, 5);

    public RectD HandleRect => new(NotchRect.MidX - HandleSize.Width / 2, ScreenFrame.Top + 3,
                                   HandleSize.Width, HandleSize.Height);

    /// <summary>The pretend notch on a monitor of the given size.</summary>
    /// <param name="screen">The monitor, in its own DIPs (usually starting at 0,0).</param>
    /// <param name="position">Where along the top edge.</param>
    /// <param name="offsetX">Fine-tuning in DIPs (negative = left).</param>
    /// <param name="scale">The monitor's display scaling (1 = 100 %, 1.5 = 150 %).</param>
    public static NotchGeometry ForScreen(RectD screen, StickerPosition position, double offsetX, double scale)
    {
        const double margin = 24;
        var width = Math.Min(NotchWidth, Math.Max(screen.Width - margin * 2, 60));
        var x = position switch
        {
            StickerPosition.Left => screen.Left + margin,
            StickerPosition.Right => screen.Right - margin - width,
            _ => screen.MidX - width / 2,
        };
        x = MathX.Clamp(x + offsetX, screen.Left, screen.Right - width);
        var notch = new RectD(Math.Round(x), screen.Top, width, NotchHeight);
        return new NotchGeometry(screen, notch, scale <= 0 ? 1 : scale);
    }
}

/// <summary>All the measurements for the character's animation (a port of StageLayout.swift).</summary>
public sealed class StageLayout
{
    /// <summary>Where the see-through window goes (screen DIPs).</summary>
    public RectD PanelFrame { get; }
    public double NotchHeight { get; }
    public double NotchWidth { get; }
    /// <summary>The middle of the notch, in the window's own coordinates.</summary>
    public double NotchMidX { get; }
    /// <summary>Windows has no real notch, so a small black one is drawn while the character is out.</summary>
    public bool DrawsFakeNotch { get; }
    public SizeD StickerSize { get; }
    /// <summary>Where the thread attaches to the sticker (0…1, y from the top).</summary>
    public PointD Anchor { get; }
    /// <summary>The hinge the character swings around: the top edge above the spot it hangs from (window coordinates).</summary>
    public PointD Pivot { get; }
    /// <summary>How far below the hinge the attach point hangs when the character is out.</summary>
    public double HangingDepth { get; }
    /// <summary>The same, when the character is tucked away inside the notch.</summary>
    public double HiddenDepth { get; }
    public double Swing { get; }
    public double Bounce { get; }
    public double FloatAmount { get; }
    /// <summary>1 = normal speed, 2 = twice as fast.</summary>
    public double Speed { get; }
    public EntranceStyle Entrance { get; }
    public bool IsPhoto { get; }
    /// <summary>The furthest the character may ever swing, in radians.</summary>
    public double MaxSwingAngle { get; }
    /// <summary>Blinks, breathing and wobbles.</summary>
    public bool Animated { get; }
    public bool ShowsThread => Entrance == EntranceStyle.Thread;

    private readonly double attachScreenX;
    private readonly double screenTop;

    /// <param name="extraDrop">Extra room below the notch (while the island is open, so the character hangs below it).</param>
    public StageLayout(NotchGeometry geometry, SpiderSettings settings, StickerShape sticker, double extraDrop = 0)
    {
        var notch = geometry.NotchRect;
        var notchHeight = notch.Height;
        var notchWidth = notch.Width;
        var height = settings.StickerSize;
        var width = Math.Min(height * sticker.AspectRatio, height * 2.2);
        var web = settings.WebLength;
        var maxAngle = MathX.Radians(26);
        var drop = Math.Max(extraDrop, 0);

        // Where along the notch the character hangs.
        var inset = Math.Min(Math.Max(width * 0.35, 14), notchWidth / 2);
        var attachX = settings.Position switch
        {
            StickerPosition.Left => notch.Left + inset,
            StickerPosition.Right => notch.Right - inset,
            _ => notch.MidX,
        };
        // The fine-tune slider, kept well inside the screen.
        attachX += settings.OffsetX;
        var screen = geometry.ScreenFrame;
        attachX = Math.Min(Math.Max(attachX, screen.Left + width), screen.Right - width);

        // How far below the top of the screen the character's attach point hangs.
        var hangDepth = settings.Entrance switch
        {
            EntranceStyle.Thread => notchHeight + drop + web,
            EntranceStyle.Peek => notchHeight + drop - height * 0.3,
            _ => notchHeight + drop + 10,
        };

        // Big enough for the widest swing and the deepest bounce, and no bigger.
        var reach = hangDepth + height;
        var halfWidth = Math.Max(notchWidth / 2 + 10 + Math.Abs(attachX - notch.MidX),
                                 reach * Math.Sin(maxAngle) + width / 2 + 30);
        var overshoot = (web + height) * (0.2 + 0.35 * settings.Bounce);
        var panelWidth = Math.Ceiling(halfWidth * 2);
        var panelHeight = Math.Ceiling(reach + overshoot + 40 + settings.FloatAmount * 6);

        var x = attachX - panelWidth / 2;
        x = Math.Min(Math.Max(x, screen.Left), screen.Right - panelWidth);
        PanelFrame = new RectD(x, screen.Top, panelWidth, panelHeight);

        NotchHeight = notchHeight;
        NotchWidth = notchWidth;
        NotchMidX = notch.MidX - x;
        DrawsFakeNotch = true;
        StickerSize = new SizeD(width, height);
        Anchor = sticker.Anchor;
        Pivot = new PointD(attachX - x, 0);
        HangingDepth = hangDepth;
        // Hidden: the sticker's bottom edge sits just above the bottom of the notch.
        HiddenDepth = notchHeight - 2 - height * (1 - sticker.Anchor.Y);
        Swing = settings.Swing;
        Bounce = settings.Bounce;
        FloatAmount = settings.FloatAmount;
        Speed = settings.Speed;
        Entrance = settings.Entrance;
        IsPhoto = sticker.IsPhoto;
        MaxSwingAngle = maxAngle;
        Animated = settings.Animated;
        attachScreenX = attachX;
        screenTop = screen.Top;
    }

    /// <summary>A layout for the little preview in Settings: a pretend notch at the top middle of a box.</summary>
    public static StageLayout Preview(SizeD size, SpiderSettings settings, StickerShape sticker)
    {
        var adjusted = settings with
        {
            StickerSize = Math.Min(settings.StickerSize, size.Height * 0.42),
            WebLength = Math.Min(settings.WebLength, size.Height * 0.3),
            Position = StickerPosition.Center,
            OffsetX = 0,
        };
        var notchWidth = Math.Min(150, size.Width * 0.4);
        const double notchHeight = 22;
        var frame = new RectD(0, 0, size.Width, size.Height);
        var geometry = new NotchGeometry(frame, new RectD(size.Width / 2 - notchWidth / 2, 0, notchWidth, notchHeight), 1);
        return new StageLayout(geometry, adjusted, sticker);
    }

    private double AttachY => screenTop + HangingDepth;

    /// <summary>The sticker's frame on screen while it hangs still.</summary>
    public RectD StickerZone => new(attachScreenX - Anchor.X * StickerSize.Width,
                                    AttachY - Anchor.Y * StickerSize.Height,
                                    StickerSize.Width, StickerSize.Height);

    /// <summary>While the character is out, keeping the cursor around it (or its thread) keeps it out.</summary>
    public RectD KeepAliveZone
    {
        get
        {
            var depth = Math.Max(AttachY - screenTop, 0);
            var sideRoom = (depth + StickerSize.Height) * 0.22 + 16;
            var body = StickerZone.Inflate(sideRoom, 18);
            var thread = new RectD(attachScreenX - sideRoom, screenTop - 4, sideRoom * 2,
                                   Math.Max(body.Top + 1 - (screenTop - 4), 1));
            return body.Union(thread);
        }
    }
}

/// <summary>Which content the island shows.</summary>
public enum IslandMode
{
    /// <summary>The app switcher (click the character).</summary>
    Apps,
    NowPlaying,
    /// <summary>The Cocoon: files you keep handy.</summary>
    Files,
    /// <summary>Quick Settings.</summary>
    Controls,
}

/// <summary>Which tabs show beside the notch.</summary>
public readonly record struct IslandTabs(bool Media, bool Cocoon, bool Controls)
{
    public static readonly IslandTabs None = new(false, false, false);
    public bool Any => Media || Cocoon || Controls;
}

/// <summary>What hovering the notch opens. The island must never depend on something playing.</summary>
public enum HoverIsland { None, NowPlaying, Files }

public static class HoverIslandRules
{
    public static HoverIsland Choose(bool enabled, bool mediaAvailable, bool cocoonOnHover)
    {
        if (!enabled) return HoverIsland.None;
        if (mediaAvailable) return HoverIsland.NowPlaying; // the Cocoon is one tab away
        return cocoonOnHover ? HoverIsland.Files : HoverIsland.None;
    }
}

/// <summary>The size of each kind of island content, before scaling (the same as on the Mac).</summary>
public static class ContentSizes
{
    public static readonly SizeD NowPlaying = new(404, 142);
    public static readonly SizeD Cocoon = new(600, 142);
    public static readonly SizeD QuickSettings = new(560, 142);

    public const double SwitcherCell = 64;
    public const double SwitcherIcon = 46;
    public const double SwitcherSpacing = 6;
    public const double SwitcherName = 22;

    /// <summary>The width needed to show every app without scrolling.</summary>
    public static double SwitcherRowWidth(int appCount)
    {
        var count = Math.Max(appCount, 1);
        return count * SwitcherCell + (count - 1) * SwitcherSpacing;
    }

    public static SizeD Apps(int appCount) => new(SwitcherRowWidth(appCount), SwitcherCell + SwitcherName);

    public static SizeD For(IslandMode mode, int appCount) => mode switch
    {
        IslandMode.Apps => Apps(appCount),
        IslandMode.Files => Cocoon,
        IslandMode.Controls => QuickSettings,
        _ => NowPlaying,
    };
}

/// <summary>The island's frames for one content size (a port of IslandMetrics in IslandController.swift).</summary>
public sealed class IslandMetrics
{
    /// <summary>The island's window, in screen DIPs.</summary>
    public RectD PanelFrame { get; }
    /// <summary>The notch, in the window's coordinates (top edge).</summary>
    public RectD NotchRect { get; }
    /// <summary>The island's outline, in the window's coordinates.</summary>
    public RectD IslandRect { get; }
    /// <summary>Where the content goes (already scaled), in the window's coordinates.</summary>
    public RectD ContentRect { get; }
    /// <summary>The content's size before scaling (the width may be narrower than asked when it doesn't fit).</summary>
    public SizeD ContentSize { get; }
    public double Scale { get; }

    private const double ShadowRoom = 28;
    private const double SidePadding = 18;
    private const double GapBelowNotch = 8;
    private const double BottomPadding = 12;
    private const double TabRoom = 64;

    public IslandMetrics(NotchGeometry geometry, SizeD contentSize, IslandSize size, SizeD? minimumPanelSize = null)
    {
        var minimum = minimumPanelSize ?? SizeD.Zero;
        var notch = geometry.NotchRect;
        var screen = geometry.ScreenFrame;
        var maxWidth = Math.Min(screen.Width - 80, 1100);
        var maxHeight = Math.Max(screen.Height * 0.45, notch.Height + 120);
        var sidePad = SidePadding * (0.35 + size.Width * 0.65) + Math.Max(size.Width - 1, 0) * 40;
        var verticalFactor = 0.4 + size.Height * 0.6;
        var gap = GapBelowNotch * verticalFactor;
        var bottom = BottomPadding * verticalFactor + Math.Max(size.Height - 1, 0) * 26;

        var scale = size.Scale;
        var roomForContent = maxWidth - sidePad * 2;
        if (contentSize.Width <= roomForContent && contentSize.Width * scale > roomForContent)
        {
            scale = roomForContent / contentSize.Width;
        }
        var wantedHeight = notch.Height + gap + contentSize.Height * scale + bottom;
        if (wantedHeight > maxHeight)
        {
            scale *= Math.Max((maxHeight - notch.Height - gap - bottom) / Math.Max(contentSize.Height * scale, 1), 0.5);
        }
        var visibleWidth = Math.Min(contentSize.Width * scale, roomForContent);
        var scaled = new SizeD(Math.Floor(visibleWidth), Math.Round(contentSize.Height * scale));

        var minWidth = Math.Min(notch.Width + TabRoom * 2, maxWidth);
        var islandWidth = Math.Round(Math.Min(Math.Max(scaled.Width + sidePad * 2, minWidth), maxWidth));
        var islandHeight = Math.Round(notch.Height + gap + scaled.Height + bottom);

        var panelWidth = Math.Max(Math.Ceiling(islandWidth + ShadowRoom * 2), minimum.Width);
        var panelHeight = Math.Max(Math.Ceiling(islandHeight + ShadowRoom), minimum.Height);
        var x = notch.MidX - panelWidth / 2;
        x = Math.Min(Math.Max(x, screen.Left), screen.Right - panelWidth);
        PanelFrame = new RectD(x, screen.Top, panelWidth, panelHeight);

        var centerX = notch.MidX - x;
        NotchRect = new RectD(centerX - notch.Width / 2, 0, notch.Width, notch.Height);
        var islandX = Math.Min(Math.Max(centerX - islandWidth / 2, 0), panelWidth - islandWidth);
        IslandRect = new RectD(islandX, 0, islandWidth, islandHeight);
        ContentRect = new RectD(Math.Round(IslandRect.MidX - scaled.Width / 2),
                                islandHeight - bottom - scaled.Height,
                                scaled.Width, scaled.Height);
        ContentSize = new SizeD(scaled.Width / scale, contentSize.Height);
        Scale = scale;
    }

    /// <summary>The island's outline in screen DIPs.</summary>
    public RectD IslandScreenRect => IslandRect.Offset(PanelFrame.X, PanelFrame.Y);

    /// <summary>How far the island reaches below the notch.</summary>
    public double DepthBelowNotch => Math.Max(IslandRect.Height - NotchRect.Height, 0);

    /// <summary>The island's size for hovering: the same room for every hover mode, so switching tabs doesn't jump.</summary>
    public static IslandMetrics ForHover(IslandMode mode, NotchGeometry geometry, IslandSize size, int appCount)
    {
        var room = SizeD.Zero;
        foreach (var content in new[] { ContentSizes.Apps(appCount), ContentSizes.NowPlaying, ContentSizes.Cocoon, ContentSizes.QuickSettings })
        {
            var frame = new IslandMetrics(geometry, content, size).PanelFrame;
            room = new SizeD(Math.Max(room.Width, frame.Width), Math.Max(room.Height, frame.Height));
        }
        return new IslandMetrics(geometry, ContentSizes.For(mode, appCount), size, room);
    }

    /// <summary>How deep Now Playing (and the Cocoon, which is just as tall) reaches below the notch.</summary>
    public static double NowPlayingDepth(NotchGeometry geometry, IslandSize size) =>
        new IslandMetrics(geometry, ContentSizes.NowPlaying, size).DepthBelowNotch;
}
