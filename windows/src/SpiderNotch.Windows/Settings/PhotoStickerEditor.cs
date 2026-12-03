// PhotoStickerEditor.cs
// Makes a round photo sticker (the Windows side of the Mac's PhotoEditor):
// drag the photo to move it, scroll to zoom, pick the circle size, the
// background and the ring, then save. The preview is the real sticker drawn
// by PhotoStickerArt, so what you see is what you get. The photo is never
// stretched: it only moves and scales evenly.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SpiderNotch.Core;
using SpiderNotch.Windows.Stage;

namespace SpiderNotch.Windows.Settings;

internal sealed class PhotoStickerEditor : Window
{
    private const double PreviewSize = 340;

    private static readonly string?[] FillChoices = { null, "#FFFFFF", "#FFE3EC", "#FFE8D1", "#FFF6C7", "#DDF7E3", "#DCEEFF", "#EADFFF", "#2B2B3A" };
    private static readonly string[] RingChoices = { "#FFFFFF", "#FF8FB4", "#FFC94D", "#7FD6A8", "#7DB8FF", "#B79CFF", "#2B2B3A" };

    private readonly string? existingID;
    private BitmapSource photo;
    /// <summary>A smaller copy of the photo for the live preview (drawing the full photo on every move is slow).</summary>
    private BitmapSource previewPhoto;
    private PhotoStickerEdit edit;

    private readonly Image preview = new() { Width = PreviewSize, Height = PreviewSize };
    private readonly TextBox nameBox = new() { MinWidth = 240, Padding = new Thickness(4, 3, 4, 3) };
    private readonly Slider zoom = new() { Minimum = 0.5, Maximum = 6, Width = 220 };
    private readonly Slider circle = new() { Minimum = 0.3, Maximum = 0.95, Width = 220 };
    private readonly ComboBox ringStyle = new() { MinWidth = 160 };
    private readonly WrapPanel fillSwatches = new();
    private readonly WrapPanel ringSwatches = new();
    private Point? dragStart;
    private PhotoStickerEdit dragStartEdit = new();
    private bool updating;

    /// <summary>Opens the editor for a new sticker made from this photo.</summary>
    public static void ShowNew(Window owner, string path)
    {
        var picture = StickerArt.LoadPhoto(path, 4096);
        if (picture == null)
        {
            Dialogs.Problem(owner, "Can't Open the Photo", $"“{Path.GetFileName(path)}” isn't a picture SpiderNotch can open. Try a JPEG or PNG.");
            return;
        }
        var name = AppServices.Stickers.UniqueName(StickerFolder.CleanName(Path.GetFileNameWithoutExtension(path)));
        new PhotoStickerEditor(owner, null, name, picture, new PhotoStickerEdit()).ShowDialog();
    }

    /// <summary>Opens the editor for a photo sticker you made before.</summary>
    public static void ShowEdit(Window owner, MySticker sticker)
    {
        if (StickerTools.SourcePhoto(sticker) is not { } picture)
        {
            Dialogs.Problem(owner, "Can't Edit This Sticker", "Its original photo is missing. Make a new sticker from the photo instead.");
            return;
        }
        new PhotoStickerEditor(owner, sticker.ID, sticker.Name, picture, sticker.Edit ?? new PhotoStickerEdit()).ShowDialog();
    }

    private PhotoStickerEditor(Window owner, string? existingID, string name, BitmapSource photo, PhotoStickerEdit edit)
    {
        this.existingID = existingID;
        this.photo = photo;
        previewPhoto = StickerArt.ScaledToMaxSide(photo, 1024);
        this.edit = edit;
        Owner = owner;
        Title = existingID == null ? "New Photo Sticker" : "Edit Photo Sticker";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        nameBox.Text = name;
        AllowDrop = true;

        // Left: the sticker, on a checkerboard so see-through parts show.
        var stage = new Border
        {
            Width = PreviewSize + 24,
            Height = PreviewSize + 24,
            CornerRadius = new CornerRadius(12),
            Background = Checkerboard(),
            Child = preview,
            Cursor = Cursors.SizeAll,
            ToolTip = "Drag to move · Scroll to zoom",
        };
        RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.HighQuality);
        stage.MouseLeftButtonDown += (_, e) =>
        {
            dragStart = e.GetPosition(preview);
            dragStartEdit = this.edit;
            stage.CaptureMouse();
            e.Handled = true;
        };
        stage.MouseMove += (_, e) =>
        {
            if (dragStart is not { } start || e.LeftButton != MouseButtonState.Pressed) return;
            var now = e.GetPosition(preview);
            Move(now.X - start.X, now.Y - start.Y);
        };
        stage.MouseLeftButtonUp += (_, _) =>
        {
            dragStart = null;
            stage.ReleaseMouseCapture();
        };
        stage.MouseWheel += (_, e) =>
        {
            var factor = Math.Pow(1.1, e.Delta / 120.0);
            Change(this.edit with { Zoom = Math.Clamp(this.edit.Zoom * factor, zoom.Minimum, zoom.Maximum) });
            e.Handled = true;
        };

