// CharacterSections.cs
// Settings → Characters, My Stickers and Character Style (the Windows side of
// the Mac's SettingsSections.swift).

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SpiderNotch.Core;

namespace SpiderNotch.Windows.Settings;

internal static class CharacterSections
{
    private static SettingsStore Store => AppServices.Settings;

    // MARK: - Characters

    public static void Library(StackPanel page, SettingsWindow window, Action<Action> addCleanup)
    {
        var library = AppServices.Library;
        page.Children.Add(UI.Title("Characters"));
        page.Children.Add(UI.Subtitle($"{library.Characters.Count} cute friends to live at the top of your screen. Click one to preview it."));

        var current = Characters.CurrentID;
        var shown = library.Character(current) != null ? current : library.Characters.FirstOrDefault()?.ID ?? Preferences.Default.CharacterID;

        // The preview, with the buttons beside it.
        var preview = new CharacterPreview(shown, 360, 210);
        var name = new TextBlock { FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) };
        var state = UI.Note("");
        var use = UI.Button("Use This Character", () => { }, accent: true);
        var side = new StackPanel { Margin = new Thickness(20, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        side.Children.Add(name);
        side.Children.Add(state);
        side.Children.Add(UI.Buttons(use, UI.Button("Try on Notch", () => AppServices.PostDemo(shown))));
        side.Children.Add(UI.Note("Hover the preview to bump it, click to make it hop. Double-click a character to use it."));
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        top.Children.Add(preview);
        top.Children.Add(side);
        page.Children.Add(top);

        var tiles = new List<(string ID, Border Tile)>();
        void Refresh()
        {
            name.Text = Characters.DisplayName(shown);
            var isCurrent = Characters.CurrentID == shown;
            state.Text = isCurrent ? "This is your character." : "Not in use.";
            use.IsEnabled = !isCurrent;
            foreach (var (id, tile) in tiles) Tiles.Highlight(tile, id == shown, id == Characters.CurrentID);
        }
        void Show(string id)
        {
            shown = id;
            preview.Show(id);
            Refresh();
        }
        void Use(string id)
        {
            Characters.Select(id);
            AppServices.PostDemo(id);
            Show(id);
        }
        use.Click += (_, _) => Use(shown);

        // Categories.
        var category = Store.GetString(Preferences.Key.LibraryCategory);
        if (category != "all" && library.Categories.All(c => c.ID != category)) category = "all";
        var chips = new WrapPanel { Margin = new Thickness(0, 4, 0, 8) };
        var chipButtons = new List<(string ID, ToggleButton Button)>();
        var grid = new WrapPanel();
        void Fill()
        {
            grid.Children.Clear();
            tiles.Clear();
            var characters = category == "all" ? library.Characters : library.InCategory(category);
            foreach (var character in characters)
            {
                var id = character.ID;
                var tile = Tiles.Make(id, character.Name, () => Show(id), () => Use(id));
                tiles.Add((id, tile));
                grid.Children.Add(tile);
            }
            foreach (var (id, button) in chipButtons) button.IsChecked = id == category;
            Refresh();
        }
        void AddChip(string id, string title)
        {
            var button = new ToggleButton { Content = title, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 6, 6) };
            button.Click += (_, _) =>
            {
                category = id;
                Store.Set(Preferences.Key.LibraryCategory, id);
                Fill();
            };
            chipButtons.Add((id, button));
            chips.Children.Add(button);
        }
        AddChip("all", "All");
        foreach (var item in library.Categories) AddChip(item.ID, item.Name);
        page.Children.Add(chips);
        page.Children.Add(grid);
        Fill();

        page.Children.Add(UI.Heading("More characters"));
        page.Children.Add(UI.Card(
            UI.Row("Character packs", UI.Button("Open Folder", () => OpenFolder(library.PacksFolder)),
                   "Put a character pack (a folder with Library.json and its pictures) here, then reopen Settings."),
            UI.Row("Your own photo or picture", UI.Button("My Stickers…", () => SettingsWindow.ShowSection("stickers")),
                   "Turn a photo into a round sticker, or add a ready-made picture.")));

        // Keep the highlight right if the character is changed somewhere else (the island's Quick Settings).
        void OnChanged(string key)
        {
            if (key == Preferences.Key.CharacterID) Refresh();
        }
        Store.Changed += OnChanged;
        addCleanup(() => Store.Changed -= OnChanged);
    }

