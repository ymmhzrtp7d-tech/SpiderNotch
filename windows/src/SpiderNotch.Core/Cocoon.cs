// Cocoon.cs
// The Cocoon: files you keep handy in the island. This is the data side:
// what's in it, saving and loading, noticing files that went missing, and the
// newest downloads. A port of the Mac's CocoonStore.swift.
//
// Important promises (the same as on the Mac):
//   • The Cocoon only stores REFERENCES to your files. Adding, removing,
//     pinning or clearing never moves, copies or deletes an original.
//   • Pinned files stay until you unpin or remove them. Other ("recent") files
//     are temporary: they're cleared after a while (Settings → Cocoon) or with
//     Clear Recent.
//   • Saved in %AppData%\SpiderNotch\Cocoon.json, in the Mac's format.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpiderNotch.Core;

/// <summary>One file or folder in the Cocoon.</summary>
public sealed record CocoonItem
{
    [JsonPropertyName("id")] public Guid ID { get; init; }
    /// <summary>A macOS bookmark (only ever written by the Mac app; Windows keeps the path).</summary>
    [JsonPropertyName("bookmark")] public string? Bookmark { get; init; }
    /// <summary>Where the file was last seen.</summary>
    [JsonPropertyName("path")] public string Path { get; init; } = "";
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("isDirectory")] public bool IsDirectory { get; init; }
    [JsonPropertyName("addedAt")] public DateTime AddedAt { get; init; }
    [JsonPropertyName("pinned")] public bool Pinned { get; init; }
}

/// <summary>What kind of file it is, for the little badge on each tile.</summary>
public enum CocoonKind { Folder, Pdf, Image, Video, Audio, Text, Archive, App, Other }

public static class CocoonKinds
{
    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
        { "png", "jpg", "jpeg", "gif", "bmp", "tif", "tiff", "webp", "heic", "heif", "ico", "svg", "avif", "raw", "psd" };
    private static readonly HashSet<string> Videos = new(StringComparer.OrdinalIgnoreCase)
        { "mp4", "mov", "m4v", "avi", "mkv", "wmv", "webm", "flv", "mpg", "mpeg", "3gp" };
    private static readonly HashSet<string> Audio = new(StringComparer.OrdinalIgnoreCase)
        { "mp3", "wav", "aac", "m4a", "flac", "ogg", "wma", "aiff", "aif", "opus", "mid", "midi" };
    private static readonly HashSet<string> Archives = new(StringComparer.OrdinalIgnoreCase)
        { "zip", "7z", "rar", "tar", "gz", "tgz", "bz2", "xz", "cab", "iso", "dmg" };
    private static readonly HashSet<string> Texts = new(StringComparer.OrdinalIgnoreCase)
        { "txt", "md", "rtf", "doc", "docx", "odt", "xls", "xlsx", "csv", "ppt", "pptx", "pages", "numbers", "key",
          "json", "xml", "html", "htm", "css", "js", "ts", "cs", "py", "swift", "log", "ini", "yml", "yaml" };
    private static readonly HashSet<string> Apps = new(StringComparer.OrdinalIgnoreCase)
        { "exe", "msi", "lnk", "appx", "msix", "bat", "cmd", "app" };

    public static CocoonKind Of(string path, bool isDirectory)
    {
        var extension = System.IO.Path.GetExtension(path).TrimStart('.');
        if (extension.Equals("app", StringComparison.OrdinalIgnoreCase)) return CocoonKind.App;
        if (isDirectory) return CocoonKind.Folder;
        if (extension.Equals("pdf", StringComparison.OrdinalIgnoreCase)) return CocoonKind.Pdf;
        if (Images.Contains(extension)) return CocoonKind.Image;
        if (Videos.Contains(extension)) return CocoonKind.Video;
        if (Audio.Contains(extension)) return CocoonKind.Audio;
        if (Archives.Contains(extension)) return CocoonKind.Archive;
        if (Apps.Contains(extension)) return CocoonKind.App;
        if (Texts.Contains(extension)) return CocoonKind.Text;
        return CocoonKind.Other;
    }

    public static string Label(CocoonKind kind) => kind switch
    {
        CocoonKind.Folder => "Folder",
        CocoonKind.Pdf => "PDF",
        CocoonKind.Image => "Image",
        CocoonKind.Video => "Video",
        CocoonKind.Audio => "Audio",
        CocoonKind.Text => "Document",
        CocoonKind.Archive => "Archive",
        CocoonKind.App => "App",
        _ => "File",
    };
}

