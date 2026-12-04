namespace GramLint.Services;

/// <summary>
/// The operating system's own on-device model, when the machine has one, so no download is needed.
/// macOS: Apple Intelligence (Foundation Models, macOS 26+ on Apple silicon).
/// Windows: not implemented yet. Windows AI / Phi Silica on Copilot+ PCs would plug in here.
/// </summary>
public static class BuiltInEngine
{
    /// <summary>Returns the built-in engine if it is usable right now.</summary>
    /// <param name="reason">Human-readable status: why it is unavailable, or which model will be used.</param>
    /// <returns>The engine, or null when the system has no usable built-in model.</returns>
    public static IRewriteEngine? TryCreate(out string reason)
    {
        if (OperatingSystem.IsMacOS())
        {
            return AppleIntelligenceEngine.IsAvailable(out reason) ? new AppleIntelligenceEngine() : null;
        }

        reason = "No built-in AI support on this system yet";
        return null;
    }
}
