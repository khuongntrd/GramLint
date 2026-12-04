using System.Runtime.InteropServices;

namespace GramLint.Services;

/// <summary>
/// Reads the mouse position on demand (only when the hotkey fires), so the global hook doesn't have to
/// listen to every mouse movement. Same coordinate space as the hook used: pixels on Windows,
/// points (top-left origin) on macOS.
/// </summary>
public static partial class Cursor
{
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    public static (int X, int Y)? Position()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return GetCursorPos(out var p) ? (p.X, p.Y) : null;
            }

            if (OperatingSystem.IsMacOS())
            {
                var ev = CGEventCreate(nint.Zero);
                if (ev == nint.Zero)
                {
                    return null;
                }

                try
                {
                    var p = CGEventGetLocation(ev);
                    return ((int)p.X, (int)p.Y);
                }
                finally
                {
                    CFRelease(ev);
                }
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
        return null;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out Point point);

    [LibraryImport(CoreGraphics)]
    private static partial nint CGEventCreate(nint source);

    [LibraryImport(CoreGraphics)]
    private static partial CGPoint CGEventGetLocation(nint ev);

    [LibraryImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static partial void CFRelease(nint cf);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CGPoint
    {
        public double X;
        public double Y;
    }
}
