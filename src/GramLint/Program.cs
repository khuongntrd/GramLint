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
            return Check(string.Join(' ', rest)).GetAwaiter().GetResult();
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

    /// <summary>Headless test of the model: GramLint --check "text with mistake".</summary>
    private static async Task<int> Check(string text)
    {
        var settings = AppSettings.Load();
        using var engine = new GrammarEngine(settings);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        await engine.EnsureLoadedAsync();
        Console.WriteLine($"Model loaded in {sw.ElapsedMilliseconds} ms");
        sw.Restart();
        foreach (var s in await engine.SuggestAsync(text, CancellationToken.None))
        {
            Console.WriteLine($"[{s.Label}] {s.Text}");
        }

        Console.WriteLine($"Generated in {sw.ElapsedMilliseconds} ms");
        return 0;
    }
}
