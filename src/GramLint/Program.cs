using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using GramLint.Services;

namespace GramLint;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // --version: used by CI as a smoke test of the packaged app.
        if (args is ["--version"])
        {
            Console.WriteLine($"GramLint {typeof(Program).Assembly
                .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>()?.InformationalVersion}");
            return 0;
        }

        if (args is ["--check", .. var rest])
        {
            return Check(rest).GetAwaiter().GetResult();
        }

        // Only one instance: two global hooks would both fire on the hotkey.
        using var mutex = new Mutex(true, "GramLint.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            return 0;
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new MacOSPlatformOptions { ShowInDock = false }) // menu-bar only app
            .LogToTrace();

    /// <summary>
    /// Headless test: GramLint --check [--engine builtin|local] "text with mistake".
    /// Default engine follows settings (Auto: built-in if available).
    /// </summary>
    private static async Task<int> Check(string[] args)
    {
        var settings = AppSettings.Load();
        var mode = settings.AiEngine;
        if (args is ["--engine", var e, .. var rest])
        {
            mode = Enum.Parse<AiEngineMode>(e.Replace("builtin", "BuiltIn"), true);
            args = rest;
        }

        var text = string.Join(' ', args);

        IRewriteEngine? engine = null;
        if (mode != AiEngineMode.Local)
        {
            engine = BuiltInEngine.TryCreate(out var reason);
            Console.WriteLine($"Built-in: {reason}");
            if (engine is null && mode == AiEngineMode.BuiltIn)
            {
                return 1;
            }
        }

        engine ??= new LocalModelEngine(settings);
        using var _ = engine;
        Console.WriteLine($"Engine: {engine.DisplayName}  (popup shows: via {engine.ShortName})");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        foreach (var s in await engine.SuggestAsync(text, CancellationToken.None))
        {
            Console.WriteLine($"[{s.Label}] {s.Text}");
        }

        Console.WriteLine($"Done in {sw.ElapsedMilliseconds} ms");
        return 0;
    }
}
