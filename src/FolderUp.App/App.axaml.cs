using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using FolderUp.Abstractions.Icons;
using FolderUp.Abstractions.Theming;
using FolderUp.App.Services;
using FolderUp.App.ViewModels;
using FolderUp.App.Views;
using FolderUp.Core.Icons;
using FolderUp.Core.Ipc;
using FolderUp.Core.Models;
using FolderUp.Core.Plugins;
using FolderUp.Core.Popup;
using FolderUp.Core.Services;
using FolderUp.Core.Services.Platform;
using FolderUp.Core.Storage;
using FolderUp.Core.Watchers;
using FolderUp.Plugins.SplitIcons;
using FolderUp.Plugins.Taskbar;
using FolderUp.Plugins.Taskbar.Models;
using FolderUp.Plugins.Taskbar.Services;
using FolderUp.Plugins.Taskbar.Storage;
using FolderUp.Win32.Services;

namespace FolderUp.App;

public partial class App : Application
{
    private readonly ConfigStore _configStore = new();
    private readonly MainWindowViewModel _mainViewModel = new();
    private readonly FolderContentService _folderContentService = new();
    private readonly DefaultFluentThemeProvider _defaultThemeProvider = new();
    private readonly FileDropService _fileDropService = new();
    private readonly FolderWatcherManager _folderWatchers = new();
    private readonly ShortcutWatcherService _shortcutWatcher = new();
    private readonly RegistryStartupService _startupService = new();
    private readonly TaskbarGroupStore _taskbarGroupStore = new();
    private readonly InstalledAppsService _installedAppsService = new();
    private readonly SplitIconsPlugin _splitIconsPlugin = new();
    private readonly AdaptiveIconLayoutRenderer _defaultIconRenderer = new();

    private ShellIconExtractor? _iconExtractor;
    private ShellNotificationService? _notificationService;
    private ManagedFolderService? _managedFolderService;
    private TaskbarGroupService? _taskbarGroupService;
    private PluginRegistry _pluginRegistry = PluginRegistry.Empty;
    private PopupOverlayWindow? _popupWindow;
    private NamedPipeIpcServer? _ipcServer;
    private TrayIcon? _trayIcon;
    private MainWindow? _mainWindow;
    private bool _isShuttingDown;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (!string.IsNullOrWhiteSpace(Program.InitialLaunchArgs.PinHelperGroupId))
            {
                RunPinHelperMode(desktop, Program.InitialLaunchArgs.PinHelperGroupId);
                base.OnFrameworkInitializationCompleted();
                return;
            }

            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.ShutdownRequested += OnShutdownRequested;

            InitializeHostServices();
            InitializeTrayIcon(desktop);
            HandleInitialLaunchArgs();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void RunPinHelperMode(IClassicDesktopStyleApplicationLifetime desktop, string groupId)
    {
        desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;

        AppConfig appConfig = _configStore.LoadAsync().GetAwaiter().GetResult();
        ApplyThemeMode(appConfig.Settings.ThemeMode);

        TaskbarGroupConfig tbConfig = _taskbarGroupStore.LoadAsync().GetAwaiter().GetResult();
        TaskbarGroup? group = tbConfig.Groups.FirstOrDefault(
            g => string.Equals(g.Id, groupId, StringComparison.OrdinalIgnoreCase));

        if (group is null)
        {
            desktop.Shutdown();
            return;
        }

        string exePath = Environment.ProcessPath ?? string.Empty;
        desktop.MainWindow = new TaskbarPinWindow(group, exePath);
    }

    private void InitializeHostServices()
    {
        AppPaths.EnsureDirectoriesExist();
        _mainViewModel.ConfigPath = _configStore.ConfigFilePath;
        _mainViewModel.PluginsDirectory = AppPaths.PluginsDirectory;

        var visibilityService = new FolderVisibilityService();
        var shortcutService = new ShellShortcutService();
        _iconExtractor = new ShellIconExtractor();
        _notificationService = new ShellNotificationService();
        var dynamicIconService = new DynamicIconService(_iconExtractor, shortcutService, _notificationService);

        _managedFolderService = new ManagedFolderService(
            _configStore,
            visibilityService,
            shortcutService,
            dynamicIconService,
            _notificationService);
        _taskbarGroupService = new TaskbarGroupService(
            _taskbarGroupStore,
            shortcutService,
            dynamicIconService);
        _managedFolderService.ShortcutIntentionallyDeleted += (_, path) =>
            _shortcutWatcher.SuppressPathBriefly(path);

        _folderWatchers.FolderContentChanged += (_, folderId) =>
            _ = HandleWatchedFolderChangedAsync(folderId);
        _shortcutWatcher.ManagedShortcutRemoved += (_, folderId) =>
            _ = HandleManagedShortcutRemovedAsync(folderId);

        _pluginRegistry = PluginLoader.LoadFromDirectory(AppPaths.PluginsDirectory);
        _mainViewModel.LoadedPluginCount = _pluginRegistry.TotalExtensionCount;
        AppConfig initialConfig = _configStore.LoadAsync().GetAwaiter().GetResult();
        _mainViewModel.SetAvailableIconLayouts(GetActiveIconRenderers(initialConfig.Settings));

        foreach (string error in _pluginRegistry.LoadErrors)
        {
            _mainViewModel.RecordInfo(error);
        }

        WireViewModelHandlers();

        // Pre-warm reusable popup window for instant opens.
        _popupWindow = CreatePopupWindow();

        _ = LoadConfigSummaryAsync();

        _ipcServer = new NamedPipeIpcServer(IpcConstants.PipeName);
        _ipcServer.MessageReceived += (_, message) =>
        {
            Dispatcher.UIThread.Post(() => HandleIpcMessage(message));
        };
        _ipcServer.Start();
        _mainViewModel.RecordInfo($"Listening on Named Pipe '{_ipcServer.PipeName}'");
    }

