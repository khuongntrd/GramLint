using TextCopy;

namespace GramLint.Services;

/// <summary>
/// Reads the selected text of whatever app is focused (by simulating copy) and replaces it
/// (by simulating paste), restoring the user's clipboard text afterwards.
/// </summary>
/// <param name="input">Input service used to simulate the copy and paste shortcuts.</param>
public sealed class SelectionService(InputService input)
{
    private string? _savedClipboard;

    public async Task<string?> CaptureSelectionAsync()
    {
        await input.WaitForModifiersReleasedAsync(TimeSpan.FromSeconds(2));

        _savedClipboard = await ClipboardService.GetTextAsync();
        var sentinel = "⁣gramlint:" + Guid.NewGuid().ToString("N");
        await ClipboardService.SetTextAsync(sentinel);

        input.SimulateCopy();

        // The target app updates the clipboard asynchronously; poll until it changes.
        for (var i = 0; i < 25; i++)
        {
            await Task.Delay(30);
            var text = await ClipboardService.GetTextAsync();
            if (text is not null && text != sentinel)
            {
                await RestoreClipboardAsync();
                return text;
            }
        }

        await RestoreClipboardAsync(); // nothing was selected
        return null;
    }

    public async Task ReplaceSelectionAsync(string replacement)
    {
        _savedClipboard ??= await ClipboardService.GetTextAsync();
        await ClipboardService.SetTextAsync(replacement);
        await Task.Delay(60);
        input.SimulatePaste();
        await Task.Delay(400); // let the target app read the clipboard before we restore it
        await RestoreClipboardAsync();
    }

    private async Task RestoreClipboardAsync()
    {
        if (_savedClipboard is not null)
        {
            await ClipboardService.SetTextAsync(_savedClipboard);
        }

        _savedClipboard = null;
    }
}
