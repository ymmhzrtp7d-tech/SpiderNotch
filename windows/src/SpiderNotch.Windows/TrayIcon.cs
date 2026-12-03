// TrayIcon.cs
// SpiderNotch's icon in the notification area (beside the clock): the
// Windows version of the Mac's menu bar icon, with the same menu.
// Click it (left or right) for the menu.

using System.Drawing;
using System.Windows;
using SpiderNotch.Core;
using SpiderNotch.Windows.Settings;
using SpiderNotch.Windows.Updates;
using Forms = System.Windows.Forms;

namespace SpiderNotch.Windows;

internal sealed class TrayIcon : IDisposable
{
    private readonly NotchController notch;
    private readonly Forms.NotifyIcon icon = new();
    private readonly Forms.ContextMenuStrip menu = new();
    private readonly Forms.ToolStripMenuItem updateItem;
    private readonly Forms.ToolStripMenuItem enabledItem;
    private readonly Forms.ToolStripMenuItem cocoonItem;

    public TrayIcon(NotchController notch)
    {
        this.notch = notch;
        menu.ShowImageMargin = false;
        menu.ShowCheckMargin = true;

        var title = new Forms.ToolStripMenuItem($"SpiderNotch {AppInfo.Version}") { Enabled = false };
        menu.Items.Add(title);
        updateItem = Item("Update Available…", () => _ = App.Current.Updates.InstallAsync());
        updateItem.Font = new Font(updateItem.Font, System.Drawing.FontStyle.Bold);
        updateItem.Visible = false;
        menu.Items.Add(updateItem);
        menu.Items.Add(new Forms.ToolStripSeparator());

        enabledItem = Item("Enabled", () =>
        {
            var settings = AppServices.Settings;
            settings.Set(Preferences.Key.Enabled, !settings.GetBool(Preferences.Key.Enabled));
        });
        menu.Items.Add(enabledItem);
        menu.Items.Add(Item("Say Hi Now", () => notch.ShowDemo()));
        menu.Items.Add(new Forms.ToolStripSeparator());

        cocoonItem = Item("Open Cocoon", () => notch.OpenCocoon(explicitly: true));
        menu.Items.Add(cocoonItem);
        menu.Items.Add(Item("Quick Settings", () => notch.OpenQuickSettings()));
        menu.Items.Add(new Forms.ToolStripSeparator());

        menu.Items.Add(Item("Characters…", () => SettingsWindow.ShowSection("characters")));
        menu.Items.Add(Item("My Stickers…", () => SettingsWindow.ShowSection("stickers")));
        menu.Items.Add(Item("Settings…", () => SettingsWindow.ShowSection(null)));
        menu.Items.Add(new Forms.ToolStripSeparator());

        menu.Items.Add(Item("Check for Updates…", () =>
        {
            SettingsWindow.ShowSection("updates");
            _ = App.Current.Updates.CheckAsync(userInitiated: true);
        }));
        menu.Items.Add(Item("About SpiderNotch", () => SettingsWindow.ShowSection("about")));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(Item("Quit SpiderNotch", () => App.Current.Quit()));
        menu.Opening += (_, _) => Refresh();

        icon.Text = "SpiderNotch";
        icon.Icon = LoadIcon();
        icon.ContextMenuStrip = menu;
        icon.MouseUp += (_, e) =>
        {
            // Left click opens the same menu (like the Mac's menu bar icon).
            if (e.Button == Forms.MouseButtons.Left) ShowMenu();
        };
        App.Current.Updates.Changed += Refresh;
    }

    private static Forms.ToolStripMenuItem Item(string text, Action action)
    {
        var item = new Forms.ToolStripMenuItem(text);
        // Run on WPF's own message loop, after the menu has closed.
        item.Click += (_, _) => Application.Current.Dispatcher.BeginInvoke(action);
        return item;
    }

    private static Icon LoadIcon()
    {
        try
        {
            var resource = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/SpiderNotch.ico"));
            if (resource != null)
            {
                using var stream = resource.Stream;
                return new Icon(stream, Forms.SystemInformation.SmallIconSize);
            }
        }
        catch (Exception error)
        {
            Log.Write($"Tray icon: {error.Message}");
        }
        return SystemIcons.Application;
    }

    public void Show() => icon.Visible = true;

    public void Refresh()
    {
        var settings = AppServices.Settings;
        enabledItem.Checked = settings.GetBool(Preferences.Key.Enabled);
        cocoonItem.Visible = settings.GetBool(Preferences.Key.CocoonEnabled);
        var updates = App.Current.Updates;
        updateItem.Visible = updates.State is UpdateState.Available or UpdateState.Downloading;
        updateItem.Text = updates.State == UpdateState.Downloading
            ? $"Downloading Update… {updates.DownloadProgress} %"
            : $"Update Available: {updates.AvailableVersion}…";
    }

    private void ShowMenu()
    {
        Refresh();
        // NotifyIcon only opens its menu on a right click by itself; this is the
        // same call it makes then (it also places the menu and lets it close properly).
        var method = typeof(Forms.NotifyIcon).GetMethod("ShowContextMenu",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (method != null)
        {
            method.Invoke(icon, null);
        }
        else
        {
            menu.Show(Forms.Cursor.Position);
        }
    }

    public void ShowBalloon(string title, string text)
    {
        icon.BalloonTipTitle = title;
        icon.BalloonTipText = text;
        icon.BalloonTipIcon = Forms.ToolTipIcon.None;
        icon.ShowBalloonTip(6000);
    }

    public void ShowWelcomeBalloon() =>
        ShowBalloon("SpiderNotch is running",
                    "Push the pointer against the top edge of your screen to meet your character. Click it for the app switcher. The menu is here, by the clock.");

    public void Dispose()
    {
        App.Current.Updates.Changed -= Refresh;
        icon.Visible = false;
        icon.Dispose();
        menu.Dispose();
    }
}
