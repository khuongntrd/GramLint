using System.Runtime.InteropServices;

namespace GramLint.Services;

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
        try
        {
            code = FmAvailability();
        }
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
    public void Prewarm() => Task.Run(FmPrewarm);

    public async Task<IReadOnlyList<Suggestion>> SuggestAsync(string text, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            // The native call blocks and can't be interrupted; a cancelled request's result is discarded.
            var json = await Task.Run(
                () =>
                {
                    var ptr = FmRewrite(text.Trim());
                    try
                    {
                        return Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
                    }
                    finally
                    {
                        Free(ptr);
                    }
                },
                ct);
            ct.ThrowIfCancellationRequested();

            if (json.Contains("\"error\"", StringComparison.Ordinal))
            {
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("error", out var err))
                {
                    throw new InvalidOperationException($"Apple Intelligence: {err.GetString()}");
                }
            }

            return Suggestions.FromJson(json, text);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
    }

    [LibraryImport(Lib, EntryPoint = "gl_fm_availability")]
    private static partial int FmAvailability();

    [LibraryImport(Lib, EntryPoint = "gl_fm_prewarm")]
    private static partial void FmPrewarm();

    [LibraryImport(Lib, EntryPoint = "gl_fm_rewrite", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint FmRewrite(string text);

    [LibraryImport(Lib, EntryPoint = "gl_free")]
    private static partial void Free(nint p);
}
