// CocoonView.cs
// The Cocoon inside the island (the Windows side of the Mac's CocoonView): a
// row of file tiles (pinned first, then recent), a header with filters and
// search, an action bar for the selected files, and big drop zones
// (Share · Keep · Pin) while you drag files in.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SpiderNotch.Core;

namespace SpiderNotch.Windows.Island;

internal sealed class CocoonView : Grid
{
    public static readonly SizeD ContentSize = ContentSizes.Cocoon;
    private const double TileWidth = 78;
    private const double ThumbSide = 46;

    private readonly CocoonModel model = CocoonModel.Shared;
    private readonly StackPanel filters = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox search = new();
    private readonly IslandButton addButton = IslandStyle.RoundButton(IslandStyle.GlyphAdd, 24, 11, "Add files…");
    private readonly IslandButton pinOpenButton = IslandStyle.RoundButton(IslandStyle.GlyphPin, 24, 11, "Keep the Cocoon open");
    private readonly IslandButton settingsButton = IslandStyle.RoundButton(IslandStyle.GlyphSettings, 24, 11, "Cocoon settings");
    private readonly StackPanel tiles = new() { Orientation = Orientation.Horizontal };
    private readonly ScrollViewer tileScroller = new();
    private readonly StackPanel actions = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Grid dropZones = new();
    private readonly Dictionary<CocoonDropZone, Border> zoneViews = new();
    private Point dragStart;
    private CocoonItem? pressedItem;
    private bool visible;

    /// <summary>The window the view is in (for the Share sheet and file picker).</summary>
    public Func<Window?>? Owner { get; set; }