    private void WireViewModelHandlers()
    {
        _mainViewModel.ConvertFolderHandler = ConvertFolderAsync;
        _mainViewModel.RefreshFolderIconHandler = RefreshFolderIconFromUiAsync;
        _mainViewModel.RenameFolderHandler = RenameFolderAsync;
        _mainViewModel.RestoreFolderHandler = RestoreSingleFolderAsync;
        _mainViewModel.RecreateShortcutHandler = RecreateShortcutAsync;
        _mainViewModel.PreviewFolderHandler = PreviewFolderPopupAsync;
        _mainViewModel.RestoreAllHandler = RestoreAllFoldersAsync;
        _mainViewModel.SaveSettingsHandler = SaveSettingsAsync;
        _mainViewModel.ToggleStartupHandler = ToggleStartupAsync;
        _mainViewModel.ScanDesktopHandler = ScanDesktopAndRefreshAsync;
        _mainViewModel.ResetIconCacheHandler = ResetDesktopIconCacheAsync;

        // Taskbar Groups built-in plugin handlers
        _mainViewModel.CreateTaskbarGroupHandler = CreateTaskbarGroupAsync;
        _mainViewModel.DeleteTaskbarGroupHandler = DeleteTaskbarGroupAsync;
        _mainViewModel.AddInstalledAppToGroupHandler = AddInstalledAppToTaskbarGroupAsync;
        _mainViewModel.AddCustomPathToGroupHandler = AddCustomPathToTaskbarGroupAsync;
        _mainViewModel.RemoveTaskbarItemHandler = RemoveTaskbarItemAsync;
        _mainViewModel.PinTaskbarGroupHandler = LaunchTaskbarPinHelperAsync;
        _mainViewModel.PreviewTaskbarGroupHandler = PreviewTaskbarGroupAsync;
        _mainViewModel.RefreshTaskbarGroupIconHandler = RefreshTaskbarGroupIconFromUiAsync;
        _mainViewModel.LoadInstalledAppsHandler = (force) => _installedAppsService.GetInstalledAppsAsync(force);
    }

