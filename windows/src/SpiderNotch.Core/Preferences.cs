// Preferences.cs
// Every setting SpiderNotch remembers: the names they're saved under, their
// defaults, and a snapshot of the character's settings.
//
// The names are the SAME as the Mac app's Preferences.Key strings. Never rename
// one: installed copies depend on them. Settings that only exist on Windows
// (which monitor, where along the top edge) have their own new names.

namespace SpiderNotch.Core;

public static class Preferences
{
    /// <summary>The names the settings are saved under (shared with the Mac app).</summary>
    public static class Key
    {
        public const string Enabled = "enabled";
        public const string StickerSize = "stickerSize";
        public const string WebLength = "webLength";
        public const string Swing = "swing";
        public const string Bounce = "bounce";
        public const string VirtualNotch = "virtualNotch";
        public const string LaunchAtLogin = "launchAtLogin";
        public const string HasSaidHello = "hasSaidHello";

        // Characters and appearance (1.2)
        public const string CharacterID = "characterID";
        public const string AnimationSpeed = "animationSpeed";
        public const string Entrance = "entranceStyle";
        public const string FloatAmount = "floatAmount";
        public const string Border = "borderStyle";
        public const string Position = "stickerPosition";

        // Now Playing (1.2)
        public const string NowPlaying = "nowPlayingEnabled";

        // Cocoon, the file hub (1.4)
        public const string CocoonEnabled = "cocoonEnabled";
        public const string CocoonOpenOnHover = "cocoonOpenOnHover";
        public const string CocoonRecentHours = "cocoonRecentHours";
        public const string CocoonShowDownloads = "cocoonShowDownloads";

        // Update announcements (1.4)
        public const string UpdateNotify = "updateNotifyEnabled";
        public const string UpdateRemindAfter = "updateRemindAfter";
        public const string UpdateLastSeenVersion = "updateLastSeenVersion";
        public const string UpdateAnnouncedVersion = "updateAnnouncedVersion";

        // Sticker visibility and motion (1.5)
        public const string StickerVisible = "stickerVisible";
        public const string StickerAnimated = "stickerAnimated";
        public const string StickerOffsetX = "stickerOffsetX";

        // Liquid Glass island appearance (1.5)
        public const string GlassTransparency = "glassTransparency";
        public const string GlassTint = "glassTint";
        public const string GlassIntensity = "glassIntensity";
        public const string GlassBlur = "glassBlur";
        public const string GlassOpacity = "glassOpacity";
        public const string GlassWhiteTint = "glassWhiteTint";
        public const string GlassBorder = "glassBorder";
        public const string GlassReflection = "glassReflection";
        public const string GlassShadow = "glassShadow";
        public const string GlassCornerRadius = "glassCornerRadius";

        // Island size (1.5)
        public const string IslandPreset = "islandPreset";
        public const string IslandScale = "islandScale";
        public const string IslandWidth = "islandWidth";
        public const string IslandHeight = "islandHeight";
        public const string IslandAnimationSpeed = "islandAnimationSpeed";
        public const string IslandExpansion = "islandExpansion";

        // Which part of the Settings window was open last.
        public const string SettingsSection = "settingsSection";
        public const string LibraryCategory = "libraryCategory";

        // ── Windows only ──────────────────────────────────────────────
        /// <summary>"primary", or a monitor's device name like \\.\DISPLAY2.</summary>
        public const string IslandMonitor = "windowsIslandMonitor";
        /// <summary>Where along the top edge the island lives: left, center or right.</summary>
        public const string IslandPosition = "windowsIslandPosition";
        /// <summary>Fine-tunes the island's place along the top edge, in DIPs (negative = left).</summary>
        public const string IslandOffsetX = "windowsIslandOffsetX";
        /// <summary>The slim handle at the top of the screen that marks where to hover.</summary>
        public const string ShowHandle = "windowsShowHandle";
        /// <summary>Check GitHub for new versions automatically.</summary>
        public const string AutoCheckUpdates = "windowsAutoCheckUpdates";
        /// <summary>Also offer beta (pre-release) versions.</summary>
        public const string BetaUpdates = "windowsBetaUpdates";
        /// <summary>When the last automatic update check ran (ISO 8601).</summary>
        public const string LastUpdateCheck = "windowsLastUpdateCheck";
    }

