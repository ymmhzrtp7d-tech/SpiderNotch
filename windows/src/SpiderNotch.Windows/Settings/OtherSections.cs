// OtherSections.cs
// Settings → Now Playing, Cocoon, General, Updates and About (the Windows side
// of the Mac's SettingsSections, CocoonSettings, SettingsWindow's General and
// AboutSections).

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SpiderNotch.Core;
using SpiderNotch.Windows.Media;
using SpiderNotch.Windows.Native;
using SpiderNotch.Windows.Updates;

namespace SpiderNotch.Windows.Settings;

internal static class OtherSections
{
    private static SettingsStore Store => AppServices.Settings;

    // MARK: - Now Playing

    public static void NowPlaying(StackPanel page)
    {
        page.Children.Add(UI.Title("Now Playing"));
        page.Children.Add(UI.Subtitle("When music or a video is playing, pointing at the top of the screen opens the island with what's playing and its controls."));
        page.Children.Add(UI.Card(
            UI.Toggle("Show what's playing in the island", Preferences.Key.NowPlaying),
            UI.Note("Click your character to open the app switcher; click the song or video to jump to the app that's playing it.")));

        page.Children.Add(UI.Heading("What SpiderNotch can see"));
        var sessions = MediaCenter.Shared.Sessions;
        if (sessions.Count == 0)
        {
            page.Children.Add(UI.Card(UI.Note("Nothing is playing right now. Start a song or a video and open this page again.")));
        }
        else
        {
            page.Children.Add(UI.Card(sessions.Select(session => (UIElement)UI.Row(
                string.IsNullOrEmpty(session.Title) ? session.AppName : session.Title,
                new TextBlock { Text = session.IsPlaying ? "Playing" : "Paused", Opacity = 0.7 },
                string.IsNullOrEmpty(session.Artist) ? session.AppName : $"{session.Artist} · {session.AppName}")).ToArray()));
        }

        page.Children.Add(UI.Heading("Which apps work"));
        page.Children.Add(UI.Card(UI.Note(
            "SpiderNotch shows whatever Windows shows in its own media controls (the box that appears when you press a volume key): "
            + "Spotify, Media Player, Groove, VLC and most music apps, and YouTube or other sites playing in Edge, Chrome, Firefox, Brave or Opera. "
            + "No permissions are needed. If an app doesn't show up here, it doesn't share what it's playing with Windows.", 0.8)));
    }

    // MARK: - Cocoon

