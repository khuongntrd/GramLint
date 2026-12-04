using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using GramLint.Services;

namespace GramLint.Views;

/// <summary>Small always-on-top popup near the cursor: loading state, the 3 suggestions, or a message.</summary>
public partial class SuggestionWindow : Window
{
    private IReadOnlyList<Suggestion> _suggestions = [];
    private Action? _action;

    public SuggestionWindow()
    {
        InitializeComponent();
        ActionButton.Click += (_, _) =>
        {
            var a = _action;
            Hide();
            a?.Invoke();
        };
        Deactivated += (_, _) => Dismiss(restoreFocus: false);
        Closing += (_, e) =>
        {
            if (AllowClose)
            {
                return;
            }

            e.Cancel = true; // e.g. Alt+F4: keep the window around for reuse
            Dismiss(restoreFocus: false);
        };
    }

    /// <summary>Raised with the chosen replacement text.</summary>
    public event Action<string>? Picked;

    /// <summary>Raised when the user dismisses the popup. True = via Esc (give focus back), false = clicked elsewhere.</summary>
    public event Action<bool>? Dismissed;

    /// <summary>Gets or sets a value indicating whether the window may really close (set when the app is quitting).</summary>
    public bool AllowClose { get; set; }

    public void ShowLoading(string status, string? original = null)
    {
        _suggestions = [];
        StatusText.Text = status;
        Progress.IsVisible = true;
        Progress.IsIndeterminate = true;
        OriginalText.Text = original?.Trim() ?? string.Empty;
        OriginalText.IsVisible = original is not null;
        EngineText.IsVisible = false;
        Options.ItemsSource = null;
        ActionRow.IsVisible = false;
    }

    public void ShowProgress(string status, double fraction)
    {
        StatusText.Text = status;
        Progress.IsVisible = true;
        Progress.IsIndeterminate = false;
        Progress.Value = fraction * 100;
    }

    /// <summary>Shows the rewrite options.</summary>
    /// <param name="suggestions">The options, picked with 1–3 or a click.</param>
    /// <param name="status">Header text; defaults to "Pick a replacement".</param>
    /// <param name="engine">Name of the model that produced them, shown as a footer ("via …").</param>
    public void ShowSuggestions(IReadOnlyList<Suggestion> suggestions, string? status = null, string? engine = null)
    {
        EngineText.Text = engine is null ? string.Empty : $"via {engine}";
        EngineText.IsVisible = engine is not null;
        _suggestions = suggestions;
        StatusText.Text = status ?? (suggestions.Count > 0 ? "Pick a replacement" : "No suggestions");
        Progress.IsVisible = false;
        Options.ItemsSource = suggestions.Select((s, i) => BuildOption(s, i + 1)).ToList();
        Activate(); // take keyboard focus for 1-3 / Esc
    }

    public void ShowMessage(string message, string? actionLabel = null, Action? action = null)
    {
        _suggestions = [];
        StatusText.Text = message;
        Progress.IsVisible = false;
        OriginalText.IsVisible = false;
        EngineText.IsVisible = false;
        Options.ItemsSource = null;
        _action = action;
        ActionRow.IsVisible = actionLabel is not null;
        ActionButton.Content = actionLabel;
    }

    /// <summary>Shows the popup near a point on screen.</summary>
    /// <param name="anchor">Point in screen pixels, or null to center on the primary screen.</param>
    public void ShowAt(PixelPoint? anchor)
    {
        var screen = anchor is { } p ? Screens.ScreenFromPoint(p) : null;
        screen ??= Screens.Primary;
        if (screen is not null)
        {
            var area = screen.WorkingArea;
            var w = (int)(Width * screen.Scaling);
            var h = (int)(260 * screen.Scaling); // estimate; SizeToContent sets the real height
            var pos = anchor ?? new PixelPoint(area.X + ((area.Width - w) / 2), area.Y + (area.Height / 3));
            pos = new PixelPoint(
                Math.Clamp(pos.X - (w / 4), area.X + 8, area.Right - w - 8),
                pos.Y + h + 24 > area.Bottom ? Math.Max(area.Y + 8, pos.Y - h - 16) : pos.Y + 24);
            Position = pos;
        }

        if (!IsVisible)
        {
            Show();
        }

        Activate();
    }

    public void Dismiss(bool restoreFocus)
    {
        if (!IsVisible)
        {
            return;
        }

        Hide();
        Dismissed?.Invoke(restoreFocus);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var index = e.Key switch
        {
            Key.D1 or Key.NumPad1 => 0,
            Key.D2 or Key.NumPad2 => 1,
            Key.D3 or Key.NumPad3 => 2,
            _ => -1,
        };
        if (index >= 0 && index < _suggestions.Count)
        {
            Pick(_suggestions[index].Text);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Dismiss(restoreFocus: true);
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    private void Pick(string text)
    {
        Hide();
        Picked?.Invoke(text);
    }

    private Button BuildOption(Suggestion s, int number)
    {
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(new TextBlock { Text = s.Label.ToUpperInvariant(), Classes = { "label" } });
        var key = new TextBlock { Text = number.ToString(), Classes = { "key" } };
        Grid.SetColumn(key, 1);
        header.Children.Add(key);

        var button = new Button
        {
            Classes = { "option" },
            Content = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    header,
                    new TextBlock { Text = s.Text.Trim(), TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Stretch },
                },
            },
        };
        button.Click += (_, _) => Pick(s.Text);
        return button;
    }
}
