using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using GramLint.Services;
using GramLint.Views;

namespace GramLint;

public partial class App : Application
{
    private readonly FocusHelper _focus = new();
    private readonly List<(AiEngineMode Mode, NativeMenuItem Item)> _engineItems = [];
    private AppSettings _settings = null!;
    private LocalModelEngine _local = null!;
    private IRewriteEngine? _builtIn;          // OS model (Apple Intelligence), created when available
    private string _builtInReason = string.Empty;
    private InputService _input = null!;
    private SelectionService _selection = null!;
    private SuggestionWindow _popup = null!;

    private NativeMenuItem _hotkeyItem = null!;
    private NativeMenuItem _statusItem = null!;
    private NativeMenuItem _permissionItem = null!;
    private ShortcutWindow? _shortcutWindow;
    private NativeMenuItem _downloadItem = null!;

    private CancellationTokenSource? _requestCts;
    private CancellationTokenSource? _downloadCts;
    private bool _busy;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _settings = AppSettings.Load();
            Log.Write($"--- GramLint started, hotkey={_settings.Hotkey}, engine={_settings.AiEngine}");
            _local = new LocalModelEngine(_settings);

            _popup = new SuggestionWindow();
            _popup.Picked += text => _ = ReplaceAsync(text);
            _popup.Dismissed += restoreFocus =>
            {
                _requestCts?.Cancel();
                if (restoreFocus)
                {
                    _focus.Restore();
                }
            };

            _input = CreateInput();
            _selection = new SelectionService(_input);

            SetupTray();
            _ = StartHookAsync();

            _ = InitEngineAsync();

