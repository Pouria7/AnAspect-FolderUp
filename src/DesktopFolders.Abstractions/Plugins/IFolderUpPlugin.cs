namespace DesktopFolders.Abstractions.Plugins;

/// <summary>
/// Describes metadata for a dynamically loaded FolderUp plugin assembly.
/// </summary>
public interface IFolderUpPlugin
{
    /// <summary>Unique, stable identifier for the plugin.</summary>
    string Id { get; }

    /// <summary>Human-readable display name.</summary>
    string Name { get; }

    /// <summary>Semantic version of the plugin.</summary>
    Version Version { get; }
}