    // MARK: - My Stickers

    public static void Stickers(StackPanel page, SettingsWindow window, Action<Action> addCleanup)
    {
        var folder = AppServices.Stickers;
        page.Children.Add(UI.Title("My Stickers"));
        page.Children.Add(UI.Subtitle("Turn a photo into a round, bouncy sticker. Your photos stay on this PC."));

        var stickers = folder.Stickers.OrderByDescending(s => s.Modified).ToList();
        if (stickers.Count == 0)
        {
            page.Children.Add(UI.Card(
                new TextBlock { Text = "Make your first sticker", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 2) },
                UI.Note("Click New Photo Sticker below and pick a photo, or just drop a photo onto this window. You'll crop it into a round face, and it will bounce and swing at the top of your screen.")));
        }
        else
        {
            var list = new StackPanel();
            foreach (var sticker in stickers) list.Children.Add(StickerRow(sticker, window));
            page.Children.Add(UI.Card(list));
        }

        page.Children.Add(UI.Heading("New sticker"));
        page.Children.Add(UI.Card(
            UI.Row("From a photo", UI.Button("New Photo Sticker…", () => NewPhotoSticker(window), accent: true),
                   "Pick a photo (JPEG, PNG, HEIC…). You'll crop it into a circle with a ring around it."),
            UI.Row("A ready-made picture", UI.Button("Add Picture…", () => AddPicture(window)),
                   "A PNG with a see-through background works best. Add “name-blink.png” and “name-happy.png” next to it for extra faces."),
            UI.Row("Where they're kept", UI.Button("Open Folder", () => OpenFolder(folder.Folder)),
                   "Each sticker is a folder here, in the same format as SpiderNotch for Mac.")));

        // Drop a photo onto the window to make a sticker from it.
        page.AllowDrop = true;
        page.Background = Brushes.Transparent;
        page.DragOver += (_, e) =>
        {
            e.Effects = ImageFiles(e.Data).Any() ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        page.Drop += (_, e) =>
        {
            if (ImageFiles(e.Data).FirstOrDefault() is { } path) PhotoStickerEditor.ShowNew(window, path);
            e.Handled = true;
        };

        void OnStickersChanged() => window.Dispatcher.BeginInvoke(window.Reload, DispatcherPriority.Background);
        void OnCharacterChanged(string key)
        {
            if (key == Preferences.Key.CharacterID) OnStickersChanged();
        }
        AppServices.StickersChanged += OnStickersChanged;
        Store.Changed += OnCharacterChanged;
        addCleanup(() =>
        {
            AppServices.StickersChanged -= OnStickersChanged;
            Store.Changed -= OnCharacterChanged;
        });
    }

    private static UIElement StickerRow(MySticker sticker, SettingsWindow window)
    {
        var isCurrent = Characters.CurrentID == sticker.CharacterID;
        var row = new DockPanel { Margin = new Thickness(0, 8, 0, 8) };
        var picture = new Image { Width = 64, Height = 64, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 14, 0) };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        Tiles.LoadLater(picture, sticker.CharacterID);
        row.Children.Add(picture);

