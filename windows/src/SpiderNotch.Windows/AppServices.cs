// AppServices.cs
// The things every part of the app shares: the saved settings, the character
// library, your stickers, the Cocoon, where files live, and the app-wide
// messages (the Mac app's NotificationCenter names).
//
// Folders (the same layout as the Mac's ~/Library/Application Support/SpiderNotch):
//   %AppData%\SpiderNotch\settings.json         your settings
//   %AppData%\SpiderNotch\Stickers\<id>\        your stickers (info.json + PNGs)
//   %AppData%\SpiderNotch\Character Packs\      extra character packs
//   %AppData%\SpiderNotch\Cocoon.json           the Cocoon's files
//   %LocalAppData%\SpiderNotch\SpiderNotch.log  a small log for troubleshooting

using System.Reflection;
using System.Windows.Media.Imaging;
using SpiderNotch.Core;
using SpiderNotch.Windows.Stage;

namespace SpiderNotch.Windows;

internal static class AppServices
{
    public static SettingsStore Settings { get; private set; } = SettingsStore.InMemory();
    public static CharacterLibrary Library { get; private set; } = null!;
    public static StickerFolder Stickers { get; private set; } = null!;
    public static CocoonStore Cocoon { get; private set; } = null!;
    public static AppLinks Links { get; private set; } = new("ymmhzrtp7d-tech/SpiderNotch");

    public static string SupportFolder { get; private set; } = "";
    public static string LocalFolder { get; private set; } = "";

    /// <summary>The character changed (you picked another one, or edited a sticker).</summary>
    public static event Action? StickerChanged;
    /// <summary>Your saved stickers changed (added, renamed, deleted).</summary>
    public static event Action? StickersChanged;
    /// <summary>A test drop, optionally trying another character (its ID).</summary>
    public static event Action<string?>? DemoRequested;
    /// <summary>Quick Settings' "App Switcher" button.</summary>
    public static event Action? AppSwitcherRequested;
    /// <summary>Open Quick Settings in the island.</summary>
    public static event Action? QuickSettingsRequested;
    /// <summary>Open the Cocoon in the island (from the tray menu).</summary>
    public static event Action? CocoonRequested;
    /// <summary>Settings is opening (the island gets out of its way).</summary>
    public static event Action<string?>? SettingsRequested;

    public static void Start()
    {
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        SupportFolder = Environment.GetEnvironmentVariable("SPIDERNOTCH_SUPPORT_FOLDER") is { Length: > 0 } custom
            ? custom
            : Path.Combine(roaming, "SpiderNotch");
        LocalFolder = Path.Combine(local, "SpiderNotch");
        Directory.CreateDirectory(SupportFolder);
        Directory.CreateDirectory(LocalFolder);
        Log.FilePath = Path.Combine(LocalFolder, "SpiderNotch.log");
        Log.Write($"SpiderNotch {AppInfo.Version} starting on {Environment.OSVersion.VersionString}");

        Settings = new SettingsStore(Path.Combine(SupportFolder, "settings.json"));
        Preferences.RegisterDefaults(Settings);

        var builtIn = Path.Combine(AppContext.BaseDirectory, "Characters");
        Library = new CharacterLibrary(builtIn, Path.Combine(SupportFolder, "Character Packs"));
        Library.Reload();
        Stickers = new StickerFolder(Path.Combine(SupportFolder, "Stickers"));
        Stickers.Reload();
        Cocoon = new CocoonStore(SupportFolder, () => Settings.GetDouble(Preferences.Key.CocoonRecentHours));

        if (Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "SpiderNotchRepository")?.Value is { Length: > 0 } repository)
        {
            Links = new AppLinks(repository);
        }
    }

    public static void Stop() => Settings.Dispose();

    public static void PostStickerChanged() => StickerChanged?.Invoke();
    public static void PostStickersChanged() => StickersChanged?.Invoke();
    public static void PostDemo(string? characterID = null) => DemoRequested?.Invoke(characterID);
    public static void PostAppSwitcher() => AppSwitcherRequested?.Invoke();
    public static void PostQuickSettings() => QuickSettingsRequested?.Invoke();
    public static void PostCocoon() => CocoonRequested?.Invoke();
    public static void PostOpenSettings(string? section = null) => SettingsRequested?.Invoke(section);

    /// <summary>Opens a web page or file with its usual app.</summary>
    public static void Open(string target)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception error)
        {
            Log.Write($"Couldn't open {target}: {error.Message}");
        }
    }
}

