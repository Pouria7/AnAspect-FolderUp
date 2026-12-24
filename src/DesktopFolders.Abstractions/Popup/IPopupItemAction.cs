namespace DesktopFolders.Abstractions.Popup;

/// <summary>
/// Contextual information for an item displayed inside a dynamic folder popup.
/// </summary>
public sealed record PopupItemContext(
    string FolderId,
    string ItemPath,
    string DisplayName,
    bool IsDirectory);

/// <summary>
/// Extension contract for custom context-menu actions on popup items.
/// </summary>
public interface IPopupItemAction
{
    /// <summary>Unique action identifier.</summary>
    string Id { get; }

    /// <summary>Context menu label.</summary>
    string DisplayName { get; }

    /// <summary>Determines whether this action is available for the given item.</summary>
    bool CanExecute(PopupItemContext context);

    /// <summary>Executes the action asynchronously.</summary>
    Task ExecuteAsync(PopupItemContext context, CancellationToken cancellationToken = default);
}
