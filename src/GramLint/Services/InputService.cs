using System.Collections.Concurrent;
using SharpHook;
using SharpHook.Data;
using SharpHook.Simulation;

namespace GramLint.Services;

/// <summary>
/// Global keyboard/mouse hook (hotkey + cursor position) and keystroke simulation (copy/paste),
/// via SharpHook (libuiohook) on both Windows and macOS.
/// </summary>
public sealed class InputService : IDisposable
{
    private static readonly KeyCode[] ModifierKeys =
    [
        KeyCode.VcLeftControl, KeyCode.VcRightControl, KeyCode.VcLeftShift, KeyCode.VcRightShift,
        KeyCode.VcLeftAlt, KeyCode.VcRightAlt, KeyCode.VcLeftMeta, KeyCode.VcRightMeta,
    ];

    private readonly TaskPoolGlobalHook _hook = new();
    private readonly IEventSimulator _simulator = EventSimulator.Create("GramLint");
    private readonly ConcurrentDictionary<KeyCode, byte> _heldModifiers = new();
    private volatile Hotkey _hotkey;
    private volatile Action<string?>? _recorder;

    public event Action? HotkeyPressed;

    /// <summary>Last known mouse position in the hook's coordinate space (pixels on Windows, points on macOS).</summary>
    public (int X, int Y) MousePosition { get; private set; }

    public InputService(string hotkey)
    {
        _hotkey = Hotkey.Parse(hotkey);
        _hook.KeyPressed += OnKeyPressed;
        _hook.KeyReleased += (_, e) => _heldModifiers.TryRemove(e.Data.KeyCode, out byte _);
        _hook.MouseMoved += (_, e) => MousePosition = (e.Data.X, e.Data.Y);
        _hook.MouseDragged += (_, e) => MousePosition = (e.Data.X, e.Data.Y);
    }

    public string HotkeyDisplay => _hotkey.ToString();

    /// <summary>Canonical form for settings.json, e.g. "Cmd+Shift+G".</summary>
    public string HotkeySetting => _hotkey.ToSetting();

    /// <summary>Changes the hotkey at runtime. Throws <see cref="FormatException"/> if invalid.</summary>
    public void SetHotkey(string hotkey) => _hotkey = Hotkey.Parse(hotkey);

    /// <summary>Formats a hotkey string for display, e.g. "Cmd+Shift+G" → "⇧⌘G".</summary>
    public static string Display(string hotkey) => Hotkey.Parse(hotkey).ToString();

    /// <summary>
    /// Captures the next key combination pressed anywhere (the hook sees it before the OS or other
    /// apps do, so system shortcuts can be recorded too). Calls back with the setting string,
    /// or null if Esc was pressed. The hotkey does not fire while recording.
    /// </summary>
    public void RecordNextHotkey(Action<string?> onRecorded) => _recorder = onRecorded;

    public void CancelRecording() => _recorder = null;

    /// <summary>Starts the hook on a background thread. Faults if the OS denies access (macOS Accessibility).</summary>
    public Task StartAsync() => _hook.RunAsync();

    private void OnKeyPressed(object? sender, KeyboardHookEventArgs e)
    {
        var key = e.Data.KeyCode;
        if (ModifierKeys.Contains(key)) { _heldModifiers[key] = 0; return; }
        if (e.RawEvent.Mask.HasFlag(EventMask.SimulatedEvent)) return; // our own Ctrl/Cmd+C/V

        if (_recorder is { } recorder)
        {
            var mask = e.RawEvent.Mask;
            if (key == KeyCode.VcEscape && !(mask.HasCtrl() || mask.HasAlt() || mask.HasMeta() || mask.HasShift()))
            {
                e.SuppressEvent = true;
                _recorder = null;
                recorder(null);
            }
            else if (mask.HasCtrl() || mask.HasAlt() || mask.HasMeta()) // needs a real modifier
            {
                e.SuppressEvent = true;
                _recorder = null;
                recorder(new Hotkey(key, mask.HasCtrl(), mask.HasAlt(), mask.HasShift(), mask.HasMeta()).ToSetting());
            }
            return;
        }

        if (key == _hotkey.Key && _hotkey.Matches(e.RawEvent.Mask))
        {
            e.SuppressEvent = true; // don't let the focused app also receive the shortcut
            HotkeyPressed?.Invoke();
        }
    }

    /// <summary>The user is still holding the hotkey modifiers; a simulated Ctrl+C would become Ctrl+Alt+C.</summary>
    public async Task WaitForModifiersReleasedAsync(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!_heldModifiers.IsEmpty && DateTime.UtcNow < deadline)
            await Task.Delay(15);
        _heldModifiers.Clear(); // don't let a missed key-up slow down every later hotkey
        await Task.Delay(30);
    }

    public void SimulateCopy() => SimulateShortcut(KeyCode.VcC);
    public void SimulatePaste() => SimulateShortcut(KeyCode.VcV);

    private void SimulateShortcut(KeyCode key)
    {
        var modifier = OperatingSystem.IsMacOS() ? KeyCode.VcLeftMeta : KeyCode.VcLeftControl;
        _simulator.SimulateKeyPress(modifier);
        _simulator.SimulateKeyPress(key);
        _simulator.SimulateKeyRelease(key);
        _simulator.SimulateKeyRelease(modifier);
    }

    public void Dispose()
    {
        _hook.Dispose();
        (_simulator as IDisposable)?.Dispose();
    }

    private sealed record Hotkey(KeyCode Key, bool Ctrl, bool Alt, bool Shift, bool Meta)
    {
        public bool Matches(EventMask mask) =>
            mask.HasCtrl() == Ctrl && mask.HasAlt() == Alt && mask.HasShift() == Shift && mask.HasMeta() == Meta;

        public static Hotkey Parse(string text)
        {
            bool ctrl = false, alt = false, shift = false, meta = false;
            KeyCode? key = null;
            foreach (var raw in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                switch (raw.ToLowerInvariant())
                {
                    case "ctrl" or "control": ctrl = true; break;
                    case "alt" or "option" or "opt": alt = true; break;
                    case "shift": shift = true; break;
                    case "cmd" or "command" or "win" or "meta" or "super": meta = true; break;
                    default:
                        key = Enum.TryParse<KeyCode>("Vc" + raw, ignoreCase: true, out var k)
                            ? k
                            : throw new FormatException($"Unknown key '{raw}' in hotkey '{text}'.");
                        break;
                }
            }
            if (key is null) throw new FormatException($"Hotkey '{text}' has no key.");
            if (!(ctrl || alt || meta)) throw new FormatException($"Hotkey '{text}' needs Ctrl, Alt or Cmd.");
            return new Hotkey(key.Value, ctrl, alt, shift, meta);
        }

        public override string ToString()
        {
            var mac = OperatingSystem.IsMacOS();
            var parts = new List<string>();
            if (Ctrl) parts.Add(mac ? "⌃" : "Ctrl");
            if (Alt) parts.Add(mac ? "⌥" : "Alt");
            if (Shift) parts.Add(mac ? "⇧" : "Shift");
            if (Meta) parts.Add(mac ? "⌘" : "Win");
            parts.Add(Key.ToString()[2..]);
            return string.Join(mac ? "" : "+", parts);
        }

        public string ToSetting()
        {
            var parts = new List<string>();
            if (Ctrl) parts.Add("Ctrl");
            if (Alt) parts.Add("Alt");
            if (Shift) parts.Add("Shift");
            if (Meta) parts.Add(OperatingSystem.IsMacOS() ? "Cmd" : "Win");
            parts.Add(Key.ToString()[2..]);
            return string.Join("+", parts);
        }
    }
}
