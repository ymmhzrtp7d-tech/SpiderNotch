// MediaCenter.cs
// Gathers everything that's playing into one list of "media sessions" and
// picks the one to show (the Windows side of the Mac's MediaCenter).
//
// Windows already keeps this list for its own volume flyout: every app that
// shows up there (Spotify, Media Player, browsers playing YouTube or other
// videos, and most others) reports its title, artist, artwork, position and
// buttons through "Global System Media Transport Controls". SpiderNotch reads
// that list and sends your button presses back the same way.
//
// It never invents anything: if nothing reports media, there's no session,
// and the notch shows your character as usual.

using System.Windows;
using System.Windows.Media.Imaging;
using SpiderNotch.Core;
using SpiderNotch.Windows.Native;
using Windows.Media.Control;
using WinRtSession = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace SpiderNotch.Windows.Media;

/// <summary>One thing that's playing (or was playing recently).</summary>
internal sealed class MediaSession
{
    public string ID { get; init; } = "";
    public string AppName { get; set; } = "";
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Album { get; set; } = "";
    public BitmapSource? Artwork { get; set; }
    public BitmapSource? AppIcon { get; set; }
    public bool IsPlaying { get; set; }
    public TimeSpan Position { get; set; }
    public TimeSpan Duration { get; set; }
    /// <summary>When Position was measured (it moves on by itself while playing).</summary>
    public DateTime PositionUpdated { get; set; } = DateTime.UtcNow;
    public bool CanPlayPause { get; set; }
    public bool CanNext { get; set; }
    public bool CanPrevious { get; set; }
    public bool CanSeek { get; set; }
    /// <summary>The last time it was playing.</summary>
    public DateTime LastActive { get; set; } = DateTime.UtcNow;

    /// <summary>Where playback is right now.</summary>
    public TimeSpan CurrentPosition
    {
        get
        {
            if (!IsPlaying) return Position;
            var moved = Position + (DateTime.UtcNow - PositionUpdated);
            return Duration > TimeSpan.Zero && moved > Duration ? Duration : moved;
        }
    }
}

internal enum MediaCommand { PlayPause, Next, Previous }

internal sealed class MediaCenter
{
    public static MediaCenter Shared { get; } = new();

    /// <summary>How long a paused session stays in the island.</summary>
    private static readonly TimeSpan PausedLifetime = TimeSpan.FromMinutes(15);

    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private readonly Dictionary<string, MediaSession> sessions = new();
    private readonly Dictionary<string, WinRtSession> sources = new();
    private string? pinnedID;
    private bool started;

    /// <summary>Something changed (on the UI thread).</summary>
    public event Action? Changed;

    public IReadOnlyList<MediaSession> Sessions =>
        sessions.Values.Where(Showable).OrderByDescending(s => s.IsPlaying).ThenByDescending(s => s.LastActive).ToList();

    /// <summary>The one to show: the one you picked, else the playing one, else the most recent.</summary>
    public MediaSession? CurrentSession
    {
        get
        {
            var list = Sessions;
            if (pinnedID != null && list.FirstOrDefault(s => s.ID == pinnedID) is { } pinned) return pinned;
            return list.FirstOrDefault();
        }
    }

    public bool HasSomethingToShow => Sessions.Count > 0;

    private static bool Showable(MediaSession session) =>
        !string.IsNullOrWhiteSpace(session.Title) && (session.IsPlaying || DateTime.UtcNow - session.LastActive < PausedLifetime);

    /// <summary>You picked one of several things playing (null: back to automatic).</summary>
    public void Pin(string? id)
    {
        pinnedID = id;
        Changed?.Invoke();
    }

    public async void Start()
    {
        if (started) return;
        started = true;
        try
        {
            manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            manager.SessionsChanged += (_, _) => OnUI(SyncSessions);
            manager.CurrentSessionChanged += (_, _) => OnUI(SyncSessions);
            SyncSessions();
        }
        catch (Exception error)
        {
            // Very old Windows 10, or media controls turned off: no Now Playing.
            Log.Write($"Now Playing unavailable: {error.Message}");
        }
    }

    public void Stop()
    {
        started = false;
        manager = null;
        sources.Clear();
        sessions.Clear();
    }

    private static void OnUI(Action action) => Application.Current?.Dispatcher.BeginInvoke(action);