    public static void Cocoon(StackPanel page, SettingsWindow window)
    {
        page.Children.Add(UI.Title("Cocoon"));
        page.Children.Add(UI.Subtitle("Keep files handy in the island at the top of your screen. Drag them in, pin the ones you use often, open and share them."));
        page.Children.Add(UI.Card(
            UI.Toggle("Use the Cocoon", Preferences.Key.CocoonEnabled),
            UI.Toggle("Open it when I point at the top of the screen", Preferences.Key.CocoonOpenOnHover),
            UI.Note("Drag files from File Explorer to the top of the screen: drop them on Keep (Recent), Pin (stays for good) or Share. You can also choose Open Cocoon from the tray menu.")));

        page.Children.Add(UI.Heading("Recent files"));
        var options = new (double Hours, string Title)[] { (1, "1 hour"), (24, "1 day"), (168, "1 week"), (0, "Until I clear them") };
        var combo = new ComboBox { MinWidth = 200 };
        foreach (var option in options) combo.Items.Add(option.Title);
        var hours = Store.GetDouble(Preferences.Key.CocoonRecentHours);
        var index = Array.FindIndex(options, o => Math.Abs(o.Hours - hours) < 0.01);
        combo.SelectedIndex = index >= 0 ? index : 1;
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0) Store.Set(Preferences.Key.CocoonRecentHours, options[combo.SelectedIndex].Hours);
        };
        page.Children.Add(UI.Card(
            UI.Row("Keep recent files for", combo),
            UI.Note("Pinned files stay until you unpin or remove them. Removing a file from the Cocoon never deletes or moves the file itself."),
            UI.Buttons(
                UI.Button("Open Cocoon", AppServices.PostCocoon),
                UI.Button("Clear Recent", () => AppServices.Cocoon.ClearRecent()),
                UI.Button("Remove All…", () =>
                {
                    if (Dialogs.Confirm(window, "Remove everything from the Cocoon?",
                                        "Everything leaves the Cocoon, pinned files too. The files themselves stay where they are."))
                    {
                        AppServices.Cocoon.Remove(AppServices.Cocoon.Items.Select(i => i.ID).ToList());
                    }
                }))));

        page.Children.Add(UI.Heading("Downloads"));
        page.Children.Add(UI.Card(
            UI.Toggle("Show my newest downloads in the Cocoon", Preferences.Key.CocoonShowDownloads),
            UI.Note("Adds a Downloads filter with the 6 newest files in your Downloads folder. Nothing is sent anywhere.")));

        page.Children.Add(UI.Heading("Tips"));
        page.Children.Add(UI.Card(UI.Note(
            "• Click a file for its actions; Ctrl-click or Shift-click to pick several.\n"
            + "• Double-click opens it. Delete takes it out of the Cocoon.\n"
            + "• Drag a file out of the Cocoon into any app.\n"
            + "• The pin at the top right keeps the island open while you work.", 0.8)));
    }

    // MARK: - General

    public static void General(StackPanel page, SettingsWindow window)
    {
        page.Children.Add(UI.Title("General"));
        page.Children.Add(UI.Subtitle("SpiderNotch lives in the system tray and waits at the top of your screen."));
        page.Children.Add(UI.Card(
            UI.Toggle("Enable SpiderNotch", Preferences.Key.Enabled, "Off: nothing appears at the top of the screen until you turn it back on (also in the tray menu)."),
            UI.Toggle("Launch at login", Preferences.Key.LaunchAtLogin, "Starts quietly in the tray when you sign in to Windows."),
            UI.Row("Test the character at the top of your screen", UI.Button("Test Drop", () => AppServices.PostDemo(Characters.CurrentID)))));

        // Where the pretend notch sits (Windows only: there's no real notch to hang from).
        page.Children.Add(UI.Heading("Where it appears"));
        var monitors = Monitors.All();
        var monitorOptions = new List<(string Value, string Title)> { ("primary", "Main display") };
        monitorOptions.AddRange(monitors.Select(m => (m.DeviceName, m.Title)));
        page.Children.Add(UI.Card(
            UI.Choice("Display", Preferences.Key.IslandMonitor, monitorOptions, "Where the character and the island live."),
            UI.Segmented("Place along the top edge",
                         Enum.GetValues<StickerPosition>().Select(p => (p, Names.Title(p))).ToList(),
                         () => Names.Parse(Store.GetString(Preferences.Key.IslandPosition), StickerPosition.Center),
                         p => Store.Set(Preferences.Key.IslandPosition, Names.Of(p))),
            UI.Slider("Fine-tune", Preferences.Key.IslandOffsetX, -400, 400, v => $"{Math.Round(v):+0;-0;0}", "Moves it further left or right."),
            UI.Toggle("Show a small marker at the top of the screen", Preferences.Key.ShowHandle, "A slim pill that shows where to point.")));

        page.Children.Add(UI.Heading("Reset"));
        page.Children.Add(UI.Card(
            UI.Row("Reset customization", UI.Button("Reset to Defaults…", () =>
            {
                if (!Dialogs.Confirm(window, "Reset customization?",
                                     "Character style, Liquid Glass, island size and where it appears go back to their defaults. Your characters, stickers and Cocoon files are kept.")) return;
                Preferences.ResetCustomization(Store);
                window.Reload();
            }), "Character style, Liquid Glass, island size and place go back to their defaults. Your characters, stickers and Cocoon files are kept.")));

        page.Children.Add(UI.Heading("Your files"));
        page.Children.Add(UI.Card(
            UI.Row("Settings, stickers and the Cocoon", UI.Button("Open Folder", () => CharacterSections.OpenFolder(AppServices.SupportFolder)), AppServices.SupportFolder),
            UI.Row("Log (for troubleshooting)", UI.Button("Open Folder", () => CharacterSections.OpenFolder(AppServices.LocalFolder)), AppServices.LocalFolder),
            UI.Row("Quit SpiderNotch", UI.Button("Quit", () => App.Current.Quit()))));
    }

    // MARK: - Updates

    public static void Updates(StackPanel page, Action<Action> addCleanup)
    {
        var updates = App.Current.Updates;
        page.Children.Add(UI.Title("Updates"));
        page.Children.Add(UI.Subtitle("SpiderNotch is actively developed. New versions are published on GitHub and installed with one click."));

        var status = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        var detail = UI.Note("");
        var progress = new ProgressBar { Height = 6, Minimum = 0, Maximum = 100, Margin = new Thickness(0, 8, 0, 4), Visibility = Visibility.Collapsed };
        var install = UI.Button("Update Now", () => _ = updates.InstallAsync(), accent: true);
        var check = UI.Button("Check for Updates", () => _ = updates.CheckAsync(userInitiated: true));
        var download = UI.Button("Download Page", () => AppServices.Open(AppServices.Links.ReleasesUrl));
        var statusPanel = new StackPanel { Margin = new Thickness(0, 6, 0, 6) };
        statusPanel.Children.Add(new TextBlock { Text = $"You have SpiderNotch {AppInfo.Version}", Opacity = 0.7, Margin = new Thickness(0, 0, 0, 4) });
        statusPanel.Children.Add(status);
        statusPanel.Children.Add(detail);
        statusPanel.Children.Add(progress);
        statusPanel.Children.Add(UI.Buttons(install, check, download));
        page.Children.Add(UI.Card(statusPanel));

        page.Children.Add(UI.Heading("Preferences"));
        page.Children.Add(UI.Card(
            UI.Toggle("Check for updates automatically", Preferences.Key.AutoCheckUpdates, "Every few hours, in the background."),
            UI.Toggle("Notify me when an update is available", Preferences.Key.UpdateNotify, "A small notification from the tray, once per version."),
            UI.Toggle("Get beta versions", Preferences.Key.BetaUpdates, "Try new features early. Betas may have rough edges.", on =>
            {
                updates.ChannelChanged();
                _ = updates.CheckAsync(userInitiated: true);
            }),
            UI.Note("Your settings, stickers and Cocoon files are kept when SpiderNotch updates. Updates come only from SpiderNotch's GitHub releases.")));

        page.Children.Add(UI.Heading("Release history"));
        var history = new StackPanel();
        page.Children.Add(UI.Card(history));
        page.Children.Add(UI.Buttons(
            UI.Button("All Downloads on GitHub", () => AppServices.Open(AppServices.Links.ReleasesUrl)),
            UI.Button("Full Changelog", () => AppServices.Open(AppServices.Links.ChangelogUrl))));

        void Refresh()
        {
            var (title, text) = updates.State switch
            {
                UpdateState.Checking => ("Checking for updates…", ""),
                UpdateState.UpToDate => ("SpiderNotch is up to date.", ""),
                UpdateState.Available => ($"SpiderNotch {updates.AvailableVersion} is available.",
                                          ReleaseNotes.Label(ReleaseNotes.Kind(AppInfo.Version, updates.AvailableVersion ?? AppInfo.Version)) + ". It downloads, then SpiderNotch restarts."),
                UpdateState.Downloading => ($"Downloading SpiderNotch {updates.AvailableVersion}… {updates.DownloadProgress} %", ""),
                UpdateState.Ready => ("Restarting into the new version…", ""),
                UpdateState.Failed => ("Something went wrong.", updates.ErrorMessage ?? ""),
                UpdateState.Unavailable => ("This copy can't update itself.", updates.ErrorMessage ?? ""),
                _ => ("Check for a newer version any time.", ""),
            };
            status.Text = title;
            detail.Text = text;
            detail.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            progress.Visibility = updates.State == UpdateState.Downloading ? Visibility.Visible : Visibility.Collapsed;
            progress.Value = updates.DownloadProgress;
            install.Visibility = updates.State == UpdateState.Available ? Visibility.Visible : Visibility.Collapsed;
            download.Visibility = updates.State == UpdateState.Unavailable ? Visibility.Visible : Visibility.Collapsed;
            check.IsEnabled = updates.State is not (UpdateState.Checking or UpdateState.Downloading or UpdateState.Ready);

            history.Children.Clear();
            if (updates.Releases.Count == 0)
            {
                history.Children.Add(UI.Note("Loading from GitHub…"));
                return;
            }
            foreach (var release in updates.Releases.Take(8)) history.Children.Add(ReleaseRow(release));
        }

        updates.Changed += Refresh;
        addCleanup(() => updates.Changed -= Refresh);
        Refresh();
        if (updates.Releases.Count == 0) _ = updates.LoadReleasesAsync();
    }

    private static UIElement ReleaseRow(ReleaseInfo release)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
        var title = new WrapPanel();
        title.Children.Add(new TextBlock { Text = release.Title, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 8, 0) });
        if (release.Date is { } date) title.Children.Add(new TextBlock { Text = date.ToLocalTime().ToString("d MMMM yyyy"), Opacity = 0.6, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 8, 0) });
        if (ReleaseNotes.Compare(release.Version, AppInfo.Version) == 0) title.Children.Add(Badge("Installed"));
        if (release.IsPrerelease) title.Children.Add(Badge("Beta"));
        panel.Children.Add(title);
        var highlights = release.Highlights;
        if (highlights.Count == 0) panel.Children.Add(UI.Note("Bug fixes and improvements."));
        foreach (var line in highlights.Take(6)) panel.Children.Add(UI.Note("• " + line, 0.8));
        if (release.Url is { } url) panel.Children.Add(UI.Link("Open on GitHub", url));
        return panel;
    }

    private static Border Badge(string text) => new()
    {
        CornerRadius = new CornerRadius(4),
        Padding = new Thickness(6, 1, 6, 1),
        Margin = new Thickness(0, 0, 6, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Background = new SolidColorBrush(Color.FromArgb(40, 128, 128, 128)),
        Child = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold },
    };

    // MARK: - About

    public static void About(StackPanel page)
    {
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        try
        {
            var icon = new Image { Width = 72, Height = 72, Margin = new Thickness(0, 0, 18, 0), Source = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/SpiderNotch.ico")) };
            header.Children.Add(icon);
        }
        catch
        {
            // No icon: just the text.
        }
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = AppInfo.Name, FontSize = 26, FontWeight = FontWeights.SemiBold });
        text.Children.Add(UI.Note($"Version {AppInfo.Version} · {AppInfo.SystemDescription}"));
        text.Children.Add(UI.Note("A cute character that lives at the top of your screen. Free and open source (MIT licence)."));
        header.Children.Add(text);
        page.Children.Add(header);

        var links = AppServices.Links;
        page.Children.Add(UI.Heading("Project"));
        page.Children.Add(UI.Card(
            UI.Link("Source code on GitHub", links.RepositoryUrl),
            UI.Link("Report a bug", links.BugReportUrl(AppInfo.Version, AppInfo.SystemDescription)),
            UI.Link("Request a feature", links.FeatureRequestUrl),
            UI.Link("Help and troubleshooting", links.HelpUrl)));

        page.Children.Add(UI.Heading("Privacy"));
        page.Children.Add(UI.Card(
            UI.Note($"No account, no ads, no analytics. Your photos and stickers stay on this PC in {AppServices.SupportFolder}. "
                    + "Update checks contact GitHub, which sees your IP address and the file requested; nothing else is sent.", 0.8),
            UI.Link("Privacy policy", links.PrivacyUrl)));

        page.Children.Add(UI.Heading("Credits"));
        page.Children.Add(UI.Card(
            UI.Note("Made by Huang with Claude. Updates by Velopack (MIT).", 0.8),
            UI.Link("Licence", links.LicenseUrl)));
    }
}
