namespace FolderUp.Core.Services.Platform;

/// <summary>
/// Creates and updates Windows shell shortcut (<c>.lnk</c>) files.
/// </summary>
public interface IShellShortcutService
{
    void CreateOrUpdateShortcut(ShortcutDescriptor descriptor);

    void UpdateShortcutIcon(string shortcutPath, string iconPath, int iconIndex = 0);

    string? GetShortcutIconPath(string shortcutPath) => null;
}
