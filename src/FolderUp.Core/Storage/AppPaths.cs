namespace FolderUp.Core.Storage;

/// <summary>
/// Centralizes local application data paths used by AnAspect FolderUp.
/// </summary>
public static class AppPaths
{
    public const string AppFolderName = "AnAspectFolderUp";

    public static string BaseDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        AppFolderName);

    public static string ConfigFilePath => Path.Combine(BaseDirectory, "config.json");
    public static string IconsDirectory => Path.Combine(BaseDirectory, "icons");
    public static string PluginsDirectory => Path.Combine(BaseDirectory, "plugins");
    public static string LogsDirectory => Path.Combine(BaseDirectory, "logs");
    public static string TaskbarGroupsDirectory => Path.Combine(BaseDirectory, "taskbar");
    public static string TaskbarShortcutsDirectory => Path.Combine(BaseDirectory, "taskbar-shortcuts");
    public static string TaskbarPinnedIconsDirectory => Path.Combine(BaseDirectory, "pinned-icons");
    public static string TaskbarGroupsConfigPath => Path.Combine(BaseDirectory, "taskbar-groups.json");

    public static void EnsureDirectoriesExist()
    {
        Directory.CreateDirectory(BaseDirectory);
        Directory.CreateDirectory(IconsDirectory);
        Directory.CreateDirectory(PluginsDirectory);
        Directory.CreateDirectory(LogsDirectory);
        Directory.CreateDirectory(TaskbarGroupsDirectory);
        Directory.CreateDirectory(TaskbarShortcutsDirectory);
        Directory.CreateDirectory(TaskbarPinnedIconsDirectory);
    }
}
