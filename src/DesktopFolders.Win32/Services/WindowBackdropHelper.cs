using DesktopFolders.Win32.Native;

namespace DesktopFolders.Win32.Services;

/// <summary>
/// Applies native Windows 11 DWM visual attributes (such as rounded window corners) to top-level windows.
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
            // Older Windows builds ignore or reject DWMWA_WINDOW_CORNER_PREFERENCE safely.
        }
    }
}
