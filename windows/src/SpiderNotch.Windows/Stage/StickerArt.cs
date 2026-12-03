// StickerArt.cs
// Picture helpers shared by every character (a port of the Mac's StickerArt.swift):
// loading files, cutting a strip into faces, trimming away empty transparent
// edges, finding where the thread attaches, resizing, and drawing the sticker
// edge (white, outline or glow) around a character.

using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SpiderNotch.Core;

namespace SpiderNotch.Windows.Stage;

/// <summary>A character that's ready to show.</summary>
internal sealed record Sticker(BitmapSource Image, BitmapSource? Blink, BitmapSource? Happy, PointD Anchor, bool IsPhoto)
{
    public double AspectRatio => Image.PixelWidth / (double)Math.Max(Image.PixelHeight, 1);
    public StickerShape Shape => new(AspectRatio, Anchor, IsPhoto);
}

internal static class StickerArt
{
    // MARK: - Loading

    /// <summary>Reads a picture file at full resolution (null if it can't be read).</summary>
    public static BitmapSource? Load(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            return Freeze(ToPbgra(frame));
        }
        catch (Exception error)
        {
            Log.Write($"Couldn't read picture {Path.GetFileName(path)}: {error.Message}");
            return null;
        }
    }

    /// <summary>
    /// Reads a photo the right way up (cameras save many photos sideways with a
    /// "rotate me" note), at most <paramref name="maxPixels"/> on its longest side.
    /// </summary>
    public static BitmapSource? LoadPhoto(string path, int maxPixels = 2048)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            BitmapSource image = frame;
            var orientation = 1;
            try
            {
                if (frame.Metadata is BitmapMetadata metadata && metadata.GetQuery("System.Photo.Orientation") is ushort value)
                {
                    orientation = value;
                }
            }
            catch
            {
                // No orientation note: the picture is the right way up.
            }
            image = Orient(image, orientation);
            image = ScaledToMaxSide(ToPbgra(image), maxPixels);
            return Freeze(image);
        }
        catch (Exception error)
        {
            Log.Write($"Couldn't read photo {Path.GetFileName(path)}: {error.Message}");
            return null;
        }
    }

    private static BitmapSource Orient(BitmapSource image, int orientation)
    {
        // EXIF orientation: 1 normal, 2 mirrored, 3 upside down, 4 flipped, 5–8 sideways.
        var transform = new TransformGroup();
        switch (orientation)
        {
            case 2: transform.Children.Add(new ScaleTransform(-1, 1)); break;
            case 3: transform.Children.Add(new RotateTransform(180)); break;
            case 4: transform.Children.Add(new ScaleTransform(1, -1)); break;
            case 5: transform.Children.Add(new ScaleTransform(-1, 1)); transform.Children.Add(new RotateTransform(270)); break;
            case 6: transform.Children.Add(new RotateTransform(90)); break;
            case 7: transform.Children.Add(new ScaleTransform(-1, 1)); transform.Children.Add(new RotateTransform(90)); break;
            case 8: transform.Children.Add(new RotateTransform(270)); break;
            default: return image;
        }
        return new TransformedBitmap(image, transform);
    }

    /// <summary>Cuts a horizontal strip of equal-width frames (open | blink | happy) apart.</summary>
    public static IReadOnlyList<BitmapSource> SplitStrip(BitmapSource strip, int count)
    {
        if (count <= 1) return new[] { strip };
        var frameWidth = strip.PixelWidth / count;
        if (frameWidth <= 0) return new[] { strip };
        return Enumerable.Range(0, count)
            .Select(index => (BitmapSource)Freeze(new CroppedBitmap(strip, new Int32Rect(index * frameWidth, 0, frameWidth, strip.PixelHeight))))
            .ToList();
    }

    // MARK: - Preparing a picture

    /// <summary>
    /// Trims the transparent edges and finds where the thread should attach.
    /// Extra faces (blink, happy) get exactly the same trim so they line up.
    /// </summary>
    public static Sticker? Prepare(BitmapSource source, BitmapSource? blink = null, BitmapSource? happy = null, bool isPhoto = false)
    {
        var width = source.PixelWidth;
        var height = source.PixelHeight;
        if (width <= 0 || height <= 0) return null;
        // Measure a small copy: much faster, and plenty accurate for this.
        var scale = StickerTrim.MeasureScale(width, height);
        var small = scale < 1 ? Resize(source, scale) : ToPbgra(source);
        var alpha = AlphaValues(small);
        var result = StickerTrim.Measure(alpha, small.PixelWidth, small.PixelHeight, width, height);
        if (result is not { } trim) return null; // completely transparent
        var crop = new Int32Rect(trim.CropX, trim.CropY, trim.CropWidth, trim.CropHeight);
        return new Sticker(Crop(source, crop), MatchingFace(blink, source, crop), MatchingFace(happy, source, crop), trim.Anchor, isPhoto);
    }

    /// <summary>An extra face only counts if it's the same size as the main picture.</summary>
    private static BitmapSource? MatchingFace(BitmapSource? face, BitmapSource source, Int32Rect crop)
    {
        if (face == null || face.PixelWidth != source.PixelWidth || face.PixelHeight != source.PixelHeight) return null;
        return Crop(face, crop);
    }

    private static BitmapSource Crop(BitmapSource image, Int32Rect rect)
    {
        if (rect.X == 0 && rect.Y == 0 && rect.Width == image.PixelWidth && rect.Height == image.PixelHeight) return image;
        return Freeze(new CroppedBitmap(image, rect));
    }

    /// <summary>The transparency (0–255) of every pixel, row 0 = the top row.</summary>
    private static byte[] AlphaValues(BitmapSource image)
    {
        var pixels = Pixels(image);
        var alpha = new byte[image.PixelWidth * image.PixelHeight];
        for (var i = 0; i < alpha.Length; i++) alpha[i] = pixels[i * 4 + 3];
        return alpha;
    }

    // MARK: - Pixels

    public static BitmapSource ToPbgra(BitmapSource image) =>
        image.Format == PixelFormats.Pbgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);

    /// <summary>The picture's pixels as premultiplied BGRA bytes.</summary>
    public static byte[] Pixels(BitmapSource image)
    {
        var converted = ToPbgra(image);
        var stride = converted.PixelWidth * 4;
        var pixels = new byte[stride * converted.PixelHeight];
        converted.CopyPixels(pixels, stride, 0);
        return pixels;
    }

    public static BitmapSource FromPixels(byte[] pixels, int width, int height) =>
        Freeze(BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4));

    public static bool HasTransparency(BitmapSource image)
    {
        if (!image.Format.ToString().Contains('A', StringComparison.Ordinal) && image.Format != PixelFormats.Pbgra32) return false;
        var pixels = Pixels(image);
        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] < 255) return true;
        }
        return false;
    }

    // MARK: - Resizing

    /// <summary>A copy that is at most <paramref name="height"/> pixels tall (pictures are never enlarged).</summary>
    public static BitmapSource ScaledToHeight(BitmapSource image, int height) =>
        height > 0 && image.PixelHeight > height ? Resize(image, (double)height / image.PixelHeight) : image;

    /// <summary>A copy whose longest side is at most <paramref name="maxSide"/> pixels.</summary>
    public static BitmapSource ScaledToMaxSide(BitmapSource image, int maxSide)
    {
        var longest = Math.Max(image.PixelWidth, image.PixelHeight);
        return maxSide > 0 && longest > maxSide ? Resize(image, (double)maxSide / longest) : image;
    }

    private static BitmapSource Resize(BitmapSource image, double factor)
    {
        var width = Math.Max(1, (int)Math.Round(image.PixelWidth * factor));
        var height = Math.Max(1, (int)Math.Round(image.PixelHeight * factor));
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var context = visual.RenderOpen())
        {
            context.DrawImage(image, new Rect(0, 0, width, height));
        }
        return Render(visual, width, height);
    }

    public static BitmapSource Render(Visual visual, int width, int height)
    {
        var target = new RenderTargetBitmap(Math.Max(width, 1), Math.Max(height, 1), 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return Freeze(target);
    }

    public static T Freeze<T>(T item) where T : Freezable
    {
        if (item.CanFreeze && !item.IsFrozen) item.Freeze();
        return item;
    }

    // MARK: - Saving

    public static byte[] PngData(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    public static byte[] JpegData(BitmapSource image, int quality = 90)
    {
        // JPEG has no transparency: put the picture on white first.
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, image.PixelWidth, image.PixelHeight));
            context.DrawImage(image, new Rect(0, 0, image.PixelWidth, image.PixelHeight));
        }
        var flat = Render(visual, image.PixelWidth, image.PixelHeight);
        var encoder = new JpegBitmapEncoder { QualityLevel = quality };
        encoder.Frames.Add(BitmapFrame.Create(flat));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    // MARK: - Last resort

    /// <summary>Only used if the built-in pictures are somehow missing: a simple round face.</summary>
    public static Sticker EmergencySticker()
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawEllipse(new SolidColorBrush(Color.FromRgb(43, 41, 69)), null, new Point(80, 90), 50, 50);
            context.DrawEllipse(Brushes.White, null, new Point(63, 85), 11, 13);
            context.DrawEllipse(Brushes.White, null, new Point(97, 85), 11, 13);
        }
        var image = Render(visual, 160, 160);
        return Prepare(image) ?? new Sticker(image, null, null, new PointD(0.5, 0.25), false);
    }
}