    private void SyncSessions()
    {
        if (manager == null) return;
        IReadOnlyList<WinRtSession> current;
        try
        {
            current = manager.GetSessions();
        }
        catch (Exception error)
        {
            Log.Write($"Couldn't list media: {error.Message}");
            return;
        }
        var ids = new HashSet<string>();
        foreach (var source in current)
        {
            var id = source.SourceAppUserModelId ?? "";
            if (id.Length == 0 || !ids.Add(id)) continue;
            if (!sources.ContainsKey(id))
            {
                sources[id] = source;
                sessions[id] = new MediaSession { ID = id, AppName = AppNames.Friendly(id), AppIcon = AppNames.Icon(id) };
                source.MediaPropertiesChanged += (s, args) => OnUI(() => _ = ReadPropertiesAsync(id, s));
                source.PlaybackInfoChanged += (s, args) => OnUI(() => ReadPlayback(id, s));
                source.TimelinePropertiesChanged += (s, args) => OnUI(() => ReadTimeline(id, s));
                _ = ReadPropertiesAsync(id, source);
                ReadPlayback(id, source);
                ReadTimeline(id, source);
            }
        }
        foreach (var gone in sources.Keys.Where(id => !ids.Contains(id)).ToList())
        {
            sources.Remove(gone);
            sessions.Remove(gone);
            if (pinnedID == gone) pinnedID = null;
        }
        Changed?.Invoke();
    }

    private async Task ReadPropertiesAsync(string id, WinRtSession source)
    {
        try
        {
            var properties = await source.TryGetMediaPropertiesAsync();
            if (!sessions.TryGetValue(id, out var session) || properties == null) return;
            var newTitle = properties.Title ?? "";
            var changedTrack = newTitle != session.Title;
            session.Title = newTitle;
            session.Artist = properties.Artist is { Length: > 0 } artist ? artist : properties.AlbumArtist ?? "";
            session.Album = properties.AlbumTitle ?? "";
            if (changedTrack || session.Artwork == null)
            {
                session.Artwork = properties.Thumbnail == null ? null : await LoadArtworkAsync(properties.Thumbnail);
            }
            Changed?.Invoke();
        }
        catch (Exception error)
        {
            Log.Write($"Couldn't read media details: {error.Message}");
        }
    }

