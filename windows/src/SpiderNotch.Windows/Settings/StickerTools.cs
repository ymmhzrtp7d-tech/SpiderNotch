// StickerTools.cs
// Making and changing your own stickers (the Windows side of the Mac's
// StickerStore + PhotoSticker): adding a ready-made picture, drawing a round
// photo sticker, saving them in the same folder format as the Mac (so a
// Stickers folder copied between the two works), and deleting them to the
// Recycle Bin.

using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SpiderNotch.Core;
using SpiderNotch.Windows.Stage;

namespace SpiderNotch.Windows.Settings;

internal static class StickerTools
{
    private static StickerFolder Folder => AppServices.Stickers;

    /// <summary>A new sticker ID, in the Mac's style (an upper-case UUID).</summary>
    public static string NewID() => Guid.NewGuid().ToString("D").ToUpperInvariant();

    /// <summary>Adds a ready-made picture (a PNG with a see-through background works best) as a sticker.</summary>
    public static MySticker AddPicture(string path)
    {
        var original = StickerArt.LoadPhoto(path, 4096) ?? throw new InvalidOperationException("This picture can't be opened.");
        if (StickerArt.Prepare(original) == null) throw new InvalidOperationException("This picture is completely see-through.");
        var id = NewID();
        var now = DateTime.UtcNow;
        var sticker = new MySticker
        {
            ID = id,
            Name = Folder.UniqueName(StickerFolder.CleanName(Path.GetFileNameWithoutExtension(path))),
            Kind = MySticker.KindPicture,
            Created = now,
            Modified = now,
        };
        Directory.CreateDirectory(Folder.FolderFor(id));
        AtomicFile.WriteAllBytes(Folder.StickerPath(id), StickerArt.PngData(StickerArt.ScaledToMaxSide(original, 1024)));
        CopyExtraFaces(path, original, id);
        Folder.Save(sticker);
        AppServices.PostStickersChanged();
        return sticker;
    }

    /// <summary>"cat.png" may come with "cat-blink.png" and "cat-happy.png": copy them too, if they're the same size.</summary>
    private static void CopyExtraFaces(string path, BitmapSource original, string id)
    {
        var folder = Path.GetDirectoryName(path) ?? "";
        var name = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);
        foreach (var face in new[] { "blink", "happy" })
        {
            foreach (var suffix in new[] { face, char.ToUpperInvariant(face[0]) + face[1..] })
            {
                foreach (var joiner in new[] { "-", "_", " " })
                {
                    var candidate = Path.Combine(folder, $"{name}{joiner}{suffix}{extension}");
                    if (!File.Exists(candidate)) continue;
                    var picture = StickerArt.LoadPhoto(candidate, 4096);
                    if (picture == null || picture.PixelWidth != original.PixelWidth || picture.PixelHeight != original.PixelHeight) continue;
                    AtomicFile.WriteAllBytes(Folder.FacePath(id, face), StickerArt.PngData(StickerArt.ScaledToMaxSide(picture, 1024)));
                    goto NextFace;
                }
            }
            NextFace:;
        }
    }

    /// <summary>Saves a photo sticker made in the editor. Pass <paramref name="existingID"/> to update one.</summary>
    public static MySticker SavePhotoSticker(string? existingID, string name, BitmapSource source, PhotoStickerEdit edit)
    {
        var id = existingID ?? NewID();
        var now = DateTime.UtcNow;
        var sticker = (existingID == null ? null : Folder.Sticker(existingID))
                      ?? new MySticker { ID = id, Created = now, Kind = MySticker.KindPhoto };
        var rendered = PhotoStickerArt.Render(source, edit);
        Directory.CreateDirectory(Folder.FolderFor(id));
        // Keep the photo (so you can edit the sticker later): JPEG unless it's see-through.
        var transparent = StickerArt.HasTransparency(source);
        var sourceName = transparent ? "source.png" : "source.jpg";
        if (sticker.SourceFile is { } old && old != sourceName)
        {
            try { File.Delete(Path.Combine(Folder.FolderFor(id), old)); } catch { /* an old copy left behind is harmless */ }
        }
        AtomicFile.WriteAllBytes(Path.Combine(Folder.FolderFor(id), sourceName), transparent ? StickerArt.PngData(source) : StickerArt.JpegData(source));
        AtomicFile.WriteAllBytes(Folder.StickerPath(id), StickerArt.PngData(rendered));
        var saved = sticker with
        {
            Name = StickerFolder.CleanName(name),
            Kind = MySticker.KindPhoto,
            Modified = now,
            Edit = edit,
            SourceFile = sourceName,
        };
        Folder.Save(saved);
        Characters.ForgetThumbnail(saved.CharacterID);
        AppServices.PostStickersChanged();
        if (Characters.CurrentID == saved.CharacterID) AppServices.PostStickerChanged();
        return saved;
    }

    /// <summary>The original photo of a photo sticker (to edit it again).</summary>
    public static BitmapSource? SourcePhoto(MySticker sticker) =>
        sticker.SourceFile is { } file ? StickerArt.LoadPhoto(Path.Combine(Folder.FolderFor(sticker.ID), file)) : null;

    /// <summary>Moves a sticker to the Recycle Bin (so it can be brought back).</summary>
    public static void Delete(MySticker sticker)
    {
        var folder = Folder.FolderFor(sticker.ID);
        try
        {
            if (Directory.Exists(folder))
            {
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(folder,
                    Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                    Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            }
        }
        catch (Exception error)
        {
            Log.Write($"Couldn't move sticker to the Recycle Bin: {error.Message}");
        }
        Folder.Delete(sticker.ID); // whatever is left
        Characters.ForgetThumbnail(sticker.CharacterID);
        if (Characters.CurrentID == sticker.CharacterID) Characters.Select(Preferences.Default.CharacterID);
        AppServices.PostStickersChanged();
    }

    public static void Rename(MySticker sticker, string name)
    {
        Folder.Rename(sticker.ID, name);
        AppServices.PostStickersChanged();
    }
}

