using System.Runtime.InteropServices;

namespace GramLint.Services;

/// <summary>
/// Remembers which app had focus when the hotkey was pressed, and gives focus back to it after
/// the suggestion popup closes, so the simulated paste lands in the right place.
/// </summary>
public sealed partial class FocusHelper
{
    private IntPtr _saved;

    public void Capture()
    {
        Release();
        if (OperatingSystem.IsWindows())
            _saved = GetForegroundWindow();
        else if (OperatingSystem.IsMacOS())
        {
            // [[[NSWorkspace sharedWorkspace] frontmostApplication] retain]
            var ws = MsgSend(objc_getClass("NSWorkspace"), Sel("sharedWorkspace"));
            var app = MsgSend(ws, Sel("frontmostApplication"));
            _saved = app == IntPtr.Zero ? IntPtr.Zero : MsgSend(app, Sel("retain"));
        }
    }

    public void Restore()
    {
        if (_saved == IntPtr.Zero) return;
        if (OperatingSystem.IsWindows())
            SetForegroundWindow(_saved);
        else if (OperatingSystem.IsMacOS())
            MsgSendULong(_saved, Sel("activateWithOptions:"), 0);
    }

    private void Release()
    {
        if (OperatingSystem.IsMacOS() && _saved != IntPtr.Zero)
            MsgSend(_saved, Sel("release"));
        _saved = IntPtr.Zero;
    }

    // ---- Windows ----
    [LibraryImport("user32.dll")] private static partial IntPtr GetForegroundWindow();
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr hWnd);

    // ---- macOS (Objective-C runtime) ----
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] private static partial IntPtr objc_getClass(string name);
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] private static partial IntPtr sel_registerName(string name);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] private static partial IntPtr MsgSend(IntPtr receiver, IntPtr selector);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] private static partial IntPtr MsgSendULong(IntPtr receiver, IntPtr selector, ulong arg);
    private static IntPtr Sel(string name) => sel_registerName(name);
}