        var buttons = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        var use = UI.Button(isCurrent ? "In Use" : "Use as My Character", () =>
        {
            Characters.Select(sticker.CharacterID);
            AppServices.PostDemo(sticker.CharacterID);
        }, accent: !isCurrent);
        use.IsEnabled = !isCurrent;
        buttons.Children.Add(use);
        buttons.Children.Add(UI.Button("Try on Notch", () => AppServices.PostDemo(sticker.CharacterID)));
        if (sticker.IsPhoto && sticker.SourceFile != null)
        {
            buttons.Children.Add(UI.Button("Edit…", () => PhotoStickerEditor.ShowEdit(window, sticker)));
        }
        buttons.Children.Add(UI.Button("Rename…", () =>
        {
            if (Dialogs.Ask(window, "Rename Sticker", "A new name for this sticker:", sticker.Name, "Rename") is { } name)
            {
                StickerTools.Rename(sticker, name);
            }
        }));
        buttons.Children.Add(UI.Button("Delete…", () =>
        {
            var message = $"Delete “{sticker.Name}”? It goes to the Recycle Bin, so you can still get it back."
                          + (isCurrent ? "\n\nIt's your character right now: the spider takes its place." : "");
            if (Dialogs.Confirm(window, "Delete Sticker", message)) StickerTools.Delete(sticker);
        }));
        foreach (var child in buttons.Children.OfType<FrameworkElement>()) child.Margin = new Thickness(0, 0, 6, 6);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(new TextBlock { Text = sticker.Name, FontSize = 15, FontWeight = FontWeights.SemiBold });
        if (isCurrent) title.Children.Add(new TextBlock { Text = "  ·  your character", FontSize = 13, Opacity = 0.65, VerticalAlignment = VerticalAlignment.Bottom });
        text.Children.Add(title);
        text.Children.Add(UI.Note(sticker.IsPhoto ? "Photo sticker" : "Picture"));
        text.Children.Add(buttons);
        row.Children.Add(text);
        return row;
    }

    private static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".jfif", ".heic", ".heif", ".webp", ".bmp", ".gif", ".tif", ".tiff" };

    private static IEnumerable<string> ImageFiles(IDataObject data) =>
        Island.CocoonActions.Paths(data).Where(p => File.Exists(p) && ImageExtensions.Contains(Path.GetExtension(p).ToLowerInvariant()));

    private const string ImageFilter = "Pictures|*.png;*.jpg;*.jpeg;*.jfif;*.heic;*.heif;*.webp;*.bmp;*.gif;*.tif;*.tiff|All files|*.*";

    public static void NewPhotoSticker(Window owner)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose a Photo",
            Filter = ImageFilter,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dialog.ShowDialog(owner) == true) PhotoStickerEditor.ShowNew(owner, dialog.FileName);
    }

    private static void AddPicture(Window owner)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Add a Ready-Made Picture",
            Filter = "PNG pictures|*.png|" + ImageFilter,
            Multiselect = true,
        };
        if (dialog.ShowDialog(owner) != true) return;
        MySticker? last = null;
        foreach (var path in dialog.FileNames)
        {
            try
            {
                last = StickerTools.AddPicture(path);
            }
            catch (Exception error)
            {
                Dialogs.Problem(owner, "Couldn't Add the Picture", $"{Path.GetFileName(path)}: {error.Message}");
            }
        }
        if (last != null) AppServices.PostDemo(last.CharacterID);
    }

    internal static void OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch
        {
            // Opening it below says what's wrong.
        }
        AppServices.Open(folder);
    }

    // MARK: - Character Style

    public static void Style(StackPanel page, Action<Action> addCleanup)
    {
        var header = new DockPanel();
        var test = UI.Button("Test on Notch", () => AppServices.PostDemo(Characters.CurrentID));
        DockPanel.SetDock(test, Dock.Right);
        test.VerticalAlignment = VerticalAlignment.Top;
        test.Margin = new Thickness(0, 6, 0, 0);
        header.Children.Add(test);
        var titles = new StackPanel();
        titles.Children.Add(UI.Title("Character Style"));
        titles.Children.Add(UI.Subtitle("Changes apply to every character, straight away."));
        header.Children.Add(titles);
        page.Children.Add(header);

        var preview = new CharacterPreview(Characters.CurrentID, 520, 230) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) };
        page.Children.Add(preview);

        page.Children.Add(UI.Card(
            UI.Toggle("Show sticker", Preferences.Key.StickerVisible, "Off: only the island appears when you point at the top of the screen."),
            UI.Toggle("Sticker animation", Preferences.Key.StickerAnimated, "Off: the character hangs still (no floating, swinging or bouncing)."),
            UI.Row($"Character: {Characters.DisplayName(Characters.CurrentID)}",
                   UI.Buttons(UI.Button("Characters…", () => SettingsWindow.ShowSection("characters")),
                              UI.Button("My Stickers…", () => SettingsWindow.ShowSection("stickers"))),
                   "Choose a character or your own photo.")));

        page.Children.Add(UI.Heading("Size and speed"));
        page.Children.Add(UI.Card(
            UI.Slider("Sticker size", Preferences.Key.StickerSize, 48, 140, UI.Points),
            UI.Slider("Animation speed", Preferences.Key.AnimationSpeed, 0.5, 1.8, UI.Times)));

        page.Children.Add(UI.Heading("Entrance and exit"));
        page.Children.Add(UI.Card(
            UI.Choice("Style", Preferences.Key.Entrance,
                      Enum.GetValues<EntranceStyle>().Select(s => (Names.Of(s), Names.Title(s))),
                      "How the character comes out, and goes back in.")));

        page.Children.Add(UI.Heading("Movement"));
        page.Children.Add(UI.Card(
            UI.Slider("Floating", Preferences.Key.FloatAmount, 0, 2, UI.Percent),
            UI.Slider("Swing", Preferences.Key.Swing, 0, 2, UI.Percent),
            UI.Slider("Bounciness", Preferences.Key.Bounce, 0, 1, UI.Percent),
            UI.Slider("Thread length", Preferences.Key.WebLength, 30, 220, UI.Points, "Only for “Drop on a Thread”.")));

        page.Children.Add(UI.Heading("Look and position"));
        page.Children.Add(UI.Card(
            UI.Choice("Border", Preferences.Key.Border, Enum.GetValues<BorderStyle>().Select(s => (Names.Of(s), Names.Title(s)))),
            UI.Segmented("Position",
                         Enum.GetValues<StickerPosition>().Select(p => (p, Names.Title(p))).ToList(),
                         () => Names.Parse(Store.GetString(Preferences.Key.Position), StickerPosition.Center),
                         p => Store.Set(Preferences.Key.Position, Names.Of(p)),
                         "Hang from the middle of the pretend notch, or near its left or right corner."),
            UI.Slider("Fine-tune", Preferences.Key.StickerOffsetX, -120, 120, v => $"{Math.Round(v):+0;-0;0}",
                      "Moves it a little further left or right.")));

        // The preview follows every change (after a moment, so dragging a slider stays smooth).
        Later? pending = null;
        void OnChanged(string key)
        {
            if (key == Preferences.Key.CharacterID)
            {
                preview.Show(Characters.CurrentID);
                return;
            }
            pending?.Cancel();
            pending = Later.Run(0.25, () => preview.Reload());
        }
        Store.Changed += OnChanged;
        addCleanup(() =>
        {
            Store.Changed -= OnChanged;
            pending?.Cancel();
        });
    }
}

