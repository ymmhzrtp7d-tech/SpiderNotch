// SettingsControls.cs
// Building blocks for the Settings window: cards, rows, switches, sliders and
// pickers that read and write a saved setting directly (the app picks up the
// change by itself). Written in code, like the rest of the app.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using SpiderNotch.Core;

namespace SpiderNotch.Windows.Settings;

internal static class UI
{
    private static SettingsStore Store => AppServices.Settings;

    public static TextBlock Title(string text) => new()
    {
        Text = text,
        FontSize = 26,
        FontWeight = FontWeights.SemiBold,
        Margin = new Thickness(0, 0, 0, 4),
    };

    public static TextBlock Subtitle(string text) => new()
    {
        Text = text,
        FontSize = 13,
        Opacity = 0.7,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, 16),
    };

    public static TextBlock Heading(string text) => new()
    {
        Text = text,
        FontSize = 14,
        FontWeight = FontWeights.SemiBold,
        Margin = new Thickness(2, 18, 0, 6),
    };

    public static TextBlock Note(string text, double opacity = 0.7) => new()
    {
        Text = text,
        FontSize = 12,
        Opacity = opacity,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 2, 0, 0),
    };

    /// <summary>A rounded card that groups rows.</summary>
    public static Border Card(params UIElement[] rows)
    {
        var stack = new StackPanel();
        for (var i = 0; i < rows.Length; i++)
        {
            if (i > 0)
            {
                stack.Children.Add(new Border { Height = 1, Background = SystemColors.ControlLightBrush, Opacity = 0.5, Margin = new Thickness(0, 2, 0, 2) });
            }
            stack.Children.Add(rows[i]);
        }
        return new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16, 8, 16, 8),
            Margin = new Thickness(0, 0, 0, 6),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(40, 128, 128, 128)),
            Background = new SolidColorBrush(Color.FromArgb(18, 128, 128, 128)),
            Child = stack,
        };
    }

    /// <summary>A row: a label (and optional detail) on the left, a control on the right.</summary>
    public static Grid Row(string label, UIElement control, string? detail = null)
    {
        var grid = new Grid { MinHeight = 40, Margin = new Thickness(0, 2, 0, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 16, 4) };
        text.Children.Add(new TextBlock { Text = label, FontSize = 14, TextWrapping = TextWrapping.Wrap });
        if (detail != null) text.Children.Add(Note(detail, 0.65));
        grid.Children.Add(text);
        if (control is FrameworkElement element) element.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        return grid;
    }

    /// <summary>An on/off switch for a saved setting.</summary>
    public static Grid Toggle(string label, string key, string? detail = null, Action<bool>? changed = null)
    {
        var box = new CheckBox { IsChecked = Store.GetBool(key), Content = null, MinWidth = 0 };
        box.Checked += (_, _) => Apply(true);
        box.Unchecked += (_, _) => Apply(false);
        void Apply(bool on)
        {
            Store.Set(key, on);
            changed?.Invoke(on);
        }
        return Row(label, box, detail);
    }

    /// <summary>A slider for a saved number, with its value shown beside it.</summary>
    public static Grid Slider(string label, string key, double min, double max, Func<double, string> format, string? detail = null,
                              double? fallback = null, Action<double>? changed = null) =>
        Slider(label, key, min, max, format, out _, detail, fallback, changed);

    /// <summary>The same, handing back the slider so its value can be moved from code (a preset).</summary>
    public static Grid Slider(string label, string key, double min, double max, Func<double, string> format, out System.Windows.Controls.Slider control,
                              string? detail = null, double? fallback = null, Action<double>? changed = null)
    {
        var current = Store.GetNumberOrNull(key) ?? fallback ?? min;
        var slider = new System.Windows.Controls.Slider { Minimum = min, Maximum = max, Value = Math.Clamp(current, min, max), Width = 220 };
        var value = new TextBlock { Text = format(slider.Value), Width = 64, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.75 };
        slider.ValueChanged += (_, e) =>
        {
            value.Text = format(e.NewValue);
            Store.Set(key, e.NewValue);
            changed?.Invoke(e.NewValue);
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(slider);
        row.Children.Add(value);
        control = slider;
        return Row(label, row, detail);
    }

    /// <summary>A drop-down for a saved text setting.</summary>
    public static Grid Choice(string label, string key, IEnumerable<(string Value, string Title)> options, string? detail = null, Action<string>? changed = null)
    {
        var combo = new ComboBox { MinWidth = 200 };
        var list = options.ToList();
        foreach (var (_, title) in list) combo.Items.Add(title);
        var current = Store.GetString(key);
        combo.SelectedIndex = Math.Max(list.FindIndex(o => o.Value == current), 0);
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex < 0) return;
            var chosen = list[combo.SelectedIndex].Value;
            Store.Set(key, chosen);
            changed?.Invoke(chosen);
        };
        return Row(label, combo, detail);
    }

    /// <summary>A choice between a few options shown side by side.</summary>
    public static Grid Segmented<T>(string label, IReadOnlyList<(T Value, string Title)> options, Func<T> current, Action<T> choose, string? detail = null)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        var buttons = new List<ToggleButton>();
        foreach (var (value, title) in options)
        {
            var button = new ToggleButton { Content = title, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 4, 0), MinWidth = 44 };
            var chosen = value;
            button.Click += (_, _) =>
            {
                choose(chosen);
                Refresh();
            };
            buttons.Add(button);
            panel.Children.Add(button);
        }
        void Refresh()
        {
            var now = current();
            for (var i = 0; i < buttons.Count; i++) buttons[i].IsChecked = EqualityComparer<T>.Default.Equals(options[i].Value, now);
        }
        Refresh();
        return Row(label, panel, detail);
    }

    public static Button Button(string text, Action action, bool accent = false)
    {
        var button = new Button { Content = text, Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 0, 8, 0), MinWidth = 80 };
        if (accent && Application.Current.TryFindResource("AccentButtonStyle") is Style style) button.Style = style;
        button.Click += (_, _) => action();
        return button;
    }

    public static StackPanel Buttons(params UIElement[] buttons)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 4) };
        foreach (var button in buttons) panel.Children.Add(button);
        return panel;
    }

    public static TextBlock Link(string text, string url)
    {
        var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(text)) { NavigateUri = new Uri(url) };
        link.RequestNavigate += (_, e) =>
        {
            AppServices.Open(e.Uri.AbsoluteUri);
            e.Handled = true;
        };
        return new TextBlock(link) { FontSize = 13, Margin = new Thickness(0, 4, 0, 4) };
    }

    public static string Percent(double value) => $"{Math.Round(value * 100)} %";
    public static string Times(double value) => $"{value:0.0}×";
    public static string Points(double value) => $"{Math.Round(value)}";
}
