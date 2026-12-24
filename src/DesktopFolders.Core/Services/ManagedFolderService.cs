using DesktopFolders.Abstractions.Icons;
using DesktopFolders.Core.Icons;
using DesktopFolders.Core.Models;
using DesktopFolders.Core.Services.Platform;
using DesktopFolders.Core.Storage;

namespace DesktopFolders.Core.Services;

/// <summary>
/// Orchestrates converting regular folders into dynamic shortcut folders, refreshing icons,
/// and safely restoring/unhiding managed folders.
/// </summary>
public sealed class ManagedFolderService
{
    private readonly ConfigStore _configStore;
    private readonly IFolderVisibilityService _visibilityService;
    private readonly IShellShortcutService _shortcutService;
    private readonly DynamicIconService _iconService;
    private readonly IShellNotificationService _notificationService;

    public ManagedFolderService(
        ConfigStore configStore,
        IFolderVisibilityService visibilityService,
        IShellShortcutService shortcutService,
        DynamicIconService iconService,
        IShellNotificationService notificationService)
    {
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
        _visibilityService = visibilityService ?? throw new ArgumentNullException(nameof(visibilityService));
        _shortcutService = shortcutService ?? throw new ArgumentNullException(nameof(shortcutService));
        _iconService = iconService ?? throw new ArgumentNullException(nameof(iconService));
        _notificationService = notificationService ?? throw new ArgumentNullException(nameof(notificationService));
    }

    public async Task<ManagedFolder> ConvertFolderAsync(
        string originalFolderPath,
        string shortcutDirectory,
        string appExecutablePath,
        string? displayName = null,
        IReadOnlyList<IIconLayoutRenderer>? pluginRenderers = null,
        bool isDarkTheme = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(originalFolderPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(shortcutDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(appExecutablePath);

        string fullFolderPath = Path.GetFullPath(originalFolderPath);
        if (!Directory.Exists(fullFolderPath))
        {
            throw new DirectoryNotFoundException($"Directory not found: {fullFolderPath}");
        }

        string resolvedName = string.IsNullOrWhiteSpace(displayName)
            ? new DirectoryInfo(fullFolderPath).Name
            : displayName.Trim();

        string folderId = Guid.NewGuid().ToString("N")[..12];
        string shortcutPath = Path.Combine(shortcutDirectory, $"{resolvedName}.lnk");

        _visibilityService.HideFolder(fullFolderPath);

        try
        {
            var descriptor = new ShortcutDescriptor(
                ShortcutPath: shortcutPath,
                TargetPath: appExecutablePath,
                Arguments: $"--open \"{folderId}\"",
                WorkingDirectory: Path.GetDirectoryName(appExecutablePath),
                Description: $"Dynamic Folder: {resolvedName}");

            _shortcutService.CreateOrUpdateShortcut(descriptor);

            AppConfig config = await _configStore.LoadAsync(cancellationToken).ConfigureAwait(false);
            var folder = new ManagedFolder
            {
                Id = folderId,
                DisplayName = resolvedName,
                OriginalFolderPath = fullFolderPath,
                ShortcutPath = shortcutPath,
                Status = ManagedFolderStatus.Active,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };

            _iconService.RefreshIcon(folder, config.Settings, pluginRenderers, isDarkTheme);

            config.Folders.Add(folder);
            await _configStore.SaveAsync(config, cancellationToken).ConfigureAwait(false);

            return folder;
        }
        catch
        {
            // Keep user data visible if shortcut creation or persistence fails.
            _visibilityService.UnhideFolder(fullFolderPath);
            throw;
        }
    }

    public async Task<bool> RefreshFolderIconAsync(
        string folderId,
        IReadOnlyList<IIconLayoutRenderer>? pluginRenderers = null,
        bool isDarkTheme = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderId);

        AppConfig config = await _configStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        ManagedFolder? folder = config.Folders.FirstOrDefault(
            f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));

        if (folder is null)
        {
            return false;
        }

        bool updated = _iconService.RefreshIcon(folder, config.Settings, pluginRenderers, isDarkTheme);
        if (updated)
        {
            await _configStore.SaveAsync(config, cancellationToken).ConfigureAwait(false);
        }

        return updated;
    }

    public async Task<bool> RestoreFolderAsync(string folderId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderId);

        AppConfig config = await _configStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        ManagedFolder? folder = config.Folders.FirstOrDefault(
            f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));

        if (folder is null)
        {
            return false;
        }

        RestoreFolderArtifacts(folder);
        config.Folders.Remove(folder);
        await _configStore.SaveAsync(config, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<int> RestoreAllFoldersAsync(CancellationToken cancellationToken = default)
    {
        AppConfig config = await _configStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (config.Folders.Count == 0)
        {
            return 0;
        }

        int restoredCount = 0;
        var remaining = new List<ManagedFolder>();

        foreach (ManagedFolder folder in config.Folders)
        {
            try
            {
                RestoreFolderArtifacts(folder);
                restoredCount++;
            }
            catch
            {
                remaining.Add(folder);
            }
        }

        config.Folders = remaining;
        await _configStore.SaveAsync(config, cancellationToken).ConfigureAwait(false);
        return restoredCount;
    }

    private void RestoreFolderArtifacts(ManagedFolder folder)
    {
        _visibilityService.UnhideFolder(folder.OriginalFolderPath);
        _notificationService.NotifyItemUpdated(folder.OriginalFolderPath);

        TryDeleteFile(folder.ShortcutPath);
        if (!string.IsNullOrWhiteSpace(folder.CurrentIconPath))
        {
            TryDeleteFile(folder.CurrentIconPath);
        }
    }

    private static void TryDeleteFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best-effort cleanup during restore.
        }
    }
}
