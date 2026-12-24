namespace DesktopFolders.Core.Storage;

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

    public static void EnsureDirectoriesExist()
    {
        Directory.CreateDirectory(BaseDirectory);
        Directory.CreateDirectory(IconsDirectory);
        Directory.CreateDirectory(PluginsDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }
}