    /// <summary>The values used until you change something (the same as on the Mac).</summary>
    public static class Default
    {
        public const bool Enabled = true;
        public const double StickerSize = 78;
        public const double WebLength = 72;
        public const double Swing = 1.0;
        public const double Bounce = 0.55;
        public const bool VirtualNotch = true;
        public const string CharacterID = "builtin:spider";
        public const double AnimationSpeed = 1.0;
        public const string Entrance = "thread";
        public const double FloatAmount = 1.0;
        public const string Border = "white";
        public const string Position = "center";
        public const bool NowPlaying = true;
        public const bool CocoonEnabled = true;
        public const bool CocoonOpenOnHover = true;
        public const double CocoonRecentHours = 24;
        public const bool CocoonShowDownloads = false;
        public const bool UpdateNotify = true;
        public const bool StickerVisible = true;
        public const bool StickerAnimated = true;
        public const double StickerOffsetX = 0;
        public const string IslandMonitor = "primary";
        public const string IslandPosition = "center";
        public const double IslandOffsetX = 0;
        public const bool ShowHandle = true;
        public const bool AutoCheckUpdates = true;
        public const bool BetaUpdates = false;
    }

    public static void RegisterDefaults(SettingsStore store)
    {
        var pairs = new Dictionary<string, object>
        {
            [Key.Enabled] = Default.Enabled,
            [Key.StickerSize] = Default.StickerSize,
            [Key.WebLength] = Default.WebLength,
            [Key.Swing] = Default.Swing,
            [Key.Bounce] = Default.Bounce,
            [Key.VirtualNotch] = Default.VirtualNotch,
            [Key.LaunchAtLogin] = false,
            [Key.CharacterID] = Default.CharacterID,
            [Key.AnimationSpeed] = Default.AnimationSpeed,
            [Key.Entrance] = Default.Entrance,
            [Key.FloatAmount] = Default.FloatAmount,
            [Key.Border] = Default.Border,
            [Key.Position] = Default.Position,
            [Key.NowPlaying] = Default.NowPlaying,
            [Key.CocoonEnabled] = Default.CocoonEnabled,
            [Key.CocoonOpenOnHover] = Default.CocoonOpenOnHover,
            [Key.CocoonRecentHours] = Default.CocoonRecentHours,
            [Key.CocoonShowDownloads] = Default.CocoonShowDownloads,
            [Key.UpdateNotify] = Default.UpdateNotify,
            [Key.StickerVisible] = Default.StickerVisible,
            [Key.StickerAnimated] = Default.StickerAnimated,
            [Key.StickerOffsetX] = Default.StickerOffsetX,
            [Key.SettingsSection] = "library",
            [Key.LibraryCategory] = "all",
            [Key.IslandMonitor] = Default.IslandMonitor,
            [Key.IslandPosition] = Default.IslandPosition,
            [Key.IslandOffsetX] = Default.IslandOffsetX,
            [Key.ShowHandle] = Default.ShowHandle,
            [Key.AutoCheckUpdates] = Default.AutoCheckUpdates,
            [Key.BetaUpdates] = Default.BetaUpdates,
        };
        foreach (var pair in GlassSettings.DefaultValues) pairs[pair.Key] = pair.Value;
        foreach (var pair in IslandSize.DefaultValues) pairs[pair.Key] = pair.Value;
        store.RegisterDefaults(pairs);
    }

    /// <summary>
    /// The keys "Reset Customization" puts back to their defaults: the character's
    /// look and motion, and the island's glass, size and place. Never your stickers,
    /// your Cocoon files or anything else you made.
    /// </summary>
    public static readonly IReadOnlyList<string> CustomizationKeys = new[]
    {
        Key.StickerSize, Key.WebLength, Key.Swing, Key.Bounce, Key.AnimationSpeed, Key.Entrance,
        Key.FloatAmount, Key.Border, Key.Position, Key.StickerVisible, Key.StickerAnimated, Key.StickerOffsetX,
        Key.IslandPosition, Key.IslandOffsetX,
    }.Concat(GlassSettings.Keys).Concat(IslandSize.Keys).ToArray();

    public static void ResetCustomization(SettingsStore store)
    {
        foreach (var key in CustomizationKeys) store.Remove(key);
    }
}

/// <summary>How the character arrives at the notch (and leaves again).</summary>
public enum EntranceStyle { Thread, Peek, Pop }

/// <summary>The edge drawn around every character, like a die-cut sticker.</summary>
public enum BorderStyle { None, White, Outline, Glow }

/// <summary>Where the character hangs: under the middle of the notch, or near one of its corners.</summary>
public enum StickerPosition { Left, Center, Right }

