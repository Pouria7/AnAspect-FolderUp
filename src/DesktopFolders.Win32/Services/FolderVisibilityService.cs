using DesktopFolders.Core.Services.Platform;

namespace DesktopFolders.Win32.Services;

/// <summary>
/// Toggles <see cref="FileAttributes.Hidden"/> and <see cref="FileAttributes.System"/> on directories.
/// </summary>
public sealed class FolderVisibilityService : IFolderVisibilityService
{
    private const FileAttributes HiddenSystemMask = FileAttributes.Hidden | FileAttributes.System;

    public void HideFolder(string folderPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

        if (!Directory.Exists(folderPath))
        {
            throw new DirectoryNotFoundException($"Directory not found: {folderPath}");
        }

        FileAttributes current = File.GetAttributes(folderPath);
        FileAttributes updated = current | HiddenSystemMask;
        if (updated != current)
        {
            File.SetAttributes(folderPath, updated);
        }
    }

    public void UnhideFolder(string folderPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

        if (!Directory.Exists(folderPath))
        {
            return;
        }

        FileAttributes current = File.GetAttributes(folderPath);
        FileAttributes updated = current & ~HiddenSystemMask;
        if (updated != current)
        {
            File.SetAttributes(folderPath, updated);
        }
    }

    public bool IsFolderHidden(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
        {
            return false;
        }

        FileAttributes attributes = File.GetAttributes(folderPath);
        return (attributes & HiddenSystemMask) == HiddenSystemMask;
    }
}
