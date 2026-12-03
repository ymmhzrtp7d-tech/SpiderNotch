// Stickers.cs
// "My Stickers": characters made from your own photos or pictures. Each lives
// in its own folder, in exactly the Mac app's format, so a sticker folder can
// be copied between a Mac and a PC:
//
//   %AppData%\SpiderNotch\Stickers\<id>\
//       info.json      name, kind, and the editor settings (to edit it again later)
//       sticker.png    the finished sticker that hangs from the notch
//       sticker-blink.png, sticker-happy.png   optional extra faces (pictures only)
//       source.jpg     your photo (only for stickers made from a photo)
//
// This file is the data side (no pictures are decoded here). Nothing ever
// leaves your computer.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpiderNotch.Core;

/// <summary>How a photo sticker was made in the editor (saved so you can edit it again).</summary>
public sealed record PhotoStickerEdit
{
    /// <summary>1 = the photo's shorter side fills the editor's square.</summary>
    [JsonPropertyName("cropSize")] public double CropSize { get; init; } = 0.72;
    /// <summary>"#RRGGBB", or null for see-through.</summary>
    [JsonPropertyName("fillColor")] public string? FillColor { get; init; } = "#FFE3EC";
    /// <summary>How far the photo is moved, as a fraction of the editor's square (y goes UP, as on the Mac).</summary>
    [JsonPropertyName("offsetX")] public double OffsetX { get; init; }
    [JsonPropertyName("offsetY")] public double OffsetY { get; init; }
    [JsonPropertyName("removeBackground")] public bool RemoveBackground { get; init; }
    [JsonPropertyName("ringColor")] public string RingColor { get; init; } = "#FFFFFF";
    /// <summary>none, thin, classic, thick, double, dotted</summary>
    [JsonPropertyName("ringStyle")] public string RingStyle { get; init; } = "classic";
    [JsonPropertyName("zoom")] public double Zoom { get; init; } = 1;
}

public sealed record MySticker
{
    public const string KindPhoto = "photo";
    public const string KindPicture = "picture";

    [JsonPropertyName("created")] public DateTime Created { get; init; }
    [JsonPropertyName("edit")] public PhotoStickerEdit? Edit { get; init; }
    [JsonPropertyName("id")] public string ID { get; init; } = "";
    /// <summary>"photo" (a round face sticker made in the editor) or "picture" (used as it is).</summary>
    [JsonPropertyName("kind")] public string Kind { get; init; } = KindPicture;
    [JsonPropertyName("modified")] public DateTime Modified { get; init; }
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("sourceFile")] public string? SourceFile { get; init; }

    [JsonIgnore] public bool IsPhoto => Kind == KindPhoto;
    /// <summary>The ID used when this sticker is the character on the notch.</summary>
    [JsonIgnore] public string CharacterID => CharacterIDs.ForSticker(ID);
}

/// <summary>Ring styles for photo stickers.</summary>
public static class RingStyles
{
    public static readonly string[] All = { "none", "thin", "classic", "thick", "double", "dotted" };

    public static string Title(string style) => style switch
    {
        "none" => "No Ring",
        "thin" => "Thin",
        "thick" => "Thick",
        "double" => "Double",
        "dotted" => "Dotted",
        _ => "Classic",
    };

    /// <summary>The ring's width for a sticker of the given size.</summary>
    public static double Width(string style, double size) => style switch
    {
        "none" => 0,
        "thin" => size * 0.024,
        "thick" => size * 0.075,
        "double" => size * 0.07,
        "dotted" => size * 0.065,
        _ => size * 0.045,
    };
}

public sealed class StickerFolder
{
    public string Folder { get; }
    /// <summary>Your stickers, oldest first.</summary>
    public IReadOnlyList<MySticker> Stickers { get; private set; } = Array.Empty<MySticker>();

    public event Action? Changed;

    public StickerFolder(string folder)
    {
        Folder = folder;
        Reload();
    }

    public string FolderFor(string id) => Path.Combine(Folder, id);
    public string StickerPath(string id) => Path.Combine(FolderFor(id), "sticker.png");
    public string FacePath(string id, string face) => Path.Combine(FolderFor(id), $"sticker-{face}.png");

