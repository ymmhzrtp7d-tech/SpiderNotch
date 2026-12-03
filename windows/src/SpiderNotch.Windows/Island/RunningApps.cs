// RunningApps.cs
// The apps you can switch to: the same windows Alt+Tab shows, one entry per
// app, most recently used first (the Windows side of the Mac's RunningApps).

using System.Diagnostics;
using System.Windows.Media.Imaging;
using SpiderNotch.Windows.Native;

namespace SpiderNotch.Windows.Island;

internal sealed class RunningApp
{
    /// <summary>The program file, or for Store apps the window's own ID.</summary>
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public uint ProcessID { get; init; }
    /// <summary>The app's windows, front-most first.</summary>
    public List<IntPtr> Windows { get; } = new();
    public BitmapSource? Icon { get; set; }
}

internal sealed class RunningApps
{
    public IReadOnlyList<RunningApp> Apps { get; private set; } = Array.Empty<RunningApp>();

    /// <summary>The app in front (before SpiderNotch took the focus).</summary>
    public RunningApp? ActiveApp { get; private set; }

    public void Reload(IntPtr front)
    {
        var list = new List<RunningApp>();
        var byKey = new Dictionary<string, RunningApp>(StringComparer.OrdinalIgnoreCase);
        var me = (uint)Environment.ProcessId;
        Win32.EnumWindows((hwnd, _) =>
        {
            if (!IsSwitchable(hwnd)) return true;
            Win32.GetWindowThreadProcessId(hwnd, out var processID);
            if (processID == me) return true;
            var path = Win32.ProcessPath(processID) ?? "";
            var isFrameHost = path.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase);
            // Store apps all live in ApplicationFrameHost: tell them apart by their window.
            var key = isFrameHost || path.Length == 0 ? $"window:{Win32.WindowTitle(hwnd)}" : path;
            if (!byKey.TryGetValue(key, out var app))
            {
                app = new RunningApp
                {
                    Key = key,
                    Name = isFrameHost || path.Length == 0 ? Win32.WindowTitle(hwnd) : FriendlyName(path),
                    ProcessID = processID,
                    Icon = isFrameHost || path.Length == 0 ? AppIcons.ForWindow(hwnd) : AppIcons.ForFile(path) ?? AppIcons.ForWindow(hwnd),
                };
                byKey[key] = app;
                list.Add(app);
            }
            app.Windows.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        Apps = list;
        ActiveApp = front == IntPtr.Zero ? null : list.FirstOrDefault(a => a.Windows.Contains(front) || a.Windows.Contains(Win32.GetAncestor(front, Win32.GA_ROOTOWNER)));
    }

    /// <summary>The windows Alt+Tab shows: visible, not hidden away, not tool windows, with a title.</summary>
    private static bool IsSwitchable(IntPtr hwnd)
    {
        if (!Win32.IsWindowVisible(hwnd) || Win32.IsCloaked(hwnd)) return false;
        var style = Win32.GetExStyle(hwnd);
        if ((style & Win32.WS_EX_TOOLWINDOW) != 0 && (style & Win32.WS_EX_APPWINDOW) == 0) return false;
        if ((style & Win32.WS_EX_NOACTIVATE) != 0 && (style & Win32.WS_EX_APPWINDOW) == 0) return false;
        var owner = Win32.GetWindow(hwnd, Win32.GW_OWNER);
        if (owner != IntPtr.Zero && (style & Win32.WS_EX_APPWINDOW) == 0) return false;
        if (Win32.GetWindowTextLength(hwnd) == 0) return false;
        var className = Win32.ClassName(hwnd);
        return className is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow");
    }

    private static readonly Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase);

    private static string FriendlyName(string path)
    {
        if (names.TryGetValue(path, out var known)) return known;
        string name;
        try
        {
            var description = FileVersionInfo.GetVersionInfo(path).FileDescription;
            name = string.IsNullOrWhiteSpace(description) ? Path.GetFileNameWithoutExtension(path) : description.Trim();
        }
        catch
        {
            name = Path.GetFileNameWithoutExtension(path);
        }
        names[path] = name;
        return name;
    }

    /// <summary>Switches to the app (its front-most window).</summary>
    public void Activate(RunningApp app)
    {
        var window = app.Windows.FirstOrDefault(Win32.IsWindow);
        if (window != IntPtr.Zero) Win32.BringToFront(window);
    }

    /// <summary>Gives the focus back to the window you were using.</summary>
    public void ReturnFocus(IntPtr previous)
    {
        if (previous != IntPtr.Zero && Win32.IsWindow(previous)) Win32.BringToFront(previous);
    }
}
