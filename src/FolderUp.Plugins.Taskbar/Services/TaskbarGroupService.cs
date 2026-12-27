using FolderUp.Abstractions.Icons;
using FolderUp.Core.Icons;
using FolderUp.Core.Models;
using FolderUp.Core.Services.Platform;
using FolderUp.Core.Storage;
using FolderUp.Plugins.Taskbar.Models;
using FolderUp.Plugins.Taskbar.Storage;

namespace FolderUp.Plugins.Taskbar.Services;

/// <summary>
/// Manages virtual Taskbar groups: creating group folders, adding installed apps or custom files/folders
/// as non-destructive <c>.lnk</c> items, generating adaptive icons, and persisting custom ordering.
/// </summary>
public sealed class TaskbarGroupService
{
    public const string IdPrefix = "tb-";

    private readonly TaskbarGroupStore _store;
    private readonly IShellShortcutService _shortcutService;
    private readonly DynamicIconService _iconService;
    private readonly string _groupsRootDirectory;
    private readonly string _shortcutsDirectory;
    private readonly string _pinnedIconsDirectory;

    public TaskbarGroupService(
        TaskbarGroupStore store,
        IShellShortcutService shortcutService,
        DynamicIconService iconService,
        string? groupsRootDirectory = null,
        string? shortcutsDirectory = null,
        string? pinnedIconsDirectory = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _shortcutService = shortcutService ?? throw new ArgumentNullException(nameof(shortcutService));
        _iconService = iconService ?? throw new ArgumentNullException(nameof(iconService));
        _groupsRootDirectory = string.IsNullOrWhiteSpace(groupsRootDirectory)
            ? AppPaths.TaskbarGroupsDirectory
            : groupsRootDirectory;
        _shortcutsDirectory = string.IsNullOrWhiteSpace(shortcutsDirectory)
            ? AppPaths.TaskbarShortcutsDirectory
            : shortcutsDirectory;
        _pinnedIconsDirectory = string.IsNullOrWhiteSpace(pinnedIconsDirectory)
            ? AppPaths.TaskbarPinnedIconsDirectory
            : pinnedIconsDirectory;
    }

