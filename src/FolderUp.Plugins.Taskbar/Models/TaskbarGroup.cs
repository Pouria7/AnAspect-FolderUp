namespace FolderUp.Plugins.Taskbar.Models;

/// <summary>
/// Represents a virtual Taskbar group managed by <see cref="TaskbarPlugin"/>.
/// Stored in <c>%LocalAppData%\AnAspectFolderUp\taskbar\&lt;Id&gt;\</c> without cluttering the Desktop.
/// </summary>
public sealed class TaskbarGroup
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>Local backing folder containing <c>.lnk</c> shortcuts to the apps/files in this group.</summary>
    public string FolderPath { get; set; } = string.Empty;

    /// <summary>Generated <c>.lnk</c> launcher shortcut configured with a unique AppUserModelID.</summary>
    public string ShortcutPath { get; set; } = string.Empty;

    /// <summary>Path to the active content-hashed multi-resolution <c>.ico</c> file.</summary>
    public string? CurrentIconPath { get; set; }

    /// <summary>
    /// Path to the persistent pinned <c>.ico</c> snapshot stored inside <c>pinned-icons\&lt;guid&gt;\</c>
    /// so Windows Taskbar never loses the icon across restarts or re-pin refreshes.
    /// </summary>
    public string? PinnedIconPath { get; set; }

    /// <summary>
    /// Incremented on each re-pin so Windows assigns a fresh Taskbar identity and icon cache entry.
    /// </summary>
    public int PinRevision { get; set; }

    /// <summary>Optional user-defined item ordering (filenames inside <see cref="FolderPath"/>).</summary>
    public List<string> CustomItemOrder { get; set; } = [];

    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset? LastIconUpdatedUtc { get; set; }

    public string AppUserModelId => PinRevision <= 0
        ? $"AnAspect.FolderUp.Taskbar.{Id}"
        : $"AnAspect.FolderUp.Taskbar.{Id}.r{PinRevision}";
}

public sealed class TaskbarGroupConfig
{
    public int SchemaVersion { get; set; } = 1;

    public List<TaskbarGroup> Groups { get; set; } = [];
}
