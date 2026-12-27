using FolderUp.Abstractions.Icons;

namespace FolderUp.Abstractions.Plugins;

/// <summary>
/// Extension contract for plugins that contribute composite icon layout renderers
/// and/or icon container themes (colors and outer shapes).
/// </summary>
public interface IIconPlugin : IFolderUpPlugin
{
    /// <summary>Human-readable summary displayed in the Plugins settings panel.</summary>
    string Description { get; }

    /// <summary>Whether this plugin should be enabled automatically on first launch.</summary>
    bool EnabledByDefault { get; }

    /// <summary>Returns composite icon layout renderers provided by this plugin.</summary>
    IReadOnlyList<IIconLayoutRenderer> GetLayoutRenderers();

    /// <summary>Returns composite icon container theme providers provided by this plugin.</summary>
    IReadOnlyList<IIconContainerThemeProvider> GetContainerThemes();
}
