// SettingsWindow.cs
// The Settings window (the Windows side of the Mac's SettingsWindow): a
// sidebar of sections on the left, the chosen section on the right. Each
// section is built fresh when you open it, so it always shows the current
// values. Changes are saved and applied straight away.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SpiderNotch.Core;

namespace SpiderNotch.Windows.Settings;

internal sealed class SettingsWindow : Window
{
    private static SettingsWindow? shared;

    private static readonly (string Key, string Glyph, string Title)[] Sections =
    {
        ("characters", "", "Characters"),
        ("stickers", "", "My Stickers"),
        ("style", "", "Character Style"),
        ("island", "", "Island & Glass"),
        ("nowplaying", "", "Now Playing"),
        ("cocoon", "", "Cocoon"),
        ("general", "", "General"),
        ("updates", "", "Updates"),
        ("about", "", "About"),
    };

    private readonly ListBox sidebar = new();
    private readonly ScrollViewer scroller = new();
    private readonly ContentControl content = new();
    private string current = "";
    private Action? cleanup;

    /// <summary>Opens Settings (or brings it forward) at a section ("characters", "island", …; null = the last one).</summary>
    public static void ShowSection(string? section)
    {
        shared ??= new SettingsWindow();
        var key = section ?? AppServices.Settings.GetString(Preferences.Key.SettingsSection);
        shared.Select(key);
        if (!shared.IsVisible) shared.Show();
        if (shared.WindowState == WindowState.Minimized) shared.WindowState = WindowState.Normal;
        shared.Activate();
        shared.Topmost = true; // come forward above other apps once…
        shared.Topmost = false; // …then behave like a normal window
    }

    private SettingsWindow()
    {
        Title = "SpiderNotch Settings";
        Width = 900;
        Height = 680;
        MinWidth = 720;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        try
        {
            Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/SpiderNotch.ico"));
        }
        catch
        {
            // No icon: Windows shows a plain one.
        }

        var layout = new Grid();
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        sidebar.BorderThickness = new Thickness(0);
        sidebar.Background = Brushes.Transparent;
        sidebar.Margin = new Thickness(8, 12, 4, 12);
        foreach (var (key, glyph, title) in Sections)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 6, 4, 6) };
            row.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16, Width = 28, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = title, FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
            sidebar.Items.Add(new ListBoxItem { Content = row, Tag = key });
        }
        sidebar.SelectionChanged += (_, _) =>
        {
            if (sidebar.SelectedItem is ListBoxItem { Tag: string key } && key != current) Select(key);
        };
        layout.Children.Add(sidebar);

        scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        scroller.Padding = new Thickness(28, 20, 28, 28);
        scroller.Content = content;
        Grid.SetColumn(scroller, 1);
        layout.Children.Add(scroller);
        Content = layout;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        Closed += (_, _) =>
        {
            cleanup?.Invoke();
            cleanup = null;
            shared = null;
        };
    }

    private void Select(string key)
    {
        if (key == "library") key = "characters";
        if (Sections.All(s => s.Key != key)) key = "characters";
        cleanup?.Invoke();
        cleanup = null;
        current = key;
        AppServices.Settings.Set(Preferences.Key.SettingsSection, key);
        var index = Array.FindIndex(Sections, s => s.Key == key);
        if (sidebar.SelectedIndex != index) sidebar.SelectedIndex = index;
        var page = new StackPanel { MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Stretch };
        switch (key)
        {
            case "characters": CharacterSections.Library(page, this, c => cleanup += c); break;
            case "stickers": CharacterSections.Stickers(page, this, c => cleanup += c); break;
            case "style": CharacterSections.Style(page, c => cleanup += c); break;
            case "island": IslandSection.Build(page, c => cleanup += c); break;
            case "nowplaying": OtherSections.NowPlaying(page); break;
            case "cocoon": OtherSections.Cocoon(page, this); break;
            case "general": OtherSections.General(page, this); break;
            case "updates": OtherSections.Updates(page, c => cleanup += c); break;
            case "about": OtherSections.About(page); break;
        }
        content.Content = page;
        scroller.ScrollToTop();
    }

    /// <summary>Re-opens the current section (after something it shows changed).</summary>
    public void Reload() => Select(current);
}
