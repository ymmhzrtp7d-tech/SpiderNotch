// LoginItem.cs
// "Open at login" (Settings → General): an entry under
// HKCU\Software\Microsoft\Windows\CurrentVersion\Run, only for you, no admin
// rights needed. Windows lists it in Task Manager → Startup apps, where you
// can switch it off too.

using Microsoft.Win32;
using SpiderNotch.Core;

namespace SpiderNotch.Windows;

internal static class LoginItem
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SpiderNotch";

    /// <summary>True when Windows will start SpiderNotch when you sign in.</summary>
    public static bool IsEnabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey);
                return key?.GetValue(ValueName) is string;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>Makes the Run entry match the setting (and point at this copy of the app).</summary>
    public static void Sync(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (key == null) return;
            if (enabled)
            {
                var command = $"\"{ExecutablePath}\" --background";
                if (key.GetValue(ValueName) as string != command) key.SetValue(ValueName, command);
            }
            else if (key.GetValue(ValueName) != null)
            {
                key.DeleteValue(ValueName, false);
            }
        }
        catch (Exception error)
        {
            Log.Write($"Couldn't change Open at login: {error.Message}");
        }
    }

    public static void Remove()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            key?.DeleteValue(ValueName, false);
        }
        catch
        {
            // Nothing to remove.
        }
    }

    /// <summary>
    /// The installed app lives in %LocalAppData%\SpiderNotch\current, which
    /// stays the same across updates, so the entry keeps working.
    /// </summary>
    private static string ExecutablePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "SpiderNotch.exe");
}
