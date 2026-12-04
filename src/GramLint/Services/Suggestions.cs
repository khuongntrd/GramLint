using System.Text.Json;

namespace GramLint.Services;

/// <summary>Helpers shared by the rewrite engines.</summary>
public static class Suggestions
{
    /// <summary>Parses {"fixed","clearer","formal"} into suggestions, keeping the selection's surrounding whitespace.</summary>
    /// <param name="json">The model's JSON output.</param>
    /// <param name="original">The selected text the rewrites replace.</param>
    /// <returns>The non-empty suggestions, in Fixed, Clearer, Formal order.</returns>
    public static IReadOnlyList<Suggestion> FromJson(string json, string original)
    {
        using var doc = JsonDocument.Parse(json);
        string Get(string key) => doc.RootElement.TryGetProperty(key, out var v)
            ? (v.GetString() ?? string.Empty).Replace("<text>", string.Empty).Replace("</text>", string.Empty).Trim()
            : string.Empty;

        var list = new List<Suggestion>
        {
            new("Fixed", Get("fixed")),
            new("Clearer", Get("clearer")),
            new("Formal", Get("formal")),
        };

        // Preserve surrounding whitespace of the selection (e.g. a trailing newline the user selected).
        var lead = original[..(original.Length - original.TrimStart().Length)];
        var trail = original[original.TrimEnd().Length..];
        return list.Where(s => s.Text.Length > 0)
                   .Select(s => s with { Text = lead + s.Text + trail })
                   .ToList();
    }
}
