using FolderUp.Abstractions.Icons;
using FolderUp.Core.Icons;
using FolderUp.Core.Models;
using FolderUp.Core.Services.Platform;
using FolderUp.Core.Storage;

namespace FolderUp.Core.Services;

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

    /// <summary>
    /// Raised right before a managed shortcut file is intentionally deleted (e.g. during Restore)
    /// so shortcut watchers can suppress false-positive orphan alerts.
    /// </summary>
    public event EventHandler<string>? ShortcutIntentionallyDeleted;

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
                Description: $"Dynamic Folder: {resolvedName}",
                AppUserModelId: $"AnAspect.FolderUp.Folder.{folderId}");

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
        bool forceRefresh = false,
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

        bool updated = _iconService.RefreshIcon(folder, config.Settings, pluginRenderers, isDarkTheme, forceRefresh);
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

    public async Task<bool> RenameFolderAsync(
        string folderId,
        string newDisplayName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderId);

        string sanitized = SanitizeDisplayName(newDisplayName);
        if (string.IsNullOrWhiteSpace(sanitized))
        {
            throw new ArgumentException("Display name cannot be empty.", nameof(newDisplayName));
        }

        AppConfig config = await _configStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        ManagedFolder? folder = config.Folders.FirstOrDefault(
            f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));

        if (folder is null)
        {
            return false;
        }

        string oldShortcutPath = folder.ShortcutPath;
        string? shortcutDir = Path.GetDirectoryName(oldShortcutPath);
        string newShortcutPath = string.IsNullOrEmpty(shortcutDir)
            ? $"{sanitized}.lnk"
            : Path.Combine(shortcutDir, $"{sanitized}.lnk");

        bool shortcutPathChanged = !string.Equals(
            Path.GetFullPath(oldShortcutPath),
            Path.GetFullPath(newShortcutPath),
            StringComparison.OrdinalIgnoreCase);

        if (shortcutPathChanged && File.Exists(oldShortcutPath))
        {
            if (File.Exists(newShortcutPath))
            {
                throw new IOException($"A shortcut named '{sanitized}.lnk' already exists.");
            }

            ShortcutIntentionallyDeleted?.Invoke(this, oldShortcutPath);
            File.Move(oldShortcutPath, newShortcutPath);
            _notificationService.NotifyItemUpdated(newShortcutPath);
        }

        folder.DisplayName = sanitized;
        folder.ShortcutPath = newShortcutPath;
        await _configStore.SaveAsync(config, cancellationToken).ConfigureAwait(false);
        return true;
    }

    private static string SanitizeDisplayName(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
        {
            return string.Empty;
        }

        char[] invalid = Path.GetInvalidFileNameChars();
        string cleaned = new(rawName.Trim().Where(c => !invalid.Contains(c)).ToArray());
        return cleaned.Trim();
    }

    public async Task<bool> SaveCustomOrderAsync(
        string folderId,
        IReadOnlyList<string> orderedVisibleNames,
        IReadOnlyList<IIconLayoutRenderer>? pluginRenderers = null,
        bool isDarkTheme = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderId);
        ArgumentNullException.ThrowIfNull(orderedVisibleNames);

        AppConfig config = await _configStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        ManagedFolder? folder = config.Folders.FirstOrDefault(
            f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));

        if (folder is null)
        {
            return false;
        }

        var updatedOrder = orderedVisibleNames
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (string existing in folder.CustomItemOrder)
        {
            if (!updatedOrder.Contains(existing, StringComparer.OrdinalIgnoreCase))
            {
                updatedOrder.Add(existing);
            }
        }

        folder.CustomItemOrder = updatedOrder;
        _iconService.RefreshIcon(folder, config.Settings, pluginRenderers, isDarkTheme);
        await _configStore.SaveAsync(config, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> ReorderItemAsync(
        string folderId,
        string draggedFileName,
        string targetFileName,
        IReadOnlyList<string> currentOrderedNames,
        IReadOnlyList<IIconLayoutRenderer>? pluginRenderers = null,
        bool isDarkTheme = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderId);
        ArgumentException.ThrowIfNullOrWhiteSpace(draggedFileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetFileName);

        if (string.Equals(draggedFileName, targetFileName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        AppConfig config = await _configStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        ManagedFolder? folder = config.Folders.FirstOrDefault(
            f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));

        if (folder is null)
        {
            return false;
        }

        var updatedOrder = currentOrderedNames
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        int fromIndex = updatedOrder.FindIndex(n => string.Equals(n, draggedFileName, StringComparison.OrdinalIgnoreCase));
        int toIndex = updatedOrder.FindIndex(n => string.Equals(n, targetFileName, StringComparison.OrdinalIgnoreCase));

        if (fromIndex < 0 || toIndex < 0 || fromIndex == toIndex)
        {
            return false;
        }

        string moved = updatedOrder[fromIndex];
        updatedOrder.RemoveAt(fromIndex);
        updatedOrder.Insert(toIndex, moved);

        // Preserve any extra ordered entries that were beyond the visible slice.
        foreach (string existing in folder.CustomItemOrder)
        {
            if (!updatedOrder.Contains(existing, StringComparer.OrdinalIgnoreCase))
            {
                updatedOrder.Add(existing);
            }
        }

        folder.CustomItemOrder = updatedOrder;
        _iconService.RefreshIcon(folder, config.Settings, pluginRenderers, isDarkTheme);
        await _configStore.SaveAsync(config, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> MarkFolderOrphanedAsync(string folderId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderId);

        AppConfig config = await _configStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        ManagedFolder? folder = config.Folders.FirstOrDefault(
            f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));

        if (folder is null || folder.Status == ManagedFolderStatus.Orphaned)
        {
            return false;
        }

        folder.Status = ManagedFolderStatus.Orphaned;
        await _configStore.SaveAsync(config, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> RecreateShortcutAsync(
        string folderId,
        string appExecutablePath,
        IReadOnlyList<IIconLayoutRenderer>? pluginRenderers = null,
        bool isDarkTheme = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderId);
        ArgumentException.ThrowIfNullOrWhiteSpace(appExecutablePath);

        AppConfig config = await _configStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        ManagedFolder? folder = config.Folders.FirstOrDefault(
            f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));

        if (folder is null)
        {
            return false;
        }

        var descriptor = new ShortcutDescriptor(
            ShortcutPath: folder.ShortcutPath,
            TargetPath: appExecutablePath,
            Arguments: $"--open \"{folder.Id}\"",
            WorkingDirectory: Path.GetDirectoryName(appExecutablePath),
            Description: $"Dynamic Folder: {folder.DisplayName}",
            AppUserModelId: $"AnAspect.FolderUp.Folder.{folder.Id}");

        _shortcutService.CreateOrUpdateShortcut(descriptor);

        // Force icon re-application onto the newly created shortcut.
        folder.CurrentIconPath = null;
        folder.Status = ManagedFolderStatus.Active;
        _iconService.RefreshIcon(folder, config.Settings, pluginRenderers, isDarkTheme);

        await _configStore.SaveAsync(config, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<IReadOnlyList<ManagedFolder>> ReconcileOrphanedFoldersAsync(CancellationToken cancellationToken = default)
    {
        AppConfig config = await _configStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        var newlyOrphaned = new List<ManagedFolder>();

        foreach (ManagedFolder folder in config.Folders)
        {
            if (folder.Status == ManagedFolderStatus.Active && !File.Exists(folder.ShortcutPath))
            {
                folder.Status = ManagedFolderStatus.Orphaned;
                newlyOrphaned.Add(folder);
            }
        }

        if (newlyOrphaned.Count > 0)
        {
            await _configStore.SaveAsync(config, cancellationToken).ConfigureAwait(false);
        }

        return newlyOrphaned;
    }

    private void RestoreFolderArtifacts(ManagedFolder folder)
    {
        _visibilityService.UnhideFolder(folder.OriginalFolderPath);
        _notificationService.NotifyItemUpdated(folder.OriginalFolderPath);

        if (!string.IsNullOrWhiteSpace(folder.ShortcutPath))
        {
            ShortcutIntentionallyDeleted?.Invoke(this, folder.ShortcutPath);
        }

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
