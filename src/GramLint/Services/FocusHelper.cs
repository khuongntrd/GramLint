using System.Runtime.InteropServices;

namespace GramLint.Services;

/// <summary>
/// Remembers which app had focus when the hotkey was pressed, and gives focus back to it after
/// the suggestion popup closes, so the simulated paste lands in the right place.
/// </summary>
public sealed partial class FocusHelper
{
    // ---- macOS (Objective-C runtime) ----
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    private nint _saved;

    public void Capture()
    {
        Release();
        if (OperatingSystem.IsWindows())
        {
            _saved = GetForegroundWindow();
        }
        else if (OperatingSystem.IsMacOS())
        {
            // [[[NSWorkspace sharedWorkspace] frontmostApplication] retain]
            var ws = MsgSend(objc_getClass("NSWorkspace"), Sel("sharedWorkspace"));
            var app = MsgSend(ws, Sel("frontmostApplication"));
            _saved = app == nint.Zero ? nint.Zero : MsgSend(app, Sel("retain"));
        }
    }

    public void Restore()
    {
        if (_saved == nint.Zero)
        {
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            SetForegroundWindow(_saved);
        }
        else if (OperatingSystem.IsMacOS())
        {
            MsgSendULong(_saved, Sel("activateWithOptions:"), 0);
        }
    }

    // ---- Windows ----
    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr hWnd);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] private static partial IntPtr objc_getClass(string name);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] private static partial IntPtr sel_registerName(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint MsgSend(nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint MsgSendULong(nint receiver, nint selector, ulong arg);

    private static nint Sel(string name) => sel_registerName(name);

    private void Release()
    {
        if (OperatingSystem.IsMacOS() && _saved != nint.Zero)
        {
            MsgSend(_saved, Sel("release"));
        }

        _saved = nint.Zero;
    }
}