/// <summary>Turns the enums into the lower-case names they're saved under, and back.</summary>
public static class Names
{
    public static string Of<T>(T value) where T : struct, Enum
    {
        var name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    public static T Parse<T>(string? text, T fallback) where T : struct, Enum
    {
        if (string.IsNullOrEmpty(text)) return fallback;
        foreach (var value in Enum.GetValues<T>())
        {
            if (string.Equals(Of(value), text, StringComparison.Ordinal)) return value;
        }
        return fallback;
    }

    public static string Title(EntranceStyle style) => style switch
    {
        EntranceStyle.Thread => "Drop on a Thread",
        EntranceStyle.Peek => "Peek Out",
        _ => "Pop & Float",
    };

    public static string Title(BorderStyle style) => style switch
    {
        BorderStyle.None => "None",
        BorderStyle.White => "White Sticker Edge",
        BorderStyle.Outline => "Dark Outline",
        _ => "Soft Glow",
    };

    public static string Title(StickerPosition position) => position switch
    {
        StickerPosition.Left => "Left",
        StickerPosition.Center => "Center",
        _ => "Right",
    };
}

/// <summary>A snapshot of the character's settings at one moment.</summary>
public sealed record SpiderSettings
{
    public bool Enabled { get; init; } = true;
    public double StickerSize { get; init; } = Preferences.Default.StickerSize;
    public double WebLength { get; init; } = Preferences.Default.WebLength;
    public double Swing { get; init; } = Preferences.Default.Swing;
    public double Bounce { get; init; } = Preferences.Default.Bounce;
    public double Speed { get; init; } = 1;
    public EntranceStyle Entrance { get; init; } = EntranceStyle.Thread;
    public double FloatAmount { get; init; } = 1;
    public BorderStyle Border { get; init; } = BorderStyle.White;
    public StickerPosition Position { get; init; } = StickerPosition.Center;
    public string CharacterID { get; init; } = Preferences.Default.CharacterID;
    public bool NowPlaying { get; init; } = true;
    /// <summary>Show the character at all (the island works either way).</summary>
    public bool StickerVisible { get; init; } = true;
    /// <summary>Swing, bounce, float and blink. Off: the character just appears and stays still.</summary>
    public bool Animated { get; init; } = true;
    /// <summary>Fine-tunes where the character hangs, in DIPs (negative = left).</summary>
    public double OffsetX { get; init; }

    public static SpiderSettings Current(SettingsStore store) => new()
    {
        Enabled = store.GetBool(Preferences.Key.Enabled),
        StickerSize = MathX.Clamp(store.GetDouble(Preferences.Key.StickerSize), 40, 160),
        WebLength = MathX.Clamp(store.GetDouble(Preferences.Key.WebLength), 20, 240),
        Swing = MathX.Clamp(store.GetDouble(Preferences.Key.Swing), 0, 2),
        Bounce = MathX.Clamp(store.GetDouble(Preferences.Key.Bounce), 0, 1),
        Speed = MathX.Clamp(store.GetDouble(Preferences.Key.AnimationSpeed), 0.5, 2),
        Entrance = Names.Parse(store.GetString(Preferences.Key.Entrance), EntranceStyle.Thread),
        FloatAmount = MathX.Clamp(store.GetDouble(Preferences.Key.FloatAmount), 0, 2),
        Border = Names.Parse(store.GetString(Preferences.Key.Border), BorderStyle.White),
        Position = Names.Parse(store.GetString(Preferences.Key.Position), StickerPosition.Center),
        CharacterID = store.GetStringOrNull(Preferences.Key.CharacterID) is { Length: > 0 } id ? id : Preferences.Default.CharacterID,
        NowPlaying = store.GetBool(Preferences.Key.NowPlaying),
        StickerVisible = store.GetBool(Preferences.Key.StickerVisible),
        Animated = store.GetBool(Preferences.Key.StickerAnimated),
        OffsetX = MathX.Clamp(store.GetDouble(Preferences.Key.StickerOffsetX), -160, 160),
    };

    /// <summary>What the stage actually uses: with animation off, nothing swings, bounces or floats.</summary>
    public SpiderSettings EffectiveMotion => Animated ? this : this with { Swing = 0, Bounce = 0, FloatAmount = 0 };

    /// <summary>The same settings with nothing that affects how the character looks or moves.</summary>
    public SpiderSettings MotionAndLooks => this with { Enabled = true, NowPlaying = true, CharacterID = "", Border = BorderStyle.None };
}
