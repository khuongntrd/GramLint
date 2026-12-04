using System.Runtime.InteropServices;

namespace GramLint.Services;

/// <summary>
/// The operating system's own on-device model, when the machine has one, so no download is needed.
/// macOS: Apple Intelligence (Foundation Models, macOS 26+ on Apple silicon).
/// Windows: not implemented yet. Windows AI / Phi Silica on Copilot+ PCs would plug in here.
/// </summary>
public static class BuiltInEngine
{
    /// <summary>Returns the built-in engine if usable right now; otherwise null and a human-readable reason.</summary>
    public static IRewriteEngine? TryCreate(out string reason)
    {
        if (OperatingSystem.IsMacOS())
            return AppleIntelligenceEngine.IsAvailable(out reason) ? new AppleIntelligenceEngine() : null;

        reason = "No built-in AI support on this system yet";
        return null;
    }
}

/// <summary>Apple's on-device foundation model via the Swift bridge (libGramLintApple.dylib).</summary>
public sealed partial class AppleIntelligenceEngine : IRewriteEngine
{
    private const string Lib = "GramLintApple";
    private readonly SemaphoreSlim _gate = new(1, 1);

    public string DisplayName => "Apple Intelligence (built-in)";
    public string ShortName => "Apple Intelligence · on-device";

    public static bool IsAvailable(out string reason)
    {
        if (!OperatingSystem.IsMacOSVersionAtLeast(26) || RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
        {
            reason = "Apple Intelligence needs macOS 26 or later on Apple silicon";
            return false;
        }
        int code;
        try { code = gl_fm_availability(); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            reason = "The Apple Intelligence bridge library is missing from this build";
            return false;
        }
        reason = code switch
        {
            0 => "Available",
            1 => "This Mac can't run Apple Intelligence",
            2 => "Apple Intelligence is turned off (System Settings → Apple Intelligence & Siri)",
            3 => "Apple Intelligence is still downloading its model",
            _ => "Apple Intelligence is unavailable",
        };
        return code == 0;
    }

    /// <summary>Loads the model in the background so the first request is fast.</summary>
    public void Prewarm() => Task.Run(gl_fm_prewarm);

    public async Task<IReadOnlyList<Suggestion>> SuggestAsync(string text, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            // The native call blocks and can't be interrupted; a cancelled request's result is discarded.
            var json = await Task.Run(() =>
            {
                var ptr = gl_fm_rewrite(text.Trim());
                try { return Marshal.PtrToStringUTF8(ptr) ?? ""; }
                finally { gl_free(ptr); }
            }, ct);
            ct.ThrowIfCancellationRequested();

            if (json.Contains("\"error\"", StringComparison.Ordinal))
            {
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("error", out var err))
                    throw new InvalidOperationException($"Apple Intelligence: {err.GetString()}");
            }
            return Suggestions.FromJson(json, text);
        }
        finally { _gate.Release(); }
    }

    public void Dispose() { }

    [LibraryImport(Lib)] private static partial int gl_fm_availability();
    [LibraryImport(Lib)] private static partial void gl_fm_prewarm();
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] private static partial IntPtr gl_fm_rewrite(string text);
    [LibraryImport(Lib)] private static partial void gl_free(IntPtr p);
}