        var left = new StackPanel { Margin = new Thickness(20, 20, 10, 20) };
        left.Children.Add(stage);
        left.Children.Add(UI.Note("Drag to move · Scroll to zoom · Drop another photo to replace it"));
        var photoButtons = UI.Buttons(UI.Button("Reset", ResetCrop), UI.Button("Another Photo…", PickAnotherPhoto));
        left.Children.Add(photoButtons);

        // Right: the settings.
        var right = new StackPanel { Margin = new Thickness(10, 20, 20, 20), Width = 330 };
        right.Children.Add(Label("Name"));
        right.Children.Add(nameBox);
        right.Children.Add(Label("Zoom"));
        right.Children.Add(zoom);
        right.Children.Add(Label("Circle size"));
        right.Children.Add(circle);
        right.Children.Add(Label("Background"));
        right.Children.Add(fillSwatches);
        right.Children.Add(Label("Ring"));
        right.Children.Add(ringStyle);
        right.Children.Add(ringSwatches);
        right.Children.Add(UI.Note("Photos stay on this PC. The face is never stretched: it only bounces, floats and swings.", 0.6));
        if (edit.RemoveBackground)
        {
            right.Children.Add(UI.Note("This sticker had its background removed on a Mac. Saving it here keeps the background.", 0.6));
        }

        var save = UI.Button(existingID == null ? "Make Sticker" : "Save", Save, accent: true);
        save.IsDefault = true;
        var cancel = UI.Button("Cancel", Close);
        cancel.IsCancel = true;
        var bottom = UI.Buttons(save, cancel);
        bottom.HorizontalAlignment = HorizontalAlignment.Right;
        bottom.Margin = new Thickness(0, 18, 0, 0);
        right.Children.Add(bottom);

        var layout = new StackPanel { Orientation = Orientation.Horizontal };
        layout.Children.Add(left);
        layout.Children.Add(right);
        Content = layout;

        foreach (var style in RingStyles.All) ringStyle.Items.Add(RingStyles.Title(style));
        foreach (var fill in FillChoices) fillSwatches.Children.Add(Swatch(fill, () => Change(this.edit with { FillColor = fill }), () => this.edit.FillColor == fill));
        foreach (var ring in RingChoices) ringSwatches.Children.Add(Swatch(ring, () => Change(this.edit with { RingColor = ring }), () => string.Equals(this.edit.RingColor, ring, StringComparison.OrdinalIgnoreCase)));

        zoom.ValueChanged += (_, e) =>
        {
            if (!updating) Change(this.edit with { Zoom = e.NewValue });
        };
        circle.ValueChanged += (_, e) =>
        {
            if (!updating) Change(this.edit with { CropSize = e.NewValue });
        };
        ringStyle.SelectionChanged += (_, _) =>
        {
            if (!updating && ringStyle.SelectedIndex >= 0) Change(this.edit with { RingStyle = RingStyles.All[ringStyle.SelectedIndex] });
        };

        DragOver += (_, e) =>
        {
            e.Effects = Island.CocoonActions.Paths(e.Data).Any(File.Exists) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        Drop += (_, e) =>
        {
            if (Island.CocoonActions.Paths(e.Data).FirstOrDefault(File.Exists) is { } path) ReplacePhoto(path);
            e.Handled = true;
        };

        Refresh();
        // Drawn again once the window knows the display scaling, so the preview is sharp.
        Loaded += (_, _) => Refresh();
    }

