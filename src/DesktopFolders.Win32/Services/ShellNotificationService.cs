using System.Diagnostics;
using DesktopFolders.Core.Services.Platform;
using DesktopFolders.Win32.Native;

namespace DesktopFolders.Win32.Services;

/// <summary>
/// Sends targeted shell change notifications and performs non-disruptive soft icon cache refreshes.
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

    public void SoftRefreshDesktopIconCache()
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "ie4uinit.exe",
                Arguments = "-show",
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using Process? proc = Process.Start(startInfo);
            proc?.WaitForExit(3000);
        }
        catch
        {
            // Best-effort: continue to SHChangeNotify even if ie4uinit is unavailable.
        }

        Shell32.SHChangeNotify(
            Shell32.SHCNE_ASSOCCHANGED,
            Shell32.SHCNF_IDLIST,
            IntPtr.Zero,
            IntPtr.Zero);
    }
}
