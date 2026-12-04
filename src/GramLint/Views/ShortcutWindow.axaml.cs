using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using GramLint.Services;

namespace GramLint.Views;

/// <summary>Shows the current hotkey and records a new one via the global hook.</summary>
public partial class ShortcutWindow : Window
{
    private readonly InputService _input;
    private readonly Action<string> _apply;
    private bool _recording;

    /// <summary>Initializes a new instance of the <see cref="ShortcutWindow"/> class. Used by the XAML designer only.</summary>
    public ShortcutWindow()
        : this(null!, _ => { })
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ShortcutWindow"/> class.</summary>
    /// <param name="input">Input service that records the new shortcut and reports the current one.</param>
    /// <param name="apply">Called with the new hotkey setting string after it is validated.</param>
    public ShortcutWindow(InputService input, Action<string> apply)
    {
        InitializeComponent();
        _input = input;
        _apply = apply;

        RecordButton.Click += (_, _) => StartRecording();
        ResetButton.Click += (_, _) => Apply(new AppSettings().Hotkey);
        Closed += (_, _) => _input?.CancelRecording();
        Opened += (_, _) => ShowCurrent();
    }

    private void ShowCurrent(string? hint = null)
    {
        _recording = false;
        ShortcutText.Text = _input.HotkeyDisplay;
        ShortcutBox.BorderBrush = (IBrush?)this.FindResource("SystemControlForegroundBaseLowBrush");
        HintText.Text = hint ?? "Tip: use at least one of " +
            (OperatingSystem.IsMacOS() ? "⌘, ⌥ or ⌃" : "Ctrl, Alt or Win") + ", plus a letter or key.";
        RecordButton.Content = "Record new shortcut";
    }

    private void StartRecording()
    {
        if (_recording)
        {
            _input.CancelRecording();
            ShowCurrent();
            return;
        }

        _recording = true;
        ShortcutText.Text = "Press keys…";
        ShortcutBox.BorderBrush = new SolidColorBrush(Color.Parse("#16A34A"));
        HintText.Text = "Press the new combination now. Esc cancels.";
        RecordButton.Content = "Cancel";

        _input.RecordNextHotkey(result => Dispatcher.UIThread.Post(() =>
        {
            if (result is null)
            {
                ShowCurrent();
            }
            else
            {
                Apply(result);
            }
        }));
    }

    private void Apply(string hotkey)
    {
        try
        {
            _apply(hotkey);
            ShowCurrent($"Saved. Press {_input.HotkeyDisplay} with text selected to try it.");
        }
        catch (FormatException ex)
        {
            ShowCurrent(ex.Message);
        }
    }
}
