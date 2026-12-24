namespace DesktopFolders.Core.Models;

/// <summary>
/// Root persisted configuration object stored in <c>config.json</c>.
/// </summary>
public sealed class AppConfig
{
    public int SchemaVersion { get; set; } = 1;
    public AppSettings Settings { get; set; } = new();
    public List<ManagedFolder> Folders { get; set; } = [];
}