            desktop.Exit += (_, _) =>
            {
                _downloadCts?.Cancel();
                _requestCts?.Cancel();
                _input.Dispose();
                _local.Dispose();
                _builtIn?.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static NativeMenuItem Item(string header, Action onClick)
    {
        var item = new NativeMenuItem(header);
        item.Click += (_, _) => onClick();
        return item;
    }

    private static void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

    // ------------------------------------------------------------------ hotkey → suggestions → paste
    private InputService CreateInput()
    {
        InputService input;
        try
        {
            input = new InputService(_settings.Hotkey);
        }
        catch (FormatException ex)
        {
            ShowMessage($"{ex.Message} Using the default hotkey.");
            input = new InputService(new AppSettings().Hotkey);
        }

        input.HotkeyPressed += () => Dispatcher.UIThread.Post(() => _ = SuggestAsync());
        return input;
    }

    private async Task StartHookAsync()
    {
        if (!MacPermissions.HasAccessibility)
        {
            // Only the native macOS prompt; our own status lives in the menu bar menu.
            MacPermissions.RequestAccessibility();
            _permissionItem.IsVisible = true;
            while (!MacPermissions.HasAccessibility)
            {
                await Task.Delay(2000);
            }

            _permissionItem.IsVisible = false;
        }

        Log.Write($"starting hook, trusted={MacPermissions.HasAccessibility}");
        try
        {
            await _input.StartAsync();
        }
        catch (Exception ex)
        {
            Log.Write($"hook failed: {ex}");
            ShowMessage($"Could not register the global hotkey: {ex.Message}");
        }
    }

    private async Task SuggestAsync()
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        _requestCts?.Cancel();
        var cts = _requestCts = new CancellationTokenSource();
        try
        {
            _popup.Hide();
            _focus.Capture();
            var text = await _selection.CaptureSelectionAsync();
            var anchor = MouseAnchor();

            if (string.IsNullOrWhiteSpace(text))
            {
                ShowMessage($"Select some text first, then press {_input.HotkeyDisplay}.", anchor: anchor);
                return;
            }

            if (text.Length > _settings.MaxSelectionChars)
            {
                ShowMessage($"Selection is too long ({text.Length} chars, max {_settings.MaxSelectionChars}).", anchor: anchor);
                return;
            }

            var engine = ResolveEngine(out var problem, out var needsDownload);
            if (engine is null)
            {
                if (needsDownload)
                {
                    PromptDownload(anchor);
                }
                else
                {
                    ShowMessage(problem ?? "No AI engine available.", anchor: anchor);
                }

                return;
            }

            // "Checking with Apple Intelligence…" / "Checking with Local model…"
            _popup.ShowLoading(
                engine is LocalModelEngine { IsLoaded: false } ? "Loading local model…" : $"Checking with {engine.ShortName.Split(" · ")[0]}…", text);
            _popup.ShowAt(anchor);

            IReadOnlyList<Suggestion> suggestions;
            var usedName = engine.ShortName;
            try
            {
                suggestions = await Task.Run(() => engine.SuggestAsync(text, cts.Token), cts.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && engine != _local
                                       && _settings.AiEngine == AiEngineMode.Auto && _local.ModelExists)
            {
                // e.g. Apple Intelligence refused the text (safety filter) or isn't ready: use the local model.
                Log.Write($"built-in engine failed, falling back to local model: {ex.Message}");
                suggestions = await Task.Run(() => _local.SuggestAsync(text, cts.Token), cts.Token);
                usedName = $"{_local.ShortName} ({engine.ShortName.Split(" · ")[0]} couldn't handle this text)";
            }

            if (cts.IsCancellationRequested)
            {
                return;
            }

            var noMistakes = suggestions.Count > 0 && suggestions[0].Text == text;
            _popup.ShowSuggestions(suggestions, noMistakes ? "✓ No mistakes found — or pick a rewrite" : null, usedName);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            ShowMessage($"Error: {ex.Message}");
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task ReplaceAsync(string text)
    {
        try
        {
            _focus.Restore();
            await Task.Delay(150); // let the target window become key again
            await _selection.ReplaceSelectionAsync(text);
        }
        catch (Exception ex)
        {
            ShowMessage($"Could not paste: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ helpers
    private PixelPoint? MouseAnchor()
    {
        return _input.MousePosition is var (x, y) ? ToPixels(x, y) : null;
    }

    /// <summary>Converts a point in the hook's coordinates into Avalonia screen pixels.</summary>
    private PixelPoint? ToPixels(int x, int y)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return new PixelPoint(x, y);
        }

        // macOS reports points; Avalonia positions windows in pixels (points × backing scale).
        var screens = _popup.Screens.All;
        foreach (var screen in screens)
        {
            var b = screen.Bounds;
            var s = screen.Scaling;
            if (x >= b.X / s && x < b.Right / s && y >= b.Y / s && y < b.Bottom / s)
            {
                return new PixelPoint((int)(x * s), (int)(y * s));
            }
        }

        // No match (e.g. bounds reported differently): fall back to the primary screen's scale.
        var fallback = (_popup.Screens.Primary ?? screens.FirstOrDefault())?.Scaling ?? 1;
        Log.Write($"ToPixels({x},{y}): no screen matched [{string.Join("; ", screens.Select(sc => $"{sc.Bounds} x{sc.Scaling}"))}], using x{fallback}");
        return new PixelPoint((int)(x * fallback), (int)(y * fallback));
    }

    private void ShowMessage(string message, string? actionLabel = null, Action? action = null, PixelPoint? anchor = null)
    {
        _popup.ShowMessage(message, actionLabel, action);
        _popup.ShowAt(anchor);
    }

    // ------------------------------------------------------------------ AI engine

    /// <summary>
    /// Picks the engine for the current setting. Returns null when nothing is usable yet:
    /// <paramref name="needsDownload"/> = the local model must be downloaded, else <paramref name="problem"/> says why.
    /// </summary>
    private IRewriteEngine? ResolveEngine(out string? problem, out bool needsDownload)
    {
        problem = null;
        needsDownload = false;
        if (_settings.AiEngine != AiEngineMode.Local)
        {
            _builtIn ??= BuiltInEngine.TryCreate(out _builtInReason); // re-checked until available
            if (_builtIn is not null)
            {
                return _builtIn;
            }

            if (_settings.AiEngine == AiEngineMode.BuiltIn)
            {
                problem = $"{_builtInReason}. Choose AI engine → Local model in the menu to use a downloaded model instead.";
                return null;
            }
        }

        if (_local.ModelExists)
        {
            return _local;
        }

        needsDownload = true;
        return null;
    }

    /// <summary>Prepares the selected engine (prewarm / load / offer download) and updates the menu.</summary>
    private async Task InitEngineAsync()
    {
        var engine = ResolveEngine(out var problem, out var needsDownload);
        UpdateEngineMenu();
        Log.Write($"engine: mode={_settings.AiEngine} → {engine?.DisplayName ?? (needsDownload ? "needs download" : problem)}; built-in: {_builtInReason}");
        switch (engine)
        {
            case AppleIntelligenceEngine apple:
                apple.Prewarm();
                SetStatus($"AI: {apple.DisplayName}");
                break;
            case LocalModelEngine:
                await LoadModelAsync();
                break;
            case null when needsDownload:
                PromptDownload();
                break;
            case null:
                SetStatus("AI: unavailable");
                ShowMessage(problem!);
                break;
            default:
                SetStatus($"AI: {engine.DisplayName}");
                break;
        }
    }

    private void UpdateEngineMenu()
    {
        foreach (var (mode, item) in _engineItems) item.IsChecked = mode == _settings.AiEngine;
        var usingBuiltIn = _settings.AiEngine != AiEngineMode.Local && _builtIn is not null;
        _downloadItem.IsVisible = !_local.ModelExists && !usingBuiltIn && _settings.AiEngine != AiEngineMode.BuiltIn;
    }

    private void SetEngineMode(AiEngineMode mode)
    {
        _settings.AiEngine = mode;
        _settings.Save();
        _ = InitEngineAsync();
    }

    private async Task LoadModelAsync()
    {
        SetStatus("AI: loading local model…");
        try
        {
            await Task.Run(() => _local.EnsureLoadedAsync());
            SetStatus($"AI: {_local.DisplayName}");
        }
        catch (Exception ex)
        {
            SetStatus("AI: local model failed to load");
            ShowMessage($"Could not load the model: {ex.Message}");
        }
    }

    private void PromptDownload(PixelPoint? anchor = null)
    {
        SetStatus("AI: local model not downloaded");
        var why = _settings.AiEngine == AiEngineMode.Auto && _builtInReason is { Length: > 0 } r && r != "Available" ? $"{r}, so GramLint " : "GramLint ";
        ShowMessage(
            $"{why}needs a local AI model ({Path.GetFileName(_settings.ModelPath)}, ~1 GB, one-time download).",
            "Download model",
            () => _ = DownloadModelAsync(),
            anchor);
    }

    private async Task DownloadModelAsync()
    {
        if (_downloadCts is not null)
        {
            return; // already downloading
        }

        _downloadCts = new CancellationTokenSource();
        _downloadItem.IsEnabled = false;
        _popup.ShowLoading("Downloading model…");
        _popup.ShowAt(null);

        var progress = new Progress<double>(p =>
        {
            SetStatus($"AI: downloading local model {p:P0}");
            _popup.ShowProgress($"Downloading model… {p:P0}", p);
        });
        try
        {
            await ModelDownloader.DownloadAsync(_settings.ModelUrl, _settings.ModelPath, progress, _downloadCts.Token);
            _popup.ShowLoading("Loading model…");
            await LoadModelAsync();
            ShowMessage($"Ready! Select text anywhere and press {_input.HotkeyDisplay}.");
        }
        catch (OperationCanceledException)
        {
            SetStatus("AI: local model not downloaded");
        }
        catch (Exception ex)
        {
            SetStatus("AI: local model not downloaded");
            ShowMessage($"Download failed: {ex.Message}", "Retry", () => _ = DownloadModelAsync());
        }
        finally
        {
            _downloadCts = null;
            _downloadItem.IsEnabled = true;
            UpdateEngineMenu();
        }
    }

    // ------------------------------------------------------------------ tray / menu bar
    private void SetupTray()
    {
        var mac = OperatingSystem.IsMacOS();
        _statusItem = new NativeMenuItem("AI: …") { IsEnabled = false };
        _downloadItem = new NativeMenuItem("Download local model…") { IsVisible = false };
        _downloadItem.Click += (_, _) => _ = DownloadModelAsync();

        _permissionItem = new NativeMenuItem("⚠ Accessibility permission needed — click to open") { IsVisible = false };
        _permissionItem.Click += (_, _) => MacPermissions.OpenAccessibilitySettings();
        _hotkeyItem = new NativeMenuItem { IsEnabled = false };
        UpdateHotkeyItem();

        var menu = new NativeMenu
        {
            _permissionItem,
            _hotkeyItem,
            _statusItem,
            new NativeMenuItemSeparator(),
            Item("Change shortcut…", ShowShortcutWindow),
            EngineMenu(),
            _downloadItem,
            Item("Edit settings…", () => Open(AppSettings.SettingsPath)),
            Item("Open models folder", () => Open(AppSettings.ModelsDir)),
        };
        if (mac)
        {
            menu.Add(Item("Accessibility permission…", MacPermissions.OpenAccessibilitySettings));
        }

        menu.Add(new NativeMenuItemSeparator());
        menu.Add(Item("Quit GramLint", Quit));

        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri(
                mac ? "avares://GramLint/Assets/tray-template.png" : "avares://GramLint/Assets/tray.png"))),
            ToolTipText = "GramLint",
            Menu = menu,
        };
        if (mac)
        {
            MacOSProperties.SetIsTemplateIcon(tray, true); // follows light/dark menu bar
        }

        TrayIcon.SetIcons(this, [tray]);
    }

    private NativeMenuItem EngineMenu()
    {
        var submenu = new NativeMenu();
        var builtInName = OperatingSystem.IsMacOS() ? "Built-in (Apple Intelligence)" : "Built-in";
        foreach (var (mode, label) in new[]
                 {
                     (AiEngineMode.Auto, "Automatic (built-in if available)"),
                     (AiEngineMode.BuiltIn, builtInName),
                     (AiEngineMode.Local, "Local model (download)"),
                 })
        {
            var item = new NativeMenuItem(label) { ToggleType = MenuItemToggleType.Radio, IsChecked = mode == _settings.AiEngine };
            item.Click += (_, _) => SetEngineMode(mode);
            submenu.Add(item);
            _engineItems.Add((mode, item));
        }

        return new NativeMenuItem("AI engine") { Menu = submenu };
    }

    private void UpdateHotkeyItem() => _hotkeyItem.Header = $"Select text, then press {_input.HotkeyDisplay}";

    private void ShowShortcutWindow()
    {
        if (_shortcutWindow is null)
        {
            _shortcutWindow = new ShortcutWindow(_input, ApplyHotkey);
            _shortcutWindow.Closed += (_, _) => _shortcutWindow = null;
        }

        _shortcutWindow.Show();
        _shortcutWindow.Activate();
    }

    /// <summary>Validates, applies immediately and persists a new hotkey. Throws FormatException if invalid.</summary>
    private void ApplyHotkey(string hotkey)
    {
        _input.SetHotkey(hotkey);
        _settings.Hotkey = _input.HotkeySetting;
        _settings.Save();
        UpdateHotkeyItem();
    }

    private void SetStatus(string text) => Dispatcher.UIThread.Post(() => _statusItem.Header = text);

    private void Quit()
    {
        _popup.AllowClose = true;
        (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }
}
