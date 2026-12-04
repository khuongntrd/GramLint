using System.Runtime.InteropServices;

namespace GramLint.Services;

/// <summary>
/// Reads the mouse position on demand (only when the hotkey fires), so the global hook doesn't have to
/// listen to every mouse movement. Same coordinate space as the hook used: pixels on Windows,
/// points (top-left origin) on macOS.
/// </summary>
public static partial class Cursor
{
    public static (int X, int Y)? Position()
    {
        try
        {
            if (OperatingSystem.IsWindows())
                return GetCursorPos(out var p) ? (p.X, p.Y) : null;
            if (OperatingSystem.IsMacOS())
            {
                var ev = CGEventCreate(IntPtr.Zero);
                if (ev == IntPtr.Zero) return null;
                try { var p = CGEventGetLocation(ev); return ((int)p.X, (int)p.Y); }
                finally { CFRelease(ev); }
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
        return null;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct CGPoint { public double X, Y; }

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out Point point);

    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    [LibraryImport(CoreGraphics)] private static partial IntPtr CGEventCreate(IntPtr source);
    [LibraryImport(CoreGraphics)] private static partial CGPoint CGEventGetLocation(IntPtr ev);
    [LibraryImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static partial void CFRelease(IntPtr cf);
}