/// <summary>The character tiles in the Characters grid.</summary>
internal static class Tiles
{
    public static Border Make(string id, string name, Action select, Action use)
    {
        var picture = new Image { Width = 64, Height = 64, Stretch = Stretch.Uniform, Margin = new Thickness(0, 4, 0, 4) };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        LoadLater(picture, id);
        var stack = new StackPanel();
        stack.Children.Add(picture);
        stack.Children.Add(new TextBlock
        {
            Text = name,
            FontSize = 12,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(2, 0, 2, 2),
        });
        var tile = new Border
        {
            Width = 104,
            Height = 104,
            Margin = new Thickness(0, 0, 8, 8),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(2),
            Padding = new Thickness(4),
            Child = stack,
            Cursor = Cursors.Hand,
            ToolTip = name,
        };
        tile.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount >= 2) use();
            else select();
            e.Handled = true;
        };
        Highlight(tile, false, false);
        return tile;
    }

    public static void Highlight(Border tile, bool selected, bool current)
    {
        tile.BorderBrush = selected ? SystemColors.HighlightBrush : current ? new SolidColorBrush(Color.FromArgb(120, 128, 128, 128)) : Brushes.Transparent;
        tile.Background = selected ? new SolidColorBrush(Color.FromArgb(36, SystemColors.HighlightColor.R, SystemColors.HighlightColor.G, SystemColors.HighlightColor.B))
                                   : new SolidColorBrush(Color.FromArgb(14, 128, 128, 128));
    }

    /// <summary>Loads the thumbnail once the window has drawn, so opening the grid stays quick.</summary>
    public static void LoadLater(Image image, string characterID)
    {
        image.Dispatcher.BeginInvoke(() =>
        {
            try
            {
                image.Source = Characters.Thumbnail(characterID);
            }
            catch (Exception error)
            {
                Log.Write($"Thumbnail for {characterID} failed: {error.Message}");
            }
        }, DispatcherPriority.Background);
    }
}
