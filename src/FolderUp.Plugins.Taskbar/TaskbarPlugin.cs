using FolderUp.Abstractions.Plugins;

namespace FolderUp.Plugins.Taskbar;

/// <summary>
/// Built-in default-enabled plugin that lets users create virtual Taskbar app groups
/// (without desktop folders) and pin them directly to the Windows Taskbar.
/// </summary>
public sealed class TaskbarPlugin : INavigationPlugin
{
    public const string PluginId = "anaspect.taskbar-groups";

    public string Id => PluginId;

    public string Name => "Taskbar Groups";

    public Version Version => new(1, 0, 0);

    public string Author => "AnAspect";

    public string NavTitle => "Taskbar";

    // Fluent-style taskbar dock with grouped app tiles icon (24x24 viewport)
    public string IconPathData => "M3,5 C3,3.895 3.895,3 5,3 L19,3 C20.105,3 21,3.895 21,5 L21,15 C21,16.105 20.105,17 19,17 L5,17 C3.895,17 3,16.105 3,15 Z M5,19 L19,19 C19.552,19 20,19.448 20,20 C20,20.552 19.552,21 19,21 L5,21 C4.448,21 4,20.552 4,20 C4,19.448 4.448,19 5,19 Z";

    public int NavOrder => 10;

    public bool EnabledByDefault => true;
}
