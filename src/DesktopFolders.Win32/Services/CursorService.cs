using DesktopFolders.Win32.Native;

namespace DesktopFolders.Win32.Services;

/// <summary>
/// Provides screen-space cursor coordinates via Win32 interop.
/// </summary>
public static class CursorService
{
    public static (int X, int Y) GetCursorPosition()
    {
        return User32.GetCursorPos(out User32.POINT point)
            ? (point.X, point.Y)
            : (0, 0);
    }
}
