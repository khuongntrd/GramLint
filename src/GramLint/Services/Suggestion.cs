namespace GramLint.Services;

/// <summary>One rewrite option shown in the popup.</summary>
/// <param name="Label">Option name, e.g. "Fixed", "Clearer" or "Formal".</param>
/// <param name="Text">The rewritten text.</param>
public sealed record Suggestion(string Label, string Text);
