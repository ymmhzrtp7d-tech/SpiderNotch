// NowPlayingView.cs
// The Now Playing content of the island (the Windows side of the Mac's
// NowPlayingView): artwork (or the video thumbnail), title, artist or channel,
// the app it's playing in, a progress bar you can drag, the time,
// previous / play-pause / next, the volume, and little app icons to switch
// between several things that are playing.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SpiderNotch.Core;
using SpiderNotch.Windows.Media;

namespace SpiderNotch.Windows.Island;

internal sealed class NowPlayingView : Grid
{
    public static readonly SizeD ContentSize = ContentSizes.NowPlaying;

    private readonly Border artwork = new() { Width = 104, Height = 104, CornerRadius = new CornerRadius(16), ClipToBounds = true, Cursor = Cursors.Hand };
    private readonly Image artworkImage = new() { Stretch = Stretch.UniformToFill };
    private readonly Image appIcon = new() { Width = 14, Height = 14, Margin = new Thickness(0, 0, 5, 0) };
    private readonly TextBlock appName = IslandStyle.Label("", 11, IslandStyle.Secondary);
    private readonly StackPanel sessionPicker = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly TextBlock title = IslandStyle.Label("", 15, IslandStyle.White, FontWeights.SemiBold);
    private readonly TextBlock artist = IslandStyle.Label("", 12, IslandStyle.Secondary);
    private readonly IslandSlider progress = new();
    private readonly TextBlock elapsed = IslandStyle.Label("0:00", 10, IslandStyle.Tertiary);
    private readonly TextBlock remaining = IslandStyle.Label("", 10, IslandStyle.Tertiary);
    private readonly IslandButton previous = IslandStyle.RoundButton(IslandStyle.GlyphPrevious, 30, 13, "Previous", filled: false);
    private readonly IslandButton playPause = IslandStyle.RoundButton(IslandStyle.GlyphPlay, 36, 16, "Play or pause");
    private readonly IslandButton next = IslandStyle.RoundButton(IslandStyle.GlyphNext, 30, 13, "Next", filled: false);
    private readonly TextBlock volumeIcon = IslandStyle.Glyph(IslandStyle.GlyphVolume, 13, IslandStyle.Secondary);
    private readonly IslandSlider volume = new() { Width = 96 };
    private readonly DispatcherTimer ticker = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private MediaSession? session;
    private bool seeking;
    private DateTime volumeChangedAt = DateTime.MinValue;

    public event Action<MediaSession>? OpenSource;
    public event Action<MediaCommand, MediaSession>? Command;
    public event Action<MediaSession, TimeSpan>? Seek;
    public event Action<string>? PickSession;
    /// <summary>You started (true) or stopped (false) dragging a slider: the island stays open meanwhile.</summary>
    public event Action<bool>? Interaction;

    public NowPlayingView()
    {
        Width = ContentSize.Width;
        Height = ContentSize.Height;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        ColumnDefinitions.Add(new ColumnDefinition());

        RenderOptions.SetBitmapScalingMode(artworkImage, BitmapScalingMode.HighQuality);
        artwork.Child = artworkImage;
        artwork.Background = IslandStyle.Fill;
        artwork.VerticalAlignment = VerticalAlignment.Center;
        artwork.ToolTip = "Go to where it's playing";
        artwork.MouseLeftButtonUp += (_, _) =>
        {
            if (session != null) OpenSource?.Invoke(session);
        };
        SetColumn(artwork, 0);
        Children.Add(artwork);

        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        SetColumn(column, 2);
        Children.Add(column);

        var appRow = new DockPanel { Height = 18, LastChildFill = true };
        DockPanel.SetDock(sessionPicker, Dock.Right);
        appRow.Children.Add(sessionPicker);
        var appLabel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        appLabel.Children.Add(appIcon);
        appLabel.Children.Add(appName);
        appRow.Children.Add(appLabel);
        column.Children.Add(appRow);

        title.Margin = new Thickness(0, 2, 0, 0);
        title.Cursor = Cursors.Hand;
        title.MouseLeftButtonUp += (_, _) =>
        {
            if (session != null) OpenSource?.Invoke(session);
        };
        column.Children.Add(title);
        column.Children.Add(artist);

        progress.Margin = new Thickness(0, 6, 0, 0);
        progress.Interaction += active =>
        {
            seeking = active;
            Interaction?.Invoke(active);
        };
        progress.ValueChanging += value => ShowTimes(TimeSpan.FromSeconds(value * (session?.Duration.TotalSeconds ?? 0)));
        progress.ValueCommitted += value =>
        {
            if (session is { CanSeek: true } current && current.Duration > TimeSpan.Zero)
            {
                Seek?.Invoke(current, TimeSpan.FromSeconds(value * current.Duration.TotalSeconds));
            }
        };
        column.Children.Add(progress);

        var times = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(remaining, Dock.Right);
        times.Children.Add(remaining);
        times.Children.Add(elapsed);
        column.Children.Add(times);

        var controls = new DockPanel { Margin = new Thickness(0, 2, 0, 0), LastChildFill = false };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var button in new[] { previous, playPause, next })
        {
            button.Margin = new Thickness(0, 0, 6, 0);
            button.VerticalAlignment = VerticalAlignment.Center;
            buttons.Children.Add(button);
        }
        controls.Children.Add(buttons);
        var volumeRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        volumeIcon.Margin = new Thickness(0, 0, 6, 0);
        volumeRow.Children.Add(volumeIcon);
        volumeRow.Children.Add(volume);
        DockPanel.SetDock(volumeRow, Dock.Right);
        controls.Children.Add(volumeRow);
        column.Children.Add(controls);