/// <summary>Draws the sticker edge around a character (and all its faces, so they still line up).</summary>
internal static class StickerBorder
{
    public static Sticker Apply(BorderStyle style, Sticker sticker)
    {
        if (style == BorderStyle.None) return sticker;
        var (thickness, pad) = StickerTrim.BorderSize(style, sticker.Image.PixelWidth, sticker.Image.PixelHeight);
        BitmapSource? Bordered(BitmapSource? image) => image == null ? null : Render(image, style, thickness, pad);
        var anchor = StickerTrim.PaddedAnchor(sticker.Anchor, sticker.Image.PixelWidth, sticker.Image.PixelHeight, pad);
        return new Sticker(Render(sticker.Image, style, thickness, pad), Bordered(sticker.Blink), Bordered(sticker.Happy), anchor, sticker.IsPhoto);
    }

    private static BitmapSource Render(BitmapSource image, BorderStyle style, double thickness, int pad)
    {
        var width = image.PixelWidth + pad * 2;
        var height = image.PixelHeight + pad * 2;
        var rect = new Rect(pad, pad, image.PixelWidth, image.PixelHeight);
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var context = visual.RenderOpen())
        {
            switch (style)
            {
                case BorderStyle.White:
                case BorderStyle.Outline:
                {
                    var color = style == BorderStyle.White ? Color.FromRgb(255, 255, 255) : Color.FromRgb(41, 33, 54);
                    var silhouette = Tinted(image, color);
                    // Stamp the silhouette in rings around the picture: a smooth, round edge.
                    const int steps = 28;
                    foreach (var ring in new[] { 1.0, 0.72, 0.44, 0.18 })
                    {
                        var radius = thickness * ring;
                        for (var step = 0; step < steps; step++)
                        {
                            var angle = step / (double)steps * 2 * Math.PI;
                            var offset = new Rect(rect.X + Math.Cos(angle) * radius, rect.Y + Math.Sin(angle) * radius, rect.Width, rect.Height);
                            context.DrawImage(silhouette, offset);
                        }
                    }
                    context.DrawImage(image, rect);
                    break;
                }
                case BorderStyle.Glow:
                    context.DrawImage(Glow(image, thickness, pad), new Rect(0, 0, width, height));
                    context.DrawImage(image, rect);
                    break;
                default:
                    context.DrawImage(image, rect);
                    break;
            }
        }
        return StickerArt.Render(visual, width, height);
    }

    /// <summary>The picture's shape filled with one colour.</summary>
    private static BitmapSource Tinted(BitmapSource image, Color color)
    {
        var pixels = StickerArt.Pixels(image);
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var alpha = pixels[i + 3];
            // Premultiplied: each colour channel is scaled by the transparency.
            pixels[i] = (byte)(color.B * alpha / 255);
            pixels[i + 1] = (byte)(color.G * alpha / 255);
            pixels[i + 2] = (byte)(color.R * alpha / 255);
        }
        return StickerArt.FromPixels(pixels, image.PixelWidth, image.PixelHeight);
    }

    /// <summary>A soft white glow around the picture's shape (like drawing it twice with a white shadow on the Mac).</summary>
    private static BitmapSource Glow(BitmapSource image, double thickness, int pad)
    {
        var width = image.PixelWidth + pad * 2;
        var height = image.PixelHeight + pad * 2;
        var source = StickerArt.Pixels(image);
        var alpha = new float[width * height];
        for (var y = 0; y < image.PixelHeight; y++)
        {
            for (var x = 0; x < image.PixelWidth; x++)
            {
                alpha[(y + pad) * width + x + pad] = source[(y * image.PixelWidth + x) * 4 + 3] / 255f;
            }
        }
        var radius = Math.Max(1, (int)Math.Round(thickness / 2));
        for (var pass = 0; pass < 3; pass++)
        {
            alpha = BoxBlur(alpha, width, height, radius);
        }
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < alpha.Length; i++)
        {
            var shadow = Math.Min(1f, alpha[i] * 0.95f);
            var twice = 1 - (1 - shadow) * (1 - shadow);
            var value = (byte)Math.Round(twice * 255);
            pixels[i * 4] = value;
            pixels[i * 4 + 1] = value;
            pixels[i * 4 + 2] = value;
            pixels[i * 4 + 3] = value;
        }
        return StickerArt.FromPixels(pixels, width, height);
    }

    private static float[] BoxBlur(float[] input, int width, int height, int radius)
    {
        var horizontal = new float[input.Length];
        var size = radius * 2 + 1;
        for (var y = 0; y < height; y++)
        {
            float sum = 0;
            for (var x = -radius; x <= radius; x++) sum += input[y * width + Math.Clamp(x, 0, width - 1)];
            for (var x = 0; x < width; x++)
            {
                horizontal[y * width + x] = sum / size;
                sum += input[y * width + Math.Min(x + radius + 1, width - 1)] - input[y * width + Math.Max(x - radius, 0)];
            }
        }
        var output = new float[input.Length];
        for (var x = 0; x < width; x++)
        {
            float sum = 0;
            for (var y = -radius; y <= radius; y++) sum += horizontal[Math.Clamp(y, 0, height - 1) * width + x];
            for (var y = 0; y < height; y++)
            {
                output[y * width + x] = sum / size;
                sum += horizontal[Math.Min(y + radius + 1, height - 1) * width + x] - horizontal[Math.Max(y - radius, 0) * width + x];
            }
        }
        return output;
    }
}
