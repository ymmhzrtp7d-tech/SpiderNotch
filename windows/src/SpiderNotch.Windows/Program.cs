// Program.cs
// Where SpiderNotch for Windows starts. Velopack (the installer and updater)
// gets the first word: when it's installing, updating or removing the app it
// does its job and exits here. Then only one copy may run at a time: starting
// it again just opens Settings in the copy that's already running.

using System.IO.Pipes;
using System.Windows;
using Velopack;

namespace SpiderNotch.Windows;

internal static class Program
{
    private const string InstanceName = "SpiderNotch-com.huang.SpiderNotch";

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            VelopackApp.Build()
                .OnFirstRun(_ => FirstRun = true)
                // Removing the app also removes it from the programs that start when you sign in.
                .OnBeforeUninstallFastCallback(_ => LoginItem.Remove())
                .Run();
        }
        catch (Exception error)
        {
            // Never let the updater stop the app from starting (for example the portable zip).
            System.Diagnostics.Debug.WriteLine($"Velopack: {error.Message}");
        }

        using var mutex = new Mutex(true, InstanceName + "-" + Environment.UserName, out var firstInstance);
        if (!firstInstance)
        {
            AskRunningCopyToShowSettings();
            return 0;
        }

        var app = new App(args);
        return app.Run();
    }

    /// <summary>True the first time the app runs after being installed.</summary>
    public static bool FirstRun { get; private set; }

    public static string PipeName => InstanceName + "-" + Environment.UserName;

    private static void AskRunningCopyToShowSettings()
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            pipe.Connect(1500);
            using var writer = new StreamWriter(pipe);
            writer.WriteLine("settings");
            writer.Flush();
        }
        catch
        {
            // The other copy is busy starting up or closing: nothing else to do.
        }
    }
}
