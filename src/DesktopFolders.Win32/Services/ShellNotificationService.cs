using DesktopFolders.Core.Services.Platform;
using DesktopFolders.Win32.Native;

namespace DesktopFolders.Win32.Services;

/// <summary>
/// Sends targeted shell change notifications so individual shortcut icons refresh smoothly.
/// </summary>
public sealed class ShellNotificationService : IShellNotificationService
{
    public void NotifyItemUpdated(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        Shell32.SHChangeNotify(
            Shell32.SHCNE_UPDATEITEM,
            Shell32.SHCNF_PATHW | Shell32.SHCNF_FLUSH,
            path,
            IntPtr.Zero);
    }
}