public sealed class CocoonStore
{
    private readonly string filePath;
    private readonly Func<DateTime> now;
    private readonly Func<double> recentHours;
    private List<CocoonItem> items = new();

    /// <summary>Pinned files first (in your order), then recent files (newest first).</summary>
    public IReadOnlyList<CocoonItem> Items => items;
    /// <summary>IDs of files that can't be found any more (deleted, in the Recycle Bin, on an unplugged disk…).</summary>
    public IReadOnlySet<Guid> Missing { get; private set; } = new HashSet<Guid>();

    public event Action? Changed;

    /// <param name="folder">Where Cocoon.json lives.</param>
    /// <param name="recentHours">How long recent files stay (0 = until cleared).</param>
    /// <param name="now">The clock (tests pass their own).</param>
    public CocoonStore(string folder, Func<double> recentHours, Func<DateTime>? now = null)
    {
        filePath = System.IO.Path.Combine(folder, "Cocoon.json");
        this.recentHours = recentHours;
        this.now = now ?? (() => DateTime.UtcNow);
        Load();
    }

    public IEnumerable<CocoonItem> Pinned => items.Where(i => i.Pinned);
    public IEnumerable<CocoonItem> Recent => items.Where(i => !i.Pinned);
    public bool IsEmpty => items.Count == 0;
    public CocoonItem? Item(Guid id) => items.FirstOrDefault(i => i.ID == id);

    // MARK: - Adding

    /// <summary>Adds files or folders. Ones already in the Cocoon move to the front (and are pinned if asked).</summary>
    public IReadOnlyList<Guid> Add(IEnumerable<string> paths, bool pin = false)
    {
        var added = new List<Guid>();
        foreach (var raw in paths)
        {
            string path;
            try { path = System.IO.Path.GetFullPath(raw); } catch { continue; }
            var isDirectory = Directory.Exists(path);
            if (!isDirectory && !File.Exists(path)) continue;
            var index = items.FindIndex(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                var existing = items[index] with { AddedAt = now() };
                items.RemoveAt(index);
                if (pin) existing = existing with { Pinned = true };
                Insert(existing);
                added.Add(existing.ID);
                continue;
            }
            var item = new CocoonItem
            {
                ID = Guid.NewGuid(),
                Path = path,
                Name = DisplayName(path),
                IsDirectory = isDirectory,
                AddedAt = now(),
                Pinned = pin,
            };
            Insert(item);
            added.Add(item.ID);
        }
        if (added.Count > 0) Save();
        return added;
    }

    private void Insert(CocoonItem item)
    {
        var lastPinned = items.FindLastIndex(i => i.Pinned);
        // New pins go to the end of the pinned row; recent files go first after the pins (newest first).
        items.Insert(lastPinned + 1, item);
    }

    // MARK: - Changing

    public void SetPinned(IEnumerable<Guid> ids, bool pinned)
    {
        var changed = false;
        foreach (var id in ids.ToList())
        {
            var index = items.FindIndex(i => i.ID == id);
            if (index < 0 || items[index].Pinned == pinned) continue;
            var item = items[index] with { Pinned = pinned };
            items.RemoveAt(index);
            if (!pinned) item = item with { AddedAt = now() }; // an unpinned file starts its "recent" time again
            Insert(item);
            changed = true;
        }
        if (changed) Save();
    }

    /// <summary>Takes files out of the Cocoon. The original files are NOT touched.</summary>
    public void Remove(IEnumerable<Guid> ids)
    {
        var set = ids.ToHashSet();
        var before = items.Count;
        items.RemoveAll(i => set.Contains(i.ID));
        Missing = Missing.Where(id => !set.Contains(id)).ToHashSet();
        if (items.Count != before) Save();
    }

    /// <summary>Takes all recent (unpinned) files out. Originals are NOT touched.</summary>
    public void ClearRecent() => Remove(Recent.Select(i => i.ID).ToList());

    /// <summary>Moves an item to where another one is (drag to rearrange). Only within the same group.</summary>
    public void Move(Guid id, Guid target)
    {
        if (id == target) return;
        var from = items.FindIndex(i => i.ID == id);
        var to = items.FindIndex(i => i.ID == target);
        if (from < 0 || to < 0 || items[from].Pinned != items[to].Pinned) return;
        var item = items[from];
        items.RemoveAt(from);
        items.Insert(to, item);
        Save();
    }

    // MARK: - Finding files again

