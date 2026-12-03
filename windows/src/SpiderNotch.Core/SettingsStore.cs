// SettingsStore.cs
// Where SpiderNotch for Windows keeps its settings: one small JSON file,
// %AppData%\SpiderNotch\settings.json, with the same names the Mac app uses
// for its preferences (Preferences.Key), so both apps describe a setting the
// same way.
//
// Values are true/false, numbers or text. Anything that was never changed
// isn't written: it falls back to the registered default, so a later version
// can improve a default without overwriting what you chose.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace SpiderNotch.Core;

public sealed class SettingsStore : IDisposable
{
    private readonly object gate = new();
    private readonly Dictionary<string, object> values = new(StringComparer.Ordinal);
    private readonly Dictionary<string, object> defaults = new(StringComparer.Ordinal);
    private readonly string? filePath;
    private readonly Timer? saveTimer;
    private bool dirty;

    /// <summary>Raised (on the thread that made the change) with the key that changed.</summary>
    public event Action<string>? Changed;

    /// <param name="filePath">The settings file, or null for settings that live only in memory (tests).</param>
    public SettingsStore(string? filePath)
    {
        this.filePath = filePath;
        if (filePath != null)
        {
            Load();
            saveTimer = new Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
        }
    }

    /// <summary>Settings kept only in memory, for tests and previews.</summary>
    public static SettingsStore InMemory()
    {
        var store = new SettingsStore(null);
        Preferences.RegisterDefaults(store);
        return store;
    }

    public void RegisterDefaults(IEnumerable<KeyValuePair<string, object>> pairs)
    {
        lock (gate)
        {
            foreach (var (key, value) in pairs)
            {
                defaults[key] = Normalize(value);
            }
        }
    }

    /// <summary>True if this setting was ever changed (it has its own saved value).</summary>
    public bool HasValue(string key)
    {
        lock (gate) return values.ContainsKey(key);
    }

    public object? GetObject(string key)
    {
        lock (gate)
        {
            if (values.TryGetValue(key, out var value)) return value;
            return defaults.TryGetValue(key, out var fallback) ? fallback : null;
        }
    }

    public bool GetBool(string key) => GetObject(key) switch
    {
        bool b => b,
        double d => d != 0,
        string s => s.Equals("true", StringComparison.OrdinalIgnoreCase) || s == "1",
        _ => false,
    };

    public double GetDouble(string key) => GetObject(key) switch
    {
        double d when double.IsFinite(d) => d,
        bool b => b ? 1 : 0,
        string s when double.TryParse(s, System.Globalization.NumberStyles.Float,
                                      System.Globalization.CultureInfo.InvariantCulture, out var parsed) => parsed,
        _ => 0,
    };

    /// <summary>The saved number, or null if there is none (or it isn't a number).</summary>
    public double? GetNumberOrNull(string key) => GetObject(key) is double d && double.IsFinite(d) ? d : null;

    public string GetString(string key) => GetObject(key) switch
    {
        string s => s,
        bool b => b ? "true" : "false",
        double d => d.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => "",
    };

    /// <summary>The saved text, or null if there is no text for this key.</summary>
    public string? GetStringOrNull(string key) => GetObject(key) as string;

    public void Set(string key, bool value) => SetObject(key, value);
    public void Set(string key, double value) => SetObject(key, double.IsFinite(value) ? value : 0);
    public void Set(string key, string value) => SetObject(key, value);

    public void Remove(string key)
    {
        bool removed;
        lock (gate)
        {
            removed = values.Remove(key);
            if (removed) MarkDirty();
        }
        if (removed) Changed?.Invoke(key);
    }

    private void SetObject(string key, object value)
    {
        lock (gate)
        {
            if (values.TryGetValue(key, out var old) && Equals(old, value)) return;
            values[key] = value;
            MarkDirty();
        }
        Changed?.Invoke(key);
    }

    private void MarkDirty()
    {
        dirty = true;
        // Sliders change many times a second: save once things settle.
        saveTimer?.Change(400, Timeout.Infinite);
    }

    /// <summary>Writes the file now if anything changed (also called on quit).</summary>
    public void Flush()
    {
        if (filePath == null) return;
        string json;
        lock (gate)
        {
            if (!dirty) return;
            dirty = false;
            var node = new JsonObject();
            foreach (var key in values.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                node[key] = values[key] switch
                {
                    bool b => JsonValue.Create(b),
                    double d => JsonValue.Create(d),
                    string s => JsonValue.Create(s),
                    _ => null,
                };
            }
            json = node.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }
        try
        {
            AtomicFile.WriteAllText(filePath, json);
        }
        catch (Exception error)
        {
            Log.Write($"Couldn't save the settings: {error.Message}");
        }
    }

    private void Load()
    {
        if (filePath == null || !File.Exists(filePath)) return;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(filePath));
            foreach (var property in document.RootElement.EnumerateObject())
            {
                object? value = property.Value.ValueKind switch
                {
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.Number => property.Value.GetDouble(),
                    JsonValueKind.String => property.Value.GetString(),
                    _ => null,
                };
                if (value != null) values[property.Name] = value;
            }
        }
        catch (Exception error)
        {
            // Keep a copy of a file we couldn't read rather than overwriting it.
            try { File.Copy(filePath, Path.ChangeExtension(filePath, ".unreadable.json"), overwrite: true); } catch { }
            Log.Write($"Couldn't read the settings ({error.Message}); a copy was kept.");
        }
    }

    private static object Normalize(object value) => value switch
    {
        int i => (double)i,
        float f => (double)f,
        long l => (double)l,
        _ => value,
    };

    public void Dispose()
    {
        saveTimer?.Dispose();
        Flush();
    }
}

/// <summary>Writes a file in one step: a half-written file never replaces a good one.</summary>
public static class AtomicFile
{
    public static void WriteAllText(string path, string text) =>
        WriteAllBytes(path, System.Text.Encoding.UTF8.GetBytes(text));

    public static void WriteAllBytes(string path, byte[] bytes)
    {
        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
        var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N")[..8];
        File.WriteAllBytes(temporary, bytes);
        File.Move(temporary, path, overwrite: true);
    }
}

/// <summary>A tiny log in %LocalAppData%\SpiderNotch\SpiderNotch.log (kept small).</summary>
public static class Log
{
    private static readonly object Gate = new();
    public static string? FilePath { get; set; }

    public static void Write(string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}";
        System.Diagnostics.Debug.WriteLine(line);
        var path = FilePath;
        if (path == null) return;
        lock (Gate)
        {
            try
            {
                var info = new FileInfo(path);
                if (info.Exists && info.Length > 512 * 1024)
                {
                    File.Move(path, path + ".old", overwrite: true);
                }
                File.AppendAllText(path, line + Environment.NewLine);
            }
            catch
            {
                // Logging must never break the app.
            }
        }
    }
}