/// <summary>Facts about this copy of the app.</summary>
internal static class AppInfo
{
    public const string Name = "SpiderNotch";

    /// <summary>"1.6.0" (from the VERSION file, set at build time).</summary>
    public static string Version
    {
        get
        {
            var informational = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "1.0.0";
            var plus = informational.IndexOf('+');
            return plus > 0 ? informational[..plus] : informational;
        }
    }

    public static string SystemDescription =>
        $"Windows {Environment.OSVersion.Version} ({System.Runtime.InteropServices.RuntimeInformation.OSArchitecture})";
}

/// <summary>Finding and loading characters (a port of the Mac's Characters enum).</summary>
internal static class Characters
{
    public static string CurrentID => AppServices.Settings.GetString(Preferences.Key.CharacterID) is { Length: > 0 } id ? id : Preferences.Default.CharacterID;

    /// <summary>Makes a character the one on the notch (remembered as your default).</summary>
    public static void Select(string id) => AppServices.Settings.Set(Preferences.Key.CharacterID, id);

    public static bool Exists(string id) => CharacterIDs.IsSticker(id)
        ? AppServices.Stickers.Sticker(CharacterIDs.StickerID(id)) != null
        : AppServices.Library.Character(id) != null;

    public static string DisplayName(string id) => CharacterIDs.IsSticker(id)
        ? AppServices.Stickers.Sticker(CharacterIDs.StickerID(id))?.Name ?? "My Sticker"
        : AppServices.Library.Character(id)?.Name ?? "Spider";

    /// <summary>The character's pictures, ready for the notch, with the chosen sticker edge. Falls back to the spider.</summary>
    public static Sticker LoadSticker(string id, BorderStyle border)
    {
        var sticker = RawSticker(id) ?? RawSticker(Preferences.Default.CharacterID) ?? StickerArt.EmergencySticker();
        return StickerBorder.Apply(border, sticker);
    }

    private static Sticker? RawSticker(string id)
    {
        if (CharacterIDs.IsSticker(id))
        {
            var stickerID = CharacterIDs.StickerID(id);
            var info = AppServices.Stickers.Sticker(stickerID);
            if (info == null || StickerArt.Load(AppServices.Stickers.StickerPath(stickerID)) is not { } image) return null;
            if (info.IsPhoto) return StickerArt.Prepare(image, isPhoto: true); // a real face: never squashed
            return StickerArt.Prepare(image,
                                      LoadIfExists(AppServices.Stickers.FacePath(stickerID, "blink")),
                                      LoadIfExists(AppServices.Stickers.FacePath(stickerID, "happy")));
        }
        if (AppServices.Library.Character(id) is not { } character) return null;
        if (StickerArt.Load(character.ImagePath) is not { } strip) return null;
        var frames = StickerArt.SplitStrip(strip, Math.Max(character.Faces.Count, 1));
        BitmapSource? Frame(string name)
        {
            var index = character.Faces.ToList().IndexOf(name);
            return index >= 0 && index < frames.Count ? frames[index] : null;
        }
        var open = Frame("open") ?? frames.FirstOrDefault();
        return open == null ? null : StickerArt.Prepare(open, Frame("blink"), Frame("happy"));
    }

    private static BitmapSource? LoadIfExists(string path) => File.Exists(path) ? StickerArt.Load(path) : null;

    private static readonly Dictionary<string, BitmapSource> thumbnails = new();

    /// <summary>A small picture of the character for lists and grids.</summary>
    public static BitmapSource? Thumbnail(string id)
    {
        if (thumbnails.TryGetValue(id, out var cached)) return cached;
        BitmapSource? picture = null;
        if (CharacterIDs.IsSticker(id))
        {
            var path = AppServices.Stickers.StickerPath(CharacterIDs.StickerID(id));
            if (File.Exists(path)) picture = StickerArt.Load(path);
        }
        else if (AppServices.Library.Character(id) is { } character && StickerArt.Load(character.ImagePath) is { } strip)
        {
            picture = StickerArt.SplitStrip(strip, Math.Max(character.Faces.Count, 1)).FirstOrDefault();
        }
        if (picture == null) return null;
        var thumbnail = StickerArt.ScaledToMaxSide(picture, 180);
        thumbnails[id] = thumbnail;
        return thumbnail;
    }

    /// <summary>Forget cached thumbnails (after a sticker was edited or deleted).</summary>
    public static void ForgetThumbnail(string id) => thumbnails.Remove(id);
}
