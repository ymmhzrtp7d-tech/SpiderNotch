// Characters.cs
// The character library: the built-in animals (Library.json plus one PNG
// strip per character, shared with the Mac app) and any character packs in
// %AppData%\SpiderNotch\Character Packs\<pack>\, each with its own Library.json.
//
// IDs are the same as on the Mac: "builtin:cat", "pack:<pack folder>/<id>",
// or "sticker:<id>" for your own stickers.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpiderNotch.Core;

public sealed record CharacterCategory(string ID, string Name, string Symbol);

public sealed record LibraryCharacter(string ID, string Name, string CategoryID, string ImagePath, IReadOnlyList<string> Faces);

/// <summary>The format of Library.json (shared with the Mac app).</summary>
public sealed class LibraryManifest
{
    public sealed class Category
    {
        [JsonPropertyName("id")] public string ID { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("symbol")] public string? Symbol { get; set; }
    }

    public sealed class Entry
    {
        [JsonPropertyName("id")] public string ID { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("category")] public string Category { get; set; } = "";
        [JsonPropertyName("image")] public string Image { get; set; } = "";
        [JsonPropertyName("faces")] public List<string>? Faces { get; set; }
    }

    [JsonPropertyName("categories")] public List<Category>? Categories { get; set; }
    [JsonPropertyName("characters")] public List<Entry> Characters { get; set; } = new();

    public static LibraryManifest? Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<LibraryManifest>(File.ReadAllText(path));
        }
        catch
        {
            return null;
        }
    }
}

public sealed class CharacterLibrary
{
    public IReadOnlyList<CharacterCategory> Categories { get; private set; } = Array.Empty<CharacterCategory>();
    public IReadOnlyList<LibraryCharacter> Characters { get; private set; } = Array.Empty<LibraryCharacter>();

    private readonly string builtInFolder;
    private readonly string packsFolder;

    /// <param name="builtInFolder">The folder with the built-in Library.json (next to the app).</param>
    /// <param name="packsFolder">Where extra character packs are installed.</param>
    public CharacterLibrary(string builtInFolder, string packsFolder)
    {
        this.builtInFolder = builtInFolder;
        this.packsFolder = packsFolder;
        Reload();
    }

    public string PacksFolder => packsFolder;

    /// <summary>Reads the built-in library and every installed pack.</summary>
    public void Reload()
    {
        var categories = new List<CharacterCategory>();
        var characters = new List<LibraryCharacter>();
        var seenCategories = new HashSet<string>();
        var seenCharacters = new HashSet<string>();

        void Add(string manifestPath, string prefix)
        {
            if (LibraryManifest.Read(manifestPath) is not { } manifest) return;
            var folder = Path.GetDirectoryName(manifestPath) ?? "";
            foreach (var category in manifest.Categories ?? new())
            {
                if (!seenCategories.Add(category.ID)) continue;
                categories.Add(new CharacterCategory(category.ID, category.Name, category.Symbol ?? "star.fill"));
            }
            foreach (var entry in manifest.Characters)
            {
                var id = prefix + entry.ID;
                var image = Path.Combine(folder, entry.Image);
                if (seenCharacters.Contains(id) || !File.Exists(image)) continue;
                seenCharacters.Add(id);
                if (seenCategories.Add(entry.Category))
                {
                    var name = entry.Category.Length > 0 ? char.ToUpperInvariant(entry.Category[0]) + entry.Category[1..] : entry.Category;
                    categories.Add(new CharacterCategory(entry.Category, name, "star.fill"));
                }
                characters.Add(new LibraryCharacter(id, entry.Name, entry.Category, image,
                                                    entry.Faces is { Count: > 0 } faces ? faces : new List<string> { "open" }));
            }
        }

        var builtIn = Path.Combine(builtInFolder, "Library.json");
        if (File.Exists(builtIn)) Add(builtIn, "builtin:");
        if (Directory.Exists(packsFolder))
        {
            foreach (var pack in Directory.GetDirectories(packsFolder).OrderBy(p => Path.GetFileName(p), StringComparer.Ordinal))
            {
                var name = Path.GetFileName(pack);
                if (name.StartsWith('.')) continue;
                var manifest = Path.Combine(pack, "Library.json");
                if (File.Exists(manifest)) Add(manifest, $"pack:{name}/");
            }
        }
        Categories = categories;
        Characters = characters;
    }

    public LibraryCharacter? Character(string id) => Characters.FirstOrDefault(c => c.ID == id);

    public IEnumerable<LibraryCharacter> InCategory(string categoryID) =>
        categoryID == "all" ? Characters : Characters.Where(c => c.CategoryID == categoryID);
}

/// <summary>Character IDs.</summary>
public static class CharacterIDs
{
    public const string StickerPrefix = "sticker:";
    public static bool IsSticker(string id) => id.StartsWith(StickerPrefix, StringComparison.Ordinal);
    public static string StickerID(string id) => id[StickerPrefix.Length..];
    public static string ForSticker(string stickerID) => StickerPrefix + stickerID;
}
