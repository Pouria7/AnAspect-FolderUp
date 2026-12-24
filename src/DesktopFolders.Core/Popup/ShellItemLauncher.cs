using System.Diagnostics;

namespace DesktopFolders.Core.Popup;

/// <summary>
/// Launches files, applications, and Explorer windows safely using shell execution.
/// </summary>
public static class ShellItemLauncher
{
    public static void OpenItem(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        Process.Start(new ProcessStartInfo(path)
        {
            UseShellExecute = true
        });
    }

    public static void OpenFolderInExplorer(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            return;
        }

        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folderPath}\"")
        {
            UseShellExecute = true
        });
    }
}