    private static async Task<BitmapSource?> LoadArtworkAsync(global::Windows.Storage.Streams.IRandomAccessStreamReference reference)
    {
        try
        {
            using var stream = await reference.OpenReadAsync();
            using var managed = stream.AsStreamForRead();
            var memory = new MemoryStream();
            await managed.CopyToAsync(memory);
            memory.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 256;
            image.StreamSource = memory;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    private void ReadPlayback(string id, WinRtSession source)
    {
        try
        {
            if (!sessions.TryGetValue(id, out var session)) return;
            var info = source.GetPlaybackInfo();
            var playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            if (playing != session.IsPlaying)
            {
                // Keep the position right across play/pause.
                session.Position = session.CurrentPosition;
                session.PositionUpdated = DateTime.UtcNow;
            }
            session.IsPlaying = playing;
            if (playing) session.LastActive = DateTime.UtcNow;
            var controls = info.Controls;
            session.CanPlayPause = controls.IsPlayPauseToggleEnabled || controls.IsPlayEnabled || controls.IsPauseEnabled;
            session.CanNext = controls.IsNextEnabled;
            session.CanPrevious = controls.IsPreviousEnabled;
            session.CanSeek = controls.IsPlaybackPositionEnabled;
            Changed?.Invoke();
        }
        catch (Exception error)
        {
            Log.Write($"Couldn't read playback state: {error.Message}");
        }
    }

    private void ReadTimeline(string id, WinRtSession source)
    {
        try
        {
            if (!sessions.TryGetValue(id, out var session)) return;
            var timeline = source.GetTimelineProperties();
            session.Duration = timeline.EndTime - timeline.StartTime;
            session.Position = timeline.Position - timeline.StartTime;
            var updated = timeline.LastUpdatedTime.UtcDateTime;
            session.PositionUpdated = updated > DateTime.UtcNow.AddYears(-1) && updated <= DateTime.UtcNow ? updated : DateTime.UtcNow;
            Changed?.Invoke();
        }
        catch (Exception error)
        {
            Log.Write($"Couldn't read the media's time: {error.Message}");
        }
    }

    // MARK: - Buttons

    public async void Perform(MediaCommand command, MediaSession session)
    {
        if (!sources.TryGetValue(session.ID, out var source)) return;
        try
        {
            switch (command)
            {
                case MediaCommand.PlayPause:
                    // Show the change straight away; Windows confirms a moment later.
                    session.Position = session.CurrentPosition;
                    session.PositionUpdated = DateTime.UtcNow;
                    session.IsPlaying = !session.IsPlaying;
                    Changed?.Invoke();
                    await source.TryTogglePlayPauseAsync();
                    break;
                case MediaCommand.Next:
                    await source.TrySkipNextAsync();
                    break;
                case MediaCommand.Previous:
                    await source.TrySkipPreviousAsync();
                    break;
            }
        }
        catch (Exception error)
        {
            Log.Write($"Media button failed: {error.Message}");
        }
    }

    public async void Seek(MediaSession session, TimeSpan position)
    {
        if (!sources.TryGetValue(session.ID, out var source)) return;
        session.Position = position;
        session.PositionUpdated = DateTime.UtcNow;
        Changed?.Invoke();
        try
        {
            await source.TryChangePlaybackPositionAsync(position.Ticks);
        }
        catch (Exception error)
        {
            Log.Write($"Couldn't jump in the media: {error.Message}");
        }
    }

    /// <summary>Brings the app (or browser) that's playing to the front.</summary>
    public void OpenSource(MediaSession session) => AppNames.Activate(session.ID);
}

/// <summary>Names and icons for the apps behind media sessions ("Spotify.exe", "Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic").</summary>
internal static class AppNames
{
    private static readonly Dictionary<string, string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = "Chrome",
        ["msedge"] = "Microsoft Edge",
        ["firefox"] = "Firefox",
        ["opera"] = "Opera",
        ["brave"] = "Brave",
        ["vivaldi"] = "Vivaldi",
        ["spotify"] = "Spotify",
        ["vlc"] = "VLC",
        ["Microsoft.ZuneMusic"] = "Media Player",
        ["Microsoft.ZuneVideo"] = "Films & TV",
        ["AppleInc.AppleMusicWin"] = "Apple Music",
        ["AppleInc.iTunes"] = "iTunes",
        ["SpotifyAB.SpotifyMusic"] = "Spotify",
    };

    /// <summary>"Spotify.exe" → "spotify"; "Microsoft.ZuneMusic_8wekyb3d8bbwe!App" → "Microsoft.ZuneMusic".</summary>
    private static string Key(string id)
    {
        var name = id;
        if (name.Contains('!')) name = name[..name.IndexOf('!')];
        if (name.Contains('_')) name = name[..name.IndexOf('_')];
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        var slash = name.LastIndexOfAny(new[] { '\\', '/' });
        return slash >= 0 ? name[(slash + 1)..] : name;
    }

    public static string Friendly(string id)
    {
        var key = Key(id);
        if (Known.TryGetValue(key, out var known)) return known;
        var process = FindProcess(key);
        try
        {
            var description = process?.MainModule?.FileVersionInfo.FileDescription;
            if (!string.IsNullOrWhiteSpace(description)) return description!;
        }
        catch
        {
            // Not allowed to look inside that app: use its file name.
        }
        var lastDot = key.LastIndexOf('.');
        var plain = lastDot >= 0 && lastDot < key.Length - 1 ? key[(lastDot + 1)..] : key;
        return plain.Length > 0 ? char.ToUpperInvariant(plain[0]) + plain[1..] : "Media";
    }

    public static BitmapSource? Icon(string id)
    {
        var process = FindProcess(Key(id));
        if (process == null) return null;
        try
        {
            var path = Win32.ProcessPath((uint)process.Id);
            return path == null ? null : Island.AppIcons.ForFile(path);
        }
        catch
        {
            return null;
        }
    }

    private static System.Diagnostics.Process? FindProcess(string key)
    {
        try
        {
            return System.Diagnostics.Process.GetProcessesByName(key).FirstOrDefault(p => p.MainWindowHandle != IntPtr.Zero)
                   ?? System.Diagnostics.Process.GetProcessesByName(key).FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Brings the app's window forward (desktop apps), or opens the Store app.</summary>
    public static void Activate(string id)
    {
        var process = FindProcess(Key(id));
        if (process != null && process.MainWindowHandle != IntPtr.Zero)
        {
            Win32.BringToFront(process.MainWindowHandle);
            return;
        }
        if (id.Contains('!'))
        {
            try
            {
                System.Diagnostics.Process.Start("explorer.exe", $"shell:AppsFolder\\{id}");
            }
            catch (Exception error)
            {
                Log.Write($"Couldn't open {id}: {error.Message}");
            }
        }
    }
}
