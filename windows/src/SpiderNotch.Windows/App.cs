// App.cs
// The app itself: starts the shared services, the tray icon and the notch,
// keeps them in step with the settings, and shuts everything down cleanly.
// (Written in code, without XAML, like the Mac app.)

using System.IO.Pipes;
using System.Windows;
using System.Windows.Threading;
using SpiderNotch.Core;
using SpiderNotch.Windows.Settings;
using SpiderNotch.Windows.Updates;

namespace SpiderNotch.Windows;

internal sealed class App : Application
{
    private readonly string[] args;
    private NotchController? notch;
    private TrayIcon? tray;
    private CancellationTokenSource? pipeStop;
    private DispatcherOperation? pendingReload;

    public static new App Current => (App)Application.Current;
    public NotchController? Notch => notch;
    public UpdateService Updates { get; } = new();

    public App(string[] args)
    {
        this.args = args;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            // The Windows 11 look for Settings (follows light/dark mode).
            ThemeMode = ThemeMode.System;
        }
        catch
        {
            // Older WPF: the classic look is fine.
        }
        DispatcherUnhandledException += (_, e) =>
        {
            Log.Write($"Unexpected error: {e.Exception}");
            SelfTest.Failed(e.Exception.Message);
            e.Handled = true; // keep running: the character isn't worth a crash
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write($"Fatal error: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Write($"Background error: {e.Exception.GetBaseException().Message}");
            e.SetObserved();
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        AppServices.Start();
        LoginItem.Sync(AppServices.Settings.GetBool(Preferences.Key.LaunchAtLogin));

        notch = new NotchController();
        notch.Start();

        tray = new TrayIcon(notch);
        tray.Show();

        AppServices.Settings.Changed += _ => ScheduleReload();
        AppServices.SettingsRequested += section => SettingsWindow.ShowSection(section);
        Updates.Start();
        ListenForOtherCopies();

        var settings = AppServices.Settings;
        if (!settings.GetBool(Preferences.Key.HasSaidHello))
        {
            settings.Set(Preferences.Key.HasSaidHello, true);
            notch.ShowDemo(after: 1.0);
            // First time here: show where things are.
            Dispatcher.BeginInvoke(() => SettingsWindow.ShowSection("characters"), DispatcherPriority.ApplicationIdle);
            tray.ShowWelcomeBalloon();
        }
        if (args.Contains("--settings")) SettingsWindow.ShowSection(null);
        if (args.Contains("--self-test")) SelfTest.Start(this);
    }

    /// <summary>Settings change in bursts (a slider): apply them once things are quiet.</summary>
    private void ScheduleReload()
    {
        if (pendingReload != null) return;
        pendingReload = Dispatcher.BeginInvoke(() =>
        {
            pendingReload = null;
            notch?.ReloadSettings();
            tray?.Refresh();
            LoginItem.Sync(AppServices.Settings.GetBool(Preferences.Key.LaunchAtLogin));
        }, DispatcherPriority.Background);
    }

    /// <summary>Starting SpiderNotch again opens Settings in this copy.</summary>
    private void ListenForOtherCopies()
    {
        pipeStop = new CancellationTokenSource();
        var token = pipeStop.Token;
        Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(Program.PipeName, PipeDirection.In, 1,
                                                                 PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(token);
                    using var reader = new StreamReader(server);
                    var line = await reader.ReadLineAsync(token);
                    if (line == "settings")
                    {
                        _ = Dispatcher.BeginInvoke(() => SettingsWindow.ShowSection(null));
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception error)
                {
                    Log.Write($"Instance pipe: {error.Message}");
                    await Task.Delay(1000, CancellationToken.None);
                }
            }
        }, token);
    }

    /// <summary>A small notification from the tray icon.</summary>
    public void Notify(string title, string text) => tray?.ShowBalloon(title, text);

    public void Quit(int exitCode = 0)
    {
        pipeStop?.Cancel();
        notch?.Stop();
        tray?.Dispose();
        Updates.Stop();
        AppServices.Stop();
        Shutdown(exitCode);
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        // Windows is signing out or shutting down: save everything now.
        AppServices.Settings.Flush();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        AppServices.Settings.Flush();
        base.OnExit(e);
    }
}
