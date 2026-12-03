// UpdateService.cs
// Keeps SpiderNotch up to date (the Windows side of the Mac's Sparkle updater
// and Update Center). Velopack checks the GitHub Releases page for a newer
// "win" package, downloads only what changed, and restarts into the new
// version. Nothing needs admin rights: the app lives in your user folder.
//
// The release notes shown in Settings → Updates come straight from GitHub,
// the same releases the Mac app reads.

using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using SpiderNotch.Core;
using Velopack;
using Velopack.Sources;

namespace SpiderNotch.Windows.Updates;

internal enum UpdateState { Idle, Checking, UpToDate, Available, Downloading, Ready, Failed, Unavailable }

internal sealed class UpdateService
{
    private static readonly TimeSpan CheckEvery = TimeSpan.FromHours(6);
    private DispatcherTimer? timer;
    private UpdateManager? manager;
    private UpdateInfo? pending;
    private bool busy;

    public UpdateState State { get; private set; } = UpdateState.Idle;
    /// <summary>The newer version that's available ("1.7.0"), if any.</summary>
    public string? AvailableVersion { get; private set; }
    public int DownloadProgress { get; private set; }
    public string? ErrorMessage { get; private set; }
    public IReadOnlyList<ReleaseInfo> Releases { get; private set; } = Array.Empty<ReleaseInfo>();

    /// <summary>Something above changed (on the UI thread).</summary>
    public event Action? Changed;

    /// <summary>True when this copy was installed with Setup (and so can update itself).</summary>
    public bool CanUpdate => Manager()?.IsInstalled == true;

    public void Start()
    {
        timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
        timer.Tick += (_, _) => CheckIfDue();
        timer.Start();
        // A first look shortly after starting (not right away: let the app settle).
        var first = new DispatcherTimer { Interval = TimeSpan.FromSeconds(25) };
        first.Tick += (_, _) =>
        {
            first.Stop();
            CheckIfDue();
        };
        first.Start();
    }

    public void Stop() => timer?.Stop();

    private UpdateManager? Manager()
    {
        if (manager != null) return manager;
        try
        {
            var beta = AppServices.Settings.GetBool(Preferences.Key.BetaUpdates);
            manager = new UpdateManager(new GithubSource(AppServices.Links.RepositoryUrl, null, beta, null), new UpdateOptions());
        }
        catch (Exception error)
        {
            Log.Write($"Updates unavailable: {error.Message}");
        }
        return manager;
    }

    /// <summary>The beta setting changed: look again with the new choice.</summary>
    public void ChannelChanged()
    {
        manager = null;
        pending = null;
        AvailableVersion = null;
        SetState(UpdateState.Idle);
    }

    private void CheckIfDue()
    {
        var settings = AppServices.Settings;
        if (!settings.GetBool(Preferences.Key.AutoCheckUpdates)) return;
        var last = settings.GetNumberOrNull(Preferences.Key.LastUpdateCheck) ?? 0;
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (now - last < CheckEvery.TotalSeconds) return;
        _ = CheckAsync(userInitiated: false);
    }

    /// <summary>Looks for a newer version. <paramref name="userInitiated"/>: you pressed "Check for Updates".</summary>
    public async Task CheckAsync(bool userInitiated)
    {
        if (busy) return;
        busy = true;
        try
        {
            SetState(UpdateState.Checking);
            _ = LoadReleasesAsync();
            var updater = Manager();
            if (updater == null || !updater.IsInstalled)
            {
                // Run from a build folder (not installed with Setup): it can't update itself.
                ErrorMessage = "This copy wasn't installed with SpiderNotch-win-Setup.exe, so it can't update itself. Download the newest version from GitHub.";
                SetState(UpdateState.Unavailable);
                return;
            }
            var info = await updater.CheckForUpdatesAsync();
            AppServices.Settings.Set(Preferences.Key.LastUpdateCheck, (double)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (info == null)
            {
                pending = null;
                AvailableVersion = null;
                SetState(UpdateState.UpToDate);
                return;
            }
            pending = info;
            AvailableVersion = info.TargetFullRelease.Version.ToString();
            SetState(UpdateState.Available);
            Announce(AvailableVersion, userInitiated);
        }
        catch (Exception error)
        {
            Log.Write($"Update check failed: {error.Message}");
            ErrorMessage = userInitiated ? $"Couldn't check for updates: {error.Message}" : null;
            SetState(userInitiated ? UpdateState.Failed : UpdateState.Idle);
        }
        finally
        {
            busy = false;
        }
    }

    /// <summary>Tells you once about each new version (Settings → Updates → "Tell me about updates").</summary>
    private void Announce(string version, bool userInitiated)
    {
        var settings = AppServices.Settings;
        if (userInitiated) return; // you're looking at it already
        if (!settings.GetBool(Preferences.Key.UpdateNotify)) return;
        if (settings.GetString(Preferences.Key.UpdateAnnouncedVersion) == version) return;
        var remindAfter = settings.GetNumberOrNull(Preferences.Key.UpdateRemindAfter) ?? 0;
        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() < remindAfter) return;
        settings.Set(Preferences.Key.UpdateAnnouncedVersion, version);
        var kind = ReleaseNotes.Label(ReleaseNotes.Kind(AppInfo.Version, version));
        App.Current.Notify($"SpiderNotch {version} is available", $"{kind}. Open the tray menu → Update Available… to install it.");
    }

    /// <summary>Downloads the update and restarts into it.</summary>
    public async Task InstallAsync()
    {
        if (busy) return;
        var updater = Manager();
        if (updater == null) return;
        if (pending == null)
        {
            await CheckAsync(userInitiated: true);
            if (pending == null) return;
        }
        busy = true;
        try
        {
            DownloadProgress = 0;
            SetState(UpdateState.Downloading);
            await updater.DownloadUpdatesAsync(pending, progress =>
            {
                Application.Current.Dispatcher.BeginInvoke(() =>
                {
                    DownloadProgress = progress;
                    Changed?.Invoke();
                });
            });
            SetState(UpdateState.Ready);
            AppServices.Settings.Flush();
            updater.ApplyUpdatesAndRestart(pending.TargetFullRelease);
        }
        catch (Exception error)
        {
            Log.Write($"Update failed: {error.Message}");
            ErrorMessage = $"The update couldn't be installed: {error.Message}";
            SetState(UpdateState.Failed);
        }
        finally
        {
            busy = false;
        }
    }

    /// <summary>"Remind me tomorrow".</summary>
    public void RemindLater()
    {
        var tomorrow = DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds();
        AppServices.Settings.Set(Preferences.Key.UpdateRemindAfter, (double)tomorrow);
        AppServices.Settings.Remove(Preferences.Key.UpdateAnnouncedVersion);
    }

    /// <summary>The release notes from GitHub (for Settings → Updates).</summary>
    public async Task LoadReleasesAsync()
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"SpiderNotch-Windows/{AppInfo.Version}");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            var json = await client.GetStringAsync(AppServices.Links.ReleasesApiUrl);
            var beta = AppServices.Settings.GetBool(Preferences.Key.BetaUpdates);
            Releases = ReleaseNotes.ParseGitHubReleases(json).Where(r => beta || !r.IsPrerelease).ToList();
            Application.Current.Dispatcher.Invoke(() => Changed?.Invoke());
        }
        catch (Exception error)
        {
            Log.Write($"Couldn't load release notes: {error.Message}");
        }
    }

    private void SetState(UpdateState state)
    {
        State = state;
        Changed?.Invoke();
    }
}
