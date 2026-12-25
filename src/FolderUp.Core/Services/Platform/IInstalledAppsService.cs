namespace FolderUp.Core.Services.Platform;

/// <summary>
/// Represents an installed Windows application or game discovered from Start Menu or <c>shell:AppsFolder</c>.
/// </summary>
public sealed record InstalledAppInfo(
    string DisplayName,
    string LaunchTarget,
    bool IsAppUserModelId,
    string Source);

/// <summary>
/// Enumerates installed desktop apps, Store/UWP apps, and games for quick selection.
/// </summary>
public interface IInstalledAppsService
{
    Task<IReadOnlyList<InstalledAppInfo>> GetInstalledAppsAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default);
}
