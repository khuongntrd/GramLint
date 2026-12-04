using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GramLint.Services;

/// <summary>macOS needs Accessibility permission for the global hotkey and for simulating Cmd+C / Cmd+V.</summary>
public static partial class MacPermissions
{
    private const string AppServices = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [LibraryImport(AppServices)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool AXIsProcessTrusted();

    [LibraryImport(AppServices)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool AXIsProcessTrustedWithOptions(IntPtr options);

    [LibraryImport(CoreFoundation)]
    private static unsafe partial IntPtr CFDictionaryCreate(IntPtr allocator, IntPtr* keys, IntPtr* values, nint count,
        IntPtr keyCallBacks, IntPtr valueCallBacks);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(IntPtr cf);

    public static bool HasAccessibility => !OperatingSystem.IsMacOS() || AXIsProcessTrusted();

    /// <summary>
    /// Shows the system "would like to control this computer" dialog and adds GramLint to the
    /// Accessibility list (switched off), so the user only has to flip the switch.
    /// </summary>
    public static unsafe void RequestAccessibility()
    {
        if (!OperatingSystem.IsMacOS()) return;
        try
        {
            var ax = NativeLibrary.Load(AppServices);
            var cf = NativeLibrary.Load(CoreFoundation);
            var key = *(IntPtr*)NativeLibrary.GetExport(ax, "kAXTrustedCheckOptionPrompt");
            var value = *(IntPtr*)NativeLibrary.GetExport(cf, "kCFBooleanTrue");
            var dict = CFDictionaryCreate(IntPtr.Zero, &key, &value, 1,
                NativeLibrary.GetExport(cf, "kCFTypeDictionaryKeyCallBacks"),
                NativeLibrary.GetExport(cf, "kCFTypeDictionaryValueCallBacks"));
            AXIsProcessTrustedWithOptions(dict);
            CFRelease(dict);
        }
        catch (Exception) { OpenAccessibilitySettings(); }
    }

    public static void OpenAccessibilitySettings() =>
        Process.Start("open", "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility");
}