/// <summary>Draws a round photo sticker (a port of the Mac's PhotoSticker.render).</summary>
internal static class PhotoStickerArt
{
    public static BitmapSource Render(BitmapSource photo, PhotoStickerEdit edit, int size = PhotoStickerGeometry.OutputSize)
    {
        double side = size;
        var ringWidth = RingStyles.Width(edit.RingStyle, side);
        var center = new Point(side / 2, side / 2);
        var outerRadius = side / 2 - 2;
        var innerRadius = outerRadius - ringWidth;
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var context = visual.RenderOpen())
        {
            // 1. Inside the circle: the background colour, then the photo.
            context.PushClip(new EllipseGeometry(center, innerRadius, innerRadius));
            if (HexColor.Parse(edit.FillColor) is { } fill)
            {
                context.DrawRectangle(new SolidColorBrush(Color.FromRgb(fill.R, fill.G, fill.B)), null, new Rect(0, 0, side, side));
            }
            var frame = PhotoStickerGeometry.PhotoFrame(photo.PixelWidth, photo.PixelHeight, edit, innerRadius * 2, new PointD(center.X, center.Y));
            context.DrawImage(photo, new Rect(frame.X, frame.Y, frame.Width, frame.Height));
            context.Pop();

            // 2. The ring.
            if (edit.RingStyle != "none" && ringWidth > 0)
            {
                var ringColor = HexColor.Parse(edit.RingColor) is { } ring ? Color.FromRgb(ring.R, ring.G, ring.B) : Colors.White;
                var middle = innerRadius + ringWidth / 2;
                context.DrawEllipse(null, new Pen(new SolidColorBrush(ringColor), ringWidth), center, middle, middle);
                if (edit.RingStyle == "double")
                {
                    // A thin white line in the middle of the band: two rings.
                    context.DrawEllipse(null, new Pen(Brushes.White, ringWidth * 0.24), center, middle, middle);
                }
                else if (edit.RingStyle == "dotted")
                {
                    // White polka dots around the band.
                    var count = Math.Max(12, (int)(2 * Math.PI * middle / (ringWidth * 1.7)));
                    var dot = ringWidth * 0.24;
                    var dots = new SolidColorBrush(Color.FromArgb(242, 255, 255, 255));
                    for (var index = 0; index < count; index++)
                    {
                        var angle = index / (double)count * 2 * Math.PI;
                        context.DrawEllipse(dots, null, new Point(center.X + Math.Cos(angle) * middle, center.Y + Math.Sin(angle) * middle), dot, dot);
                    }
                }
            }
        }
        return StickerArt.Render(visual, size, size);
    }
}
