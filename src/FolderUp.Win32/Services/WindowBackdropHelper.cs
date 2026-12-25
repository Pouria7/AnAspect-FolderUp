using System.Runtime.InteropServices;
using FolderUp.Win32.Native;

namespace FolderUp.Win32.Services;

/// <summary>
/// Controls native Windows 11 DWM visual attributes (rounded corners and synchronous Acrylic backdrop toggling)
/// so scale animations never leave a lingering full-size DWM frosted rectangle behind the popup card.
/// </summary>
public static class WindowBackdropHelper
{
    public static void ApplyRoundedCorners(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        try
        {
            int preference = DwmApi.DWMWCP_ROUND;
            _ = DwmApi.DwmSetWindowAttribute(
                hwnd,
                DwmApi.DWMWA_WINDOW_CORNER_PREFERENCE,
                ref preference,
                sizeof(int));
        }
        catch
        {
            // Older Windows builds ignore DWMWA_WINDOW_CORNER_PREFERENCE safely.
        }
    }

    /// <summary>
    /// Synchronously disables Windows DWM Acrylic / SystemBackdrop and DWM frame rounding on the HWND
    /// so transparent scale animations have zero lingering frosted box artifacts.
    /// </summary>
    public static void DisableAcrylicBackdrop(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        try
        {
            // 1. Clear Windows 11 DWMWA_SYSTEMBACKDROP_TYPE
            int backdropNone = DwmApi.DWMSBT_NONE;
            _ = DwmApi.DwmSetWindowAttribute(
                hwnd,
                DwmApi.DWMWA_SYSTEMBACKDROP_TYPE,
                ref backdropNone,
                sizeof(int));

            // 2. Clear DWM rounded frame / drop shadow while animating in pure Transparent mode
            int noRound = DwmApi.DWMWCP_DONOTROUND;
            _ = DwmApi.DwmSetWindowAttribute(
                hwnd,
                DwmApi.DWMWA_WINDOW_CORNER_PREFERENCE,
                ref noRound,
                sizeof(int));

            // 3. Clear SetWindowCompositionAttribute Acrylic policy set by Avalonia
            var accent = new User32.ACCENT_POLICY
            {
                AccentState = User32.ACCENT_DISABLED
            };
            int accentSize = Marshal.SizeOf<User32.ACCENT_POLICY>();
            IntPtr accentPtr = Marshal.AllocHGlobal(accentSize);
            try
            {
                Marshal.StructureToPtr(accent, accentPtr, false);
                var data = new User32.WINDOWCOMPOSITIONATTRIBDATA
                {
                    Attribute = User32.WCA_ACCENT_POLICY,
                    Data = accentPtr,
                    SizeOfData = accentSize
                };
                _ = User32.SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(accentPtr);
            }
        }
        catch
        {
            // Safe fallback on unsupported Windows builds.
        }
    }
}
