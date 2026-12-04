namespace GramLint.Services;

/// <summary>Produces the three rewrites (Fixed / Clearer / Formal) of a selected text.</summary>
public interface IRewriteEngine : IDisposable
{
    /// <summary>Gets the name shown in the tray menu, e.g. "Apple Intelligence (built-in)".</summary>
    string DisplayName { get; }

    /// <summary>Gets the short name for the suggestions popup, e.g. "Apple Intelligence · on-device".</summary>
    string ShortName { get; }

    /// <summary>Rewrites a text three ways.</summary>
    /// <param name="text">The selected text.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>Up to three suggestions: Fixed, Clearer and Formal.</returns>
    Task<IReadOnlyList<Suggestion>> SuggestAsync(string text, CancellationToken ct);
}
