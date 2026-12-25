namespace FolderUp.Abstractions.Plugins;

/// <summary>
/// Extension contract for plugins that contribute a top-level navigation section in the Main App sidebar.
/// </summary>
public interface INavigationPlugin : IFolderUpPlugin
{
    /// <summary>Short label displayed in the left navigation rail.</summary>
    string NavTitle { get; }

    /// <summary>SVG path geometry data for the sidebar navigation icon.</summary>
    string IconPathData { get; }

    /// <summary>Sort order relative to other navigation plugins.</summary>
    int NavOrder { get; }

    /// <summary>Whether this plugin should be enabled automatically on first launch.</summary>
    bool EnabledByDefault { get; }
}
