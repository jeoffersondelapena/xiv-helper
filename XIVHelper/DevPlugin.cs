using System.Reflection;
using System.Text.Json;

namespace XIVHelper;

/// <summary>What Dalamud knows and does about a dev plugin's manifest, for the plugins this one loads.</summary>
public static class DevPlugin
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Has Dalamud read the plugin's manifest from disk again, as its own installer does before a load; false
    /// when the record has no such call (not a dev plugin).</summary>
    public static bool RereadManifest(object plugin)
    {
        var reread = plugin.GetType().GetMethod("ReloadManifest", Any, Type.EmptyTypes);
        if (reread is null) return false;
        reread.Invoke(plugin, null);
        return true;
    }

    /// <summary>Reads the game version a manifest says its build is for (null when it names none); false when the text
    /// is no manifest at all, as while it is being written.</summary>
    public static bool TryApplicable(string manifest, out string? version)
    {
        version = null;
        try
        {
            using var parsed = JsonDocument.Parse(manifest.TrimStart('\uFEFF'), Lenient);
            if (parsed.RootElement.ValueKind != JsonValueKind.Object) return false;
            // Dalamud's reader takes the name in any letter case
            foreach (var entry in parsed.RootElement.EnumerateObject())
                if (string.Equals(entry.Name, "ApplicableVersion", StringComparison.OrdinalIgnoreCase) && entry.Value.ValueKind == JsonValueKind.String)
                    version = entry.Value.GetString();
            return true;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>A game version as Dalamud reads it: up to five numbers, a missing one counting below zero; null for
    /// "any" and for what it would not read.</summary>
    public static int[]? Version(string? text)
    {
        if (text is null || text.Equals("any", StringComparison.OrdinalIgnoreCase)) return null;
        var parts = text.Split('.');
        if (parts.Length > 5) return null;
        var numbers = new[] { -1, -1, -1, -1, -1 };
        for (var i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i], out numbers[i]) || numbers[i] < 0) return null;
        return numbers;
    }

    /// <summary>Whether Dalamud refuses a build for that game version in this game: only when both are versions and the
    /// build's is the older.</summary>
    public static bool Refused(string? applicable, string? game)
    {
        if (Version(applicable) is not { } built || Version(game) is not { } runs) return false;
        for (var i = 0; i < 5; i++)
            if (built[i] != runs[i]) return built[i] < runs[i];
        return false;
    }
}
