using System.Text.Json;

namespace GramLint.Services;

public sealed record Suggestion(string Label, string Text);

/// <summary>Produces the three rewrites (Fixed / Clearer / Formal) of a selected text.</summary>
public interface IRewriteEngine : IDisposable
{
    /// <summary>Shown in the tray menu, e.g. "Apple Intelligence (built-in)".</summary>
    string DisplayName { get; }

    /// <summary>Short name for the suggestions popup, e.g. "Apple Intelligence · on-device".</summary>
    string ShortName { get; }

    Task<IReadOnlyList<Suggestion>> SuggestAsync(string text, CancellationToken ct);
}

public static class Suggestions
{
    /// <summary>Parses {"fixed","clearer","formal"} into suggestions, keeping the selection's surrounding whitespace.</summary>
    public static IReadOnlyList<Suggestion> FromJson(string json, string original)
    {
        using var doc = JsonDocument.Parse(json);
        string Get(string key) => doc.RootElement.TryGetProperty(key, out var v)
            ? (v.GetString() ?? "").Replace("<text>", "").Replace("</text>", "").Trim()
            : "";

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