    public CocoonView()
    {
        Width = ContentSize.Width;
        Height = ContentSize.Height;
        AllowDrop = true;
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });

        // Header: title, filters, search, buttons.
        var header = new DockPanel { LastChildFill = true };
        var title = IslandStyle.Label("Cocoon", 13, IslandStyle.White, FontWeights.SemiBold);
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = new Thickness(2, 0, 10, 0);
        DockPanel.SetDock(title, Dock.Left);
        header.Children.Add(title);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var button in new[] { addButton, pinOpenButton, settingsButton })
        {
            button.Margin = new Thickness(4, 0, 0, 0);
            buttons.Children.Add(button);
        }
        DockPanel.SetDock(buttons, Dock.Right);
        header.Children.Add(buttons);
        search.Width = 120;
        search.Height = 22;
        search.Background = IslandStyle.Fill;
        search.Foreground = IslandStyle.White;
        search.CaretBrush = IslandStyle.White;
        search.BorderThickness = new Thickness(0);
        search.FontSize = 11;
        search.VerticalContentAlignment = VerticalAlignment.Center;
        search.Padding = new Thickness(6, 0, 6, 0);
        search.ToolTip = "Search the Cocoon";
        // Typing needs the keyboard: the island only takes it when you click the search box.
        search.PreviewMouseLeftButtonDown += (_, _) =>
        {
            if (Owner?.Invoke() is OverlayWindow window) window.TakeFocus();
        };
        search.TextChanged += (_, _) =>
        {
            model.Search = search.Text;
            model.Engaged = true;
            RebuildTiles();
        };
        DockPanel.SetDock(search, Dock.Right);
        header.Children.Add(search);
        header.Children.Add(filters);
        SetRow(header, 0);
        Children.Add(header);

        tileScroller.Content = tiles;
        tileScroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
        tileScroller.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        tileScroller.PreviewMouseWheel += (_, e) =>
        {
            tileScroller.ScrollToHorizontalOffset(tileScroller.HorizontalOffset - e.Delta / 2.0);
            e.Handled = true;
        };
        tileScroller.Margin = new Thickness(0, 4, 0, 2);
        tileScroller.Background = Brushes.Transparent;
        tileScroller.MouseLeftButtonDown += (_, _) => model.ClearSelection();
        SetRow(tileScroller, 1);
        Children.Add(tileScroller);

        actions.VerticalAlignment = VerticalAlignment.Center;
        SetRow(actions, 2);
        Children.Add(actions);

        BuildDropZones();
        SetRowSpan(dropZones, 3);
        Children.Add(dropZones);

        addButton.Pressed += () =>
        {
            if (Owner?.Invoke() is { } owner) model.AddFilesFromPicker(owner);
        };
        pinOpenButton.Pressed += () =>
        {
            model.PinnedOpen = !model.PinnedOpen;
            model.Engaged = true;
            Refresh();
        };
        settingsButton.Pressed += () => AppServices.PostOpenSettings("cocoon");

        DragEnter += OnDragOver;
        DragOver += OnDragOver;
        DragLeave += (_, _) =>
        {
            model.TargetedZone = null;
            UpdateZones();
        };
        Drop += OnDrop;
        model.Changed += () =>
        {
            if (visible) Refresh();
        };
    }

    public void WillAppear()
    {
        visible = true;
        search.Text = model.Search;
        model.WillAppear();
        Refresh();
    }

    public void DidHide()
    {
        visible = false;
        model.DidDisappear();
        UpdateZones();
    }

    private void Refresh()
    {
        RebuildFilters();
        RebuildTiles();
        RebuildActions();
        pinOpenButton.SetGlyph(model.PinnedOpen ? IslandStyle.GlyphUnpin : IslandStyle.GlyphPin);
        pinOpenButton.ToolTip = model.PinnedOpen ? "Let the Cocoon close by itself" : "Keep the Cocoon open";
        pinOpenButton.Resting = model.PinnedOpen ? IslandStyle.FillPressed : IslandStyle.Fill;
        search.Visibility = model.ShowsSearch ? Visibility.Visible : Visibility.Collapsed;
        UpdateZones();
    }

    private void RebuildFilters()
    {
        filters.Children.Clear();
        var choices = new List<CocoonFilter> { CocoonFilter.All, CocoonFilter.Pinned, CocoonFilter.Recent };
        if (model.ShowsDownloadsFilter) choices.Add(CocoonFilter.Downloads);
        foreach (var filter in choices)
        {
            var chosen = model.Filter == filter;
            var chip = new IslandButton(chosen)
            {
                Height = 20,
                Padding = new Thickness(8, 0, 8, 0),
                CornerRadius = new CornerRadius(10),
                Margin = new Thickness(0, 0, 4, 0),
                Child = IslandStyle.Label(filter.ToString(), 11, chosen ? IslandStyle.White : IslandStyle.Secondary, FontWeights.SemiBold),
            };
            chip.Pressed += () =>
            {
                model.Filter = filter;
                model.Engaged = true;
                if (filter == CocoonFilter.Downloads) model.RefreshDownloads();
                Refresh();
            };
            filters.Children.Add(chip);
        }
    }

    private void RebuildTiles()
    {
        tiles.Children.Clear();
        var shown = model.PinnedShown.Concat(model.RecentShown).Concat(model.DownloadsShown).ToList();
        if (shown.Count == 0)
        {
            var empty = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            empty.Children.Add(IslandStyle.Glyph(IslandStyle.GlyphFolder, 22, IslandStyle.Tertiary));
            var text = model.Search.Length > 0
                ? "Nothing matches your search."
                : model.Filter == CocoonFilter.Downloads ? "Your Downloads folder is empty." : "Drag files here to keep them handy, or press + to add some.";
            var label = IslandStyle.Label(text, 12, IslandStyle.Secondary);
            label.Margin = new Thickness(10, 0, 0, 0);
            label.VerticalAlignment = VerticalAlignment.Center;
            empty.Children.Add(label);
            tiles.Children.Add(empty);
            tileScroller.Width = double.NaN;
            return;
        }
        foreach (var item in shown) tiles.Children.Add(Tile(item));
    }

    private FrameworkElement Tile(CocoonItem item)
    {
        var selected = model.Selection.Contains(item.ID);
        var missing = model.IsMissing(item);
        var stack = new StackPanel { Width = TileWidth - 6, HorizontalAlignment = HorizontalAlignment.Center };
        var thumbHolder = new Grid { Width = ThumbSide, Height = ThumbSide, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 3) };
        var path = CocoonModel.CurrentPath(item);
        var picture = path == null ? null : AppIcons.Thumbnail(path, 96);
        if (picture != null)
        {
            var image = new Image { Source = picture, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            thumbHolder.Children.Add(image);
        }
        else
        {
            thumbHolder.Children.Add(IslandStyle.Glyph(item.IsDirectory ? IslandStyle.GlyphFolder : IslandStyle.GlyphDocument, 28, IslandStyle.Secondary));
        }
        if (item.Pinned)
        {
            var badge = new Border
            {
                Width = 16,
                Height = 16,
                CornerRadius = new CornerRadius(8),
                Background = IslandStyle.Accent,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -4, -6, 0),
                Child = IslandStyle.Glyph(IslandStyle.GlyphPin, 8, Brushes.Black),
            };
            thumbHolder.Children.Add(badge);
        }
        stack.Children.Add(thumbHolder);
        var name = IslandStyle.Label(item.Name, 10.5, missing ? IslandStyle.Tertiary : IslandStyle.White);
        name.TextWrapping = TextWrapping.Wrap;
        name.TextAlignment = TextAlignment.Center;
        name.MaxHeight = 28;
        name.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(name);

        var tile = new Border
        {
            Width = TileWidth,
            Margin = new Thickness(0, 0, 4, 0),
            CornerRadius = new CornerRadius(10),
            Background = selected ? IslandStyle.Selection : model.JustAdded.Contains(item.ID) ? IslandStyle.FillHover : Brushes.Transparent,
            Child = stack,
            ToolTip = missing ? $"{item.Name} (moved or deleted)" : path ?? item.Name,
            Opacity = missing ? 0.55 : 1,
            Cursor = Cursors.Hand,
        };
        tile.MouseEnter += (_, _) =>
        {
            if (!model.Selection.Contains(item.ID)) tile.Background = IslandStyle.Fill;
        };
        tile.MouseLeave += (_, _) =>
        {
            if (!model.Selection.Contains(item.ID)) tile.Background = Brushes.Transparent;
        };
        tile.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            if (e.ClickCount == 2)
            {
                model.Click(item, extend: false);
                model.Open();
                return;
            }
            var extend = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0;
            model.Click(item, extend);
            dragStart = e.GetPosition(this);
            pressedItem = item;
        };
        tile.MouseMove += (_, e) =>
        {
            if (pressedItem?.ID != item.ID || e.LeftButton != MouseButtonState.Pressed) return;
            var distance = e.GetPosition(this) - dragStart;
            if (Math.Abs(distance.X) < 6 && Math.Abs(distance.Y) < 6) return;
            pressedItem = null;
            model.DraggingID = item.ID;
            var dragged = model.Selection.Contains(item.ID) ? model.SelectedItems : new[] { item };
            CocoonActions.DragOut(tile, dragged);
            model.DraggingID = null;
        };
        tile.MouseLeftButtonUp += (_, _) => pressedItem = null;
        tile.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!model.Selection.Contains(item.ID)) model.Click(item, extend: false);
            ShowMenu(tile);
        };
        return tile;
    }

    private void ShowMenu(FrameworkElement target)
    {
        var menu = new ContextMenu();
        void Add(string text, Action action)
        {
            var entry = new MenuItem { Header = text };
            entry.Click += (_, _) => action();
            menu.Items.Add(entry);
        }
        Add("Open", model.Open);
        Add("Show in File Explorer", model.Reveal);
        Add("Copy", model.Copy);
        Add("Share…", () =>
        {
            if (Owner?.Invoke() is { } owner) model.Share(owner);
        });
        menu.Items.Add(new Separator());
        Add(model.SelectionIsPinned ? "Unpin" : "Pin", model.TogglePin);
        Add("Remove from the Cocoon", model.Remove);
        model.Engaged = true;
        menu.PlacementTarget = target;
        menu.IsOpen = true;
    }

    private void RebuildActions()
    {
        actions.Children.Clear();
        var selected = model.SelectedItems;
        if (selected.Count == 0)
        {
            var hint = IslandStyle.Label(model.Store.IsEmpty ? "Your files stay where they are: the Cocoon only keeps shortcuts." : "Click a file to open, share or pin it. Drag it out to use it in another app.", 11, IslandStyle.Tertiary);
            hint.VerticalAlignment = VerticalAlignment.Center;
            actions.Children.Add(hint);
            if (model.RecentShown.Count > 0)
            {
                var clear = IslandStyle.PillButton(IslandStyle.GlyphClear, "Clear Recent", 22);
                clear.Margin = new Thickness(10, 0, 0, 0);
                clear.Pressed += model.ClearRecent;
                actions.Children.Add(clear);
            }
            return;
        }
        void Add(string glyph, string text, Action action)
        {
            var button = IslandStyle.PillButton(glyph, text, 24);
            button.Margin = new Thickness(3, 0, 3, 0);
            button.Pressed += action;
            actions.Children.Add(button);
        }
        Add(IslandStyle.GlyphOpen, "Open", model.Open);
        Add(IslandStyle.GlyphShare, "Share", () =>
        {
            if (Owner?.Invoke() is { } owner) model.Share(owner);
        });
        Add(IslandStyle.GlyphReveal, "Show", model.Reveal);
        Add(IslandStyle.GlyphCopy, "Copy", model.Copy);
        Add(IslandStyle.GlyphPin, model.SelectionIsPinned ? "Unpin" : "Pin", model.TogglePin);
        if (selected.Any(i => model.IsStored(i.ID))) Add(IslandStyle.GlyphDelete, "Remove", model.Remove);
    }

    // MARK: - Dropping files

    private void BuildDropZones()
    {
        dropZones.Visibility = Visibility.Collapsed;
        dropZones.Background = IslandStyle.Frozen(Color.FromArgb(200, 10, 10, 14));
        var zones = new (CocoonDropZone Zone, string Glyph, string Title, string Detail)[]
        {
            (CocoonDropZone.Share, IslandStyle.GlyphShare, "Share", "Nearby Sharing, mail, apps"),
            (CocoonDropZone.Keep, IslandStyle.GlyphFolder, "Keep", "In the Cocoon for a while"),
            (CocoonDropZone.Pin, IslandStyle.GlyphPin, "Pin", "Until you take it out"),
        };
        for (var i = 0; i < zones.Length; i++)
        {
            dropZones.ColumnDefinitions.Add(new ColumnDefinition());
            var (zone, glyph, title, detail) = zones[i];
            var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            content.Children.Add(IslandStyle.Glyph(glyph, 26));
            var titleText = IslandStyle.Label(title, 14, IslandStyle.White, FontWeights.SemiBold);
            titleText.HorizontalAlignment = HorizontalAlignment.Center;
            titleText.Margin = new Thickness(0, 6, 0, 0);
            content.Children.Add(titleText);
            var detailText = IslandStyle.Label(detail, 10.5, IslandStyle.Secondary);
            detailText.HorizontalAlignment = HorizontalAlignment.Center;
            content.Children.Add(detailText);
            var view = new Border
            {
                Margin = new Thickness(4),
                CornerRadius = new CornerRadius(16),
                BorderThickness = new Thickness(1.5),
                BorderBrush = IslandStyle.Tertiary,
                Background = IslandStyle.Fill,
                Child = content,
                AllowDrop = true,
                Tag = zone,
            };
            SetColumn(view, i);
            dropZones.Children.Add(view);
            zoneViews[zone] = view;
        }
    }

    private CocoonDropZone ZoneAt(Point point)
    {
        foreach (var (zone, view) in zoneViews)
        {
            var local = TranslatePoint(point, view);
            if (local.X >= 0 && local.X <= view.ActualWidth && local.Y >= 0 && local.Y <= view.ActualHeight) return zone;
        }
        return CocoonDropZone.Keep;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (model.DraggingID != null || CocoonActions.Paths(e.Data).Count == 0)
        {
            // A tile being dragged out, or something that isn't files.
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }
        model.IsDraggingFiles = true;
        model.TargetedZone = ZoneAt(e.GetPosition(this));
        e.Effects = model.TargetedZone == CocoonDropZone.Share ? DragDropEffects.Copy : DragDropEffects.Link | DragDropEffects.Copy;
        e.Handled = true;
        UpdateZones();
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        var paths = CocoonActions.Paths(e.Data);
        var zone = ZoneAt(e.GetPosition(this));
        e.Handled = true;
        if (Owner?.Invoke() is { } owner) model.Drop(paths, zone, owner);
        UpdateZones();
    }

    private void UpdateZones()
    {
        dropZones.Visibility = model.IsDraggingFiles && visible ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (zone, view) in zoneViews)
        {
            var targeted = model.TargetedZone == zone;
            view.Background = targeted ? IslandStyle.FillPressed : IslandStyle.Fill;
            view.BorderBrush = targeted ? IslandStyle.White : IslandStyle.Tertiary;
        }
    }

    /// <summary>Keyboard: Enter opens, Delete removes, Ctrl+C copies (while the Cocoon has the focus).</summary>
    public bool HandleKey(Key key)
    {
        if (model.Selection.Count == 0) return false;
        switch (key)
        {
            case Key.Enter:
                model.Open();
                return true;
            case Key.Delete:
            case Key.Back:
                model.Remove();
                return true;
            case Key.C when (Keyboard.Modifiers & ModifierKeys.Control) != 0:
                model.Copy();
                return true;
            default:
                return false;
        }
    }
}
