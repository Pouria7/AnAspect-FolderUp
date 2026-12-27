using FolderUp.Abstractions.Icons;
using FolderUp.Abstractions.Plugins;

namespace FolderUp.Plugins.SplitIcons;

/// <summary>
/// Built-in optional (disabled by default) icon plugin that adds split-half layouts
/// for 2-item folders (vertical &amp; diagonal) and 3-way parallel diagonal strips for 3-item folders.
/// </summary>
public sealed class SplitIconsPlugin : IIconPlugin
{
    public const string PluginId = "anaspect.split-icons";

    public string Id => PluginId;
    public string Name => "Split Icons";
    public Version Version => new(1, 0, 0);
    public string Author => "AnAspect";
    public string Description =>
        "Adds split-half layouts for 2-item folders (vertical & diagonal) and 3-way parallel diagonal strips for 3-item folders.";
    public bool EnabledByDefault => false;

    public IReadOnlyList<IIconLayoutRenderer> GetLayoutRenderers() =>
    [
        new SplitIconLayoutRenderer(SplitIconStyle.Vertical),
        new SplitIconLayoutRenderer(SplitIconStyle.Diagonal)
    ];

    public IReadOnlyList<IIconContainerThemeProvider> GetContainerThemes() => [];
}