    private static TextBlock Label(string text) => new() { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 4) };

    /// <summary>Moves the photo by a drag in the preview (y down; the edit's offsetY goes up).</summary>
    private void Move(double dx, double dy)
    {
        // Preview pixels → sticker pixels → the edit's units (the inner circle's diameter / crop size).
        var output = (double)PhotoStickerGeometry.OutputSize;
        var outer = output / 2 - 2;
        var inner = Math.Max(outer - RingStyles.Width(dragStartEdit.RingStyle, output), 1) * 2;
        var toOutput = output / PreviewSize;
        var crop = Math.Max(dragStartEdit.CropSize, 0.05);
        Change(dragStartEdit with
        {
            OffsetX = dragStartEdit.OffsetX + dx * toOutput * crop / inner,
            OffsetY = dragStartEdit.OffsetY - dy * toOutput * crop / inner,
        });
    }

    private void Change(PhotoStickerEdit changed)
    {
        edit = changed;
        Refresh();
    }

    private void Refresh()
    {
        updating = true;
        zoom.Value = edit.Zoom;
        circle.Value = edit.CropSize;
        ringStyle.SelectedIndex = Math.Max(Array.IndexOf(RingStyles.All, edit.RingStyle), 0);
        updating = false;
        foreach (var swatch in fillSwatches.Children.OfType<ToggleButton>().Concat(ringSwatches.Children.OfType<ToggleButton>()))
        {
            if (swatch.Tag is Func<bool> isChosen) swatch.IsChecked = isChosen();
        }
        try
        {
            preview.Source = PhotoStickerArt.Render(previewPhoto, edit, (int)Math.Round(PreviewSize * VisualScale()));
        }
        catch (Exception error)
        {
            Log.Write($"Sticker preview failed: {error.Message}");
        }
    }

    private double VisualScale()
    {
        var scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        return Math.Clamp(scale, 1, 3);
    }

    private ToggleButton Swatch(string? hex, Action choose, Func<bool> isChosen)
    {
        var color = HexColor.Parse(hex) is { } c ? Color.FromRgb(c.R, c.G, c.B) : (Color?)null;
        var dot = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(11),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(90, 128, 128, 128)),
            Background = color is { } solid ? new SolidColorBrush(solid) : Checkerboard(6),
        };
        var button = new ToggleButton
        {
            Content = dot,
            Padding = new Thickness(3),
            Margin = new Thickness(0, 0, 6, 6),
            Tag = isChosen,
            ToolTip = hex ?? "See-through",
        };
        button.Click += (_, _) => choose();
        return button;
    }

    private static Brush Checkerboard(double cell = 10)
    {
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2)), null, new RectangleGeometry(new Rect(0, 0, cell * 2, cell * 2))));
        var dark = new GeometryGroup();
        dark.Children.Add(new RectangleGeometry(new Rect(0, 0, cell, cell)));
        dark.Children.Add(new RectangleGeometry(new Rect(cell, cell, cell, cell)));
        drawing.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0xD9, 0xD9, 0xD9)), null, dark));
        var brush = new DrawingBrush(drawing)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, cell * 2, cell * 2),
            ViewportUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        return brush;
    }

    private void ResetCrop() => Change(edit with { Zoom = 1, CropSize = 0.72, OffsetX = 0, OffsetY = 0 });

    private void PickAnotherPhoto()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose a Photo",
            Filter = "Pictures|*.png;*.jpg;*.jpeg;*.jfif;*.heic;*.heif;*.webp;*.bmp;*.gif;*.tif;*.tiff|All files|*.*",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dialog.ShowDialog(this) == true) ReplacePhoto(dialog.FileName);
    }

    private void ReplacePhoto(string path)
    {
        if (StickerArt.LoadPhoto(path, 4096) is not { } picture)
        {
            Dialogs.Problem(this, "Can't Open the Photo", $"“{Path.GetFileName(path)}” isn't a picture SpiderNotch can open.");
            return;
        }
        photo = picture;
        previewPhoto = StickerArt.ScaledToMaxSide(picture, 1024);
        ResetCrop();
    }

    private void Save()
    {
        try
        {
            Cursor = Cursors.Wait;
            // The kept original is at most 2048 pixels on its longer side (plenty for editing again).
            var source = StickerArt.ScaledToMaxSide(photo, 2048);
            var sticker = StickerTools.SavePhotoSticker(existingID, nameBox.Text, source, edit);
            if (existingID == null) AppServices.PostDemo(sticker.CharacterID);
            Close();
        }
        catch (Exception error)
        {
            Log.Write($"Saving the sticker failed: {error}");
            Dialogs.Problem(this, "Couldn't Save the Sticker", error.Message);
        }
        finally
        {
            Cursor = null;
        }
    }
}