        previous.Pressed += () => Send(MediaCommand.Previous);
        playPause.Pressed += () => Send(MediaCommand.PlayPause);
        next.Pressed += () => Send(MediaCommand.Next);
        volume.Interaction += active => Interaction?.Invoke(active);
        volume.ValueChanging += value =>
        {
            volumeChangedAt = DateTime.UtcNow;
            SystemVolume.Level = value;
            UpdateVolumeIcon(value);
        };
        ticker.Tick += (_, _) => Tick();
    }

    private void Send(MediaCommand command)
    {
        if (session != null) Command?.Invoke(command, session);
        Later.Run(0.05, () => Show(session, null));
    }

    public void StartTicking()
    {
        Tick();
        ticker.Start();
    }

    public void StopTicking() => ticker.Stop();

    private void Tick()
    {
        if (session != null && !seeking) ShowPosition(session);
        // Follow volume changes made elsewhere (keyboard keys), unless you're dragging it.
        if (!volume.IsDragging && (DateTime.UtcNow - volumeChangedAt).TotalSeconds > 1 && SystemVolume.Level is { } level)
        {
            volume.Value = level;
            UpdateVolumeIcon(SystemVolume.IsMuted ? 0 : level);
        }
    }

    /// <summary>Shows a session (and the others playing, for the little switcher).</summary>
    public void Show(MediaSession? current, IReadOnlyList<MediaSession>? all)
    {
        session = current;
        if (current == null) return;
        artworkImage.Source = current.Artwork ?? current.AppIcon;
        artworkImage.Stretch = current.Artwork != null ? Stretch.UniformToFill : Stretch.None;
        appIcon.Source = current.AppIcon;
        appIcon.Visibility = current.AppIcon == null ? Visibility.Collapsed : Visibility.Visible;
        appName.Text = current.AppName;
        title.Text = current.Title;
        artist.Text = string.IsNullOrWhiteSpace(current.Artist) ? current.Album : current.Artist;
        playPause.SetGlyph(current.IsPlaying ? IslandStyle.GlyphPause : IslandStyle.GlyphPlay);
        playPause.Active = current.CanPlayPause;
        previous.Active = current.CanPrevious;
        next.Active = current.CanNext;
        progress.IsEnabled = current.CanSeek && current.Duration > TimeSpan.Zero;
        if (!seeking) ShowPosition(current);
        if (all != null) ShowSessions(all, current);
    }

    private void ShowSessions(IReadOnlyList<MediaSession> all, MediaSession current)
    {
        sessionPicker.Children.Clear();
        if (all.Count < 2) return;
        foreach (var other in all.Take(5))
        {
            var chosen = other.ID == current.ID;
            UIElement face = other.AppIcon != null
                ? new Image { Source = other.AppIcon, Width = 14, Height = 14 }
                : IslandStyle.Label(other.AppName.Length > 0 ? other.AppName[..1] : "?", 10, IslandStyle.White, FontWeights.Bold);
            var button = new IslandButton(chosen)
            {
                Width = 22,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                Margin = new Thickness(3, 0, 0, 0),
                Child = face,
                ToolTip = $"{other.AppName}: {other.Title}",
                Opacity = chosen ? 1 : 0.6,
            };
            var id = other.ID;
            button.Pressed += () => PickSession?.Invoke(id);
            sessionPicker.Children.Add(button);
        }
    }

    private void ShowPosition(MediaSession current)
    {
        var duration = current.Duration;
        var position = current.CurrentPosition;
        progress.Value = duration > TimeSpan.Zero ? position.TotalSeconds / duration.TotalSeconds : 0;
        ShowTimes(position);
    }

    private void ShowTimes(TimeSpan position)
    {
        var duration = session?.Duration ?? TimeSpan.Zero;
        elapsed.Text = Format(position);
        remaining.Text = duration > TimeSpan.Zero ? "-" + Format(duration - position) : (session?.IsPlaying == true ? "Live" : "");
    }

    private static string Format(TimeSpan time)
    {
        if (time < TimeSpan.Zero) time = TimeSpan.Zero;
        return time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes}:{time.Seconds:00}";
    }

    private void UpdateVolumeIcon(double level) => volumeIcon.Text = level <= 0.001 ? IslandStyle.GlyphMute : IslandStyle.GlyphVolume;
}
