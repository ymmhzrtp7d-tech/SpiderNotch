// AppSwitcherView.cs
// The row of app icons inside the island (the Windows side of the Mac's
// AppSwitcherView). Point at an icon to see its name, click it to switch to
// that app. The app you're using is highlighted, the arrow keys move the
// highlight, and the row scrolls sideways when lots of apps are open.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SpiderNotch.Core;

namespace SpiderNotch.Windows.Island;

internal sealed class AppSwitcherView : Grid
{
    private readonly RunningApps apps;
    private readonly ScrollViewer scroller = new();
    private readonly StackPanel row = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock nameLabel = IslandStyle.Label("", 12, IslandStyle.White, FontWeights.SemiBold);
    private readonly List<Border> cells = new();
    private int selected = -1;
    private RunningApp? activeApp;

    /// <summary>You picked an app.</summary>
    public event Action<RunningApp>? Picked;

    public AppSwitcherView(RunningApps apps)
    {
        this.apps = apps;
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(ContentSizes.SwitcherCell) });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(ContentSizes.SwitcherName) });
        scroller.Content = row;
        scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
        scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        scroller.PreviewMouseWheel += (_, e) =>
        {
            scroller.ScrollToHorizontalOffset(scroller.HorizontalOffset - e.Delta / 2.0);
            e.Handled = true;
        };
        SetRow(scroller, 0);
        Children.Add(scroller);
        nameLabel.HorizontalAlignment = HorizontalAlignment.Center;
        nameLabel.VerticalAlignment = VerticalAlignment.Center;
        SetRow(nameLabel, 1);
        Children.Add(nameLabel);
    }

    /// <summary>Shows the apps that are open now, with the one you were using highlighted.</summary>
    public void ReloadApps()
    {
        row.Children.Clear();
        cells.Clear();
        activeApp = apps.ActiveApp;
        var list = apps.Apps;
        for (var i = 0; i < list.Count; i++)
        {
            var app = list[i];
            var index = i;
            var icon = new Image
            {
                Source = app.Icon,
                Width = ContentSizes.SwitcherIcon,
                Height = ContentSizes.SwitcherIcon,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            var cell = new Border
            {
                Width = ContentSizes.SwitcherCell,
                Height = ContentSizes.SwitcherCell,
                CornerRadius = new CornerRadius(14),
                Margin = new Thickness(i == 0 ? 0 : ContentSizes.SwitcherSpacing, 0, 0, 0),
                Background = Brushes.Transparent,
                Child = app.Icon == null ? IslandStyle.Glyph(IslandStyle.GlyphApps, 28, IslandStyle.Secondary) : icon,
                Cursor = Cursors.Hand,
                ToolTip = app.Name,
            };
            cell.MouseEnter += (_, _) => Select(index, scroll: false);
            cell.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                Picked?.Invoke(app);
            };
            cells.Add(cell);
            row.Children.Add(cell);
        }
        if (list.Count == 0)
        {
            nameLabel.Text = "No other apps are open";
            selected = -1;
            return;
        }
        var start = activeApp == null ? 0 : Math.Max(list.ToList().IndexOf(activeApp), 0);
        Select(start, scroll: true);
    }

    private void Select(int index, bool scroll)
    {
        if (cells.Count == 0) return;
        index = Math.Clamp(index, 0, cells.Count - 1);
        selected = index;
        var list = apps.Apps;
        for (var i = 0; i < cells.Count; i++)
        {
            var isActive = activeApp != null && ReferenceEquals(list[i], activeApp);
            cells[i].Background = i == index ? IslandStyle.FillHover : isActive ? IslandStyle.Fill : Brushes.Transparent;
            cells[i].BorderBrush = isActive ? IslandStyle.Tertiary : null;
            cells[i].BorderThickness = new Thickness(isActive ? 1 : 0);
        }
        nameLabel.Text = list[index].Name;
        if (scroll) ScrollTo(index);
    }

    private void ScrollTo(int index)
    {
        var cellStart = index * (ContentSizes.SwitcherCell + ContentSizes.SwitcherSpacing);
        var cellEnd = cellStart + ContentSizes.SwitcherCell;
        var viewport = scroller.ViewportWidth > 0 ? scroller.ViewportWidth : ActualWidth;
        if (cellStart < scroller.HorizontalOffset) scroller.ScrollToHorizontalOffset(cellStart);
        else if (cellEnd > scroller.HorizontalOffset + viewport) scroller.ScrollToHorizontalOffset(cellEnd - viewport);
    }

    public void MoveSelection(int by) => Select(selected + by, scroll: true);

    public bool PickSelection()
    {
        if (selected < 0 || selected >= apps.Apps.Count) return false;
        Picked?.Invoke(apps.Apps[selected]);
        return true;
    }

    /// <summary>After a pick: the highlight moves to the app you picked.</summary>
    public void ShowAsActive(RunningApp app)
    {
        activeApp = app;
        var index = apps.Apps.ToList().IndexOf(app);
        if (index >= 0) Select(index, scroll: false);
    }
}