    public static bool IsTaskbarGroupId(string? id)
    {
        return !string.IsNullOrWhiteSpace(id) &&
               id.StartsWith(IdPrefix, StringComparison.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyList<TaskbarGroup>> GetGroupsAsync(CancellationToken cancellationToken = default)
    {
        TaskbarGroupConfig config = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        return config.Groups;
    }

    public async Task<TaskbarGroup?> GetGroupAsync(string groupId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(groupId))
        {
            return null;
        }

        TaskbarGroupConfig config = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        return config.Groups.FirstOrDefault(g => string.Equals(g.Id, groupId, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<TaskbarGroup> CreateGroupAsync(
        string name,
        string appExecutablePath,
        AppSettings settings,
        bool isDarkTheme = true,
        IReadOnlyList<IIconLayoutRenderer>? pluginRenderers = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(appExecutablePath);
        ArgumentNullException.ThrowIfNull(settings);

        string trimmedName = name.Trim();
        string safeFileName = SanitizeFileName(trimmedName);
        string groupId = $"{IdPrefix}{Guid.NewGuid():N}"[..15];

        string folderPath = Path.Combine(_groupsRootDirectory, groupId);
        Directory.CreateDirectory(folderPath);
        Directory.CreateDirectory(_shortcutsDirectory);

        string shortcutPath = BuildUniqueFilePath(_shortcutsDirectory, safeFileName, ".lnk");

        var group = new TaskbarGroup
        {
            Id = groupId,
            Name = trimmedName,
            FolderPath = folderPath,
            ShortcutPath = shortcutPath,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        _shortcutService.CreateOrUpdateShortcut(new ShortcutDescriptor(
            ShortcutPath: group.ShortcutPath,
            TargetPath: appExecutablePath,
            Arguments: $"--open \"{group.Id}\"",
            WorkingDirectory: Path.GetDirectoryName(appExecutablePath),
            Description: $"AnAspect FolderUp Taskbar Group: {group.Name}",
            IconPath: null,
            IconIndex: 0,
            AppUserModelId: group.AppUserModelId));

        RefreshGroupIconInternal(group, settings, isDarkTheme, pluginRenderers, forceRefresh: true);

        TaskbarGroupConfig config = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        config.Groups.Add(group);
        await _store.SaveAsync(config, cancellationToken).ConfigureAwait(false);

        return group;
    }

    public async Task<string> AddInstalledAppAsync(
        string groupId,
        InstalledAppInfo app,
        AppSettings settings,
        bool isDarkTheme = true,
        IReadOnlyList<IIconLayoutRenderer>? pluginRenderers = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(settings);

        TaskbarGroupConfig config = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        TaskbarGroup group = config.Groups.FirstOrDefault(g =>
            string.Equals(g.Id, groupId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Taskbar group '{groupId}' was not found.");

        Directory.CreateDirectory(group.FolderPath);

        string safeName = SanitizeFileName(app.DisplayName);
        string destLinkPath = BuildUniqueFilePath(group.FolderPath, safeName, ".lnk");

        if (!app.IsAppUserModelId &&
            File.Exists(app.LaunchTarget) &&
            app.LaunchTarget.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(app.LaunchTarget, destLinkPath, overwrite: false);
        }
        else if (app.IsAppUserModelId)
        {
            string explorerPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "explorer.exe");

            string parsingName = $"shell:AppsFolder\\{app.LaunchTarget}";
            _shortcutService.CreateOrUpdateShortcut(new ShortcutDescriptor(
                ShortcutPath: destLinkPath,
                TargetPath: explorerPath,
                Arguments: parsingName,
                WorkingDirectory: null,
                Description: app.DisplayName,
                ShellParsingName: parsingName));
        }
        else
        {
            _shortcutService.CreateOrUpdateShortcut(new ShortcutDescriptor(
                ShortcutPath: destLinkPath,
                TargetPath: app.LaunchTarget,
                Arguments: string.Empty,
                WorkingDirectory: Path.GetDirectoryName(app.LaunchTarget),
                Description: app.DisplayName));
        }

        RefreshGroupIconInternal(group, settings, isDarkTheme, pluginRenderers, forceRefresh: true);
        await _store.SaveAsync(config, cancellationToken).ConfigureAwait(false);

        return destLinkPath;
    }

    public async Task<string> AddCustomPathAsync(
        string groupId,
        string sourcePath,
        AppSettings settings,
        bool isDarkTheme = true,
        IReadOnlyList<IIconLayoutRenderer>? pluginRenderers = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentNullException.ThrowIfNull(settings);

        if (!File.Exists(sourcePath) && !Directory.Exists(sourcePath))
        {
            throw new FileNotFoundException("Selected file or folder does not exist.", sourcePath);
        }

        TaskbarGroupConfig config = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        TaskbarGroup group = config.Groups.FirstOrDefault(g =>
            string.Equals(g.Id, groupId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Taskbar group '{groupId}' was not found.");

        Directory.CreateDirectory(group.FolderPath);

        string displayName = Directory.Exists(sourcePath)
            ? new DirectoryInfo(sourcePath).Name
            : Path.GetFileNameWithoutExtension(sourcePath);

        if (string.IsNullOrWhiteSpace(displayName))
        {
            displayName = Path.GetFileName(sourcePath);
        }

        string safeName = SanitizeFileName(displayName);
        string destLinkPath = BuildUniqueFilePath(group.FolderPath, safeName, ".lnk");

        if (File.Exists(sourcePath) && sourcePath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(sourcePath, destLinkPath, overwrite: false);
        }
        else
        {
            string? workingDir = Directory.Exists(sourcePath)
                ? sourcePath
                : Path.GetDirectoryName(sourcePath);

            _shortcutService.CreateOrUpdateShortcut(new ShortcutDescriptor(
                ShortcutPath: destLinkPath,
                TargetPath: sourcePath,
                Arguments: string.Empty,
                WorkingDirectory: workingDir,
                Description: displayName));
        }

        RefreshGroupIconInternal(group, settings, isDarkTheme, pluginRenderers, forceRefresh: true);
        await _store.SaveAsync(config, cancellationToken).ConfigureAwait(false);

        return destLinkPath;
    }

    public async Task<bool> RemoveItemAsync(
        string groupId,
        string itemPath,
        AppSettings settings,
        bool isDarkTheme = true,
        IReadOnlyList<IIconLayoutRenderer>? pluginRenderers = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);
        ArgumentException.ThrowIfNullOrWhiteSpace(itemPath);
        ArgumentNullException.ThrowIfNull(settings);

        TaskbarGroupConfig config = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        TaskbarGroup? group = config.Groups.FirstOrDefault(g =>
            string.Equals(g.Id, groupId, StringComparison.OrdinalIgnoreCase));

        if (group is null)
        {
            return false;
        }

        if (File.Exists(itemPath))
        {
            File.Delete(itemPath);
        }
        else if (Directory.Exists(itemPath))
        {
            Directory.Delete(itemPath, recursive: true);
        }

        string fileName = Path.GetFileName(itemPath);
        group.CustomItemOrder.RemoveAll(n => string.Equals(n, fileName, StringComparison.OrdinalIgnoreCase));

        RefreshGroupIconInternal(group, settings, isDarkTheme, pluginRenderers, forceRefresh: true);
        await _store.SaveAsync(config, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> SaveCustomOrderAsync(
        string groupId,
        IReadOnlyList<string> orderedFileNames,
        AppSettings settings,
        bool isDarkTheme = true,
        IReadOnlyList<IIconLayoutRenderer>? pluginRenderers = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);
        ArgumentNullException.ThrowIfNull(orderedFileNames);
        ArgumentNullException.ThrowIfNull(settings);

        TaskbarGroupConfig config = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        TaskbarGroup? group = config.Groups.FirstOrDefault(g =>
            string.Equals(g.Id, groupId, StringComparison.OrdinalIgnoreCase));

        if (group is null)
        {
            return false;
        }

        group.CustomItemOrder = orderedFileNames
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        RefreshGroupIconInternal(group, settings, isDarkTheme, pluginRenderers, forceRefresh: true);
        await _store.SaveAsync(config, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> RefreshGroupIconAsync(
        string groupId,
        AppSettings settings,
        bool isDarkTheme = true,
        IReadOnlyList<IIconLayoutRenderer>? pluginRenderers = null,
        bool forceRefresh = true,
        bool forceUniqueIconFileName = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);
        ArgumentNullException.ThrowIfNull(settings);

        TaskbarGroupConfig config = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        TaskbarGroup? group = config.Groups.FirstOrDefault(g =>
            string.Equals(g.Id, groupId, StringComparison.OrdinalIgnoreCase));

        if (group is null)
        {
            return false;
        }

        bool changed = RefreshGroupIconInternal(
            group,
            settings,
            isDarkTheme,
            pluginRenderers,
            forceRefresh,
            forceUniqueIconFileName);
        if (changed)
        {
            await _store.SaveAsync(config, cancellationToken).ConfigureAwait(false);
        }

        return changed;
    }

    public async Task<TaskbarGroup> PrepareForPinAsync(
        string groupId,
        AppSettings settings,
        bool isDarkTheme = true,
        IReadOnlyList<IIconLayoutRenderer>? pluginRenderers = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);
        ArgumentNullException.ThrowIfNull(settings);

        TaskbarGroupConfig config = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        TaskbarGroup group = config.Groups.FirstOrDefault(g =>
            string.Equals(g.Id, groupId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Taskbar group '{groupId}' was not found.");

        RefreshGroupIconInternal(group, settings, isDarkTheme, pluginRenderers, forceRefresh: true);

        group.PinRevision++;

        if (!string.IsNullOrWhiteSpace(group.CurrentIconPath) && File.Exists(group.CurrentIconPath))
        {
            string guidDir = Path.Combine(_pinnedIconsDirectory, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(guidDir);
            string pinnedIconPath = Path.Combine(guidDir, $"{group.Id}.ico");
            File.Copy(group.CurrentIconPath, pinnedIconPath, overwrite: true);
            group.PinnedIconPath = pinnedIconPath;
        }

        await _store.SaveAsync(config, cancellationToken).ConfigureAwait(false);
        return group;
    }

    public async Task<int> CleanupUnusedPinnedIconsAsync(
        string? windowsUserPinnedTaskBarDir = null,
        TimeSpan? minAge = null,
        CancellationToken cancellationToken = default)
    {
        string userPinnedDir = string.IsNullOrWhiteSpace(windowsUserPinnedTaskBarDir)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft",
                "Internet Explorer",
                "Quick Launch",
                "User Pinned",
                "TaskBar")
            : windowsUserPinnedTaskBarDir;

        if (!Directory.Exists(_pinnedIconsDirectory) || !Directory.Exists(userPinnedDir))
        {
            return 0;
        }

        TimeSpan effectiveMinAge = minAge ?? TimeSpan.FromMinutes(5);
        var referencedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (string lnkPath in Directory.EnumerateFiles(userPinnedDir, "*.lnk", SearchOption.TopDirectoryOnly))
            {
                string? iconPath = _shortcutService.GetShortcutIconPath(lnkPath);
                TryAddNormalizedPath(referencedPaths, iconPath);
            }
        }
        catch
        {
            // If we cannot safely inspect User Pinned\TaskBar, do not delete anything.
            return 0;
        }

        TaskbarGroupConfig config = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        foreach (TaskbarGroup group in config.Groups)
        {
            TryAddNormalizedPath(referencedPaths, group.PinnedIconPath);
            TryAddNormalizedPath(referencedPaths, group.CurrentIconPath);
        }

        int deletedCount = 0;
        DateTime nowUtc = DateTime.UtcNow;

        foreach (string subDir in Directory.EnumerateDirectories(_pinnedIconsDirectory))
        {
            try
            {
                if ((nowUtc - Directory.GetLastWriteTimeUtc(subDir)) < effectiveMinAge)
                {
                    continue;
                }

                bool isReferenced = false;
                foreach (string file in Directory.EnumerateFiles(subDir))
                {
                    string normalized = Path.GetFullPath(file);
                    if (referencedPaths.Contains(normalized))
                    {
                        isReferenced = true;
                        break;
                    }
                }

                if (!isReferenced)
                {
                    Directory.Delete(subDir, recursive: true);
                    deletedCount++;
                }
            }
            catch
            {
                // Best-effort cleanup; skip locked or inaccessible folders.
            }
        }

        return deletedCount;
    }

    public async Task<bool> DeleteGroupAsync(string groupId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);

        TaskbarGroupConfig config = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        TaskbarGroup? group = config.Groups.FirstOrDefault(g =>
            string.Equals(g.Id, groupId, StringComparison.OrdinalIgnoreCase));

        if (group is null)
        {
            return false;
        }

        TryDeleteFile(group.ShortcutPath);
        if (!string.IsNullOrWhiteSpace(group.CurrentIconPath))
        {
            TryDeleteFile(group.CurrentIconPath);
        }

        if (!string.IsNullOrWhiteSpace(group.FolderPath) && Directory.Exists(group.FolderPath))
        {
            try { Directory.Delete(group.FolderPath, recursive: true); } catch { /* best-effort */ }
        }

        config.Groups.Remove(group);
        await _store.SaveAsync(config, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public IReadOnlyList<string> GetGroupItemPaths(TaskbarGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (string.IsNullOrWhiteSpace(group.FolderPath) || !Directory.Exists(group.FolderPath))
        {
            return [];
        }

        Dictionary<string, int>? rankMap = null;
        if (group.CustomItemOrder.Count > 0)
        {
            rankMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < group.CustomItemOrder.Count; i++)
            {
                rankMap.TryAdd(group.CustomItemOrder[i], i);
            }
        }

        return Directory.EnumerateFileSystemEntries(group.FolderPath)
            .OrderBy(p =>
            {
                string name = Path.GetFileName(p);
                return rankMap is not null && rankMap.TryGetValue(name, out int rank) ? rank : int.MaxValue;
            })
            .ThenBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private bool RefreshGroupIconInternal(
        TaskbarGroup group,
        AppSettings settings,
        bool isDarkTheme,
        IReadOnlyList<IIconLayoutRenderer>? pluginRenderers,
        bool forceRefresh,
        bool forceUniqueIconFileName = false)
    {
        var adapter = new ManagedFolder
        {
            Id = group.Id,
            DisplayName = group.Name,
            OriginalFolderPath = group.FolderPath,
            ShortcutPath = group.ShortcutPath,
            CurrentIconPath = group.CurrentIconPath,
            CustomItemOrder = group.CustomItemOrder,
            LastIconUpdatedUtc = group.LastIconUpdatedUtc
        };

        bool updated = _iconService.RefreshIcon(
            adapter,
            settings,
            pluginRenderers,
            isDarkTheme,
            forceRefresh,
            forceUniqueFileName: forceUniqueIconFileName);

        group.CurrentIconPath = adapter.CurrentIconPath;
        group.LastIconUpdatedUtc = adapter.LastIconUpdatedUtc;
        return updated;
    }

    private static string SanitizeFileName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string cleaned = new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "Group" : cleaned;
    }

    private static string BuildUniqueFilePath(string directory, string baseName, string extension)
    {
        string candidate = Path.Combine(directory, $"{baseName}{extension}");
        if (!File.Exists(candidate))
        {
            return candidate;
        }

        for (int i = 2; i < 1000; i++)
        {
            candidate = Path.Combine(directory, $"{baseName} ({i}){extension}");
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }

        return Path.Combine(directory, $"{baseName}_{Guid.NewGuid():N}{extension}");
    }

    private static void TryAddNormalizedPath(HashSet<string> set, string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return;
        }

        try
        {
            string expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim());
            if (!string.IsNullOrWhiteSpace(expanded))
            {
                set.Add(Path.GetFullPath(expanded));
            }
        }
        catch
        {
            // Ignore malformed icon paths from unrelated Taskbar shortcuts.
        }
    }

    private static void TryDeleteFile(string? path)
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
            // Ignore cleanup errors if Explorer holds a transient handle.
        }
    }
}
