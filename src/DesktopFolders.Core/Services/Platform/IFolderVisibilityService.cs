namespace DesktopFolders.Core.Services.Platform;

/// <summary>
/// Safely hides and restores directories using <see cref="FileAttributes.Hidden"/> and <see cref="FileAttributes.System"/>.
/// </summary>
public interface IFolderVisibilityService
{
    void HideFolder(string folderPath);

    void UnhideFolder(string folderPath);

    bool IsFolderHidden(string folderPath);
}
