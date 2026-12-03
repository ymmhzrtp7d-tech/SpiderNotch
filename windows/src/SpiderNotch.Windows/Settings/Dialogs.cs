// Dialogs.cs
// Small dialogs for Settings: ask for a name, confirm something, report a
// problem. WPF has no built-in text prompt, so Ask builds one.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SpiderNotch.Windows.Settings;

internal static class Dialogs
{
    /// <summary>Asks for a line of text. Returns null if you cancel.</summary>
    public static string? Ask(Window? owner, string title, string prompt, string initial, string okText = "OK")
    {
        var window = new Window
        {
            Title = title,
            Owner = owner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
        };
        var box = new TextBox { Text = initial, Width = 320, Margin = new Thickness(0, 8, 0, 16), Padding = new Thickness(4, 3, 4, 3) };
        var ok = new Button { Content = okText, IsDefault = true, MinWidth = 88, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0) };
        if (Application.Current.TryFindResource("AccentButtonStyle") is Style accent) ok.Style = accent;
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 88, Padding = new Thickness(12, 4, 12, 4) };
        ok.Click += (_, _) => window.DialogResult = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var stack = new StackPanel { Margin = new Thickness(20) };
        stack.Children.Add(new TextBlock { Text = prompt, TextWrapping = TextWrapping.Wrap, MaxWidth = 320 });
        stack.Children.Add(box);
        stack.Children.Add(buttons);
        window.Content = stack;
        window.Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
            Keyboard.Focus(box);
        };
        return window.ShowDialog() == true ? box.Text : null;
    }

    /// <summary>Asks before doing something (deleting, resetting). True = go ahead.</summary>
    public static bool Confirm(Window? owner, string title, string message)
    {
        var result = owner == null
            ? MessageBox.Show(message, title, MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel)
            : MessageBox.Show(owner, message, title, MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
        return result == MessageBoxResult.OK;
    }

    public static void Problem(Window? owner, string title, string message)
    {
        if (owner == null) MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
        else MessageBox.Show(owner, message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