    private async Task LoadConfigSummaryAsync()
    {
        try
        {
            if (_managedFolderService is not null)
            {
                IReadOnlyList<ManagedFolder> orphaned = await _managedFolderService.ReconcileOrphanedFoldersAsync();
                foreach (ManagedFolder folder in orphaned)
                {
                    Dispatcher.UIThread.Post(() =>
                        _mainViewModel.RecordInfo(
                            $"ORPHANED — Shortcut missing for '{folder.DisplayName}'. Original folder is still hidden at '{folder.OriginalFolderPath}'."));
                }
            }

            if (_taskbarGroupService is not null)
            {
                try
                {
                    await _taskbarGroupService.CleanupUnusedPinnedIconsAsync();
                }
                catch
                {
                    // Best-effort cleanup of stale pinned icon folders.
                }
            }

            await RefreshUiStateAsync();
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo($"Failed to load config: {ex.Message}"));
        }
    }

    private async Task ResetDesktopIconCacheAsync()
    {
        if (_notificationService is null)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            _mainViewModel.IsResettingIconCache = true;
            _mainViewModel.StatusText = "Resetting desktop icon cache...";
        });

        try
        {
            await Task.Run(() => _notificationService.SoftRefreshDesktopIconCache());

            int refreshed = 0;
            if (_managedFolderService is not null)
            {
                AppConfig config = await _configStore.LoadAsync();
                bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
                IReadOnlyList<IIconLayoutRenderer> activeRenderers = GetActiveIconRenderers(config.Settings);
                foreach (ManagedFolder folder in config.Folders.Where(f => f.Status == ManagedFolderStatus.Active))
                {
                    if (await _managedFolderService.RefreshFolderIconAsync(
                            folder.Id,
                            activeRenderers,
                            isDark,
                            forceRefresh: true))
                    {
                        refreshed++;
                    }
                }
            }

            await RefreshUiStateAsync();
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = refreshed > 0
                    ? $"Icon cache reset ({refreshed} folder icon(s) refreshed)"
                    : "Desktop icon cache reset";
                _mainViewModel.RecordInfo(_mainViewModel.StatusText);
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = "Icon cache reset failed";
                _mainViewModel.RecordInfo($"Icon cache reset error: {ex.Message}");
            });
        }
        finally
        {
            Dispatcher.UIThread.Post(() => _mainViewModel.IsResettingIconCache = false);
        }
    }

    private async Task ScanDesktopAndRefreshAsync()
    {
        Dispatcher.UIThread.Post(() =>
        {
            _mainViewModel.IsScanning = true;
            _mainViewModel.StatusText = "Scanning Desktop...";
        });

        try
        {
            if (_managedFolderService is not null)
            {
                IReadOnlyList<ManagedFolder> newlyOrphaned = await _managedFolderService.ReconcileOrphanedFoldersAsync();
                if (newlyOrphaned.Count > 0)
                {
                    Dispatcher.UIThread.Post(() =>
                        _mainViewModel.RecordInfo($"Scan found {newlyOrphaned.Count} newly orphaned folder(s)."));
                }
            }

            AppConfig config = await _configStore.LoadAsync();
            SyncWatchers(config.Folders);

            // Refresh icons for active folders whose contents may have changed while idle.
            int refreshedIcons = 0;
            IReadOnlyList<IIconLayoutRenderer> activeRenderers = GetActiveIconRenderers(config.Settings);
            if (_managedFolderService is not null)
            {
                bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
                foreach (ManagedFolder folder in config.Folders.Where(f => f.Status == ManagedFolderStatus.Active))
                {
                    if (await _managedFolderService.RefreshFolderIconAsync(folder.Id, activeRenderers, isDark))
                    {
                        refreshedIcons++;
                    }
                }
            }

            config = await _configStore.LoadAsync();
            activeRenderers = GetActiveIconRenderers(config.Settings);
            IReadOnlyList<DesktopCandidateViewModel> candidates = ScanDesktopCandidates(config.Folders);
            bool startupEnabled = _startupService.IsEnabled();
            string summary = $"Scanned {DateTime.Now:HH:mm:ss} — {candidates.Count} unconverted";

            Dispatcher.UIThread.Post(() =>
            {
                ApplyThemeMode(config.Settings.ThemeMode);
                _mainViewModel.SetAvailableIconLayouts(activeRenderers);
                _mainViewModel.LoadFromConfig(config, startupEnabled);
                _mainViewModel.SetDesktopCandidates(candidates);
                _mainViewModel.LastScanSummary = summary;
                _mainViewModel.StatusText = refreshedIcons > 0
                    ? $"Scan done: {candidates.Count} found, {refreshedIcons} icon(s) updated"
                    : $"Scan done: {candidates.Count} unconverted folder(s)";
                _mainViewModel.RecordInfo(_mainViewModel.StatusText);
                UpdateTrayTooltip(config.Folders);
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = "Scan failed";
                _mainViewModel.RecordInfo($"Scan Desktop error: {ex.Message}");
            });
        }
        finally
        {
            Dispatcher.UIThread.Post(() => _mainViewModel.IsScanning = false);
        }
    }

    private async Task RefreshUiStateAsync(string? preferredTaskbarGroupId = null)
    {
        AppConfig config = await _configStore.LoadAsync();
        SyncWatchers(config.Folders);
        IReadOnlyList<DesktopCandidateViewModel> candidates = ScanDesktopCandidates(config.Folders);
        bool startupEnabled = _startupService.IsEnabled();

        var taskbarViewModels = new List<TaskbarGroupItemViewModel>();
        if (_taskbarGroupService is not null)
        {
            IReadOnlyList<TaskbarGroup> groups = await _taskbarGroupService.GetGroupsAsync();
            foreach (TaskbarGroup group in groups.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase))
            {
                IReadOnlyList<string> itemPaths = _taskbarGroupService.GetGroupItemPaths(group);
                taskbarViewModels.Add(new TaskbarGroupItemViewModel(group, itemPaths));
            }
        }

        IReadOnlyList<IIconLayoutRenderer> activeRenderers = GetActiveIconRenderers(config.Settings);
        Dispatcher.UIThread.Post(() =>
        {
            ApplyThemeMode(config.Settings.ThemeMode);
            _mainViewModel.SetAvailableIconLayouts(activeRenderers);
            _mainViewModel.LoadFromConfig(config, startupEnabled);
            _mainViewModel.SetDesktopCandidates(candidates);
            _mainViewModel.SetTaskbarGroups(taskbarViewModels, preferredTaskbarGroupId);
            UpdateTrayTooltip(config.Folders);
        });
    }

    private void UpdateTrayTooltip(IReadOnlyList<ManagedFolder> folders)
    {
        if (_trayIcon is null)
        {
            return;
        }

        int orphanedCount = folders.Count(f => f.Status == ManagedFolderStatus.Orphaned);
        _trayIcon.ToolTipText = orphanedCount > 0
            ? $"AnAspect FolderUp — {orphanedCount} orphaned folder(s) need attention"
            : "AnAspect FolderUp";
    }

    private static IReadOnlyList<DesktopCandidateViewModel> ScanDesktopCandidates(IReadOnlyList<ManagedFolder> managedFolders)
    {
        string[] desktopRoots =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
        ];

        var managedPaths = new HashSet<string>(
            managedFolders.Select(f => Path.GetFullPath(f.OriginalFolderPath).TrimEnd(Path.DirectorySeparatorChar)),
            StringComparer.OrdinalIgnoreCase);

        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var candidates = new List<DesktopCandidateViewModel>();

        foreach (string desktopPath in desktopRoots)
        {
            if (string.IsNullOrWhiteSpace(desktopPath) || !Directory.Exists(desktopPath))
            {
                continue;
            }

            foreach (string dir in Directory.EnumerateDirectories(desktopPath))
            {
                try
                {
                    string fullDir = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar);
                    if (!seenPaths.Add(fullDir) || managedPaths.Contains(fullDir))
                    {
                        continue;
                    }

                    FileAttributes attrs = File.GetAttributes(fullDir);
                    if ((attrs & (FileAttributes.Hidden | FileAttributes.System)) != 0)
                    {
                        continue;
                    }

                    candidates.Add(new DesktopCandidateViewModel(fullDir, Path.GetFileName(fullDir)));
                }
                catch
                {
                    // Skip unreadable directories.
                }
            }
        }

        candidates.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
        return candidates;
    }

    private async Task ConvertFolderAsync(string folderPath)
    {
        if (_managedFolderService is null)
        {
            return;
        }

        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            return;
        }

        try
        {
            string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            AppConfig config = await _configStore.LoadAsync();
            bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);

            ManagedFolder created = await _managedFolderService.ConvertFolderAsync(
                folderPath,
                desktopPath,
                exePath,
                displayName: null,
                pluginRenderers: GetActiveIconRenderers(config.Settings),
                isDarkTheme: isDark);

            await RefreshUiStateAsync();
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = $"Converted '{created.DisplayName}'";
                _mainViewModel.RecordInfo($"Converted '{created.DisplayName}' → '{created.ShortcutPath}'");
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = "Convert failed";
                _mainViewModel.RecordInfo($"Convert failed for '{folderPath}': {ex.Message}");
            });
        }
    }

    private async Task RefreshFolderIconFromUiAsync(string folderId)
    {
        await HandleWatchedFolderChangedAsync(folderId, forceRefresh: true);
        await RefreshUiStateAsync();
    }

    private async Task RenameFolderAsync(string folderId, string newDisplayName)
    {
        if (_managedFolderService is null)
        {
            return;
        }

        try
        {
            bool renamed = await _managedFolderService.RenameFolderAsync(folderId, newDisplayName);
            await RefreshUiStateAsync();
            if (renamed)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _mainViewModel.StatusText = $"Renamed folder to '{newDisplayName}'";
                    _mainViewModel.RecordInfo($"Renamed folder '{folderId}' to '{newDisplayName}'.");
                });
            }
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = "Rename failed";
                _mainViewModel.RecordInfo($"Rename error: {ex.Message}");
            });
        }
    }

    private async Task RestoreSingleFolderAsync(string folderId)
    {
        if (_managedFolderService is null)
        {
            return;
        }

        try
        {
            bool restored = await _managedFolderService.RestoreFolderAsync(folderId);
            await RefreshUiStateAsync();
            if (restored)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _mainViewModel.StatusText = "Folder restored & unhidden";
                    _mainViewModel.RecordInfo($"Restored folder '{folderId}'.");
                });
            }
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = "Restore failed";
                _mainViewModel.RecordInfo($"Restore error: {ex.Message}");
            });
        }
    }

    private async Task RecreateShortcutAsync(string folderId)
    {
        if (_managedFolderService is null)
        {
            return;
        }

        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            return;
        }

        try
        {
            AppConfig config = await _configStore.LoadAsync();
            bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
            bool recreated = await _managedFolderService.RecreateShortcutAsync(
                folderId,
                exePath,
                GetActiveIconRenderers(config.Settings),
                isDark);

            await RefreshUiStateAsync();
            if (recreated)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _mainViewModel.StatusText = "Desktop shortcut recreated";
                    _mainViewModel.RecordInfo($"Recreated shortcut for folder '{folderId}'.");
                });
            }
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = "Recreate shortcut failed";
                _mainViewModel.RecordInfo($"Recreate error: {ex.Message}");
            });
        }
    }

    private IReadOnlyList<IIconLayoutRenderer> GetActiveIconRenderers(AppSettings settings)
    {
        var renderers = new List<IIconLayoutRenderer> { _defaultIconRenderer };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { _defaultIconRenderer.Id };

        if (settings.IsPluginEnabled(SplitIconsPlugin.PluginId, _splitIconsPlugin.EnabledByDefault))
        {
            foreach (IIconLayoutRenderer renderer in _splitIconsPlugin.GetLayoutRenderers())
            {
                if (renderer is not null && seen.Add(renderer.Id))
                {
                    renderers.Add(renderer);
                }
            }
        }

        foreach (IIconLayoutRenderer renderer in _pluginRegistry.IconRenderers)
        {
            if (renderer is not null && seen.Add(renderer.Id))
            {
                renderers.Add(renderer);
            }
        }

        return renderers;
    }

    private async Task SaveSettingsAsync(AppSettings updated)
    {
        try
        {
            AppConfig config = await _configStore.LoadAsync();
            string previousRendererId = config.Settings.IconLayoutRendererId;

            config.Settings.ThemeMode = updated.ThemeMode;
            config.Settings.PopupIconSize = updated.PopupIconSize;
            config.Settings.MaxVisibleItems = Math.Clamp(updated.MaxVisibleItems, 4, 36);
            config.Settings.StartWithWindows = updated.StartWithWindows;
            config.Settings.EnabledPluginIds = updated.EnabledPluginIds ?? [];
            config.Settings.DisabledPluginIds = updated.DisabledPluginIds ?? [];

            IReadOnlyList<IIconLayoutRenderer> activeRenderers = GetActiveIconRenderers(config.Settings);
            string requestedRendererId = string.IsNullOrWhiteSpace(updated.IconLayoutRendererId)
                ? AdaptiveIconLayoutRenderer.RendererId
                : updated.IconLayoutRendererId;
            string effectiveRendererId = activeRenderers.Any(
                r => string.Equals(r.Id, requestedRendererId, StringComparison.OrdinalIgnoreCase))
                ? requestedRendererId
                : AdaptiveIconLayoutRenderer.RendererId;

            config.Settings.IconLayoutRendererId = effectiveRendererId;
            await _configStore.SaveAsync(config);

            bool startupEnabled = _startupService.IsEnabled();
            Dispatcher.UIThread.Post(() =>
            {
                ApplyThemeMode(config.Settings.ThemeMode);
                _mainViewModel.SetAvailableIconLayouts(activeRenderers);
                _mainViewModel.LoadFromConfig(config, startupEnabled);
            });

            if (!string.Equals(previousRendererId, effectiveRendererId, StringComparison.OrdinalIgnoreCase))
            {
                bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
                int refreshed = 0;

                if (_managedFolderService is not null)
                {
                    foreach (ManagedFolder folder in config.Folders.Where(f => f.Status == ManagedFolderStatus.Active))
                    {
                        if (await _managedFolderService.RefreshFolderIconAsync(
                                folder.Id,
                                activeRenderers,
                                isDark,
                                forceRefresh: true))
                        {
                            refreshed++;
                        }
                    }
                }

                if (_taskbarGroupService is not null)
                {
                    IReadOnlyList<TaskbarGroup> groups = await _taskbarGroupService.GetGroupsAsync();
                    foreach (TaskbarGroup group in groups)
                    {
                        if (await _taskbarGroupService.RefreshGroupIconAsync(
                                group.Id,
                                config.Settings,
                                isDark,
                                activeRenderers,
                                forceRefresh: true))
                        {
                            refreshed++;
                        }
                    }
                }

                Dispatcher.UIThread.Post(() =>
                    _mainViewModel.RecordInfo(
                        $"Switched icon layout to '{effectiveRendererId}' ({refreshed} icon(s) refreshed)."));
            }
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo($"Failed to save settings: {ex.Message}"));
        }
    }

    private async Task ToggleStartupAsync(bool enable)
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (enable && !string.IsNullOrWhiteSpace(exePath))
            {
                _startupService.Enable(exePath, "--minimized");
            }
            else
            {
                _startupService.Disable();
            }

            await SaveSettingsAsync(_mainViewModel.BuildCurrentSettings());
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo(enable
                    ? "Enabled Start with Windows (HKCU Run --minimized)."
                    : "Disabled Start with Windows."));
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo($"Startup setting error: {ex.Message}"));
        }
    }

    private void ApplyThemeMode(AppThemeMode themeMode)
    {
        RequestedThemeVariant = themeMode switch
        {
            AppThemeMode.Dark => ThemeVariant.Dark,
            AppThemeMode.Light => ThemeVariant.Light,
            _ => ThemeVariant.Default
        };
    }

    private void SyncWatchers(IReadOnlyList<ManagedFolder> folders)
    {
        _folderWatchers.SyncWatchers(folders);
        _shortcutWatcher.SyncWatchers(folders);
    }

    private async Task HandleWatchedFolderChangedAsync(string folderId, bool forceRefresh = false)
    {
        if (_isShuttingDown)
        {
            return;
        }

        try
        {
            var config = await _configStore.LoadAsync();
            bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
            IReadOnlyList<IIconLayoutRenderer> activeRenderers = GetActiveIconRenderers(config.Settings);

            if (TaskbarGroupService.IsTaskbarGroupId(folderId))
            {
                if (_taskbarGroupService is not null)
                {
                    await _taskbarGroupService.RefreshGroupIconAsync(
                        folderId,
                        config.Settings,
                        isDark,
                        activeRenderers,
                        forceRefresh);
                }
                return;
            }

            if (_managedFolderService is null)
            {
                return;
            }

            bool updated = await _managedFolderService.RefreshFolderIconAsync(
                folderId,
                activeRenderers,
                isDark,
                forceRefresh);

            if (updated)
            {
                Dispatcher.UIThread.Post(() =>
                    _mainViewModel.RecordInfo($"Refreshed dynamic icon for folder '{folderId}'."));
            }
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo($"Icon refresh failed for '{folderId}': {ex.Message}"));
        }
    }

    private async Task HandleManagedShortcutRemovedAsync(string folderId)
    {
        if (_managedFolderService is null || _isShuttingDown)
        {
            return;
        }

        try
        {
            bool marked = await _managedFolderService.MarkFolderOrphanedAsync(folderId);
            if (!marked)
            {
                return;
            }

            await RefreshUiStateAsync();
            AppConfig config = await _configStore.LoadAsync();
            ManagedFolder? folder = config.Folders.FirstOrDefault(
                f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));
            string name = folder?.DisplayName ?? folderId;

            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = $"Shortcut removed for '{name}' (Orphaned)";
                _mainViewModel.RecordInfo(
                    $"ORPHANED — Shortcut removed for '{name}'. Original folder preserved at '{folder?.OriginalFolderPath}'.");
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo($"Orphan handling failed for '{folderId}': {ex.Message}"));
        }
    }

    private async Task HandleMoveFilesAsync(string? folderId, IReadOnlyList<string>? droppedPaths)
    {
        if (string.IsNullOrWhiteSpace(folderId) || droppedPaths is null || droppedPaths.Count == 0)
        {
            return;
        }

        var config = await _configStore.LoadAsync();

        if (TaskbarGroupService.IsTaskbarGroupId(folderId) && _taskbarGroupService is not null)
        {
            TaskbarGroup? group = await _taskbarGroupService.GetGroupAsync(folderId);
            if (group is null)
            {
                Dispatcher.UIThread.Post(() =>
                    _mainViewModel.RecordInfo($"MoveFiles failed: unknown Taskbar group '{folderId}'."));
                return;
            }

            bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
            int added = 0;
            foreach (string path in droppedPaths)
            {
                try
                {
                    await _taskbarGroupService.AddCustomPathAsync(
                        group.Id,
                        path,
                        config.Settings,
                        isDark,
                        GetActiveIconRenderers(config.Settings));
                    added++;
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() =>
                        _mainViewModel.RecordInfo($"Add to '{group.Name}' failed: {ex.Message}"));
                }
            }

            await RefreshUiStateAsync(group.Id);
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = $"Added {added} item(s) to Taskbar group '{group.Name}'";
                _mainViewModel.RecordInfo(_mainViewModel.StatusText);
            });
            return;
        }

        ManagedFolder? folder = config.Folders.FirstOrDefault(
            f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));

        if (folder is null)
        {
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo($"MoveFiles failed: unknown folder '{folderId}'."));
            return;
        }

        FileDropResult result = await Task.Run(() =>
            _fileDropService.MoveItems(folder.OriginalFolderPath, droppedPaths));

        if (result.MovedCount > 0 && _managedFolderService is not null)
        {
            bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
            await _managedFolderService.RefreshFolderIconAsync(folder.Id, GetActiveIconRenderers(config.Settings), isDark);
        }

        Dispatcher.UIThread.Post(() =>
        {
            _mainViewModel.StatusText =
                $"Moved {result.MovedCount} item(s) into '{folder.DisplayName}'" +
                (result.FailedCount > 0 ? $" ({result.FailedCount} failed)" : string.Empty);
            _mainViewModel.RecordInfo(_mainViewModel.StatusText);

            foreach (string err in result.Errors)
            {
                _mainViewModel.RecordInfo(err);
            }
        });
    }

    private void InitializeTrayIcon(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var openSettingsItem = new NativeMenuItem("Open Settings");
        openSettingsItem.Click += (_, _) => ShowMainWindow();

        var scanDesktopItem = new NativeMenuItem("Scan Desktop");
        scanDesktopItem.Click += (_, _) => _ = ScanDesktopAndRefreshAsync();

        var exitItem = new NativeMenuItem("Exit");
        exitItem.Click += (_, _) => ShutdownApp(desktop);

        var menu = new NativeMenu();
        menu.Items.Add(openSettingsItem);
        menu.Items.Add(scanDesktopItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(exitItem);

        _trayIcon = new TrayIcon
        {
            ToolTipText = "AnAspect FolderUp",
            Icon = TrayIconFactory.CreateDefaultIcon(),
            Menu = menu,
            IsVisible = true
        };
        _trayIcon.Clicked += (_, _) => ShowMainWindow();

        TrayIcon.SetIcons(this, [_trayIcon]);
    }

    private void HandleInitialLaunchArgs()
    {
        var launch = Program.InitialLaunchArgs;

        if (!launch.StartMinimized && launch.Command is null or IpcCommandType.ShowSettings)
        {
            ShowMainWindow();
            return;
        }

        if (launch.Command is IpcCommandType.OpenPopup or IpcCommandType.MoveFiles or IpcCommandType.RestoreAll)
        {
            var (x, y) = CursorService.GetCursorPosition();
            HandleIpcMessage(new IpcMessage(
                Command: launch.Command.Value,
                FolderId: launch.FolderId,
                CursorX: x,
                CursorY: y,
                DroppedPaths: launch.DroppedPaths.Count > 0 ? launch.DroppedPaths : null));
        }
    }

    private void HandleIpcMessage(IpcMessage message)
    {
        _mainViewModel.RecordIpcEvent(message);

        switch (message.Command)
        {
            case IpcCommandType.ShowSettings:
                ShowMainWindow();
                break;

            case IpcCommandType.RestoreAll:
                HandleRestoreAll();
                break;

            case IpcCommandType.OpenPopup:
                _ = OpenManagedFolderPopupAsync(message.FolderId, message.CursorX, message.CursorY);
                break;

            case IpcCommandType.MoveFiles:
                _ = HandleMoveFilesAsync(message.FolderId, message.DroppedPaths);
                break;

            case IpcCommandType.Ping:
                _mainViewModel.StatusText = "Ping received";
                break;
        }
    }

    public async Task PreviewFolderPopupAsync(string folderPath, PopupIconSize iconSize)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
        {
            return;
        }

        var config = await _configStore.LoadAsync();
        var (cursorX, cursorY) = CursorService.GetCursorPosition();
        string title = new DirectoryInfo(folderPath).Name;

        Dispatcher.UIThread.Post(() =>
        {
            ShowPopupForDirectory(
                folderId: "preview",
                displayName: string.IsNullOrWhiteSpace(title) ? folderPath : title,
                folderPath: folderPath,
                settings: config.Settings,
                iconSizeOverride: iconSize,
                cursorX: cursorX,
                cursorY: cursorY);
            _mainViewModel.StatusText = $"Previewing popup for '{title}'";
        });
    }

    private async Task OpenManagedFolderPopupAsync(string? folderId, int cursorX, int cursorY)
    {
        if (string.IsNullOrWhiteSpace(folderId))
        {
            _mainViewModel.StatusText = "OpenPopup ignored: missing FolderId";
            return;
        }

        var config = await _configStore.LoadAsync();

        if (TaskbarGroupService.IsTaskbarGroupId(folderId) && _taskbarGroupService is not null)
        {
            TaskbarGroup? group = await _taskbarGroupService.GetGroupAsync(folderId);
            if (group is null)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _mainViewModel.StatusText = $"Taskbar group '{folderId}' not found";
                    _mainViewModel.RecordInfo($"OpenPopup failed: unknown Taskbar group '{folderId}'.");
                });
                return;
            }

            Dispatcher.UIThread.Post(() =>
            {
                ShowPopupForDirectory(
                    group.Id,
                    group.Name,
                    group.FolderPath,
                    config.Settings,
                    iconSizeOverride: null,
                    cursorX: cursorX,
                    cursorY: cursorY,
                    customItemOrder: group.CustomItemOrder);
                _mainViewModel.StatusText = $"Opened Taskbar group '{group.Name}'";
            });
            return;
        }

        ManagedFolder? folder = config.Folders.FirstOrDefault(
            f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));

        if (folder is null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = $"Folder '{folderId}' not found in config";
                _mainViewModel.RecordInfo($"OpenPopup failed: unknown folder '{folderId}'.");
            });
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            ShowPopupForDirectory(
                folder.Id,
                folder.DisplayName,
                folder.OriginalFolderPath,
                config.Settings,
                iconSizeOverride: null,
                cursorX: cursorX,
                cursorY: cursorY,
                customItemOrder: folder.CustomItemOrder);
            _mainViewModel.StatusText = $"Opened popup for '{folder.DisplayName}'";
        });
    }

    private PopupOverlayWindow CreatePopupWindow() => new()
    {
        RefreshRequested = RefreshActivePopupAsync,
        OrderSavedRequested = SavePopupOrderAsync,
        ExternalFilesDropped = DropFilesIntoPopupAsync,
        ItemDraggedOut = HandlePopupItemDraggedOutAsync
    };

    private async Task RefreshActivePopupAsync(string folderId)
    {
        await HandleWatchedFolderChangedAsync(folderId, forceRefresh: true);
        await ReloadPopupInPlaceAsync(folderId);
    }

    private async Task SavePopupOrderAsync(string folderId, IReadOnlyList<string> orderedFileNames)
    {
        AppConfig config = await _configStore.LoadAsync();
        bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
        IReadOnlyList<IIconLayoutRenderer> activeRenderers = GetActiveIconRenderers(config.Settings);

        if (TaskbarGroupService.IsTaskbarGroupId(folderId))
        {
            if (_taskbarGroupService is not null)
            {
                bool savedTb = await _taskbarGroupService.SaveCustomOrderAsync(
                    folderId,
                    orderedFileNames,
                    config.Settings,
                    isDark,
                    activeRenderers);
                if (savedTb)
                {
                    await RefreshUiStateAsync(folderId);
                    Dispatcher.UIThread.Post(() =>
                        _mainViewModel.RecordInfo($"Saved custom item order for Taskbar group '{folderId}'."));
                }
            }
            return;
        }

        if (_managedFolderService is null)
        {
            return;
        }

        bool saved = await _managedFolderService.SaveCustomOrderAsync(
            folderId,
            orderedFileNames,
            activeRenderers,
            isDark);

        if (saved)
        {
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo($"Saved custom item order for '{folderId}'."));
        }
    }

    private async Task DropFilesIntoPopupAsync(string folderId, IReadOnlyList<string> droppedPaths)
    {
        await HandleMoveFilesAsync(folderId, droppedPaths);
        await ReloadPopupInPlaceAsync(folderId);
    }

    private async Task HandlePopupItemDraggedOutAsync(string folderId)
    {
        await HandleWatchedFolderChangedAsync(folderId);
        await ReloadPopupInPlaceAsync(folderId);
    }

    private async Task ReloadPopupInPlaceAsync(string folderId)
    {
        if (_popupWindow is null || _iconExtractor is null || _isShuttingDown)
        {
            return;
        }

        AppConfig config = await _configStore.LoadAsync();
        ManagedFolder? folder = config.Folders.FirstOrDefault(
            f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));

        string folderPath;
        string displayName;
        IReadOnlyList<string>? customOrder;

        if (TaskbarGroupService.IsTaskbarGroupId(folderId) && _taskbarGroupService is not null)
        {
            TaskbarGroup? group = await _taskbarGroupService.GetGroupAsync(folderId);
            if (group is not null)
            {
                folderPath = group.FolderPath;
                displayName = group.Name;
                customOrder = group.CustomItemOrder;
            }
            else
            {
                return;
            }
        }
        else if (folder is not null)
        {
            folderPath = folder.OriginalFolderPath;
            displayName = folder.DisplayName;
            customOrder = folder.CustomItemOrder;
        }
        else if (!string.IsNullOrWhiteSpace(_popupWindow.ViewModel.FolderPath))
        {
            folderPath = _popupWindow.ViewModel.FolderPath;
            displayName = _popupWindow.ViewModel.FolderTitle;
            customOrder = null;
        }
        else
        {
            return;
        }

        FolderContentSnapshot snapshot = _folderContentService.LoadSnapshot(
            folderId,
            displayName,
            folderPath,
            config.Settings.MaxVisibleItems,
            customOrder);

        bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
        IPopupThemeProvider themeProvider = ResolveThemeProvider(config.Settings.ThemeProviderId);
        PopupThemeTokens tokens = themeProvider.GetThemeTokens(isDark);

        Dispatcher.UIThread.Post(() =>
            _popupWindow?.ReloadInPlace(snapshot, config.Settings.PopupIconSize, tokens, _iconExtractor));
    }

    private void ShowPopupForDirectory(
        string folderId,
        string displayName,
        string folderPath,
        AppSettings settings,
        PopupIconSize? iconSizeOverride,
        int cursorX,
        int cursorY,
        IReadOnlyList<string>? customItemOrder = null)
    {
        if (_isShuttingDown || _iconExtractor is null)
        {
            return;
        }

        _popupWindow ??= CreatePopupWindow();
        FolderContentSnapshot snapshot = _folderContentService.LoadSnapshot(
            folderId,
            displayName,
            folderPath,
            settings.MaxVisibleItems,
            customItemOrder);

        bool isDark = ResolveIsDarkMode(settings.ThemeMode);
        IPopupThemeProvider themeProvider = ResolveThemeProvider(settings.ThemeProviderId);
        PopupThemeTokens tokens = themeProvider.GetThemeTokens(isDark);

        _popupWindow.ShowForFolder(
            snapshot,
            iconSizeOverride ?? settings.PopupIconSize,
            tokens,
            cursorX,
            cursorY,
            _iconExtractor,
            _pluginRegistry.PopupActions);
    }

    private bool ResolveIsDarkMode(AppThemeMode themeMode) => themeMode switch
    {
        AppThemeMode.Dark => true,
        AppThemeMode.Light => false,
        _ => ActualThemeVariant == ThemeVariant.Dark
    };

    private IPopupThemeProvider ResolveThemeProvider(string providerId)
    {
        foreach (IPopupThemeProvider candidate in _pluginRegistry.ThemeProviders)
        {
            if (string.Equals(candidate.Id, providerId, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        return _defaultThemeProvider;
    }

    private void HandleRestoreAll()
    {
        _ = RestoreAllFoldersAsync();
    }

    private async Task RestoreAllFoldersAsync()
    {
        if (_managedFolderService is null)
        {
            return;
        }

        try
        {
            int restored = await _managedFolderService.RestoreAllFoldersAsync();
            await RefreshUiStateAsync();
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = restored > 0
                    ? $"Restored {restored} folder(s)"
                    : "No managed folders to restore";
                _mainViewModel.RecordInfo($"Restore All Folders completed ({restored} restored).");
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = "Restore All failed";
                _mainViewModel.RecordInfo($"Restore All error: {ex.Message}");
            });
        }
    }

    private void ShowMainWindow()
    {
        if (_isShuttingDown)
        {
            return;
        }

        if (_mainWindow is null)
        {
            _mainWindow = new MainWindow
            {
                DataContext = _mainViewModel
            };
        }

        _ = RefreshUiStateAsync();

        if (!_mainWindow.IsVisible)
        {
            _mainWindow.Show();
        }

        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            _mainWindow.WindowState = WindowState.Normal;
        }

        _mainWindow.Activate();
    }

    private void ShutdownApp(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _isShuttingDown = true;
        _popupWindow?.AllowCloseForShutdown();
        _popupWindow?.Close();
        _mainWindow?.AllowCloseForShutdown();
        _mainWindow?.Close();
        CleanupResources();
        desktop.Shutdown();
    }

    private void OnShutdownRequested(object? sender, ShutdownRequestedEventArgs e)
    {
        _isShuttingDown = true;
        _popupWindow?.AllowCloseForShutdown();
        _mainWindow?.AllowCloseForShutdown();
        CleanupResources();
    }

    private void CleanupResources()
    {
        if (_popupWindow is not null)
        {
            _popupWindow.AllowCloseForShutdown();
            _popupWindow.Close();
            _popupWindow = null;
        }

        if (_trayIcon is not null)
        {
            _trayIcon.IsVisible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        _folderWatchers.Dispose();
        _shortcutWatcher.Dispose();
        _mainViewModel.DisposeDonations();

        _ipcServer?.Dispose();
        _ipcServer = null;

        _taskbarGroupStore.Dispose();
        _configStore.Dispose();
    }

    // ─── Taskbar Groups Built-in Plugin Actions ───────────────────────────

    private async Task CreateTaskbarGroupAsync(string name)
    {
        if (_taskbarGroupService is null)
        {
            return;
        }

        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            return;
        }

        try
        {
            AppConfig config = await _configStore.LoadAsync();
            bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
            TaskbarGroup created = await _taskbarGroupService.CreateGroupAsync(
                name,
                exePath,
                config.Settings,
                isDark,
                GetActiveIconRenderers(config.Settings));

            await RefreshUiStateAsync(created.Id);
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = $"Created Taskbar group '{created.Name}'";
                _mainViewModel.RecordInfo($"Created Taskbar group '{created.Name}' ({created.Id}).");
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = "Create Taskbar group failed";
                _mainViewModel.RecordInfo($"Create Taskbar group error: {ex.Message}");
            });
        }
    }

    private async Task DeleteTaskbarGroupAsync(string groupId)
    {
        if (_taskbarGroupService is null)
        {
            return;
        }

        try
        {
            bool deleted = await _taskbarGroupService.DeleteGroupAsync(groupId);
            if (deleted)
            {
                try
                {
                    await _taskbarGroupService.CleanupUnusedPinnedIconsAsync();
                }
                catch
                {
                    // Best-effort cleanup of stale pinned icon folders.
                }
            }
            await RefreshUiStateAsync();
            if (deleted)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _mainViewModel.StatusText = "Taskbar group deleted";
                    _mainViewModel.RecordInfo($"Deleted Taskbar group '{groupId}'.");
                });
            }
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo($"Delete Taskbar group error: {ex.Message}"));
        }
    }

    private async Task AddInstalledAppToTaskbarGroupAsync(string groupId, InstalledAppInfo app)
    {
        if (_taskbarGroupService is null)
        {
            return;
        }

        try
        {
            AppConfig config = await _configStore.LoadAsync();
            bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
            await _taskbarGroupService.AddInstalledAppAsync(
                groupId,
                app,
                config.Settings,
                isDark,
                GetActiveIconRenderers(config.Settings));

            await RefreshUiStateAsync(groupId);
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = $"Added '{app.DisplayName}' to Taskbar group";
                _mainViewModel.RecordInfo($"Added installed app '{app.DisplayName}' to group '{groupId}'.");
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo($"Add app error: {ex.Message}"));
        }
    }

    private async Task AddCustomPathToTaskbarGroupAsync(string groupId, string sourcePath)
    {
        if (_taskbarGroupService is null)
        {
            return;
        }

        try
        {
            AppConfig config = await _configStore.LoadAsync();
            bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
            await _taskbarGroupService.AddCustomPathAsync(
                groupId,
                sourcePath,
                config.Settings,
                isDark,
                GetActiveIconRenderers(config.Settings));

            await RefreshUiStateAsync(groupId);
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = $"Added '{Path.GetFileName(sourcePath)}' to Taskbar group";
                _mainViewModel.RecordInfo($"Added custom item '{sourcePath}' to group '{groupId}'.");
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo($"Add custom item error: {ex.Message}"));
        }
    }

    private async Task RemoveTaskbarItemAsync(string groupId, string itemPath)
    {
        if (_taskbarGroupService is null)
        {
            return;
        }

        try
        {
            AppConfig config = await _configStore.LoadAsync();
            bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
            await _taskbarGroupService.RemoveItemAsync(
                groupId,
                itemPath,
                config.Settings,
                isDark,
                GetActiveIconRenderers(config.Settings));

            await RefreshUiStateAsync(groupId);
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = $"Removed '{Path.GetFileNameWithoutExtension(itemPath)}'";
                _mainViewModel.RecordInfo($"Removed item '{itemPath}' from group '{groupId}'.");
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo($"Remove item error: {ex.Message}"));
        }
    }

    private async Task RefreshTaskbarGroupIconFromUiAsync(string groupId)
    {
        if (_taskbarGroupService is null)
        {
            return;
        }

        try
        {
            AppConfig config = await _configStore.LoadAsync();
            bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
            await _taskbarGroupService.RefreshGroupIconAsync(
                groupId,
                config.Settings,
                isDark,
                GetActiveIconRenderers(config.Settings),
                forceRefresh: true,
                forceUniqueIconFileName: true);

            await RefreshUiStateAsync(groupId);
            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = "Taskbar group icon refreshed";
                _mainViewModel.RecordInfo($"Refreshed icon for Taskbar group '{groupId}'.");
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo($"Taskbar icon refresh error: {ex.Message}"));
        }
    }

    private async Task PreviewTaskbarGroupAsync(string groupId)
    {
        var (cursorX, cursorY) = CursorService.GetCursorPosition();
        await OpenManagedFolderPopupAsync(groupId, cursorX, cursorY);
    }

    private async Task LaunchTaskbarPinHelperAsync(string groupId)
    {
        if (_taskbarGroupService is null)
        {
            return;
        }

        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            return;
        }

        try
        {
            AppConfig config = await _configStore.LoadAsync();
            bool isDark = ResolveIsDarkMode(config.Settings.ThemeMode);
            await _taskbarGroupService.PrepareForPinAsync(
                groupId,
                config.Settings,
                isDark,
                GetActiveIconRenderers(config.Settings));

            Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = $"--pin-helper \"{groupId}\"",
                UseShellExecute = false
            });

            Dispatcher.UIThread.Post(() =>
            {
                _mainViewModel.StatusText = "Pin Helper opened — right-click its Taskbar icon → Pin to taskbar";
                _mainViewModel.RecordInfo($"Launched Taskbar Pin Helper for '{groupId}'.");
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
                _mainViewModel.RecordInfo($"Pin Helper launch error: {ex.Message}"));
        }
    }
}
