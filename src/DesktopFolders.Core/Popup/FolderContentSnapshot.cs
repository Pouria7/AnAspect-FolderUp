namespace DesktopFolders.Core.Popup;

/// <summary>
/// Snapshot of a folder's visible contents bounded by the user's configured maximum item count.
/// </summary>
public sealed record FolderContentSnapshot(
    string FolderId,
    string DisplayName,
    string FolderPath,
    int TotalItemCount,
    IReadOnlyList<PopupItemInfo> VisibleItems,
    bool HasOverflow);
