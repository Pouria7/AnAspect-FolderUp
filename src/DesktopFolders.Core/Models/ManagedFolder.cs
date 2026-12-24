namespace DesktopFolders.Core.Models;

/// <summary>
/// Lifecycle status of a managed dynamic desktop folder.
/// </summary>
public enum ManagedFolderStatus
{
    Active,
    Orphaned
}

/// <summary>
/// Represents a folder hidden on disk and exposed via a dynamic desktop shortcut.
/// </summary>
public sealed class ManagedFolder
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string OriginalFolderPath { get; set; } = string.Empty;
    public string ShortcutPath { get; set; } = string.Empty;
    public string? CurrentIconPath { get; set; }
    public ManagedFolderStatus Status { get; set; } = ManagedFolderStatus.Active;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastIconUpdatedUtc { get; set; }
    public List<string> CustomItemOrder { get; set; } = [];
}