    public void Reload()
    {
        var found = new List<MySticker>();
        if (Directory.Exists(Folder))
        {
            foreach (var folder in Directory.GetDirectories(Folder))
            {
                if (Path.GetFileName(folder).StartsWith('.')) continue;
                var info = Path.Combine(folder, "info.json");
                if (!File.Exists(info)) continue;
                try
                {
                    var sticker = JsonSerializer.Deserialize<MySticker>(File.ReadAllText(info), JsonOptions);
                    if (sticker != null && sticker.ID.Length > 0 && File.Exists(StickerPath(sticker.ID)))
                    {
                        found.Add(sticker);
                    }
                }
                catch
                {
                    // An unreadable sticker is skipped, never deleted.
                }
            }
        }
        Stickers = found.OrderBy(s => s.Created).ToList();
    }

    public MySticker? Sticker(string id) => Stickers.FirstOrDefault(s => s.ID == id);

    /// <summary>Saves a sticker's info.json and tells everyone.</summary>
    public void Save(MySticker sticker)
    {
        Directory.CreateDirectory(FolderFor(sticker.ID));
        AtomicFile.WriteAllText(Path.Combine(FolderFor(sticker.ID), "info.json"), JsonSerializer.Serialize(sticker, JsonOptions));
        Reload();
        Changed?.Invoke();
    }

    public void Rename(string id, string name)
    {
        if (Sticker(id) is not { } sticker) return;
        var cleaned = CleanName(name);
        if (cleaned.Length == 0 || cleaned == sticker.Name) return;
        Save(sticker with { Name = cleaned, Modified = DateTime.UtcNow });
    }

    public void Delete(string id)
    {
        try
        {
            if (Directory.Exists(FolderFor(id))) Directory.Delete(FolderFor(id), recursive: true);
        }
        catch (Exception error)
        {
            Log.Write($"Couldn't delete sticker {id}: {error.Message}");
        }
        Reload();
        Changed?.Invoke();
    }

    /// <summary>"My Sticker", "My Sticker 2", …</summary>
    public string UniqueName(string baseName)
    {
        var names = new HashSet<string>(Stickers.Select(s => s.Name));
        var start = string.IsNullOrWhiteSpace(baseName) ? "My Sticker" : baseName;
        if (!names.Contains(start)) return start;
        var number = 2;
        while (names.Contains($"{start} {number}")) number++;
        return $"{start} {number}";
    }

    public static string CleanName(string name)
    {
        var trimmed = name.Trim();
        var text = trimmed.Length == 0 ? "My Sticker" : trimmed;
        return text.Length > 40 ? text[..40] : text;
    }

    /// <summary>The Mac's format: sorted keys, ISO 8601 dates without fractions, no null fields.</summary>
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new Iso8601DateConverter() },
    };
}

/// <summary>Dates as "2026-11-06T11:36:00Z" (what the Mac's JSONDecoder .iso8601 expects).</summary>
public sealed class Iso8601DateConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var text = reader.GetString() ?? "";
        return DateTime.TryParse(text, CultureInfo.InvariantCulture,
                                 DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)
            ? date
            : DateTime.UnixEpoch;
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
}

/// <summary>
/// Finds the visible part of a picture and where the thread attaches (a port of
/// StickerArt.prepare's measuring steps). Works on a small copy's transparency.
/// </summary>
public static class StickerTrim
{
    /// <summary>The result, in the full-size picture's pixels.</summary>
    /// <param name="Anchor">Where the thread attaches, 0…1 (x from the left, y from the top).</param>
    public readonly record struct Result(int CropX, int CropY, int CropWidth, int CropHeight, PointD Anchor);

    /// <summary>The longest side of the small copy to measure.</summary>
    public const int MeasureSize = 256;

    /// <summary>The scale to make the small copy with.</summary>
    public static double MeasureScale(int width, int height) => Math.Min(1.0, (double)MeasureSize / Math.Max(Math.Max(width, height), 1));

