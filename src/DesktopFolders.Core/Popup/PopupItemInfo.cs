namespace DesktopFolders.Core.Popup;

/// <summary>
/// Lightweight description of a single visible entry inside a managed folder popup.
/// </summary>
public sealed record PopupItemInfo(
    string FullPath,
    string DisplayName,
    bool IsDirectory);