    /// <summary>Re-checks every file: notes missing ones, and lets old recent files expire. Called when the Cocoon opens.</summary>
    public void Refresh()
    {
        var changed = false;
        var hours = recentHours();
        if (hours > 0)
        {
            var cutoff = now().AddHours(-hours);
            var before = items.Count;
            items.RemoveAll(i => !i.Pinned && i.AddedAt < cutoff);
            changed = items.Count != before;
        }
        var nowMissing = new HashSet<Guid>();
        foreach (var item in items)
        {
            if (CurrentPath(item) == null) nowMissing.Add(item.ID);
        }
        if (!nowMissing.SetEquals(Missing)) Missing = nowMissing;
        if (changed) Save(); else Changed?.Invoke();
    }

    /// <summary>The file's current location, or null if it can't be found (files in the Recycle Bin count as gone).</summary>
    public static string? CurrentPath(CocoonItem item)
    {
        if (item.Path.Contains("$Recycle.Bin", StringComparison.OrdinalIgnoreCase)) return null;
        return File.Exists(item.Path) || Directory.Exists(item.Path) ? item.Path : null;
    }

    public static string DisplayName(string path)
    {
        var trimmed = path.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
        var name = System.IO.Path.GetFileName(trimmed);
        return string.IsNullOrEmpty(name) ? trimmed : name;
    }

    // MARK: - Saving

    private sealed class SavedFile
    {
        [JsonPropertyName("version")] public int Version { get; set; } = 1;
        [JsonPropertyName("items")] public List<CocoonItem> Items { get; set; } = new();
    }

    private void Load()
    {
        if (!File.Exists(filePath)) return;
        try
        {
            var saved = JsonSerializer.Deserialize<SavedFile>(File.ReadAllText(filePath), JsonOptions);
            var list = saved?.Items ?? new();
            items = list.Where(i => i.Pinned).Concat(list.Where(i => !i.Pinned)).ToList();
        }
        catch (Exception error)
        {
            // Keep a copy of a file we couldn't read rather than overwriting it.
            try { File.Copy(filePath, System.IO.Path.ChangeExtension(filePath, ".unreadable.json"), overwrite: true); } catch { }
            Log.Write($"Couldn't read Cocoon.json ({error.Message}); a copy was kept.");
        }
    }

    private void Save()
    {
        try
        {
            AtomicFile.WriteAllText(filePath, JsonSerializer.Serialize(new SavedFile { Items = items }, JsonOptions));
        }
        catch (Exception error)
        {
            Log.Write($"Couldn't save the Cocoon: {error.Message}");
        }
        Changed?.Invoke();
    }

    /// <summary>The Mac's format: dates are seconds since 1 January 2001, IDs are upper-case UUIDs.</summary>
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new ReferenceDateConverter(), new UpperGuidConverter() },
    };
}

/// <summary>Swift's default date format: seconds since 2001-01-01 00:00:00 UTC.</summary>
public sealed class ReferenceDateConverter : JsonConverter<DateTime>
{
    public static readonly DateTime ReferenceDate = new(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number) return ReferenceDate.AddSeconds(reader.GetDouble());
        return DateTime.TryParse(reader.GetString(), System.Globalization.CultureInfo.InvariantCulture,
                                 System.Globalization.DateTimeStyles.AdjustToUniversal, out var date) ? date : ReferenceDate;
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteNumberValue((value.ToUniversalTime() - ReferenceDate).TotalSeconds);
}

public sealed class UpperGuidConverter : JsonConverter<Guid>
{
    public override Guid Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        Guid.TryParse(reader.GetString(), out var id) ? id : Guid.NewGuid();

    public override void Write(Utf8JsonWriter writer, Guid value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString("D").ToUpperInvariant());
}

/// <summary>The newest files in your Downloads folder (only when you turn it on in Settings).</summary>
public static class RecentDownloads
{
    private static readonly HashSet<string> Unfinished = new(StringComparer.OrdinalIgnoreCase)
        { ".download", ".crdownload", ".part", ".partial", ".tmp", ".opdownload" };

    public static IReadOnlyList<string> Newest(string folder, int limit = 6)
    {
        if (!Directory.Exists(folder)) return Array.Empty<string>();
        try
        {
            var info = new DirectoryInfo(folder);
            return info.EnumerateFileSystemInfos()
                .Where(entry => (entry.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                .Where(entry => !entry.Name.StartsWith('.') && !entry.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                // Skip downloads that are still in progress.
                .Where(entry => !Unfinished.Contains(entry.Extension))
                .OrderByDescending(entry => entry.CreationTimeUtc)
                .Take(limit)
                .Select(entry => entry.FullName)
                .ToList();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }
}