    /// <param name="alpha">The small copy's transparency, row 0 = the TOP row.</param>
    /// <returns>Null if the picture is completely transparent.</returns>
    public static Result? Measure(byte[] alpha, int smallWidth, int smallHeight, int fullWidth, int fullHeight)
    {
        // 1. The box around everything that isn't transparent.
        int minX = smallWidth, minY = smallHeight, maxX = -1, maxY = -1;
        for (var y = 0; y < smallHeight; y++)
        {
            for (var x = 0; x < smallWidth; x++)
            {
                if (alpha[y * smallWidth + x] <= 8) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        if (maxX < minX || maxY < minY) return null;

        // 2. The thread attaches to the highest solid pixel near the middle (usually the head).
        var boxWidth = maxX - minX + 1;
        var boxHeight = maxY - minY + 1;
        var centerX = (minX + maxX) / 2;
        var band = Math.Max(1, boxWidth / 10);
        var attachX = centerX;
        var attachY = minY;
        var found = false;
        for (var y = minY; y <= maxY && !found; y++)
        {
            for (var x = Math.Max(minX, centerX - band); x <= Math.Min(maxX, centerX + band); x++)
            {
                if (alpha[y * smallWidth + x] > 128)
                {
                    attachX = x;
                    attachY = y;
                    found = true;
                    break;
                }
            }
        }

        // 3. The box in the full-size picture.
        var toFull = smallWidth > 0 ? (double)fullWidth / smallWidth : 1;
        var toFullY = smallHeight > 0 ? (double)fullHeight / smallHeight : 1;
        var cropX = Math.Max(0, (int)Math.Floor(minX * toFull));
        var cropY = Math.Max(0, (int)Math.Floor(minY * toFullY));
        var cropWidth = Math.Min(fullWidth - cropX, (int)Math.Ceiling(boxWidth * toFull) + 1);
        var cropHeight = Math.Min(fullHeight - cropY, (int)Math.Ceiling(boxHeight * toFullY) + 1);

        var anchorX = (attachX - minX + 0.5) / boxWidth;
        var anchorFromTop = (double)(attachY - minY) / boxHeight;
        var anchor = new PointD(MathX.Clamp(anchorX, 0.15, 0.85), MathX.Clamp(anchorFromTop, 0, 0.6));
        return new Result(cropX, cropY, Math.Max(cropWidth, 1), Math.Max(cropHeight, 1), anchor);
    }

    /// <summary>The anchor after padding a picture on every side (the sticker edge).</summary>
    public static PointD PaddedAnchor(PointD anchor, double width, double height, double pad) =>
        new((anchor.X * width + pad) / (width + pad * 2), (anchor.Y * height + pad) / (height + pad * 2));

    /// <summary>How thick the sticker edge is, and how much room it needs, for a picture of this size.</summary>
    public static (double Thickness, int Pad) BorderSize(BorderStyle style, int width, int height)
    {
        double side = Math.Max(width, height);
        var thickness = style switch
        {
            BorderStyle.White => Math.Max(3, side * 0.045),
            BorderStyle.Outline => Math.Max(2, side * 0.02),
            BorderStyle.Glow => Math.Max(4, side * 0.05),
            _ => 0,
        };
        var pad = style == BorderStyle.None ? 0 : (int)Math.Ceiling(style == BorderStyle.Glow ? thickness * 2 : thickness + 2);
        return (thickness, pad);
    }
}

/// <summary>"#RRGGBB" colours.</summary>
public static class HexColor
{
    public static (byte R, byte G, byte B)? Parse(string? hex)
    {
        if (hex == null) return null;
        var text = hex.Trim();
        if (text.StartsWith('#')) text = text[1..];
        if (text.Length != 6 || !uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)) return null;
        return ((byte)((value >> 16) & 0xFF), (byte)((value >> 8) & 0xFF), (byte)(value & 0xFF));
    }

    public static string Format(byte r, byte g, byte b) => $"#{r:X2}{g:X2}{b:X2}";
}

/// <summary>Where the photo goes inside a round photo sticker (a port of PhotoStickerRenderer.photoFrame).</summary>
public static class PhotoStickerGeometry
{
    public const int OutputSize = 512;

    /// <summary>The photo's frame, in a y-DOWN sticker of the given inner circle (the edit's offsetY goes up).</summary>
    public static RectD PhotoFrame(int pictureWidth, int pictureHeight, PhotoStickerEdit edit, double innerDiameter, PointD center)
    {
        var shorter = (double)Math.Max(Math.Min(pictureWidth, pictureHeight), 1);
        var crop = Math.Max(edit.CropSize, 0.05);
        var scale = innerDiameter * edit.Zoom / (shorter * crop);
        var width = pictureWidth * scale;
        var height = pictureHeight * scale;
        var midX = center.X + edit.OffsetX * innerDiameter / crop;
        var midY = center.Y - edit.OffsetY * innerDiameter / crop;
        return new RectD(midX - width / 2, midY - height / 2, width, height);
    }
}
