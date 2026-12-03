// ReleaseNotes.cs
// Version numbers and release notes (a port of ReleaseNotes in the Mac's
// UpdateCenter.swift): comparing 1.10.0 with 1.9.2, telling a big update from
// a bug-fix one, pulling the first few bullet points out of the notes, and
// reading GitHub's list of releases.

using System.Text.Json;
using System.Text.RegularExpressions;

namespace SpiderNotch.Core;

/// <summary>One published version.</summary>
public sealed record ReleaseInfo(string Version, string Title, DateTime? Date, string Notes, string? Url, bool IsPrerelease)
{
    public IReadOnlyList<string> Highlights => ReleaseNotes.Highlights(Notes);
}

public enum UpdateKind { Major, Feature, Fixes }

public static class ReleaseNotes
{
    /// <summary>Compares versions: 1.10.0 > 1.9.2, and 1.4.0 > 1.4.0-beta.2. Returns -1, 0 or 1.</summary>
    public static int Compare(string a, string b)
    {
        static (int[] Numbers, string? Pre) Split(string v)
        {
            var clean = v.StartsWith('v') ? v[1..] : v;
            var dash = clean.IndexOf('-');
            var main = dash >= 0 ? clean[..dash] : clean;
            var pre = dash >= 0 ? clean[(dash + 1)..] : null;
            var numbers = main.Split('.').Select(part => int.TryParse(part, out var n) ? n : 0).ToArray();
            return (numbers, pre);
        }
        var (na, pa) = Split(a);
        var (nb, pb) = Split(b);
        for (var i = 0; i < Math.Max(na.Length, nb.Length); i++)
        {
            var x = i < na.Length ? na[i] : 0;
            var y = i < nb.Length ? nb[i] : 0;
            if (x != y) return x < y ? -1 : 1;
        }
        return (pa, pb) switch
        {
            (null, null) => 0,
            (null, _) => 1, // 1.4.0 is newer than 1.4.0-beta.1
            (_, null) => -1,
            _ => Math.Sign(NumericCompare(pa!, pb!)),
        };
    }

    /// <summary>Compares text with numbers in it the way people read it ("beta.10" after "beta.9").</summary>
    private static int NumericCompare(string a, string b)
    {
        var partsA = Regex.Split(a, @"(\d+)");
        var partsB = Regex.Split(b, @"(\d+)");
        for (var i = 0; i < Math.Min(partsA.Length, partsB.Length); i++)
        {
            int result;
            if (long.TryParse(partsA[i], out var x) && long.TryParse(partsB[i], out var y)) result = x.CompareTo(y);
            else result = string.Compare(partsA[i], partsB[i], StringComparison.OrdinalIgnoreCase);
            if (result != 0) return result;
        }
        return partsA.Length.CompareTo(partsB.Length);
    }

    public static UpdateKind Kind(string installed, string newVersion)
    {
        static int[] Numbers(string v)
        {
            var clean = v.StartsWith('v') ? v[1..] : v;
            var main = clean.Split('-')[0];
            return main.Split('.').Select(part => int.TryParse(part, out var n) ? n : 0).Concat(new[] { 0, 0, 0 }).ToArray();
        }
        var a = Numbers(installed);
        var b = Numbers(newVersion);
        if (b[0] > a[0]) return UpdateKind.Major;
        if (b[0] == a[0] && b[1] > a[1]) return UpdateKind.Feature;
        return UpdateKind.Fixes;
    }

    public static string Label(UpdateKind kind) => kind switch
    {
        UpdateKind.Major => "Major update",
        UpdateKind.Feature => "New features",
        _ => "Bug fixes and improvements",
    };

    /// <summary>The first few bullet points, without Markdown marks: "**Cocoon**: keep…" → "Cocoon: keep…".</summary>
    public static IReadOnlyList<string> Highlights(string markdown, int limit = 4)
    {
        var bullets = new List<string>();
        string? current = null;
        foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("- ") || line.StartsWith("* "))
            {
                if (current != null) bullets.Add(current);
                current = line[2..];
            }
            else if (line.Length > 0 && raw.StartsWith("  ") && current != null && !line.StartsWith('#'))
            {
                current += " " + line;
            }
            else
            {
                if (current != null) bullets.Add(current);
                current = null;
                if (line.StartsWith("---")) break; // the download instructions start here
            }
        }
        if (current != null) bullets.Add(current);
        return bullets.Take(limit).Select(Plain).ToList();
    }

    private static string Plain(string text)
    {
        var result = text.Replace("**", "").Replace("`", "");
        result = Regex.Replace(result, @"\[([^\]]+)\]\([^)]+\)", "$1");
        // Long bullets are shortened at the end of their first sentence.
        if (result.Length > 150)
        {
            var end = result.IndexOf(". ", StringComparison.Ordinal);
            if (end >= 0) result = result[..end] + ".";
        }
        return result;
    }

    /// <summary>Reads GitHub's "list releases" answer. Drafts are skipped.</summary>
    public static IReadOnlyList<ReleaseInfo> ParseGitHubReleases(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return Array.Empty<ReleaseInfo>();
            var list = new List<ReleaseInfo>();
            foreach (var entry in document.RootElement.EnumerateArray())
            {
                if (entry.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) continue;
                if (!entry.TryGetProperty("tag_name", out var tagElement) || tagElement.GetString() is not { } tag) continue;
                var version = tag.StartsWith('v') ? tag[1..] : tag;
                string? Text(string name) =>
                    entry.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
                DateTime? date = DateTime.TryParse(Text("published_at"), System.Globalization.CultureInfo.InvariantCulture,
                                                   System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed) ? parsed : null;
                var prerelease = entry.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True;
                list.Add(new ReleaseInfo(version, Text("name") ?? $"SpiderNotch {version}", date, Text("body") ?? "",
                                         Text("html_url"), prerelease));
            }
            return list;
        }
        catch
        {
            return Array.Empty<ReleaseInfo>();
        }
    }
}

/// <summary>Links to the project on GitHub.</summary>
public sealed class AppLinks
{
    public string Repository { get; }

    public AppLinks(string repository)
    {
        Repository = string.IsNullOrWhiteSpace(repository) ? "ymmhzrtp7d-tech/SpiderNotch" : repository.Trim();
    }

    public string RepositoryUrl => $"https://github.com/{Repository}";
    public string ReleasesUrl => RepositoryUrl + "/releases";
    public string ChangelogUrl => RepositoryUrl + "/blob/main/CHANGELOG.md";
    public string PrivacyUrl => RepositoryUrl + "/blob/main/PRIVACY.md";
    public string LicenseUrl => RepositoryUrl + "/blob/main/LICENSE";
    public string HelpUrl => RepositoryUrl + "/blob/main/docs/TROUBLESHOOTING.md";
    public string ReleasesApiUrl => $"https://api.github.com/repos/{Repository}/releases?per_page=30";
    public string FeatureRequestUrl => RepositoryUrl + "/issues/new?template=feature_request.yml";

    /// <summary>Opens a new GitHub issue with the bug report form, pre-filled with this computer's details.</summary>
    public string BugReportUrl(string version, string system) =>
        RepositoryUrl + "/issues/new?template=bug_report.yml" +
        "&version=" + Uri.EscapeDataString(version) +
        "&macos=" + Uri.EscapeDataString(system);
}
